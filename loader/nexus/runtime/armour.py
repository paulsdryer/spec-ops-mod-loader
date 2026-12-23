"""Append the standalone squad's extra materials to a host with its own object table.

The soundtrack already refers to its own new exports from Kismet. Preserve its
indices. Only a release-verified squad package can donate the extra records.
"""
import hashlib
import struct

from aifactory import walk_props
from skmesh import parse

# SHA256 of the uncompressed mission packages in Salem Rios Lugo - DLC1.
# The three Lugo-only maps have no appended material table.
_SIGNATURES = {
    'm10_280_insidechopper.upk': '14f710c1084a1d43c9bdb1d3cfd2b45f214fca5375222d40526a87999b680ec3',
    'sp_atrium01_p.upk': 'e00d96f0b59ee85369b5d46c348c95e5e85337771363b4ed7bce4ba450157567',
    'sp_atrium01_seq_190_american.upk': 'e9b5229be714bcee39988d886edf0300282f7524f0df47621f68041213a614c5',
    'sp_atrium02_03.upk': '049ac5824fc8e3fa22a7532c11c066d204a16049847ae77b6f890befb6dd7028',
    'sp_atrium02_p.upk': 'ee48599c8679a1901d2c3ee3984e34413c497de242b741bb3e4a9a15db45beba',
    'sp_bridge_02_k.upk': 'd4cceee5d5e2b3a2d890e97c62494190f77f4fd226b5197100435c4fcc1f138f',
    'sp_bridge_04_fx.upk': 'e7f2ada6363ad3c3d2d717e14c3d7c29b3d962831d1de0e1c034fc717afa1850',
    'sp_bridge_04_k.upk': '81b4c614c8c13fc43f462ecd732ee54c25d7ed7cb178f4177923b17d81bb6cd4',
    'sp_bridge_seq_160_goodbyeadams.upk': '96dd2c1bafba1218c79df291a72696146569af9f79472595ab52986a09662cb4',
    'sp_bridge_seq_220_walkerenters.upk': 'fbb0c2a1cfc2e8ee634f021616c958683ab73e1ae06260bc6e0d019cb99f15a6',
    'sp_bridge_seq_250_pg_end.upk': '8a7ee79dcc30a53fd1a21d0d7ab47e98d198b3744b43a74caed5af5153c6e3ea',
    'sp_bridge_seq_mortar.upk': '71f9d1a9a629da2f7a5c4558b1152c601d3ac02c73f275800a183467a7abc2a2',
    'sp_bridge_p.upk': 'a14995606f5db19448ff224ed54cf911942b70f858be0e9dea0f22f3c2f98fe8',
    'sp_burjdubai_mirror.upk': '55d55d182ae6d2755e2bc6db3c49ea7fe8d4e9ae66e72060b48f78dd62470af9',
    'sp_burjdubai_p.upk': '431de10ba802359c2e4e7f8ce87cf059a22292ce2241a74736c493d7f28e3281',
    'sp_burjdubai_seq_001_wdied.upk': '26e05d94e8df1d5b7075976675d3d9eea45bfc4de0cdc8f3277d3e3ba18fe601',
    'sp_burjdubai_seq_165_elevator.upk': '8eac3ac2effad66d6c7486941a72129406c669261a33e6526372932fd9c32f00',
    'sp_burjdubai_seq_175_body.upk': '638bcab6ee2e4ee4c852ebd9712feb64f9fd4fe2da5dbbadfd1d232ce3e6e2b7',
    'sp_burjdubai_seq_180_konrad.upk': '2dee75daa95152ca0797b4e3b2f839da4241db1275411037780a67b8a813e67b',
    'sp_burjdubai_seq_220_shootk.upk': 'cd42bf856c917d4a9bca601ace0fe38901912418e1bb8696072fc658de3ba0bd',
    'sp_burjdubai_seq_220_wenters.upk': 'ecd4d1828dd3113e04fedce2b3e20740c8a3c81d39f7ad70ad58d81bb52d0880',
    'sp_citygate01_02_issa.upk': 'f55d9d7b63b5026df368975fae6749ecd6182e1d7fb99795a61957a470246235',
    'sp_citygate01_02_issb.upk': '03e509740fe66600efaf0e38a9dcfa4673f67274991abda0bd1b359f729472e1',
    'sp_citygate01_p.upk': '648bacb254ef0416ee144a073a8ccd04610ad0b47eb64abf5a4e899d064b1975',
    'sp_citygate01_seq_adamslugo.upk': '9925e2ed96e08759774e82e0dc6cc7b1a90bd8af73d23e10cfeef8706bb9b0b7',
    'sp_citygate01_seq_saveciv.upk': '9d1927b26290d5fcfb60328b6f65f5cf6d12d8ade1e7345ffb46a903b98bbda0',
    'sp_citygate01_sandboarding_seq.upk': '79c43bca5eb565456ceb6470908b7e6ae82117ba792dd6d55e94c5cad474ce23',
    'sp_citygate02_02_k.upk': '44f1ffcd469602a1bee19c176ee76cf1be406ae4fd24b0cb367b88bac108d8a7',
    'sp_citygate02_dfa.upk': '6308850c2c4809089162f1da96ef8777ca210ac0dea403df7d9af807bc36e4f9',
    'sp_citygate02_dfa_k.upk': '07ea22fb0d5dfc56599c498812e96cb54638bd0c9f89d02b2cd24fe48af7c8e4',
    'sp_citygate02_hca_seq.upk': '53f87ef3ecc086d8bca9826e13d60f814cab58505189cc1b44ad49d9bd82d4b8',
    'sp_citygate02_hcb_seq.upk': 'e37fc6537ad47418e97d53c820d4733f84d1155d97f1e1e94dd3c0a35efeab34',
    'sp_citygate02_trans_seq.upk': '2ca646ac6fa525d377206c199f93843d8cb480cff2cf4ad9f7e0b4c56ea4de07',
    'sp_citygate02_p.upk': '2668ee9d08e516169870709e5dd9a17e394e7c76b6515cb77e8c82db527ff7e5',
    'sp_credits_p.upk': '9689a6a16c5a8777d76556921409304bf0e0f27de11af1d8c2e339b3620d2e25',
    'sp_d02_seq_273_deathscene.upk': '624d99687bd45ec3f127213b8bc408097a23044ddae68696d6f4f0a750dbd790',
    'sp_d02_seq_293_rmspeakers.upk': 'fc4c44c1f5da8cf0d095f2446c9fb751b9e83d6b3dccf50d6d91e5df84f9d78e',
    'sp_dh_seq_110_findingriggs.upk': '9851a47869f8630eec6abcd59656e44ac04d971a3077af0b83cddf10c812b8d7',
    'sp_desert01_04_k.upk': '4513e12234b5655208719c5ffc783d5fc0c0714f33a80054e365b3d816f6d3ed',
    'sp_desert01_110_stormw.upk': '397a70d3587fc7dc3c338ee5f633bfbe47563589857b46f8137034912d32f36f',
    'sp_desert01_132_looters.upk': 'b9bafe2162bd031508edb2a3b740037b59985815d2e39907a4f462910b65806f',
    'sp_desert01_150_distress.upk': '4dc12a1fb814c514624e5f4219b691bf992adfc630eae4f2d2f9111e506961d9',
    'sp_desert01_170_traverse.upk': 'd0c117f9dec427a0f23d91986a0d080fed413a6db1c51aca3c98c0f10567dbe2',
    'sp_desert01_270_hintro.upk': '9de7afad6f9da8c5c1f1c15575b40d9146c21d405c953cb6c332bd55946e28ca',
    'sp_desert01_273_death.upk': 'a08d6b58280fa23f76da46a91deb61dd4d7739ffbf59f1e913dc332e62c93d87',
    'sp_desert01_273_deathpart2.upk': 'b9ad9de794f892d5beb64a5cf489d663d0727fd4498c430eabab6941d96b70e8',
    'sp_desert01_p.upk': '08a44c9452bcc2a4872d7dd0e01d7a88ca387e46147f74e4f482582208f8acb1',
    'sp_desert02_p.upk': 'fc0af7c08344c5ec01379bac69e2c049c1efb101dc19ea28918b121947782c22',
    'sp_dollshouse_lighting.upk': 'f7ea1ba7ec5f57c61765b71f663754f60064fbc89d0dbba0b4ac73fbc946d1f6',
    'sp_dollshouse_p.upk': '2737a0e28b1be512be64107d5fecb1b405f3207c90aebb11d14491b91a0a8468',
    'sp_epilogue_seq_120_fw.upk': '2c3c33f3c29ca2d4a3148b48350ef13c300af7f0a67bd2051e7d116a964677bb',
    'sp_epilogue_seq_140_wl.upk': 'c575c7777e411b2a4a0c81c9a13a014a5460428c18e67620780fb56bad4f4ed6',
    'sp_epilogue_seq_150_ws.upk': '2d7bc8374be63003167d42eb3a6e584504eba533a6601ddc4c940a136b39829e',
    'sp_epilogue_seq_130_wd.upk': '76f2da2bf3f9bb5580eec137c3faa18c24be8f364b48af6eadfec66b1c970b13',
    'sp_epilogue_p.upk': 'a5337885da8a08efa3506095dc8f96f7aacee2a60767fc3951c9f825dd606ec8',
    'sp_gorge01_p.upk': '1dbcb49443e4ff51b2c96286a01de8353090af08937fae2ccf05718c09c23295',
    'sp_gorge01_seq_420_trans_end.upk': 'b95157612d22c91c21e23072f11e84df187cbbc0d2ef0808a48a1bfd53adc3e8',
    'sp_gorge02_01a_fx.upk': '00486191a80efe73cd532edff47caa281e3c19fbca56ce52527e2cf8e09e8522',
    'sp_gorge02_03_360_daniels.upk': 'e88635fd85cee16d8c3bb9f06cc06ceb3cdd78442f0c479b1de2427a6eb094a5',
    'sp_gorge02_03_400_escape.upk': '933cf8e26c11d58b39be1740ac864d760f95acef98831f658d67776cebe3d414',
    'sp_gorge02_p.upk': '9cd19407447b1646715a70ffed7cddc21db0d8b768db784ddad5f5a7a84e725c',
    'sp_gorge02_seq_100.upk': '8b93077564ff6b63385f10755910a447735ebfa77782bed87c7187f070c26ce1',
    'sp_rm02_seq_220_interrogation.upk': 'cbfd8d4bb11b2100d7b90d603dc536facf340231d3d68c34e11255929540ba9a',
    'sp_rm03_seq_300_crash.upk': '54f34d9832215f065545b3e1c8831c8042c6168a2fc006d0b52e0f98e50586f4',
    'sp_radioman02_03a_k.upk': '4191f6b85be8b0f82d8d477b9a9b267be5f67c7addc44e39786ddae5b9a8c575',
    'sp_radioman02_p.upk': '3260c8ce0f5388dc48b6542fc4408cc044093c08d0d4991e58964ff39d0332aa',
    'sp_radioman03_p.upk': '377c884043e000cd643220d2d9f21b2e472608e93d0a7781c289907d401e3f72',
    'sp_radioman02_seq_220_rma.upk': '3979523420fc2ca3937ec43501bb8c710cc2e35eae6c02e138c5e1c346258424',
    'sp_radioman02_seq_220_rmb.upk': '9715578f153e198dd54f315b2b7386ea4c305be9c121a1464bb8ab4cf0131ee7',
    'sp_radioman02_seq_220_rmc.upk': '6c4f91977cc2dcb38a19bd5ad47a1b608b74d1108bd65df70af2cb56fe695236',
    'sp_radioman02_seq_220_rmd.upk': '9e10fe28f2fc663f557f74f8b9b306670c4367b6e351eed2ec724ed9c24fe3fd',
    'sp_radioman02_seq_intochopper.upk': '008769ebcf17fc106ccbdb0b78252fbf36dea5297be1dba123cfd0142fa4fa68',
    'sp_road_p.upk': '1b41c5ef2e2802a6c59ff7e67bf9bf8c56809f161b4897ad81458f549c7a78a2',
    'sp_road_seq_100_tomb.upk': '2d4d58a2a483e0f7589952473b0f55d0860e6efb861bc66ab2a20f473b6fab93',
    'sp_road_seq_130_judgement.upk': '8f2efc2a82777b7f36805ccb108dfc886ec2bcef651b1e61a7209ea11a758b72',
    'sp_road_seq_180_shelter.upk': '347e00fd821ddb4eb164fe50588588428013489b2cba42fb83692b990e6b2adc',
    'sp_seq_m11_0130_lugo.upk': '92c48fcfcef951bee686e307c4946f47ef93cce875967c2fa2ab531ae62513ec',
    'sp_shipsgraveyard_p.upk': 'cd703997d85572faf146328890492f46ab2e33fdd42e8686e22ad0863adc6630',
    'sp_shipsgraveyard_dream.upk': '3294ebe0ba1443ea876e3c4172e24ca44d7f07d4a9fdc80a6d45ca8364c4c058',
    'sp_stealingwater01_03_k.upk': '9467e01b7570bbdd8d36df8721dc86b1d2f11a7abd6a1e55f00732cdb4abc7d8',
    'sp_stealingwater01_p.upk': '4fa29c1a314f01c3d10385f16e41ae31b7bb89cf52fdb3769cb11592dd0c3c31',
    'sp_stealingwater02_01_k.upk': '7a8393f4299c74f400ea30e7331dc176ac2f355340a04ff60ba5a68cfa946ae0',
    'sp_stealingwater02_p.upk': '2812c0493585f45f6b6f86f2b80a022c81a652add24b705767ad853b3ad6cc9d',
    'sp_stealingwater01_06_120_mr.upk': 'c05181ea13d8c553d81299786354c7f51ac3cded5e47fea4a3e8393428e1dbe7',
    'm02_seq_270_kasavin.upk': '0c13d5710e2577b0845c998fc2df9b8e4f26bf0b08dc6f7a4bcd43a14c82fda9',
}

