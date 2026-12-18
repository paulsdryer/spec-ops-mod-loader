import hashlib
import struct
from aifactory import walk_props
import lugo_cap

def serial(p, i):
    e = p.exports[i]
    return p.data[e["off"]:e["off"] + e["size"]]

def int_at(data, pos):
    return struct.unpack_from("<i", data, pos)[0]

def index(p, name):
    leaf = name.split(".")[-1]
    i, = (j for j,e in enumerate(p.exports) if e["name"] == leaf and p.full_name(j+1) == name)
    return i

def object_ref(p, i, start, key):
    d = serial(p, i)
    off, = (at for n,t,at,sz,_ in walk_props(p,d,start)[0]
            if n == key and t == "ObjectProperty" and sz == 4)
    return int_at(d, off)

def cap_ids(p):
    ids = {i for i,e in enumerate(p.exports,1)
           if e["name"] == "CH_LUGO_HAT" and p.class_name(e) == "StaticMesh"}
    ids.update(-i for i,e in enumerate(p.imports,1)
               if e["name"] == "CH_LUGO_HAT" and e["class"] == "StaticMesh")
    assert all(p.full_name(i) in (lugo_cap.SRGAME_CAP, lugo_cap.WARTORN_CAP) for i in ids)
    return ids

def attachment_list(p,d):
    """Find only the head-attachment slot of a Lugo spawn, including Radioman's FakeLugo."""
    fields, end = walk_props(p,d,4)
    assert end <= len(d)
    slots = [(off,size) for n,t,off,size,_ in fields if n=="m_characterAttachmentsInfos"
             and t=="StructProperty" and int_at(d,off-12)==4]
    if not slots:
        return
    actors = []
    for key,t,at,size,_ in fields:
        if key != "SpawnSets":
            continue
        assert t=="ArrayProperty"
        cur = at+4
        for _ in range(int_at(d,at)):
            row,cur = walk_props(p,d,cur)
            obj = {n:p.full_name(int_at(d,u)) for n,t,u,sz,_ in row if t=="ObjectProperty" and sz==4}
            cc = obj.get("m_characterCustomizerClassOverride") or obj.get("m_characterCustomizerClass")
            if cc != "SRAssets.YCC_Lugo":
                continue
            assert obj["PawnClass"] in ("SRGame.YPawn_Lugo","SRGame.YPawn_FakeLugo")
            flag, = (x for n,ty,_,_,x in row if n=="m_suppressAttachments" and ty=="BoolProperty")
            actors.append(d[flag])
        assert cur == at+size
    if not actors or actors == [0]:
        return
    assert actors == [1], actors
    (start,size), = slots
    assert p.name(*struct.unpack_from("<ii",d,start-8))=="YS_CharacterBoneAttachmentInfo"
    sub,stop = walk_props(p,d,start)
    (name,ty,idx,sz,_), = sub
    assert stop == start+size and name=="m_meshReferences" and ty=="ArrayProperty"
    count = int_at(d,idx)
    assert count in (0,1) and sz==4+4*count and size==32+sz and idx==start+24
    assert int_at(d,start-16)==size and int_at(d,idx-8)==sz
    return start,idx,count


def timer(p,i):
    """Keep Lugo's own metadata, superclass call, return, and bytecode terminator."""
    a = serial(p,i)
    other = serial(p,index(p,"YPawn_Adams.PostBeginPlay"))
    assert len(other)==72 and struct.unpack_from("<ii",other,40)==(13,9)
    if len(a)==72 and a[40:57]==other[40:57]:
        return
    assert len(a)==91 and struct.unpack_from("<ii",a,40)==(32,28)
    assert a[48:54]==other[48:54] and a[48]==0x1c and a[53]==0x16
    assert p.full_name(int_at(a,49))=="YPawn_Infantry.PostBeginPlay"
    assert a[54:63]==bytes.fromhex("61181ecdcccc3d2821")
    assert p.name(*struct.unpack_from("<ii",a,63))=="SpawnLugosCap"
    assert a[71:73]==bytes.fromhex("4a16") and a[73:76]==other[54:57]==bytes.fromhex("040b53")
    new = a[:40]+struct.pack("<ii",13,9)+a[48:54]+a[73:]
    assert len(new)==72 and new[40:57]==other[40:57] and new[57:]==a[76:]
    return new

def invisible(p,i):
    """Degenerate only cap render triangles. Preserve collision, vertex data and section counts."""
    d = serial(p,i)
    layout = lugo_cap.parse(d,p.names)
    at, n = layout["idx"],layout["nidx"]
    assert n==2550 and layout["nverts"]==595
    positions = d[layout["pos"]:layout["pos"]+595*12]
    assert hashlib.md5(positions).hexdigest() in lugo_cap.STOCK_POS_MD5.values()
    triangles = lugo_cap.triangles(d,layout)
    if all(a==b==c for a,b,c in triangles):
        return
    assert len(triangles)==850 and all(len(set(t))==3 and max(t)<595 for t in triangles)
    flat = b"".join(struct.pack("<3H",a,a,a) for a,b,c in triangles)
    assert len(flat)==n*2
    return d[:at]+flat+d[at+2*n:]
