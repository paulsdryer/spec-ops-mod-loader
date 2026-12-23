"""Read the user's verified Regular MP Guns archive and merge its campaign exports."""
from collections import Counter
from pathlib import Path
from upk import Package, replace_retry
from stock import STAGING
import hashlib
import os
import re
import struct
import mp_tables as tables

SRC_STOCK_EXPORTS, SRC_STOCK_NAMES, SRC_STOCK_IMPORTS = 80208, 48053, 3370
SRC_SRGAME = None
FONT_CHARS = {}
MP_SLOTS = "CNQSTXYZfgl"
_SRC = {}
_SRC_IDX = {}
_SAME = {}


def _fingerprint(value):
    return None if value is None else hashlib.sha256(value.encode("utf-8")).hexdigest()


def _verified(path, expected):
    if not path.is_file() or path.resolve(strict=True) != path:
        raise ValueError("Missing a verified Regular MP Guns package.")
    with path.open("rb") as f:
        if hashlib.file_digest(f, "sha256").hexdigest() != expected:
            raise ValueError("The MP Guns package does not match the selected Regular release.")


def _glyphs(pk):
    i = next(i for i,e in enumerate(pk.exports)
             if e["name"] == FONT.split(".")[-1] and pk.full_name(i+1) == FONT)
    d = _serial(pk, i+1)
    tags, _ = _tags(pk, d, 4)
    ch = next(t for t in tags if t["name"] == "Characters")
    return {c:struct.unpack_from("<4iBi", d, ch["val"] + 4 + 21 * ord(c)) for c in MP_SLOTS}


def bind(root, original_hud):
    global SRC_SRGAME
    if root != STAGING and STAGING not in root.parents:
        raise ValueError("Expected a private loader stage.")
    src = root / "MP/SRGame/CookedPCConsole"
    core, hud = src / "SRGame.upk", src / "Startup_INT.upk"
    _verified(core, "778d63b8a3692d6544c1ff984e74ab1cf8e885f81d11513653ac6561c1ea5b48")
    _verified(hud, "ba2b13e7d0a4e3d40a02546fac788a53aa7ae54bd639df01fddd019a0afb09a5")
    SRC_SRGAME = str(core)
    _SRC.clear()
    _SRC_IDX.clear()
    _SAME.clear()
    before, after = _glyphs(original_hud), _glyphs(Package(hud))
    FONT_CHARS.clear()
    FONT_CHARS.update({c:(before[c],after[c]) for c in before})


def _tfc_size():
    # This retail build uses a single 1,508,357,813-byte Textures.tfc cache.
    return 1508357813

NEW_CLASSES = ("YWeapon_AK74_Scnd", "YWeapon_M110SniperSystem_Scope", "YWeapon_MSG90_Scope")
ART = {"SkeletalMesh", "Texture2D", "YFMODResource_FSB"}
EXPECT_NEW = {   # class -> exports the mod adds (the source must still be exactly this)
    "AnimNodeBlendList": 10, "AnimNodeSequence": 31, "AnimNotify_PlayParticleEffect": 1, "AnimSequence": 31, "AnimSet": 10,
    "AnimTree": 10, "MaterialInstanceConstant": 11, "Package": 23, "PhysicalMaterial": 1, "PhysicsAsset": 17,
    "PhysicsAssetInstance": 17, "RB_BodyInstance": 17, "RB_BodySetup": 17, "SkeletalMesh": 21, "SkeletalMeshSocket": 10,
    "Texture2D": 33, "YFMODResource_FEV": 1, "YFMODResource_FSB": 2, "YSoundCueFMOD": 27, "YSoundNodeFMOD": 27,
    "Class": 3, "YWeapon_AK74_Scnd": 1, "YWeapon_M110SniperSystem_Scope": 1, "YWeapon_MSG90_Scope": 1,
    "AudioComponent": 6, "ParticleSystemComponent": 9, "PointLightComponent": 3, "SkeletalMeshComponent": 3,
    "YWeaponData_MuzzleGfx": 3, "YWeaponData_MuzzleSfx": 3, "YWeaponDataDispatcher": 3, "YWeaponSubmeshData": 6}
MIC_MID = (b"\0" * 28 + struct.pack("<4i2f2i2f2i2fi", 1, 3, 0, 0, 1.0, 1.0, 0, 2, 1.0, 1.0, 0, 1, 1.0, 1.0, 348)).hex()
OBJ_TYPES = ("ObjectProperty", "ComponentProperty", "ClassProperty", "InterfaceProperty")
IMMUTABLE = {"Vector", "Box", "Color", "Rotator", "Vector2D", "LinearColor", "Guid", "Quat", "Plane", "Matrix", "IntPoint",
             "Vector4", "TwoVectors", "Sphere", "BoxSphereBounds"}
OBJ_ARR = {"ParentNodes", "Sequences", "AnimTickArray", "BodySetup", "Bodies", "Sockets", "m_usedFSBs", "AnimSets",
           "m_scopeStandCamShakes", "m_scopeWalkCamShakes"}
NAME_ARR = {"TrackBoneNames", "TriangleSorting"}
RAW_ARR = {"TargetWeight", "CompressedTrackOffsets", "ReferencedTextureGuids", "bEnableShadowCasting", "BoundsBodies",
           "LODMaterialMap"}
STRUCT_ARR = {"Children", "Notifies", "ScalarParameterValues", "TextureParameterValues", "VectorParameterValues",
              "BoxElems", "SphylElems", "LODInfo", "m_additionalPawnAnimSets", "m_additionalGrenadeAnimSet",
              "m_additionalPawnAimingSets", "m_pistolSpecificAdditionalPawnAnimSets"}
FONT = "UI_Fonts.Font_WeaponIcons_HiRes"
FONT_PAGES = ["UI_Fonts.DGS_MP_Font_WeaponIcons_HiRes.Texture2D_2", "UI_Fonts.DGS_MP_Font_WeaponIcons_HiRes.Texture2D_5"]

