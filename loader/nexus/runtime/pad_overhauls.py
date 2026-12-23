"""Apply a Spec Ops UI-font TFC mapping to a private, staged HUD package.

Usage: pad_data.py source.zip --check
       pad_data.py source.zip staging_root

Also accepts an extracted source folder. No XML, descriptors or mod programs
are loaded. Only validated inline pixel ranges in Startup_INT.upk are changed.
"""
from hashlib import sha256
from pathlib import Path
from tempfile import NamedTemporaryFile
from zipfile import ZipFile
import os
import struct
import sys

from stock import retail as original_package, STAGING
from upk import Package
from skel_probe import read_props

HUD = Path("CookedPCConsole/Startup_INT.upk")
STOCK = original_package(HUD.name, False)
STOCK_HASH = "d2cb3e26ff62f4e097183cd0300e22bd26cca7ff4c0f71bf7bcdebcd57658272"
BETA_HASH = "6e56135f69ef9086d3c5302046eb17845b6aa93d0baa046bca4f92a98871532b"
# Exact uncompressed summary, names, imports, exports and dependency table.
# Beta v6 has a different GUID. AO2 v1.5.0 appends the RoL Armory icon atlas.
# Both retain the retail controller export IDs, positions and mip layout.
# Hash the complete tables rather than weakening the retail checks for all HUDs.
OVERHAUL_TABLES = {
    (10957944, 685268): "ae5465ac7ffeaafd2d76628758ed866e4c95e6da43f28526ef93a6a62915fa04",
    (13847981, 685367): "4c7c5a491f5f9a1775be2a2c503c074387541630758a60ef8165d6e09db07940",
}
TARGETS = {
    "UI_Fonts.font_Xbox_Controller.Texture2D_3": ("PF_A8R8G8B8", 262144),
    "UI_Fonts.font_xbox_HUD.Texture2D_3": ("PF_A8R8G8B8", 262144),
    "UI_Fonts.UI_Fonts_Xbox18.Texture2D_2": ("PF_DXT5", 65536),
}


def require(ok, message="Unsupported controller texture mapping."):
    if not ok:
        raise ValueError(message)


def sources(path):
    """Locate exactly one mapping and its sibling cache without extracting user paths."""
    def pair(names):
        maps = [n for n in names if n.lower().endswith(".tfcmapping")]
        require(len(maps) == 1, "Select a single Spec Ops controller texture pack.")
        parent = maps[0].rpartition("/")[0]
        caches = [n for n in names if n.rpartition("/")[0] == parent
                  and n.split("/")[-1].lower() == "localmips_0.tfc"]
        require(len(caches) == 1, "Missing or ambiguous LocalMips_0.tfc.")
        return zip((maps[0], caches[0]), (4096, 589824))

    if path.is_dir():
        children = list(path.iterdir())
        if len(children) == 1 and children[0].is_dir():
            path = children[0]
            require(not path.is_symlink() and not path.is_junction(), "Linked mod folder.")
            children = list(path.iterdir())
        data = []
        for name, limit in pair([p.name for p in children]):
            f = path / name
            require(f.is_file() and not f.is_symlink() and f.stat().st_size <= limit)
            with f.open("rb") as stream:
                data.append(stream.read(limit + 1))
            require(len(data[-1]) <= limit)
        return data
    require(path.suffix.lower() == ".zip" and path.stat().st_size <= 32 * 1024 * 1024,
            "Choose a ZIP or extracted folder containing a controller texture map.")
    with ZipFile(path) as z:
        require(len(z.infolist()) <= 256)
        data = []
        for name, limit in pair(z.namelist()):
            item = z.getinfo(name)
            require(0 < item.file_size <= limit and not item.flag_bits & 1)
            data.append(z.read(item))
        return data


def parse(mapping, cache):
    pos = 0

    def values(fmt):
        nonlocal pos
        out = struct.unpack_from("<" + fmt, mapping, pos)
        pos += struct.calcsize("<" + fmt)
        return out

    def string():
        length, = values("I")
        require(1 < length <= 128)
        raw, = values(str(length) + "s")
        require(raw[-1] == 0)
        return raw[:-1].decode("ascii")

    magic, version, flags, count = values("iIBI")
    require((magic, version, flags) == (-1, 3, 0) and 1 <= count <= len(TARGETS))
    patches = {}
    ranges = []
    for _ in range(count):
        name = string().replace("\\", ".")
        require(name in TARGETS and name not in patches, "Unsupported or duplicate controller texture.")
        require(values("II") == (0, 1) and string() == "LocalMips")
        index, flags, start, stored, size, w, h = values("7I")
        require((index, flags, w, h) == (0, 0, 256, 256))
        require(size == stored == TARGETS[name][1] and start + stored <= len(cache))
        ranges.append((start, start + stored))
        patches[name] = cache[start:start + stored]
    require(pos == len(mapping))
    end = 0
    for a, b in sorted(ranges):
        require(a == end, "Overlapping or incomplete controller texture data.")
        end = b
    require(end == len(cache))
    return patches


def expand(path, expected):
    """Only the two known compressed inputs may enter the LZO reader."""
    source = path.read_bytes()
    require(expected in (STOCK_HASH, BETA_HASH) and sha256(source).hexdigest() == expected,
            "The compressed Startup_INT.upk does not match a verified package.")
    pkg = Package(path)
    # Compression records sit between the summary and the full texture allocation
    # table, whose physical end is the first compressed chunk's file offset.
    head = bytearray(source[:pkg.compression_pos] + bytes(8) + source[pkg.after_chunks:pkg.chunks[0][2]])
    require(len(head) == pkg.nameoff)
    struct.pack_into("<I", head, pkg.flags_pos, pkg.flags & ~0x02000000)
    return pkg, head + pkg.data[pkg.nameoff:]


