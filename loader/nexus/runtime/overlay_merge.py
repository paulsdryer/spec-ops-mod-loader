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


def check_tables(p, stock):
    require(p.names[:stock.namecount] == stock.names and
            p.imports[:stock.impcount] == stock.imports and
            p.expcount >= stock.expcount, "Incompatible name, import or export order.")
    require((p.ver, p.lic, p.engine, p.cooker) == (stock.ver, stock.lic, stock.engine, stock.cooker) and
            p.nameoff == stock.nameoff and p.flags_pos == stock.flags_pos and
            p.impoff < p.expoff < p.depoff <= p.hdrsize <= len(p.data) and
            p.data[p.flags_pos+48:p.flags_pos+64] == stock.data[stock.flags_pos+48:stock.flags_pos+64],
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
        if extra == GLYPHS and kinds == ["Font", "Texture2D", "Texture2D"] and [e["name"] for e in added] == GLYPHS:
            return "glyphs"
        # Walker and Adams may each bring an independently fitted attachment.
        if not extra and any(kinds == unit * count
                             for unit in (["SkeletalMesh"], ["SkeletalMesh", "MorphTargetSet"])
                             for count in (1, 2)):
            return "storm"
    return "armour" if armour.recognized(p, stock) else "extended"


def extend(host, donor, stock, kind, name):
    """Add the weapon HUD or an independent Walker/Adams storm accessory.

    Grow the tables into the first few serials. These are moved intact to the
    end of the file, keeping all other soundtrack and checkpoint offsets fixed.
    """
    old = stock.expcount
    count = donor.expcount-old
    if kind == "armour":
        return armour.extend(host, donor, stock, name)
    assert kind in ("glyphs", "storm")
    assert not any(host.data[host.depoff:host.hdrsize])
    assert host.hdrsize-host.depoff == 4*host.expcount
    assert not any(donor.data[donor.depoff:donor.hdrsize])
    names = donor.data[stock.impoff:donor.impoff]
    assert not set(donor.names[stock.namecount:]).intersection(host.names)
    shift = host.expcount-old
    extra = bytearray()
    for i in range(old, donor.expcount):
        e = bytearray(entry(donor, i))
        assert len(e) == 68 and read_int(e, 0) <= old and read_int(e, 20) <= old
        if kind == "glyphs":
            assert read_int(e, 12) == stock.namecount+i-old
            put(e, 12, host.namecount+i-old)
            if i > old:
                assert read_int(e, 8) == old+1
                put(e, 8, host.expcount+1)
        extra += e
    inc = len(names)+len(extra)+4*count
    buf = bytearray(host.data[:host.impoff])
    buf += names + host.data[host.impoff:host.depoff] + extra
    buf += bytes(4*(host.expcount+count)) + host.data[host.hdrsize+inc:]
    pf = host.flags_pos
    assert len(buf) == len(host.data) and read_int(buf, pf+64) == 1
    for at, delta in ((8, inc), (pf+4, donor.namecount-stock.namecount), (pf+12, count),
                      (pf+16, len(names)), (pf+24, len(names)), (pf+28, len(names)+len(extra)),
                      (pf+32, inc), (pf+68, count), (pf+72, donor.namecount-stock.namecount)):
        put(buf, at, read_int(buf, at)+delta)
    for i, e in enumerate(host.exports):
        if e["size"] and e["off"] < host.hdrsize+inc:
            assert host.class_name(e) in ("Enum", "Class", "AIFactoryEnums", "AnimNodeSequence", "YCC_Infantry")
            put(buf, e["entry"]+len(names)+36, len(buf))
            buf += data(host, i)
    patches = {}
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
        put(buf, host.depoff+len(names)+68*(i-old)+36, len(buf))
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


def merge(stock, packages, output, name):
    for p in packages:
        check_weapon_tables(p, stock)
    packages.sort(key=lambda p: (appendix(p, stock) == "extended", p.expcount, p.namecount, _priority(p)), reverse=True)
    host, *donors = packages
    kinds = [(p, appendix(p, stock)) for p in donors if appendix(p, stock)]
    if (name in game.scarves.FILES and appendix(host, stock) == "extended" and
            len(kinds) == 2 and all(k == "storm" for _, k in kinds)):
        pair = [p for p, _ in kinds]
        combined = _storm_pair(stock, pair, output, name)
        donors = [combined] + [p for p in donors if p not in pair]
        kinds = [(combined, "storm")]
    require(len(kinds) <= 1 and all(k != "extended" for p, k in kinds),
            "These packages add incompatible object tables.")
    if kinds:
        donor, kind = kinds[0]
        buf, adjust, patches = extend(host, donor, stock, kind, name)
    else:
        buf, adjust, patches = bytearray(host.data), 0, {}
    if host.chunks and not (kinds and kinds[0][1] == "armour"):
        buf[:host.nameoff] = game.npc.original_header(host)
    # An expanded host may already own an object. Never displace that edit
    # unless the incoming change has explicit and verified precedence.
    edits = {}
    donors.sort(key=_priority, reverse=True)
    for donor in donors:
        for i in range(stock.expcount):
            try:
                if same(donor, stock, i):
                    continue
                other = edits.get(i, host)
                if same(other, donor, i):
                    continue
                if i in edits or not same(host, stock, i):
                    if _lower_priority(stock, i, donor, other):
                        continue
                    if not _lower_priority(stock, i, other, donor):
                        raise ValueError("both mods change this object")
                buf += bytes(-len(buf) % 16)
                payload = bytearray(relocate(donor, i, len(buf)))
                if kinds and donor is kinds[0][0]:
                    for pos, value in patches.get(i, []):
                        put(payload, pos, value)
                struct.pack_into("<2i", buf, host.exports[i]["entry"]+adjust+32, len(payload), len(buf))
                buf += payload
                edits[i] = donor
            except Exception as exc:
                raise ValueError(stock.full_name(i+1) + " - " + (str(exc) or "unsupported export layout")) from exc
    output.write_bytes(buf)
    result = Package(output)
    assert not result.chunks and result.data == buf
    check_tables(result, host)
    for i in range(host.expcount):
        if i in edits:
            donor = edits[i]
            payload = bytearray(relocate(donor, i, result.exports[i]["off"]))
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
            if result.class_name(result.exports[b]) in ("Texture2D", "SkeletalMesh"):
                assert relocate(result, b, donor.exports[a]["off"]) == data(donor, a)
        if kind == "armour":
            armour.verify(result, host, donor, stock)
    return len(edits)


def job(item):
    name = NAMES.get(item["name"].casefold(), item["name"])
    require(Path(name).name == name and name.lower().endswith(".upk"), "Invalid package name.")
    out = Path(item["output"]).resolve()
    require(out.suffix.casefold() == ".upk" and STAGING in out.parents,
            "Expected a UPK in a private staging folder.")
    require(not out.is_relative_to(game.npc.GAME / "SRGame"), "Refusing to change live files.")
    parts = {}
    for src in item["parts"]:
        path = Path(src).resolve(strict=True)
        require(STAGING in path.parents and path.is_file() and path.stat().st_nlink == 1,"Expected an isolated source package.")
        parts.setdefault(game.sha(path), path)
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
                package.role = "stock textures" if digest in LOW else roles.get(path, "")
                packages.append(package)
            count = merge(stock, packages, dest, name)
        os.replace(dest, out)
        return count


if __name__ == "__main__":
    requests = json.loads(Path(sys.argv[1]).read_text(encoding="utf-8-sig"))
    for n, item in enumerate(requests, 1):
        print("PROGRESS", n, len(requests), item["name"], flush=True)
        try:
            job(item)
        except Exception as exc:
            sys.exit(item["name"] + " - " + (str(exc) or "package validation failed"))
