"""Local source-review build for Spec Ops Mod Loader 1.0.1. No game or network access."""
import hashlib
import sys
import zipfile
from pathlib import Path

root = Path(__file__).resolve().parent
sys.path.insert(0, str(root / "loader/nexus"))
import bundle

def build():
    bundle.embed = root / bundle.embed.name
    if not bundle.embed.is_file():
        sys.exit("Missing " + bundle.embed.name + ". See BUILD.md.")
    digest = hashlib.sha256(bundle.embed.read_bytes()).hexdigest()
    if digest != "8766a8775746235e23cf5aee5027ab1060bb981d93110577adcf3508aa0cbd55":
        sys.exit("Unexpected Python dependency hash. See BUILD.md.")
    if bundle.out.exists():
        sys.exit("Use a freshly extracted source tree for each build.")
    bundle.stage()
    # Use the release manifest to select precisely the files distributed in 1.0.1.
    # CPython already provides zipimport as a frozen module in python313.dll.
    hashes = {}
    for line in (root / "SHA256SUMS.txt").read_text(encoding="utf-8").splitlines():
        digest, name = line.split("  ", 1)
        hashes[name] = digest
    files = {f.relative_to(bundle.out).as_posix(): f for f in bundle.out.rglob("*") if f.is_file()}
    files.pop("SOTL Loader/Python/Lib/zipimport.pyc", None)
    if files.keys() != hashes.keys():
        sys.exit("File list differs from the release manifest.")
    for name, f in files.items():
        if name != bundle.exe and hashlib.sha256(f.read_bytes()).hexdigest() != hashes[name]:
            sys.exit("Release data mismatch in " + name)
    output = root / "Rebuilt 1.0.1.zip"
    with zipfile.ZipFile(output, "x", zipfile.ZIP_DEFLATED, compresslevel=7, allowZip64=False) as z:
        for key in sorted(files):
            z.write(files[key], key)
    print("Verified", len(files) - 1, "non-launcher files. For the EXE comparison see BUILD.md.")
    print(output)

if __name__ == "__main__":
    build()

