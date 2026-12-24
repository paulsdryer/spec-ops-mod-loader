"""Merge staged Spec Ops UPKs against the retail object tables. CLI: jobs.json."""
from pathlib import Path
import hashlib
import json
import os
import shutil
import struct
import sys
import tempfile

if not __debug__:
    raise RuntimeError("The package verifier requires assertions.")

import game
import armour
from texture_ids import LOW
from stock import retails, retail, STAGING
from upk import Package

NAMES = {n.casefold(): n for n in retails}
GLYPHS = ["WeaponGlyphs_HiRes", "WeaponGlyphsMain", "WeaponGlyphsAux"]


def require(ok, msg):
    if not ok:
        raise ValueError(msg)


def read_int(data, pos):
    return struct.unpack_from("<i", data, pos)[0]


def put(data, pos, value):
    struct.pack_into("<i", data, pos, value)


def data(p, i):
    e = p.exports[i]
    return memoryview(p.data)[e["off"]:e["off"] + e["size"]]


def entry(p, i):
    start = p.exports[i]["entry"]
    end = p.exports[i+1]["entry"] if i+1 < p.expcount else p.depoff
    return p.data[start:end]


def check_tables(p, stock, *, overhaul_host=False):
    require(p.names[:stock.namecount] == stock.names and
            p.imports[:stock.impcount] == stock.imports and
            p.expcount >= stock.expcount, "Incompatible name, import or export order.")
    require((p.ver, p.lic, p.engine, p.cooker) == (stock.ver, stock.lic, stock.engine, stock.cooker) and
            p.nameoff == stock.nameoff and p.flags_pos == stock.flags_pos and
            p.impoff < p.expoff < p.depoff <= p.hdrsize <= len(p.data) and
            (overhaul_host or p.data[p.flags_pos+48:p.flags_pos+64] == stock.data[stock.flags_pos+48:stock.flags_pos+64]),
            "Different package version or identity.")
    for start, base, n in ((p.nameoff, stock.nameoff, stock.impoff-stock.nameoff),
                           (p.impoff, stock.impoff, stock.expoff-stock.impoff),
                           (p.depoff, stock.depoff, stock.hdrsize-stock.depoff)):
        require(p.data[start:start+n] == stock.data[base:base+n], "Different name, import or dependency table.")
    ranges = []
    for i, e in enumerate(p.exports):
        if i < stock.expcount:
            a, b = entry(stock, i), entry(p, i)
            if a[:32] != b[:32] or a[40:] != b[40:]:
                raise ValueError("Different object metadata for " + stock.full_name(i+1))
        if e["size"]:
            start, end = e["off"], e["off"]+e["size"]
            if not p.hdrsize <= start < end <= len(p.data):
                raise ValueError("Invalid export range for " + p.full_name(i+1))
            ranges.append((start, end))
    ranges.sort()
    require(all(a[1] <= b[0] for a, b in zip(ranges, ranges[1:])), "Overlapping package data.")


def check_overhaul(host, stock):
    """An overhaul can recook its own GUID. Retain that GUID and its entire
    extension table. Require the complete retail prefix and export metadata."""
    check_tables(host, stock, overhaul_host=True)


def normalize_beta(pk, stock):
    """Repair only the known Beta 6 core's stale inline positions, in memory.

    The recook inserted a 25-byte name before serial data. Its audio and
    texture-cube bulk descriptors still point to their pre-insertion offsets.
    """
    pf = pk.flags_pos
    if (bytes(pk.data[pf+48:pf+64]).hex() != "2330a8fa04d0884015e08808dee8004f" or
            pk.names[stock.namecount:] != ["SkelMeshGUID"] or pk.expcount != stock.expcount or
            pk.imports != stock.imports or pk.hdrsize-stock.hdrsize != 25 or
            struct.unpack_from("<3i", pk.data, pf+64) != (1, stock.expcount, stock.namecount)):
        return 0
    check_overhaul(pk, stock)
    raw = bytearray(pk.data)
    put(raw, pf+72, pk.namecount)
    total = 0
    for i, e in enumerate(pk.exports):
        kind = pk.class_name(e)
        if kind not in ("YFMODResource_FEV", "YFMODResource_FSB", "TextureCube"):
            continue
        body = bytes(data(pk, i))
        pos = game.skel_probe.read_props(pk, body, 4)[1]
        for _ in range(1 if kind == "TextureCube" else 3):
            flags, _, size, prior = struct.unpack_from("<4i", body, pos)
            current = e["off"]+pos+16
            require(flags == 0 and 0 <= size <= len(body)-pos-16 and prior+25 == current,
                    "Unexpected Beta audio or texture data in "+pk.full_name(i+1))
            put(raw, current-4, current)
            pos += 16+size
            total += 1
    require(total == 159, "Unexpected Beta core layout.")
    pk.data = bytes(raw)
    return total


