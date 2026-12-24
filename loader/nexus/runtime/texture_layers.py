"""Layer verified music, camera, cap and squad changes over a private overhaul stage."""
from copy import copy
import os
import struct
import tempfile
from pathlib import Path
import sys

import squad_layers as squad
import core_addons
from campaign_layers import private
from overlay_merge import check_overhaul, normalize_beta
from overlay_merge import STAGING, check_tables, data, game, merge, relocate, require, same


def validate_host(host, retail):
    """Accept a regenerated GUID only for a verified texture-only recook."""
    at = retail.flags_pos + 48
    head = game.npc.original_header(host)
    original = game.npc.original_header(retail)
    require(host is not retail and host.flags_pos == retail.flags_pos and
            head[:at] == original[:at] and head[at+16:] == original[at+16:],
            'The texture package summary differs from retail.')

    # Compare every table and export against retail, substituting the recook's
    # GUID on a temporary reference. Keep the texture pack's own GUID on disk.
    reference = copy(retail)
    reference.data = bytearray(retail.data)
    reference.data[at:at+16] = head[at:at+16]
    check_tables(host, reference)
    del reference

    changed = 0
    for i, entry in enumerate(host.exports):
        moved = entry['off'] != retail.exports[i]['off']
        edited = not same(host, retail, i)
        if not edited and not (moved and host.class_name(entry) == 'Texture2D'):
            continue
        require(host.class_name(entry) == 'Texture2D',
                'Texture pack also changes '+host.full_name(i+1))
        # A moved export with byte-identical mip headers may still point to
        # its old address. External mips keep their own texture-cache offsets.
        require(relocate(host, i, entry['off']) == data(host, i),
                'Invalid texture data for '+host.full_name(i+1))
        changed += int(edited)
    require(changed or head == original, 'A new package GUID has no matching texture changes.')


def soundtrack(root, cooked, verified, campaign_files=None):
    # My Mix adds sequence objects and pause script exports. They must retain
    # their indices. Transplant only verified texture exports onto those tables.
    folder = root/'Soundtrack'/game.DLC
    files = sorted(folder.rglob('*.upk'))
    require(len(files) == 84 and len({f.name.casefold() for f in files}) == len(files),
            'Incomplete or duplicate soundtrack packages.')
    for n, src in enumerate(files, 1):
        private(src, root)
        if campaign_files and src.name.casefold() in campaign_files:
            # Merge music into the gameplay package before applying any HD art.
            # This also handles shared radio packages that have no HD version.
            target = campaign_files[src.name.casefold()]
            private(target, root)
            try:
                retail = squad.stock.stock(src.name)
                with tempfile.TemporaryDirectory(dir=root, prefix='music-') as tmp:
                    out = Path(tmp)/src.name
                    merge(retail, [squad.read(target), squad.read(src)], out, src.name)
                    os.replace(out, target)
            except Exception as exc:
                raise ValueError(src.name+' - '+(str(exc) or 'Cannot merge campaign audio.')) from exc
            continue
        dst = cooked/src.name
        if not dst.exists():
            require(src.name.casefold() != 'srgame.upk', 'Missing texture core.')
            target = root/game.DLC/src.relative_to(folder)
            target.parent.mkdir(parents=True, exist_ok=True)
            require(target.resolve() == target and not target.exists(), 'Duplicate soundtrack destination.')
            os.rename(src, target)
            continue
        private(dst, root)
        print('PROGRESS', n, len(files), src.name, flush=True)
        try:
            base = squad.stock.stock(src.name)
            textures = squad.read(dst)
            validate_host(textures, base)
            music = squad.read(src)
            check_tables(music, base)
            with tempfile.TemporaryDirectory(dir=root, prefix='mix-') as tmp:
                output = Path(tmp)/src.name
                merge(base, [music, textures], output, src.name, overhaul='base textures')
                verified[src.name.casefold()] = game.sha(output)
                os.replace(output, dst)
        except Exception as exc:
            raise ValueError(src.name+' - '+(str(exc) or 'Cannot merge music and textures.')) from exc


