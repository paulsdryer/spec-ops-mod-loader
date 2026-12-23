"""Read-only comparison of the local 1.0.20 release and the reviewer build."""
from pathlib import Path
import hashlib
import struct
import sys
import uuid
import zipfile

root = Path(__file__).resolve().parent
release_hash = (root / "RELEASE.sha256").read_text(encoding="ascii").split()[0]
exe = "Spec Ops Mod Loader.exe"

def require(ok, message):
    if not ok:
        sys.exit(message)

def compiler_fields(data):
    u32 = lambda x: struct.unpack_from("<I", data, x)[0]
    u16 = lambda x: struct.unpack_from("<H", data, x)[0]
    pe = u32(60)
    require(data[pe:pe+4] == b"PE\0\0", "Unknown PE header")
    md = data.index(b"BSJB")
    p = md + ((16 + u32(md + 12) + 3) & ~3)
    count = u16(p + 2)
    p += 4
    for _ in range(count):
        offset, size = u32(p), u32(p + 4)
        end = data.index(b"\0", p + 8)
        if data[p + 8:end] == b"#GUID":
            require(size == 16, "Unexpected GUID heap")
            mvid = str(uuid.UUID(bytes_le=data[md+offset:md+offset+16])).upper().encode("ascii")
            prefix = b"<PrivateImplementationDetails>{"
            label = prefix + mvid + b"}\0"
            require(data.count(label) == 1, "Module ID missing in compiler-generated type name")
            return {"PE timestamp": (pe + 8, 4), "Module Version ID": (md + offset, size),
                    "Same ID in generated type name": (data.index(label) + len(prefix), len(mvid))}
        p = (end + 4) & ~3
    sys.exit("Missing GUID heap")

def compare(original):
    rebuilt = root / "Rebuilt 1.0.20.zip"
    require(hashlib.sha256(original.read_bytes()).hexdigest() == release_hash,
            "Reference ZIP differs from the local 1.0.20 release")
    hashes = {}
    for line in (root / "SHA256SUMS.txt").read_text(encoding="utf-8").splitlines():
        digest, name = line.split("  ", 1)
        hashes[name] = digest
    with zipfile.ZipFile(original) as a, zipfile.ZipFile(rebuilt) as b:
        for z in (a, b):
            require(sorted(z.namelist()) == sorted(hashes), "File list mismatch")
        for name, digest in hashes.items():
            ref, new = a.read(name), b.read(name)
            require(hashlib.sha256(ref).hexdigest() == digest, "Reference mismatch in " + name)
            if name != exe:
                require(ref == new, "Rebuild mismatch in " + name)
                continue
            fields = compiler_fields(ref)
            require(len(ref) == len(new) and fields == compiler_fields(new), "Different EXE layouts")
            diff = {i for i, (x, y) in enumerate(zip(ref, new)) if x != y}
            print("EXE differing bytes:", len(diff))
            for field, (start, size) in fields.items():
                print(field, "at", hex(start), "reference", ref[start:start+size].hex(),
                      "rebuild", new[start:start+size].hex())
                diff.difference_update(range(start, start + size))
            require(not diff, "Additional differences in EXE at " + str(sorted(diff)[:20]))
    print(len(hashes) - 1, "files identical. Only the timestamp and module ID differ in the launcher.")

if __name__ == "__main__":
    if len(sys.argv) != 2:
        sys.exit('Usage: python verify.py "path to original 1.0.20 ZIP"')
    compare(Path(sys.argv[1]))

