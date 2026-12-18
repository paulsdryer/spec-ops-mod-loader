"""UE3 package reader for Spec Ops: The Line (ver 740, licensee 26, LZO compressed)."""
import struct, sys, os, time

PKG_TAG = 0x9E2A83C1


def replace_retry(tmp, dst, tries=40):
    """os.replace(tmp, dst), retried for up to ~20 s while Windows refuses it: a virus scan or the search indexer can hold
    a big package for a moment (2026-10-30: "Access is denied" on SRGame.upk at the end of an install)."""
    for i in range(tries):
        try:
            os.replace(tmp, dst)
            return
        except PermissionError:
            if i == tries - 1:
                raise
            time.sleep(0.5)


def lzo1x_decompress(src, out_len):
    dst = bytearray()
    ip = 0
    n = len(src)
    state = "loop"
    t = 0
    if src[0] > 17:
        t = src[0] - 17
        ip = 1
        if t < 4:
            state = "match_next"
        else:
            dst += src[ip:ip + t]; ip += t
            state = "first_literal_run"
    while True:
        if state == "loop":
            t = src[ip]; ip += 1
            if t >= 16:
                state = "match"; continue
            if t == 0:
                while src[ip] == 0:
                    t += 255; ip += 1
                t += 15 + src[ip]; ip += 1
            dst += src[ip:ip + t + 3]; ip += t + 3
            state = "first_literal_run"
        if state == "first_literal_run":
            t = src[ip]; ip += 1
            if t >= 16:
                state = "match"
            else:
                m = len(dst) - (1 + 0x0800) - (t >> 2) - (src[ip] << 2); ip += 1
                assert m >= 0
                for k in range(3):
                    dst.append(dst[m + k])
                state = "match_done"
        if state == "match":
            if t >= 64:
                m = len(dst) - 1 - ((t >> 2) & 7) - (src[ip] << 3); ip += 1
                t = (t >> 5) - 1
            elif t >= 32:
                t &= 31
                if t == 0:
                    while src[ip] == 0:
                        t += 255; ip += 1
                    t += 31 + src[ip]; ip += 1
                m = len(dst) - 1 - ((src[ip] | (src[ip + 1] << 8)) >> 2); ip += 2
            elif t >= 16:
                m = len(dst) - ((t & 8) << 11)
                t &= 7
                if t == 0:
                    while src[ip] == 0:
                        t += 255; ip += 1
                    t += 7 + src[ip]; ip += 1
                m -= (src[ip] | (src[ip + 1] << 8)) >> 2; ip += 2
                if m == len(dst):
                    break
                m -= 0x4000
            else:
                m = len(dst) - 1 - (t >> 2) - (src[ip] << 2); ip += 1
                assert m >= 0
                dst.append(dst[m]); dst.append(dst[m + 1])
                state = "match_done"
            if state == "match":
                cnt = t + 2
                assert 0 <= m < len(dst) and len(dst)+cnt <= out_len
                if m + cnt <= len(dst):
                    dst += dst[m:m + cnt]
                else:
                    # overlapping copy = the last (len - m) bytes repeated (same bytes as the byte-by-byte copy, fast)
                    per = dst[m:]
                    dst += (per * (cnt // len(per) + 1))[:cnt]
                state = "match_done"
        if state == "match_done":
            t = src[ip - 2] & 3
            if t == 0:
                state = "loop"; continue
            state = "match_next"
        if state == "match_next":
            dst += src[ip:ip + t]; ip += t
            t = src[ip]; ip += 1
            state = "match"
    assert len(dst) == out_len
    return bytes(dst)


def fstring(d, o):
    n = struct.unpack_from("<i", d, o)[0]; o += 4
    if n >= 0:
        return d[o:o + n].rstrip(b"\0").decode("latin1"), o + n
    return d[o:o - 2 * n].decode("utf-16le", "replace").rstrip("\0"), o - 2 * n


class Package:
    def __init__(self, path):
        raw = open(path, "rb").read()
        self.path = path
        o = 0
        tag, self.ver, self.lic, self.hdrsize = struct.unpack_from("<IHHI", raw, 0); o = 12
        assert tag == PKG_TAG
        self.folder, o = fstring(raw, o)
        (self.flags, self.namecount, self.nameoff, self.expcount, self.expoff,
         self.impcount, self.impoff, self.depoff) = struct.unpack_from("<8I", raw, o); o += 32
        o += 16  # import/export guids offset, counts, thumbnail offset
        o += 16  # guid
        ngen = struct.unpack_from("<I", raw, o)[0]; o += 4 + 12 * ngen
        self.flags_pos = 12 + 4 + len(self.folder) + 1 if self.folder else 16
        self.compression_pos = o + 8
        self.engine, self.cooker, self.compression, nchunks = struct.unpack_from("<4I", raw, o); o += 16
        assert o + 16*nchunks <= len(raw) and nchunks < 131072
        chunks = [struct.unpack_from("<4I", raw, o + 16 * i) for i in range(nchunks)]
        self.chunks = chunks
        self.after_chunks = o + 16 * nchunks
        if nchunks:
            total = max(c[0] + c[1] for c in chunks)
            assert total <= 0x7fffffff and self.nameoff == chunks[0][0] and 0 < self.nameoff <= len(raw)
            end = self.nameoff
            for uoff, usize, coff, csize in chunks:
                assert end == uoff and 0 < usize and 16 <= csize and coff+csize <= len(raw)
                end += usize
            data = bytearray(total)
            data[:chunks[0][0]] = raw[:chunks[0][0]]
            for uoff, usize, coff, csize in chunks:
                p = coff
                ctag, bsize, ctot, utot = struct.unpack_from("<4I", raw, p); p += 16
                assert ctag == PKG_TAG and utot == usize and 0 < bsize <= 16777216
                nb = (utot + bsize - 1) // bsize
                assert nb < 65536 and 16 + nb*8 + ctot == csize
                blocks = [struct.unpack_from("<2I", raw, p + 8 * i) for i in range(nb)]
                assert sum(a for a,b in blocks) == ctot and sum(b for a,b in blocks) == utot
                p += 8 * nb
                out = bytearray()
                for bc, bu in blocks:
                    assert 0 < bu <= bsize and bc > 0
                    if self.compression == 2:
                        out += lzo1x_decompress(raw[p:p + bc], bu)
                    elif self.compression == 1:
                        import zlib
                        decoder = zlib.decompressobj()
                        decoded = decoder.decompress(raw[p:p + bc], bu+1)
                        assert decoder.eof and len(decoded) == bu
                        out += decoded
                    else:
                        raise Exception("compression %d" % self.compression)
                    p += bc
                data[uoff:uoff + usize] = out[:usize]
            self.data = bytes(data)
        else:
            self.data = raw
        self.read_tables()

    def read_tables(self):
        d = self.data
        o = self.nameoff
        self.names = []
        for i in range(self.namecount):
            s, o = fstring(d, o); o += 8
            self.names.append(s)
        o = self.impoff
        self.imports = []
        for i in range(self.impcount):
            cp, cpn, cls, clsn, outer, name, namen = struct.unpack_from("<iiiiiii", d, o); o += 28
            self.imports.append({"class_pkg": self.names[cp], "class": self.names[cls], "outer": outer,
                                 "name": self.name(name, namen)})
        o = self.expoff
        self.exports = []
        for i in range(self.expcount):
            entry = o
            cls, sup, outer, name, namen, arch = struct.unpack_from("<iiiiii", d, o); o += 24
            flags = struct.unpack_from("<Q", d, o)[0]; o += 8
            size, off, eflags, ngen = struct.unpack_from("<iiii", d, o); o += 16
            o += 4 * ngen + 16 + 4
            self.exports.append({"class": cls, "outer": outer, "name": self.name(name, namen),
                                 "size": size, "off": off, "entry": entry})

    def name(self, i, num=0):
        s = self.names[i] if 0 <= i < len(self.names) else "?%d" % i
        return s if num == 0 else "%s_%d" % (s, num - 1)

    def obj_name(self, idx):
        if idx > 0:
            return self.exports[idx - 1]["name"]
        if idx < 0:
            return self.imports[-idx - 1]["name"]
        return "None"

    def class_name(self, e):
        return self.obj_name(e["class"]) if e["class"] else "Class"

    def full_name(self, idx):
        parts = []
        while idx:
            assert len(parts) < 512, "Invalid object parent chain"
            if idx > 0:
                e = self.exports[idx - 1]; parts.append(e["name"]); idx = e["outer"]
            else:
                e = self.imports[-idx - 1]; parts.append(e["name"]); idx = e["outer"]
        return ".".join(reversed(parts))