def retail():
    return expand(STOCK, STOCK_HASH)


def retail_table(pkg, stock, data, error):
    """Weapon and localization packages may relocate retail exports."""
    require(len(data) >= pkg.hdrsize and data[:pkg.compression_pos + 8] == stock[:pkg.compression_pos + 8], error)
    table = data[:pkg.hdrsize]
    spans = []
    for entry in pkg.exports:
        field = entry["entry"] + 32
        length, start = struct.unpack_from("<2I", data, field)
        if length:
            require(pkg.hdrsize <= start and start + length <= len(data), error)
            spans.append((start, start + length))
        table[field:field + 8] = stock[field:field + 8]
    require(table[pkg.nameoff:] == stock[pkg.nameoff:pkg.hdrsize], error)
    spans.sort()
    require(all(a[1] <= b[0] for a, b in zip(spans, spans[1:])), error)


def texture(pkg, entry):
    """Find the actual inline mip using the verified stock export's properties."""
    start, size = entry["off"], entry["size"]
    blob = pkg.data[start:start + size]
    props, pos = read_props(pkg, blob, 4)
    fmt, = [pkg.name(*struct.unpack("<ii", p[5])) for p in props if p[0] == "Format"]
    require(struct.unpack_from("<3I", blob, pos) == (0, 0, 0))
    mips, flags, count, stored, offset = struct.unpack_from("<5I", blob, pos + 16)
    require((mips, flags, count) == (1, 0, stored) and offset == start + pos + 36)
    require(struct.unpack_from("<II", blob, pos + 36 + stored) == (256, 256))
    return fmt, stored, offset


def patch(root, patches):
    staging = STAGING
    root = root.resolve()
    require(staging in root.parents, "Unexpected controller staging folder.")
    dest = root / "SRGame" / HUD
    require(dest.resolve() == dest, "Linked controller staging path.")
    pkg, stock = retail()
    data = stock.copy()
    if dest.exists():
        require(dest.stat().st_size <= 64 * 1024 * 1024, "Unsupported HUD size.")
        current = dest.read_bytes()
        digest = sha256(current).hexdigest()
        if digest == BETA_HASH:
            _, data = expand(dest, BETA_HASH)
        elif digest != STOCK_HASH:
            data = bytearray(current)
    error = "This HUD is incompatible with the controller textures."
    overhaul = any(len(data) == size and sha256(data[:end]).hexdigest() == expected
                   for (size, end), expected in OVERHAUL_TABLES.items())
    if not overhaul:
        # An earlier weapon / MP pass can move the font and weapon pages.
        # Check the complete retail prefix and every controller export range.
        if dest.exists() and digest not in (STOCK_HASH, BETA_HASH):
            from overlay_merge import check_overhaul
            staged = Package(dest)
            check_overhaul(staged, pkg)
            require(not staged.chunks and staged.data == data, error)
            require(staged.expcount == pkg.expcount and staged.names == pkg.names and
                    staged.imports == pkg.imports, error)
        else:
            retail_table(pkg, stock, data, error)
    indices = {pkg.full_name(i + 1): i for i, e in enumerate(pkg.exports) if pkg.class_name(e) == "Texture2D"}
    for name, pixels in patches.items():
        entry = pkg.exports[indices[name]]
        fmt, length, offset = texture(pkg, entry)
        require((fmt, length) == TARGETS[name])
        a, size = entry["off"], entry["size"]
        if not overhaul:
            require(struct.unpack_from("<II", data, entry["entry"] + 32) == (size, a), error)
        require(data[a:offset] == stock[a:offset] and
                data[offset + length:a + size] == stock[offset + length:a + size], error)
        require(data[offset:offset + length] in (stock[offset:offset + length], pixels),
                "Another mod changes the same controller artwork.")
        data[offset:offset + length] = pixels

    dest.parent.mkdir(parents=True, exist_ok=True)
    with NamedTemporaryFile(dir=dest.parent, delete=False) as f:
        tmp = Path(f.name)
    try:
        tmp.write_bytes(data)
        check = Package(tmp)
        require(check.data == data and not check.chunks and check.names[:len(pkg.names)] == pkg.names,
                "HUD verification failed.")
        for name, pixels in patches.items():
            i = indices[name]
            entry = check.exports[i]
            require(check.class_name(entry) == "Texture2D" and check.full_name(i + 1) == name, error)
            fmt, length, offset = texture(check, entry)
            require((fmt, length, offset) == texture(pkg, pkg.exports[i]), error)
            require(check.data[offset:offset + length] == pixels, "Controller texture verification failed.")
        os.replace(tmp, dest)
    finally:
        tmp.unlink(missing_ok=True)
    return sha256(data).hexdigest()


if __name__ == "__main__":
    try:
        mapping, cache = sources(Path(sys.argv[1]))
        changes = parse(mapping, cache)
        if sys.argv[2] == "--check":
            print(sha256(mapping + cache).hexdigest())
        else:
            print(patch(Path(sys.argv[2]), changes))
    except Exception as exc:
        print(str(exc) or "Invalid controller texture archive.", file=sys.stderr)
        sys.exit(1)