def relocate(p, i, offset):
    """Rewrite only the inline bulk offsets, leaving external texture cache references alone."""
    e = p.exports[i]
    old = e["off"]
    d = bytes(data(p, i))
    kind = p.class_name(e)
    if kind == "SkeletalMesh":
        mesh = game.skmesh.parse(p, d)
        assert game.skmesh.serialize(mesh, old) == d
        return game.skmesh.serialize(mesh, offset)
    if kind not in ("StaticMesh", "Texture2D", "TextureCube", "LightMapTexture2D",
                    "ShadowMapTexture2D", "YFMODResource_FEV", "YFMODResource_FSB", "YFMODResource_VSB"):
        return d
    out = bytearray(d)

    def bulk(pos):
        flags, count, size, original = struct.unpack_from("<4i", d, pos)
        if flags & 0x21:
            return pos+16
        assert size >= 0 and pos+16+size <= len(d)
        if original == old+pos+16:
            put(out, pos+12, offset+pos+16)
        else:
            assert not size and original in (-1, 0), (kind, pos, original)
        return pos+16+size

    if kind == "StaticMesh":
        bulk(game.fix.lugo_cap.parse(d, p.names)["rawtris"])
    else:
        pos = game.skel_probe.read_props(p, d, 4)[1]
        if kind.startswith("YFMODResource_"):
            for _ in range(3):
                pos = bulk(pos)
        else:
            pos = bulk(pos)
            if kind != "TextureCube":
                count = read_int(d, pos)
                assert 0 <= count <= 32
                pos += 4
                for _ in range(count):
                    pos = bulk(pos)+8
                assert pos <= len(d)
    return bytes(out)


def same(a, b, i):
    if a.exports[i]["size"] != b.exports[i]["size"]:
        return False
    if data(a, i) == data(b, i):
        return True
    if a.exports[i]["off"] == b.exports[i]["off"]:
        return False
    return relocate(a, i, b.exports[i]["off"]) == data(b, i)


def check_weapon_tables(p, stock):
    """Accept an art-only recook with a regenerated GUID after complete verification."""
    at = stock.flags_pos + 48
    guid = stock.data[at:at+16]
    name = Path(stock.path).name.lower()
    if p.data[at:at+16] == guid or not (name == "srgame.upk" or name.startswith("ygameinfo_")):
        return check_tables(p, stock)
    head = game.npc.original_header(p)
    require(head[:at]+guid+head[at+16:] == game.npc.original_header(stock),
            "The repacked weapon summary differs from retail.")
    # Alter only the in-memory copy. Do not relax identity checks on missions,
    # scripts or packages containing a new object table.
    p.data = p.data[:at]+guid+p.data[at+16:]
    check_tables(p, stock)
    art = 0
    for i,e in enumerate(p.exports):
        if same(p, stock, i):
            continue
        kind = p.class_name(e)
        key = p.full_name(i+1).upper()
        require(kind in ("Texture2D", "SkeletalMesh") and
                (key.startswith("WP_") or (kind=="Texture2D" and "_KNIFE_" in key)),
                "Changed non-weapon object in a repacked skin: "+key)
        relocate(p, i, e["off"])
        art += 1
    require(art, "A different package identity has no matching weapon changes.")


def appendix(p, stock):
    if p.expcount == stock.expcount and p.names == stock.names and p.imports == stock.imports:
        return ""
    if p.imports == stock.imports:
        extra = p.names[stock.namecount:]
        added = p.exports[stock.expcount:]
        kinds = [p.class_name(e) for e in added]
        if (Path(stock.path).name.casefold() == "srgame.upk" and tuple(extra) == PAUSE_NAMES and
                len(added) == 6 and p.expcount == 80214):
            return "pause"
        if (extra == ["FieldWalker", "FieldAdams", "FieldLugo"] and
                "MaterialInstanceConstant" in kinds and set(kinds) <= {"MaterialInstanceConstant", "Texture2D"} and
                all(p.full_name(i+1).upper().startswith("CH_PLAYER_") for i in range(stock.expcount, p.expcount))):
            return "flags"
        if extra == GLYPHS and kinds == ["Font", "Texture2D", "Texture2D"] and [e["name"] for e in added] == GLYPHS:
            return "glyphs"
        # Walker and Adams may each bring an independently fitted attachment.
        if not extra and any(kinds == unit * count
                             for unit in (["SkeletalMesh"], ["SkeletalMesh", "MorphTargetSet"])
                             for count in (1, 2)):
            return "storm"
    return "armour" if armour.recognized(p, stock) else "extended"


# Only rebase known references. In particular, compressed audio can contain
# incidental byte sequences identical to all of these name and object indices.
PAUSE_NAMES = ("A_AOP", "AOP", "m_isCooked", "AOP_bank04", "AO2_PauseAmbience",
               "m_ignoreSlomoPitch", "PauseMusicComponent")
PAUSE_EDITS = (13922, 13927)  # SetPause.Result (next field) and SetPause (script)
PAUSE_LAYOUT = "c79fe6b1c93045d00c83b157e827c1bba062aba2718710d4e3de97662f08a592"


def pause_layout(donor, stock):
    """Verify the field chain, script operands, property layout and FMOD headers.

    Ignore file offsets and the size/content of the actual sound banks. Keep
    the cooked resource properties and the exact compiled script pinned.
    """
    h = hashlib.sha256()

    def add(block):
        h.update(struct.pack("<I", len(block)))
        h.update(block)

    add(donor.data[stock.impoff:donor.impoff])
    for i in (*PAUSE_EDITS, *range(stock.expcount, donor.expcount)):
        row = entry(donor, i)
        add(row[:32]+row[40:])
        raw = data(donor, i)
        if i not in (80209, 80210):
            add(raw)
            continue
        pos = game.skel_probe.read_props(donor, raw, 4)[1]
        add(raw[:pos])
        for block in range(3):
            flags, count, size, offset = struct.unpack_from("<4i", raw, pos)
            require(flags == 0 and count == size and 0 <= size <= len(raw)-pos-16 and
                    (block != 0 or size > 0) and offset == donor.exports[i]["off"]+pos+16,
                    "Invalid inline pause audio in "+donor.full_name(i+1))
            pos += size+16
        add(raw[pos:])
    require(h.hexdigest() == PAUSE_LAYOUT, "Unknown pause audio or SetPause layout.")
    require(stock.expcount == 80208 and stock.namecount == 48053 and
            all(i in PAUSE_EDITS or same(donor, stock, i) for i in range(stock.expcount)),
            "Additional edits in the pause audio package cannot be safely renumbered.")


