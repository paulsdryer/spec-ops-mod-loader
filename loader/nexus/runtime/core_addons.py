"""Apply verified SRGame artwork and camera changes inside the loader's private stage."""
import hashlib
import os
from pathlib import Path
import stat
import struct
import sys
import tempfile

from overlay_merge import (STAGING, Package, check_tables, check_weapon_tables,
                           data, game, relocate, require, same)
from squad_layers import read
import stock

CORE = 'SRGame.upk'
HEAVY = '73a7212ed21d480a78a232ccb21e39d0bf876211dbae95e59bf85931cc59231f'
NO_HAT = '682a2dfb3d3cc33313c71efa59bed4039e7f843517834be49dc6f513899820e3'
FPS = '4557f39749e71330896e9f5b5a9eded7867c12f7b91c9ab89c996675a1382fc8'
AA12, CAP, DIFFUSE = 74317, 74737, 75090  # Zero-based export indices.
CAMERAS = {20795, *range(37153, 37172), *range(37240, 37245), 37247, 37248}
EDITS = {HEAVY: {AA12, CAP, DIFFUSE}, NO_HAT: {CAP}, FPS: CAMERAS}
OBJECTS = {
    AA12: ('WP_AA12.WP_AA12', 'SkeletalMesh',
           '8cf030c78bc6de53cfe77596f03b60f178a74b83d61608e6e1231106acffab09'),
    DIFFUSE: ('WP_AA12.WP_AA12_D', 'Texture2D',
              '2eb6af40bc4cd19b1468682269dd559860cdfdbbcbefdb4de2342a861c4a6421'),
    CAP: ('CH_PLAYER_Squad_02_new.CH_LUGO_HAT', 'StaticMesh',
          'e0da0581809657ed31840fb794f7606b8171772b9fe1450204b287049251513b'),
}


# Identical caps can move inside a rebuilt SRGame package. Compare each
# verified Delta mesh at a common bulk offset, independent of its position.
DELTA_CAPS = frozenset({
    'fb2abec05f397d4238f64a103eae2499992011f8b1f52680a52102d38fc51457',  # sewn
    '6909b5e098136ff4b1dee7aebe12b0a2cef08f41030425d7c753aa09b6baf86b',  # insignia XL
    '647d37805da7ee6ed6602d7821d856fdc352c145d7e52b15010f55f2a4504eb4',  # wear
    'b4eee175252c0c1434b90a8c19eeb81f2e8f3d77d1b0ae27e8765075a0aa2d21',  # insignia
})


def _delta_cap(host):
    name, kind, _ = OBJECTS[CAP]
    return (host.full_name(CAP+1) == name and host.class_name(host.exports[CAP]) == kind
            and hashlib.sha256(relocate(host, CAP, 0)).hexdigest() in DELTA_CAPS)


def _private(path, parent):
    p = Path(path).absolute()
    require(parent in p.parents and p.resolve() == p, 'Expected a private loader stage.')
    for part in (p, *p.parents):
        try:
            attr = part.lstat().st_file_attributes
        except FileNotFoundError:
            continue
        require(not attr & stat.FILE_ATTRIBUTE_REPARSE_POINT, 'Linked stage path.')
    if p.is_file():
        require(p.stat().st_nlink == 1, 'Linked stage file.')
    return p


def _donor(path, base):
    digest = game.sha(path)
    require(digest in EDITS, 'Unrecognized Chapter 14, No Hat or FPS core.')
    donor = read(path)
    require(game.sha(path) == digest, 'The staged add-on changed during verification.')
    # These original editors regenerated the GUID. Discard it only on this
    # verified input, never on another mission or an arbitrary user package.
    at = base.flags_pos + 48
    donor.data = donor.data[:at] + base.data[at:at+16] + donor.data[at+16:]
    check_tables(donor, base)
    require((donor.namecount, donor.impcount, donor.expcount) ==
            (base.namecount, base.impcount, base.expcount) and
            game.npc.original_header(donor) == game.npc.original_header(base),
            'Unexpected add-on object table or package summary.')
    changed = {i for i in range(base.expcount) if not same(donor, base, i)}
    require(changed == EDITS[digest], 'Unexpected add-on export changes.')
    if digest == FPS:
        # The V10 FOV90 build changes 275 bytes inside 27 camera defaults.
        # No table growth or object relocation is needed in the source.
        require(donor.data[donor.nameoff:donor.hdrsize] == base.data[base.nameoff:base.hdrsize]
                and len(donor.data) == len(base.data), 'Unexpected FPS table or size.')
        differences = 0
        for i in changed:
            name = donor.full_name(i+1)
            kind = donor.class_name(donor.exports[i])
            require((name == 'Default__YCamera' and kind == 'YCamera') if i == 20795 else
                    (name.startswith('Default__YPlayerCamDP_PlayerPawn4.CMN_') and kind == 'YPlayerCamMode'),
                    'Unexpected FPS camera object '+name)
            differences += sum(a != b for a,b in zip(data(donor,i), data(base,i), strict=True))
        require(differences == 275, 'Unexpected camera defaults.')
        return donor, changed
    for i in changed:
        name, kind, sha = OBJECTS[i]
        require(donor.full_name(i+1) == name and donor.class_name(donor.exports[i]) == kind and
                hashlib.sha256(data(donor, i)).hexdigest() == sha, 'Unexpected art in '+name)
        require(relocate(donor, i, donor.exports[i]['off']) == data(donor, i),
                'Invalid bulk data in '+name)
    return donor, changed