# The expanded table can overlap the first few host serials. Only allow
# classes whose cooked layout has no absolute bulk-data offsets.
_MOVABLE = frozenset(('Class', 'YCC_Infantry', 'AnimNodeSequence', 'AnimSequence',
                      'AnimNotify_Footstep', 'YSES_Adams2', 'YSES_Adams4',
                      'YSES_Lugo3', 'YSES_Walker3', 'YSES_Walker4'))


def recognized(donor, stock):
    """Cheap shape test for sorting. extend() validates the exact source."""
    count = donor.expcount - stock.expcount
    return (count in (4, 8, 12) and donor.namecount == stock.namecount+count and
            donor.imports == stock.imports and
            all(s.startswith('AO2_Armoured_') for s in donor.names[stock.namecount:]))


def _material(donor, i, shift):
    """Rebase only the diffuse, specular and normal texture object references."""
    from overlay_merge import data, put, read_int, require
    raw = bytearray(data(donor, i))
    offset, size = [(p, s) for key, typ, p, s, _ in walk_props(donor, raw, 4)[0]
                    if key == 'TextureParameterValues' and typ == 'ArrayProperty'][0]
    cursor = offset+4
    refs = set()
    for _ in range(read_int(raw, offset)):
        fields, cursor = walk_props(donor, raw, cursor)
        for key, typ, pos, length, _ in fields:
            if key != 'ParameterValue':
                continue
            require(typ == 'ObjectProperty' and length == 4, 'Invalid armour material parameter.')
            ref = read_int(raw, pos)
            if ref in (i+2, i+3, i+4):
                refs.add(ref)
                put(raw, pos, ref+shift)
    require(cursor == offset+size and len(refs) == 3, 'Incomplete armour texture references.')
    return raw


