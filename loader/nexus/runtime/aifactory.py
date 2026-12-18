import struct

def walk_props(pk, d, o):
    """Yields (name, type, value_offset, size, extra) for each tag until None; returns end offset via StopIteration."""
    out = []
    while True:
        ni, nn = struct.unpack_from("<ii", d, o)
        name = pk.name(ni, nn)
        if name == "None":
            return out, o + 8
        ti, tn = struct.unpack_from("<ii", d, o + 8)
        typ = pk.name(ti, tn)
        size = struct.unpack_from("<i", d, o + 16)[0]
        p = o + 24
        extra = None
        if typ == "BoolProperty":
            extra = p; p += 1
        elif typ in ("StructProperty", "ByteProperty"):
            p += 8
        assert 0 <= size and p + size <= len(d), "Property extends outside this object"
        out.append((name, typ, p, size, extra))
        o = p + size
