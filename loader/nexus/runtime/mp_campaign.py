"""Apply campaign MP Guns and carry across any selected multiplayer weapon art."""
from collections import Counter
from pathlib import Path
import os
import struct
import sys
import tempfile

from mp_overlay import CORE, HUD, apply, check_pack, game, mp, package_path, private_stage
from overlay_merge import Package, check_tables, data, require, same
from mp_tables import _append

OFFLINE = "YGAMEINFO_OFFLINE_CONTENT_SF.upk"
KINDS = mp.ART


def identity(pk, x):
    return pk.class_name(pk.exports[x-1]), pk.full_name(x)


def content(pk, x):
    # The package-local network index belongs to the destination.
    fields = mp.layout(pk, x)
    names, objects, raw = mp._canon(pk, x, *fields[:3])
    return (names, objects, raw[4:]), fields


def mesh_slots(previous, current, old, payload, stock, x, key):
    # Field Conditions repeats a material in slots that the retail MP mesh
    # leaves empty or omits. Only a verified campaign block can reach this
    # point. Require the donor's exact retail layout and the same sockets
    # and materials on both sides. Never import another package's indices.
    message = "Incompatible MP references in "+key[1]
    require(key[0] == "SkeletalMesh" and payload[1] == content(stock, x)[0][1], message)
    local = {"None": 0}
    for name, pos in zip(previous[1], current, strict=True):
        index = mp._i32(old, pos)
        require(local.setdefault(name, index) == index, message)
    require(set(payload[1]) - {"None"} == set(local) - {"None"}, message)
    return [local[name] for name in payload[1]]


def transplant(core, donor, stock, output, overhaul=False):
    """Replace only matching MP assets edited by the selected pack.

    Keep the campaign's classes, object graph, material bindings, audio event
    definitions, sockets, network indices and existing table positions.
    """
    check_pack(donor, stock, overhaul)
    added = mp.existing_exports(core)
    require(added, "No verified campaign MP weapons in the staged core.")
    targets = {}
    for index in added:
        key = identity(core, index)
        if key[0] in KINDS:
            require(key not in targets, "Ambiguous campaign asset "+key[1])
            targets[key] = index
    incoming = {}
    for i in range(stock.expcount):
        key = identity(stock, i+1)
        if key in targets and not same(donor, stock, i):
            require(key not in incoming, "Ambiguous multiplayer asset "+key[1])
            incoming[key] = i+1
    if not incoming:
        return Counter()
    raw = bytearray(core.data)
    lookup = {s:i for i,s in enumerate(core.names)}
    changed = {}
    counts = Counter()
    for key, x in incoming.items():
        t = targets[key]
        payload, (names, refs, bulk, tfc) = content(donor, x)
        previous, (_, current, _, _) = content(core, t)
        if payload == previous:
            continue
        require(all(0 <= a and 0 < n and a+n <= mp._tfc_size() for a,n in tfc),
                "Invalid texture cache range in "+key[1])
        old, new = mp._serial(core, t), mp._serial(donor, x)
        # Use the campaign's existing signed object references, not the same
        # numeric indices from a separate multiplayer package.
        blob = bytearray(new)
        blob[:4] = old[:4]
        for pos in names:
            name = donor.names[mp._i32(new, pos)]
            require(name in lookup, "Missing campaign name "+name+" in "+key[1])
            struct.pack_into("<i", blob, pos, lookup[name])
        if previous[1] == payload[1]:
            indices = [mp._i32(old, pos) for pos in current]
        else:
            indices = mesh_slots(previous, current, old, payload, stock, x, key)
        for pos, index in zip(refs, indices, strict=True):
            struct.pack_into("<i", blob, pos, index)
        offset = (len(raw)+15) & ~15
        for pos in bulk:
            struct.pack_into("<i", blob, pos, offset+pos+4)
        require(_append(raw, core, t, blob) == offset, "Unexpected MP asset alignment")
        changed[t] = payload
        counts[key[0]] += 1
    output.write_bytes(raw)
    del raw
    result = Package(output)
    check_tables(result, core)
    assert result.expcount == core.expcount
    for i in range(core.expcount):
        if i+1 in changed:
            assert content(result, i+1)[0] == changed[i+1], result.full_name(i+1)
            assert data(result, i)[:4] == data(core, i)[:4]
        else:
            assert data(result, i) == data(core, i), result.full_name(i+1)
    return counts


def run(path, mode=""):
    require(mode in ("", "--overhaul", "--existing"), "Unknown MP campaign mode.")
    overhaul = bool(mode)
    root = private_stage(path)
    for leaf in (CORE, HUD):
        require(package_path(root, leaf) == root/game.COOK/leaf,
                "Misplaced campaign startup file "+leaf)
    # Includes full validation of the 359 imported exports, CDO references
    # and weapon icons before applying any selected multiplayer appearance.
    offline = package_path(root, OFFLINE)
    has_offline = offline.is_file()
    report = apply(root, overhaul=overhaul, reuse_only=mode == "--existing",
                   total=4 if has_offline else 3)
    if report is None:
        return ["Overhaul has no integrated MP campaign. Keeping its weapon set."]
    if has_offline:
        print("PROGRESS 4 4 Checking selected multiplayer weapons", flush=True)
        core = root/game.COOK/CORE
        with tempfile.TemporaryDirectory(dir=root, prefix=".campaign_") as temp:
            output = Path(temp)/CORE
            counts = transplant(Package(core), Package(offline), game.npc.retail(OFFLINE), output, overhaul)
            if counts:
                os.replace(output, core)
            report.append("Selected MP assets verified: "+str(dict(counts)))
    return report


if __name__ == "__main__":
    try:
        for line in run(*sys.argv[1:]):
            print(line, flush=True)
    except Exception as exc:
        sys.exit("MP Guns - "+(str(exc) or "campaign package verification failed"))
