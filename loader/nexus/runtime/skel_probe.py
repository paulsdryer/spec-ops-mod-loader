import struct

def read_props(pk, d, o):
    props = []
    while True:
        ni, nn = struct.unpack_from("<ii", d, o); o += 8
        name = pk.name(ni, nn)
        if name == "None":
            break
        ti, tn = struct.unpack_from("<ii", d, o); o += 8
        typ = pk.name(ti, tn)
        size, aidx = struct.unpack_from("<ii", d, o); o += 8
        extra = None
        if typ == "BoolProperty":
            extra = d[o]; o += 1
        elif typ == "StructProperty":
            si, sn = struct.unpack_from("<ii", d, o); o += 8; extra = pk.name(si, sn)
        elif typ == "ByteProperty":
            ei, en = struct.unpack_from("<ii", d, o); o += 8; extra = pk.name(ei, en)
        assert 0 <= size and o + size <= len(d), "Property extends outside this object"
        val = d[o:o + size]; o += size
        props.append((name, typ, size, aidx, extra, val))
    return props, o
