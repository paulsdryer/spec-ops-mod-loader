using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace LineLoader
{
    // Intake never invokes any installer from a mod or extracts archive paths.
    // Every output is a new file with a path derived from a supported layout.
    public static class Intake
    {
        const int MiB = 1024 * 1024, MaxEntries = 16384;
        const long MaxTotal = 64L * 1024 * MiB, MaxItem = 2147483647L;
        const string Dlc = "DLC/PCConsole/DLC1/";
        internal const string StandardWeapons="Weapons and sounds";
        internal const string TurretWeapons="Weapons and sounds + turret fire rate";
        internal const string StandardSettings="Standard settings";
        static readonly System.Text.RegularExpressions.Regex FpsName=new System.Text.RegularExpressions.Regex(
            @"^SRGame V([1-9][0-9]{0,2}) FOV([1-9][0-9]?|1[0-7][0-9])\.upk\z",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase|System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        internal static bool FpsOption(string variant){
            return variant!=null&&System.Text.RegularExpressions.Regex.IsMatch(variant,
                @"^First person V[1-9][0-9]{0,2} \(FOV (?:[1-9][0-9]?|1[0-7][0-9])\)\z");
        }
        internal const string CampaignAll="All chapters + Russian voices";
        internal const string CampaignVoices="Russian voices for the 33rd (all chapters)";
        static bool Chapter(string name){
            return !String.IsNullOrEmpty(name)&&name.Length<=100&&
                System.Text.RegularExpressions.Regex.IsMatch(name,@"^\((?:Ch (?:[1-9]|1[0-5])|Epilogue)\) .+",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase|System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        }
        internal static bool CampaignOption(string variant){
            return variant==CampaignAll||variant==CampaignVoices||Chapter(variant);
        }
        static bool CampaignVoice(string leaf){
            return leaf.StartsWith("AIFeedback_Enemy",StringComparison.OrdinalIgnoreCase)&&
                leaf.EndsWith("_SF_LOC_INT.upk",StringComparison.OrdinalIgnoreCase);
        }
        internal static string[] VariantPaths(string[] paths,string variant){
            if(paths==null||!CampaignOption(variant)||variant==CampaignAll)return paths;
            return paths.Where(p=>CampaignVoice(Path.GetFileName(p)) ? variant==CampaignVoices :
                p.StartsWith(Dlc+variant+"/",StringComparison.OrdinalIgnoreCase)).ToArray();
        }
        internal static bool Difficulty(string v){return v==StandardSettings||v=="FUBAR difficulty"||v=="Survival difficulty";}
        static readonly string[] IniFiles={
            "Engine/Config/BaseLightmass.ini","Config/SRLightmass.ini",
            "Engine/Config/BaseEngine.ini","Engine/Config/BaseGame.ini","Engine/Config/BaseInput.ini","Engine/Config/BaseUI.ini",
            "Config/DefaultEngine.ini","Config/DefaultGame.ini","Config/DefaultInput.ini","Config/DefaultUI.ini","Config/DefaultDataStore.ini",
            "Config/DefaultDifficulty.ini","Config/DefaultPawn.ini","Config/DefaultPawnHard.ini","Config/DefaultPawnInsane.ini",
            "Config/DefaultPawnEasy.ini","Config/DefaultAI_Tuning.ini","Config/DefaultAIDefinition.ini",
            "Config/DefaultWeaponSFX.ini","Config/DefaultWeaponGFX.ini","Config/DefaultWeaponMod.ini",
            "Config/DefaultWeaponHard.ini","Config/DefaultWeaponInsane.ini","Config/DefaultWeaponEasy.ini",
            "Config/DefaultCompat.ini","Config/BranchEngine.ini"};
        internal static readonly string[] Synced={"DataStore","Pawn","PawnHard","PawnInsane","Weapon","WeaponEasy","WeaponHard","WeaponInsane"};
        static readonly HashSet<string> DefaultConfig=new HashSet<string>(Synced.Select(n=>"Config/Default"+n+".ini"),StringComparer.OrdinalIgnoreCase);
        internal static bool SyncDefault(string rel){return DefaultConfig.Contains(rel);}
        static readonly HashSet<string> RuntimeConfig=new HashSet<string>(Synced.Concat(new[]{"Engine","AI_Tuning","Difficulty","Compat","PawnEasy"}).SelectMany(n=>new[]{"Config/SR"+n+".ini","Generated/Config/SR"+n+".ini"}),StringComparer.Ordinal);
        internal static bool Runtime(string rel){return RuntimeConfig.Contains(rel);}
        internal static bool Settings(string rel){return Runtime(rel)||IniFiles.Contains(rel,StringComparer.Ordinal);}
        internal static bool WeaponConfig(string rel) {
            return rel=="Config/DefaultWeapon.ini"||rel=="Config/SRWeapon.ini"||rel=="Generated/Config/SRWeapon.ini";
        }
        internal static bool Translation(string rel){
            if(!rel.StartsWith("Localization/INT/",StringComparison.Ordinal)&&!rel.StartsWith(Dlc+"Localization/INT/",StringComparison.Ordinal))return false;
            string leaf=Path.GetFileName(rel);
            return !CI.Equals(rel,"Localization/INT/SRGame.int") && (rel=="Localization/INT/"+leaf||rel==Dlc+"Localization/INT/"+leaf)
                && leaf.EndsWith(".int",StringComparison.OrdinalIgnoreCase) && leaf.Length>4 && leaf.Length<=100
                && leaf.All(c=>Char.IsLetterOrDigit(c)||c=='.'||c=='_'||c=='-')&&!leaf.Contains("..");
        }
        const string External = " Extract a trusted archive outside the game first, then choose the extracted mod folder.";
        static readonly StringComparer CI = StringComparer.OrdinalIgnoreCase;
        // Clean DLC1 files bundled with full texture archives. Exclude only exact
        // retail copies. Check the listing first, then SHA-256 during extraction.
        const string RetailDlcList=@"DLC/PCConsole/DLC1/COOP-Garage_01_K_LOC_RUS.upk	702192	D6DF4234	ae4324fa85118577e4cfb4306427402c5bf4690600db7cd8c66450921dcb3701
DLC/PCConsole/DLC1/COOP-Garage_01_sfx.upk	1204035	A80C8C5D	57d60437505185af5aae53d3c1fb26820a61d4bb24c2a27166a6caf3f870755c
DLC/PCConsole/DLC1/COOP-Garage_02_K.upk	4450895	BF5E1341	5c2c21da7609bec62907cd692fdcb51532e1073e2fa1e3cc5dfd167d56a377a3
DLC/PCConsole/DLC1/COOP-Garage_03_K.upk	3867802	5CEDADBC	70a8a71bacc9e2ebf714cf1e6eb1a8bb4d9756a86dddb2b744d42443087fda2c
DLC/PCConsole/DLC1/COOP-Garage_04_K.upk	5051615	CCC5126C	8fff7b1a857f5d42553364419537d6bb25ffb19ae06cb061ab31b30ea6256114
DLC/PCConsole/DLC1/COOP-Garage_05_K.upk	5582476	C449E9CB	c05cb268b785691e251371a037e80bf875bb45630839714a67db5b9a6e3a4103
DLC/PCConsole/DLC1/COOP-Garage_Light.upk	54765	B342173E	bf3a47e06fec4288de0c9194ff685cea33527d303618bb10fdce3b3b54cb9e8c
DLC/PCConsole/DLC1/COOP-Garage_PPFX.upk	155518	C267BD73	0dee9bb76f5cbea5f516ce7086d7790e64437434bb6fdda6f7d3bffde30d4e33
DLC/PCConsole/DLC1/COOP-GorgeTop_01_Terrain.upk	475933	661526D2	69551c49f59aa1cbbd1f0e3b91eda2f69f6b182e395941e7164801646590afc7
DLC/PCConsole/DLC1/COOP-GorgeTop_Audio.upk	3738219	5A70B7FE	5ac3a8d3c1ce3a760085135c3686f6b3ca173df22a2cd971950236d0e29ef939
DLC/PCConsole/DLC1/COOP-GorgeTop_Coll.upk	548586	2971745F	5a79a03c295f30772d8e59bf5ca90b27b44c47e59913e94294feb44aa603e0e8
DLC/PCConsole/DLC1/COOP-GorgeTop_P.upk	3019384	4CB5B73E	c4b9cdfb57e99fb200df066131a5bb69ece93df3b883ca8e59262106805d732d
DLC/PCConsole/DLC1/COOP-GorgeTop_PPFX.upk	144191	5C2CCCD3	9a09de46339a245177d5dc2722f8e9c23ca6de4313b483a1d4c4aa8e61ef5597
DLC/PCConsole/DLC1/COOP-GorgeTop_World.upk	130477	BC4DD5E1	59f94e24d857b56a0794773f2cf7d046390c17aecbd077403be14dc4b344509a
DLC/PCConsole/DLC1/COOP-Refugees_01COLL.upk	443251	E1A4A4FF	6e7d1000560a95c1a893e7d42cf32f22a93e0792d5639b3b8a0b3a0d043b3afc
DLC/PCConsole/DLC1/COOP-Refugees_01_K_LOC_RUS.upk	1251554	2923BFAB	832ae709e62e2acec8c547ceb57907d8cf47e7bb42b368ea992a1e6e03097376
DLC/PCConsole/DLC1/COOP-Refugees_01_sfx.upk	4129055	4DFF40BD	ac8a313ec568d3d24a2c9561909ebf0aff1b9d14b532fba41145ecf7b0e77e5c
DLC/PCConsole/DLC1/COOP-Refugees_01_sfx_LOC_RUS.upk	702211	4E968CDF	3cd29a3b980227c38054e2dee2d034721e8096ff2393be5753a4a5b0bd96c32a
DLC/PCConsole/DLC1/COOP-Refugees_02_K.upk	2620748	82560F07	c4506c0db39c7d079cc095ebe396aac52b6d95466120377514c7ed76ac10f58b
DLC/PCConsole/DLC1/COOP-Refugees_03_K.upk	2040920	F7B566B9	ee268cc019d9216370885961fe8024afc3c6c75728660021598048e7420e85b2
DLC/PCConsole/DLC1/COOP-Refugees_04_K.upk	2762677	33461D55	2049b12e31a61b753b606b15f100cd9b9a92b6f0fb4a01ceeca1f56355b348a7
DLC/PCConsole/DLC1/COOP-Refugees_05_K.upk	2762559	F41FE333	dd7adefb36d4eeb24ee941b5f57a8fd6fb0a5b76d6712283cc53920c3791db3d
DLC/PCConsole/DLC1/COOP-Refugees_BD.upk	776331	E66FF950	552279975ea79815c2b15838900da01f4ed61870f258940dab834effff487567
DLC/PCConsole/DLC1/COOP-Refugees_Lighting.upk	162340	8FF48FEF	509261530da47c1eee0cc08c043c056f53f81379843cdff38c7ee07ac4a298f2
DLC/PCConsole/DLC1/COOP-Refugees_P.upk	2433649	67625F67	ae1433d832bf0ca42bee326d65e96eba883a15ddb2d5bf18d11efe990362d637
DLC/PCConsole/DLC1/COOP-Refugees_PPFX.upk	16254	354E39A9	abd8b831b352200d92c9e44a4583e4bd127781ee3f8142d618bd6724bdc0aeea
DLC/PCConsole/DLC1/COOP-SGY_01_K_LOC_RUS.upk	702140	A6F596ED	4fd64b62d484427713919cf937f7e2ffc377bf68d9f88da0ab27f46353378780
DLC/PCConsole/DLC1/COOP-SGY_02_K.upk	4204911	9160AA46	e038b260ce37cff65f25c6c09ec9d1c495ea5229b488c6809755ad5f870ce36f
DLC/PCConsole/DLC1/COOP-SGY_03_K.upk	3354897	7003819F	ad5b7e322c35a5113793f6c379771293ce643ac70b97c85f3c3b05634b5fe2c7
DLC/PCConsole/DLC1/COOP-SGY_04_K.upk	4076002	2FA7DD87	ae482b6205ff60965a824082e88e94485ca9ee875ae7bf2860a2cee39b13d04f
DLC/PCConsole/DLC1/COOP-SGY_05_K.upk	4098063	B9FDF371	03c2689643c7248011af6b29aae621868fac4276dd7b1911e23b814af7d958c0
DLC/PCConsole/DLC1/COOP-SGY_audio.upk	4453856	2B2E18D1	3af4171a4c50c55ca867dee37b9e9cd7918b3f353e48e8f2c53066e175e18475
DLC/PCConsole/DLC1/COOP-SGY_P.upk	2876956	A8354561	6ec72f3d5889dfde739626c8c9a3975f2f68f621344e9f180b8019d4fc9eeaf8
DLC/PCConsole/DLC1/COOP-SGY_SandS.upk	140544	11B14BE7	2e012830e3d9569ad3d88c92548b43ec4a23e4be5d80236c8b0e4f42e3f02e1e
DLC/PCConsole/DLC1/COOP-SGY_shadows.upk	1076	A2CD6554	e1b352e59417bae73f6244384f2a308ee0ffb4d54f5840a5325f0da9a1c04e97
DLC/PCConsole/DLC1/COOP-SGY_terrain.upk	768425	FC6CD5C3	9ee4373f8b72af5902dab77f744ff3d1a03ea6958217ef3ada2e78b36535d785
DLC/PCConsole/DLC1/DLC__SRGame.ini	9520	04F1AF07	8d398a568b5e832f9c2d1267638da2e278a2785289914c58bb5f990f2954b33e
DLC/PCConsole/DLC1/DLC__SRPawnEasy.ini	0	00000000	e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855
DLC/PCConsole/DLC1/DLC__SRPawnEasy_Coop.ini	64	EF3BA6DA	8c899615aa200a504b51a86d55ea6f297effb66f221b13a8ad144f02ba6e7873
DLC/PCConsole/DLC1/DLC__SRPawnHard_Coop.ini	64	449F41B2	b375adbb7c8b1e0a70abeac4ca9798eca0bcea5e4bff8c703e7fd3964151966a
DLC/PCConsole/DLC1/DLC__SRPawnInsane_Coop.ini	64	2EEE5728	7df893552d03b7705c9d32f5735181be2c503bb58846678cf9b3cea5550721d9
DLC/PCConsole/DLC1/DLC__SRPawn_Coop.ini	304	9D72B04D	22bb949918ea5963af6cd809b8c7c9ed5cf8f80434d44fd9c3073e8bfa509aad
DLC/PCConsole/DLC1/DLC__SRWeaponEasy_Coop.ini	64	823EC81F	a4913e04c13ef801322b88bc8f8f333896f68aff34730dddf2ec3dec822cca1c
DLC/PCConsole/DLC1/DLC__SRWeaponHard_Coop.ini	64	35227C08	ddb8268d0185c29aba45bbbb604f8668bc0d7e1bed126fcdc95444428190265c
DLC/PCConsole/DLC1/DLC__SRWeaponInsane_Coop.ini	80	2337C6AA	7bb2692ef79bb2768490533fc79ed1a3a80ba623828bd9bdf4f788481557d608
DLC/PCConsole/DLC1/DLC__SRWeapon_Coop.ini	64	D7569087	b995188c1cd0f085018f64047618279ec456f502b8bcf9ab151f878408be0cd2
DLC/PCConsole/DLC1/GlobalPersistentCookerData.upk	28797846	34BC2597	301784ab8096640f299d4cae2aa395448c796ee90c13ac6d81affeaec5bdb516
DLC/PCConsole/DLC1/GlobalShaderCache-PC-D3D-SM3.bin	363997	509C5283	de5a68ac34d623cfd9f1031b3356e5313d99bd7b341f63e9f403c4b39269ccff
DLC/PCConsole/DLC1/GuidCache_DLC1.upk	45553	D152048D	5ed9f7fb07654e5dd00eab7761e7e60ca540aaeb556d936f643918b040632b68
DLC/PCConsole/DLC1/Lighting_DLC1.tfc	31905872	57642541	02d91e6b7ae2c7454b8df94603477cb29d3744e6b565602053d8cff15ba335c2
DLC/PCConsole/DLC1/LobbyCoop_DLC1.upk	3047396	BA0B7560	f127f5c5bf79af7502d882ee03da234fbc34972660d11fb5fc73ea2ddb9086c2
DLC/PCConsole/DLC1/Localization/DEU/DLC__OnlineSubsystemPSN.deu	846	44BEEF14	f1761a25a6f607e8055663f2bca194f1a0f337413452e17b3390fc1e51727c14
DLC/PCConsole/DLC1/Localization/DEU/DLC__SRGame.deu	14224	89F115ED	6e4b1bf6382cd75a0c094a1cc0254962cc1604324b27c505900a052c1050e592
DLC/PCConsole/DLC1/Localization/ESN/DLC__OnlineSubsystemPSN.esn	862	867E24CE	0e6e236832b0315c96f4f76cbb87f4a51b5ac222e917c7278ebb170cf3d0b564
DLC/PCConsole/DLC1/Localization/ESN/DLC__SRGame.esn	14296	49C211E1	0c5790ae482404d812ba4ad5f5c30a4d9c8307c5a56c8e4218d5d0938b834098
DLC/PCConsole/DLC1/Localization/FRA/DLC__OnlineSubsystemPSN.fra	846	C1F82F6B	4a4740202cd6a369f7b7eb009881af334acd4763fc31ff4b2233110481ef0377
DLC/PCConsole/DLC1/Localization/FRA/DLC__SRGame.fra	14214	785AF72F	16ec3dda03c9b7fa91035936b85289c7568b49ccf5b0e8328231b00d140bdba1
DLC/PCConsole/DLC1/Localization/INT/DLC__OnlineSubsystemPSN.int	862	C612DB60	668880fa08073d647f55b7898800a216c000b96bc4a7eebfd455caf07eb42702
DLC/PCConsole/DLC1/Localization/INT/DLC__SRGame.int	13590	CDC379C4	e8a445fb2a44ce954c7b4eb5a49befdf52c3a3151cc7ca50c03ba69a13269a45
DLC/PCConsole/DLC1/Localization/ITA/DLC__OnlineSubsystemPSN.ita	862	761A306D	6ffbbf27278eeacd5a10d305c089de437eaa42562261344a2873c651f8cfd1c8
DLC/PCConsole/DLC1/Localization/ITA/DLC__SRGame.ita	14620	E9FCCD52	ee9a6cddda462a72e0e582ac8d37447687a7a283b7f0719effb9cca543068c9e
DLC/PCConsole/DLC1/Localization/JPN/DLC__OnlineSubsystemPSN.jpn	854	E0BA189C	00ed3c9dd9b9dc3b51357d18a736c4424a9a0476342118859750304bda8a86cb
DLC/PCConsole/DLC1/Localization/JPN/DLC__SRGame.jpn	10806	12FBBAF3	2a38030e28ccfaca2a361ef2a100ab4a6525537deaaa6f618b82e604fe8cc59d
DLC/PCConsole/DLC1/Localization/KOR/DLC__OnlineSubsystemPSN.kor	766	A3D83B35	4750878c7172e8415891d52276199b50e6628bf0e7bb948bab3f80a984410368
DLC/PCConsole/DLC1/Localization/KOR/DLC__SRGame.kor	11750	3E2F5910	f13d6444a3b8314fb7e2bfbdcc412c148a189a76a4d132796c106efd5fb78d97
DLC/PCConsole/DLC1/Localization/RUS/DLC__OnlineSubsystemPSN.rus	890	BEF5D550	3e94dcec0db9d6cb02efc27113bd428c2ff0e72fd649b97978c4a17c23fafb91
DLC/PCConsole/DLC1/Localization/RUS/DLC__SRGame.rus	13754	DD6AF44C	60798c2a9f1fb724f47f51b404527301b76ebb334859d62640ff5ee1e5173b5a
DLC/PCConsole/DLC1/RefShaderCache-PC-D3D-SM3.upk	64653679	881340AD	0332c11066d688692a0aa3a367aaddd92e3f87726a0985750a56200dc3ac980c
DLC/PCConsole/DLC1/Textures_DLC1.tfc	21042480	092AD8F9	e3673f11b8475ec525bfa9a011370bd9de34364ae2f8684988dcd699f20cbc0f
DLC/PCConsole/DLC1/UI_CoopFrontEnd_DLC1_SF.upk	35089	E2F62163	38afcf1eceb4ef94f8bbf886acb4e5b53aa5aca11677f3a8a8c22455cd4f8383
DLC/PCConsole/DLC1/UI_FRONTEND_COOP_SF.upk	798995	1C50AA24	5e5ce80508ce96f37286086b59af92f4f90098a67086181e4b13deb440298119
DLC/PCConsole/DLC1/UI_HUD_SP_COOP_DLC_SF.upk	29949	AFB031C9	ea0a9681e64e4c71c33ac49269d3b16e3f00c16f1885f7ff9432c7635b25a964";
        static readonly Dictionary<string,string[]> RetailDlc=RetailDlcList.Replace("\r","").Split('\n')
            .Select(line=>line.Split('\t')).ToDictionary(row=>row[0],CI);
        static string Hex(byte[] bytes){return BitConverter.ToString(bytes).Replace("-","");}
        static readonly Dictionary<string, string> Names = Catalog();
        static readonly uint[] Crc = CrcTable();
        static readonly UTF8Encoding Utf = new UTF8Encoding(false, true);
        static readonly HashSet<string> Notes = new HashSet<string>(
            ".txt .md .nfo .rtf .pdf .sha256 .sha1 .md5 .png .jpg .jpeg .gif .webp .bmp .mp4 .webm".Split(' '), CI);
        static readonly HashSet<string> Kit = new HashSet<string>(
            new []{"Check.cmd", "Install.cmd", "Restore.cmd", "Squad installer.exe"}, CI);

        public static Dictionary<string, string> Index(string path)
        {
            return Index(path, null);
        }

        public static string[] Variants(string path)
        {
            bool ignored;
            return Variants(path,out ignored);
        }
        sealed class Preview : List<string> {
            internal bool WeaponSet,Full;
            internal string[] Paths;
            internal readonly Dictionary<string,string[]> ByVariant=new Dictionary<string,string[]>(CI);
            internal void Record(string name,IEnumerable<Entry> files){
                ByVariant.Add(name,files.Where(e=>e.Target!=null).Select(e=>e.Target).Distinct(CI).ToArray());
            }
        }
        internal static string[] Variants(string path,out bool weaponSet)
        {
            bool full;return Variants(path,out weaponSet,out full);
        }
        internal static string[] Variants(string path,out bool weaponSet,out bool full)
        {
            string[] ignored;return Variants(path,out weaponSet,out full,out ignored);
        }
        internal static string[] Variants(string path,out bool weaponSet,out bool full,out string[] paths)
        {
            Dictionary<string,string[]> ignored;
            return Variants(path,out weaponSet,out full,out paths,out ignored);
        }
        internal static string[] Variants(string path,out bool weaponSet,out bool full,out string[] paths,
                                          out Dictionary<string,string[]> variantTargets)
        {
            var choices = new Preview();
            Read(path, null, null, null, null, choices);
            weaponSet=choices.WeaponSet;
            full=choices.Full;
            paths=choices.Paths;
            variantTargets=choices.ByVariant;
            return choices.ToArray();
        }
        static bool GameInfo(string leaf){
            return leaf.StartsWith("YGAMEINFO_",StringComparison.OrdinalIgnoreCase)&&leaf.EndsWith("_CONTENT_SF.upk",StringComparison.OrdinalIgnoreCase);
        }
        internal static bool WeaponSet(IEnumerable<string> paths){
            var targets=new HashSet<string>(paths,CI);
            if(TextureOverhaul(targets))return false;
            var leaves=new HashSet<string>(targets.Select(p=>Path.GetFileName(p)),CI);
            if(!leaves.Contains("SRGame.upk"))return false;
            if(leaves.Contains("Startup_INT.upk")||targets.Contains("Localization/INT/SRGame.int"))return true;
            return leaves.Count(GameInfo)>=2 ||
                (leaves.Contains("SRMPFrontend.upk")&&leaves.Contains("Lobby.upk")&&leaves.Any(GameInfo));
        }

        public static Dictionary<string, string> Index(string path, string variant)
        {
            return Read(path, null, null, null, variant, null);
        }
        internal static Dictionary<string,string> Inspect(string path,string variant,out long bytes){
            long total=0;
            var result=Read(path,null,null,null,variant,null,n=>total=n);
            bytes=total;return result;
        }

        public static void Extract(string path, Dictionary<string, string> index, string buildRoot, Action<string> status)
        {
            Extract(path, index, buildRoot, status, null);
        }

        public static void Extract(string path, Dictionary<string, string> index, string buildRoot, Action<string> status, string variant)
        {
            Extract(path,index,buildRoot,status,variant,null);
        }
        internal static void Extract(string path, Dictionary<string, string> index, string buildRoot, Action<string> status, string variant, Dictionary<string,string> reviewed)
        {
            Check(index != null && index.Count > 0, "Choose at least one package to stage.");
            Check(!String.IsNullOrWhiteSpace(buildRoot), "No staging folder was provided.");
            Read(path, new Dictionary<string,string>(index, CI), Path.GetFullPath(buildRoot), status, variant, null,null,reviewed);
        }

        static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidDataException(message);
        }

        class Entry
        {
            internal string Name, Target, Source, Output, Group, Companion;
            internal bool Campaign;
            internal long Size, Offset, Packed;
            internal bool Deflated,Turret;
            internal string DifficultyOption,Fps;
            internal uint? Checksum;
            internal string RetailHash;
        }

        class Manifest
        {
            internal List<Entry> Files = new List<Entry>();
            internal string FolderName;
            internal bool MpRegular;
            internal Dictionary<string,string> Map = new Dictionary<string,string>(CI);
            HashSet<string> seen = new HashSet<string>(CI);
            long total;
            internal Entry Add(string raw, bool dir, long size, long packed, uint? crc=null, Stream source=null)
            {
                string name = raw.Replace('\\','/');
                if (dir && name.EndsWith("/",StringComparison.Ordinal)) name = name.Substring(0,name.Length-1);
                string[] parts = name.Split('/');
                Check(name.Length <= 1024 && parts.Length <= 24, "Mod paths are too long or too deeply nested.");
                foreach (var part in parts) Segment(part);
                Check(seen.Count < MaxEntries, "The mod contains more than 16,384 entries.");
                Check(seen.Add(name), "Duplicate mod entry " + name);
                string suffix=Path.GetExtension(name).ToLowerInvariant();
                long limit=suffix==".bik"||suffix==".tfc"?4294967295L:suffix==".upk"?MaxItem:512L*MiB;
                Check(size >= 0 && size <= limit && (!dir || size == 0),
                      "Unsupported file size for " + name + ". This exceeds the safe limit for its format.");
                total += size;
                Check(total <= MaxTotal && (packed < 0 || size <= Math.Max(1,packed)*250L),
                      "The archive exceeds 64 GiB unpacked or the 250:1 compression ratio limit.");
                if (dir) return null;
                var e = new Entry{Name=raw, Size=size, Packed=packed, Group=parts.Length>1 ? parts[0] : ""};
                Files.Add(e);
                // This mode is used only for the known regular MP Guns archive.
                if(MpRegular && !(parts.Length==2&&(CI.Equals(parts[0],"CookedPCConsole Files (Regular Version)")||
                    CI.Equals(parts[0],"Config (Steam Folder) Files"))))return e;
                string leaf = parts[parts.Length-1], ext = Path.GetExtension(leaf);
                // File managers add these even to otherwise plain settings folders.
                // Keep the validated entry in stream order, but never give it a destination.
                if(Metadata(leaf))return e;
                if(CI.Equals(ext,".TFCMapping")||CI.Equals(leaf,"GameProfile.IdRemappings.xml")||
                    CI.Equals(leaf,"GameProfile.xml")||CI.Equals(leaf,"PackageExtensions.xml")||CI.Equals(leaf,"ObjectDescriptors.xml")||
                    CI.Equals(leaf,"ObjectDescriptors.descriptor"))
                    throw new InvalidDataException("Texture mapping detected: "+leaf);
                foreach(var folder in parts.Take(parts.Length-1)){
                    string dirName=folder.Trim().ToLowerInvariant();
                    if(dirName=="uninstall"||dirName.StartsWith("uninstall ")||dirName.StartsWith("uninstall_")||
                        dirName.StartsWith("uninstall-")||dirName=="backup"||dirName=="backups"||
                        dirName=="original files"||dirName=="vanilla files"||dirName=="restore")return e;
                }
                bool documents=parts.Any(p=>p.IndexOf("My Games",StringComparison.OrdinalIgnoreCase)>=0||CI.Equals(p,"Documents")||CI.Equals(p,"Generated"));
                string parent=parts.Length<2?"":parts[parts.Length-2];
                int dlcPos=("/"+name).LastIndexOf("/"+Dlc,StringComparison.OrdinalIgnoreCase);
                if(dlcPos>=0){
                    string[] row;
                    if(RetailDlc.TryGetValue(name.Substring(dlcPos),out row)&&size.ToString(CultureInfo.InvariantCulture)==row[1]){
                        bool same=crc.HasValue&&CI.Equals(crc.Value.ToString("X8"),row[2]);
                        if(source!=null)using(var sha=SHA256.Create())same=CI.Equals(Hex(sha.ComputeHash(source)),row[3]);
                        if(same){e.RetailHash=row[3];return e;}
                    }
                    Check(!CI.Equals(ext,".ini")||!leaf.StartsWith("DLC__",StringComparison.OrdinalIgnoreCase),
                          "Unrecognized or modified DLC1 settings file: "+name);
                }
                if(CI.Equals(ext,".bik") || (CI.Equals(parent,"Movies")&&CI.Equals(ext,".txt")&&leaf.StartsWith("Loading",StringComparison.OrdinalIgnoreCase))){
                    Check(Media("Movies/"+leaf)&&size>0,"Unsupported movie or tip file: "+leaf);
                    e.Target="Movies/"+leaf;return e;
                }
                if(CI.Equals(parent,"PC")&&parts.Length>=3&&CI.Equals(parts[parts.Length-3],"Splash")&&CI.Equals(leaf,"Splash.bmp")){
                    e.Target="Splash/PC/Splash.bmp";return e;
                }
                if(CI.Equals(leaf,"PCConsoleTOC.txt")&&CI.Equals(parent,"SRGame")){
                    e.Target="PCConsoleTOC.txt";return e;
                }
                if(CI.Equals(ext,".tfc")){
                    if(!CI.Equals(parent,"CookedPCConsole"))throw new InvalidDataException("Texture mapping detected: "+leaf);
                    e.Target="CookedPCConsole/"+leaf;
                    Check(Texture(e.Target),"Unsupported texture cache name: "+leaf);return e;
                }
                if(CI.Equals(ext,".ini")&&!CI.Equals(leaf,"SRWeapon.ini")){
                    string runtime=RuntimeConfig.FirstOrDefault(k=>k.StartsWith("Generated/")==documents&&CI.Equals(Path.GetFileName(k),leaf));
                    if(runtime!=null){
                        Check(size>=16&&size<4*MiB,"Invalid runtime configuration size.");
                        e.Target=runtime;return e;
                    }
                }
                if(CI.Equals(ext,".ini")&&!documents){
                    string cfg=IniFiles.FirstOrDefault(k=>CI.Equals(Path.GetFileName(k),leaf));
                    if(cfg!=null){
                        Check(size>=16&&size<4*MiB,"Invalid game configuration size.");
                        e.Target=cfg;
                        e.DifficultyOption=parts.Select(p=>CI.Equals(p,"FUBAR difficulty")?"FUBAR difficulty":
                            CI.Equals(p,"Survival difficulty")?"Survival difficulty":null).FirstOrDefault(p=>p!=null);
                        return e;
                    }
                }
                if(CI.Equals(leaf,"DefaultWeapon.ini")||CI.Equals(leaf,"SRWeapon.ini")){
                    Check(size>=16&&size<4*MiB,"Invalid weapon settings.");
                    Check(!documents||CI.Equals(leaf,"SRWeapon.ini"),"DefaultWeapon.ini belongs in the game Config folder.");
                    e.Target=documents?"Generated/Config/SRWeapon.ini":CI.Equals(leaf,"DefaultWeapon.ini")?"Config/DefaultWeapon.ini":"Config/SRWeapon.ini";
                    e.Turret=parts.Any(p=>p.IndexOf("turret",StringComparison.OrdinalIgnoreCase)>=0);
                    return e;
                }
                if(size==0 && CI.Equals(leaf,"dummy"))return e;
                if(CI.Equals(ext,".exe"))throw new InvalidDataException("Setup program detected: "+leaf);
                if(CI.Equals(ext,".int")&&(!CI.Equals(leaf,"SRGame.int")||parts.Any(p=>CI.Equals(p,"DLC1")))){
                    var target=(parts.Any(p=>CI.Equals(p,"DLC1"))||leaf.StartsWith("DLC__",StringComparison.OrdinalIgnoreCase)?Dlc:"")+"Localization/INT/"+leaf;
                    Check(Translation(target)&&size>=2&&size<32*MiB,"Unsupported language file "+name);
                    Segment(leaf);e.Target=target;return e;
                }
                string shade=Shade.Target(name);
                if(shade!=null){
                    Check(Shade.Allowed(shade) && size>0,"Unsupported ReShade file: "+name);
                    e.Target=shade;return e;
                }
                if (Notes.Contains(ext) || Kit.Contains(leaf) || CI.Equals(leaf,"README") || CI.Equals(leaf,"LICENSE")) return e;
                if(CI.Equals(leaf,"SRGame.int")){
                    Check(size>=256 && size<MiB,"Invalid weapon localization.");
                    e.Target=documents?"Generated/INT/SRGame.int":"Localization/INT/SRGame.int";
                    return e;
                }
                Check(CI.Equals(ext,".upk"), "No supported destination for " + name +
                    ". Select its game files or a compatible preset. Scripts and other programs aren't run.");
                string known;
                string chapter=parts.Length==1?FolderName:parent;
                if(Chapter(chapter)){
                    Segment(chapter);
                    if(!Names.TryGetValue(leaf,out known)){
                        // Editor copies are never aliases for the real package. Wait for
                        // the full listing before confirming an active sibling exists.
                        string stem=Path.GetFileNameWithoutExtension(leaf);
                        string marker=new[]{"_copy","_backup"}.FirstOrDefault(x=>stem.EndsWith(x,StringComparison.OrdinalIgnoreCase));
                        if(marker!=null&&stem.StartsWith("SP_",StringComparison.OrdinalIgnoreCase)&&
                            Names.TryGetValue(stem.Substring(0,stem.Length-marker.Length)+".upk",out known)){
                            e.Companion=name.Substring(0,name.Length-leaf.Length)+known;
                            return e;
                        }
                    }
                    Check(known!=null&&(known.StartsWith("SP_",StringComparison.OrdinalIgnoreCase)||CampaignVoice(known)),
                        "Unrecognized campaign package: "+name);
                    e.Campaign=true;
                    e.Group=CampaignVoice(known)?CampaignVoices:chapter;
                    e.Target=Dlc+chapter+"/"+known;
                    Check(DlcPackage(e.Target),"Unsafe chapter folder in "+name);
                    return e;
                }
                // Version and field of view identify a choice, never an output filename.
                // Keep the archive member's exact name for selection and CRC checks.
                var fps=FpsName.Match(leaf);
                if(fps.Success){
                    Check(!parts.Any(p=>CI.Equals(p,"DLC1")),"The first-person camera needs the main SRGame package.");
                    e.Fps="First person V"+fps.Groups[1].Value+" (FOV "+fps.Groups[2].Value+")";
                    e.Target="CookedPCConsole/SRGame.upk";
                    return e;
                }
                if(!Names.TryGetValue(leaf,out known)){
                    if(Coop(Dlc+leaf)){e.Target=Dlc+leaf;return e;}
                    if(CI.Equals(parent,"CookedPCConsole")&&Cooked("CookedPCConsole/"+leaf)){
                        e.Target="CookedPCConsole/"+leaf;return e;
                    }
                    throw new InvalidDataException("Not a recognized Spec Ops: The Line package name: " + leaf);
                }
                // An explicit DLC destination takes precedence over loose-file defaults,
                // including a soundtrack's copy of SRGame.upk.
                int dlcIndex=Array.FindLastIndex(parts,p=>CI.Equals(p,"DLC1"));
                if(dlcIndex>=0){
                    parts[parts.Length-1]=known;
                    e.Target=Dlc+String.Join("/",parts.Skip(dlcIndex+1));
                    Check(DlcPackage(e.Target),"Unsafe DLC1 path in "+name);
                    return e;
                }
                e.Target = CI.Equals(known,"SRGame.upk") ? "CookedPCConsole/SRGame.upk" :
                    CI.Equals(known,"Startup_INT.upk") ? "CookedPCConsole/Startup_INT.upk" :
                    (parts.Any(p=>CI.Equals(p,"CookedPCConsole")) || known.EndsWith("_LOC_INT.upk",StringComparison.OrdinalIgnoreCase))
                    && Cooked("CookedPCConsole/"+known) ? "CookedPCConsole/"+known : Dlc+known;
                return e;
            }
            static string Destination(Entry e,bool weapons){
                if(!weapons || !e.Target.StartsWith(Dlc,StringComparison.Ordinal))return e.Target;
                string leaf=Path.GetFileName(e.Target);
                if(CI.Equals(leaf,"SRGame.upk")||CI.Equals(leaf,"Startup_INT.upk")||
                   (!Coop(e.Target)&&!e.Name.Replace('\\','/').Split('/').Any(s=>CI.Equals(s,"DLC1"))
                    && Cooked("CookedPCConsole/"+leaf)))return "CookedPCConsole/"+leaf;
                return e.Target;
            }
            internal void Select(string variant, List<string> choices)
            {
                if(Files.Any(e=>e.Campaign||e.Companion!=null)){
                    SelectChapters(variant,choices);
                    return;
                }
                var cameras=Files.Where(e=>e.Fps!=null).ToArray();
                if(cameras.Length>0){
                    var common=Files.Where(e=>e.Target!=null&&e.Fps==null).ToArray();
                    if(common.Length>0){
                        ClassifyFolders(Files.Where(e=>e.Target!=null).ToArray());
                        Check(common.All(e=>e.Group=="")&&common.All(e=>!CI.Equals(e.Target,cameras[0].Target)),
                              "Keep only shared files alongside the first-person camera choices.");
                        Check((long)cameras.Length*common.Length<=1000000,"Too many shared camera files to preview.");
                    }
                    Check(cameras.Select(e=>e.Fps).Distinct(CI).Count()==cameras.Length,
                        "Choose a folder with only one copy of each first-person camera setting.");
                    if(choices!=null){
                        var preview=choices as Preview;
                        if(preview!=null)preview.Paths=Resolve(common,new[]{cameras[0]}).Values.ToArray();
                        if(cameras.Length>1)foreach(var camera in cameras){
                            choices.Add(camera.Fps);
                            if(preview!=null)preview.ByVariant.Add(camera.Fps,preview.Paths);
                        }
                        return;
                    }
                    if(cameras.Length==1&&variant==null)variant=cameras[0].Fps;
                    var selected=cameras.SingleOrDefault(e=>e.Fps==variant);
                    Check(selected!=null,"Choose one available first-person field of view.");
                    foreach(var camera in cameras)if(camera!=selected)camera.Target=null;
                    foreach(var pair in Resolve(common,new[]{selected})){
                        pair.Key.Target=pair.Value;
                        Map.Add(pair.Value,pair.Key.Name);
                    }
                    return;
                }
                // Model and sound packs may include the multiplayer copies and
                // menus but no English labels or Startup_INT. Detect the layout
                // before building the selection, independent of the ZIP's name.
                var targetsInArchive=Files.Where(e=>e.Target!=null).Select(e=>e.Target).ToArray();
                bool weaponSet=WeaponSet(targetsInArchive);
                // An old weapon ZIP may explicitly put its startup packages in
                // DLC1. A music-only override lacks the weapon set signatures.
                bool special=Files.Any(e=>e.DifficultyOption!=null || e.Turret);
                if(special && weaponSet)
                    foreach(var e in Files)if(e.Target!=null)e.Target=Destination(e,true);
                if(choices is Preview){
                    var preview=(Preview)choices;
                    preview.Paths=Files.Where(e=>e.Target!=null).Select(e=>e.Target).ToArray();
                    preview.WeaponSet=weaponSet;preview.Full=Overhaul(preview.Paths);
                }
                var difficulty=Files.Where(e=>e.DifficultyOption!=null).Select(e=>e.DifficultyOption).Distinct().ToArray();
                if(difficulty.Length>0&&Files.Any(e=>e.Target!=null&&e.DifficultyOption==null)){
                    if(choices!=null){
                        choices.Add(StandardSettings);choices.AddRange(difficulty);
                        var preview=choices as Preview;
                        if(preview!=null)foreach(var option in choices)
                            preview.Record(option,Files.Where(e=>e.DifficultyOption==null||e.DifficultyOption==option));
                        return;
                    }
                    Check(variant==null||variant==StandardSettings||difficulty.Contains(variant),"Unknown difficulty option.");
                    var overrides=Files.Where(e=>variant!=null&&e.DifficultyOption==variant).Select(e=>e.Target).ToArray();
                    foreach(var e in Files){
                        if(e.DifficultyOption!=null ? e.DifficultyOption!=variant : overrides.Contains(e.Target))e.Target=null;
                    }
                    variant=null;
                }
                var eligible=Files.Where(e=>e.Target!=null).ToArray();
                var targets=new HashSet<string>(eligible.Select(e=>e.Target),CI);
                bool conflict=targets.Count!=eligible.Length;
                if(!conflict && Files.Any(e=>e.Turret) && targets.Contains("CookedPCConsole/SRGame.upk")){
                    if(choices!=null){
                        choices.Add(StandardWeapons);choices.Add(TurretWeapons);
                        var preview=choices as Preview;
                        if(preview!=null){
                            preview.Record(StandardWeapons,Files.Where(e=>!e.Turret));
                            preview.Record(TurretWeapons,Files);
                        }
                        return;
                    }
                    Check(variant==null||variant==StandardWeapons||variant==TurretWeapons,"Unknown weapon variant.");
                    if(variant!=TurretWeapons)foreach(var e in Files)if(e.Turret)e.Target=null;
                    variant=null;
                }
                SelectFolders(variant,choices);
            }

            static readonly HashSet<string> SharedNames=new HashSet<string>(new[]{
                "Shared","Shared Files","Common","Common Files","Base Files","Required Files"
            },CI);
            static readonly HashSet<string> Layout=new HashSet<string>(new[]{
                "SRGame","Engine","DLC","PCConsole","DLC1","CookedPCConsole","Config",
                "Documents","My Games","Generated","Localization","Binaries","Movies",
                "Win32","reshade-shaders","Splash","Game"
            },CI);

            // Compare destinations after routing each option. A standalone skin
            // must not inherit a sibling weapon set's startup package routing.
            static Dictionary<Entry,string> Resolve(Entry[] common,Entry[] option){
                bool weapons=WeaponSet(common.Concat(option).Select(e=>e.Target));
                var result=new Dictionary<Entry,string>();
                var used=new HashSet<string>(CI);
                foreach(var layer in new[]{option,common}){
                    var local=new HashSet<string>(CI);
                    foreach(var e in layer){
                        string target=Destination(e,weapons);
                        Check(local.Add(target),"Multiple files replace "+Path.GetFileName(target)+
                            " in the same variant or shared files. Choose a single copy.");
                        if(used.Add(target))result.Add(e,target);
                    }
                }
                return result;
            }

            static bool ClassifyFolders(Entry[] active){
                var paths=active.Select(e=>e.Name.Replace('\\','/').Split('/')).ToArray();
                int depth=0;
                // Game can wrap an entire download. Beside variant folders it
                // still identifies the shared game files.
                while(paths.Length>0 && paths.All(p=>p.Length>depth+1 && CI.Equals(p[depth],paths[0][depth]))
                      && (!Layout.Contains(paths[0][depth]) || CI.Equals(paths[0][depth],"Game"))
                      && !SharedNames.Contains(paths[0][depth]))depth++;
                bool explicitShared=false;
                for(int i=0;i<paths.Length;i++){
                    string[] p=paths[i];
                    string group=p.Length>depth+1?p[depth]:"";
                    // A loose file beside Variants/Black and Variants/Tan
                    // belongs to both, even when Shared is outside Variants.
                    if(CI.Equals(group,"Variants"))group=p.Length>depth+2?p[depth+1]:"";
                    if(SharedNames.Contains(group))explicitShared=true;
                    active[i].Group=SharedNames.Contains(group)||Layout.Contains(group)?"":group;
                }
                return explicitShared;
            }

            void SelectFolders(string variant,List<string> choices){
                var active=Files.Where(e=>e.Target!=null).ToArray();
                bool explicitShared=ClassifyFolders(active);
                var common=active.Where(e=>e.Group=="").ToArray();
                var groups=active.Where(e=>e.Group!="").GroupBy(e=>e.Group,CI)
                    .ToDictionary(g=>g.Key,g=>g.ToArray(),CI);
                bool alternatives=groups.Count>=2 && (explicitShared ||
                    active.Select(e=>e.Target).Distinct(CI).Count()!=active.Length);
                Dictionary<Entry,string> kept;
                var preview=choices as Preview;
                if(alternatives){
                    Check((long)common.Length*groups.Count<=1000000,
                          "Too many shared files and variants to preview. Split the archive into smaller groups.");
                    if(choices!=null){
                        foreach(var name in groups.Keys.OrderBy(k=>k,CI)){
                            var resolved=Resolve(common,groups[name]);
                            choices.Add(name);
                            if(preview!=null)preview.ByVariant.Add(name,resolved.Values.ToArray());
                        }
                        return;
                    }
                    Check(!String.IsNullOrEmpty(variant),"Choose one variant of this mod.");
                    Check(groups.ContainsKey(variant),"The selected variant is unavailable. Add the mod again.");
                    kept=Resolve(common,groups[variant]);
                }else{
                    Check(String.IsNullOrEmpty(variant),"The selected variant is unavailable. Add the mod again.");
                    kept=explicitShared && groups.Count==1?Resolve(common,groups.Values.First()):Resolve(active,new Entry[0]);
                    if(preview!=null){
                        preview.Paths=kept.Values.ToArray();
                        preview.WeaponSet=WeaponSet(preview.Paths);
                        preview.Full=Overhaul(preview.Paths);
                    }
                    if(choices!=null)return;
                }
                // Preserve stream order for solid archives. Unselected entries still
                // pass archive validation but are never written to staging.
                foreach(var e in active){
                    string target;
                    if(!kept.TryGetValue(e,out target))e.Target=null;
                    else{e.Target=target;Map.Add(target,e.Name);}
                }
            }
            // Campaign collections are independent add-ons even when there are
            // no name collisions. Keep cross-chapter voice changes optional.
            void SelectChapters(string variant,List<string> choices){
                var active=Files.Where(e=>e.Target!=null).ToArray();
                var originals=new HashSet<string>(active.Select(e=>e.Name.Replace('\\','/')),CI);
                foreach(var file in Files.Where(e=>e.Companion!=null))
                    Check(originals.Contains(file.Companion),"Missing original beside "+file.Name+". Select the complete chapter folder.");
                Check(active.Length>0&&active.All(e=>e.Campaign),"Choose the campaign folders separately from other mods.");
                Check(active.Select(e=>Path.GetFileName(e.Target)).Distinct(CI).Count()==active.Length,
                    "Two chapter folders replace the same package. Choose one chapter folder.");
                var options=active.Select(e=>e.Group).Distinct(CI).OrderBy(s=>
                    s.StartsWith("(Ch ",StringComparison.OrdinalIgnoreCase)?
                    Int32.Parse(s.Substring(4,s.IndexOf(')')-4),CultureInfo.InvariantCulture):s==CampaignVoices?17:16)
                    .ThenBy(s=>s,CI).ToList();
                if(options.Count>1&&options.Contains(CampaignVoices))options.Insert(0,CampaignAll);
                if(choices!=null){
                    choices.AddRange(options);
                    var preview=choices as Preview;
                    if(preview!=null){
                        preview.Paths=active.Select(e=>e.Target).ToArray();
                        if(options.Contains(CampaignAll))preview.ByVariant.Add(CampaignAll,preview.Paths);
                        foreach(var group in active.GroupBy(e=>e.Group,CI))preview.Record(group.Key,group);
                    }
                    return;
                }
                if(variant==null&&options.Count==1)variant=options[0];
                Check(options.Contains(variant),"Select a campaign chapter or the complete set.");
                foreach(var e in active){
                    if(variant==CampaignAll||CI.Equals(e.Group,variant))Map.Add(e.Target,e.Name);
                    else e.Target=null;
                }
            }
            internal void ValidateSize(long size)
            {
                Check(total <= 250L * size, "The archive exceeds the 250:1 compression ratio limit.");
            }
        }

        static bool Leaf(string value,string extension){
            if(value.Length<=extension.Length||value.Length>120||!value.EndsWith(extension,StringComparison.OrdinalIgnoreCase)
               ||value.Contains("..")||!value.All(c=>Char.IsLetterOrDigit(c)||" _.-".IndexOf(c)>=0))return false;
            Segment(value);return true;
        }
        internal static bool Media(string path){
            if(path=="Splash/PC/Splash.bmp"||path=="PCConsoleTOC.txt")return true;
            if(!path.StartsWith("Movies/",StringComparison.Ordinal))return false;
            string name=path.Substring(7);
            return (Leaf(name,".bik")&&!Extras.Type.Keys.Contains(path,CI))
                ||(name.StartsWith("Loading",StringComparison.OrdinalIgnoreCase)&&Leaf(name,".txt"));
        }
        internal static bool Texture(string path){
            return path.StartsWith("CookedPCConsole/",StringComparison.Ordinal)&&Leaf(path.Substring(16),".tfc");
        }
        internal static bool Coop(string path){
            if(!path.StartsWith(Dlc,StringComparison.Ordinal))return false;
            string n=path.Substring(Dlc.Length);
            return Leaf(n,".upk")&&(n.StartsWith("COOP-",StringComparison.OrdinalIgnoreCase)||
                CI.Equals(n,"LobbyCoop_DLC1.upk")||CI.Equals(n,"UI_FRONTEND_COOP_SF.upk")||
                CI.Equals(n,"UI_COOPFRONTEND_DLC1_SF.upk")||CI.Equals(n,"UI_HUD_SP_COOP_DLC_SF.upk"));
        }
        internal static bool TextureOverhaul(IEnumerable<string> paths){
            var t=new HashSet<string>(paths,CI);
            return t.Contains("CookedPCConsole/SRGame.upk")&&!t.Contains("CookedPCConsole/Startup_INT.upk")&&
                t.Any(k=>Texture(k)&&k.StartsWith("CookedPCConsole/Texture2D_",StringComparison.OrdinalIgnoreCase))&&
                t.Count(k=>k.StartsWith("CookedPCConsole/SP_",StringComparison.OrdinalIgnoreCase)&&
                    k.EndsWith(".upk",StringComparison.OrdinalIgnoreCase))>=10;
        }
        internal static bool Overhaul(IEnumerable<string> paths){
            var t=new HashSet<string>(paths,CI);
            if(TextureOverhaul(t))return true;
            return t.Contains("CookedPCConsole/SRGame.upk")&&t.Contains("CookedPCConsole/Startup_INT.upk")&&
              (t.Contains("PCConsoleTOC.txt")||t.Any(Texture)||t.Any(Coop)||
               (t.Count>=80&&t.Any(k=>k.StartsWith("Config/Default",StringComparison.OrdinalIgnoreCase))));
        }
        internal static bool DlcPackage(string rel)
        {
            if(Coop(rel))return true;
            if(!rel.StartsWith(Dlc,StringComparison.Ordinal) || rel.Length>1024)return false;
            var parts=rel.Substring(Dlc.Length).Split('/');
            if(parts.Length>24 || !Names.ContainsKey(parts.Last()))return false;
            foreach(string part in parts)Segment(part);
            return true;
        }
        static void Segment(string s)
        {
            Check(s.Length > 0 && s.Length <= 255 && s.TrimEnd(' ','.') == s &&
                  s.IndexOfAny(Path.GetInvalidFileNameChars()) < 0, "Unsafe path in the mod.");
            string stem = s.Split('.')[0].TrimEnd().ToUpperInvariant();
            Check(stem != "CON" && stem != "PRN" && stem != "AUX" && stem != "NUL" &&
                  stem != "CONIN$" && stem != "CONOUT$" &&
                  !(stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) &&
                    "0123456789¹²³".IndexOf(stem[3]) >= 0), "Reserved path in the mod.");
        }

        static void NoLinks(string path)
        {
            for (string s=path; !String.IsNullOrEmpty(s); s=Path.GetDirectoryName(s))
            {
                FileAttributes attr;
                try { attr = File.GetAttributes(s); }
                catch (FileNotFoundException) { continue; }
                catch (DirectoryNotFoundException) { continue; }
                Check((attr & (FileAttributes.ReparsePoint | FileAttributes.Device)) == 0,
                      "Linked files and folders are not supported: " + s);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct FileInfoNative
        {
            public uint attrs, c0, c1, a0, a1, w0, w1, volume, hi, lo, links, idHi, idLo;
        }
        [DllImport("kernel32.dll", SetLastError=true)]
        static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle handle, out FileInfoNative info);
        internal static FileStream Input(string path)
        {
            NoLinks(path);
            var fs = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536);
            FileInfoNative info;
            if (GetFileInformationByHandle(fs.SafeFileHandle,out info) && info.links == 1 &&
                (info.attrs & (uint)(FileAttributes.Device | FileAttributes.ReparsePoint)) == 0) return fs;
            fs.Dispose();
            throw new InvalidDataException("Cannot read linked or nonregular files: " + path);
        }
        static bool Metadata(string leaf)
        {
            return CI.Equals(leaf,"desktop.ini") || CI.Equals(leaf,"Thumbs.db") ||
                   CI.Equals(leaf,"ehthumbs.db") || CI.Equals(leaf,".DS_Store");
        }

        // Only input failures are skippable. Never catch a staging write,
        // disk space error or application callback in this handler.
        static InvalidDataException ReadError(string path,Exception cause)
        {
            return new InvalidDataException("Cannot read "+Path.GetFileName(path)+
                ". Check the source, close programs using it and click Refresh.",cause);
        }
        static FileStream Member(string path)
        {
            try{return Input(path);}
            catch(IOException e){throw ReadError(path,e);}
            catch(UnauthorizedAccessException e){throw ReadError(path,e);}
        }
        internal static void VisitSources(string path,Action<string,string> visit){
            NoLinks(path);
            int remaining=MaxEntries;
            VisitChildren(path,"",visit,ref remaining);
        }
        static void VisitChildren(string path,string prefix,Action<string,string> visit,ref int remaining){
            foreach(string child in Directory.EnumerateFileSystemEntries(path)){
                NoLinks(child);
                Check(--remaining>=0,"Too many files in this folder.");
                string leaf=Path.GetFileName(child), name=prefix+leaf;
                if(Directory.Exists(child))VisitChildren(child,name+"/",visit,ref remaining);
                else if(!Metadata(leaf))visit(name,child);
            }
        }
        static void Walk(Manifest m, string path, string prefix)
        {
            foreach (string child in Directory.EnumerateFileSystemEntries(path))
            {
                NoLinks(child);
                string name = prefix + Path.GetFileName(child);
                if ((File.GetAttributes(child) & FileAttributes.Directory) != 0)
                {
                    m.Add(name,true,0,0);
                    Walk(m,child,name+"/");
                }
                else if(Metadata(Path.GetFileName(child)))
                {
                    // A file manager may hold these open. Count the validated
                    // path and size without reading content that is never staged.
                    m.Add(name,false,new FileInfo(child).Length,-1);
                }
                else using (var file = Input(child)) m.Add(name,false,file.Length,-1,null,file).Source=child;
            }
        }

        static Dictionary<string,string> Read(string path, Dictionary<string,string> selection, string root, Action<string> status,
                                              string variant, List<string> choices,Action<long> measure=null,Dictionary<string,string> reviewed=null)
        {
            Check(!String.IsNullOrWhiteSpace(path),"No mod was selected.");
            path=Path.GetFullPath(path);
            NoLinks(path);
            var m=new Manifest{MpRegular=variant=="MP Regular"};
            if(m.MpRegular)variant=null;
            string seven=null;
            var created=new List<string>();
            try
            {
                bool folder=Directory.Exists(path);
                Check(reviewed==null||folder,"The mod folder is unavailable. Reconnect it and click Refresh.");
                using (var file=folder ? null : Input(path))
                {
                    if (folder)
                    {
                        m.FolderName=new DirectoryInfo(path).Name;
                        try{Walk(m,path,"");}
                        catch(IOException e){if(selection==null)throw;throw ReadError(path,e);}
                        catch(UnauthorizedAccessException e){if(selection==null)throw;throw ReadError(path,e);}
                    }
                    else
                    {
                        string ext=Path.GetExtension(path).ToLowerInvariant();
                        Check(file.Length>0 && file.Length<=MaxTotal, "The file is empty or larger than 64 GiB.");
                        if (ext==".upk"||ext==".ini"||ext==".int"||ext==".bik") m.Add(Path.GetFileName(path),false,file.Length,-1).Source=path;
                        else if (ext==".zip") Zip(m,file);
                        else if (ext==".rar" || ext==".7z") seven=ListSeven(m,file,ext);
                        else throw new InvalidDataException("Choose a folder, UPK, BIK, INI, INT, ZIP, 7Z or RAR.");
                        m.ValidateSize(file.Length);
                    }
                    m.Select(variant,choices);
                    if (choices!=null) return null;
                    Check(m.Map.Count!=0,"No supported Spec Ops files were found. Choose a package, weapon configuration or ReShade preset.");
                    if(measure!=null){
                        measure(m.Files.Where(e=>e.Target!=null).Sum(e=>e.Size));
                        // Solid archives are read once when staging. Their listings only
                        // establish destinations. Extraction verifies every CRC and header.
                        if(seven!=null)return m.Map;
                    }
                    if (selection!=null)
                    {
                        NoLinks(root);
                        Check(!Directory.Exists(Path.Combine(root,"Binaries")),"Choose a temporary build folder outside the game.");
                        foreach (var pair in selection)
                        {
                            string raw;
                            Check(m.Map.TryGetValue(pair.Key,out raw) && pair.Value==raw,
                                  "The source or selection changed. Add the mod again.");
                        }
                        foreach (var e in m.Files) if (e.Target!=null && selection.ContainsKey(e.Target))
                        {
                            e.Output=Path.Combine(root,"SRGame",e.Target.Replace('/','\\'));
                            NoLinks(e.Output);
                            Check(!File.Exists(e.Output) && !Directory.Exists(e.Output),
                                  "Another selected mod already supplies " + Path.GetFileName(e.Output) + ".");
                        }
                    }
                    var buffer=new byte[131072];
                    int count=0;
                    Action<Entry,Stream> process = (e,s) =>
                    {
                        if (e.RetailHash!=null)
                        {
                            using(var sha=SHA256.Create())
                            using(var sink=new CryptoStream(Stream.Null,sha,CryptoStreamMode.Write)){
                                Copy(e,s,sink,buffer);
                                sink.FlushFinalBlock();
                                Check(CI.Equals(Hex(sha.Hash),e.RetailHash),"Stock DLC1 file failed verification: "+e.Name);
                            }
                        }
                        else if (e.Output!=null)
                        {
                            if (status!=null) status("Staging " + (++count) + "/" + selection.Count + "  " + Path.GetFileName(e.Output));
                            NoLinks(e.Output);
                            Directory.CreateDirectory(Path.GetDirectoryName(e.Output));
                            NoLinks(e.Output);
                            using (var dest=new FileStream(e.Output,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,65536))
                            {
                                created.Add(e.Output);
                                Copy(e,s,dest,buffer,status);
                                dest.Position=0;
                                // The regular MP mod has a nonretail appended table. Its two
                                // pinned source packages are inputs to a verified conversion only.
                                if(m.MpRegular && (e.Target=="CookedPCConsole/SRGame.upk" || e.Target=="CookedPCConsole/Startup_INT.upk")){
                                    string expected=e.Target=="CookedPCConsole/SRGame.upk"?
                                        "778D63B8A3692D6544C1FF984E74AB1CF8E885F81D11513653AC6561C1EA5B48":
                                        "BA2B13E7D0A4E3D40A02546FAC788A53AA7AE54BD639DF01FDDD019A0AFB09A5";
                                    using(var sha=new SHA256Cng())
                                        Check(Hex(sha.ComputeHash(dest))==expected,"Changed multiplayer source: "+e.Name);
                                }else Header(e,dest,true);
                            }
                            if(Shade.Allowed(e.Target))Shade.Verify(e.Output,e.Target);
                        }
                        else if (seven!=null)
                        {
                            // 7-Zip emits solid members in one bounded stream. Only selected packages reach disk.
                            using (var prefix=new MemoryStream())
                            {
                                Copy(e,s,prefix,buffer);
                                if (e.Target!=null && selection==null) { prefix.Position=0; Header(e,prefix,false); }
                            }
                        }
                        else if (selection==null && e.Target!=null) Header(e,s,false);
                    };
                    if (seven!=null)
                    {
                        RunSeven(path,seven,false,s=>{
                            foreach (var e in m.Files) process(e,s);
                            Check(s.ReadByte()==-1,"Unexpected data at end of archive.");
                        });
                    }
                    else foreach (var e in m.Files)
                    {
                        if (e.RetailHash==null && (e.Target==null || (selection!=null && e.Output==null))) continue;
                        if (e.Source!=null)
                        {
                            using (var f=Member(e.Source))
                            {
                                Check(f.Length==e.Size,"Package changed during import.");
                                if(reviewed!=null && e.Output!=null){
                                    // Verify and copy through the same read handle, one file at a time.
                                    string expected;
                                    string actual;
                                    try{actual=Service.DigestStream(f,e.Source,status);}
                                    catch(IOException ex){throw ReadError(e.Source,ex);}
                                    catch(UnauthorizedAccessException ex){throw ReadError(e.Source,ex);}
                                    Check(reviewed.TryGetValue(e.Target,out expected)&&CI.Equals(actual,expected),
                                          "Mod changed. Refresh and try again. "+Path.GetFileName(e.Source));
                                    f.Position=0;
                                }
                                process(e,f);
                            }
                        }
                        else
                        {
                            file.Position=e.Offset;
                            using (var part=new Limited(file,e.Packed))
                            using (var unpacked=e.Deflated ? (Stream)new DeflateStream(part,CompressionMode.Decompress,true) : part)
                            {
                                process(e,unpacked);
                                if (selection!=null) Check(unpacked.ReadByte()==-1 && part.Remaining==0, "Invalid ZIP length for " + e.Name);
                            }
                        }
                    }
                    return m.Map;
                }
            }
            catch
            {
                foreach (string item in created)
                {
                    try { NoLinks(item); File.Delete(item); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
                throw;
            }
        }

        static uint[] CrcTable()
        {
            var t=new uint[256];
            for (uint i=0;i<t.Length;i++)
            {
                uint v=i;
                for (int j=0;j<8;j++) v=(v>>1)^((v&1)!=0 ? 0xedb88320U : 0);
                t[i]=v;
            }
            return t;
        }
        static void Copy(Entry e,Stream s,Stream output,byte[] buf,Action<string> report=null)
        {
            long left=e.Size;
            long next=64L*MiB;
            uint crc=0xffffffffU;
            while (left!=0)
            {
                int n;
                try{n=s.Read(buf,0,(int)Math.Min(buf.Length,left));}
                catch(IOException ex){if(e.Source==null)throw;throw ReadError(e.Source,ex);}
                catch(UnauthorizedAccessException ex){if(e.Source==null)throw;throw ReadError(e.Source,ex);}
                Check(n>0,"Truncated package: "+e.Name);
                if (e.Checksum.HasValue) for (int i=0;i<n;i++) crc=(crc>>8)^Crc[(crc^buf[i])&255];
                if (!(output is MemoryStream)) output.Write(buf,0,n);
                else if (e.Target!=null && output.Position<MiB) output.Write(buf,0,(int)Math.Min(MiB-output.Position,n));
                left-=n;
                if(report!=null&&e.Size-left>=next){
                    report("Staging "+Path.GetFileName(e.Output)+"   "+((e.Size-left)*100/e.Size)+"%");
                    next+=64L*MiB;
                }
            }
            Check(!e.Checksum.HasValue || ~crc==e.Checksum.Value, "Archive integrity check failed for "+e.Name);
        }

        static void Header(Entry e, Stream data, bool full)
        {
            if(Shade.Allowed(e.Target))return;
            if(Media(e.Target)||Texture(e.Target)){
                string invalid="Invalid or truncated game asset: "+e.Name;
                var br=new BinaryReader(data,Utf,true);
                if(Texture(e.Target)){
                    Check(e.Size>24&&br.ReadUInt32()==0x9e2a83c1,invalid);
                    uint block=br.ReadUInt32(),compressed=br.ReadUInt32(),plain=br.ReadUInt32();
                    Check(block>0&&block<=16*MiB&&plain>0&&compressed>0&&16+8*((plain+(long)block-1)/block)+compressed<=e.Size,invalid);
                }else if(e.Target.EndsWith(".bik",StringComparison.OrdinalIgnoreCase)){
                    var head=br.ReadBytes(44);
                    Check(head.Length==44&&head[0]=='B'&&head[1]=='I'&&head[2]=='K'&&"bfghik".Contains((char)head[3])&&
                         (long)BitConverter.ToUInt32(head,4)+8==e.Size,invalid);
                    uint frames=BitConverter.ToUInt32(head,8),width=BitConverter.ToUInt32(head,20),height=BitConverter.ToUInt32(head,24);
                    uint rate=BitConverter.ToUInt32(head,28),scale=BitConverter.ToUInt32(head,32),audio=BitConverter.ToUInt32(head,40);
                    long index=44+12L*audio,first=index+4L*(frames+1L);
                    Check(frames>0&&frames<=2000000&&width>0&&height>0&&width<=16384&&height<=16384&&
                        rate>0&&scale>0&&audio<=256&&first<e.Size,invalid);
                    if(full){
                        data.Position=index;
                        long last=first-1;
                        for(uint i=0;i<=frames;i++){
                            long offset=br.ReadUInt32()&0xfffffffeU;
                            Check(offset>last&&offset<=e.Size,invalid);
                            last=offset;
                        }
                    }
                }else if(e.Target=="Splash/PC/Splash.bmp"){
                    Check(e.Size>=54&&e.Size<=64*MiB&&br.ReadUInt16()==0x4d42&&br.ReadUInt32()==e.Size,invalid);
                }else {
                    Check(e.Size>0&&e.Size<=16*MiB,invalid);
                    byte[] prefix=br.ReadBytes(256);
                    Check(prefix.Length>0 && (prefix[0]==255||prefix.All(b=>b!=0)),invalid);
                }
                return;
            }
            if(WeaponConfig(e.Target)||Settings(e.Target)){
                var prefix=new BinaryReader(data).ReadBytes(8);
                var signature=BitConverter.ToString(prefix);
                Check((e.Size%16==0 && (signature=="9A-88-3F-D0-E8-EB-D1-0D" || signature=="C4-A8-8D-84-72-F0-C2-00" || signature=="6D-B6-68-B1-0A-C8-66-68" ||
                    signature=="39-1F-28-4F-42-1D-BE-23"||signature=="A0-F6-49-43-36-70-08-7B"||
                    signature=="1A-62-54-EA-AB-C7-AA-DA"||signature=="40-80-6D-7D-0A-CF-67-61"||
                    signature=="21-B8-83-5C-4B-0C-05-AB"||signature=="DB-3C-A3-80-B3-7D-1C-46"||
                    (signature=="21-90-39-0B-2F-E3-95-DB"&&(e.Target=="Engine/Config/BaseLightmass.ini"||e.Target=="Config/SRLightmass.ini"))))||
                    prefix[0]==0x5b||prefix[0]==0x3b||prefix[0]==0xff&&prefix[1]==0xfe||prefix[0]==0xef&&prefix[1]==0xbb&&prefix[2]==0xbf,
                    "Invalid game INI: "+e.Name);
                return;
            }
            if(e.Target=="Localization/INT/SRGame.int" || e.Target=="Generated/INT/SRGame.int" || Translation(e.Target)){
                Check(data.ReadByte()==255 && data.ReadByte()==254 && e.Size%2==0,"Expected a UTF-16 localization file: "+e.Name);
                return;
            }
            var r=new BinaryReader(data, Utf, true);
            const uint tag=0x9e2a83c1;
            string bad="Invalid or unsupported Spec Ops: The Line package: "+e.Name;
            Check(e.Size>=128 && r.ReadUInt32()==tag && r.ReadUInt16()==740 && r.ReadUInt16()==26,bad);
            long header=r.ReadUInt32();
            int chars=r.ReadInt32();
            Check(chars>=-1024 && chars<=1024,bad);
            int size=Math.Max(chars,-2*chars);
            byte[] folder=r.ReadBytes(size);
            Check(folder.Length==size && (size==0 || folder[size-1]==0),bad);
            uint flags=r.ReadUInt32();
            long nc=r.ReadUInt32(), no=r.ReadUInt32(), ec=r.ReadUInt32(), eo=r.ReadUInt32(),
                 ic=r.ReadUInt32(), io=r.ReadUInt32(), dep=r.ReadUInt32();
            Check(nc>0 && ec>0 && ic>0 && no+nc*13<=io && io+ic*28==eo &&
                  eo+ec*68<=dep && header<MaxItem,bad);
            r.ReadBytes(32);
            int generations=r.ReadInt32();
            Check(generations>0 && generations<=1024 && no>=100+size+12L*generations,bad);
            uint generationExports=r.ReadUInt32(), generationNames=r.ReadUInt32();
            r.ReadBytes(12*generations-8);
            Check(r.ReadUInt32()==6890 && r.ReadUInt32()==116,bad);
            uint codec=r.ReadUInt32(),chunks=r.ReadUInt32();
            // Some cooked map editors append exports without regenerating the
            // dependency table. In those maps its exact length must still match
            // the original generation, not an arbitrary gap before the payload.
            bool appendedMap = generations==1 && chunks>0 && (flags & 0x02000008U)==0x02000008U &&
                (Path.GetFileName(e.Target).StartsWith("SP_",StringComparison.OrdinalIgnoreCase) ||
                 Coop(e.Target)||CI.Equals(Path.GetFileName(e.Target),"LobbyCoop.upk")) &&
                generationExports>0 && generationExports<ec && generationNames>0 && generationNames<=nc &&
                dep+generationExports*4L==header;
            Check(dep+ec*4==header || appendedMap,bad);
            if (chunks==0) { Check(codec==0 && header<e.Size,bad); return; }
            Check((codec==1 || codec==2) && chunks<=8192,bad);
            long u=no, c=no+chunks*16L;
            for (int i=0;i<chunks;i++)
            {
                long u0=r.ReadUInt32(),ul=r.ReadUInt32(),c0=r.ReadUInt32(),cl=r.ReadUInt32();
                Check(u0==u && c0==c && cl>24 && ul>0 && c+cl<=e.Size && u+ul<=MaxItem,bad);
                if (full)
                {
                    long here=data.Position; data.Position=c;
                    Check(r.ReadUInt32()==tag,bad);
                    long block=r.ReadUInt32(), bytes=r.ReadUInt32(), plain=r.ReadUInt32();
                    Check(plain==ul && block>0,bad);
                    long n=(plain+block-1)/block;
                    Check(n<=65536 && 16+n*8+bytes==cl,bad);
                    for (int j=0;j<n;j++)
                    {
                        long bc=r.ReadUInt32(),bu=r.ReadUInt32();
                        Check(bc>0 && bu==Math.Min(plain,block),bad);
                        bytes-=bc;plain-=bu;
                    }
                    Check(bytes==0 && plain==0,bad);
                    data.Position=here;
                }
                c+=cl;u+=ul;
            }
            Check(c==e.Size && header<u,bad);
        }

        // Bound DEFLATE to the individual ZIP member. Framework ZipArchive
        // cannot consistently expose reparse flags or validate CRC32.
        sealed class Limited : Stream
        {
            internal long Remaining;
            readonly Stream input;
            internal Limited(Stream input,long count) { this.input=input; Remaining=count; }
            public override int Read(byte[] buffer,int offset,int count)
            {
                int n=input.Read(buffer,offset,(int)Math.Min(count,Remaining));
                Remaining-=n;
                return n;
            }
            public override bool CanRead { get {return true;} }
            public override bool CanSeek { get {return false;} }
            public override bool CanWrite { get {return false;} }
            public override long Length { get {throw new NotSupportedException();} }
            public override long Position { get {throw new NotSupportedException();} set {throw new NotSupportedException();} }
            public override void Flush() { }
            public override long Seek(long offset,SeekOrigin origin) {throw new NotSupportedException();}
            public override void SetLength(long value) {throw new NotSupportedException();}
            public override void Write(byte[] buffer,int offset,int count) {throw new NotSupportedException();}
        }
        // ZIP64 extra fields appear in the order of the overflowing fields,
        // not at fixed offsets. Single-disk archives only.
        static void ZipFields(byte[] extra,ref long size,ref long packed,ref long offset,string bad){
            const long sentinel=UInt32.MaxValue;
            if(size!=sentinel&&packed!=sentinel&&offset!=sentinel)return;
            int pos=0;
            while(pos+4<=extra.Length){
                int tag=BitConverter.ToUInt16(extra,pos),n=BitConverter.ToUInt16(extra,pos+2);
                pos+=4;Check(pos+n<=extra.Length,bad);
                if(tag==1){
                    int end=pos+n;
                    Func<long> take=delegate{
                        Check(pos+8<=end,bad);
                        long value=BitConverter.ToInt64(extra,pos);pos+=8;
                        Check(value>=0&&value<=MaxTotal,bad);return value;
                    };
                    if(size==sentinel)size=take();
                    if(packed==sentinel)packed=take();
                    if(offset==sentinel)offset=take();
                    return;
                }
                pos+=n;
            }
            throw new InvalidDataException(bad);
        }
        static void Zip(Manifest m,FileStream fs)
        {
            const string bad="Malformed, encrypted, split or unsupported ZIP."+External;
            var r=new BinaryReader(fs,Utf,true);
            int len=(int)Math.Min(fs.Length,65557);
            fs.Position=fs.Length-len;
            byte[] tail=r.ReadBytes(len);
            int end=len-22;
            while (end>=0 && !(BitConverter.ToUInt32(tail,end)==0x06054b50 &&
                   BitConverter.ToUInt16(tail,end+20)+end+22==len)) end--;
            Check(end>=0,bad);
            long final=fs.Length-len+end;
            fs.Position=final+4;
            Check(r.ReadUInt32()==0,bad);
            int count=r.ReadUInt16();
            Check(count<=MaxEntries && count==r.ReadUInt16(),bad);
            long bytes=r.ReadUInt32(),start=r.ReadUInt32();
            // A valid, empty ZIP has just the end record and an optional comment.
            // Let the library report an empty import. Install still requires targets.
            if(count==0){
                Check(final==0 && start==0 && bytes==0,bad);
                return;
            }
            if(final>=76){
                fs.Position=final-20;
                if(r.ReadUInt32()==0x07064b50){
                    Check(r.ReadUInt32()==0,bad);
                    long centralEnd=r.ReadInt64();
                    Check(centralEnd>=0&&centralEnd<=final-76&&r.ReadUInt32()==1,bad);
                    fs.Position=centralEnd;
                    Check(r.ReadUInt32()==0x06064b50&&r.ReadInt64()==final-32-centralEnd,bad);
                    r.ReadUInt32();
                    Check(r.ReadUInt64()==0&&r.ReadInt64()==count&&r.ReadInt64()==count,bad);
                    long realBytes=r.ReadInt64(),realStart=r.ReadInt64();
                    Check(realBytes>0&&realBytes<=16*MiB&&realStart>=0&&realStart<centralEnd&&
                          (bytes==realBytes||bytes==UInt32.MaxValue)&&(start==realStart||start==UInt32.MaxValue),bad);
                    bytes=realBytes;start=realStart;final=centralEnd;
                }
            }
            Check(start+bytes==final && bytes<=16*MiB,bad);
            var spans=new SortedDictionary<long,long>();
            fs.Position=start;
            for (int i=0;i<count;i++)
            {
                Check(r.ReadUInt32()==0x02014b50,bad);
                r.ReadUInt32();
                int flags=r.ReadUInt16(),method=r.ReadUInt16();
                Check((flags&~0x080e)==0 && (method==0 || method==8),bad);
                r.ReadUInt32();
                uint crc=r.ReadUInt32();
                long packed=r.ReadUInt32(),size=r.ReadUInt32();
                int names=r.ReadUInt16(),extras=r.ReadUInt16(),comment=r.ReadUInt16();
                Check(names>0 && names<=4096 && r.ReadUInt16()==0,bad);
                r.ReadUInt16();
                uint attrs=r.ReadUInt32(),type=attrs>>28;
                long local=r.ReadUInt32();
                Check((attrs&0x440)==0 && (type==0 || type==4 || type==8),"ZIP links or devices are not supported.");
                Encoding enc=(flags&2048)!=0 ? Utf : Encoding.GetEncoding(437);
                byte[] nameBytes=r.ReadBytes(names);
                string raw=enc.GetString(nameBytes);
                ZipFields(r.ReadBytes(extras),ref size,ref packed,ref local,bad);
                Check(method!=0||size==packed,bad);
                bool dir=raw.EndsWith("/",StringComparison.Ordinal) || raw.EndsWith("\\",StringComparison.Ordinal);
                Check(dir || ((attrs&16)==0 && type!=4),bad);
                Entry e=m.Add(raw,dir,size,packed,crc);
                long next=fs.Position+comment;
                Check(next<=final && local+30+names+packed<=start && !spans.ContainsKey(local),bad);
                fs.Position=local;
                Check(r.ReadUInt32()==0x04034b50,bad);
                r.ReadUInt16();
                Check(r.ReadUInt16()==flags && r.ReadUInt16()==method,bad);
                r.ReadUInt32();
                uint crc2=r.ReadUInt32();
                long packed2=r.ReadUInt32(),size2=r.ReadUInt32(),unused=0;
                bool wide=packed2==UInt32.MaxValue||size2==UInt32.MaxValue;
                Check(r.ReadUInt16()==names,bad);
                int extra=r.ReadUInt16();
                Check(enc.GetString(r.ReadBytes(names))==raw,bad);
                ZipFields(r.ReadBytes(extra),ref size2,ref packed2,ref unused,bad);
                Check((flags&8)!=0 || (crc==crc2 && packed==packed2 && size==size2),bad);
                long pos=fs.Position;
                Check(pos+packed<=start,bad);
                if (e!=null) {e.Offset=pos; e.Deflated=method==8; e.Checksum=crc;}
                long limit=pos+packed;
                if ((flags&8)!=0)
                {
                    fs.Position=limit;
                    uint desc=r.ReadUInt32();
                    if (desc==0x08074b50) desc=r.ReadUInt32();
                    Check(desc==crc && (wide?r.ReadInt64():r.ReadUInt32())==packed && (wide?r.ReadInt64():r.ReadUInt32())==size,bad);
                    limit=fs.Position;
                }
                spans.Add(local,limit);
                fs.Position=next;
            }
            Check(fs.Position==final,bad);
            long cursor=0;
            foreach (var span in spans)
            {
                Check(span.Key==cursor,bad);
                cursor=span.Value;
            }
            Check(cursor==start,bad);
        }

        // Do not search the current directory, PATH or the archive for tools.
        // Read a listing, then consume standard output only, never x -o.
        static string SevenExe()
        {
            foreach (var baseDir in new []{Environment.GetEnvironmentVariable("ProgramW6432"),
                            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)})
            {
                if (String.IsNullOrEmpty(baseDir) || !Path.IsPathRooted(baseDir)) continue;
                string exe=Path.Combine(baseDir,"7-Zip","7z.exe");
                if (File.Exists(exe)) { NoLinks(exe); return exe; }
            }
            throw new InvalidDataException("7-Zip is needed for RAR and 7Z files."+External);
        }
        static void RunSeven(string path,string type,bool list,Action<Stream> consume)
        {
            Check(path.IndexOf('"')<0 && path.Length<240,"The archive path is too long."+External);
            string exe=SevenExe();
            var si=new ProcessStartInfo(exe,(list ? "l -slt -ba" : "x -so -y")+
                " -t"+type+" -sccUTF-8 -bse0 -bsp0 -mmt=1 -smemx256m -pNoEncryptedInput -- \""+path+"\"");
            si.WorkingDirectory=Path.GetDirectoryName(exe);
            si.UseShellExecute=false;
            si.CreateNoWindow=true;
            si.RedirectStandardInput=true;
            si.RedirectStandardOutput=true;
            using (var p=Process.Start(si))
            {
                Action stop=delegate {
                    try { if (!p.HasExited) p.Kill(); }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { }
                };
                using (var timer=new Timer(x=>stop(),null,list ? 60000 : 3600000,Timeout.Infinite))
                try
                {
                    p.StandardInput.Close();
                    consume(p.StandardOutput.BaseStream);
                    Check(p.WaitForExit(3000) && p.ExitCode==0, "Cannot verify this RAR or 7Z archive."+External);
                }
                finally { stop(); }
            }
        }
        static string ListSeven(Manifest m,FileStream fs,string ext)
        {
            const string bad="Unsupported, damaged, encrypted or linked RAR/7Z archive."+External;
            string magic=BitConverter.ToString(new BinaryReader(fs,Utf,true).ReadBytes(8));
            string type=ext==".7z" && magic.StartsWith("37-7A-BC-AF-27-1C-") ? "7z" :
                ext==".rar" && magic=="52-61-72-21-1A-07-01-00" ? "Rar5" :
                ext==".rar" && magic.StartsWith("52-61-72-21-1A-07-00-") ? "Rar" : null;
            Check(type!=null,bad);
            RunSeven(fs.Name,type,true,s=>{
                var bytes=new byte[8*MiB];
                int n=0,j;
                while ((j=s.Read(bytes,n,bytes.Length-n))>0)
                {
                    n+=j;
                    Check(n<bytes.Length,bad);
                }
                string text=Utf.GetString(bytes,0,n).Replace("\r\n","\n");
                foreach (string block in text.Split(new[]{"\n\n"},StringSplitOptions.RemoveEmptyEntries))
                {
                    var map=new Dictionary<string,string>(CI);
                    foreach (string line in block.Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries))
                    {
                        int pos=line.IndexOf(" = ",StringComparison.Ordinal);
                        Check(pos>0 && pos<64 && line.Length<=4096,bad);
                        string key=line.Substring(0,pos);
                        Check(!map.ContainsKey(key) && (map.Count!=0 || key=="Path"),bad);
                        map.Add(key,line.Substring(pos+3));
                    }
                    if (map.Count==0) continue;
                    foreach (string key in new[]{"Path","Size","Attributes","Encrypted","Packed Size"}) Check(map.ContainsKey(key),bad);
                    foreach (string key in new[]{"Symbolic Link","Hard Link","Copy Link","Alternate Stream","Split Before","Split After","Anti","Encrypted","NT Security"})
                        Check(!map.ContainsKey(key) || map[key]=="" || map[key]=="-",bad);
                    string attr=map["Attributes"];
                    string dos=attr.Split(' ')[0];
                    Check(dos.IndexOf('L')<0 && attr.IndexOf("l",StringComparison.Ordinal)<0,bad);
                    bool dir=map.ContainsKey("Folder") ? map["Folder"]=="+" : dos.IndexOf('D')>=0 || attr.Contains(" d");
                    long size;
                    Check(Int64.TryParse(map["Size"],NumberStyles.None,CultureInfo.InvariantCulture,out size),bad);
                    uint crc=0;
                    Check(size==0 || (map.ContainsKey("CRC") && map["CRC"].Length==8 &&
                          UInt32.TryParse(map["CRC"],NumberStyles.HexNumber,CultureInfo.InvariantCulture,out crc)),bad);
                    Entry e=m.Add(map["Path"],dir,size,-1,crc);
                    if(e!=null)e.Checksum=crc;
                }
            });
            return type;
        }

        // 2,191 cooked package names from the verified retail install.
        // Embedded here so a neighboring text file cannot expand the allowlist.
        internal static bool Cooked(string path){
            if(!path.StartsWith("CookedPCConsole/",StringComparison.Ordinal))return false;
            string leaf=path.Substring(16),known;
            if(CI.Equals(leaf,"SRGame.upk")||CI.Equals(leaf,"Startup_INT.upk"))return false;
            return (Names.TryGetValue(leaf,out known)&&known==leaf)||
                (Leaf(leaf,".upk")&&(leaf.StartsWith("SP_",StringComparison.OrdinalIgnoreCase)||
                    leaf.StartsWith("COOP-",StringComparison.OrdinalIgnoreCase)||leaf=="FOVMod.upk"));
        }
        static Dictionary<string,string> Catalog()
        {
            var names=new Dictionary<string,string>(CI);
            using (var ms=new MemoryStream(Convert.FromBase64String(Retail)))
            using (var gz=new GZipStream(ms,CompressionMode.Decompress))
            using (var reader=new StreamReader(gz,Encoding.ASCII))
            {
                string name;
                while ((name=reader.ReadLine())!=null) names.Add(name,name);
            }
            Check(names.Count==2191,"The embedded package catalog is incomplete.");
            return names;
        }
        const string Retail =
            "H4sIAAAAAAACCpWdXXfiOpOF7+e/9KxQMiS5zGd3T5IOE/KePmduvGRwJ0wkkcEk5/T8+gFCwJb2LmtuejV7W6WqemzZ2EDOvl/X9ayy0"+
            "5fybGZ9U9bvi8GXZlBOrv/97fXl3864X97eX5Tffzxq20lPHMmMY3rimMw4RU+cIieO9PRHMvsjPf2RzP5IT38ksz/S0x/J7I/p6Y/J7I"+
            "/p6Y/J7I/p6Y/J7I/p6Y/R+3Ox8N6G2aKE3em6/TFEjSFZMYwaw2TFKNQYWj+u3HxVC+5G2+sbL8p4yRhvlPEmY3yhjO+tXyk/o3ql+Iz"+
            "aldIzKlcK76k71P43497y+saLMl4yxhtlvMkYXyjje+s3Sv0mo36j1G8y6jdK/SajfqPUbzLqV8rPqF4pPqN2pfSMypXC9bq/1fad1N2y"+
            "ekYLHy39ow0fbfpHF3y0Vvft29NCuayM7IwookeRvChGj2LyohR6lJy+iN4XyeuL6H2RvL6I3hfJ64vofZG8vhi9LyavL0bvi8nri9H7Y"+
            "vL6YvS+9Fw/3o3Lm69vIZBrhsjOiCJ6FMmLYvQoJi9KoUfp68tdPZtPeV9adkYU0aNIXhSjRzF5UQo9Sl9f7n/90vrSsjOiiB5F8qIYPY"+
            "rJi1LoUfr6MgnzV+U4atkZUUSPInlRjB7F5EUp9Ch9fWmm9l3pS8vOiCJ6FMmLYvQoJi9KoUfp6cvk/nxZW9qXtp0RRfQokhfF6FFMXpR"+
            "Cj9Lbl836rPTlYGdEET2K5EUxehSTF6XQo/T2ZbM+K3052BlRRI8ieVGMHsXkRSn0KL192azPSl8OdkYU0aNIXhSjRzF5UQo9Sm9fNuuz"+
            "0peDnRFF9CiSF8XoUUxelEKPovbFLu3brF6SW0WRnRFF9CiSF8XoUUxelEKPktMXo/fF5PXF6H0xeX0xel9MXl+M3heT1xe9LXld0ZuS1"+
            "xO9JXkd0RvS2495qPnRczB7I4gWQXIiGC2CyYlQaBH6+6C1IacLWhNyeqC1IKcDWgP0+n9a97LeV/gduGSDrEjSF0lyI5m+SCY3UtEXKa"+
            "9P0tcnye2T9PVJcvskfX2S3D5JX58kt0+mr08mt0+mr08mt0+mr08mt0+mr0/oft35ItSXdmU/B158C+XlXTn5o3wuvV0dDZghzDDMKJg"+
            "xZMaIGcfMOGHGKTEGR8xglQ9Y5QNW+QBW3rwMsCxYNlgmsUFPHQPqGFDHgDoG1DGgjgF1DKhjQB0D6hhQx4A6BtQxoI4BdRiow0AdBuow"+
            "UIeBegbUM6CeAfUMqGdAPQPqGVDPgHoG1DOgngH1DKhnQD0D6jFQj4F6DNRjoB4DDQxoYEADAxoY0MCABgY0MKCBAQ0MaGBAAwMaGNDAg"+
            "AYGNGCgAQMNGGjAQAMAOvXl82xNEzH99JqXxHoK5NS7N4QZhhkFM4bMGDHjmBknzDglRrIf7A1W+YBVPmCVD2Dl6X6wkwXLBsskNuipY0"+
            "AdA+oYUMeAOgbUMaCOAXUMqGNAHQPqGFDHgDoG1DGgDgN1GKjDQB0G6jBQz4B6BtQzoJ4B9QyoZ0A9A+oZUM+AegbUM6CeAfUMqGdAPQb"+
            "qMVCPgXoM1GOggQENDGhgQAMDGhjQwIAGBjQwoIEBDQxoYEADAxoY0MCABgw0YKABAw0YKDr1+hk5h+4NYYZhRsEMOvmIGcfMOGHGKTES"+
            "oHuDVT5glQ9Y5QNYeQp0JwuWDZZJbNBTx4A6BtQxoI4BdQyoY0AdA+oYUMeAOgbUMaCOAXUMqGNAHQbqMFCHgToM1GGgngH1DKhnQD0D6"+
            "hlQz4B6BtQzoJ4B9QyoZ0A9A+oZUM+AegzUY6AeA/UYqMdAAwMaGNDAgAYGNDCggQENDGhgQAMDGhjQwIAGBjQwoIEBDRhowEADBhowUH"+
            "QOXfwi59C9IcwwzCiYQScfMeOYGSfMOCVGAnRvsMoHrPIBq3wAK0+B7mTBssEyiY16OluzAfcc1pZjrB1j7Rhrx1g7xtox1o6xdoy1Y6w"+
            "dY+0Ya8dYO8baMdYOs3aYtcOsHWbtMGvPgHoG1DOgngH1DKhnQD0D6hlQz4B6BtQzoJ4B9QyoZ0A9BuoxUI+BegzUY6CBAQ0MaGBAAwMa"+
            "GNDAgAYGNDCggQENDGhgQAMDGhjQwIAGDDRgoAEDDRgoOr027J5Dg98uN/jtcoPfLjf47XID3i5f/VlWS3SqbxvCDMOMghl08hEzjplxw"+
            "oxTYnR3rrbBKh+wyges8gGsPAJ6kAXLBsskNuipY0AdA+oYUMeAOgbUMaCOAXUMqGNAHQPqGFDHgDoG1DGgDgN1GKjDQB0G6jBQz4B6Bt"+
            "QzoJ4B9QyoZ0A9A+oZUM+AegbUM6CeAfUMqGdAPQbqMVCPgXoM1GOggQENDGhgQAMDGhjQwIAGBjQwoIEBDQxoYEADAxoY0MCABgw0YKA"+
            "BAw0YKDqH4se2bUOYYZhRMINOPmLGMTNOmHFKjAQofmzbNljlA1b5AFaeAkWPbQ+ywTKJDXrqGFDHgDoG1DGgjgF1DKhjQB0D6hhQx4A6"+
            "BtQxoI4BdQyow0AdBuowUIeBOgzUM6CeAfUMqGdAPQPqGVDPgHoG1DOgngH1DKhnQD0D6hlQj4F6DNRjoB4D9RhoYEADAxoY0MCABgY0M"+
            "KCBAQ0MaGBAAwMaGNDAgAYGNDCgAQMNGGjAQAMGis6h+LFt2xBmGGYUzKCTj5hxzIwTZpwSIwGKH9u2DVb5gFU+gJWnQNFj24NssExig5"+
            "46BtQxoI4BdQyoY0AdA+oYUMeAOgbUMaCOAXUMqGNAHQPqMFCHgToM1GGgDgP1DKhnQD0D6hlQz4B6BtQzoJ4B9QyoZ0A9A+oZUM+Aegb"+
            "UY6AeA/UYqMdAPQYaGNDAgAYGNDCggQENDGhgQAMDGhjQwIAGBjQwoIEBDQxowEADBhow0ICBonMofmzbNoQZhhkFM+jkI2YcM+OEGafE"+
            "SIDix7Ztg1U+YJUPYOUpUPTY9iAbLJPYoKeOAXUMqGNAHQPqGFDHgDoG1DGgjgF1DKhjQB0D6hhQx4A6DNRhoA4DdRiow0A9A+oZUM+Ae"+
            "gbUM6CeAfUMqGdAPQPqGVDPgHoG1DOgngH1GKjHQD0G6jFQj4EGBjQwoIEBDQxoYEADAxoY0MCABgY0MKCBAQ0MaGBAAwMaMNCAgQYMNG"+
            "Cg6BzasBsLDX5P3OD3xA1+T9zg98To2ezMd75FJNCTNNXI08YZ4sWfEtpbRpnOKNMZHrJQQhZKyIKHHCohh0rIIQq5uUMMv8kVeaJ4hnh"+
            "gus2baTZd2xPi0ZCihBQlJNwbPj5OhrNse0I8GlKUkKKEVLLE+2yjYG04ng9LlGE4y0+PhtSyhEdP864U8M4RtD1DvHi6+p/thw3gdJEn"+
            "xKMhRQkpSkhBIenXLiNPFM8Qj04nynSiTKdUYJSQRglplAoMn26oTDdUphuikHTBjDwhHg0pSkjhw4wyDPaELsGRJ8SjIUUJKUpIWBxdg"+
            "iNPiEdDihJSycQowwwfVijDCjSsUXavRtm9Gr57NcruRRf1lkdDGiVk1JPn5FxwmG2xeC3v6vC2e7Wst/+5Ck/z8PHf67v7y7O32XzRfd"+
            "X5sZfrh/sfj1c/Lr88Pte3m99hGmN5srLLlWJ1gn61vr5erv/5e7F8+VDcorJuXC+bebOqw2qd/Eu93PzKzIf9Np9d2OnzR97fw6p2h9I"+
            "OLzuTfH+9XL5v/3fzO9jX5mPs7aKqfh/+t2nS9tXd+o2KnByV30Mzn9UXz4vX13rJnc5Md+MvZ8tq3eDVm1//b/Xl/G3uZvPwhN0/1iVa"+
            "YO1JdOTzt+W8nqX613Gq3c6fnldw3rvFrP7y7ZIYDyDWj0Wgc79+ShfLxd/Nj7pZdbM/yOdfU+1i4RxQ36raWxD5+k9Jxa9jk4px+QcnK"+
            "j8y7n/9cp/HROoemhMZk9fF3DWpCbaf2DD7SnVQXx3eB1Ddb3u5/D1bTF+6jf8Uo2Z+ytd/xkrUmI4ctaXjHZrSkbst+bSSbcfz6cvba7"+
            "Jdt0tdNan7sV4u7TzE8rS1c31q67Z9Lk6JmsR9SrrmNrtVkuzf89fDoXFrm9VD3SyW0YHQ0g+FtcSo/bHzgMYgrdu5yGhWi6X/9CZv4aU"+
            "O3Sx3Wvdo34lX4T1SDvPshPiw28lRbW31IQ6RLjY7I95wX08TGZ1F9ed83Q67qpsv527Nan1WSZ1tIt05IzPa/yP3UMPBAFKXTFeffMjr"+
            "E9fdWzOfHg2i1xK9NtHrYvv6PmyynLxVze/1qdNPVrX1m/PqR83jh/XVAvyJmMQR6hjqFNQZUmdEnWPqnFDnlDmHO4+JQ3swoD0Y0B4MU"+
            "A8c7bWjvXa014722tFeO9prR3vtaK8d7bWjvXa014722tFeO6XXrdurLd1TBp4y8JSBpww8ZeApA08ZeMrAUwaeMvCUgacMPGXgKQNPGA"+
            "TKIFAGgTIIlEGgDAJlECiDQBkEyiBQBoEyCJRBoAwCZRASBvAz5okj1DHUKagzpM6IOsfUOaHOKXMiBvDT5olDezCgPRjgHmAGjjJwlIG"+
            "jDBxl4CgDRxk4ysBRBo4ycJSBowwcZeAoA0cZOMLAUwaeMvCUgacMPGXgKQNPGXjKwFMGnjLwlIGnDDxl4CkDTxgEyiBQBoEyCJRBoAwC"+
            "ZRAog0AZBMogUAaBMgiUQaAMAmWQng92zxA7+nLhFk9v9ePShma+mi8Ckf+4p0bnZthD/WvybGf1cnu/7sv44sulufwyuft48zIZl2er5"+
            "fzNr7PZvd/pSuXF/e0t0m+g2Jk6Mn/9g9QGyhZpLBeLkjHl2bt1NqyLboBrkUYmMHgCq5W7dlFhaxkWbCqksXwqmE+l5lPhfKopSWiKtP"+
            "L8Esokzymec1quWjeLut4MaSR+ASTUmUJpTOdmSdsYp8p4d7+uLU6u/rMcnB6VZ75ezqc29G5AMpHyyAApKedDVIKkLd+qDZQt0lC3Je3"+
            "2RmKborQLLe0Cpl3gtIsKaSyXCiZTqdlUeOIRkMi0IzTrSJt0BFswIpkAcsdAItkdo+yOteyOYXbHOLsTIKVLx1bF+Z2g/E60/E5gfick"+
            "v42sxLJIY6lamKtVk7UkL7BjnwKJpHKKMlmL5cX8nRo8y80G1xcLX9mVauoRFHPyXO8eDkQG6s0pbtmpjvIUoDxFXZ4CbZZo5GwhydlC0"+
            "NlCysaGWWk/r0ui+OX2LvLgCKkCVQPVU6zur+7Ol/PZU9263NsLZfs5a8fYhkhlu39s0ZFn9RSoL0CKyR2s6BJhb9hYkUTA2QrOVtK8hO"+
            "cl6fRVrJhEKK/ny/phsfDcYRMaXIzBxRjYepOWaHiJhrXe2FQpDzt5R6TBLc7QghStkmPa9AqlUsHZikQAYwvc+AI3vkjzL3j6RdLJIZ5"+
            "thOUTKJ+BxG6/f/0WT99emXbS9iJ1dFR+XSxm1e/6bGZ9k7EJqW+zqcjR7s8WXYXV5wO/aJPhUTn+Wl6FGTDvFsuVXVKDzPxzsXRxtNf9"+
            "67flf1++VXbeXvpa2uHs2VWTudrupNXLlm6BKEiDk4o6qZBJBUy6+ZO6L+sT1t18uVwsU//abj4X01ma9l5339nLLNSHzvPe7rKw9TtHq"+
            "GOoU1BnmDpjII1RKzf72dEa7s/L+eEkTWxe8McRMyyvXP1uV6hl8RY9sY6H5fli9lt3e2KcHJU3i7C0sz5fj7M5vCfPi8Xqps/vj/MzWi"+
            "H2G/zdPpov5qvfm0f1nRtVHfF7WEG99c6jqx/Qd/UbIselRHaF9U2Zf3yfPJ712Hr01sVvx7BYJTXYniJs+dg990cuywKXXgmWWeMrknX"+
            "Vk3XF80LvDjpbTLHKUpySFKc9KeLdeEaizfqisYJhw6X8PplY7mhTbbeouKOPvSGyPorV1sdScJ5kr5KevWrtK8eCTLFK5urZPYTsCAaK"+
            "ZFt9CqNVY1jPDWpp57qgpccn+NQSbhluFdwacmvErWNunXDrlFqHt+ypxbsx4N0Y8G4MUDfGSFtf2ZR/3N8Ca3PK2V6/3749Lfp8Zafab"+
            "Dex73Xr9hJ2tRg2zKqFXW4uQzdDMjZRorErhq2O1/QPC+3/gvZlwRcIol8gbG12AAo7vws8vws6jgQvt6Ivt1tbSUtYWnBRlZ5FVdBRLn"+
            "hBE31BE21BE7agfRpqWNhwsA4KWpg+nolMsH5DZC2dQquyYFUWsIgCFjGEIk52qCc71JIdsmSHfUiGsJohquby+gyrsJ6trsz87cLCJWn"+
            "vqGMrOrbqGUtPpMJPpMJPpMLPlt3b1G150axwM3cOYrL9DAKp+tc/Y2f/13Jn4hcvNbC3n/YH+ivQusv/sp7NV03Z/ix3Sx4nQkzkcnOn"+
            "ZfMe9diUl7VdPU+mdah1l8Y4NeXD3eS1ti+tt7rYTWJ8+3hrPjgqr+dhe79m/vTU9NhJlLqpl6vOu+eWdDg+OqISpH0T6iALkNb/P9yDb"+
            "es3UORzCpkzvmF9sAyQSDoGpWO0dAxOx/B0CiCRdAqUTqGlU+B0Cp7OEEgknSFKZ6ilM8TpjICEYo+02CNe0+HBeEurEm1ztEw231v5qV"+
            "g0gYGR8naxaN+1Qh4fPzwqL+fNalk3jWryCMdHm+X2fT1LrZo0gqw3+vY9rJYLYO2WNO6M91/V4rYy9W4zusXH917P5kviPCwONzD31u6"+
            "7jV0JBlnLMML6HdN681dnQ408PGa9ZkPjtn3i2qvR2SjSheiG6AXRh0RPj772+X8vdh6j7NXXSFlfhB2l0gBInc8rtPVkbgGPfluWRVp8"+
            "1XnwBEgkF4G5CM9FQC5SIQ1GNkAiqRkcgJdtQBoFkMh8BZyv4PMVaL5pqg1R4DPpPrhsGzdQJKvG2mSRUCAlTrKQbCSU+1o9fM+xY5BMz"+
            "kEm50om19a59gV1YtCReJ0Rss4IWWeErDNC1hlB64ls7+BM9t96bTtopYmu+ffqYf1ZONd8W7w17Q+xdMTWI5+u3tnjO04r7Y5+Q+Sk8x"+
            "17wsLFB1HbrLDKk65IdlVPehXLT6BIuik0MYk/SNQ1ydy4GNFrEVqK1moDRVqPISkbnLLRUzYsZaOmbLFK4BRQZBvTygtcYaFXWLAKi7L"+
            "1/evYs1glOQ+hyDamBQ5xgUO9wCErcKgU+On1BF5fkVf15i4L9C1WeX1WnQ4uOSMoktaO6NQjctSMcMtHestHrOUj2JIRquz8Ak69kZWp"+
            "4w99tqz4Tl1qCbfQInT/tsYPk0S7VOdke5AfJuWdPXyytuV0PrsW60oLPh6SHHaAq9f59ltHrdJbUptUW45Wt7b1AsU4o4MpqWRSqUikw"+
            "6XdXgK5bu+nyVF5/VOxaHLbTYqj8uetYumjh+tNJorFR9f/Uw7MepNLxaKjO1dje3V/3fV1sXzqfv7moLTa2BJvkBZP3/KiPaTltB4eHF"+
            "QLJJiIRZlYHLRKpWkiSaq0Do+W2L6d1pJBkgJyFKVbQrslsDCxQEJzWm3SCkgoSKUGwQmCNk9R7KkS2+COG9RxA4IbNTbruIEFGQskNGf"+
            "a1CJVcGEFzamAORUWSKg5Bcq00PaNooJxZrF0fglL6bzF/hQ7nzX5FOOzbqQL0Q3RC6KPYn2cCOM0480iXcjR7mFY68PNdAPW0M5q/CFK"+
            "UrV03+22xPZlWUuOMxawTouyTkt0gu+qyphZwhzd7Ds4FkikKAursqgsq9VlcWFWr8zSGiRVcAWCChCQvyjpC8xeaHYmVUozOiovbZjXr"+
            "tFdmoUpi6Oj8qqZ2tcamLB8g8o3oHyjlG9g+UZlZ3hz0t0vXqYl+Yp2W0e5VKikSqup4glOYwmslULWSiFrpZC1UshamX604FMfJ8I47c"+
            "j2gvbwECGSWVc66+LD3eczdNn8JOimW4snu//dBHWLeIL1lma7pVlPfrG0zTN3krF2/Q7qzobOEt0Ru7eEgaWGbO1PXf2GyHq06KKhY1q"+
            "ssgwsScH25GDVJCqkChR5Y4XkLDhl0TMW2BgDRZ6T6YdtSNoGp230tI3WZ4NrIkxND1NTYZVEq3qiTZFaQJH3uyiv2VGys7QcNpsIHy0Z"+
            "oytleNU/3vDhpnf0n1gnEXuiKbtRAXejAu4OBcY6g2qN1CEU+S4w7D/khrgnQ7UnbMLDTaaW2Dk7t/Tdx7qpI9Qx1CmoM6TOCDhjpI3hX"+
            "vV4//Pqgel4R+yexz91g86fhpwBDT4DmuQr611rQkJZqFZQxaFhPQJFUo/gerSVxkTX/m3DQJHMbfDcRp/bwLYVUCQTF3jiQp94CEUyxQ"+
            "iIY6QpM46d/b16Xi7enp53P7+l+Fqc7Y924RA7SxmdHjd+ezx9XuM+3FndhbHjrSrdzYox1d2sGHqls54Y6+v9RfQsmm9BY5my+7vdG29"+
            "hZ+XmzcDCxefFnXNXN8/QGkQvW7dvPhUWtbMI7pSbREjq2Bk8o/atwp1ko9dV97VEL5PEJE5MWGLJjexPOUkKfgVwZ0X5muhlkp+J8zMs"+
            "P9P+BM6HVEQvk+hFHH0Yvdz9lkFYrAt3He/cTl/ieBvtab2uHO4mbuX4zX1bFCQaJBZI7OY77rz6fH/+uPAVNWAvtxuYo/I/3mZPta8PX"+
            "9jGLo9xcrT99aBV67AGHh4ffxjpQ90oV+/rSZsIXWe53UzgB5tnQus821+fS4x47snXv8Ab760qWK2gbKBaYDUN8Tx/bb5uPhv82y67yw"+
            "ewkhriTSx3WrtwYlbc0YZNuaOUMe2vQ/hwyRhtuaOUIxV31GGdO+mJPeWOUmVGkww1lGwNn9P0T1nw0UXGaMqlqLijTMla23kfiLzWEo1"+
            "t6bF7Sr3+Sozvkwl3eoJ2Pr8eefGJB9ui20a3C2KPmT6muyHtQndt73qzZW295iX9W9XWzcPTT7s+9XQ+JpE6rWs+YLYKSc0bzevNSbiz"+
            "eTA7efgvZQMlL1Hykoy8DHe0XhktJ6PkZHJystQquKNlVCgZFRkZDbmjdWmo5TRUchpm5DTijhL5mDvaqIx8Tqhzyh1lztP+OQ8/AJE6P"+
            "PLG64084M7meL1eLg4X0XiTv9YLlrLFjeb1p1dpAar+CMmZBPvS4xc9Pj1wOmeNyOt8zTY2dxfWysp12ML2blL0bjHs3WLUtwXfTW18lY"+
            "J96fFNj1/0+LTGzhdCYvMVG0LrEeU0KhmnUfQENd3CalPYjDmEO0po6c3McKd3bMGd/rEVtYbc6Qvbea4Sm/rqIsrRH/1abGzSfa7zEwQ"+
            "ds32x+XAVVsvdD/k9bP766u6/d+Ptgl5/3ud5RSfVzceP7x56N+juX5u/+fr2un/d/euxf2z+zusibP5ykf3dUaT8sT/0PjVTTt5CU3fF"+
            "Amw43If76+vZ3dX3H9f35fm/Hr5fXZYX279J+/j5Vy8Uv1PGYbuL+/sxj3J5l+mR6N+UDL9lZHd7f37+Fw9xd/XjX9y9v76+/f7j6v+zA"+
            "UnjQWlRxyPjJ8r4yc9Mj8R+1Bg95kB6vJo83o1v788uQQClfY+0c37/mx7rSzPb2PfdsgP09rj/A+YolSTR4AAA";
    }
}

