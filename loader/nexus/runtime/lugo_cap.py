import struct

SRGAME_CAP = "CH_PLAYER_Squad_02_new.CH_LUGO_HAT"
WARTORN_CAP = "CH_PLAYER_SQUAD_02_WARTORN.CH_LUGO_HAT"
# md5 of the stock position buffer (595 x 3 floats): the only mesh this edit is made for (anything else is refused). The
# SRGame cap and the wartorn copy have the same positions (their index order / vertex buffer / elements differ: the
# wartorn copy has 2 elements, 770 + 80 triangles)
STOCK_POS_MD5 = {"stock cap (SRGame and the wartorn copy)": "49fe3350f8bd49ceddce38d14a7a7c81"}


def _i(d, o):
    return struct.unpack_from("<i", d, o)[0]


def parse(d, names):
    """cooked v740 StaticMesh serial (as in Spec Ops' SRGame / level packages; names = the package's name table) ->
    layout offsets (relative to the serial).
    Layout: NetIndex, tagged properties, Bounds (7 floats), BodySetup, kDOP nodes [32 x n: min3 max3 bLeaf u16 u16],
    kDOP triangles [8 x n: v0 v1 v2 mat], InternalVersion, LODModels count, per LOD: RawTriangles bulk header (16),
    Elements [40 + 8 x fragments + 1 byte each], PositionVertexBuffer [stride][n][bulk stride][n] floats, VertexBuffer
    [numTex][stride][n][fullUV][bulk stride][n] (TangentX, TangentZ, UVs), ColorVertexBuffer [stride][n](+bulk),
    NumVertices, IndexBuffer [bulk 2][n] u16, WireframeIndexBuffer, then the tail"""
    o = 4
    while True:                                                 # tagged properties
        nm = names[_i(d, o)]
        o += 8
        if nm == "None":
            break
        typ = names[_i(d, o)]
        size = _i(d, o + 8)
        assert size >= 0, "Invalid mesh property length"
        o += 16 + size + (1 if typ == "BoolProperty" else 8 if typ in ("StructProperty", "ByteProperty") else 0)
    L = {"props_end": o}
    L["bounds"] = o; o += 28
    L["bodysetup"] = _i(d, o); o += 4
    ns, nn = struct.unpack_from("<ii", d, o); o += 8
    assert ns == 32, "kDOP node stride %d" % ns
    L["nodes"], L["nnodes"] = o, nn; o += ns * nn
    ts, tn = struct.unpack_from("<ii", d, o); o += 8
    assert ts == 8, "kDOP triangle stride %d" % ts
    L["ktris"], L["nktris"] = o, tn; o += ts * tn
    L["version"] = _i(d, o); o += 4
    nl = _i(d, o); o += 4
    assert nl == 1, "%d LODs" % nl
    L["rawtris"] = o
    flags, cnt, sz, off = struct.unpack_from("<4i", d, o); o += 16
    assert cnt == 0 and sz == 0, "raw triangles stored inline"
    ne = _i(d, o); o += 4
    L["elements"] = []
    for _ in range(ne):                     # Material, collision x2, shadow, FirstIndex, NumTriangles, Min / MaxVertexIndex,
        v = struct.unpack_from("<10i", d, o); o += 40       # MaterialIndex, Fragments [(base, count)], then one byte
        L["elements"].append(v)
        o += 8 * v[9] + 1
    st, n, es, en = struct.unpack_from("<4i", d, o); o += 16
    assert st == 12 and es == 12 and n == en, "position buffer"
    L["pos"], L["nverts"] = o, n; o += 12 * n
    ntex, vst, vn, full, es2, en2 = struct.unpack_from("<6i", d, o); o += 24
    assert vn == n and en2 == n and es2 == vst and vst == 8 + ntex * (8 if full else 4), "vertex buffer"
    L["vb"], L["vstride"], L["ntex"], L["fulluv"] = o, vst, ntex, full; o += vst * n
    cst, cn = struct.unpack_from("<ii", d, o); o += 8
    if cn:
        es3, en3 = struct.unpack_from("<ii", d, o); o += 8 + es3 * en3
    assert _i(d, o) == n, "NumVertices"
    o += 4
    ies, ien = struct.unpack_from("<ii", d, o); o += 8
    assert ies == 2 and ien % 3 == 0, "index buffer"
    L["idx"], L["nidx"] = o, ien; o += 2 * ien
    wes, wen = struct.unpack_from("<ii", d, o); o += 8 + wes * wen
    L["tail"] = o
    return L


def positions(d, L):
    return [list(struct.unpack_from("<3f", d, L["pos"] + 12 * i)) for i in range(L["nverts"])]


def triangles(d, L):
    ix = struct.unpack_from("<%dH" % L["nidx"], d, L["idx"])
    return [ix[k:k + 3] for k in range(0, L["nidx"], 3)]