def campaign(root, cooked, verified):
    """Use the extended gameplay tables as the host. Never renumber mission scripts."""
    source = root/'Campaign'/'SRGame'
    base = root/'SRGame'
    files = sorted(p for p in source.rglob('*') if p.is_file())
    seen = set()
    require(files and (source/'CookedPCConsole/SRGame.upk').is_file(),
            'Missing campaign core.')
    for n, src in enumerate(files, 1):
        private(src, root)
        rel = src.relative_to(source)
        key = src.name.casefold()
        require(key not in seen, 'Duplicate campaign file '+src.name)
        seen.add(key)
        if rel.as_posix().casefold() == 'localization/int/srgame.int':
            require(not (base/rel).exists(), 'Both layers supply campaign text.')
            (base/rel).parent.mkdir(exist_ok=True, parents=True)
            os.rename(src, base/rel)
            continue
        require(src.suffix.casefold() == '.upk' and
                rel.as_posix().lower().startswith(('cookedpcconsole/', 'dlc/pcconsole/dlc1/')),
                'Unexpected campaign file '+src.name)
        target = cooked/src.name
        if not target.exists():
            require(key != 'srgame.upk', 'Missing texture core.')
            target = base/rel
            require(target.resolve() == target and not target.exists(),
                    'Duplicate campaign destination '+src.name)
            target.parent.mkdir(exist_ok=True, parents=True)
            os.rename(src, target)
            continue
        private(target, root)
        print('PROGRESS', n, len(files), src.name, flush=True)
        try:
            retail = squad.stock.stock(src.name)
            textures = squad.read(target)
            validate_host(textures, retail)
            gameplay = squad.read(src)
            with tempfile.TemporaryDirectory(dir=root, prefix='campaign-') as tmp:
                output = Path(tmp)/src.name
                merge(retail, [gameplay, textures], output, src.name, overhaul='campaign textures')
                verified[key] = game.sha(output)
                os.replace(output, target)
            del gameplay, textures, retail
        except Exception as exc:
            raise ValueError(src.name+' - '+(str(exc) or 'Could not combine campaign textures.')) from exc


def _overhaul_core(host, base):
    check_overhaul(host, base)
    # Repair Beta 6's 159 shifted bulk positions before preserving the host.
    # The existing layout check leaves other and already repaired cores alone.
    return normalize_beta(host, base)


def fitted_squad(root):
    """These outfits were built on the campaign itself. Keep their new material
    indices only after proving the entire non-player portion is unchanged."""
    source = root/'Squad/SRGame'
    toc = source/'PCConsoleTOC.txt'
    private(toc, root)
    caches = sorted(source.rglob('*.tfc'))
    lines = toc.read_bytes().splitlines()
    require(caches and lines and lines[-1].split()[0] == str(toc.stat().st_size).encode(),
            'Incomplete squad cache index.')
    for cache in caches:
        private(cache, root)
        entry = (str(cache.stat().st_size)+' 0 0 ..\\SRGame\\CookedPCConsole\\'+cache.name+' 0').encode('ascii')
        require(cache.stat().st_size and lines.count(entry) == 1, 'Missing cache record for '+cache.name)
    maps = sorted(source.rglob('*.upk'))
    require(maps, 'Missing fitted squad missions.')
    for n, path in enumerate(maps, 1):
        private(path, root)
        target = root/game.DLC/path.name
        private(target, root)
        print('PROGRESS', n, len(maps), path.name, flush=True)
        try:
            base, outfit = squad.read(target), squad.read(path)
            check_tables(outfit, base)
            require(base.imports == outfit.imports and
                    outfit.names[base.namecount:] in ([], ['FieldWalker', 'FieldAdams', 'FieldLugo']),
                    'Unrecognized outfit tables.')
            retain = []
            for i, e in enumerate(outfit.exports):
                if i < base.expcount and same(base, outfit, i):
                    continue
                typ = outfit.class_name(e)
                allowed = ('Texture2D', 'SkeletalMesh') if i < base.expcount else ('Texture2D', 'MaterialInstanceConstant')
                player = outfit.full_name(i+1).upper().startswith('CH_PLAYER_')
                if not player and i < base.expcount and typ == 'Texture2D':
                    # Some outfits include older Konrad textures in Dolls House.
                    retain.append(i)
                    continue
                require(typ in allowed and player,
                        'Outfit also changes '+outfit.full_name(i+1))
                if typ == 'Texture2D':
                    for key, _, pos, _, _ in game.fix.walk_props(outfit, data(outfit,i), 4)[0]:
                        if key == 'TextureFileCacheName':
                            name = outfit.names[int.from_bytes(data(outfit,i)[pos:pos+4], 'little')]
                            if name in ('FieldWalker', 'FieldAdams', 'FieldLugo'):
                                require(any(p.stem == name for p in caches), 'Missing cache '+name)
            if retain:
                require(not outfit.chunks, 'Compressed fitted squad package.')
                buf = bytearray(outfit.data)
                for i in retain:
                    buf += bytes(-len(buf) % 16)
                    body = relocate(base, i, len(buf))
                    struct.pack_into('<ii', buf, outfit.exports[i]['entry']+32, len(body), len(buf))
                    buf += body
                path.write_bytes(buf)
                result = squad.read(path)
                check_tables(result, outfit)
                for i in range(outfit.expcount):
                    assert same(result, base if i in retain else outfit, i)
            os.replace(path, target)
        except Exception as exc:
            raise ValueError(path.name+' - '+(str(exc) or 'Incompatible fitted squad.')) from exc
    for path in [toc, *caches]:
        target = root/'SRGame'/path.relative_to(source)
        require(target.resolve() == target and not target.exists(), 'Duplicate squad file '+path.name)
        target.parent.mkdir(parents=True, exist_ok=True)
        os.rename(path, target)


