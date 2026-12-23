"""Build the local 1.0.22 distribution or a comparison copy without the game or network."""
import argparse
import hashlib
import sys
import zipfile
from pathlib import Path

root = Path(__file__).resolve().parent
sys.path.insert(0, str(root / "loader/nexus"))
import bundle

def build(release):
    bundle.embed = root / bundle.embed.name
    if not bundle.embed.is_file():
        sys.exit("Missing " + bundle.embed.name + ". See BUILD.md.")
    digest = hashlib.sha256(bundle.embed.read_bytes()).hexdigest()
    if digest != "8766a8775746235e23cf5aee5027ab1060bb981d93110577adcf3508aa0cbd55":
        sys.exit("Unexpected Python dependency hash. See BUILD.md.")
    if bundle.out.exists():
        sys.exit("Use a freshly extracted source tree for each build.")
    output = root / ("Spec Ops Mod Loader 1.0.22.zip" if release else "Rebuilt 1.0.22.zip")
    if output.exists():
        sys.exit("Remove the previous output or use a fresh source tree.")
    bundle.stage()
    files = {f.relative_to(bundle.out).as_posix(): f for f in bundle.out.rglob("*") if f.is_file()}
    if len(files) != 581 or bundle.exe not in files or "README - Spec Ops Mod Loader.txt" not in files:
        sys.exit("Unexpected release layout.")
    manifest = root / "SHA256SUMS.txt"
    hashes = {name: hashlib.sha256(f.read_bytes()).hexdigest() for name,f in files.items()}
    if not release:
        expected = {}
        for line in manifest.read_text(encoding="utf-8").splitlines():
            digest, name = line.split("  ", 1)
            expected[name] = digest
        if hashes.keys() != expected.keys():
            sys.exit("File list differs from the release manifest.")
        for name, value in hashes.items():
            if name != bundle.exe and expected[name] != value:
                sys.exit("Release data mismatch in " + name)
    with zipfile.ZipFile(output, "x", zipfile.ZIP_DEFLATED, compresslevel=7, allowZip64=False) as z:
        for key in sorted(files):
            z.write(files[key], key)
    if release:
        manifest.write_text("".join(hashes[name]+"  "+name+"\n" for name in sorted(hashes)),encoding="ascii",newline="\n")
        reference = hashlib.sha256(output.read_bytes()).hexdigest()
        (root / "RELEASE.sha256").write_text(reference+"  "+output.name+"\n",encoding="ascii",newline="\n")
        print("ZIP SHA-256", reference)
    else:
        print("Verified", len(files) - 1, "non-launcher files. For the EXE comparison see BUILD.md.")
    print(output)

if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--release",action="store_true",help="Create a distribution and update this working copy's release checksums")
    build(parser.parse_args().release)

