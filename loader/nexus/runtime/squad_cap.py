"""Remove Lugo's retail cap on private loader stages, preserving each overhaul's own packages."""
import hashlib
import mmap
import os
from pathlib import Path
import stat
import struct
import sys
import tempfile
import types

if not __debug__:
    raise RuntimeError("The cap verifier requires Python assertions.")
import fix as cap
import upk
from aifactory import walk_props

from stock import STAGING as STAGE
CORE_CAP = cap.lugo_cap.SRGAME_CAP
PAWNS = ('SRGame.YPawn_Lugo', 'SRGame.YPawn_FakeLugo')


def _read(pkfile, image):
    # Bind the package reader's raw source locally. Never alter upk.open for other imports.
    init = upk.Package.__init__
    handle = types.SimpleNamespace(read=lambda: image)
    local = dict(init.__globals__, open=lambda *_: handle)
    pk = upk.Package.__new__(upk.Package)
    types.FunctionType(init.__code__, local)(pk, pkfile)
    assert (pk.ver, pk.lic) == (740, 26) and pk.hdrsize <= len(pk.data)
    return pk


def _clear_ref(pk, index, key, ids, start):
    d = cap.serial(pk, index)
    for field, typ, at, length, _ in walk_props(pk, d, start)[0]:
        if field == key and typ == 'ObjectProperty' and length == 4:
            ref = cap.int_at(d, at)
            if ref in ids:
                return d[:at] + bytes(4) + d[at+4:]
            if key == 'm_LugosCapMesh':
                assert ref == 0, 'Unknown custom Lugo cap'
            return None
    assert key != 'm_LugosCapMesh', 'No known cap property on Lugo'


def _factory(pk, index, ids):
    # Preserve spawn weapons, scripts, health, placement and the other squad members.
    raw = cap.serial(pk, index)
    d = bytearray(raw)
    matched = False
    for name, ty, at, size, _ in walk_props(pk, d, 4)[0]:
        if name != 'SpawnSets':
            continue
        assert ty == 'ArrayProperty'
        cur = at+4
        for _ in range(cap.int_at(d, at)):
            row, cur = walk_props(pk, d, cur)
            refs = {n: pk.full_name(cap.int_at(d, pos)) for n, t, pos, sz, _ in row
                    if t == 'ObjectProperty' and sz == 4}
            cc = refs.get('m_characterCustomizerClassOverride') or refs.get('m_characterCustomizerClass')
            if cc != 'SRAssets.YCC_Lugo' or refs.get('PawnClass') not in PAWNS:
                continue
            flag, = [b for n, t, _, _, b in row if n == 'm_suppressAttachments' and t == 'BoolProperty']
            assert d[flag] in (0, 1)
            matched = True
            d[flag] = 1
        assert cur == at+size
    if not matched:
        return None
    slot = cap.attachment_list(pk, d)
    if slot and slot[2]:
        start, n, count = slot
        assert count == 1 and cap.int_at(d, n+4) in ids
        end = walk_props(pk, d, 4)[1]
        struct.pack_into('<i', d, start-16, 36)
        struct.pack_into('<i', d, n-8, 4)
        struct.pack_into('<i', d, n, 0)
        del d[n+4:n+8]
        assert cap.attachment_list(pk, d) == (start, n, 0)
        assert walk_props(pk, d, 4)[1] == end-4 and d[end-4:] == raw[end:]
    return bytes(d) if d != raw else None


def _plan(pk):
    ids = cap.cap_ids(pk)
    edits = {}

    def put(i, kind, body):
        if body is not None:
            assert i not in edits and 0 < len(body) <= pk.exports[i]['size']
            edits[i] = kind, body

    if not ids:
        return edits
    for ref in ids:
        if ref <= 0:
            continue
        if pk.full_name(ref) == CORE_CAP:
            cdo = cap.index(pk, 'Default__YPawn_Lugo')
            put(cdo, 'cap default', _clear_ref(pk, cdo, 'm_LugosCapMesh', {ref}, 4))
            timer = cap.index(pk, 'YPawn_Lugo.PostBeginPlay')
            put(timer, 'cap timer', cap.timer(pk, timer))
            # The verified Volume Five No Hat mesh is already a replacement.
            # Keep the default, timer and attachment cleanup, but never interpret
            # that tiny mesh as the retail cap. Normalize its inline offset first.
            if pk.exports[ref-1]['size'] == 2845:
                from overlay_merge import relocate
                digest = hashlib.sha256(relocate(pk, ref-1, 0)).hexdigest()
                if digest == 'fa9039f33c27d794bf26b6bf6cf96d434588f18969cf8cb543e1d9be0f71046a':
                    continue
        put(ref-1, 'cap mesh', cap.invisible(pk, ref-1))
    for i, entry in enumerate(pk.exports):
        cls = pk.class_name(entry)
        if cls == 'YSeqAct_AIFactory':
            put(i, 'Lugo spawn cap', _factory(pk, i, ids))
        elif cls in ('StaticMeshComponent', 'YStaticMeshComponent'):
            if any(struct.pack('<i', ref) in cap.serial(pk, i) for ref in ids):
                put(i, 'cutscene cap', _clear_ref(pk, i, 'StaticMesh', ids, 8))
    return edits