# Values are fingerprints only. The source archive supplies the edited tags.
CDO_EDITS = [
    ('Default__YScope_M110', 'm_scopeSceneTemplate', 0, 'stock', None, 'd9b10c2c60f973d1c026edf3e9c1b7bc9361cd1471384595f33b4f8f5ee65012'),
    ('Default__YScope_MSG', 'm_scopeSceneTemplate', 0, 'stock', None, 'd9b10c2c60f973d1c026edf3e9c1b7bc9361cd1471384595f33b4f8f5ee65012'),
    ('Default__YWeapon_AK74', 'm_standardScndMode', 0, 'new', 'b3f47580596a12af1e377aa9559157c85487b5b6701803fee4b34040f0da0a87', '20a1cd973161dc58dbbb8e49d551a2a74c34cdeb0870379944a078abb7d772fd'),
    ('Default__YWeapon_AK74', 'm_firingForceFeedbackCurve', 0, 'stock', None, '882ed92458e2faa60539992265080c609120d5573d70d472ff9eebdf07c8d99d'),
    ('Default__YWeapon_AK74', 'm_additionalPawnAnimSets', 0, 'stock', None, 'fc0a2b75c8ea95bbbac3849d53b5da8b38861f3cc01142667f8c0e012e602b76'),
    ('Default__YWeapon_AKS74u', 'm_firingForceFeedbackCurve', 0, 'stock', None, '882ed92458e2faa60539992265080c609120d5573d70d472ff9eebdf07c8d99d'),
    ('Default__YWeapon_AKS74u', 'm_additionalPawnAnimSets', 0, 'stock', None, '6a1d3198d45b71578f2e3b6f8746f972ca769d9aa3976219790f5d4c4904fc54'),
    ('Default__YWeapon_FNP45', 'm_firingForceFeedbackCurve', 0, 'stock', None, 'b179ead4b4ef79f523e3b28f9f8d3165cbaf971638732ff4e1a9854010c9332e'),
    ('Default__YWeapon_Glock18', 'm_firingForceFeedbackCurve', 0, 'stock', None, 'b179ead4b4ef79f523e3b28f9f8d3165cbaf971638732ff4e1a9854010c9332e'),
    ('Default__YWeapon_M110SniperSystem', 'm_firingForceFeedbackCurve', 0, 'stock', None, '98349a807ddd8e3c8a27719eb40c379cbb3ad5e0253f19d1dbf26f18efbfc55c'),
    ('Default__YWeapon_M110SniperSystem', 'm_additionalPawnAnimSets', 0, 'stock', None, 'aa57da3d8335948b24ae7808a6050573e3ac1070fcf981abd1ae761f7d8260d3'),
    ('Default__YWeapon_M110SniperSystem', 'm_standardScndMode', 0, 'new', None, '7c2ef6244075eae2320ea903f4369deaebdc7fc3396a9f7a5f01b1abd9f4e4f7'),
    ('Default__YWeapon_M110SniperSystem', 'm_activeSecondaryMode', 0, 'stock', None, 'a3e7d943bf9bfe8e0ed7651004cb7cfba49918b949ec3f563781c966b18cf403'),
    ('Default__YWeapon_Mossberg590A1', 'm_firingForceFeedbackCurve', 0, 'stock', None, '7d13917ce8f5f0ebe173e361611a911e22591ea585c033dc421e19deb45bdf8d'),
    ('Default__YWeapon_Mossberg590A1', 'm_additionalPawnAnimSets', 0, 'stock', None, '82238925c99975aaf6c4c49a172025984519e2218b57831448807bf59d61e253'),
    ('Default__YWeapon_MP7', 'm_addsPistolGrenadeAnimSet', 0, 'stock', None, '6b86b273ff34fce19d6b804eff5a3f5747ada4eaa22f1d49c01e52ddb7875b4b'),
    ('Default__YWeapon_MP7', 'm_firingForceFeedbackCurve', 0, 'stock', None, '159e054fd035209decd7e2ff8c0287f8076a6838135678100ac214284fd6f75a'),
    ('Default__YWeapon_MP7', 'm_additionalPawnAnimSets', 0, 'stock', None, '4a0b0786a2fffc34abb743d3914cef90c19e9b9d89ea9c754b519ff5f0c6ca08'),
    ('Default__YWeapon_MP7', 'm_pistolSpecificAdditionalPawnAnimSets', 0, 'stock', None, '657146d705ea6e8a4eaf3e5350482b2401a53bf51ecbc9d5eccb31ac56691144'),
    ('Default__YWeapon_MP7', 'm_additionalPawnAimingSets', 0, 'stock', None, '50c77ce1f2e0c069b0928de408aee4fd41f50620b3823fe7599f4e2b98187a24'),
    ('Default__YWeapon_MP7', 'm_additionalGrenadeAnimSet', 0, 'stock', None, '4b65fe47b904a91fec345d280a3db0b209332f802aef8f3c01c4cf8db4f6cc4b'),
    ('Default__YWeapon_MSG90', 'm_firingForceFeedbackCurve', 0, 'stock', None, '98349a807ddd8e3c8a27719eb40c379cbb3ad5e0253f19d1dbf26f18efbfc55c'),
    ('Default__YWeapon_MSG90', 'm_additionalPawnAnimSets', 0, 'stock', None, 'aa57da3d8335948b24ae7808a6050573e3ac1070fcf981abd1ae761f7d8260d3'),
    ('Default__YWeapon_MSG90', 'm_standardScndMode', 0, 'new', None, '5588806e05c15170e1d4c0fa43d437dea9b2a05bf64f1b10be176184c59f6ba2'),
    ('Default__YWeapon_MSG90', 'm_activeSecondaryMode', 0, 'stock', None, 'a3e7d943bf9bfe8e0ed7651004cb7cfba49918b949ec3f563781c966b18cf403'),
    ('Default__YWeapon_OTs14Groza', 'm_removeAnimSetWhileGrenadeThrowing', 0, 'stock', None, '6b86b273ff34fce19d6b804eff5a3f5747ada4eaa22f1d49c01e52ddb7875b4b'),
    ('Default__YWeapon_OTs14Groza', 'm_firingForceFeedbackCurve', 0, 'stock', None, 'dce248ecadb4ac06c7adbbb48216bcaec951d44085f42617c50e0fff0fa494ee'),
    ('Default__YWeapon_OTs14Groza', 'm_additionalPawnAnimSets', 0, 'stock', None, 'f77281952ad0498b3fad4272d58f9d50ce2cc38335397147d7296d45b82fa183'),
    ('Default__YWeapon_SIGP220', 'm_firingForceFeedbackCurve', 0, 'stock', None, 'b179ead4b4ef79f523e3b28f9f8d3165cbaf971638732ff4e1a9854010c9332e'),
    ('Default__YWeapon_TDIVector', 'm_firingForceFeedbackCurve', 0, 'stock', None, 'a25b81fa2dba0a09e43bcb7df692347dddc59389b4b31942ac56198d4526c8b0'),
    ('Default__YWeapon_TDIVector', 'm_additionalPawnAnimSets', 0, 'stock', None, '726f70392ca088469a4df00c46582d4e3a838bb86f4616f30bb5442d56bf1cd5'),
    ('Default__YWeapon_AK74.wpMesh', 'SkeletalMesh', 0, 'new', None, '5c4de086db986808604155f8d7c3457cca9879dfff96378412ed695d1a449b06'),
    ('Default__YWeapon_AK74.wpMesh', 'AnimTreeTemplate', 0, 'new', None, '6e6b83fe0bddac5b237fc45566a5cac009dfa8dcd9763c29bd23acd52322dbfa'),
    ('Default__YWeapon_AK74.wpMesh', 'PhysicsAsset', 0, 'stock', None, '6fe8daea9cb84140ce9681cf66499667559f7088c72882f1669ee76746673c06'),
    ('Default__YWeapon_AK74.wpMesh', 'AnimSets', 0, 'new', None, '4efe6baa18eb8b53dc7e014da738d62a7d0765d552ae1d68665d366cb3c41a7f'),
    ('Default__YWeapon_AKS74u.wpMesh', 'SkeletalMesh', 0, 'new', None, '00b8f90169bcdf6b2f358790e3e1d5062387344ec4b16405eefccbdb6528e1a0'),
    ('Default__YWeapon_AKS74u.wpMesh', 'AnimTreeTemplate', 0, 'new', None, 'd7b5b8dd55aad7a68e3d27c8e6d8da07cfc255bc77dfbd3e87025466b6d91aa9'),
    ('Default__YWeapon_AKS74u.wpMesh', 'PhysicsAsset', 0, 'new', None, 'a7d5107c24b1963291d9ddce147dfcb4e233fe6710e87f54f4ed21c4c5228d49'),
    ('Default__YWeapon_AKS74u.wpMesh', 'AnimSets', 0, 'new', None, 'b5e177c30c6f8a7eee7c2979f9a0c7b7f623e4c803ae2abf84ad784b22eb3297'),
    ('Default__YWeapon_FNP45.wpMesh', 'SkeletalMesh', 0, 'new', None, '857b55dbf2cfb55a597b534c8658abba06c2cbff270c8318099aaa10ab4d5898'),
    ('Default__YWeapon_FNP45.wpMesh', 'AnimTreeTemplate', 0, 'new', None, '8208653ddfe2724d370a3163b969949d9e0883c295aa92e1e6ddb6fa6880c0e9'),
    ('Default__YWeapon_FNP45.wpMesh', 'PhysicsAsset', 0, 'stock', None, '3d43d0185932aca6bea2faaf6fad9c01ef04c11e30d6864dd928856b5f2b40c4'),
    ('Default__YWeapon_FNP45.wpMesh', 'AnimSets', 0, 'new', None, '32af3b9b29fa445a054ac60ad7363451f6d608eab5fcad0060c927ed2b06fc74'),
    ('Default__YWeapon_Glock18.wpMesh', 'SkeletalMesh', 0, 'new', None, '194f7a77cb4c79c3ea6b80606c78d4c0c7daab5e18ea9eb46d955d7d50765e81'),
    ('Default__YWeapon_Glock18.wpMesh', 'AnimTreeTemplate', 0, 'new', None, 'bba3b99669820ab29f4bd36cd54c64177cf62b772179915006d93fc5a53dc257'),
    ('Default__YWeapon_Glock18.wpMesh', 'PhysicsAsset', 0, 'new', None, '361c3e804ec464c585fc4a56dac0da8207c3b58da47f90ffe8f7aa06bca2e15e'),
    ('Default__YWeapon_Glock18.wpMesh', 'AnimSets', 0, 'new', None, '8b55ab63e801bc12e3393c04446e78cf0a743f023f0a8bf7408be7c1858c2b9a'),
    ('Default__YWeapon_M110SniperSystem.wpMesh', 'SkeletalMesh', 0, 'new', None, '3b8c930859218a5009ce083537e0b89427e0da08d8f58bb96666d40f4b3ced62'),
    ('Default__YWeapon_M110SniperSystem.wpMesh', 'AnimTreeTemplate', 0, 'new', None, '235f8de95c5581191db223fba14438e1fa6b281d5c72d8ccec097988c40fe74c'),
    ('Default__YWeapon_M110SniperSystem.wpMesh', 'PhysicsAsset', 0, 'new', None, 'e73914acad0d6dcf1bc6bb50faa22632a8b1bd2c43a82dcd2ba7f0dc467f6bd6'),
    ('Default__YWeapon_M110SniperSystem.wpMesh', 'AnimSets', 0, 'new', None, '857320eff7aba4c38a48f06ddf9c783fd41894be4518b1d0be4f0f8f2b13f96f'),
    ('Default__YWeapon_Mossberg590A1.wpMesh', 'SkeletalMesh', 0, 'new', None, '4a9dd5c067164467d7978440cae32d61b456e9f83e5af76b7fd004eb21362409'),
    ('Default__YWeapon_Mossberg590A1.wpMesh', 'PhysicsAsset', 0, 'new', None, '02871c2f1b2551cf5bc5a5d0cf837bb08bf38db97d34575e043874f63bbfb520'),
    ('Default__YWeapon_Mossberg590A1.wpMesh', 'AnimTreeTemplate', 0, 'new', None, '2d8c025f6806ba6570c0595013c0ae73dc747ac9e763211ba1fe2cfe74df28f7'),
    ('Default__YWeapon_Mossberg590A1.wpMesh', 'AnimSets', 0, 'new', None, '428dc8861af9127655f0274bcb52edc3ed13f0c285a0dcfd21a4493c23c8dba4'),
    ('Default__YWeapon_MP7.wpMesh', 'SkeletalMesh', 0, 'new', None, '868215a9d657b11e95f43c7bc15f5e014353919a9e7e183635872c2f6bf5b907'),
    ('Default__YWeapon_MP7.wpMesh', 'PhysicsAsset', 0, 'new', None, 'a7d5107c24b1963291d9ddce147dfcb4e233fe6710e87f54f4ed21c4c5228d49'),
    ('Default__YWeapon_MP7.wpMesh', 'AnimTreeTemplate', 0, 'stock', None, 'cc2012c09d02ac96524601da8efee77c2d8fef527d1894b13bcacdc55ec65eb7'),
    ('Default__YWeapon_MP7.wpMesh', 'AnimSets', 0, 'stock', None, '1de387587aeb3074fcf591776af9fb343a44ccdceee4f4fad24833f87d282cd2'),
    ('Default__YWeapon_MSG90.wpMesh', 'SkeletalMesh', 0, 'new', None, '31c3d40c34aed785a2f65264a6e7c65208c893e50d3a541d9448adf49bdd98be'),
    ('Default__YWeapon_MSG90.wpMesh', 'AnimTreeTemplate', 0, 'new', None, 'a7381572b0104a7524389b56e6831f9a9875061df0439e4bd94157076c1acbd9'),
    ('Default__YWeapon_MSG90.wpMesh', 'PhysicsAsset', 0, 'new', None, '398323066ea9fc2bbdf282c40143ba1defce6ee44794ead2312a7575754d102d'),
    ('Default__YWeapon_MSG90.wpMesh', 'AnimSets', 0, 'new', None, '346f83ded8179d7ab94246753e6053ea5a55a8cb0f79668255458e7662ab01a0'),
    ('Default__YWeapon_OTs14Groza.wpMesh', 'SkeletalMesh', 0, 'new', None, '9e473bf5581060b4c1df6ff8558ab748e382a656378392702ac547ffddc9d7ee'),
    ('Default__YWeapon_OTs14Groza.wpMesh', 'PhysicsAsset', 0, 'new', None, 'c2a7d828bfb04f92eb72d03bdcf12d28220e5eddbbe45a22ced0b66c75e9699a'),
    ('Default__YWeapon_OTs14Groza.wpMesh', 'AnimTreeTemplate', 0, 'stock', None, '88a54ba014664487544e2724c4ef7bf776a26fafba1129a06ada3753c0fbd89e'),
    ('Default__YWeapon_OTs14Groza.wpMesh', 'AnimSets', 0, 'stock', None, '2e647379602df2cb170213bbd5b02f159e5c5d63746920c94297e9d6f5684ac6'),
    ('Default__YWeapon_SIGP220.wpMesh', 'SkeletalMesh', 0, 'new', None, 'db496d3a6a981f982c216cbe2e88d5d377a6383415f6b7b8da8a01e4fae5f9df'),
    ('Default__YWeapon_SIGP220.wpMesh', 'AnimTreeTemplate', 0, 'new', None, '4a8c9854f7cba21e6ca1242e115a1a330d64d3703d2eef5a120a04e1aa5e9815'),
    ('Default__YWeapon_SIGP220.wpMesh', 'PhysicsAsset', 0, 'stock', None, '3d43d0185932aca6bea2faaf6fad9c01ef04c11e30d6864dd928856b5f2b40c4'),
    ('Default__YWeapon_SIGP220.wpMesh', 'AnimSets', 0, 'new', None, 'a09cb7e2475c8755896bc1befcc7a760645f4bde19518fc0a3d2817658358a8a'),
    ('Default__YWeapon_TDIVector.wpMesh', 'SkeletalMesh', 0, 'new', None, '3325f09585509f1c027a2dd8670df77ac36ee8c0738c4616ddd6f813a3c87816'),
    ('Default__YWeapon_TDIVector.wpMesh', 'PhysicsAsset', 0, 'new', None, '58b81b314e321dab96a4e21e94fcfd524e844d263bd52319a8a8e90cae68483f'),
    ('Default__YWeapon_TDIVector.wpMesh', 'AnimTreeTemplate', 0, 'stock', None, '089f89ff13f482ffc2529d40d3a0f06a71676630c65bbd834a3c357ac2bbfab5'),
    ('Default__YWeapon_TDIVector.wpMesh', 'AnimSets', 0, 'stock', None, 'f24130d26da35602a0f1e3d6e362209c21a60a64ed7f76c4b94e6f365cf048d5'),
    ('Default__YWeapon_AK74.muzzleSfxData', 'm_firingSoundCue', 0, 'new', None, '29f8e4bebcf6484e11cb56470180f2afe533ea6b329f78f2e4a8243f912cdac4'),
    ('Default__YWeapon_AK74.muzzleSfxData', 'm_firingNonOwningSoundCue', 0, 'new', None, 'fff977438be75ce7b1cda9fe738dc997434d08ba2d73e2bb7ba9efb7a7b6e438'),
    ('Default__YWeapon_AK74.muzzleSfxData', 'm_tailSoundCue', 0, 'new', None, '0aa138d4a818e9290898ed9949290a77e790791dd1b24311e9d809a4e9238c60'),
    ('Default__YWeapon_AKS74u.muzzleSfxData', 'm_firingSoundCue', 0, 'new', None, 'e786ef58696ee5ddd706f04cd24e0401864f6edd65ba4434e331aba770f6b435'),
    ('Default__YWeapon_AKS74u.muzzleSfxData', 'm_firingNonOwningSoundCue', 0, 'new', None, '6e2db7000cbfac7e0cac0c8cc58825743618735c2989bf303fec8ad9bffccf0a'),
    ('Default__YWeapon_AKS74u.muzzleSfxData', 'm_tailSoundCue', 0, 'new', None, 'd2d03467aa60c6d1f5a05afa97256a81355970e51731e83e022f6a099aa9c19e'),
    ('Default__YWeapon_AKS74u.muzzleSfxData', 'm_firingSoundDuration', 0, 'stock', None, '0602d7c813c1f6e7351a5832730f29daf739674976caba8d9dd955be838d46ea'),
    ('Default__YWeapon_FNP45.muzzleSfxData', 'm_firingSoundCue', 0, 'new', None, '9dbb6e43219f43540dbb322210f9bab5090e772e49e1e609ebc104fbb413f2da'),
    ('Default__YWeapon_FNP45.muzzleSfxData', 'm_firingNonOwningSoundCue', 0, 'new', None, 'fd8a60260ccd5e5240ec193e6557ea52cdafc9dd826185c8da1ca9acb7b0d7c2'),
    ('Default__YWeapon_FNP45.muzzleSfxData', 'm_firingSoundDuration', 0, 'stock', None, '0602d7c813c1f6e7351a5832730f29daf739674976caba8d9dd955be838d46ea'),
    ('Default__YWeapon_Glock18.muzzleSfxData', 'm_firingSoundCue', 0, 'new', None, '2934b6024c771e3e05bd606e9ab19a1b4f1fa3898fac958ff53f66c8064dfaf4'),
    ('Default__YWeapon_Glock18.muzzleSfxData', 'm_firingNonOwningSoundCue', 0, 'new', None, '6c01e834d8d24686bf58b97e67cabeadd2f648feeafeb4773de02eac0a0d3ec2'),
    ('Default__YWeapon_M110SniperSystem.muzzleSfxData', 'm_firingSoundCue', 0, 'new', None, '32007acb051865a62a1e0b20abb426a1cb2ba6543f2b9c461909b6afe32a973e'),
    ('Default__YWeapon_M110SniperSystem.muzzleSfxData', 'm_firingNonOwningSoundCue', 0, 'new', None, '58f95d7f36b4ab543c673103a8fb26413167ea22fb8c2fb0e93bb13b3d606fe9'),
    ('Default__YWeapon_M110SniperSystem.muzzleSfxData', 'm_firingSoundDuration', 0, 'stock', None, '0602d7c813c1f6e7351a5832730f29daf739674976caba8d9dd955be838d46ea'),
    ('Default__YWeapon_Mossberg590A1.muzzleSfxData', 'm_firingSoundCue', 0, 'new', None, 'f8527681a38ffb4c5d80ff324f2a0d9643bf5459c3412b8dca3fbb0dfa93e054'),
    ('Default__YWeapon_Mossberg590A1.muzzleSfxData', 'm_firingNonOwningSoundCue', 0, 'new', None, '24539af1c3c16970abaf5bd81739ddf906bd36c2266dc54f5dda37b56fa6f7cb'),
    ('Default__YWeapon_MP7.muzzleSfxData', 'm_firingSoundCue', 0, 'new', None, '7fca5ff0a3b687ce9dbecfe4266313af6951a7885137f6b88d042141bff2c5cd'),
    ('Default__YWeapon_MP7.muzzleSfxData', 'm_firingNonOwningSoundCue', 0, 'new', None, 'fdfdf6892166e886128809031fc6e97861970a441802ae004d35c383a18cf933'),
    ('Default__YWeapon_MP7.muzzleSfxData', 'm_tailSoundCue', 0, 'new', None, '835b5a69d899dcba6247fbff1690ba176cf87e5db9deab040fae84ffe917609c'),
    ('Default__YWeapon_MP7.muzzleSfxData', 'm_firingSoundDuration', 0, 'stock', None, '0602d7c813c1f6e7351a5832730f29daf739674976caba8d9dd955be838d46ea'),
    ('Default__YWeapon_MSG90.muzzleSfxData', 'm_firingSoundCue', 0, 'new', None, '5358bca466150d5e428c8b5905cd3cb91e0bfb96be28afccd0a9142853264ba1'),
    ('Default__YWeapon_MSG90.muzzleSfxData', 'm_firingNonOwningSoundCue', 0, 'new', None, '96e87c00eaa9c5b637cab045c1a4c61740fcfd3d3d363be2e6f9be495e90a58a'),
    ('Default__YWeapon_MSG90.muzzleSfxData', 'm_firingSoundDuration', 0, 'stock', None, '0602d7c813c1f6e7351a5832730f29daf739674976caba8d9dd955be838d46ea'),
    ('Default__YWeapon_OTs14Groza.muzzleSfxData', 'm_firingSoundCue', 0, 'new', None, '3c41293334fd96d7c727072594000c8b3d17a9b3d95fd06fa30f34cadad41c9b'),
    ('Default__YWeapon_OTs14Groza.muzzleSfxData', 'm_firingNonOwningSoundCue', 0, 'new', None, '9b409910520fce3f064f8e5f5e2524bd0686a7539c32905374e7b01da83b5b07'),
    ('Default__YWeapon_OTs14Groza.muzzleSfxData', 'm_tailSoundCue', 0, 'new', None, '75384b6681a44f20eace4e610e69a31a2cea58f680f091d3efb66e1333c5c16d'),
    ('Default__YWeapon_OTs14Groza.muzzleSfxData', 'm_firingSoundDuration', 0, 'stock', None, '0602d7c813c1f6e7351a5832730f29daf739674976caba8d9dd955be838d46ea'),
    ('Default__YWeapon_SIGP220.muzzleSfxData', 'm_firingSoundCue', 0, 'new', None, 'fb547af2787d82ac935ea706229b1ac99d73930f1eec36cd8b12b800bf038212'),
    ('Default__YWeapon_SIGP220.muzzleSfxData', 'm_firingNonOwningSoundCue', 0, 'new', None, '51efe3f1ce0116004eafb09d292812ea2e4fc482ff58e391dbe819f0a0568e87'),
    ('Default__YWeapon_TDIVector.muzzleSfxData', 'm_firingSoundCue', 0, 'new', None, '90f495e8c392917d12bc6869b4fdc52a3dc65612f4f4e4c4e37c152ef01a795f'),
    ('Default__YWeapon_TDIVector.muzzleSfxData', 'm_firingNonOwningSoundCue', 0, 'new', None, '005cc68f9477e0629a2b0a3cb17df7c93921658d067e8d22f63121788a752436'),
    ('Default__YWeapon_TDIVector.muzzleSfxData', 'm_tailSoundCue', 0, 'new', None, '6fccca1545b90646f0dde407e4a232b830d12c442fd2161376d5eda8c1e9e147'),
    ('Default__YWeapon_M110SniperSystem.WP_default_WDD', 'm_scopeStandCamShakes', 0, 'stock', None, '9268664367a4ff631c6093400292d41acde73720044ff02e1b3ef4ed2338e9d9'),
    ('Default__YWeapon_M110SniperSystem.WP_default_WDD', 'm_scopeWalkCamShakes', 0, 'stock', None, 'e28d47836e68591e56012714243da4105f893bb3a8d16dd6b12ae3510a1e2de2'),
    ('Default__YWeapon_MSG90.WP_default_WDD', 'm_scopeStandCamShakes', 0, 'stock', None, '770548224432b72d24c44d540437f10e21e3b895ccd42cb319305769130120f9'),
    ('Default__YWeapon_MSG90.WP_default_WDD', 'm_scopeWalkCamShakes', 0, 'stock', None, 'e28d47836e68591e56012714243da4105f893bb3a8d16dd6b12ae3510a1e2de2'),
    ('Default__YWeapon_AK74.magSubMesh', 'm_skelMeshTemplate', 0, 'new', None, 'd7691e429e3fe1991e21fdf3bb1a3692d83f8694fc84999fe6721a5eb9fe0770'),
    ('Default__YWeapon_AK74.magSubMesh', 'm_physAsset', 0, 'new', None, 'be6976ffdf8550732afbf18780e180872b6aaf467324adab72c9a09ada169e86'),
    ('Default__YWeapon_AK74.magSubMesh', 'm_socketName', 0, 'stock', None, 'b8d5fbef70d30b6d03609291e0ed6ce19cc2cfb28f2b9e73118f7a7f5bc0ddb1'),
    ('Default__YWeapon_AK74.magSubMesh', 'm_socketNameMirrored', 0, 'stock', None, '1ad6d9d65c6245db4e76a95287e53458cfc97e0a3e2d5387a7005e7b43f30f30'),
    ('Default__YWeapon_AKS74u.magSubMesh', 'm_skelMeshTemplate', 0, 'new', None, 'ab5b271c4019b6c6715e7953478e793e82665c07d6af1c68b52234a537ff40b3'),
    ('Default__YWeapon_AKS74u.magSubMesh', 'm_physAsset', 0, 'new', None, 'a070819d568dcb390a4afbc356ab1bbf4499316e6c5be318980d315ec449f4cd'),
    ('Default__YWeapon_FNP45.magSubMesh', 'm_skelMeshTemplate', 0, 'new', None, 'f433ac3c7c3c02d603c1c90ad12188aba94f24f9138f3a7f8f4d7036533f5de6'),
    ('Default__YWeapon_FNP45.magSubMesh', 'm_physAsset', 0, 'new', None, '69d6608879e745e78c040686a698919c7366d1789de6219218f4d5ab12809394'),
    ('Default__YWeapon_Glock18.magSubMesh', 'm_skelMeshTemplate', 0, 'new', None, '11273b13e126a5b12ab5af0b46d594c1d0f46afc5dae7ee8447148909886ec6e'),
    ('Default__YWeapon_Glock18.magSubMesh', 'm_physAsset', 0, 'new', None, 'ad5d85c77cc9ed9c6249bf3a50534cd6a3b66a96cb874739bcc95da45ca7c6fb'),
    ('Default__YWeapon_M110SniperSystem.magSubMesh', 'm_skelMeshTemplate', 0, 'new', None, '8952a4e837df24c36d5b26685efae8e43c7045509ba912a6250c33c9813f1b83'),
    ('Default__YWeapon_M110SniperSystem.magSubMesh', 'm_physAsset', 0, 'new', None, '1d69aab90c8063d33d19ab197bc8eb7d5a7a643fdbc4021aaa18fd840157f015'),
    ('Default__YWeapon_MP7.magSubMesh', 'm_skelMeshTemplate', 0, 'new', None, 'ece44c300e8c851290d08e09372ed7c83d607fda963517483cf2553178569777'),
    ('Default__YWeapon_MP7.magSubMesh', 'm_physAsset', 0, 'new', None, 'e1720b4a3b899be3b2bcb34a39eab3eafa61bee474783e3b8f94825097404d6f'),
    ('Default__YWeapon_MSG90.magSubMesh', 'm_skelMeshTemplate', 0, 'new', None, '5fe3e094fdea30d0dc06eb49d27d19afa2bfd495acc5a81e45509c75a6bbbe2e'),
    ('Default__YWeapon_MSG90.magSubMesh', 'm_physAsset', 0, 'new', None, 'c3cfef21de0f67aa3060988268ce64526057150d0a74d669e92002cd1344de2b'),
    ('Default__YWeapon_OTs14Groza.magSubMesh', 'm_skelMeshTemplate', 0, 'new', None, '23ba475004cf60af8d74573d230f9f9a5018d0ae100977ed4455c6e6582f60f7'),
    ('Default__YWeapon_OTs14Groza.magSubMesh', 'm_physAsset', 0, 'new', None, '1e16aad06a5d6ffa8c9a0cad1ec2c1a8357f109a8bbae3df9bb5d42934f0df64'),
    ('Default__YWeapon_SIGP220.magSubMesh', 'm_skelMeshTemplate', 0, 'new', None, '7a685a496f3328a8d0a6a3158e62765d874f5b8e216055fac3d850b7090d12f1'),
    ('Default__YWeapon_SIGP220.magSubMesh', 'm_physAsset', 0, 'new', None, '78a4e735711a452eeacf8761a07146d9eadf347c43d8b162c6aab8b48faaf072'),
    ('Default__YWeapon_TDIVector.magSubMesh', 'm_skelMeshTemplate', 0, 'new', None, '28999ccb6df8f83ca6e0a2727826abf8f70675a86d02eee5a663a8d01a11f0cf'),
    ('Default__YWeapon_TDIVector.magSubMesh', 'm_physAsset', 0, 'new', None, '909a04c349aaa93b9be7876100070038e137b727d4efc07e47fbe18c8f65dc0e'),
    ('Default__YWeapon_TDIVector.magSubMesh', 'm_socketName', 0, 'stock', None, '03166f51c70f87cd4cae8328429064e79bc7a559cd64342678cac065abc53659'),
    ('Default__YWeapon_TDIVector.magSubMesh', 'm_socketNameMirrored', 0, 'stock', None, 'bd442cdf03e07d68780929fec5c00ea87c83941616a555f293171236f6dfd562'),
]


