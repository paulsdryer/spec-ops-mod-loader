"""Merge squad art into High Resolution Textures 0.8.9 in a private stage."""
from copy import copy
from pathlib import Path
import sys

import squad_layers as squad
from campaign_layers import private
from overlay_merge import STAGING, check_tables, data, game, relocate, require, same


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


def run(root, mode):
    root = Path(root).absolute()
    require(root.resolve(strict=True) == root and STAGING in root.parents and
            mode in ('look', 'lugo', 'import'), 'Expected a private texture stage.')
    cooked = root/game.COOK
    # Every supported squad mission occurs in the cooked 0.8.9 set. Fail on a
    # partial pack instead of silently dropping in a complete retail mission.
    for donor in (root/'Squad/SRGame').rglob('*.upk'):
        private(donor, root)
        require((cooked/donor.name).is_file(), 'Missing texture package '+donor.name)
        private(cooked/donor.name, root)
    if mode == 'lugo':
        core = cooked/'SRGame.upk'
        private(core, root)
        validate_host(squad.read(core), squad.stock.stock(core.name))
    # The existing squad merger allows only changed CH_PLAYER_ art and the
    # known storm attachment fixups. It rebuilds Lugo's cap on the host maps
    # and core, then verifies all other exports against the texture pack.
    squad.run(root, mode, validate_host=validate_host)


if __name__ == '__main__':
    run(*sys.argv[1:])