def pause_names(host, donor, stock):
    """Reuse only the verified cooked-property name common to both audio banks."""
    from upk import fstring
    require(tuple(donor.names[stock.namecount:]) == PAUSE_NAMES, 'Different pause resource names.')
    existing = {name.casefold() for name in host.names}
    table = bytearray()
    refs = {}
    added = []
    pos = stock.impoff
    for index, name in enumerate(PAUSE_NAMES, stock.namecount):
        text, end = fstring(donor.data, pos)
        end += 8
        require(text == name and end <= donor.impoff, 'Invalid pause name table.')
        row = donor.data[pos:end]
        pos = end
        if name.casefold() not in existing:
            refs[index] = host.namecount + len(added)
            table += row
            added.append(name)
            continue
        require(name == 'm_isCooked' and host.names.count(name) == 1 and
                sum(n.casefold() == name.casefold() for n in host.names) == 1,
                'These packages introduce duplicate object names.')
        ref = host.names.index(name)
        start = stock.impoff
        require(ref >= stock.namecount, 'Unexpected cooked property index.')
        for _ in range(stock.namecount, ref):
            start = fstring(host.data, start)[1] + 8
        require(host.data[start:start+len(row)] == row, 'Different cooked property flags.')
        refs[index] = ref
    require(pos == donor.impoff, 'Unexpected trailing pause names.')
    return table, refs, added


def pause_refs(host, donor, stock, names):
    """Return explicit patches for the two retail edits and the six new objects."""
    pause_layout(donor, stock)
    shift = host.expcount-stock.expcount
    patches = {}

    def fields(i, old, delta, offsets):
        for pos in offsets:
            require(read_int(data(donor, i), pos) == old, "Unexpected reference in "+donor.full_name(i+1))
            patches.setdefault(i, []).append((pos, old+delta))

    fields(13922, 80214, shift, [16])
    fields(13927, 80214, shift, [262, 275, 287, 372, 395, 424, 446, 533, 571, 580, 601, 622, 642])
    fields(13927, 80212, shift, [304, 556])
    fields(80209, 48055, names[48055]-48055, [4])    # FEV cooked property tag
    fields(80211, 48054, names[48054]-48054, [56])   # Cue's FEV file name
    fields(80211, 80210, shift, [28])
    fields(80211, 80211, shift, [92])
    fields(80211, 80213, shift, [120])
    fields(80212, 48058, names[48058]-48058, [107])  # Sound node property tag
    return patches


def verify_pause(result, host, donor, stock, patches):
    first = host.expcount
    table, _, added = pause_names(host, donor, stock)
    require(result.names == host.names+added and result.imports == host.imports and
            result.hdrsize-host.hdrsize == donor.hdrsize-stock.hdrsize-(donor.impoff-stock.impoff)+len(table) and
            not any(result.data[result.depoff:result.hdrsize]), "Unexpected pause table size.")
    for i in (*PAUSE_EDITS, *range(stock.expcount, donor.expcount)):
        j = i if i < stock.expcount else first+(i-stock.expcount)
        require(result.full_name(j+1) == donor.full_name(i+1) and
                result.class_name(result.exports[j]) == donor.class_name(donor.exports[i]),
                "Incorrect pause export identity.")
        # Round-trip bulk offsets with the destination's own property reader.
        raw = bytearray(relocate(result, j, donor.exports[i]["off"]))
        for pos, ref in patches.get(i, []):
            original = read_int(data(donor, i), pos)
            require(read_int(raw, pos) == ref, "Incorrect pause reference.")
            if original > stock.expcount:
                require(result.full_name(ref) == donor.full_name(original), "Invalid pause object reference.")
            else:
                require(result.names[ref] == donor.names[original], "Invalid pause name reference.")
            put(raw, pos, original)
        require(raw == data(donor, i), "Pause resource did not round-trip.")


def shared_table(host, donor, stock):
    """Keep one copy of an identical extension, even if the host adds more rows."""
    if (donor.expcount > host.expcount or donor.namecount > host.namecount or donor.impcount > host.impcount or
            host.names[:donor.namecount] != donor.names or host.imports[:donor.impcount] != donor.imports):
        return False
    for a, b, end, limit in ((donor.nameoff, host.nameoff, donor.impoff, host.impoff),
                            (donor.impoff, host.impoff, donor.expoff, host.expoff),
                            (donor.depoff, host.depoff, donor.hdrsize, host.hdrsize)):
        if end-a > limit-b or donor.data[a:end] != host.data[b:b+(end-a)]:
            return False
    for i in range(stock.expcount, donor.expcount):
        a, b = entry(host, i), entry(donor, i)
        if a[:32] != b[:32] or a[40:] != b[40:] or not same(host, donor, i):
            return False
    return True