def _i32(b, o):
    return struct.unpack_from("<i", b, o)[0]


def _nm(pk, d, o):
    i, n = struct.unpack_from("<ii", d, o)
    if not 0 <= i < len(pk.names):
        raise ValueError("bad name index %d at %d" % (i, o))
    return pk.name(i, n)


def _walk(pk, d, o, end, on_name, on_obj, path=""):
    """on_name(offset) for every FName, on_obj(offset, path) for every object reference in the tags at d[o:end]; fails on
    anything it cannot classify. Returns the offset after None."""
    while True:
        if o + 8 > end:
            raise ValueError("%s: tags run past the end" % path)
        name = _nm(pk, d, o)
        on_name(o)
        if name == "None":
            return o + 8
        typ = _nm(pk, d, o + 8)
        on_name(o + 8)
        size, aidx = struct.unpack_from("<ii", d, o + 16)
        v, p = o + 24, path + name
        if typ == "BoolProperty":
            o = v + 1
            continue
        sname = None
        if typ in ("StructProperty", "ByteProperty"):
            sname = _nm(pk, d, v)
            on_name(v)
            v += 8
        if v + size > end:
            raise ValueError("%s runs past the end" % p)
        if typ in OBJ_TYPES:
            assert size == 4, p
            on_obj(v, p)
        elif typ == "NameProperty":
            assert size == 8, p
            on_name(v)
        elif typ == "ByteProperty":
            if size == 8:
                on_name(v)
            else:
                assert size == 1, p
        elif typ == "StructProperty":
            if sname not in IMMUTABLE:
                e = _walk(pk, d, v, v + size, on_name, on_obj, p + ".")
                assert e == v + size, "%s: struct %s is not tagged" % (p, sname)
        elif typ == "ArrayProperty":
            n = _i32(d, v)
            if name in OBJ_ARR:
                assert size == 4 + 4 * n, p
                for k in range(n):
                    on_obj(v + 4 + 4 * k, "%s[%d]" % (p, k))
            elif name in NAME_ARR:
                assert size == 4 + 8 * n, p
                for k in range(n):
                    on_name(v + 4 + 8 * k)
            elif name in STRUCT_ARR:
                at = v + 4
                for k in range(n):
                    at = _walk(pk, d, at, v + size, on_name, on_obj, "%s[%d]." % (p, k))
                assert at == v + size, "%s: array layout" % p
            elif name not in RAW_ARR:
                raise ValueError("%s: unknown array (size %d, %d elements)" % (p, size, n))
        elif typ not in ("IntProperty", "FloatProperty", "StrProperty"):
            raise ValueError("%s: unhandled property type %s" % (p, typ))
        o = v + size


