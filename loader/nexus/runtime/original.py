"""Look up a fingerprinted original in this user's game or rollback journal."""
import hashlib
from stock import GAME, VAULT
ORIGINALS={
 "config/brancheditor.ini": [
  160,
  "33d0d9263c81e366b2271465d6dc454155cbdd3e"
 ],
 "config/brancheditorusersettings.ini": [
  160,
  "5bebcee20d8c5fd136dea0575066a10bc5aeb7e1"
 ],
 "config/branchengine.ini": [
  1184,
  "9356d9ff5e9588851fac8a1248c026139b8b1d02"
 ],
 "config/branchgame.ini": [
  144,
  "a2d5039d727dea90718fe90d70c4ecf4e8983ef6"
 ],
 "config/branchinput.ini": [
  144,
  "67b2bc91d81b04dcf3a08feac3fc16cbb9b29a14"
 ],
 "config/branchpawn.ini": [
  80,
  "0a19d7d1323f564ad13f69da958578cbef33f2c4"
 ],
 "config/branchweapon.ini": [
  80,
  "0a19d7d1323f564ad13f69da958578cbef33f2c4"
 ],
 "config/defaultai_tuning.ini": [
  23328,
  "27ea5d3defe2bccf88c8ccfea3913c7008df338d"
 ],
 "config/defaultaidefinition.ini": [
  1424,
  "f9b0d102bf0898b34086ecc4017a983aba356f37"
 ],
 "config/defaultcompat.ini": [
  23936,
  "e238b58d560d51508acb5455536c7b1a2f17aeab"
 ],
 "config/defaultdatastore.ini": [
  240992,
  "63e756577e8226c44dbc3f5461585ef903d1d33d"
 ],
 "config/defaultdifficulty.ini": [
  2192,
  "19402a0c4301d8e118020cfcdd9409aaee121330"
 ],
 "config/defaulteditor.ini": [
  19808,
  "7445e04b15856ff2cc782b56944b7195a4093f84"
 ],
 "config/defaulteditorkeybindings.ini": [
  80,
  "68cf00efe978fc6d3671c8ad11e6b149f9924ca1"
 ],
 "config/defaulteditorusersettings.ini": [
  416,
  "961f3058ed64e284cc6a7cff1e695b989050bfbc"
 ],
 "config/defaultengine.ini": [
  75888,
  "6580787023ca904c33db088556f4b7f0765347e8"
 ],
 "config/defaultgame.ini": [
  680352,
  "000b63306fcee611a5863bd3a1f0f3106e617e3d"
 ],
 "config/defaultinput.ini": [
  77728,
  "f7bcf9b45495bc42a7e2e423f15a6588b48809f8"
 ],
 "config/defaultinputdefaults.ini": [
  144,
  "2f3670307cc3389de5fd28df1e4e22d9f57f8159"
 ],
 "config/defaultlightmass.ini": [
  192,
  "53578cc32e74da52c69fe0fe0fe91674e400d95d"
 ],
 "config/defaultpawn.ini": [
  75328,
  "af7da289d605eaddb33649fc96c2b4d3538a2622"
 ],
 "config/defaultpawn_coop.ini": [
  64,
  "d01e977edcad2508196e95e32443579637ca22c7"
 ],
 "config/defaultpawneasy.ini": [
  2672,
  "21d97ea30098d43fd0f686f49a4d73b85ee960f2"
 ],
 "config/defaultpawneasy_coop.ini": [
  64,
  "8121f5611cc96ec5e1645231c5bcae07084f94ab"
 ],
 "config/defaultpawnhard.ini": [
  2208,
  "9a8605c6f69fe8d5716c004e4bd3ed1291d57b16"
 ],
 "config/defaultpawnhard_coop.ini": [
  64,
  "d17ec283cf714aa44938a16d7cad8928752a6637"
 ],
 "config/defaultpawninsane.ini": [
  2208,
  "8be767aafeb848daf1fd6bb2cbcef8f5f85e3830"
 ],
 "config/defaultpawninsane_coop.ini": [
  64,
  "2c400c23b5d311616de56c6a3fe6ca1230eef272"
 ],
 "config/defaultui.ini": [
  8336,
  "f07ff4f54a259c97263e87dca8f7b8a5a508b1da"
 ],
 "config/defaultweapon.ini": [
  164688,
  "a7f69bca22ccb261619883e61ea0b5525a63df55"
 ],
 "config/defaultweapon_coop.ini": [
  64,
  "4c4e38a8e078508444aef0a7a866b5c7cc47a50a"
 ],
 "config/defaultweaponeasy.ini": [
  4384,
  "811afdff96c0c956e0757f36bfa6792ac2e4c2f6"
 ],
 "config/defaultweaponeasy_coop.ini": [
  64,
  "03b58f31d26d1d71d061466ef704c83042226e38"
 ],
 "config/defaultweapongfx.ini": [
  0,
  "0000000000000000000000000000000000000000"
 ],
 "config/defaultweaponhard.ini": [
  2672,
  "f83cf730485a547d07690654216bfffd9857006f"
 ],
 "config/defaultweaponhard_coop.ini": [
  64,
  "cc1152fc5d62e816efaf91197b4a87aaa5f084f8"
 ],
 "config/defaultweaponinsane.ini": [
  4528,
  "1222d6591d94ef36c4b1db6750fa6db7641e8f0a"
 ],
 "config/defaultweaponinsane_coop.ini": [
  64,
  "5cb42b62c1f448622a95660583d4ffc865da6db8"
 ],
 "config/defaultweaponmod.ini": [
  15184,
  "568fd0648bbb44f96011ec50b0ea61694da133dd"
 ],
 "config/defaultweaponmodmultiplayer.ini": [
  480,
  "1d27304850fcaa5bec20ef7b166c55df20d5b421"
 ],
 "config/defaultweaponmultiplayer.ini": [
  48032,
  "449a422dbf8b9d41f40bcad5f17d92c7f2978369"
 ],
 "config/defaultweaponsfx.ini": [
  16,
  "920a43cc4ee4acf0bec823daea144a42488c9bfa"
 ],
 "config/srai_multiplayer.ini": [
  4176,
  "3debfc8b7ee2fb1d14ea8c80a123ffa7e75e6060"
 ],
 "config/srai_tuning.ini": [
  14000,
  "bd68adb1e8e673eb7c0e8f88229729d09db27436"
 ],
 "config/sraidefinition.ini": [
  1168,
  "443983a4154f847ae168d57c425fe59dfd20c031"
 ],
 "config/srcompat.ini": [
  55744,
  "bc58400d1fcbc9d94f403b7546cdc0c3c546b81b"
 ],
 "config/srdatastore.ini": [
  218976,
  "1ea8c8056663184f02a4d07ed07d8a9410929285"
 ],
 "config/srdifficulty.ini": [
  1840,
  "0d2d0cb5c658888b172bd9060a7804eb0f23e4cf"
 ],
 "config/sreditor.ini": [
  56864,
  "c99ba5f31c76b6234d73abeb583791537b72006d"
 ],
 "config/sreditorkeybindings.ini": [
  5216,
  "6c4710e3d97dfbc8d746399d31b4d7c30142b68f"
 ],
 "config/sreditorusersettings.ini": [
  7392,
  "4f9565f17bdc9f111604c516e906b926634fc5a7"
 ],
 "config/srengine.ini": [
  85264,
  "b10b55ee2f47fe8a101d3d74e7c5f0b26b365016"
 ],
 "config/srgame.ini": [
  622672,
  "a959ed2fcaaa4df5e60e470082cfa4d7db2d7ab3"
 ],
 "config/srinput.ini": [
  98928,
  "250781d03218d27692cd4f4f79e2904274a450b2"
 ],
 "config/srlightmass.ini": [
  6304,
  "8e33f1454f43426c4f47f54344aecbadb777a9af"
 ],
 "config/srpawn.ini": [
  44992,
  "4052fdf4d8e31074539ae7f95481351bfbc99fbc"
 ],
 "config/srpawn_coop.ini": [
  96,
  "9511478151088ea40f34f69dc0d30e34bfdffd93"
 ],
 "config/srpawneasy.ini": [
  1616,
  "dde33a613eb057cbce200bae25610ab10cb80ea1"
 ],
 "config/srpawneasy_coop.ini": [
  96,
  "d2ab8571b752e85c3abafa20968facaab99b8ce8"
 ],
 "config/srpawnhard.ini": [
  1264,
  "b0d970f42a23608f0d87eb1e71b06bcd40338774"
 ],
 "config/srpawnhard_coop.ini": [
  96,
  "cc021a1ec16b00b526c81c62188ce501ebf794dd"
 ],
 "config/srpawninsane.ini": [
  1312,
  "88e54a78f21d9b8ec7bb5c9eb666bcab99f59fcf"
 ],
 "config/srpawninsane_coop.ini": [
  112,
  "b5080c459954d5857d2663c233a400a39c850e9b"
 ],
 "config/srui.ini": [
  12560,
  "dd1ba4d736ce9046368a41ecd9d1342689537682"
 ],
 "config/srui_coopfrontend.ini": [
  208,
  "36d4068a2a812350c289c3a55fec2ecb1be353ff"
 ],
 "config/srui_coopfrontend_dlc1.ini": [
  80,
  "45d2150c87ae14b265bd77c39ec3e9cf67ff202d"
 ],
 "config/srui_frontend_challenges.ini": [
  80,
  "225d9a47d3795754c09bcb7e88f7a32b8a7ddbba"
 ],
 "config/srui_frontend_controls_pc.ini": [
  80,
  "082310dcca8e1752803406a9cad5c76c32d2c613"
 ],
 "config/srui_frontend_controls_ps3.ini": [
  80,
  "cfabb0b4854c462973ee0fbc423176c6473c4d83"
 ],
 "config/srui_frontend_controls_xbox.ini": [
  80,
  "cfabb0b4854c462973ee0fbc423176c6473c4d83"
 ],
 "config/srui_frontend_coop.ini": [
  288,
  "b0eba923bc643af3d979953716a4dc664b70fb8d"
 ],
 "config/srui_frontend_credits.ini": [
  64,
  "39eeab14982d3751078e38e0f93def0a9c56a221"
 ],
 "config/srui_frontend_intelcollectibles.ini": [
  64,
  "29659773293f8483c5680fb6062d318db4d17514"
 ],
 "config/srui_frontend_leaderboards.ini": [
  64,
  "51d33a7add8ae75ace0a1b0522002894fd3c8149"
 ],
 "config/srui_frontend_options.ini": [
  80,
  "4b382dee84eafd5a3ed6f2321a1459721ea5d9ed"
 ],
 "config/srui_frontend_saveslot.ini": [
  80,
  "a67ac51c1e6520932ea38bc34d0b117e07aafb0a"
 ],
 "config/srui_frontend_sp.ini": [
  80,
  "6a5220a0d68a784aa56bd8ae095aef75f7e6180c"
 ],
 "config/srui_frontend_systemlink.ini": [
  64,
  "e92fd9a67bb2ed9c356b82c09cfba0b814edb8c6"
 ],
 "config/srui_hud_sp_coop.ini": [
  80,
  "3ca196ad6d3af230fed9871fc99089de50f7c917"
 ],
 "config/srui_mp_hud.ini": [
  288,
  "b145b08e68ec3b64019c2dbd16ffa52bd8e6ae72"
 ],
 "config/srui_mpfrontend.ini": [
  560,
  "4148434e4d559aedcf2a8914515302960fd70665"
 ],
 "config/srui_mpfrontend_characters.ini": [
  80,
  "fe647006d5bc267c3e331dce544e383b98750532"
 ],
 "config/srui_mpfrontend_lobby.ini": [
  560,
  "d7bd4a098500bff72c8a79c6078fb7695c050042"
 ],
 "config/srui_mpfrontend_matchsettings.ini": [
  80,
  "b3ba1a513793811a4a87b19f0ab8ed50d266052d"
 ],
 "config/srweapon.ini": [
  119680,
  "ed5c486e2c82f25cdb548ec5c8f6ee625697e6bb"
 ],
 "config/srweapon_coop.ini": [
  96,
  "c21b7dee80ecd2835b4881322c81986126764be1"
 ],
 "config/srweaponeasy.ini": [
  3280,
  "87c30d065f1687a6d1993ef197b6325103cbc331"
 ],
 "config/srweaponeasy_coop.ini": [
  112,
  "38b4c4aa51de47aceb78f651928f44b792a9056a"
 ],
 "config/srweaponhard.ini": [
  1936,
  "b39a340a76ffead74ba94e55b2ea7e6d10ca6d04"
 ],
 "config/srweaponhard_coop.ini": [
  112,
  "010b8908c61766e1bcb3ee0ce58a5175e95d5bce"
 ],
 "config/srweaponinsane.ini": [
  3632,
  "5d90b3528e6f757f0ee40757e867c5461f34b5df"
 ],
 "config/srweaponinsane_coop.ini": [
  112,
  "ab1572e60ab93838796705299c7e4a4a558078c1"
 ],
 "config/srweaponmod.ini": [
  12624,
  "288286152e086aa304eac20af2ce4cf2a623a282"
 ],
 "config/srweaponmodmultiplayer.ini": [
  528,
  "a8d8a3d21c1362ff43ad50782199daacbf667d61"
 ],
 "config/srweaponmultiplayer.ini": [
  29360,
  "742a6f39fd1a9d6a501e7c8fe1973047b5d2c9d9"
 ],
 "config/wranglecontent.ini": [
  960,
  "66e4f12015fb1d2fe2223e04f289f286b745382a"
 ],
 "localization/int/srgame.int": [
  424714,
  "ac182bd693a11fc935bcc5141b4965120868db1e"
 ]
}
def original(rel):
    size,digest=ORIGINALS[rel.lower()]
    for directory in [GAME/'SRGame', *(d/'Before' for d in sorted(VAULT.glob('Session-*')))]:
        p=directory/rel
        if p.resolve()!=p or not p.is_file() or p.stat().st_size!=size:
            continue
        with p.open('rb') as f:
            if hashlib.file_digest(f,'sha1').hexdigest()==digest:
                return p
    raise ValueError('Missing original '+rel+'. Restore your clean game files before combining these settings.')