def mission_padding(host, stock):
    """Count missing empty dependency records in Beta's recooked squad maps."""
    generation = struct.unpack_from("<3i", host.data, host.flags_pos+64)
    missing = 4*host.expcount-(host.hdrsize-host.depoff)
    if not missing and generation == (1, host.expcount, host.namecount):
        return 0
    check_overhaul(host, stock)
    require(host.names[stock.namecount:] == ["NULL"] and host.imports == stock.imports and
            generation == (1, stock.expcount, stock.namecount) and
            missing == 4*(host.expcount-stock.expcount) and
            all(host.class_name(e) == "SkeletalMeshSocket" for e in host.exports[stock.expcount:]),
            "Unsupported host dependency or generation table.")
    return missing


def flag_refs(host, donor, stock):
    """Move fitted uniform references past the campaign music table. Only touch
    typed material slots, cache names and the two texture lists in a material."""
    patches = {}
    old = stock.expcount
    shift = host.expcount-old
    linked = set()
    for i, e in enumerate(donor.exports):
        kind = donor.class_name(e)
        if i < old and (kind != "SkeletalMesh" or same(donor, stock, i)):
            continue
        raw = data(donor, i)
        fields, end = game.fix.walk_props(donor, raw, 4)
        def ref(pos, expected):
            value = read_int(raw, pos)
            if value <= old:
                return
            require(value <= donor.expcount and donor.class_name(donor.exports[value-1]) == expected,
                    "Bad fitted uniform reference in "+donor.full_name(i+1))
            linked.add(value)
            patches.setdefault(i, []).append((pos, value+shift))
        if i < old:
            mesh = game.skmesh.parse(donor, bytes(raw))
            for slot in range(len(mesh["materials"])):
                ref(end+32+4*slot, "MaterialInstanceConstant")
        elif kind == "Texture2D":
            for key, typ, pos, size, _ in fields:
                if key == "TextureFileCacheName":
                    idx = read_int(raw, pos)
                    require(typ == "NameProperty" and size == 8 and 0 <= idx < donor.namecount,
                            "Invalid fitted texture cache.")
                    if idx >= stock.namecount:
                        patches[i] = [(pos, idx+host.namecount-stock.namecount)]
        else:
            require(kind == "MaterialInstanceConstant" and read_int(raw, end) == read_int(raw, end+4) == 0,
                    "Unsupported fitted material.")
            for key, typ, pos, size, _ in fields:
                if key != "TextureParameterValues":
                    continue
                at = pos+4
                for _ in range(read_int(raw, pos)):
                    params, at = game.fix.walk_props(donor, raw, at)
                    for label, tag, value, length, _ in params:
                        if label == "ParameterValue":
                            require(tag == "ObjectProperty" and length == 4, "Unknown texture parameter.")
                            ref(value, "Texture2D")
                require(at == pos+size, "Incomplete texture parameters.")
            count = read_int(raw, end+32)
            require(0 < count < 100, "Invalid uniform expression table.")
            for pos in range(end+36, end+36+4*count, 4):
                ref(pos, "Texture2D")
    require(linked == set(range(old+1, donor.expcount+1)), "Unlinked fitted uniform objects.")
    return patches