def _tags(pk, d, o):
    """[{name, type, size, aidx, sname, start, val, end}] of the top-level tags at d[o:], offset of the None tag."""
    out = []
    while True:
        start = o
        name = _nm(pk, d, o)
        if name == "None":
            return out, start
        typ = _nm(pk, d, o + 8)
        size, aidx = struct.unpack_from("<ii", d, o + 16)
        o += 24
        sname = None
        if typ == "BoolProperty":
            size_on_disk = 1
        else:
            size_on_disk = size
            if typ in ("StructProperty", "ByteProperty"):
                sname = _nm(pk, d, o)
                o += 8
        out.append({"name": name, "type": typ, "size": size, "aidx": aidx, "sname": sname, "start": start, "val": o,
                    "end": o + size_on_disk})
        o += size_on_disk


def _ref_text(pk, r):
    if r == 0:
        return "None"
    return pk.full_name(r)


def _vtext(pk, d, typ, v, size, sname, name):
    """A tag value as text (object references as full paths): the EXPECT format of CDO_EDITS."""
    if typ == "BoolProperty":
        return str(d[v])
    if typ == "IntProperty":
        return str(_i32(d, v))
    if typ == "FloatProperty":
        return "%g" % struct.unpack_from("<f", d, v)[0]
    if typ in OBJ_TYPES:
        return _ref_text(pk, _i32(d, v))
    if typ == "NameProperty":
        return _nm(pk, d, v)
    if typ == "ByteProperty":
        return _nm(pk, d, v) if size == 8 else str(d[v])
    if typ == "StrProperty":
        n = _i32(d, v)
        return repr(d[v + 4:v + 4 + n - 1].decode("latin1")) if n >= 0 else repr(d[v + 4:v + 4 - 2 * n].decode("utf-16le").rstrip("\0"))
    if typ == "StructProperty":
        if sname in IMMUTABLE:
            return "%s:%s" % (sname, d[v:v + size].hex())
        return "(" + _region_text(pk, d, v, v + size) + ")"
    if typ == "ArrayProperty":
        n = _i32(d, v)
        if name in OBJ_ARR:
            return "[" + ", ".join(_ref_text(pk, _i32(d, v + 4 + 4 * k)) for k in range(n)) + "]"
        if name in NAME_ARR:
            return "[" + ", ".join(_nm(pk, d, v + 4 + 8 * k) for k in range(n)) + "]"
        if name in STRUCT_ARR:
            items, at = [], v + 4
            for k in range(n):
                tl, none_at = _tags(pk, d, at)
                items.append("(" + _region_text(pk, d, at, none_at + 8) + ")")
                at = none_at + 8
            return "[" + ", ".join(items) + "]"
        return "raw:" + d[v:v + size].hex()
    raise ValueError(typ)