def apply(root, sources, keep_weapon, keep_hat, *, validate_host=check_weapon_tables):
    """Use the selected weapon mesh and texture together, and respect a fitted Lugo."""
    root = _private(root, STAGING)
    require(root.is_dir() and sources, 'Missing add-on stage or source.')
    target = _private(root / game.COOK / CORE, root)
    inputs = [_private(path, root) for path in sources]
    require(all(p.is_file() and p != target and p.name.casefold() == 'srgame.upk' for p in inputs),
            'Expected a separate staged SRGame.upk for each add-on.')
    base = stock.stock(CORE)
    host = read(target) if target.exists() else base
    # An overhaul validator can repair the host before add-on comparison.
    # Persist those repairs even when the requested objects already match.
    repaired = host is not base and validate_host(host, base)
    edits = {}
    for path in inputs:
        donor, changed = _donor(path, base)
        for i in changed:
            if i == CAP:
                if keep_hat and not same(host, base, CAP):
                    continue
            elif i in (AA12, DIFFUSE) and keep_weapon:
                continue
            if i in edits:
                require(same(edits[i], donor, i), 'Inconsistent duplicate add-on artwork.')
            elif not same(host, donor, i):
                # Only the verified standalone No Hat edits this object alone.
                # A bundled Chapter 14 edit cannot override a campaign cap.
                require(same(host, base, i) or
                        (i == CAP and changed == EDITS[NO_HAT] and _delta_cap(host)),
                        'Another selection already changes '+base.full_name(i+1))
                edits[i] = donor
    if not edits and not repaired and target.exists():
        return 0

    buf = bytearray(host.data)
    buf[:host.nameoff] = game.npc.original_header(host)
    for i, donor in sorted(edits.items()):
        buf += bytes(-len(buf) % 16)
        payload = relocate(donor, i, len(buf))
        require(len(buf)+len(payload) < 2**31, 'Merged core exceeds engine size limit.')
        struct.pack_into('<ii', buf, host.exports[i]['entry']+32, len(payload), len(buf))
        buf += payload

    target.parent.mkdir(parents=True, exist_ok=True)
    tmp = None
    try:
        with tempfile.NamedTemporaryFile(prefix='.art-', suffix='.upk', dir=target.parent, delete=False) as f:
            tmp = Path(f.name)
            f.write(buf)
        result = Package(tmp)
        require(not result.chunks and result.data == buf and result.expcount == host.expcount,
                'Failed to verify the completed SRGame package.')
        check_tables(result, host)
        for i in range(host.expcount):
            if i in edits:
                require(same(result, edits[i], i) and
                        data(result, i) == relocate(edits[i], i, result.exports[i]['off']),
                        'Verification failed for '+base.full_name(i+1))
            elif data(result, i) != data(host, i):
                raise ValueError('Unexpected edit to '+host.full_name(i+1))
        os.replace(tmp, target)
    finally:
        if tmp is not None:
            tmp.unlink(missing_ok=True)
    return len(edits)


if __name__ == '__main__':
    try:
        folder, guns, hat, *paths = sys.argv[1:]
        require(guns in ('0','1') and hat in ('0','1'), 'Invalid selection flags.')
        print(apply(Path(folder), [Path(p) for p in paths], guns == '1', hat == '1'))
    except Exception as exc:
        sys.exit('SRGame add-ons - '+(str(exc) or 'could not validate package layout'))