def extend(host, donor, stock, kind, name):
    """Add the weapon HUD or an independent Walker/Adams storm accessory.

    Grow the tables into the first few serials. These are moved intact to the
    end of the file, keeping all other soundtrack and checkpoint offsets fixed.
    """
    old = stock.expcount
    count = donor.expcount-old
    if kind == "armour":
        return armour.extend(host, donor, stock, name)
    assert kind in ("glyphs", "storm", "pause", "flags")
    assert not any(host.data[host.depoff:host.hdrsize])
    padding = mission_padding(host, stock)
    assert not any(donor.data[donor.depoff:donor.hdrsize])
    names = donor.data[stock.impoff:donor.impoff]
    added_names = donor.namecount-stock.namecount
    if kind == "pause":
        names, name_refs, appended = pause_names(host, donor, stock)
        added_names = len(appended)
    else:
        require(not set(s.casefold() for s in donor.names[stock.namecount:]).intersection(
                s.casefold() for s in host.names), "These packages introduce duplicate object names.")
    require(struct.unpack_from("<4i", host.data, host.flags_pos+32) == (host.hdrsize, 0, 0, 0),
            "Unexpected generation table in "+name)
    shift = host.expcount-old
    patches = pause_refs(host, donor, stock, name_refs) if kind == "pause" else {}
    if kind == "flags":
        patches = flag_refs(host, donor, stock)
    extra = bytearray()
    rows = {}
    for i in range(old, donor.expcount):
        e = bytearray(entry(donor, i))
        rows[i] = len(extra)
        assert len(e) == (72 if kind == "pause" and i == old else 68)
        assert read_int(e, 0) <= old and read_int(e, 20) <= old
        if kind == "pause":
            if read_int(e, 12) >= stock.namecount:
                put(e, 12, name_refs[read_int(e, 12)])
            if read_int(e, 8) > old:
                put(e, 8, read_int(e, 8)+shift)
        if kind == "glyphs":
            assert read_int(e, 12) == stock.namecount+i-old
            put(e, 12, host.namecount+i-old)
            if i > old:
                assert read_int(e, 8) == old+1
                put(e, 8, host.expcount+1)
        extra += e
    inc = len(names)+len(extra)+4*count+padding
    require(host.hdrsize+inc < len(host.data), "Insufficient serial space for the new table.")
    buf = bytearray(host.data[:host.impoff])
    if host.chunks:
        buf[:host.nameoff] = game.npc.original_header(host)
    buf += names + host.data[host.impoff:host.depoff] + extra
    buf += bytes(4*(host.expcount+count)) + host.data[host.hdrsize+inc:]
    pf = host.flags_pos
    assert len(buf) == len(host.data) and read_int(buf, pf+64) == 1
    struct.pack_into("<2i", buf, pf+68, host.expcount, host.namecount)
    for at, delta in ((8, inc), (pf+4, added_names), (pf+12, count),
                      (pf+16, len(names)), (pf+24, len(names)), (pf+28, len(names)+len(extra)),
                      (pf+32, inc), (pf+68, count), (pf+72, added_names)):
        put(buf, at, read_int(buf, at)+delta)
    for i, e in enumerate(host.exports):
        if e["size"] and e["off"] < host.hdrsize+inc:
            require(host.class_name(e) in ("Enum", "Class", "AIFactoryEnums", "AnimNodeSequence", "YCC_Infantry") or
                    (name.casefold() == "srgame.upk" and i in (4, 5) and same(host, stock, i)),
                    "Cannot safely move "+host.full_name(i+1))
            put(buf, e["entry"]+len(names)+36, len(buf))
            buf += data(host, i)
    scarf = game.scarves
    if kind == "storm":
        assert name in scarf.FILES
        scarf._assert_roles(stock, name)
        step = 2 if name == scarf.ROAD else 1
        assert count in (step, 2*step)
        for index in range(old, donor.expcount, step):
            c, = [c for c in scarf.COMPS[name][:2] if scarf._obj(donor, c, "SkeletalMesh", 8) == index+1]
            assert donor.class_name(donor.exports[index]) == "SkeletalMesh"
            fields = [scarf._field(donor, c, "SkeletalMesh", 8)[1]]
            if step == 2:
                assert donor.class_name(donor.exports[index+1]) == "MorphTargetSet"
                fields.append(scarf._morph(donor, c))
            changes = []
            for n, pos in enumerate(fields, 1):
                assert read_int(donor.data, pos) == index+n
                changes.append((pos-donor.exports[c-1]["off"], index+n+shift))
            patches[c-1] = changes
    for i in range(old, donor.expcount):
        buf += bytes(-len(buf) % 16)
        payload = bytearray(relocate(donor, i, len(buf)))
        if kind == "glyphs" and i == old:
            fields = game.fix.walk_props(donor, payload, 4)[0]
            pos, = [o for key, _, o, length, _ in fields if key == "Textures" and length == 12]
            assert struct.unpack_from("<3i", payload, pos) == (2, old+2, old+3)
            struct.pack_into("<2i", payload, pos+4, host.expcount+2, host.expcount+3)
        elif kind == "storm" and donor.class_name(donor.exports[i]) == "MorphTargetSet":
            pos = scarf._field(donor, i+1, "BaseSkelMesh")[1]-donor.exports[i]["off"]
            assert read_int(payload, pos) == i
            put(payload, pos, i+shift)
        if kind in ("pause", "flags"):
            for pos, value in patches.get(i, []):
                put(payload, pos, value)
        put(buf, host.depoff+len(names)+rows[i]+36, len(buf))
        buf += payload
    return buf, len(names), patches


def _storm_pair(stock, layers, output, name):
    """Fit two independent storm attachments before shifting them past an expanded map."""
    scarf = game.scarves
    roles = scarf.COMPS[name][:2]  # Walker, Adams
    step = 2 if name == scarf.ROAD else 1
    by_role = {}
    for layer in layers:
        require(layer.expcount == stock.expcount + step,
                "Expected one storm accessory per character.")
        owners = [c for c in roles if scarf._obj(layer, c, "SkeletalMesh", 8) == stock.expcount+1]
        require(len(owners) == 1 and owners[0] not in by_role,
                "Two storm accessories need distinct squad members.")
        by_role[owners[0]] = layer
    # Reuse the ordinary two-layer verifier. The outer extend() then remaps
    # both mesh references and, in Chapter 9, their matching morph targets.
    with tempfile.TemporaryDirectory(dir=output.parent, prefix=".storm_") as tmp:
        stage = Path(tmp)/name
        merge(stock, [by_role[c] for c in roles], stage, name)
        combined = Package(stage)
        require(not combined.chunks and appendix(combined, stock) == "storm" and
                combined.expcount == stock.expcount + 2*step,
                "The combined storm attachment table did not verify.")
        return combined


def _priority(p):
    return {"primary": 2, "bundle": 0, "stock textures": -1}.get(getattr(p, "role", ""), 1)


def _lower_priority(stock, i, donor, other):
    # Never use load order to decide between two real model, gameplay or
    # script edits. Stock-detail packs can only yield on a texture collision.
    kind = stock.class_name(stock.exports[i])
    if getattr(donor, "role", "") == "stock textures":
        return kind == "Texture2D" and _priority(other) > -1
    if getattr(donor, "role", "") != "bundle" or getattr(other, "role", "") != "primary":
        return False
    key = stock.full_name(i+1).upper()
    return ((kind in ("Texture2D", "SkeletalMesh", "StaticMesh") and key.startswith("WP_"))
            or (kind in ("YFMODResource_FEV", "YFMODResource_FSB", "YFMODResource_VSB")
                and key.startswith("A_WEAPON")))


class Conflict(ValueError):
    def __init__(self, message, *owners):
        super().__init__(message)
        self.parts = sorted({idx for p in owners for idx in getattr(p, "parts", ())})


