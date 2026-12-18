"""Parse / serialize Spec Ops (UE3 v740, lic 26) SkeletalMesh exports."""
import struct
from skel_probe import read_props


class R:
    def __init__(self, d, o=0): self.d, self.o = d, o
    def i32(self): v = struct.unpack_from("<i", self.d, self.o)[0]; self.o += 4; return v
    def u16(self): v = struct.unpack_from("<H", self.d, self.o)[0]; self.o += 2; return v
    def i16(self): v = struct.unpack_from("<h", self.d, self.o)[0]; self.o += 2; return v
    def u8(self): v = self.d[self.o]; self.o += 1; return v
    def f32(self, n=1):
        v = struct.unpack_from("<%df" % n, self.d, self.o); self.o += 4 * n; return v
    def raw(self, n): v = self.d[self.o:self.o + n]; self.o += n; return v


def parse(pk, data):
    """Returns dict with byte ranges and parsed LOD structures; asserts full consumption."""
    m = {}
    props, o = read_props(pk, data, 4)
    m["props"] = props
    m["head"] = data[:o]                     # netindex + props
    r = R(data, o)
    m["bounds"] = r.f32(7)
    nmat = r.i32(); m["materials"] = [r.i32() for _ in range(nmat)]
    m["origin"] = r.raw(12); m["rot_origin"] = r.raw(12)
    nb = r.i32(); m["skel_raw"] = r.raw(52 * nb); m["nbones"] = nb
    m["depth"] = r.i32()
    nlod = r.i32(); m["lods"] = []
    for _ in range(nlod):
        L = {}
        ns = r.i32()
        L["sections"] = [(r.i16(), r.i16(), r.i32(), r.u16(), r.u8()) for _ in range(ns)]
        es = r.i32(); ni = r.i32(); assert es == 2, es
        L["indices"] = struct.unpack_from("<%dH" % ni, data, r.o); r.o += 2 * ni
        na = r.i32(); L["active"] = [r.u16() for _ in range(na)]
        nc = r.i32(); L["chunks"] = []
        for _ in range(nc):
            fv = r.i32(); nr_ = r.i32(); assert nr_ == 0; ns_ = r.i32(); assert ns_ == 0
            nbm = r.i32(); bm = [r.u16() for _ in range(nbm)]
            L["chunks"].append({"first": fv, "bonemap": bm, "rigid": r.i32(), "soft": r.i32(), "maxinf": r.i32()})
        L["size"] = r.i32(); L["nverts"] = r.i32()
        nrb = r.i32(); L["required"] = list(r.raw(nrb))
        bf, bc, bs, bo = r.i32(), r.i32(), r.i32(), r.i32(); assert bc == 0 and bs == 0, (bf, bc, bs)
        L["raw_flags"] = bf
        L["ntex"] = r.i32()
        L["gpu_ntex"] = r.i32(); L["fullprec"] = r.i32(); L["packed"] = r.i32()
        L["ext"] = r.raw(24)
        vs = r.i32(); vn = r.i32()
        L["vstride"] = vs; L["verts_raw"] = r.raw(vs * vn); L["nverts_gpu"] = vn
        L["ninfl"] = r.i32(); assert L["ninfl"] == 0
        m["lods"].append(L)
    m["tail"] = data[r.o:]
    return m


def serialize(m, abs_offset):
    """abs_offset: absolute file position where this export will be written."""
    out = bytearray(m["head"])
    out += struct.pack("<7f", *m["bounds"])
    out += struct.pack("<i", len(m["materials"])) + b"".join(struct.pack("<i", x) for x in m["materials"])
    out += m["origin"] + m["rot_origin"]
    out += struct.pack("<i", m["nbones"]) + m["skel_raw"]
    out += struct.pack("<ii", m["depth"], len(m["lods"]))
    for L in m["lods"]:
        out += struct.pack("<i", len(L["sections"]))
        for s in L["sections"]:
            out += struct.pack("<hhiHB", *s)
        out += struct.pack("<ii", 2, len(L["indices"])) + struct.pack("<%dH" % len(L["indices"]), *L["indices"])
        out += struct.pack("<i", len(L["active"])) + struct.pack("<%dH" % len(L["active"]), *L["active"])
        out += struct.pack("<i", len(L["chunks"]))
        for c in L["chunks"]:
            out += struct.pack("<iiii", c["first"], 0, 0, len(c["bonemap"])) + struct.pack("<%dH" % len(c["bonemap"]), *c["bonemap"])
            out += struct.pack("<iii", c["rigid"], c["soft"], c["maxinf"])
        out += struct.pack("<ii", L["size"], L["nverts"])
        out += struct.pack("<i", len(L["required"])) + bytes(L["required"])
        out += struct.pack("<iii", L["raw_flags"], 0, 0)
        out += struct.pack("<i", abs_offset + len(out) + 4)
        out += struct.pack("<iiii", L["ntex"], L["gpu_ntex"], L["fullprec"], L["packed"]) + L["ext"]
        out += struct.pack("<ii", L["vstride"], L["nverts_gpu"]) + L["verts_raw"]
        out += struct.pack("<i", 0)
    out += m["tail"]
    return bytes(out)