def run(root, mode, mix='0', fps='0', hat='0', kind='textures'):
    root = Path(root).absolute()
    require(root.resolve(strict=True) == root and STAGING in root.parents and
            mode in ('look', 'lugo', 'import', 'none') and
            all(flag in ('0', '1') for flag in (mix, fps, hat)) and
            kind in ('textures', 'overhaul', 'campaign', 'configured') and (kind != 'overhaul' or mix == '0'),
            'Expected a private overhaul stage.')
    cooked = root/game.COOK
    verified = {}

    def check_host(host, base):
        digest = verified.get(Path(base.path).name.casefold())
        if digest is None:
            validate_host(host, base)
        else:
            require(game.sha(Path(host.path)) == digest, 'Combined package changed during staging.')
            check_tables(host, base, overhaul_host=True)

    if kind == 'configured' and mode == 'import' and (root/'Squad/SRGame/PCConsoleTOC.txt').exists():
        fitted_squad(root)
        mode = 'none'
    if mix == '1':
        shared = {}
        if kind in ('campaign', 'configured'):
            directory = root/('Campaign/SRGame' if kind == 'campaign' else 'SRGame')
            for path in directory.rglob('*.upk'):
                key = path.name.casefold()
                require(key not in shared, 'Duplicate campaign file '+path.name)
                shared[key] = path
        soundtrack(root, cooked, verified, shared)
    if kind == 'campaign':
        campaign(root, cooked, verified)
    core = cooked/'SRGame.upk'
    donors = []
    for enabled, folder, digest in ((fps, 'Camera', core_addons.FPS),
                                    (hat, 'NoHat', core_addons.NO_HAT)):
        if enabled == '1':
            donor = root/folder/game.COOK/'SRGame.upk'
            private(donor, root)
            require(game.sha(donor) == digest, 'Unrecognized '+folder+' package.')
            donors.append(donor)
    if donors:
        private(core, root)
        require(core.is_file(), 'Missing overhaul SRGame.upk.')
        # Merge once, verifying every unaffected export before replacing the stage.
        core_addons.apply(root, donors, False, False,
                          validate_host=_overhaul_core if kind in ('overhaul', 'configured') else check_host)
        verified['srgame.upk'] = game.sha(core)
    if mode == 'none':
        return
    if kind in ('overhaul', 'configured'):
        squad.run(root, mode)
        return
    # Every supported squad mission occurs in the cooked 0.8.9 set. Fail on a
    # partial pack instead of silently dropping in a complete retail mission.
    for donor in (root/'Squad/SRGame').rglob('*.upk'):
        private(donor, root)
        require((cooked/donor.name).is_file(), 'Missing texture package '+donor.name)
        private(cooked/donor.name, root)
    if mode == 'lugo':
        private(core, root)
        check_host(squad.read(core), squad.stock.stock(core.name))
    # The existing squad merger allows only changed CH_PLAYER_ art and the
    # known storm attachment fixups. It rebuilds Lugo's cap on the host maps
    # and core, then verifies all other exports against the texture pack.
    squad.run(root, mode, validate_host=check_host)


if __name__ == '__main__':
    run(*sys.argv[1:])