def _weapon_asset(key, typ, squad):
    """Explicit precedence for art only. Never resolve scripts by list order."""
    if key.startswith("WP_"):
        return typ in ("Texture2D", "SkeletalMesh", "StaticMesh", "SkeletalMeshSocket", "AnimSequence")
    if key.startswith(("A_WEAPON", "A_GRENADES.")):
        return typ in ("YFMODResource_FEV", "YFMODResource_FSB", "YFMODResource_VSB")
    if key.startswith("UI_FONTS.") and "WEAPONICONS" in key:
        return typ in ("Texture2D", "Font")
    if squad and key.startswith("CH_PLAYER_"):
        return typ in ("Texture2D", "SkeletalMesh")
    return typ == "Texture2D" and "_KNIFE_" in key


def _weapon_font(host, donor, base, i):
    """Preserve additional pages, including AO2's MP pages, at their own indices."""
    def split(p):
        raw = bytes(data(p, i))
        fields = game.fix.walk_props(p, raw, 4)[0]
        at, = [o for k, _, o, n, _ in fields if k == "Characters" and n == 4+256*21]
        pos, = [o for k, _, o, n, _ in fields if k == "Textures" and n == 4+4*read_int(raw, o)]
        count = read_int(raw, pos)
        require(read_int(raw, at) == 256 and 2 <= count <= 16, "Incompatible weapon font.")
        pages = struct.unpack_from("<%di" % count, raw, pos+4)
        require(all(0 < x <= p.expcount and p.class_name(p.exports[x-1]) == "Texture2D"
                    for x in pages), "Invalid weapon icon pages.")
        return raw, at+4, pages
    a, start, pages = split(base)
    b, offset, existing = split(host)
    c, src, selected = split(donor)
    end = start+256*21
    require(pages == selected == existing[:len(pages)] and src == start and
            a[:start] == c[:src] and a[end:] == c[end:], "The weapon pack remaps the HUD pages.")
    out = bytearray(b)
    for j in range(0, 256*21, 21):
        glyph = c[src+j:src+j+21]
        if glyph != a[start+j:start+j+21]:
            require(glyph[16] < len(selected) and b[offset+j+16] < len(pages),
                    "The weapon pack and overhaul need the same added icon slot.")
            out[offset+j:offset+j+21] = glyph
    return out


