"""Apply the verified Regular MP Guns package edits to a loader stage."""
from pathlib import Path
import os
import struct
import sys
import tempfile

if not __debug__:
    raise RuntimeError("The MP Guns verifier requires Python assertions.")

from overlay_merge import STAGING, Package, check_weapon_tables, data, game, require
import overlay_merge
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


def check_pack(current, stock, overhaul):
    if overhaul:
        overlay_merge.check_overhaul(current, stock)
    else:
        check_weapon_tables(current, stock)


def package(path, overhaul=False, reuse_only=False):
    if not path.is_file():
        return None if reuse_only else game.npc.retail(path.name)
    current = Package(path)
    if reuse_only and not any(e["name"] == mp.NEW_CLASSES[0] for e in current.exports):
        return None
    stock = game.npc.retail(path.name)
    check_pack(current, stock, overhaul)
    if overhaul and path.name.casefold() == CORE.casefold():
        overlay_merge.normalize_beta(current, stock)
    return current


def prop(pk, i, key):
    raw = bytes(data(pk, i))
    fields, _ = mp._tags(pk, raw, 4)
    tag, = [t for t in fields if t["name"] == key]
    return raw[tag["val"]:tag["end"]]


def font(pk, name, reserve_mp=False):
    i, = [j for j, e in enumerate(pk.exports)
          if e["name"] == name.split(".")[-1] and pk.full_name(j+1) == name]
    pages = prop(pk, i, "Textures")
    count = mp._i32(pages, 0)
    if name == mp.FONT and reserve_mp:
        assert count == 4 and [pk.full_name(r) for r in struct.unpack_from("<2i", pages, 12)] == mp.FONT_PAGES
    else:
        assert count == 2
    pixels = []
    for ref in struct.unpack_from("<2i", pages, 4):
        d = bytes(data(pk, ref-1))
        _, start = read_props(pk, d, 4)
        assert struct.unpack_from("<i", d, start+16)[0] == 1
        flags, count, size, off = struct.unpack_from("<4i", d, start+20)
        assert flags == 0 and count == size and off == pk.exports[ref-1]["off"]+start+36
        pixels.append(d[start+36:start+36+size])
    chars = prop(pk, i, "Characters")
    assert len(chars) == 4 + 21 * 256 and mp._i32(chars, 0) == 256
    return chars, pixels


def shared_font(core, hud, overhaul=False):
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
        idx, = [i for i,e in enumerate(hud.exports)
                if e["name"] == mp.FONT.split(".")[-1] and hud.full_name(i+1) == mp.FONT]
        reserve_mp = mp._i32(prop(hud, idx, "Textures"), 0) == 4
        icons = font(core, PRIVATE)
        public = font(hud, mp.FONT, reserve_mp)
        if overhaul and icons != public:
            # A weapon pack can supply one page while its second page is
            # untouched retail. Keep the overhaul's second page in that case.
            # Verify every changed donor glyph/page survived the layer merge.
            vanilla = font(game.npc.retail(HUD), mp.FONT)
            def parts(pair):
                chars, pages = pair
                yield from pages
                for j in range(256):
                    if not (reserve_mp and chr(j) in mp.MP_SLOTS):
                        yield chars[4+j*21:4+(j+1)*21]
            require(all(donor in (stock, selected) for donor, stock, selected in
                        zip(parts(icons), parts(vanilla), parts(public), strict=True)),
                    "A weapon icon was lost while combining the selected pack and overhaul.")
        else:
            require(icons == public,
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


def apply(root, overhaul=False, reuse_only=False, total=3):
    root = private_stage(root)
    core_path, hud_path = package_path(root, CORE), package_path(root, HUD)
    print(f"PROGRESS 1 {total} Checking MP Guns sources", flush=True)
    if not reuse_only:
        mp.bind(root, game.npc.retail(HUD))
        mp.source()
    core = package(core_path, overhaul, reuse_only)
    if core is None:
        return None
    # A standalone campaign can also include the entire MP block. Recognize
    # it before applying stock-only property edits or appending duplicate guns.
    block = mp.existing_exports(core)
    if reuse_only and not block:
        return None
    hud = package(hud_path, overhaul)
    redirected, hud = shared_font(core, hud, overhaul)
    with tempfile.TemporaryDirectory(dir=root, prefix=".mp_") as td:
        staged = Path(td)
        print(f"PROGRESS 2 {total} Combining weapon icons", flush=True)
        icons = {} if reuse_only else mp.startup_reps(hud)
        write_package(hud, icons, staged / HUD)
        mp.check_startup(staged / HUD)
        result = Package(staged / HUD)
        for i in range(hud.expcount):
            if i not in icons:
                assert data(hud, i) == data(result, i)
        if block:
            print(f"PROGRESS 3 {total} Reusing 11 verified campaign weapons", flush=True)
            edits = {}
        else:
            print(f"PROGRESS 3 {total} Adding 11 multiplayer weapons", flush=True)
            edits, _ = mp.reps_for(core)
        assert edits.keys().isdisjoint(redirected)
        edits.update(redirected)
        # A complete AO2 core can already be hundreds of MiB. Leave it in
        # place if its class bindings and both weapon-font owners are ready.
        rewrite = not block or edits or core.chunks
        if rewrite:
            write_package(core, edits, staged / CORE)
        before = core.expcount
        if block:
            merged = core
            if rewrite:
                merged = Package(staged / CORE)
                assert merged.expcount == before
                for i in range(before):
                    expected = edits[i](merged.exports[i]["off"]) if i in edits else data(core, i)
                    assert data(merged, i) == expected, core.full_name(i+1)
            report = ["Reused existing MP Guns exports and verified 136 campaign properties."]
            del core
        else:
            del core
            # The existing importer verifies every name, reference, mesh, texture
            # and bulk offset as well as all 136 edited weapon properties.
            report = mp.add_exports(str(staged / CORE))
            merged = Package(staged / CORE)
            assert merged.expcount == before + 359
        for i, e in enumerate(merged.exports):
            if e["name"] in OWNERS:
                assert prop(merged, i, "m_iconFontName")[4:-1] == mp.FONT.encode()
        for target in ((core_path, hud_path) if rewrite else (hud_path,)):
            target.parent.mkdir(exist_ok=True, parents=True)
            os.replace(staged / target.name, target)
        return report


if __name__ == "__main__":
    try:
        for line in apply(sys.argv[1]):
            print(line, flush=True)
    except Exception as exc:
        sys.exit("MP Guns - " + (str(exc) or "package validation failed"))