def _region_text(pk, d, o, end):
    tl, none_at = _tags(pk, d, o)
    assert none_at + 8 == end, "tag region"
    return ", ".join("%s%s=%s" % (t["name"], "[%d]" % t["aidx"] if t["aidx"] else "",
                                  _vtext(pk, d, t["type"], t["val"], t["size"], t["sname"], t["name"])) for t in tl)


def _tag_text(pk, d, t):
    return _vtext(pk, d, t["type"], t["val"], t["size"], t["sname"], t["name"])


def _serial(pk, x):
    e = pk.exports[x - 1]
    return pk.data[e["off"]:e["off"] + e["size"]]


def _tag_start(pk, x):
    """Where an export's tags start: component templates (TemplateOwnerClass, TemplateName, then NetIndex) at 16."""
    return 16 if pk.class_name(pk.exports[x - 1]).endswith("Component") else 4


def source():
    """The mod's SRGame.upk (Regular), checked: the analysed file, stock indices kept, the expected additions."""
    if "pk" not in _SRC:
        assert os.path.exists(SRC_SRGAME), "the MP Guns mod is not extracted at %s" % SRC_SRGAME
        src = Package(SRC_SRGAME)
        assert len(src.imports) == SRC_STOCK_IMPORTS and len(src.names) == SRC_STOCK_NAMES + 184
        assert len(src.exports) == SRC_STOCK_EXPORTS + 359
        cnt = Counter(src.class_name(src.exports[x - 1]) for x in range(SRC_STOCK_EXPORTS + 1, len(src.exports) + 1))
        assert dict(cnt) == EXPECT_NEW, "the mod's additions are not the analysed ones: %s" % dict(cnt)
        _SRC["pk"] = src
    return _SRC["pk"]


def new_exports(src):
    return list(range(SRC_STOCK_EXPORTS + 1, len(src.exports) + 1))


def _class_layout(d):
    """A copied Class export (the mod clones stock subclasses with no functions): names / objects / nothing else."""
    names, objs = [], [4, 8, 12, 16, 20]                # SuperField, Next, ScriptText, Children, CppText
    assert all(_i32(d, o) == 0 for o in (8, 12, 16, 20)), "class with children / script text"
    assert d[24:32] == b"\xff" * 8 and _i32(d, 32) == 0 and _i32(d, 36) == 0, "class with script"
    assert _i32(d, 46) == 0 and _i32(d, 50) == 0, "class with states / functions"
    objs.append(58)                                      # ClassWithin
    names.append(62)                                     # ClassConfigName
    n = _i32(d, 70)                                      # ComponentNameToDefaultObjectMap
    for k in range(n):
        names.append(74 + 12 * k)
        objs.append(82 + 12 * k)
    p = 74 + 12 * n
    assert _i32(d, p) == 0 and _i32(d, p + 4) == 0, "class interfaces / DontSortCategories"
    h = _i32(d, p + 8)                                   # HideCategories
    names += [p + 12 + 8 * k for k in range(h)]
    p += 12 + 8 * h
    assert _i32(d, p) == 0 and _i32(d, p + 4) == 0, "class AutoExpand / AutoCollapse categories"
    names.append(p + 8)                                  # DLLBindName
    objs.append(p + 16)                                  # ClassDefaultObject
    assert p + 20 == len(d), "class layout"
    return names, objs, []


