from pathlib import Path
import struct
from aifactory import walk_props

DESERT='SP_Desert01_110_StormW.upk'
ROAD='SP_Road_03_K.upk'
FILES=(DESERT,ROAD)
ROLES=('walker','adams','lugo')
# See the storm actor tags and the corresponding Chapter 9 AttachToActor links.
COMPS={DESERT:(795,796,797),ROAD:(2767,2768,2766)}
MESHES={DESERT:(775,775,776),ROAD:(2754,2754,2755)}
MORPHS=(883,883,884)
def _fn(p):
    return next((n for n in FILES if n.lower()==Path(p.path).name.lower()),None)
def _i(d,a):
    return struct.unpack_from('<i',d,a)[0]
def _int(n):
    return struct.pack('<i',n)
def _blob(p,i):
    e=p.exports[i-1]
    return p.data[e['off']:e['off']+e['size']]
def _field(p,i,k,st=4):
    e=p.exports[i-1]
    (ty,a,n),=[(ty,a,n)for key,ty,a,n,_ in walk_props(p,_blob(p,i),st)[0] if key==k]
    return ty,e['off']+a,n
def _obj(p,i,k,st=4):
    ty,a,n=_field(p,i,k,st)
    assert ty=='ObjectProperty' and n==4
    return _i(p.data,a)
def _morph(p,i):
    t,a,n=_field(p,i,'MorphSets',8)
    assert t=='ArrayProperty' and n==8 and _i(p.data,a)==1
    return a+4
def _assert_roles(p,fn):
    for k,role in enumerate(ROLES):
        c=COMPS[fn][k]
        actor=p.exports[c-1]['outer']
        assert p.class_name(p.exports[c-1])=='SkeletalMeshComponent'
        assert _obj(p,actor,'SkeletalMeshComponent',26)==c
        m=_obj(p,c,'SkeletalMesh',8)
        assert m==MESHES[fn][k]
        stem='CH_Squad_02' if role=='lugo' else 'CH_MC'
        assert p.full_name(m)=='CH_PLAYER_ATTACH.'+stem+('_BANDANA_CIN_SK' if fn==DESERT else '_BANDANA_SK')
        if fn==DESERT:
            for owner,tag in [(actor,'StormGear_'+role.title()),(_obj(p,actor,'Base',26),role.title()+'_SK')]:
                t,a,n=_field(p,owner,'Tag',26)
                assert t=='NameProperty' and n==8 and p.name(*struct.unpack_from('<ii',p.data,a))==tag
        else:
            assert _i(p.data,_morph(p,c))==MORPHS[k] and _obj(p,MORPHS[k],'BaseSkelMesh')==m
            act=(1796,1795,1797)[k]
            assert p.class_name(p.exports[act-1])=='SeqAct_AttachToActor'
            _,a,n=_field(p,act,'VariableLinks')
            pos=a+4
            links={}
            for _ in range(_i(p.data,a)):
                tags,pos=walk_props(p,p.data,pos)
                v={key:start for key,ty,start,length,extra in tags}
                q=v['LinkDesc']; label=p.data[q+4:q+3+_i(p.data,q)].decode('ascii')
                assert _i(p.data,v['LinkedVariables'])==1
                links[label]=_i(p.data,v['LinkedVariables']+4)
            assert _obj(p,links['Attachment'],'ObjValue')==actor
            target=links['Target']
            assert p.class_name(p.exports[target-1])=='YSeqVar_PlayerClass'
            member=[p.name(*struct.unpack_from('<ii',_blob(p,target),a)) for key,ty,a,n,x in walk_props(p,_blob(p,target),4)[0] if key=='m_squadMember']
            assert member==([] if role=='walker' else ['YEPC_'+role.title()])
