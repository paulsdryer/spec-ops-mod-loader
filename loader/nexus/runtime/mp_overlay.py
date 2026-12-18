"""Apply the verified Regular MP Guns package edits to a loader stage."""
from pathlib import Path
import os
import struct
import sys
import tempfile

if not __debug__:
    raise RuntimeError("The MP Guns verifier requires Python assertions.")

from overlay_merge import STAGING, Package, check_weapon_tables, data, game, require
import mp_guns as mp
from skel_probe import read_props
from stock import GAME, original_header
from mp_tables import _append

CORE = "SRGame.upk"
HUD = "Startup_INT.upk"
PRIVATE = "UI_HUD.Icons.WeaponGlyphs_HiRes"
OWNERS = ("Default__YWeapon", "Default__YArsenalManager")


def package_path(root, filename):
    overrides = list((root / game.DLC).rglob(filename))
    require(len(overrides) <= 1, "Multiple staged overrides for " + filename)
    path = overrides[0] if overrides else root / game.COOK / filename
    require(path.resolve() == path and path.is_relative_to(root), "The staging path leaves the loader folder.")
    return path


def package(path):
    stock = game.npc.retail(path.name)
    if not path.is_file():
        return stock
    current = Package(path)
    check_weapon_tables(current, stock)
    return current


def prop(pk, i, key):
    raw = bytes(data(pk, i))
    fields, _ = mp._tags(pk, raw, 4)
    tag, = [t for t in fields if t["name"] == key]
    return raw[tag["val"]:tag["end"]]


def font(pk, name):
    i, = [j for j, e in enumerate(pk.exports)
          if e["name"] == name.split(".")[-1] and pk.full_name(j+1) == name]
    pages = prop(pk, i, "Textures")
    assert struct.unpack_from("<i", pages)[0] == 2
    pixels = []
    for ref in struct.unpack_from("<2i", pages, 4):
        d = bytes(data(pk, ref-1))
        _, start = read_props(pk, d, 4)
        assert struct.unpack_from("<i", d, start+16)[0] == 1
        flags, count, size, off = struct.unpack_from("<4i", d, start+20)
        assert flags == 0 and count == size and off == pk.exports[ref-1]["off"]+start+36
        pixels.append(d[start+36:start+36+size])
    return prop(pk, i, "Characters"), pixels


def shared_font(core, hud):
    """Use one font for held weapons and pickups, keeping every selected icon."""
    updates = {}
    for i, e in enumerate(core.exports):
        if e["name"] not in OWNERS:
            continue
        name = prop(core, i, "m_iconFontName")[4:-1].decode("ascii")
        if name == mp.FONT:
            continue
        require(name == PRIVATE, "Incompatible weapon HUD in " + e["name"])
        old = bytes(data(core, i))
        assert len(PRIVATE) == len(mp.FONT) and old.count(PRIVATE.encode()) == 1
        updates[i] = lambda _, d=old: d.replace(PRIVATE.encode(), mp.FONT.encode())
    if updates:
        assert len(updates) == 2
        icons = font(core, PRIVATE)
        require(icons == font(hud, mp.FONT),
                "The staged startup icons do not match the selected weapon pack.")
    return updates, hud


def private_stage(path):
    root = Path(path).absolute()
    require(root.resolve(strict=True) == root and (root == STAGING or STAGING in root.parents),
            "Use an isolated loader stage.")
    require(not any(root.is_relative_to(GAME / p) for p in ("SRGame", "Binaries", "Engine")),
            "Cannot modify the live game.")
    return root


def write_package(pk, updates, target):
    # Preserve the whole package summary, even when the source was compressed.
    raw = bytearray(pk.data)
    raw[:pk.nameoff] = original_header(pk)
    for i, serialize in sorted(updates.items()):
        offset = (len(raw)+15) & ~15
        require(_append(raw,pk,i+1,serialize(offset)) == offset, "Invalid export alignment.")
    target.write_bytes(raw)


def apply(root):
    root = private_stage(root)
    core_path, hud_path = package_path(root, CORE), package_path(root, HUD)
    print("PROGRESS 1 3 Checking MP Guns sources", flush=True)
    mp.bind(root, game.npc.retail(HUD))
    mp.source()
    core, hud = package(core_path), package(hud_path)
    redirected, hud = shared_font(core, hud)
    with tempfile.TemporaryDirectory(dir=root, prefix=".mp_") as td:
        staged = Path(td)
        print("PROGRESS 2 3 Combining weapon icons", flush=True)
        icons = mp.startup_reps(hud)
        write_package(hud, icons, staged / HUD)
        mp.check_startup(staged / HUD)
        result = Package(staged / HUD)
        for i in range(hud.expcount):
            if i not in icons:
                assert data(hud, i) == data(result, i)
        print("PROGRESS 3 3 Adding 11 multiplayer weapons", flush=True)
        edits, _ = mp.reps_for(core)
        assert edits.keys().isdisjoint(redirected)
        edits.update(redirected)
        write_package(core, edits, staged / CORE)
        before = core.expcount
        del core
        # The existing importer verifies every name, reference, mesh, texture
        # and bulk offset as well as all 136 edited weapon properties.
        report = mp.add_exports(str(staged / CORE))
        merged = Package(staged / CORE)
        assert merged.expcount == before + 359
        for i, e in enumerate(merged.exports):
            if e["name"] in OWNERS:
                assert prop(merged, i, "m_iconFontName")[4:-1] == mp.FONT.encode()
        for target in (core_path, hud_path):
            target.parent.mkdir(exist_ok=True, parents=True)
            os.replace(staged / target.name, target)
        return report


if __name__ == "__main__":
    try:
        for line in apply(sys.argv[1]):
            print(line, flush=True)
    except Exception as exc:
        sys.exit("MP Guns - " + (str(exc) or "package validation failed"))