def layout(pk, x):
    """(name offsets, object offsets, bulk offset fields, external TFC mips [(offset, size)]) of export x's serial.
    A bulk field must hold its own absolute file position + 4 (checked here on the source). Fails on anything not
    understood: every byte that is neither a name, an object nor a bulk offset is copied verbatim."""
    e = pk.exports[x - 1]
    d = _serial(pk, x)
    cls = pk.class_name(e)
    off = e["off"]
    if cls == "Class":
        return _class_layout(d) + ([],)
    names, objs, bulk, tfc = [], [], [], []
    start = _tag_start(pk, x)
    if start == 16:
        objs.append(0)
        names.append(4)
        assert _i32(d, 12) == -1, "component NetIndex"
    on_n, on_o = names.append, (lambda o, p: objs.append(o))
    if cls == "SkeletalMesh":
        import skmesh
        m = skmesh.parse(pk, d)
        assert skmesh.serialize(m, off) == d, "skmesh does not round-trip %s" % pk.full_name(x)
        pe = len(m["head"])
        assert _walk(pk, d, 4, pe, on_n, on_o) == pe
        mat = pe + 28
        assert _i32(d, mat) == len(m["materials"])
        objs += [mat + 4 + 4 * k for k in range(len(m["materials"]))]
        skel = mat + 4 + 4 * len(m["materials"]) + 24
        assert _i32(d, skel) == m["nbones"]
        names += [skel + 4 + 52 * b for b in range(m["nbones"])]
        # the per-LOD bulk offsets: the fields serialize() writes from its placement offset
        a, b = skmesh.serialize(m, 0), skmesh.serialize(m, 1 << 20)
        diffs = [k for k in range(0, len(a), 4096) for k in range(k, min(k + 4096, len(a))) if a[k] != b[k]] \
            if a != b else []
        cands = sorted(set(c for k in diffs for c in range(max(0, k - 3), k + 1)))
        bulk = [c for c in cands if c + 4 <= len(a) and _i32(a, c) == c + 4 and _i32(b, c) == (1 << 20) + c + 4]
        assert all(any(c <= k < c + 4 for c in bulk) for k in diffs) and len(bulk) == len(m["lods"]), "mesh bulk offsets"
        assert all(_i32(d, c) == off + c + 4 for c in bulk), "mesh bulk offsets in the source"
        t = len(d) - len(m["tail"])
        nmap = _i32(d, t)                                # NameIndexMap
        assert nmap == m["nbones"]
        names += [t + 4 + 12 * k for k in range(nmap)]
        q = t + 4 + 12 * nmap
        assert _i32(d, q) == 0 and _i32(d, q + 4) == 0 and _i32(d, q + 8) == 0, "mesh kDOPs / bone break data"
        nc = _i32(d, q + 12)                             # clothing assets
        objs += [q + 16 + 4 * k for k in range(nc)]
        r = q + 16 + 4 * nc
        assert len(d) - r == 20 and _i32(d, r) == 4, "mesh tail"
        return names, objs, bulk, tfc
    pend = _walk(pk, d, start, len(d), on_n, on_o)
    tail = len(d) - pend
    if cls == "AnimSequence":
        assert tail >= 8 and _i32(d, pend) == 0 and _i32(d, pend + 4) == tail - 8, "AnimSequence tail"
    elif cls in ("YSoundCueFMOD", "PhysicsAssetInstance", "RB_BodySetup"):
        assert d[pend:] == b"\0" * 4, "%s tail" % cls
    elif cls == "PointLightComponent":
        assert d[pend:] == b"\0" * 8, "%s tail" % cls
    elif cls in ("YFMODResource_FSB", "YFMODResource_FEV"):
        o = pend
        for k in range(3):
            fl, cnt, sz, bo = struct.unpack_from("<iiii", d, o)
            assert fl == 0 and cnt == sz >= 0 and (k == 0) == (sz > 0) and bo == off + o + 16, "FMOD bulk block %d" % k
            bulk.append(o + 12)
            o += 16 + sz
        if cls == "YFMODResource_FEV":
            assert d[o:o + 8] == b"\0" * 8, "FEV tail"
            o += 8
        n = _i32(d, o)
        ext = b".fev\0" if cls == "YFMODResource_FEV" else b".fsb\0"
        assert n > 0 and o + 4 + n == len(d) and d[-5:].lower() == ext, "FMOD file path"
    elif cls == "Texture2D":
        o = pend
        fl, cnt, sz, bo = struct.unpack_from("<iiii", d, o)          # SourceArt
        assert not fl & 1 and bo == off + o + 16, "texture SourceArt"
        bulk.append(o + 12)
        o += 16 + sz
        nm = _i32(d, o)
        o += 4
        for k in range(nm):
            fl, cnt, sz, bo = struct.unpack_from("<iiii", d, o)
            if fl & 1:                                                # in a texture cache (0x20: unused mip)
                if not fl & 0x20:
                    tfc.append((bo, sz))
                o += 16
            else:
                assert bo == off + o + 16, "inline mip %d" % k
                bulk.append(o + 12)
                o += 16 + sz
            o += 8                                                    # SizeX, SizeY
        assert len(d) - o == 20 and _i32(d, o + 16) == 0, "texture tail"     # cache GUID, 0
    elif cls == "MaterialInstanceConstant":
        o = pend
        assert _i32(d, o) == 0 and _i32(d, o + 4) == 0, "MIC compile errors / dependency map"
        o += 8 + 4 + 16 + 4
        n = _i32(d, o)                                                # uniform expression textures
        objs += [o + 4 + 4 * k for k in range(n)]
        o += 4 + 4 * n
        assert d[o:o + 88].hex() == MIC_MID, "MIC material data"
        o += 88 + 16                                                  # (+ the base material id)
        c = _i32(d, o)                                                # static switch parameters
        names += [o + 4 + 32 * k for k in range(c)]
        o += 4 + 32 * c
        assert d[o:] == b"\0" * 12, "MIC static parameter tail"
    else:
        assert tail == 0, "%s %s: %d unexpected bytes after the tags" % (cls, pk.full_name(x), tail)
    return names, objs, bulk, tfc


def _remap_bytes(src, d, names, objs, nidx, ref):
    out = bytearray(d)
    for o in names:
        i, n = struct.unpack_from("<ii", d, o)
        struct.pack_into("<i", out, o, nidx(src.names[i]))
    for o in objs:
        struct.pack_into("<i", out, o, ref(_i32(d, o)))
    return out


def _edit_tag_bytes(src, cdo, prop, aidx, nidx, ref):
    """The mod's tag (prop, aidx) of export cdo, remapped: (bytes, its value text in the source)."""
    x = _src_index(src, cdo)
    d = _serial(src, x)
    tl, _ = _tags(src, d, _tag_start(src, x))
    t = next(t for t in tl if t["name"] == prop and t["aidx"] == aidx)
    blob = d[t["start"]:t["end"]]
    names, objs = [], []
    # the tag on its own + a None, walked for its names / objects
    none = struct.pack("<ii", src.names.index("None"), 0)
    _walk(src, blob + none, 0, len(blob) + 8, names.append, lambda o, p: objs.append(o))
    names = [o for o in names if o < len(blob)]
    return bytes(_remap_bytes(src, blob, names, objs, nidx, ref)), _tag_text(src, d, t)


def _src_index(pk, full):
    key = id(pk)
    if key not in _SRC_IDX:
        _SRC_IDX[key] = {}
        for i in range(len(pk.exports)):
            _SRC_IDX[key].setdefault(pk.full_name(i + 1), i + 1)
    return _SRC_IDX[key][full]


def _with_tag(pk, d, start, prop, aidx, blob):
    tl, none_at = _tags(pk, d, start)
    t = next((t for t in tl if t["name"] == prop and t["aidx"] == aidx), None)
    if t:
        return d[:t["start"]] + blob + d[t["end"]:]
    return d[:none_at] + blob + d[none_at:]


def _check_target_tag(pk, d, start, cdo, prop, aidx, want):
    tl, _ = _tags(pk, d, start)
    t = next((t for t in tl if t["name"] == prop and t["aidx"] == aidx), None)
    got = _tag_text(pk, d, t) if t else None
    assert _fingerprint(got) == want, "%s.%s[%d] is %r, want %r (not the analysed value)" % (cdo, prop, aidx, got, want)