def merge(stock, packages, output, name, *, overhaul=None):
    if overhaul:
        # The first input is always the selected base, even if a weapon pack
        # adds a larger name table. Keep the overhaul's GUID and scripts.
        host, donor = packages
        check_overhaul(host, stock)
        if name.casefold() == "srgame.upk":
            normalize_beta(host, stock)
        if overhaul in ("base textures", "campaign textures"):
            check_overhaul(donor, stock)
            require(not appendix(donor, stock), "The second base package adds objects.")
        else:
            check_weapon_tables(donor, stock)
        tables = ("", "armour") if overhaul == "armour" else ("", "glyphs", "storm")
        require(appendix(donor, stock) in tables,
                "Cannot safely remap this pack's extra objects onto the overhaul.")
    else:
        for p in packages:
            check_weapon_tables(p, stock)
        packages.sort(key=lambda p: (appendix(p, stock) == "extended", p.expcount, p.namecount, _priority(p)), reverse=True)
    host, *donors = packages
    kinds = [(p, appendix(p, stock)) for p in donors if appendix(p, stock)
             and not (name.casefold() == "srgame.upk" and shared_table(host, p, stock))]
    if name.casefold() == "srgame.upk" and sorted(k for p, k in kinds) == ["glyphs", "pause"]:
        # The pause script and HUD font were both compiled against retail.
        # Resolve references independently, verifying the intermediate package
        # before relocating the glyphs and their texture references a second time.
        audio, = (p for p, k in kinds if k == "pause")
        with tempfile.TemporaryDirectory(dir=output.parent, prefix=".core_") as tmp:
            stage = Path(tmp)/name
            merge(stock, [host, audio], stage, name)
            combined = Package(stage)
            combined.role = getattr(host, "role", "")
            combined.parts = getattr(host, "parts", [])
            combined.pause_source = audio
            return merge(stock, [combined]+[p for p in donors if p is not audio], output, name)
    if (name in game.scarves.FILES and appendix(host, stock) == "extended" and
            len(kinds) == 2 and all(k == "storm" for _, k in kinds)):
        pair = [p for p, _ in kinds]
        combined = _storm_pair(stock, pair, output, name)
        donors = [combined] + [p for p in donors if p not in pair]
        kinds = [(combined, "storm")]
    for donor, kind in kinds:
        if kind == "extended":
            raise Conflict("These mods add different object tables that cannot be safely renumbered.", host, donor)
    if len(kinds) > 1:
        raise Conflict("Multiple additions require different object tables.", *(p for p, _ in kinds))
    if kinds:
        donor, kind = kinds[0]
        try:
            buf, adjust, patches = extend(host, donor, stock, kind, name)
        except Exception as exc:
            raise Conflict(str(exc) or "Unsupported appended objects.", host, donor) from exc
    else:
        buf, adjust, patches = bytearray(host.data), 0, {}
    if host.chunks and not kinds:
        buf[:host.nameoff] = game.npc.original_header(host)
    # An expanded host may already own an object. Never displace that edit
    # unless the incoming change has explicit and verified precedence.
    edits = {}
    fonts = {}
    donors.sort(key=_priority, reverse=True)
    for donor in donors:
        for i in range(stock.expcount):
            try:
                if same(donor, stock, i):
                    continue
                other = edits.get(i, host)
                rebased = kinds and donor is kinds[0][0] and i in patches
                typ = stock.class_name(stock.exports[i]) if overhaul else None
                key = stock.full_name(i+1).upper() if overhaul else None
                if overhaul in ("base textures", "campaign textures"):
                    require(typ == "Texture2D", "The duplicate base package also changes "+key)
                    # Keep the gameplay build's fitted squad textures with its
                    # meshes. A selected squad replaces that art in the next pass.
                    if (overhaul == "campaign textures" and key.startswith("CH_PLAYER_")
                            and not same(host, stock, i)):
                        continue
                if overhaul == "armour" and typ in ("YSeqAct_AIFactory", "StaticMeshComponent",
                                                     "YStaticMeshComponent", "YPawn_Lugo"):
                    # Rebuild the cap adjustment from the host after the armour.
                    continue
                asset = (overhaul and overhaul not in ("base textures", "campaign textures") and
                         _weapon_asset(key, typ, overhaul != "weapon"))
                if overhaul == "enemies":
                    asset = typ in ("SkeletalMesh", "StaticMesh", "Texture2D")
                    require(asset, "Unexpected non-model change to "+key)
                if not asset and not rebased and same(other, donor, i):
                    continue
                if overhaul and typ == "Font" and asset:
                    fonts[i] = _weapon_font(host, donor, stock, i)
                if not asset and (i in edits or not same(host, stock, i)):
                    if _lower_priority(stock, i, donor, other):
                        continue
                    if not _lower_priority(stock, i, other, donor):
                        owner = getattr(other, "pause_source", other) if i in PAUSE_EDITS else other
                        raise Conflict(stock.full_name(i+1)+" - both mods change this object", owner, donor)
                buf += bytes(-len(buf) % 16)
                payload = fonts[i] if i in fonts else bytearray(relocate(donor, i, len(buf)))
                if kinds and donor is kinds[0][0]:
                    for pos, value in patches.get(i, []):
                        put(payload, pos, value)
                struct.pack_into("<2i", buf, host.exports[i]["entry"]+adjust+32, len(payload), len(buf))
                buf += payload
                edits[i] = donor
            except Conflict:
                raise
            except Exception as exc:
                raise ValueError(stock.full_name(i+1) + " - " + (str(exc) or "unsupported export layout")) from exc
    require(len(buf) < 2**31, "The combined package exceeds the engine size limit.")
    output.write_bytes(buf)
    result = Package(output)
    assert not result.chunks and result.data == buf
    check_tables(result, host)
    for i in range(host.expcount):
        if i in edits:
            donor = edits[i]
            payload = fonts[i] if i in fonts else bytearray(relocate(donor, i, result.exports[i]["off"]))
            if kinds and donor is kinds[0][0]:
                for pos, value in patches.get(i, []):
                    put(payload, pos, value)
            assert data(result, i) == payload
        else:
            assert data(result, i) == data(host, i)
    if kinds:
        donor, kind = kinds[0]
        assert result.expcount-host.expcount == donor.expcount-stock.expcount
        for i in range(result.expcount-host.expcount):
            a, b = stock.expcount+i, host.expcount+i
            assert result.full_name(b+1) == donor.full_name(a+1)
            if kind == "flags":
                raw = bytearray(relocate(result, b, donor.exports[a]["off"]))
                for pos, value in patches.get(a, []):
                    original = read_int(data(donor, a), pos)
                    require(read_int(raw, pos) == value, "Lost a fitted squad reference.")
                    if donor.class_name(donor.exports[a]) == "Texture2D":
                        assert result.names[value] == donor.names[original]
                    else:
                        assert result.full_name(value) == donor.full_name(original)
                    put(raw, pos, original)
                assert raw == data(donor, a)
            elif result.class_name(result.exports[b]) in ("Texture2D", "SkeletalMesh"):
                assert relocate(result, b, donor.exports[a]["off"]) == data(donor, a)
        if kind == "armour":
            armour.verify(result, host, donor, stock)
        elif kind == "pause":
            verify_pause(result, host, donor, stock, patches)
    return len(edits)


def job(item):
    name = NAMES.get(item["name"].casefold(), item["name"])
    require(Path(name).name == name and name.lower().endswith(".upk"), "Invalid package name.")
    out = Path(item["output"]).resolve()
    require(out.suffix.casefold() == ".upk" and STAGING in out.parents,
            "Expected a UPK in a private staging folder.")
    require(not out.is_relative_to(game.npc.GAME / "SRGame"), "Refusing to change live files.")
    parts = {}
    origins = {}
    for index, src in enumerate(item["parts"]):
        path = Path(src).resolve(strict=True)
        require(STAGING in path.parents and path.is_file() and path.stat().st_nlink == 1,"Expected an isolated source package.")
        digest = game.sha(path)
        parts.setdefault(digest, path)
        origins.setdefault(digest, []).append(index)
    require(parts, "No package inputs.")
    out.parent.mkdir(exist_ok=True, parents=True)
    with tempfile.TemporaryDirectory(dir=out.parent, prefix=".overlay_") as tmp:
        dest = Path(tmp)/name
        if len(parts) == 1:
            first = next(iter(parts.values()))
            if out != first:
                shutil.copyfile(first, dest)
                assert game.sha(dest) == next(iter(parts))
            else:
                return 0
            count = 0
        else:
            require(name in retails, "No verified retail baseline for this package.")
            base = Path(item["base"]).resolve() if item.get("base") else retail(name, False).resolve()
            require(base != out, "The retail baseline is read only.")
            if base == retail(name, False).resolve():
                stock = game.npc.retail(name)
            else:
                with base.open("rb") as stream:
                    require(hashlib.file_digest(stream, "sha1").hexdigest() == retails[name][1],
                            "The supplied baseline differs from retail.")
                stock = Package(base)
            roles = {Path(item[k]).resolve(strict=True): k for k in ("bundle", "primary") if k in item}
            require(not roles or (len(roles) == 2 and set(roles).issubset(parts.values())),
                    "Invalid weapon layer selection.")
            packages = []
            for digest, path in parts.items():
                package = Package(path)
                package.parts = origins[digest]
                package.role = "stock textures" if digest in LOW else roles.get(path, "")
                packages.append(package)
            count = merge(stock, packages, dest, name)
        os.replace(dest, out)
        return count


