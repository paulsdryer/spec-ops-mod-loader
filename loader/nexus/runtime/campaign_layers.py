"""Compose catalog squad outfits with admitted campaign add-ons in a private stage."""
from pathlib import Path
import stat
import sys

import squad_layers as squad
from overlay_merge import STAGING, NAMES, game, require, check_tables

BOSS_MAPS = {'sp_bridge_p.upk', 'sp_bridge_03a_k.upk'}


def private(path, base):
    require(base in path.parents and path.resolve(strict=True) == path and
            not any(p.lstat().st_file_attributes & stat.FILE_ATTRIBUTE_REPARSE_POINT
                    for p in (path, *path.parents) if base in p.parents or p == base),
            'Campaign files must be inside a private loader stage.')
    require(path.is_file() and path.stat().st_nlink == 1, 'Linked campaign files are unsupported.')


def normalize(path, name):
    """Some chapter recooks regenerated the summary GUID. Never change an
    unrelated package or relax the general overlay verifier for those recooks.
    """
    stock = squad.stock.stock(name)
    pkg = squad.read(path)
    at = stock.flags_pos + 48
    guid = stock.data[at:at+16]
    old = pkg.data[at:at+16]
    if guid == old:
        return
    require(pkg.flags_pos == stock.flags_pos and at+16 <= pkg.nameoff, 'Unknown package summary.')
    pkg.data = pkg.data[:at] + guid + pkg.data[at+16:]
    # This checks retail name/import/dependency tables, export metadata and
    # serial ranges. Further layers still pass the normal per-object merge.
    check_tables(pkg, stock)
    with path.open('r+b') as f:
        f.seek(at)
        require(f.read(16) == old, 'Chapter changed during staging.')
        f.seek(at)
        require(f.write(guid) == 16, 'Could not write chapter identity.')
        f.seek(at)
        require(f.read(16) == guid, 'Could not verify chapter identity.')


def run(root, mode, *layers):
    root = Path(root).absolute()
    require(root.resolve(strict=True) == root and STAGING in root.parents and
            mode in ('none', 'look', 'lugo') and layers, 'Expected a private campaign stage.')
    selected = {Path(d).absolute() for d in layers}
    folder = root/'Layers'
    require(len(selected) == len(layers) and all(
        d.parent == folder and d.resolve(strict=True) == d and (d/'SRGame').is_dir()
        for d in selected), 'Invalid campaign layer.')

    chapters = {}
    for layer in sorted(selected):
        for dest in (layer/'SRGame').rglob('*.upk'):
            key = dest.name.casefold()
            if not key.startswith('sp_'):
                continue  # Voice packs and settings are handled by the normal overlay.
            if key in chapters:
                raise ValueError('Both '+chapters[key].parent.name+' and '+dest.parent.name+
                                 ' replace '+dest.name+'. Choose one version of this chapter.')
            private(dest, layer/'SRGame')
            chapters[key] = dest

    others = {f.name.casefold() for layer in folder.iterdir() if layer not in selected
              for f in (layer/'SRGame').rglob('*.upk')}
    donors = {}
    for src in (root/'SRGame').rglob('*.upk'):
        key = src.name.casefold()
        if key not in chapters:
            continue
        name = NAMES.get(key)
        if (mode == 'none' or src.parent != root/game.DLC or not name or
            not (name in game.targets or name in game.scarves.FILES)):
            others.add(key)
            continue
        private(src, root/'SRGame')
        require(key not in donors, 'Duplicate squad donor for '+name)
        donors[key] = src

    shared = sorted(chapters.keys() & (donors.keys() | others))
    for n, key in enumerate(shared, 1):
        dest = chapters[key]
        name = NAMES.get(key)
        require(name, 'No verified retail baseline for '+dest.name)
        print('PROGRESS', n, len(shared), name, flush=True)
        try:
            boss = dest.parent.name.casefold() == 'ch14-something-heavy'
            if key in donors:
                count = squad.combine(name, donors[key], dest, mode,
                                      keep_boss=boss and key in BOSS_MAPS)
                if mode == 'lugo':
                    squad.squad_cap.apply(dest)
                print('Checked', name, count, 'squad exports', flush=True)
            if key in others and not boss:
                normalize(dest, name)
        except Exception as exc:
            raise ValueError(name+' - '+(str(exc) or 'Cannot verify this mission layout.')) from exc

    # No gameplay file is moved. Retire the duplicate staged donors only
    # once all requested mission transformations have verified successfully.
    for src in donors.values():
        private(src, root/'SRGame')
        src.unlink()


if __name__ == '__main__':
    run(*sys.argv[1:])