def _meshes(donor, stock, shift):
    """Each extra MIC must be assigned to slot four on exactly its own mesh."""
    from overlay_merge import data, require
    slots = {donor.exports[i]['name'][len('AO2_Armoured_'):-len('_Mat')]: i
             for i in range(stock.expcount, donor.expcount, 4)}
    patches = {}
    for j, e in enumerate(stock.exports):
        if e['name'] not in slots or stock.class_name(e) != 'SkeletalMesh':
            continue
        mic = slots[e['name']]
        if e['outer'] != donor.exports[mic]['outer']:
            continue
        mesh = parse(donor, bytes(data(donor, j)))
        refs = mesh['materials']
        require(len(refs) == 5 and refs[3] == mic+1 and
                all(0 < ref <= stock.expcount for ref in refs[:3]+refs[4:]),
                'Unexpected armour mesh slot on '+stock.full_name(j+1))
        # Material array follows a 28-byte bounds struct and its count.
        patches[j] = [(len(mesh['head'])+32+3*4, mic+1+shift)]
    expected = set(range(stock.expcount+1+shift, donor.expcount+1+shift, 4))
    require(len(patches) == len(expected) and {p[0][1] for p in patches.values()} == expected,
            'Missing or ambiguous armour mesh assignments.')
    return patches