def reps_for(pk):
    """{export index (0-based): serializer} with the CDO tag edits that name stock objects only, and report lines.
    pk: the backup SRGame (stock export / name / import tables)."""
    src = source()
    names_ok = set(pk.names)
    byname = {}
    for i in range(len(pk.exports)):
        byname.setdefault(pk.full_name(i + 1), i)

    def nidx(s):
        assert s in names_ok, "name %r is not in SRGame (a 'stock' phase edit needs only stock names)" % s
        return pk.names.index(s)

    def ref(r):
        if r == 0:
            return 0
        assert 0 < r <= SRC_STOCK_EXPORTS or -SRC_STOCK_IMPORTS <= r < 0, "a 'stock' phase edit names a copied object"
        _same_object(src, pk, r)
        return r
    done, report = {}, []
    for cdo, prop, aidx, phase, stock_txt, mod_txt in CDO_EDITS:
        if phase != "stock":
            continue
        i = byname[cdo]
        d = done.get(i, _serial(pk, i + 1))
        start = _tag_start(pk, i + 1)
        _check_target_tag(pk, d, start, cdo, prop, aidx, stock_txt)
        blob, txt = _edit_tag_bytes(src, cdo, prop, aidx, nidx, ref)
        assert _fingerprint(txt) == mod_txt, "the mod's %s.%s is %r, want %r" % (cdo, prop, txt, mod_txt)
        done[i] = _with_tag(pk, d, start, prop, aidx, blob)
        _check_target_tag(pk, done[i], start, cdo, prop, aidx, mod_txt)
        report.append(cdo+"."+prop)
    reps = {i: (lambda b: (lambda off: b))(bytes(d)) for i, d in done.items()}
    return reps, report


def _same_object(src, pk, r):
    """A source reference to a stock object must be the same object at the same index in the target (every tool only
    appends exports / imports)."""
    key = (id(pk), r)
    if key in _SAME:
        return
    if r > 0:
        a, b = src.exports[r - 1], pk.exports[r - 1]
        assert src.full_name(r) == pk.full_name(r) and src.class_name(a) == pk.class_name(b), \
            "export %d: %s in the mod, %s here" % (r, src.full_name(r), pk.full_name(r))
    else:
        a, b = src.imports[-r - 1], pk.imports[-r - 1]
        assert src.full_name(r) == pk.full_name(r) and (a["class_pkg"], a["class"]) == (b["class_pkg"], b["class"]), \
            "import %d: %s in the mod, %s here" % (-r, src.full_name(r), pk.full_name(r))
    _SAME[key] = True


def plan(pk, src):
    """Names, export entries, blob makers and the object map for the copied exports, plus the 'new' phase CDO tags."""
    new = new_exports(src)
    tfull = set(pk.full_name(i + 1) for i in range(len(pk.exports)))
    for x in new:
        f = src.full_name(x)
        if src.class_name(src.exports[x - 1]) != "Package":
            assert f not in tfull, "SRGame.upk already has %s (already patched?)" % f
    names, name_idx = [], {}

    def nidx(s):
        if s not in name_idx:
            if s in pk.names:
                name_idx[s] = pk.names.index(s)
            else:
                name_idx[s] = len(pk.names) + len(names)
                names.append(s)
        return name_idx[s]
    base = len(pk.exports) + 1
    omap = {x: base + k for k, x in enumerate(new)}

    def ref(r):
        if r == 0:
            return 0
        if r > SRC_STOCK_EXPORTS:
            return omap[r]
        _same_object(src, pk, r)
        return r
    entries, blobs, info = [], {}, {}
    for x in new:
        e = src.exports[x - 1]
        at = e["entry"]
        en = bytearray(src.data[at:at + 48 + 4 * _i32(src.data, at + 44) + 20])
        cls, sup, outer, nm, num, arch = struct.unpack_from("<6i", en, 0)
        struct.pack_into("<6i", en, 0, ref(cls), ref(sup), ref(outer), nidx(src.names[nm]), num, ref(arch))
        struct.pack_into("<ii", en, 32, 0, 0)
        entries.append(bytes(en))
        nl, ol, bulk, tfc = layout(src, x)
        blobs[omap[x]] = (bytes(_remap_bytes(src, _serial(src, x), nl, ol, nidx, ref)), bulk)
        info[omap[x]] = (x, tfc)
    cdo = []
    for c, prop, aidx, phase, stock_txt, mod_txt in CDO_EDITS:
        if phase == "new":
            blob, txt = _edit_tag_bytes(src, c, prop, aidx, nidx, ref)
            assert _fingerprint(txt) == mod_txt, "the mod's %s.%s is %r, want %r" % (c, prop, txt, mod_txt)
            cdo.append((c, prop, aidx, stock_txt, mod_txt, blob))
    return {"names": names, "entries": entries, "blobs": blobs, "omap": omap, "info": info, "cdo": cdo, "new": new}


def add_exports(srgame_path):
    """After the installer wrote SRGame.upk (uncompressed): the mod's 359 exports copied in, then the CDO tag edits that
    name them. Returns report lines."""
    pk = Package(srgame_path)
    assert not pk.chunks, "mp_guns.add_exports needs the uncompressed SRGame.upk the installer wrote"
    src = source()
    P = plan(pk, src)
    limit = _tfc_size()
    ntfc = 0
    for idx, (x, tfc) in P["info"].items():
        for bo, sz in tfc:
            assert 0 <= bo and bo + sz <= limit, "%s: Textures.tfc mip at %d past the stock cache" % (src.full_name(x), bo)
            ntfc += 1
    raw, nbulk = tables.grow(pk.data, pk, P["names"], [], P["entries"])
    tmp = srgame_path + ".mpguns.tmp"
    pk2 = tables._reopen(raw, tmp)
    raw = bytearray(raw)
    for idx in sorted(P["blobs"]):
        blob, bulk = P["blobs"][idx]
        blob = bytearray(blob)
        while len(raw) % 16:
            raw.append(0)
        off = len(raw)
        for c in bulk:
            struct.pack_into("<i", blob, c, off + c + 4)
        tables._append(raw, pk2, idx, bytes(blob))
    # the 'new' phase CDO tags (each edited export re-appended once with all its tags)
    byname = {}
    for i in range(len(pk2.exports)):
        byname.setdefault(pk2.full_name(i + 1), i + 1)
    edited = {}
    for c, prop, aidx, stock_txt, mod_txt, blob in P["cdo"]:
        x = byname[c]
        d = edited.get(x, bytes(_serial(pk2, x)))
        start = _tag_start(pk2, x)
        _check_target_tag(pk2, d, start, c, prop, aidx, stock_txt)
        edited[x] = _with_tag(pk2, d, start, prop, aidx, blob)
    for x in sorted(edited):
        tables._append(raw, pk2, x, edited[x])
    with open(tmp, "wb") as f:
        f.write(raw)
    try:
        rep = check_srgame(tmp, stock=pk)
    except Exception:
        os.remove(tmp)
        raise
    replace_retry(tmp, srgame_path)
    return ["mp_guns: %d exports copied from the MP Guns mod (%d names, %d bulk offsets moved, %d Textures.tfc mips in the "
            "stock cache), %d CDO tags naming them" % (len(P["entries"]), len(P["names"]), nbulk, ntfc, len(P["cdo"]))] + rep


def _canon(pk, x, names, objs, bulk):
    d = _serial(pk, x)
    masked = bytearray(d)
    for o in names:
        masked[o:o + 4] = b"\0\0\0\0"
    for o in objs + bulk:
        masked[o:o + 4] = b"\0\0\0\0"
    return ([_nm(pk, d, o) for o in names], [_ref_text(pk, _i32(d, o)) for o in objs], bytes(masked))


def existing_exports(pk):
    """Recognize the Regular MP block within an expanded campaign, including AO2.

    AO2 embeds these exports between two other additions. Locate the first
    new weapon class in the Regular layout, then verify the whole block using
    resolved paths instead of assuming either a fixed index or a package tail.
    """
    anchors = [i+1 for i,e in enumerate(pk.exports) if e["name"] == NEW_CLASSES[0]
               and pk.class_name(e) == "Class" and pk.full_name(i+1) == NEW_CLASSES[0]]
    if not anchors:
        return None
    if len(anchors) != 1:
        raise ValueError("Ambiguous MP weapon classes in SRGame.upk.")
    first = anchors[0] - 317
    block = range(first, first+sum(EXPECT_NEW.values()))
    if first <= SRC_STOCK_EXPORTS or block[-1] > pk.expcount:
        raise ValueError("Incomplete MP weapon exports in SRGame.upk.")
    # Fingerprint of the verified Regular release. Include all references and
    # non-art data, allowing the selected pack to replace the actual art/audio.
    digest = hashlib.sha256()
    for x in block:
        e = pk.exports[x-1]
        kind = pk.class_name(e)
        names, refs, bulk, tfc = layout(pk, x)
        if not all(0 <= a and 0 < n and a+n <= _tfc_size() for a,n in tfc):
            raise ValueError("Invalid campaign texture range in "+pk.full_name(x))
        nn, rr, raw = _canon(pk, x, names, refs, bulk)
        fields = [_ref_text(pk, _i32(pk.data, e["entry"]+k)) for k in (0, 4, 8, 20)]
        digest.update(repr((kind, pk.full_name(x), fields, rr)).encode("utf-8"))
        if kind not in ART:
            digest.update(repr(nn).encode("utf-8"))
            digest.update(raw)
    # Field Conditions keeps the same 359 campaign exports and class data,
    # with different material slots on eleven weapon meshes. Match the full
    # reference layout for each variant, then verify every CDO edit below.
    if digest.hexdigest() not in (
            "c3951574db647776649343f950c5d1769fd83dc80be5a20171fe467151a253c0",  # Regular
            "6f279e4c993e93fcb60766e246ef4ea0e73efd74dc056d8121cca3ebe1edc5b8",  # Field Conditions
            "218aa95e729838ddf467e8bd37de46e38c40a2077e7cd405e1c71ceee5db797f",  # Field Conditions with RON
    ):
        raise ValueError("The existing MP weapon classes or bindings differ from MP Guns Regular.")
    byname = {}
    for i in range(SRC_STOCK_EXPORTS):
        byname.setdefault(pk.full_name(i+1), i+1)
    for c, prop, aidx, _, _, mod_txt in CDO_EDITS:
        x = byname[c]
        _check_target_tag(pk, _serial(pk, x), _tag_start(pk, x), c, prop, aidx, mod_txt)
    return block


