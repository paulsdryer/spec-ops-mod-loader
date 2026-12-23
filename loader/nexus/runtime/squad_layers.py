"""Transplant squad art into the selected overhaul's own staged missions."""
from overlay_merge import (Path, NAMES, STAGING, game, Package, check_tables, data, entry, same,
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


def _check_storm_mesh(donor, retail, mesh, target):
    """A gear filter can collapse triangles, but must keep the animation rig."""
    base = game.skmesh.parse(retail,bytes(data(retail,mesh-1)))
    raw = data(donor,target-1)
    filtered = game.skmesh.parse(donor,bytes(raw))
    if target != mesh:
        base['head'] = struct.pack('<i',-1)+base['head'][4:]
    src, = base['lods']
    dst, = filtered['lods']
    a,b = src['indices'],dst['indices']
    require(len(a) == len(b) and all(b[i:i+3] in (a[i:i+3],(a[i],)*3)
            for i in range(0,len(a),3)), 'Unexpected storm mesh triangles.')
    src['indices'] = b
    expected = game.skmesh.serialize(base,donor.exports[target-1]['off'])
    require(expected == raw,'Unexpected storm mesh data.')


def _check_storm_copy(name, donor, retail):
    """Accept only per-character copies of the shared retail storm gear."""
    s = game.scarves
    s._assert_roles(retail, name)
    step = 2 if name == s.ROAD else 1
    count = donor.expcount - retail.expcount
    require(count in (step, 2*step) and donor.imports == retail.imports and
            donor.names == retail.names and donor.hdrsize-donor.depoff == 4*donor.expcount,
            'Invalid storm attachment table.')
    for first in range(retail.expcount+1, donor.expcount+1, step):
        owners = [k for k,c in enumerate(s.COMPS[name][:2])
                  if s._obj(donor,c,'SkeletalMesh',8) == first]
        require(len(owners) == 1, 'Expected one owner for each storm attachment.')
        k = owners[0]
        mesh = s.MESHES[name][k]
        for j in range(step):
            original = mesh if not j else s.MORPHS[k]
            row = bytearray(entry(retail,original-1))
            put(row,16,101+k)
            clone = entry(donor,first+j-1)
            require(row[:32] == clone[:32] and row[40:] == clone[40:],
                    'Storm attachment metadata differs from its original.')
            if not j:
                _check_storm_mesh(donor,retail,mesh,first)
            else:
                expected = bytearray(data(retail,original-1))
                put(expected,0,-1)
                put(expected,s._field(retail,original,'BaseSkelMesh')[1]-
                    retail.exports[original-1]['off'],first)
                require(expected == data(donor,first+j-1),'Unexpected storm morph data.')


def combine(name, source, dest, mode, *, keep_boss=False, validate_host=None, imported_cap=False):
    donor = read(source)
    retail = stock.stock(name)
    check_tables(donor, retail)
    kind = appendix(donor, retail)
    require(not kind or (name in game.scarves.FILES and kind=='storm'),
            'Unknown squad object table.')
    if kind and mode == 'import':
        _check_storm_copy(name, donor, retail)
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
    # A full mask suppresses the original attachment without adding an export.
    scarf=game.scarves
    if name in scarf.FILES:
        scarf._assert_roles(retail,name)
        for k,comp in enumerate(scarf.COMPS[name]):
            ref=scarf._obj(donor,comp,'SkeletalMesh',8)
            i=comp-1
            # AO2 can already hide Lugo's storm gear. Reattach it only if
            # this squad supplied a replacement for that exact mesh.
            if ref:
                if ref != scarf.MESHES[name][k] or same(donor,retail,ref-1):
                    continue
                if mode == 'import':
                    _check_storm_mesh(donor,retail,ref,ref)
                if scarf._obj(host,comp,'SkeletalMesh',8) != 0:
                    continue
                if name == scarf.ROAD:
                    morph=scarf._i(host.data,scarf._morph(host,comp))
                    require(morph==scarf.MORPHS[k] and scarf._obj(host,morph,'BaseSkelMesh')==ref,
                            'Storm morph belongs to another character.')
            at=scarf._field(retail,comp,'SkeletalMesh',8)[1]-retail.exports[i]['off']
            expected=bytearray(data(retail,i))
            put(expected,at,ref)
            require(i not in patches and data(donor,i)==expected,'Unexpected storm accessory edit.')
            patches[i]=[(at,ref)]
        if mode == 'import':
            # Only these references may change. Never import the component
            # itself or any unrelated cinematic properties from a squad mod.
            for i,changes in patches.items():
                expected=bytearray(data(retail,i))
                for at,value in changes:
                    put(expected,at,value-(host.expcount-retail.expcount) if value>host.expcount else value)
                require(expected==data(donor,i),'Unexpected storm component edit.')
    edits={}
    cap_edits=squad_cap._plan(retail) if imported_cap else {}
    for i,e in enumerate(retail.exports):
        if i not in patches and same(donor,retail,i):
            continue
        obj=retail.full_name(i+1)
        typ=retail.class_name(e)
        if i in cap_edits and data(donor,i)==cap_edits[i][1]:
            continue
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
            mesh_at=scarf._field(host,i+1,'SkeletalMesh',8)[1]-host.exports[i]['off']
            require(mesh_at==patches[i][0][0] and
                    (len(patches[i])==1 or scarf._morph(host,i+1)-host.exports[i]['off']==patches[i][1][0]),
                    'Different storm component layout: '+obj)
            for at,value in patches[i]:
                require(body[at:at+4]==data(retail,i)[at:at+4] or
                        (at==mesh_at and body[at:at+4]==bytes(4)),
                        'Different storm attachment: '+obj)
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


def run(root, mode, *, validate_host=None, campaign=False):
    root=Path(root).resolve(strict=True)
    require(STAGING in root.parents and mode in ('look','lugo','import'),'Expected a private squad stage.')
    base=root/'SRGame'
    src=root/'Squad/SRGame'
    files={}
    for f in base.rglob('*.upk'):
        files.setdefault(f.name.casefold(),[]).append(f)
    donors=sorted(src.rglob('*.upk'))
    require(donors and len({f.name.casefold() for f in donors})==len(donors),'Missing or duplicate squad packages.')
    # Imported squads such as MW also carry the cap-only Bridge cinematic.
    # Verify the same marker used by the normal non-overhaul install, then
    # rebuild the cap edits on the host without copying any spawn actors.
    imported_cap = mode=='import' and any(
        p.name.casefold()=='sp_bridge_03a_k.upk' and
        game.sha(p)=='51ecb8c5997eb9a162074d490c599e3c542cf373c418ddeb2e7265f44a136b56'
        for p in donors)
    for n,f in enumerate(donors,1):
        key=f.name.casefold()
        name=NAMES.get(key)
        require(name and name!='SRGame.upk' and (name in game.targets or name in game.scarves.FILES), 'Unrecognized squad mission '+f.name)
        print('PROGRESS',n,len(donors)+1,name,flush=True)
        candidates=files.get(key,[])
        require(len(candidates)<=1,'More than one overhaul mission named '+name)
        require(campaign or validate_host is None or candidates, 'Missing base mission '+name)
        dest=candidates[0] if candidates else root/game.DLC/name
        require(dest.resolve().is_relative_to(base) and f.resolve().is_relative_to(src),'Invalid staging path.')
        try:
            dest.parent.mkdir(exist_ok=True,parents=True)
            if not candidates and mode!='import':
                # A verified catalog model already carries the correct retail mission.
                os.replace(f,dest)
            else:
                count=combine(name,f,dest,mode,validate_host=validate_host,imported_cap=imported_cap)
                if mode=='lugo' or imported_cap:
                    squad_cap.apply(dest)
                print('Checked',name,count,'squad exports',flush=True)
        except Exception as exc:
            raise ValueError(name+' - '+(str(exc) or 'Cannot verify this mission layout.')) from exc
    if mode=='lugo' or imported_cap:
        print('PROGRESS',len(donors)+1,len(donors)+1,'Checking Lugo headgear',flush=True)
        squad_cap.apply(root/game.COOK/'SRGame.upk')


if __name__=='__main__':
    if len(sys.argv)==4 and sys.argv[3]=='--campaign':
        # Some campaign missions are absent. In that case the existing
        # retail fallback is the correct base for the squad map.
        run(sys.argv[1],sys.argv[2],campaign=True,
            validate_host=lambda pk,base: check_tables(pk,base,overhaul_host=True))
    else:
        run(*sys.argv[1:])