def _entry(donor, i, start, name_start):
    from overlay_merge import put, entry, require, read_int
    e = bytearray(entry(donor, i))
    require(len(e) == 68 and read_int(e, 12) == donor.namecount-donor.expcount+i and
            read_int(e, 16) == 0, 'Unexpected armour export entry.')
    put(e, 12, name_start+i-start)
    return e


def extend(host, donor, stock, name):
    """Preserve all host import and export indices, including soundtrack cues."""
    from overlay_merge import data, game, put, read_int, relocate, require
    require(recognized(donor, stock) and
            hashlib.sha256(donor.data).hexdigest() == _SIGNATURES.get(name.casefold()),
            'Unknown standalone armour package in '+name)
    old = stock.expcount
    count = donor.expcount-old
    shift = host.expcount-old
    pf = host.flags_pos
    from overlay_merge import mission_padding
    padding = mission_padding(host, stock)
    require(not any(host.data[host.depoff:host.hdrsize]) and
            struct.unpack_from('<4i', host.data, pf+32) == (host.hdrsize, 0, 0, 0),
            'Unsupported host dependency or generation table for armour.')
    names = donor.data[stock.impoff:donor.impoff]
    require(not set(s.casefold() for s in donor.names[stock.namecount:]).intersection(
            s.casefold() for s in host.names), 'Duplicate armour names in '+name)
    patches = _meshes(donor, stock, shift)
    extra = b''.join(_entry(donor, i, old, host.namecount) for i in range(old, donor.expcount))
    growth = len(names)+len(extra)+4*count+padding
    require(host.hdrsize+growth < len(host.data), 'Missing host serial data.')
    buf = bytearray(game.npc.original_header(host))
    buf += host.data[host.nameoff:host.impoff] + names
    buf += host.data[host.impoff:host.depoff] + extra
    buf += bytes(4*(host.expcount+count))
    buf += memoryview(host.data)[host.hdrsize+growth:]
    require(len(buf) == len(host.data), 'Invalid expanded header.')
    struct.pack_into('<2i', buf, pf+68, host.expcount, host.namecount)
    for pos, delta in ((8, growth), (pf+4, count), (pf+12, count),
                       (pf+16, len(names)), (pf+24, len(names)), (pf+28, len(names)+len(extra)),
                       (pf+32, growth), (pf+68, count), (pf+72, count)):
        put(buf, pos, read_int(buf, pos)+delta)
    for j, e in enumerate(host.exports):
        if not e['size'] or e['off'] >= host.hdrsize+growth:
            continue
        require(host.class_name(e) in _MOVABLE, 'Cannot relocate '+host.full_name(j+1))
        buf += bytes(-len(buf) % 16)
        put(buf, e['entry']+len(names)+36, len(buf))
        buf += data(host, j)
    for i in range(old, donor.expcount):
        buf += bytes(-len(buf) % 16)
        put(buf, host.depoff+len(names)+68*(i-old)+36, len(buf))
        if (i-old) % 4 == 0:
            buf += _material(donor, i, shift)
        else:
            buf += relocate(donor, i, len(buf))
    require(len(buf) < 2**31, 'The combined armour package exceeds the engine limit.')
    return buf, len(names), patches