def _patch(pk, image, edits):
    # All writes fit the original serial. AO2's core is just below the 2 GiB limit.
    spans = sorted((e['off'], e['off']+e['size']) for e in pk.exports if e['size'])
    assert all(pk.hdrsize <= a < b <= len(image) for a,b in spans)
    assert all(a[1] <= b[0] for a,b in zip(spans, spans[1:]))
    pending = {}
    for i, (kind, body) in edits.items():
        e = pk.exports[i]
        start, length = e['off'], e['size']
        assert pk.expoff <= e['entry'] < pk.depoff-35
        assert struct.unpack_from('<ii', image, e['entry']+32) == (length, start)
        assert image[start:start+length] == cap.serial(pk, i)
        pending[start] = body.ljust(length, b'\0')
        if length != len(body):
            pending[e['entry']+32] = struct.pack('<i', len(body))
    originals = {at: image[at:at+len(data)] for at, data in pending.items()}
    try:
        for at, data in pending.items():
            image[at:at+len(data)] = data
        image.flush()
        check = _read(pk.path, image)
        assert not check.chunks and check.names == pk.names and check.imports == pk.imports
        for i, (a, b) in enumerate(zip(pk.exports, check.exports, strict=True)):
            if i in edits:
                body = edits[i][1]
                assert b == dict(a, size=len(body)) and cap.serial(check, i) == body
            else:
                assert a == b
        assert not _plan(check), 'Cap cleanup did not converge'
    except BaseException:
        for at, data in originals.items():
            image[at:at+len(data)] = data
        image.flush()
        raise
    return {pk.full_name(i+1): kind for i, (kind, _) in edits.items()}


def _expand(pk, original, out):
    # Remove only compressed chunk descriptors, keeping the whole summary after them.
    first, _, physical, _ = pk.chunks[0]
    assert first == pk.nameoff and physical == first+16*len(pk.chunks)
    assert pk.after_chunks == pk.compression_pos+8+16*len(pk.chunks)
    header = bytearray(original[:pk.compression_pos]) + bytes(8) + original[pk.after_chunks:physical]
    assert len(header) == first
    struct.pack_into('<I', header, pk.flags_pos, pk.flags & ~0x02000000)
    out.write(header)
    out.write(memoryview(pk.data)[first:])
    out.flush()
    with mmap.mmap(out.fileno(), 0) as image:
        assert len(image) == len(pk.data) and image[:first] == header
        for at in range(first, len(image), 1 << 20):
            assert image[at:at+(1 << 20)] == pk.data[at:at+(1 << 20)]
        return _patch(pk, image, _plan(pk))


def apply(path):
    """Patch one staged UPK. Return affected export paths, or {} if already clear."""
    src = Path(path).absolute()
    if src.suffix.lower() != '.upk' or not src.is_relative_to(STAGE) or src.resolve(strict=True) != src:
        raise ValueError('Lugo cap edits require an isolated loader stage')
    if any(p.lstat().st_file_attributes & stat.FILE_ATTRIBUTE_REPARSE_POINT for p in (src, *src.parents)):
        raise ValueError('Linked stage paths cannot be edited')
    if src.stat().st_nlink != 1 or not src.is_file():
        raise ValueError('Linked stage files cannot be edited')
    temp = None
    try:
        with src.open('r+b') as f, mmap.mmap(f.fileno(), 0) as image:
            pk = _read(src, image)
            edits = _plan(pk)
            if not edits:
                return {}
            if not pk.chunks:
                return _patch(pk, image, edits)
            with tempfile.NamedTemporaryFile(dir=src.parent, suffix='.cap-stage', delete=False) as work:
                temp = Path(work.name)
                result = _expand(pk, image, work)
        os.replace(temp, src)
        return result
    finally:
        if temp is not None:
            temp.unlink(missing_ok=True)
