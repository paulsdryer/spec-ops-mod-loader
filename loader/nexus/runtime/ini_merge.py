"""Merge staged Spec Ops INIs by section and key. Never reads a live profile.

ini_merge.py jobs.json        Merge {name, parts, output} INI jobs.
ini_merge.py --sync <root>    Rebuild affected generated settings from Default files.
ini_merge.py --mp <root>      Apply all six MP Guns files and synchronize caches.
ini_merge.py --overhaul <root>  Layer a weapon set and/or MP Guns on a staged overhaul.
"""
from functools import lru_cache
from pathlib import Path
from tempfile import NamedTemporaryFile
import json
import os
import re
import sys

from stock import STAGING
from original import original
import ini_rows as mp
if not __debug__:
    raise RuntimeError("Spec Ops configuration verification requires assertions.")

MP_NAMES = tuple(pair[0] for pair in mp.INI_PAIRS)
DEFAULTS = MP_NAMES + ("DefaultPawnHard.ini", "DefaultPawnInsane.ini")
PAIRS = {name: "SR" + name[len("Default"):] for name in DEFAULTS}
VALID = {name.lower(): name for name in (*DEFAULTS, *PAIRS.values())}
# Revived changes three slots that provide the multiplayer weapons in campaign.
SPAWNS = {
    ("SRGame.YPawn_MarauderRifle", "m_presetWeaponClasses"),
    ("SRGame.YPawn_MarauderPistol", "m_presetWeaponClasses"),
    ("SRGame.YPawn_MarauderRPG", "+m_presetWeaponClasses"),
}


def require(ok, message):
    if not ok:
        raise ValueError(message)


def staged(path):
    p = Path(path).resolve()
    require(STAGING in p.parents, "Expected a private Spec Ops staging path.")
    return p


def crypt(data,encrypt):
    """Use Windows CNG for the game's CBC-encoded settings."""
    import ctypes as c
    provider=c.WinDLL('bcrypt.dll')
    key=bytes.fromhex("9c49b72a5194668fe1e26a0a4b2a6829")
    alg=c.c_void_p()
    handle=c.c_void_p()
    def check(status):
        if status:
            raise ValueError("Invalid encrypted Spec Ops configuration.")
    check(provider.BCryptOpenAlgorithmProvider(c.byref(alg),'AES',None,0))
    try:
        mode=c.create_unicode_buffer('ChainingModeCBC')
        check(provider.BCryptSetProperty(alg,'ChainingMode',mode,c.sizeof(mode),0))
        check(provider.BCryptGenerateSymmetricKey(alg,c.byref(handle),None,0,key,len(key),0))
        try:
            output=c.create_string_buffer(len(data)+16)
            n=c.c_uint32()
            method=provider.BCryptEncrypt if encrypt else provider.BCryptDecrypt
            check(method(handle,data,len(data),None,c.create_string_buffer(16),16,output,len(output),c.byref(n),1))
            return output.raw[:n.value]
        finally:
            provider.BCryptDestroyKey(handle)
    finally:
        provider.BCryptCloseAlgorithmProvider(alg,0)

def encode(text):
    return crypt(text.encode("utf-8","surrogateescape"),True)

def decode(data):
    if data.startswith((b"[", b";", b"\xef\xbb\xbf")):
        text = data.decode("utf-8-sig", "surrogateescape")
    elif data.startswith(b"\xff\xfe"):
        text = data.decode("utf-16")
    else:
        text=crypt(data,False).decode("utf-8","surrogateescape")
        require(encode(text) == data, "INI encryption did not round-trip.")
    require("\0" not in text and "[" in text and "=" in text, "Invalid Spec Ops settings.")
    return text


def read(path):
    require(0 < path.stat().st_size <= 4 * 1024 * 1024, "Unsupported settings size.")
    return decode(path.read_bytes())


def write(path, text):
    path = staged(path)
    data = encode(text)
    if path.is_file() and path.read_bytes() == data:
        return
    path.parent.mkdir(parents=True, exist_ok=True)
    with NamedTemporaryFile(dir=path.parent, delete=False) as f:
        temp = Path(f.name)
    try:
        temp.write_bytes(data)
        require(read(temp) == text, "Could not verify " + path.name)
        os.replace(temp, path)
    finally:
        temp.unlink(missing_ok=True)