def verify(result, host, donor, stock):
    """Validate entire rebased groups and their material assignments after reopening."""
    from overlay_merge import data, entry, put, relocate, require
    old = stock.expcount
    shift = host.expcount-old
    require(result.names == host.names + donor.names[stock.namecount:] and
            result.imports == host.imports and result.expcount == donor.expcount+shift and
            result.hdrsize == host.depoff+4*host.expcount+donor.hdrsize-stock.hdrsize and
            not any(result.data[result.depoff:result.hdrsize]), 'Unexpected combined armour tables.')
    for i in range(old, donor.expcount):
        j = i+shift
        expected = _entry(donor, i, old, host.namecount)
        put(expected, 36, result.exports[j]['off'])
        require(entry(result, j) == expected and result.full_name(j+1) == donor.full_name(i+1),
                'Unexpected appended armour export.')
        if (i-old) % 4 == 0:
            require(data(result, j) == _material(donor, i, shift), 'Incorrect armour material binding.')
        else:
            require(relocate(result, j, donor.exports[i]['off']) == data(donor, i),
                    'Incorrect armour texture offsets.')
    for j, slots in _meshes(donor, stock, shift).items():
        pos, ref = slots[0]
        expected = bytearray(relocate(donor, j, result.exports[j]['off']))
        put(expected, pos, ref)
        require(data(result, j) == expected and
                result.full_name(ref) == donor.full_name(ref-shift),
                'Incorrect armour mesh assignment on '+stock.full_name(j+1))