def weapon_layer(folder, slot, mode):
    """Read a selected set from an isolated directory, preserving base routes."""
    from locale_merge import overhaul_labels
    from ini_merge import PAIRS
    import stock
    import squad_cap
    root = Path(folder).absolute()
    require(((slot in ("Weapons", "Bundle") and mode in ("weapon", "look", "lugo")) or
             (slot, mode) in (("Armour", "armour"), ("Enemies", "enemies"))) and
            root.resolve(strict=True) == root and STAGING in root.parents, "Expected a private weapon stage.")
    base = root/"SRGame"
    src = root/slot/"SRGame"
    require(base.resolve(strict=True) == base and src.resolve(strict=True) == src, "Invalid weapon directories.")
    known = {"Localization/INT/SRGame.int", "Generated/INT/SRGame.int"}
    if slot == "Weapons":
        for cfg, runtime in PAIRS.items():
            known.update(("Config/"+cfg, "Config/"+runtime, "Generated/Config/"+runtime))
    known = {k.casefold() for k in known}
    staged = {}
    for f in base.rglob("*.upk"):
        staged.setdefault(f.name.casefold(), []).append(f)
    donors = {}
    for f in src.rglob("*"):
        if not f.is_file():
            continue
        require(f.resolve() == f and f.stat().st_nlink == 1, "Invalid weapon input.")
        if f.suffix.casefold() != ".upk":
            require(f.relative_to(src).as_posix().casefold() in known,
                    "Unsupported extra file in a weapon layer: "+f.name)
            continue
        k = f.name.casefold()
        require(k not in donors, "Duplicate weapon package "+f.name)
        donors[k] = f
    require("srgame.upk" in donors or mode == "enemies" and donors, "Missing weapon core.")
    for n, (k, donor) in enumerate(sorted(donors.items()), 1):
        name = NAMES.get(k, donor.name)
        print("PROGRESS", n, len(donors), name, flush=True)
        requested = base/donor.relative_to(src)
        candidates = staged.get(k, [])
        host = candidates[0] if candidates else None
        if len(candidates) > 1:
            # Beta v6 ships its MP lobby artwork in CookedPCConsole and
            # campaign chapter artwork in a second Lobby.upk under DLC1.
            main = [p for p in candidates if p.parent == root/game.COOK]
            dlc = [p for p in candidates if (root/game.DLC) in p.parents]
            require(len(main) == len(dlc) == 1 and len(candidates) == 2 and name in retails and
                    all(p.resolve() == p and p.stat().st_nlink == 1 for p in candidates),
                    "Ambiguous overhaul copies of "+name)
            host = main[0]
            with tempfile.TemporaryDirectory(dir=root, prefix=".base_") as tmp:
                out = Path(tmp)/name
                merge(stock.stock(name), [Package(host), Package(dlc[0])], out, name, overhaul="base textures")
                os.replace(out, host)
                dlc[0].unlink()
        # A separately routed cooked package must have no shadow copy in DLC1.
        dest = requested if not host or requested.parent == root/game.COOK else host
        require(dest.resolve() == dest and (not host or host.resolve() == host and host.stat().st_nlink == 1),
                "Invalid staged weapon output.")
        dest.parent.mkdir(parents=True, exist_ok=True)
        try:
            if not host:
                os.replace(donor, dest)
            elif game.sha(host) != game.sha(donor):
                require(name in retails, "No verified original for this shared package.")
                with tempfile.TemporaryDirectory(dir=root, prefix=".weapon_") as tmp:
                    out = Path(tmp)/name
                    count = merge(stock.stock(name), [Package(host), Package(donor)], out, name, overhaul=mode)
                    print("Verified", count, "changes in", name, flush=True)
                    os.replace(out, dest)
                if dest != host:
                    host.unlink()
            elif dest != host:
                os.replace(host, dest)
            if mode in ("lugo", "armour") and (name in game.targets or k == "srgame.upk"):
                squad_cap.apply(dest)
        except Exception as exc:
            raise ValueError(name+" - "+(str(exc) or "Cannot verify the combined weapon package.")) from exc
    overhaul_labels(base, src)


if __name__ == "__main__" and sys.argv[1:2] == ["--overhaul"]:
    try:
        weapon_layer(*sys.argv[2:])
    except Exception as exc:
        sys.exit(str(exc) or "Could not verify this weapon layer.")
elif __name__ == "__main__":
    requests = json.loads(Path(sys.argv[1]).read_text(encoding="utf-8-sig"))
    for n, item in enumerate(requests, 1):
        print("PROGRESS", n, len(requests), item["name"], flush=True)
        try:
            job(item)
        except Exception as exc:
            parts = getattr(exc, "parts", [])
            prefix = "[parts="+",".join(map(str, parts))+"] " if parts else ""
            sys.exit(prefix + item["name"] + " - " + (str(exc) or "package validation failed"))