def values(text):
    # Keep repeated rows and UE3 '+' list additions distinct from plain setters.
    result = {}
    section = None
    for line in text.splitlines():
        line = line.strip()
        if line.startswith("[") and line.endswith("]"):
            section = line[1:-1]
        elif section and "=" in line and not line.startswith((";", "//")):
            key, val = line.split("=", 1)
            result.setdefault((section, key.strip()), []).append(val.strip())
    return result


def norm(rows):
    return [mp._norm(v) for v in rows]


def changes(base, target):
    a, b = values(base), values(target)
    return {pair: (a.get(pair, []), b.get(pair, [])) for pair in dict.fromkeys((*a, *b))
            if norm(a.get(pair, [])) != norm(b.get(pair, []))}


def verify(text, rows):
    actual = values(text)
    for section, key, _, expected in rows:
        require(norm(actual.get((section, key), [])) == norm(expected),
                "Missing combined setting in [" + section + "] " + key)


def merge(name, parts, multiplayer=False):
    require(parts, "No settings to merge.")
    stock = read(original("Config/"+name))
    edits = {}
    for i, text in enumerate(parts):
        diff = changes(stock, text)
        # The public loader verifies the complete MP archive and all six extracted INI hashes.
        for key, (old, new) in diff.items():
            if key not in edits:
                edits[key] = (old, new)
            elif norm(edits[key][1]) != norm(new):
                if multiplayer and name == "DefaultPawn.ini" and key in SPAWNS:
                    continue
                raise ValueError("Both mods set [" + key[0] + "] " + key[1] + " differently in " + name)
    # Start with the first input to retain its layout and new sections. Apply
    # just the other independent changes, never an entire conflicting file.
    rows = [(s, k, old, new) for (s, k), (old, new) in edits.items()]
    first = values(parts[0])
    extra = [r for r in rows if norm(first.get((r[0], r[1]), [])) != norm(r[3])]
    result = mp.edit_ini_text(parts[0], extra, set(), []) if extra else parts[0]
    verify(result, rows)
    require(changes(stock, result).keys() == edits.keys(), "Unexpected combined settings in " + name)
    return result


def job(request):
    name = VALID.get(request["name"].lower())
    dest = staged(request["output"])
    require(name and dest.name.lower() == name.lower(), "No matching retail settings for this merge.")
    paths = [staged(path) for path in request["parts"]]
    require(1 <= len(paths) <= 32 and all(p.name.lower() == name.lower() for p in paths),
            "Unexpected settings inputs.")
    write(dest, merge(name, [read(p) for p in paths]))


def sync(root, multiplayer):
    game = root / "SRGame"
    files = {}
    for default, generated in PAIRS.items():
        dest = staged(game / "Config" / default)
        if multiplayer and default in MP_NAMES:
            source = staged(root / "MP/SRGame/Config" / default)
            parts = [read(source)]
            if dest.is_file():
                parts.append(read(dest))
            text = merge(default, parts, True)
        elif dest.is_file():
            text = read(dest)
        else:
            continue
        stock = read(original("Config/"+default))
        changeset = changes(stock, text)
        rows = [(s, k, old, new) for (s, k), (old, new) in changeset.items()]
        # UE3 generated files collapse duplicate keys and expand "+key" arrays.
        generated_rows = mp.sr_rows(stock, text, rows)
        files[dest] = text
        for folder in ("Config", "Generated/Config"):
            path = staged(game / folder / generated)
            base = read(path if path.is_file() else original("Config/"+generated))
            updated = mp.edit_ini_text(base, generated_rows, set(), [])
            verify(updated, generated_rows)
            files[path] = updated
        print(default, len(rows), "changed keys,", len(generated_rows), "generated keys", flush=True)
    # All inputs and changed keys must validate before updating even private output.
    for path, text in files.items():
        write(path, text)


