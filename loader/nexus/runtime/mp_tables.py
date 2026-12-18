"""Expand verified UE3 tables in a private stage, preserving inline offsets."""
from upk import Package
import os
import struct


def _i32(b, o):
    return struct.unpack_from("<i", b, o)[0]


def _flags_pos(raw):
    
    n = _i32(raw, 12)
    return 16 + (n if n >= 0 else -2 * n)


def bulk_header_ok(raw, c, e_end):
    
    flags, count, size = struct.unpack_from("<iii", raw, c - 12)
    if not (0 <= flags <= 0xFFF and count >= 0 and size >= 0 and c + 4 + size <= e_end):
        return False
    if not flags & 0x92 and (size < count or (size % count if count else size)):
        return False
    return True


def bulk_positions(raw, pk):
    
    out, n = [], len(raw)
    cls_of = getattr(pk, "class_name", None)
    exps = pk.exports

    def skipped(e):
        if cls_of is None:                   # (a stand-in with only .exports: no class / outer info)
            return False
        try:
            ec = cls_of(e)
        except Exception:
            return False
        if ec.endswith("Property") or ec in ("Function", "State", "Class", "Enum", "Const", "ScriptStruct", "TextBuffer"):
            return True
        x, hops = e, 0
        while x is not None and hops < 64:
            if str(x.get("name", "")).startswith("Default__"):
                return True
            o = x.get("outer", 0)
            x = exps[o - 1] if isinstance(o, int) and 0 < o <= len(exps) else None
            hops += 1
        return False
    for e in exps:
        if e["size"] < 16:
            continue
        found = []
        p, hi = e["off"] + 12, e["off"] + e["size"] - 4           # candidates c in [p, hi]
        while p <= hi:
            k = (p + 4) >> 8
            wend = min(hi, (k << 8) + 251)                       # the last c with (c + 4) >> 8 == k
            pat = k.to_bytes(3, "little")
            q = raw.find(pat, p + 1, wend + 4)
            while q >= 0:
                c = q - 1
                if raw[c] == (c + 4) & 0xFF and bulk_header_ok(raw, c, e["off"] + e["size"]):
                    found.append(c)
                q = raw.find(pat, q + 1, wend + 4)
            p = wend + 1
        if found and not skipped(e):
            out += found
    return out


def grow(raw, pk, names, imports, entries):
    
    raw = bytes(raw)
    pf = _flags_pos(raw)
    name_count, name_off, exp_count, exp_off = _i32(raw, pf + 4), _i32(raw, pf + 8), _i32(raw, pf + 12), _i32(raw, pf + 16)
    imp_count, imp_off, dep_off, guid_off = _i32(raw, pf + 20), _i32(raw, pf + 24), _i32(raw, pf + 28), _i32(raw, pf + 32)
    assert name_count == len(pk.names) and exp_count == len(pk.exports) and imp_count == len(pk.imports)
    o = name_off
    for _ in range(name_count):
        ln = _i32(raw, o)
        o += 4 + (ln if ln > 0 else -2 * ln) + 8
    name_end = o
    flags = raw[name_end - 8:name_end]
    name_blob = b"".join(struct.pack("<i", len(n) + 1) + n.encode("ascii") + b"\0" + flags for n in names)
    imp_end = imp_off + 28 * imp_count
    assert name_end <= imp_off and imp_end <= exp_off, "unexpected table order"
    entry_len = lambda at: 48 + 4 * _i32(raw, at + 44) + 20
    last = pk.exports[-1]["entry"]
    table_end = last + entry_len(last)
    assert dep_off == table_end and guid_off - dep_off == 4 * exp_count and not any(raw[dep_off:guid_off]), \
        "the depends map is not one empty entry per export after the export table"
    ins = [(name_end, name_blob), (imp_end, b"".join(imports)), (table_end, b"".join(entries)),
           (guid_off, b"\0" * (4 * len(entries)))]
    assert name_end <= imp_end < table_end < guid_off
    bulk = bulk_positions(raw, pk)

    def moved(v):
        return v + sum(len(b) for at, b in ins if v >= at)
    out = bytearray()
    prev = 0
    for at, b in ins:
        out += raw[prev:at] + b
        prev = at
    out += raw[prev:]
    struct.pack_into("<i", out, 8, moved(_i32(raw, 8)))          # TotalHeaderSize
    for k in (16, 24, 28, 32, 44):                               # Export, Import, Depends, ImportExportGuids, Thumbnail
        v = _i32(raw, pf + k)
        if v:
            struct.pack_into("<i", out, pf + k, moved(v))
    struct.pack_into("<i", out, pf + 4, name_count + len(names))
    struct.pack_into("<i", out, pf + 12, exp_count + len(entries))
    struct.pack_into("<i", out, pf + 20, imp_count + len(imports))
    g = pf + 64
    gens = _i32(raw, g)
    if gens > 0:
        lg = g + 4 + (gens - 1) * 12
        if _i32(raw, lg) == exp_count:
            struct.pack_into("<i", out, lg, exp_count + len(entries))
        if _i32(raw, lg + 4) == name_count:
            struct.pack_into("<i", out, lg + 4, name_count + len(names))
    for e in pk.exports:
        if e["off"]:
            struct.pack_into("<i", out, moved(e["entry"]) + 36, moved(e["off"]))
    for c in bulk:
        struct.pack_into("<i", out, moved(c), moved(_i32(raw, c)))
    return out, len(bulk)


def _reopen(raw, tmp):
    with open(tmp, "wb") as f:
        f.write(raw)
    try:
        return Package(tmp)
    finally:
        os.remove(tmp)


def _append(raw, pk, idx, blob):
    while len(raw) % 16:
        raw.append(0)
    off = len(raw)
    raw += blob
    struct.pack_into("<ii", raw, pk.exports[idx - 1]["entry"] + 32, len(blob), off)
    return off
