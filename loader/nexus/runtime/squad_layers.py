"""Transplant squad art into the selected overhaul's own staged missions."""
from overlay_merge import (Path, NAMES, STAGING, game, Package, check_tables, data, same,
                           relocate, appendix, extend, require, put, hashlib, struct, sys, os)
import stock
import squad_cap


def read(src):
    with src.open('rb') as f:
        prefix = f.read(64)
        if prefix[12:21] == b'\x05\0\0\0None\0' and struct.unpack_from('<I',prefix,21)[0]&0x02000000:
            f.seek(0)
            return stock.read_compressed(src, hashlib.file_digest(f,'sha1').hexdigest())
    return Package(src)


def combine(name, source, dest, mode, *, keep_boss=False, validate_host=None):
    donor = read(source)
    retail = stock.stock(name)
    check_tables(donor, retail)
    kind = appendix(donor, retail)
    require(not kind or (mode!='import' and name in game.scarves.FILES and kind=='storm'),
            'Unknown squad object table.')
    host = read(dest) if dest.exists() else retail
    if validate_host is not None:
        validate_host(host, retail)
    if keep_boss:
        require(name.casefold() in ('sp_bridge_p.upk', 'sp_bridge_03a_k.upk') and dest.is_file(),
                'Expected a Chapter 14 boss map.')
    require((host.ver,host.lic)==(retail.ver,retail.lic) and
            host.names[:retail.namecount]==retail.names and host.imports[:retail.impcount]==retail.imports and
            host.expcount>=retail.expcount, 'Incompatible mission tables.')
    if host.chunks:
        host.data=game.npc.original_header(host)+host.data[host.nameoff:]
    if kind:
        buf,shift,patches=extend(host,donor,retail,kind,name)
        assert shift==0
    else:
        buf,patches=bytearray(host.data),{}
    # Full masks suppress an existing storm accessory without adding an
    # export. Accept only a null mesh on a verified character attachment.
    scarf=game.scarves
    if mode!='import' and name in scarf.FILES:
        scarf._assert_roles(retail,name)
        for comp in scarf.COMPS[name]:
            if scarf._obj(donor,comp,'SkeletalMesh',8)!=0:
                continue
            i=comp-1
            at=scarf._field(retail,comp,'SkeletalMesh',8)[1]-retail.exports[i]['off']
            cleared=bytearray(data(retail,i))
            put(cleared,at,0)
            require(i not in patches and data(donor,i)==cleared,'Unexpected storm accessory edit.')
            patches[i]=[(at,0)]
    edits={}
    for i,e in enumerate(retail.exports):
        if same(donor,retail,i):
            continue
        obj=retail.full_name(i+1)
        typ=retail.class_name(e)
        # Never transplant an entire spawn factory, attachment actor or script.
        # Rebuild the cap changes from the destination's own properties below.
        if mode=='lugo' and typ in ('YSeqAct_AIFactory','StaticMeshComponent','YStaticMeshComponent','StaticMesh'):
            continue
        component=i in patches and typ=='SkeletalMeshComponent'
        require(component or (typ in ('SkeletalMesh','Texture2D') and obj.upper().startswith('CH_PLAYER_')),
                'Unexpected edit in the squad pack: '+obj)
        require(host.full_name(i+1)==obj and host.class_name(host.exports[i])==typ,
                'Different object at the squad index: '+obj)
        # The boss uses the regular Lugo slot and textures in the persistent
        # map as well as a separate LugoHeavy_Test mesh in the encounter.
        if keep_boss and obj.upper().startswith(('CH_PLAYER_SQUAD_02_', 'CH_PLAYER_MASTER_MAT.LUGO.')):
            continue
        if component:
            body=bytearray(data(host,i))
            require(len(body)==e['size'],'Changed storm component: '+obj)
            for at,value in patches[i]:
                require(body[at:at+4]==data(retail,i)[at:at+4],'Different storm attachment: '+obj)
                put(body,at,value)
        else:
            buf+=bytes(-len(buf)%16)
            body=relocate(donor,i,len(buf))
        struct.pack_into('<2i',buf,host.exports[i]['entry']+32,len(body),len(buf))
        edits[i]=(len(buf),len(body))
        buf+=body
    require(len(buf)<2**31,'The merged mission exceeds the engine limit.')
    tmp=dest.with_suffix('.squad.tmp')
    with tmp.open('xb') as f:
        f.write(buf)
    result=Package(tmp)
    assert not result.chunks and result.data==buf
    check_tables(result,host)
    for i in range(host.expcount):
        if i in edits:
            pos,size=edits[i]
            assert data(result,i)==memoryview(buf)[pos:pos+size]
            if i not in patches:
                assert same(result,donor,i)
        else:
            assert data(result,i)==data(host,i)
    assert result.expcount-host.expcount==donor.expcount-retail.expcount
    for j in range(result.expcount-host.expcount):
        a,b=retail.expcount+j,host.expcount+j
        assert result.full_name(b+1)==donor.full_name(a+1)
        if donor.class_name(donor.exports[a])=='SkeletalMesh':
            assert relocate(result,b,donor.exports[a]['off'])==data(donor,a)
        else:
            assert donor.class_name(donor.exports[a])=='MorphTargetSet'
            assert game.scarves._obj(result,b+1,'BaseSkelMesh')==b
    os.replace(tmp,dest)
    return len(edits)


def run(root, mode, *, validate_host=None):
    root=Path(root).resolve(strict=True)
    require(STAGING in root.parents and mode in ('look','lugo','import'),'Expected a private squad stage.')
    base=root/'SRGame'
    src=root/'Squad/SRGame'
    files={}
    for f in base.rglob('*.upk'):
        files.setdefault(f.name.casefold(),[]).append(f)
    donors=sorted(src.rglob('*.upk'))
    require(donors and len({f.name.casefold() for f in donors})==len(donors),'Missing or duplicate squad packages.')
    for n,f in enumerate(donors,1):
        key=f.name.casefold()
        name=NAMES.get(key)
        require(name and name!='SRGame.upk' and (name in game.targets or name in game.scarves.FILES), 'Unrecognized squad mission '+f.name)
        print('PROGRESS',n,len(donors)+1,name,flush=True)
        candidates=files.get(key,[])
        require(len(candidates)<=1,'More than one overhaul mission named '+name)
        require(validate_host is None or candidates, 'Missing base mission '+name)
        dest=candidates[0] if candidates else root/game.DLC/name
        require(dest.resolve().is_relative_to(base) and f.resolve().is_relative_to(src),'Invalid staging path.')
        try:
            dest.parent.mkdir(exist_ok=True,parents=True)
            if not candidates and mode!='import':
                # A verified catalog model already carries the correct retail mission.
                os.replace(f,dest)
            else:
                count=combine(name,f,dest,mode,validate_host=validate_host)
                if mode=='lugo':
                    squad_cap.apply(dest)
                print('Checked',name,count,'squad exports',flush=True)
        except Exception as exc:
            raise ValueError(name+' - '+(str(exc) or 'Cannot verify this mission layout.')) from exc
    if mode=='lugo':
        print('PROGRESS',len(donors)+1,len(donors)+1,'Checking Lugo headgear',flush=True)
        squad_cap.apply(root/game.COOK/'SRGame.upk')


if __name__=='__main__':
    run(*sys.argv[1:])