def patch_settings(text, updates):
    """Apply explicit section/key changes to the staged base, including deletions."""
    current = values(text)
    rows = [(s, k, current.get((s, k), []), new) for (s, k), new in updates.items()
            if norm(current.get((s, k), [])) != norm(new)]
    if not rows:
        return text
    result = mp.edit_ini_text(text, rows, set(), [])
    verify(result, rows)
    require(changes(text, result).keys() == {(s, k) for s, k, _, _ in rows},
            "An unrelated overhaul setting changed.")
    return result


def effective(table, section, key):
    """Collapse UE3 default rows to the generated SR*.ini value list."""
    require(not any((section, op + key) in table for op in "-.!"),
            "Unsupported array operation in [" + section + "] " + key)
    plain = norm(table.get((section, key), []))[-1:]
    plus = norm(table.get((section, "+" + key), []))
    return list(dict.fromkeys(plain + plus))


def overlay_settings(root):
    game = root / "SRGame"
    weapon = root / "Weapons/SRGame"
    multiplayer = root / "MP/SRGame"
    has_mp = staged(root / "MP").is_dir()
    files = {}
    for default, generated in PAIRS.items():
        has_guns = has_mp and default in MP_NAMES
        pack = staged(weapon / "Config" / default)
        caches = [Path(folder) / generated for folder in ("Config", "Generated/Config")]
        if not has_guns and not pack.is_file() and not any(staged(weapon / c).is_file() for c in caches):
            continue
        dest = staged(game / "Config" / default)
        stock = read(original("Config/" + default))
        base = read(dest) if dest.is_file() else stock
        existing = changes(stock, base)
        # The selected weapon set supplies only its edits to retail settings.
        # Applying a complete DefaultWeapon.ini would undo the overhaul.
        updates = ({pair: new for pair, (_, new) in changes(stock, read(pack)).items()}
                   if pack.is_file() else {})
        if has_guns:
            # C# checks all six hashes before this pass. MP owns campaign
            # loadouts and class bindings. Keep authored overhaul balance
            # (e.g. AO2 ammo, Beta co-op health) when both change a stat.
            source = read(staged(multiplayer / "Config" / default))
            for pair, (_, new) in changes(stock, source).items():
                binding = (default == "DefaultPawn.ini" and pair[1].lstrip("+") == "m_presetWeaponClasses"
                           or default == "DefaultDataStore.ini" and pair[1] == "ClassName")
                if binding or (pair not in existing and pair not in updates):
                    updates[pair] = new
        result = patch_settings(base, updates)
        if updates or dest.is_file():
            files[dest] = result

        retail_cache = read(original("Config/" + generated))
        final_rows = values(result)
        selected = {(s, k.lstrip("+")) for s, k in updates}
        # Keep section/key order deterministic when appending new rows.
        changed = dict.fromkeys((s, k.lstrip("+")) for s, k in (*existing, *updates))
        # A file in Documents may have deliberately different values
        # from the shipped cache. Keep either override and its IniVersion.
        # Fill stale retail rows and project every selected add-on change.
        for rel in caches:
            path = staged(game / rel)
            prior = read(path) if path.is_file() else retail_cache
            authored = changes(retail_cache, prior)
            edits = {pair: effective(final_rows, *pair) for pair in changed
                     if pair in selected or pair not in authored}
            pack_cache = staged(weapon / rel)
            if pack_cache.is_file():
                for pair, (_, new) in changes(retail_cache, read(pack_cache)).items():
                    if pair[0] != "IniVersion" and pair not in selected:
                        edits[pair] = new
            files[path] = patch_settings(prior, edits)
        print(default, len(existing), "overhaul keys,", len(updates), "overlay keys", flush=True)
    # Validate the full combination before writing any private output.
    for path, text in files.items():
        write(path, text)


def main(args):
    if args[0] == "--overhaul":
        overlay_settings(staged(args[1]))
    elif args[0] in ("--sync", "--mp"):
        sync(staged(args[1]), args[0] == "--mp")
    else:
        requests = json.loads(staged(args[0]).read_text(encoding="utf-8-sig"))
        for request in requests:
            job(request)


if __name__ == "__main__":
    try:
        main(sys.argv[1:])
    except Exception as exc:
        sys.exit(str(exc) or "Could not verify the combined Spec Ops settings.")