def check_srgame(path, stock=None):
    """Re-reads a patched SRGame: every copy decodes to its source (names, object paths, the native data bar bulk offsets,
    each of which points at its own data), the bulk-offset scan of later header growths finds exactly those fields,
    every CDO edit (both phases) holds the mod's value; with stock (the package before add_exports) every old export is
    unchanged bar bulk offsets moved by the header growth and the edited CDOs."""
    pk = Package(path)
    src = source()
    full = {}
    for i in range(len(pk.exports)):
        full.setdefault((pk.full_name(i + 1), pk.class_name(pk.exports[i])), []).append(i + 1)
    rep, expect_bulk, copies = [], set(), []
    for x in new_exports(src):
        key = (src.full_name(x), src.class_name(src.exports[x - 1]))
        hits = [t for t in full.get(key, []) if t > (len(stock.exports) if stock is not None else 0)]
        assert len(hits) == 1, "%s: %d copies" % (key[0], len(hits))
        t = hits[0]
        se, te = src.exports[x - 1], pk.exports[t - 1]
        sn, so, sb, _ = layout(src, x)
        tn, to, tb, _ = (sn, so, sb, None)                    # same layout (sizes unchanged by the remap)
        assert se["size"] == te["size"], key[0]
        a, b = _canon(src, x, sn, so, sb), _canon(pk, t, tn, to, tb)
        assert a[0] == b[0], "%s: names differ" % key[0]
        assert a[1] == b[1], "%s: references differ" % key[0]
        assert a[2] == b[2], "%s: data differs" % key[0]
        d = _serial(pk, t)
        for c in tb:
            assert _i32(d, c) == te["off"] + c + 4, "%s: bulk offset" % key[0]
            expect_bulk.add(te["off"] + c)
        for k in (0, 4, 8, 20):                                # class, super, outer, archetype
            sv, tv = _i32(src.data, se["entry"] + k), _i32(pk.data, te["entry"] + k)
            assert _ref_text(src, sv) == _ref_text(pk, tv), "%s: entry field %d" % (key[0], k)
        assert _i32(src.data, se["entry"] + 24) == _i32(pk.data, te["entry"] + 24), "%s: object flags" % key[0]
        copies.append(te)
    class _Sub:
        exports = copies
    found = set(tables.bulk_positions(pk.data, _Sub))
    assert found == expect_bulk, "bulk-offset scan: %d extra, %d missed in the copies" % (len(found - expect_bulk), len(expect_bulk - found))
    rep.append("mp_guns: %d copies decode to their sources (names, references, native data); %d bulk offsets self-point and "
               "are exactly what the header-growth scan finds" % (len(copies), len(expect_bulk)))
    byname = {}
    for i in range(len(pk.exports)):
        byname.setdefault(pk.full_name(i + 1), i + 1)
    cdos = set()
    for c, prop, aidx, phase, stock_txt, mod_txt in CDO_EDITS:
        x = byname[c]
        _check_target_tag(pk, _serial(pk, x), _tag_start(pk, x), c, prop, aidx, mod_txt)
        cdos.add(x)
    rep.append("mp_guns: %d CDO tags hold the mod's values (%d exports)" % (len(CDO_EDITS), len(cdos)))
    for cl in NEW_CLASSES:
        x = byname[cl]
        assert pk.class_name(pk.exports[x - 1]) == "Class"
        cdo = byname["Default__" + cl]
        assert pk.class_name(pk.exports[cdo - 1]) == cl and _i32(_serial(pk, x), len(_serial(pk, x)) - 4) == cdo
    rep.append("mp_guns: classes %s with their CDOs" % ", ".join(NEW_CLASSES))
    if stock is not None:
        grow_by = pk.exports[0]["off"] - stock.exports[0]["off"]
        nbulk = 0
        for i, e in enumerate(stock.exports):
            assert pk.full_name(i + 1) == stock.full_name(i + 1) and pk.exports[i]["class"] == e["class"]
            if i + 1 in cdos or e["size"] == 0:
                continue
            a, b = stock.data[e["off"]:e["off"] + e["size"]], _serial(pk, i + 1)
            if a == b:
                continue
            assert len(a) == len(b) and pk.exports[i]["off"] == e["off"] + grow_by, "export %d %s changed" % (i, stock.full_name(i + 1))
            diff = sorted(k for k in range(len(a)) if a[k] != b[k])
            while diff:
                k = diff[0]
                c = next((c for c in range(max(0, k - 3), k + 1) if c + 4 <= len(a) and _i32(b, c) - _i32(a, c) == grow_by
                          and _i32(a, c) == e["off"] + c + 4), None)
                assert c is not None, "export %d %s changed at %d" % (i, stock.full_name(i + 1), k)
                diff = [q for q in diff if not c <= q < c + 4]
                nbulk += 1
        rep.append("mp_guns: every other export unchanged (%d bulk offsets moved by the header growth %d)" % (nbulk, grow_by))
    return rep


def startup_reps(pk):
    """{export index: serializer} for Startup_INT.upk (stock): the HiRes weapon font with the MP pages and glyphs."""
    i = next(i for i in range(len(pk.exports)) if pk.full_name(i + 1) == FONT)
    d = _serial(pk, i + 1)
    tl, none_at = _tags(pk, d, 4)
    ch = next(t for t in tl if t["name"] == "Characters")
    tx = next(t for t in tl if t["name"] == "Textures")
    n = _i32(d, ch["val"])
    assert n == 256 and ch["size"] == 4 + 21 * n, "font characters"
    out = bytearray(d)
    for c, (old, new) in FONT_CHARS.items():
        at = ch["val"] + 4 + 21 * ord(c)
        got = struct.unpack_from("<4iBi", d, at)
        assert got in (old, new), "unexpected glyph %r in the selected HUD" % c
        struct.pack_into("<4iBi", out, at, *new)
    nt = _i32(d, tx["val"])
    pages = [_i32(d, tx["val"] + 4 + 4 * k) for k in range(nt)]
    existing = [pk.full_name(r) for r in pages]
    primary = [FONT + ".Texture2D_2", FONT + ".Texture2D_3"]
    if existing == primary + FONT_PAGES:
        return {} if out == d else {i: lambda off: bytes(out)}
    assert existing == primary, "font pages"
    add = []
    for p in FONT_PAGES:
        r = next(i_ + 1 for i_ in range(len(pk.exports)) if pk.full_name(i_ + 1) == p)
        assert pk.class_name(pk.exports[r - 1]) == "Texture2D"
        add.append(r)
    newarr = struct.pack("<i", nt + len(add)) + b"".join(struct.pack("<i", r) for r in pages + add)
    head = bytes(out[tx["start"]:tx["val"]])
    head = head[:16] + struct.pack("<i", len(newarr)) + head[20:]
    blob = bytes(out[:tx["start"]]) + head + newarr + bytes(out[tx["end"]:])
    return {i: (lambda b: (lambda off: b))(blob)}


def check_startup(path):
    pk = Package(path)
    i = next(i for i in range(len(pk.exports)) if pk.full_name(i + 1) == FONT)
    d = _serial(pk, i + 1)
    tl, _ = _tags(pk, d, 4)
    ch = next(t for t in tl if t["name"] == "Characters")
    tx = next(t for t in tl if t["name"] == "Textures")
    for c, (old, new) in FONT_CHARS.items():
        assert struct.unpack_from("<4iBi", d, ch["val"] + 4 + 21 * ord(c)) == new, c
    # An overhaul can bundle the full MP campaign without a separate archive.
    # In that mode FONT_CHARS is empty, so check all 11 slots independently.
    slots = _glyphs(pk)
    coords = b"".join(struct.pack("<4iBi", *v) for v in slots.values())
    assert hashlib.sha256(coords).hexdigest() == "f56e813f639bd33249bb64d9ded6b096cd56473297fb3db65a28f99d6abe8dcb", "MP glyphs"
    pages = [pk.full_name(_i32(d, tx["val"] + 4 + 4 * k)) for k in range(_i32(d, tx["val"]))]
    assert pages == [FONT + ".Texture2D_2", FONT + ".Texture2D_3"] + FONT_PAGES, pages
    return "Startup_INT.upk: %s %d glyphs -> MP icons, pages %s" % (FONT, len(slots), ", ".join(p.split(".")[-1] for p in pages))
