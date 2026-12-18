"""Resolve unmodified retail packages from this installation or its own verified backups."""
from pathlib import Path
from upk import Package
import hashlib, os, struct

if not __debug__:
    raise RuntimeError("Run the package verifier with assertions enabled.")
GAME = Path(os.environ["SOTL_GAME"]).resolve(strict=True)
VAULT = Path(os.environ["SOTL_VAULT"]).resolve()
# An initial read-only mod review can run before the first stage exists.
STAGING = Path(os.environ["SOTL_STAGING"]).absolute()
if STAGING.resolve() != STAGING or STAGING.is_relative_to(GAME / "SRGame") or STAGING.is_relative_to(GAME / "Binaries") or STAGING.is_relative_to(VAULT):
    raise ValueError("Stage and game data must be separate.")
retails, targets = {}, set()
for row in Path(__file__).with_name('retail.tsv').read_text(encoding='ascii').splitlines():
    name,size,digest,actor = row.split("\t")
    if Path(name).name != name or not name.lower().endswith(".upk"):
        raise ValueError("Invalid retail package index.")
    retails[name] = (int(size),digest)
    if actor == '1':
        targets.add(name)
canonical = {k.casefold(): k for k in retails}

def _candidates(name):
    yield GAME / 'SRGame' / 'CookedPCConsole' / name
    for session in sorted(VAULT.glob('Session-*')):
        yield session / 'Before' / 'CookedPCConsole' / name

def retail(name,full=True):
    if name.casefold() not in canonical:
        raise ValueError('Missing retail fingerprint for '+name)
    name=canonical[name.casefold()]
    size,digest=retails[name]
    for path in _candidates(name):
        if not path.is_file() or path.stat().st_size != size or path.resolve() != path:
            continue
        with path.open('rb') as f:
            if hashlib.file_digest(f,'sha1').hexdigest() == digest:
                return Package(path) if full else path
    raise ValueError('Missing verified original '+name+'. Restore the clean game before combining these mods.')

def stock(name):
    return retail(name)

def read_compressed(path,digest):
    with path.open('rb') as f:
        if hashlib.file_digest(f,'sha1').hexdigest()!=digest:
            raise ValueError('Package changed during merge.')
    return Package(path)

def original_header(p):
 """Remove exactly the compressed chunk descriptors. Keep the complete remainder of FPackageFileSummary."""
 if not p.chunks:return p.data[:p.nameoff]
 u,_,physical,_=p.chunks[0]
 assert u==p.nameoff and p.after_chunks==p.compression_pos+8+16*len(p.chunks)
 assert physical==u+16*len(p.chunks),(p.path,u,physical)
 with open(p.path,'rb')as src:
  src.seek(p.after_chunks);tail=src.read(physical-p.after_chunks)
 head=bytearray(p.data[:p.compression_pos])
 struct.pack_into('<I',head,p.flags_pos,p.flags & ~0x02000000)
 head+=bytes(8)+tail
 assert len(head)==u
 return bytes(head)
