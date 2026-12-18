using System;
using System.Text;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Reflection;
using System.Diagnostics;
using System.Security.Cryptography;
namespace LineLoader {
 internal sealed class Item {
    public string Path,Title,Detail,Key,Variant,Extension;
    public bool Active;
    internal Dictionary<string,string> Entries;
    internal Record Recipe;
    internal string Hash,Source,DataHash;
    internal bool Translation,ExternalWeapons,Buttons,Multiplayer,WeaponSet,IncludesSquad;
    internal bool Full,Bundle;
    internal bool LibraryPack;
    internal int OutfitSlots;
    internal string[] Targets;
    internal long Bytes;
 }
 internal sealed class Record {
    public long Size;
    public string Sha,Name,Title;
    public string[] Ops;
 }
 internal static class Service {
    static readonly StringComparer CI=StringComparer.OrdinalIgnoreCase;
    static readonly string[] Formats={".zip",".rar",".7z",".upk",".ini",".int",".bik"};
    static readonly List<Record> All=Catalog();
    static readonly string Local=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SpecOps Loader");
    internal static readonly string Tools=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"SOTL Loader");
    static readonly string Python=Path.Combine(Tools,"Python","python.exe");
    static readonly string[] Slots={"Walker","Adams","Lugo","weapons"};
    static readonly string[] Npc={"insurgents","US soldiers","Zulu","Radioman"};
    const string MpArchive="148933db584f1338f1d99d43e3527511ee0f6dc393070d5a2c2e7be9d4770ff8";
    const string MpName="MP Guns In All Modes";
    const string Trio="a4df702b2c3d217e3427ddbb21dbfe7a60a4dfbc3119a92637e36d6f75fbd645";
    const string SquadTextures="0732b9fef046802b8f925b9be8f89a80237f24d17e291411fc57364268d062cf";
    const string GunTextures="4b8dc8d7d73860b470eda1b5889ae4fcee324947b04a4c2768e3af4444081a48";
    static readonly Dictionary<string,string> MpDefaults=new Dictionary<string,string>{
        {"DefaultDataStore.ini","53e836c85ab7effb920283a4374951e2920d59f5b56bf253ca7f8575efc4fcb1"},
        {"DefaultPawn.ini","11bdc45b032fa756fddf7f46c6496e6020be48c023cd26d5ed1e9f4f7c79980a"},
        {"DefaultWeapon.ini","9bd8ad23540812e06806c6e5ec79ce6cc01cb44fe599553a3b93a3302451f268"},
        {"DefaultWeaponEasy.ini","d7f3e7b4bcfc8c4d0fdfae18306049879af33a8b3d38d624d6edc0463e5d15b3"},
        {"DefaultWeaponHard.ini","290cfe57099d038a991ecd6865f70cf4a9f50f620e841ff76b1b55813df36242"},
        {"DefaultWeaponInsane.ini","56e06850a2066f4bf427993b5fd93fb9fe4e5279c10fe4ff6f4cebdb91b1e30b"}};
    public static string Game {get; private set;}
    static Service() {
        string here=Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory).TrimEnd('\\');
        Game=here;
#if LOADER_QA
        if(!File.Exists(Path.Combine(here,"isolated.test")))throw new Exception("QA is isolated");
        Game=here;Local=Path.Combine(here,"mockstate");
#endif
    }
    public static bool CanMerge {get{return File.Exists(Tool("overlay_merge.py"))&&File.Exists(Python);}}
    static List<Record> Catalog() {
        var records=new List<Record>();
        using(var s=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Catalog"),Encoding.UTF8)) {
          string line;
          while((line=s.ReadLine())!=null) {
            var a=line.Split('\t');
            records.Add(new Record{Size=long.Parse(a[0]),Sha=a[1],Ops=a[2].Split(','),Name=a[3],Title=a[4].Replace(" - DLC1","")});
          }
        }
        return records;
    }
    static string Hex(byte[] b){return BitConverter.ToString(b).Replace("-","").ToLowerInvariant();}
    static string Digest(string path,Action<string> report=null){
        using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,1048576,FileOptions.SequentialScan))
        using(var h=new SHA256Cng()){
            if(report==null||f.Length<268435456)return Hex(h.ComputeHash(f));
            var block=new byte[1048576];int n;long next=0;
            while((n=f.Read(block,0,block.Length))>0){
                h.TransformBlock(block,0,n,null,0);
                if(f.Position>=next){
                    report("Checking archive   "+(100L*f.Position/f.Length)+"%   "+Path.GetFileName(path));
                    next+=67108864;
                }
            }
            h.TransformFinalBlock(block,0,0);
            return Hex(h.Hash);
        }
    }
    static string Fingerprint(Dictionary<string,string> files){
        var keys=files.Keys.OrderBy(x=>x,CI).Select(k=>k.ToLowerInvariant()+" "+files[k]);
        using(var h=SHA256.Create())return Hex(h.ComputeHash(Encoding.UTF8.GetBytes(String.Join("\n",keys))));
    }
    static bool Filemod(string p){return Formats.Contains(Path.GetExtension(p),CI);}
    static bool Link(string p){return (File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0;}
    static void AddContents(string dir,List<string> paths,bool root) {
        if(!Directory.Exists(dir)||Link(dir))return;
        paths.AddRange(Directory.GetFiles(dir).Where(Filemod));
        foreach(string d in Directory.GetDirectories(dir)){
            string name=Path.GetFileName(d);
            if(Link(d)||name.StartsWith(".")|| (root&&new[]{"SRGame","Binaries","Engine","DirectX","AO2 Reset Backups","Mods","SOTL Loader"}.Contains(name,CI)))continue;
            if(!root||Directory.Exists(Path.Combine(d,"SRGame"))||Directory.GetFiles(d,"*.upk").Length>0||Directory.Exists(Path.Combine(d,"DLC1"))||
               Directory.Exists(Path.Combine(d,"reshade-shaders"))||File.Exists(Path.Combine(d,"d3d9.dll"))||
               Directory.Exists(Path.Combine(d,"Install"))||Directory.Exists(Path.Combine(d,"Binaries","Win32")))paths.Add(d);
        }
    }
    static string Memory {get{return Path.Combine(Local,"Installed.txt");}}
    internal static void Forget(string path){
        string saved=Path.Combine(Local,"Library.txt");
        if(File.Exists(saved))File.WriteAllLines(saved,Lines(saved).Where(x=>!CI.Equals(path,x)));
    }
    static string[] Lines(string path){return File.Exists(path)?File.ReadAllLines(path):new string[0];}
    static string Category(Record r) {
        if(Extras.Classify(r.Sha)==Extras.AO2)return "72°–120°  /  Aim and cutscene switches";
        string[] x=r.Ops;var labels=new List<string>();
        for(int i=0;i<3;i++)if(x[i]!="0")labels.Add(Slots[i]);
        if(x[3]!="0")labels.Add(x[3]=="TH"?"Ten Hammers weapons":"Dog Days "+x[3]);
        if(x[4]!="0")labels.Add("Campaign NPCs");
        return String.Join("  /  ",labels);
    }
    public static List<Item> Scan(string[] extraPaths,Action<string> status) {
        var active=Engine.Active(Game);string[] rec=Lines(Memory);
        var prior=new HashSet<string>(CI);
        if(rec.Length>2&&CI.Equals(rec[0],Game)&&rec[1]==Fingerprint(active)&&active.Count!=0)prior.UnionWith(rec.Skip(2));
        var input=new List<string>(extraPaths);
        AddContents(Game,input,true);AddContents(Path.Combine(Game,"Mods"),input,false);
        string saved=Path.Combine(Local,"Library.txt");
        var previous=Lines(saved);
        input.AddRange(previous.Where(x=>x.Length>3&&x[1]==':'&&x[2]=='\\'));
        var unique=new HashSet<string>(CI);var rows=new List<Item>();var extras=new List<string>();
        int direct=input.Count;
        for(int j=0;j<input.Count;j++){
            var p=Path.GetFullPath(input[j]).TrimEnd('\\');
            if(!unique.Add(p))continue;
            bool file=File.Exists(p);if(!file&&!Directory.Exists(p))continue;
            if(file&&!Filemod(p)&&!(j<direct&&CI.Equals(Path.GetExtension(p),".exe")))continue;
            if(Link(p)||CI.Equals(p,Game)||CI.Equals(p,Path.Combine(Game,"SRGame")))continue;
            long n=file?new FileInfo(p).Length:0;
            string title=file?Path.GetFileNameWithoutExtension(p):Path.GetFileName(p);
            var cat=All.LastOrDefault(r=>r.Size==n&&r.Name!=""&&CI.Equals(Path.GetFileName(r.Name),Path.GetFileName(p)));
            if(cat!=null)title=cat.Title;
            string kind=file?Path.GetExtension(p).Substring(1).ToUpperInvariant():"Folder";
            var item=new Item{Path=p,Key=p,Title=title,Active=prior.Contains(p),LibraryPack=cat!=null};
            if(cat!=null){
                item.IncludesSquad=HasLook(cat)&&cat.Ops[4]=="0";
                if(item.IncludesSquad && cat.Ops[3]=="0")
                    for(int i=0;i<3;i++)if(cat.Ops[i]!="0")item.OutfitSlots|=1<<i;
            }
            if(cat!=null&&cat.Ops[3]!="0"){
                item.WeaponSet=true;
                item.IncludesSquad=cat.Ops[4]!="0"||cat.Ops.Take(3).Any(v=>v!="0");
            }
            if(file && n<1048576){
                item.Extension=Extras.Classify(Digest(p));
                if(item.Extension!=null){item.Title=Extras.Title(item.Extension);item.Targets=Extras.Entries(item.Extension).Keys.ToArray();}
            }
            item.Detail=(cat!=null?Category(cat)+"    ·    ":"")+kind+
                (file?"    ·    "+(n>=1073741824?(n/1073741824d).ToString("0.00")+" GB":
                    n>=1048576?(n/1048576d).ToString("0.#")+" MB":(n/1024d).ToString("0.#")+" KB"):"");
            if(j<direct && (extraPaths.Contains(p,CI)||previous.Contains(p,CI)))extras.Add(p);
            if(file && n==65283993 && Digest(p)==MpArchive){
                item.Title=MpName;
                item.Multiplayer=true;
                item.Detail="Campaign   /   11 extra weapons   /   Regular third-person";
                rows.Add(item);continue;
            }
            if(j<direct && cat==null && item.Extension==null && (!file || kind!="UPK")){
                string[] variants;
                var variantTargets=new Dictionary<string,string[]>(CI);
                try{variants=kind=="EXE"?new string[0]:Intake.Variants(p,out item.WeaponSet,out item.Full,out item.Targets,out variantTargets);if(kind=="EXE")item.Detail="Installer archive  ·  Data only, no setup execution";
                    if(item.Full){
                        item.IncludesSquad=true;
                        item.Detail=(Intake.TextureOverhaul(item.Targets)?"Texture overhaul":"Full overhaul")+"    ·    "+item.Detail;
                    }
                    else if(item.WeaponSet && MixedSquad(item.Targets)){
                        item.Bundle=item.IncludesSquad=true;
                        // A preview only, like the catalog size/name match above.
                        // Unknown bundles can have partial squads, so leave them
                        // for the export-level conflict check.
                        if(n==1880801139 && CI.Equals(Path.GetFileName(p),"RON Officers - DLC1 v1.2.zip"))
                            item.OutfitSlots=7;
                        item.Detail="Squad and weapons    ·    "+item.Detail;
                    }
                    else if(item.WeaponSet)item.Detail="Weapon set    ·    "+item.Detail;
                    else if(SkinMaps(item.Targets)||SquadWithCore(item.Targets)){
                        item.IncludesSquad=true;
                        if(n==1638786757 && CI.Equals(Path.GetFileName(p),"Salem Rios Lugo - DLC1.zip"))
                            item.OutfitSlots=7;
                        item.Detail="Squad maps    ·    "+item.Detail;
                    }
                }
                catch(Exception ex){item.Buttons=ex.Message.StartsWith("Texture mapping detected:");item.Detail=ex.Message.StartsWith("Setup program detected:")?"Installer archive  ·  Data only, no setup execution":
                    ex.Message.StartsWith("Texture mapping detected:")?"Texture pack  ·  HUD mapping checked before install":"Review required  ·  "+ex.Message;variants=new string[0];}
                if(variants.Length>0){
                    foreach(string variant in variants){
                        string key=p+"|"+variant;
                        bool guns=variant==Intake.StandardWeapons||variant==Intake.TurretWeapons||Intake.Difficulty(variant);
                        string label=guns?System.Text.RegularExpressions.Regex.Replace(title.Split(new[]{" 20"},StringSplitOptions.None)[0].Replace("_"," "),@"-\d+(?:-\d+){2,}(?: \(\d+\))?$","")+"   /   "+variant:variant;
                        bool mini=Intake.CampaignOption(variant);
                        rows.Add(new Item{Path=p,Key=key,Variant=variant,Title=label,WeaponSet=item.WeaponSet,Targets=variantTargets[variant],Detail=mini?"Campaign Mini-Mods    ·    "+(variant==Intake.CampaignAll?"Entire collection":"Select individually"):(guns?variant:title.Replace("_"," "))+"    ·    "+kind+"    ·    Select a variant",Active=prior.Contains(key)});
                    }
                    continue;
                }
            }
            rows.Add(item);
        }
        Directory.CreateDirectory(Local);
        File.WriteAllLines(saved,extras.Distinct(CI));
        return rows.OrderByDescending(x=>extras.Contains(x.Path,CI)).ThenByDescending(x=>x.Active).ToList();
    }
    static string[] Options(Item[] items) {
        var args=new[]{"0","0","0","0","0"};int flags=0;
        foreach(var m in items.Where(x=>x.Recipe!=null)){
            for(int i=0;i<4;i++){
                string opt=m.Recipe.Ops[i];if(opt=="0")continue;
                if(args[i]!="0"&&args[i]!=opt)throw new InvalidDataException("Two selections change "+Slots[i]+". Choose one "+(i==3?"weapon preset.":"look for this character."));
                args[i]=opt;
            }
            flags|=int.Parse(m.Recipe.Ops[4]);
        }
        args[4]=flags.ToString();return args;
    }
    static string Tool(string name){return Path.Combine(Tools,"Tools",Path.GetFileName(name));}
    static string DataTool(string name,params string[] args){
        return ReportTool(null,"",name,args);
    }
    static string ReportTool(Action<string> status,string label,string name,params string[] args){
        string script=Tool(name);
        if(!File.Exists(Python)||!File.Exists(script))throw new InvalidDataException("Extract the entire loader ZIP beside SRGame. Missing helper: "+Path.GetFileName(script)+"");
        string cmd="-I -B -u -X utf8 \""+script+"\" "+String.Join(" ",args.Select(x=>"\""+x+"\""));
        var pi=new ProcessStartInfo(Python,cmd){UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardError=true,RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8,WorkingDirectory=Path.GetDirectoryName(script)};
        Directory.CreateDirectory(Path.Combine(Local,"Staging"));
        pi.EnvironmentVariables["SOTL_GAME"]=Game;
        pi.EnvironmentVariables["SOTL_VAULT"]=Engine.Vault(Game);
        pi.EnvironmentVariables["SOTL_STAGING"]=Path.Combine(Local,"Staging");
        using(var proc=new Process{StartInfo=pi}){
            string last="";
            proc.OutputDataReceived+=(s,a)=>{
                if(String.IsNullOrWhiteSpace(a.Data))return;
                last=a.Data;
                if(status==null||!a.Data.StartsWith("PROGRESS ",StringComparison.Ordinal))return;
                var fields=a.Data.Split(new[]{' '},4,StringSplitOptions.RemoveEmptyEntries);
                if(fields.Length==4)status(label+"   "+fields[1]+"/"+fields[2]+"   "+fields[3]);
            };proc.Start();proc.BeginOutputReadLine();
            var errors=proc.StandardError.ReadToEnd();proc.WaitForExit();
            if(proc.ExitCode!=0)throw new InvalidDataException(errors.Trim().Split('\n').LastOrDefault()??"Cannot read these mod files.");
            return last.Trim();
        }
    }
    static Dictionary<string,string> ReadMod(Item item){
        item.Source=item.Path;item.DataHash=null;item.Buttons=false;
        item.Multiplayer=item.Hash==MpArchive;
        if(item.Multiplayer){
            // The original has an appended table, two mutually exclusive cameras
            // and unrelated co-op loadouts. Port only its regular campaign edits.
            return MpDefaults.Keys.Select(k=>"Config/"+k).Concat(new[]{"CookedPCConsole/SRGame.upk","CookedPCConsole/Startup_INT.upk"})
                .ToDictionary(k=>k,k=>MpName,CI);
        }
        if(item.Extension!=null)return Extras.Entries(item.Extension);
        if(!CI.Equals(Path.GetExtension(item.Path),".exe")||item.Hash==null){
            try{return Intake.Inspect(item.Path,item.Variant,out item.Bytes);}
            catch(InvalidDataException error){
                if(error.Message.StartsWith("Texture mapping detected:") &&
                    (Directory.Exists(item.Path)||CI.Equals(Path.GetExtension(item.Path),".zip"))){
                    item.DataHash=DataTool("pad_data.py",item.Path,"--check");
                    if(item.DataHash.Length!=64)throw new InvalidDataException("The HUD textures did not verify.");
                    item.Buttons=true;
                    return new Dictionary<string,string>(CI){{"CookedPCConsole/Startup_INT.upk","Button textures"}};
                }
                if(!error.Message.StartsWith("Setup program detected:")||!CI.Equals(Path.GetExtension(item.Path),".zip"))throw;
            }
        }
        string dir=Path.Combine(Local,"Language data");
        Directory.CreateDirectory(dir);
        if(Link(dir))throw new InvalidDataException("Cannot use a linked language cache.");
        item.Source=Path.Combine(dir,item.Hash+".zip");
        DataTool("inno_data.py",item.Path,item.Source);
        item.DataHash=Digest(item.Source);
        return Intake.Index(item.Source);
    }
    static bool CanMix(Item a,Item b,string key){
        if(Intake.Settings(key)||Intake.WeaponConfig(key))return true;
        if(CanMerge && key.EndsWith(".upk",StringComparison.OrdinalIgnoreCase)
            && a.Extension==null && b.Extension==null)return true;
        if(a.Translation!=b.Translation&&(key=="CookedPCConsole/Startup_INT.upk"||key=="Localization/INT/SRGame.int"))
            return (a.Translation?b:a).Entries.ContainsKey("CookedPCConsole/SRGame.upk");
        Item look=a.Recipe!=null?a:b,other=a.Recipe!=null?b:a;
        return CanMerge && look.Recipe!=null && look.Recipe.Ops[3]=="0" && other.ExternalWeapons &&
            key.StartsWith("DLC/PCConsole/DLC1/",StringComparison.OrdinalIgnoreCase)&&key.EndsWith(".upk",StringComparison.OrdinalIgnoreCase);
    }
    // The two cinematic packages carry squad meshes but lack the SP_ prefix.
    // Use the map footprint for preview only. Merging still checks each export.
    static bool Mission(string leaf){
        return IsPackage(leaf)&&(leaf.StartsWith("SP_",StringComparison.OrdinalIgnoreCase)
            ||CI.Equals(leaf,"m02_SEQ_270_Kasavin.upk")||CI.Equals(leaf,"M10_280_InsideChopper.upk"));
    }
    static bool SquadCoverage(HashSet<string> maps){
        return maps.Contains("SP_Atrium01_P.upk")&&maps.Contains("SP_Desert01_P.upk");
    }
    internal static bool MixedSquad(IEnumerable<string> paths){
        if(paths==null)return false;
        var maps=new HashSet<string>(paths.Select(k=>Path.GetFileName(k)),CI);
        // A package-only campaign squad may also ship the multiplayer gun banks.
        // Never relax the policy on two independent weapon sets or on overhauls.
        return SquadCoverage(maps)&&maps.Count(k=>Mission(k)&&k.EndsWith("_P.upk",StringComparison.OrdinalIgnoreCase))>=5
            && maps.All(k=>Mission(k)||CI.Equals(k,"SRGame.upk")||CI.Equals(k,"Lobby.upk")||
                CI.Equals(k,"SRMPFrontend.upk")||k.StartsWith("YGAMEINFO_",StringComparison.OrdinalIgnoreCase)&&IsPackage(k));
    }
    internal static bool SkinMaps(IEnumerable<string> paths){
        if(paths==null)return false;
        var maps=new HashSet<string>(paths.Select(k=>Path.GetFileName(k)),CI);
        return SquadCoverage(maps)&&maps.All(Mission);
    }
    internal static bool SquadWithCore(IEnumerable<string> paths){
        if(paths==null)return false;
        var maps=new HashSet<string>(paths.Select(k=>Path.GetFileName(k)),CI);
        if(!maps.Remove("SRGame.upk")||!SquadCoverage(maps)||!maps.All(Mission))return false;
        string index=Tool("retail.tsv");
        if(!File.Exists(index))return false;
        var actors=new HashSet<string>(File.ReadLines(index).Where(x=>x.EndsWith("\t1",StringComparison.Ordinal))
            .Select(x=>x.Split('\t')[0]),CI);
        return maps.IsSubsetOf(actors);
    }
    static bool HasLook(Record r){return r!=null&&r.Ops.Take(3).Any(v=>v!="0");}
    static bool CoveredPreset(Item item,Item[] items){
        // Current catalog entries are selected by SHA-256, including renamed ZIPs.
        // The combined build already includes its entire matching weapon preset.
        var r=item.Recipe;
        return r!=null&&r.Name!=""&&!HasLook(r)&&r.Ops[4]=="0"&&r.Ops[3]!="0"&&
            items.Any(m=>HasLook(m.Recipe)&&m.Recipe.Name!=""&&m.Recipe.Ops[3]==r.Ops[3]);
    }
    static bool Squad(Item item){
        if(item.Full||item.Extension!=null||item.WeaponSet||item.Multiplayer)return false;
        if(item.Recipe==null)return SkinMaps(item.Entries.Keys);
        return item.Recipe.Ops[3]=="0"&&item.Recipe.Ops[4]=="0"&&item.Recipe.Ops.Take(3).Any(v=>v!="0");
    }
    static string Space(Item[] items){
        long n=items.Sum(m=>m.Bytes);
        if(items.Any(m=>m.Full)&&items.Any(Squad))n+=3L*1024*1024*1024;
        long spare=1024L*1024*1024;
        long free=new DriveInfo(Path.GetPathRoot(Local)).AvailableFreeSpace;
        if(n+spare>free)throw new IOException("There is not enough space on "+Path.GetPathRoot(Local)+
            " to stage this selection. Free at least "+((n+spare-free)/1073741824d).ToString("0.00")+" GiB and retry. No game files changed.");
        return (n/1073741824d).ToString("0.00")+" GiB of selected files. "+(free/1073741824d).ToString("0.0")+" GiB free.";
    }
    public static string Plan(Item[] items) {return Plan(items,null);}
    internal static string Plan(Item[] items,Action<string> status) {return Plan(items,status,null);}
    static string Plan(Item[] items,Action<string> status,Batch batch) {
        if(items.Length==0)throw new InvalidDataException("Select a mod first.");
        if(Engine.NeedsRecovery(Game))throw new InvalidOperationException("Use Restore to finish recovering a previous change.");
        foreach(Item item in items) {
            if(status!=null)status("Checking "+item.Title);
            Dictionary<string,string> cached;
            if(batch!=null&&batch.Index.TryGetValue(item,out cached)){
                item.Entries=new Dictionary<string,string>(cached,CI);
                continue;
            }
            item.Bytes=0;
            item.Hash=File.Exists(item.Path)?Digest(item.Path,status):null;
            item.Extension=Extras.Classify(item.Hash);
            item.Recipe=item.Extension==null?All.FirstOrDefault(r=>r.Sha==item.Hash):null;
            try{item.Entries=ReadMod(item);}
            catch(InvalidDataException ex){throw new InvalidDataException(item.Title+"\r\n"+ex.Message,ex);}
            if(!item.Buttons&&Directory.Exists(item.Path)){
                var sums=item.Entries.ToDictionary(k=>k.Key,k=>Digest(Path.Combine(item.Path,k.Value)),CI);
                string stamp=Fingerprint(sums);
                item.Recipe=All.FirstOrDefault(r=>r.Size==-1 && r.Sha==stamp);
            }
            item.Full=Intake.Overhaul(item.Entries.Keys);
            item.Translation=!item.Full&&!Intake.CampaignOption(item.Variant)&&(item.Entries.Keys.Any(Intake.Translation)||item.Entries.Keys.Any(x=>x.EndsWith("_LOC_INT.upk",StringComparison.OrdinalIgnoreCase)));
            item.ExternalWeapons=!item.Multiplayer&&item.Recipe==null&&Intake.WeaponSet(item.Entries.Keys);
            item.WeaponSet=item.ExternalWeapons||item.Recipe!=null&&item.Recipe.Ops[3]!="0";
            item.Bundle=item.ExternalWeapons&&!item.Full&&MixedSquad(item.Entries.Keys);
            if(item.Bundle||item.Hash==Trio)item.IncludesSquad=true;
            if(batch!=null)batch.Index.Add(item,new Dictionary<string,string>(item.Entries,CI));
        }
        if(items.Count(m=>Extras.Scope(m.Extension)=="Slider")>1)
            throw new InvalidDataException("Choose one FOV slider. Uncheck Spec Ops FOV Slider to use the AO2 controls.");
        items=DistinctMods(items);
        if(items.Count(m=>m.Hash==Fps90||Intake.FpsOption(m.Variant))>1)
            throw new InvalidDataException("Select one first-person camera and field of view.");
        if(items.Where(m=>Intake.CampaignOption(m.Variant)).GroupBy(m=>m.Hash??m.Path,CI)
           .Any(g=>g.Count()>1&&g.Any(m=>m.Variant==Intake.CampaignAll)))
            throw new InvalidDataException("Choose the entire campaign collection or the individual chapters and voices.");
        var packs=items.Where(m=>m.Full).ToArray();
        int replacements=0;
        if(packs.Length>1)throw new InvalidDataException("Select one full overhaul at a time. Each supplies its own game and co-op packages.");
        if(packs.Length==1){
            var pack=packs[0];
            var models=items.Where(Squad).ToArray();
            if(models.Length>1&&models.Any(m=>m.Recipe==null))
                throw new InvalidDataException("Choose one imported squad pack or separate character looks for this overhaul.");
            foreach(var part in items.Where(m=>m!=pack)){
                if(part.Buttons||models.Contains(part))continue;
                if(part.Extension==Extras.Fast){pack.Entries.Remove("Splash/PC/Splash.bmp");continue;}
                if(part.Entries.Keys.All(k=>Intake.Media(k)&&k.StartsWith("Movies/",StringComparison.Ordinal))){
                    foreach(string key in part.Entries.Keys)if(pack.Entries.Remove(key))replacements++;
                    continue;
                }
                if(part.Recipe!=null||part.Multiplayer||part.WeaponSet||part.Entries.Keys.Any(k=>pack.Entries.ContainsKey(k)
                   ||(IsPackage(k)&&pack.Entries.Keys.Any(p=>CI.Equals(Path.GetFileName(p),Path.GetFileName(k))))))
                    throw new InvalidDataException(pack.Title+" includes its own weapons and settings.\r\nUncheck "+part.Title+
                        " for this installation. Squad looks, controller buttons and cutscenes can stay selected.");
            }
        }
        if(items.Where(x=>x.Variant!=null).GroupBy(x=>x.Hash??x.Path,CI).Any(g=>g.Count()>1 && g.Any(m=>Intake.Difficulty(m.Variant))))
            throw new InvalidDataException("Choose one difficulty option. Each includes the main settings.");
        if(items.Count(m=>m.Buttons)>1)throw new InvalidDataException("Choose one set of controller buttons.");
        var mixed=items.Where(m=>m.Bundle).ToArray();
        if(mixed.Length>1)throw new InvalidDataException("Choose one combined squad and weapon pack. You can also select a separate weapon set.");
        var weaponSets=items.Where(m=>m.WeaponSet&&!m.Bundle).ToArray();
        if(weaponSets.Length>1&&weaponSets.Any(m=>m.ExternalWeapons))
            throw new InvalidDataException("These selections replace the same weapons:\r\n\r\n"+String.Join("\r\n",weaponSets.Select(m=>m.Title))+
                "\r\n\r\nSelect one weapon set. You can keep MP Guns, individual squad looks and the soundtrack.");
        Options(items);
        if(items.Count(m=>HasLook(m.Recipe)&&m.Recipe.Ops[3]!="0")>1)
            throw new InvalidDataException("Select one combined squad and weapon preset.");
        var seen=new Dictionary<string,Item>(CI);
        foreach(var m in items)foreach(string f in m.Entries.Keys) {
            Item prior;
            if(seen.TryGetValue(f,out prior)){
                if(CanMix(m,prior,f))continue;
                if(m.Recipe==null||prior.Recipe==null||!CanMerge)
                 throw new InvalidDataException(m.Title+" and "+prior.Title+" both replace "+Path.GetFileName(f)+". These files cannot be merged automatically. Choose one.");
            }else seen[f]=m;
        }
        string summary=String.Join("\r\n",items.Take(8).Select(i=>i.Title));
        if(items.Length>8)summary+="\r\nPlus "+(items.Length-8)+" more.";
        if(items.Any(i=>CoveredPreset(i,items)))summary+="\r\nThe matching weapon preset is already in the squad pack. It will be installed once.";
        if(items.Any(i=>i.Hash==Trio))summary+="\r\nSalem, Rios and Lugo use all three squad slots. Their armour and headgear will be kept when combining compatible packs.";
        if(items.Any(i=>i.Hash==SquadTextures||i.Hash==GunTextures)&&items.Length>1)
            summary+="\r\nReplacement models keep their own textures. The original 4K packs supply the remaining details.";
        if(weaponSets.Length==1&&!weaponSets[0].Active)summary+="\r\nWeapon set for this install: "+weaponSets[0].Title+". This replaces any previously installed weapon set.";
        if(mixed.Length==1&&weaponSets.Length==1)summary+="\r\nThe separate weapon pack takes priority over bundled weapons. Shared packages will be checked against the original game.";
        bool labels=items.Any(m=>m.Entries.ContainsKey("Localization/INT/SRGame.int") || (m.Recipe!=null && m.Recipe.Ops[3]!="0"));
        var paths=items.SelectMany(m=>m.Entries.Keys).ToArray();
        if(packs.Length!=0)summary+="\r\nFull overhaul. Uses the supplied game and DLC1 folders. Unchecked mods will be removed from the active set.";
        if(packs.Any(m=>Intake.TextureOverhaul(m.Entries.Keys)))
            summary+="\r\nFull texture packs can exceed the game's 32-bit memory limit. The author of High Resolution Textures 0.8.9 reports crashes near the end of Roofs.";
        if(packs.Length!=0&&items.Any(Squad))summary+="\r\nSelected squad looks take priority. The loader checks the overhaul's mission data before installing.";
        if(items.Any(i=>i.Hash==Fps90))summary+="\r\nFirst-person camera, FOV 90. If the rooftop scene resets the camera, restart Chapter 5 from its first checkpoint.";
        if(items.Any(i=>i.Hash==Heavy)&&items.Any(i=>i.WeaponSet))
            summary+="\r\nThe selected weapon set supplies the AA-12. The Chapter 14 mod keeps its boss appearance.";
        int movies=items.Where(m=>m.Extension!=Extras.Fast).SelectMany(m=>m.Entries.Keys).Count(k=>k.EndsWith(".bik",StringComparison.OrdinalIgnoreCase));
        int coop=paths.Count(Intake.Coop);
        if(movies>0)summary+="\r\n"+movies+" movies selected."+(replacements==0?"":" The movie pack takes priority on "+replacements+" shared files.");
        if(coop>0)summary+="\r\n"+coop+" co-op DLC packages. The loader backs up the originals.";
        string space=batch!=null&&batch.HasCache?"Reusing the verified overhaul files.":Space(items);
        if(items.Sum(m=>m.Bytes)>1073741824L)summary+="\r\n"+space;
        if(items.Any(x=>x.Multiplayer))summary+="\r\nAdds 11 multiplayer weapons to campaign pickups and enemy loadouts. Keeps the selected weapon set and third-person camera.";
        if(items.Any(x=>x.Buttons))summary+="\r\nButton textures will be added to the selected HUD.";
        if(items.Any(m=>m.Entries.Keys.Any(k=>Intake.DlcPackage(k)&&CI.Equals(Path.GetFileName(k),"SRGame.upk"))&&
                       m.Entries.Keys.Any(k=>CI.Equals(Path.GetFileName(k),"MenuMusic01.upk"))))
            summary+=UsesStartupCore(items)
                ? "\r\nThe selected gameplay changes and pause music share one backed-up SRGame.upk in CookedPCConsole. Soundtrack maps stay in DLC1."
                : "\r\nThe soundtrack goes in DLC1. The original CookedPCConsole core will be kept or restored.";
        if(packs.Length==0&&paths.Where(IsPackage).GroupBy(p=>Path.GetFileName(p),CI).Any(g=>g.Count()>1))
            summary+="\r\nShared packages will be checked for compatible edits before any game files change.";
        if(items.Any(m=>m.Translation))summary+="\r\nLanguage data will be installed in SRGame. No installer programs will run.";
        if(paths.Any(p=>CI.Equals(p,"Binaries/Win32/d3d9.dll")))
            summary+="\r\n\r\nReShade includes d3d9.dll. The game will load this code on startup. Install only if you trust the source.";
        if(paths.Any(Shade.Allowed))summary+="\r\nReShade files go beside SpecOpsTheLine.exe in Binaries\\Win32.";
        if(paths.Any(p=>Intake.WeaponConfig(p)||Intake.Settings(p)))summary+="\r\nThe selected game settings will replace the corresponding INIs. The originals will be backed up.";
        return summary+"\r\n\r\nThe loader will combine these choices and back up the previous setup."+
            (items.Any(m=>m.Extension==Extras.Fast)?" Fast Launch moves the nine intro movies and splash to backup. Restore puts them back.":"")+
            (items.Any(m=>m.Extension=="Updates")?" The update check patch applies to Engine.upk.":"")+
            (items.Any(m=>Extras.Scope(m.Extension)=="Slider")?" The FOV slider uses BranchEngine.ini and FOVMod.upk.":"")+
            (labels?" It will update English weapon labels in the game and the generated profile.":"")+" Close the game first.";
    }
    static Item[] DistinctMods(Item[] items){
        var seen=new HashSet<string>(CI);
        return items.Where(i=>seen.Add((i.Hash??i.Path)+"|"+i.Variant)).ToArray();
    }
    static bool IsPackage(string file){return file.EndsWith(".upk",StringComparison.OrdinalIgnoreCase);}
    const string CorePath="CookedPCConsole/SRGame.upk";
    const string HudPath="CookedPCConsole/Startup_INT.upk";
    // Gurney is built for the original campaign cap. Other catalog heads
    // replace the cap and need the additional detachment step.
    static bool ReplacesCap(Item m){
        return m.Recipe!=null && m.Recipe.Ops[2]!="0" && m.Recipe.Ops[2]!="RON";
    }
    static bool UsesStartupCore(Item[] items){
        return items.Any(m=>m.Multiplayer||m.WeaponSet||m.Entries.ContainsKey(CorePath)
            ||ReplacesCap(m));
    }
    static HashSet<string> StartupPackages(Item[] items){
        var targets=new HashSet<string>(CI);
        if(UsesStartupCore(items))targets.Add(CorePath);
        if(items.Any(m=>m.Multiplayer||m.Buttons||m.Entries.ContainsKey(HudPath)))targets.Add(HudPath);
        foreach(var m in items.Where(m=>m.WeaponSet && !m.Full))
            foreach(var key in m.Entries.Keys.Where(k=>IsPackage(k)&&Intake.Cooked(k)))
                targets.Add(key);
        return targets;
    }
    static void VerifyRoutes(string root,HashSet<string> targets){
        string game=Path.Combine(root,"SRGame");
        string dlc=Path.Combine(game,@"DLC\PCConsole\DLC1");
        foreach(string key in targets)
            if(!File.Exists(Path.Combine(game,key)))
                throw new InvalidDataException("Missing startup package "+key+". No game files changed.");
        if(Directory.Exists(dlc))foreach(string file in Directory.EnumerateFiles(dlc,"*.upk",SearchOption.AllDirectories))
            if(targets.Contains("CookedPCConsole/"+Path.GetFileName(file)))
                throw new InvalidDataException("Duplicate startup package in DLC1: "+Path.GetFileName(file)+". No game files changed.");
    }
    // UPK identity is independent of folders. Keep raw imports separate until
    // all compiled models, language and weapon changes have been prepared.
    static void Overlay(string root,List<string> layers,HashSet<string> startup,Action<string> status,string bundleLayer=null){
        string game=Path.Combine(root,"SRGame");
        Directory.CreateDirectory(game);
        var destinations=new Dictionary<string,List<string>>(CI);
        var names=new Dictionary<string,string>(CI);
        foreach(var origin in new[]{root}.Concat(layers)){
            var src=Path.Combine(origin,"SRGame");
            if(!Directory.Exists(src))continue;
            foreach(string file in Directory.GetFiles(src,"*",SearchOption.AllDirectories)){
                string rel=file.Substring(src.Length+1);
                string key=IsPackage(file)?"upk/"+Path.GetFileName(file):"file/"+rel;
                if(!destinations.ContainsKey(key))destinations.Add(key,new List<string>());
                destinations[key].Add(file);
                names[file]=rel;
            }
        }
        var jobs=new List<string>();
        var settings=new List<string>();
        var cleanup=new List<string>();
        Func<string,string> quote=s=>"\""+s.Replace("\\","\\\\").Replace("\"","\\\"")+"\"";
        foreach(var files in destinations.Values){
            // Maps can be DLC overrides. Startup packages must already be present
            // when the game opens its core, before it discovers nested DLC.
            var rel=files.Select(f=>names[f]).OrderByDescending(p=>p.StartsWith(@"DLC\PCConsole\DLC1\",StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(p=>p.Count(c=>c=='\\')).ThenBy(p=>p,CI).First();
            var cooked="CookedPCConsole/"+Path.GetFileName(rel);
            if(IsPackage(rel)&&startup.Contains(cooked))rel=cooked.Replace('/','\\');
            string target=Path.Combine(game,rel);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            if(files.Count==1){
                if(!CI.Equals(files[0],target))File.Move(files[0],target);
                continue;
            }
            var unique=files.GroupBy(f=>Digest(f),CI).Select(g=>g.First()).ToArray();
            if(unique.Length==1){
                if(!File.Exists(target)) File.Move(unique[0],target);
            }else{
                bool ini=Intake.Settings(rel.Replace('\\','/'))||Intake.WeaponConfig(rel.Replace('\\','/'));
                if(!IsPackage(rel)&&!ini)throw new InvalidDataException("Both mods change "+rel+". Choose one of these settings.");
                string policy="";
                if(!ini && bundleLayer!=null){
                    var bundled=unique.SingleOrDefault(f=>f.StartsWith(bundleLayer+"\\",StringComparison.OrdinalIgnoreCase));
                    var selected=unique.SingleOrDefault(f=>f.StartsWith(game+"\\",StringComparison.OrdinalIgnoreCase));
                    if(bundled!=null && selected!=null)policy=",\"bundle\":"+quote(bundled)+",\"primary\":"+quote(selected);
                }
                (ini?settings:jobs).Add("{\"name\":"+quote(Path.GetFileName(rel))+",\"parts\":["+String.Join(",",unique.Select(quote))+"],\"output\":"+quote(target)+policy+"}");
            }
            cleanup.AddRange(files.Where(f=>!CI.Equals(f,target)&&f.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase)));
        }
        if(jobs.Count!=0){
            status("Combining "+jobs.Count+" shared game packages");
            var request=Path.Combine(root,"shared.json");
            File.WriteAllText(request,"["+String.Join(",",jobs)+"]",new UTF8Encoding(false));
            ReportTool(status,"Merging packages","overlay_merge.py",request);
        }
        if(settings.Count!=0){
            status("Combining game settings");
            var request=Path.Combine(root,"ini.json");
            File.WriteAllText(request,"["+String.Join(",",settings)+"]",new UTF8Encoding(false));
            DataTool("ini_merge.py",request);
        }
        // Only the private scratch tree is changed. Engine verifies the complete
        // selection before it starts a transaction against the actual game.
        foreach(var file in cleanup)if(File.Exists(file))File.Delete(file);
    }
    const string Heavy="12130d0f5dbb9061b8ed14ff5a6735cb45e8bc14954c1d285074f6ac5cfaf87c";
    const string VolumeFive="059bae3aa7519e0b9b9ccec527fc25e8c388ce6fd4521a05c155836fe4cc43e2";
    const string Fps90="fe995c2fe5ab81f57374fb0ad0620b33208a002d97e49f75cfbd092677ca6b1d";
    static bool CoreAddon(Item m){
        return m.Hash==Fps90||m.Hash==Heavy||(m.Hash==VolumeFive&&m.Entries.Keys.Any(k=>CI.Equals(Path.GetFileName(k),"SRGame.upk")));
    }
    static bool MoviePack(Item m){
        return m.Extension==null&&m.Entries.Count>0&&m.Entries.Keys.All(k=>Intake.Media(k)&&k.StartsWith("Movies/",StringComparison.Ordinal));
    }
    internal static string[] Stage(Item[] items,string root,Action<string> status){return Stage(items,root,status,null);}
    static string[] Stage(Item[] items,string root,Action<string> status,Batch batch){
        items=DistinctMods(items);
        if(batch==null||!batch.HasCache)Space(items);
        foreach(Item m in items){
            if(m.Hash==null||MoviePack(m)||(batch!=null&&batch.Reusing(m)))continue;
            status("Verifying "+m.Title);
            if(Digest(m.Path,status)!=m.Hash)throw new IOException("Mod changed. Refresh and try again.");
        }
        items=items.Where(i=>!CoveredPreset(i,items)).ToArray();
        bool full=items.Any(m=>m.Full);
        var layers=new List<string>();
        var chapters=new List<string>();
        var squadInputs=new List<string>();
        string bundledLayer=null;
        var addons=new List<string>();
        var known=items.Where(x=>x.Recipe!=null).ToArray();
        var models=full?items.Where(Squad).ToArray():new Item[0];
        bool withLanguage=items.Any(x=>x.Translation)&&items.Any(x=>!x.Translation&&x.Entries.ContainsKey("CookedPCConsole/SRGame.upk")&&x.Entries.ContainsKey("Localization/INT/SRGame.int"));
        foreach(Item m in items) {
            if(m.Buttons||m.Multiplayer||models.Contains(m)||MoviePack(m))continue;
            status("Reading "+m.Title);
            if(m.Extension!=null){
                Directory.CreateDirectory(Path.Combine(root,"SRGame"));
                Extras.Stage(m.Extension,root,m.Path,Game);
            }else {
                if(m.DataHash!=null&&Digest(m.Source)!=m.DataHash)throw new InvalidDataException("Language data changed. Refresh and try again.");
                string dest=withLanguage&&m.Translation?Path.Combine(root,"Language"):root;
                if(!full&&(!m.WeaponSet||m.Bundle)&&!m.Translation&&m.Entries.Keys.Any(k=>IsPackage(k)||Intake.Settings(k)||Intake.WeaponConfig(k))){
                    dest=Path.Combine(root,"Layers",layers.Count.ToString());
                    layers.Add(dest);
                    if(m.Bundle&&items.Any(x=>x.WeaponSet&&!x.Bundle))bundledLayer=dest;
                    if(m.Recipe!=null && Squad(m))squadInputs.Add(dest);
                }
                if(m.Full&&batch!=null)batch.StageFull(m,dest,status);
                else Intake.Extract(m.Source??m.Path,m.Entries,dest,status,m.Variant);
                if(!full&&(m.Hash==Heavy||Intake.CampaignOption(m.Variant)))chapters.Add(dest);
                if(!full&&CoreAddon(m)){
                    string rel=m.Entries.Keys.Single(k=>CI.Equals(Path.GetFileName(k),"SRGame.upk"));
                    string extra=Path.Combine(root,"AddonCores",addons.Count.ToString(),"SRGame.upk");
                    Directory.CreateDirectory(Path.GetDirectoryName(extra));
                    File.Move(Path.Combine(dest,"SRGame",rel),extra);
                    addons.Add(extra);
                }
            }
        }
        if(models.Length>0){
            string donor=Path.Combine(root,"Squad");
            status("Preparing the selected squad for the overhaul");
            var choices=new List<string>();
            foreach(var model in models){
                var layer=Path.Combine(donor,"Inputs",choices.Count.ToString());
                Intake.Extract(model.Source??model.Path,model.Entries,layer,status,model.Variant);
                choices.Add(layer);
            }
            Overlay(donor,choices,new HashSet<string>(CI),status);
            string mode=known.Length==0?"import":models.Any(ReplacesCap)?"lugo":"look";
            string layersTool=items.Any(m=>m.Full&&Intake.TextureOverhaul(m.Entries.Keys))?"texture_layers.py":"squad_layers.py";
            ReportTool(status,"Squad",layersTool,root,mode);
        }
        if(withLanguage){status("Merging language and weapon text");DataTool("locale_merge.py",root);}
        // The campaign attaches Lugo's stock cap a second time from the core.
        // A full weapon build already supplies its integrated core.
        string core=Path.Combine(root,@"SRGame\CookedPCConsole\SRGame.upk");
        string bridge=new[]{root}.Concat(layers).Select(d=>Path.Combine(d,@"SRGame\DLC\PCConsole\DLC1\SP_Bridge_03a_k.upk")).FirstOrDefault(File.Exists);
        if(!full && (known.Any(ReplacesCap) ||
           (File.Exists(bridge)&&Digest(bridge)=="51ecb8c5997eb9a162074d490c599e3c542cf373c418ddeb2e7265f44a136b56"))){
            status("Checking Lugo's headgear");
            bool clean=!File.Exists(core);
            string expected=ReportTool(status,"Squad","apply_cap.py",root);
            if(clean&&expected!="aac89f77f0a19a67e02aab182922760abbf47861b9817fe5eefd6c83be4baac9")
                throw new InvalidDataException("The original headgear patch failed verification.");
            if(!File.Exists(core)||!CI.Equals(expected,Digest(core)))throw new InvalidDataException("Lugo's headgear could not be verified.");
        }
        bool withLugo=known.Any(ReplacesCap);
        if(addons.Count!=0){
            status("Checking shared camera and character settings");
            DataTool("core_addons.py",new[]{root,items.Any(m=>m.WeaponSet)?"1":"0",withLugo?"1":"0"}.Concat(addons).ToArray());
        }
        if(chapters.Count!=0){
            if(squadInputs.Count!=0){
                Overlay(root,squadInputs,StartupPackages(items),status);
                layers.RemoveAll(squadInputs.Contains);
            }
            status("Checking shared chapter missions");
            ReportTool(status,"Merging packages","campaign_layers.py",
                new[]{root,withLugo?"lugo":known.Any(Squad)?"look":"none"}.Concat(chapters).ToArray());
        }
        var startup=StartupPackages(items);
        if(layers.Count!=0)Overlay(root,layers,startup,status,bundledLayer);
        if(items.Any(x=>x.Entries.Keys.Any(Shade.Allowed)))
            Shade.Prepare(Path.Combine(root,"SRGame"));
        Item pad=items.SingleOrDefault(m=>m.Buttons);
        bool mp=items.Any(x=>x.Multiplayer);
        if(!full&&!mp&&(File.Exists(Path.Combine(root,"ini.json"))||File.Exists(Path.Combine(root,@"SRGame\Config\DefaultPawn.ini")))){
            status("Synchronizing game and Documents settings");
            DataTool("ini_merge.py","--sync",root);
        }
        string hud=Path.Combine(root,@"SRGame\CookedPCConsole\Startup_INT.upk");
        string old=(pad!=null||mp)&&File.Exists(hud)?Digest(hud):null;
        if(mp){
            status("Adding 11 multiplayer guns to campaign loadouts");
            var src=items.Single(x=>x.Multiplayer);
            var selected=MpDefaults.Keys.ToDictionary(k=>"Config/"+k,k=>@"Config (Steam Folder) Files\"+k,CI);
            foreach(var leaf in new[]{"SRGame.upk","Startup_INT.upk"})
                selected["CookedPCConsole/"+leaf]=@"CookedPCConsole Files (Regular Version)\"+leaf;
            var mpRoot=Path.Combine(root,"MP");
            Intake.Extract(src.Path,selected,mpRoot,status,"MP Regular");
            foreach(var pair in MpDefaults)
                if(Digest(Path.Combine(mpRoot,"SRGame","Config",pair.Key))!=pair.Value)
                    throw new InvalidDataException("Multiplayer gun settings did not verify: "+pair.Key);
            DataTool("ini_merge.py","--mp",root);
            status("Combining multiplayer weapon models, sounds and icons");
            ReportTool(status,"MP Guns","mp_campaign.py",root);
        }
        if(pad!=null){
            status("Applying controller buttons to the selected HUD");
            if(DataTool("pad_data.py",pad.Path,"--check")!=pad.DataHash)
                throw new IOException("The button textures changed. Refresh and try again.");
            string stamped=DataTool(full?"pad_overhauls.py":"pad_data.py",pad.Path,root);
            if(stamped!=Digest(hud))throw new InvalidDataException("The combined button textures did not verify.");
        }
        if(batch!=null)batch.FinishFull(root);
        VerifyRoutes(root,startup);
        // Large, independent movies are last. A package conflict never restarts their extraction.
        foreach(var m in items.Where(MoviePack)){
            status("Verifying "+m.Title);
            if(m.Hash!=null&&Digest(m.Path,status)!=m.Hash)throw new IOException("Movie archive changed. Refresh and try again.");
            Intake.Extract(m.Source??m.Path,m.Entries,root,status,m.Variant);
        }
        return pad==null&&!mp?null:new[]{old,Digest(hud)};
    }
    internal static string InstallStage(Item[] items,string root,string[] hud,Action<string> status){
        VerifyRoutes(root,StartupPackages(items));
        string result=Engine.Apply(Game,root,status,items.Where(x=>x.Extension!=null).Select(x=>x.Extension).Distinct().ToArray(),hud);
        try{File.WriteAllLines(Memory,new[]{Game,Fingerprint(Engine.Active(Game))}.Concat(items.Select(i=>i.Key)));}
        catch(IOException){return result+" Refresh to review status.";}
        return result;
    }
    // Each attempt has its own private output. Only a successful, complete
    // attempt may start the transaction. There is no skip path inside Apply.
    internal sealed class Batch {
        internal Item[] Items;
        internal readonly List<string> Skipped=new List<string>();
        internal readonly Dictionary<Item,Dictionary<string,string>> Index=new Dictionary<Item,Dictionary<string,string>>();
        readonly Func<Item[],string,Item> choose;
        string cache;
        Item cached;
        readonly List<string> deferred=new List<string>();
        internal bool HasCache {get{return cache!=null;}}
        internal bool Reusing(Item m){return HasCache&&m==cached;}
        internal Batch(Item[] selected,Func<Item[],string,Item> ask){
            Items=DistinctMods(selected);choose=ask;
        }
        bool Skip(InvalidDataException error){
            if(Items.Length<2||choose==null)throw error;
            // Put the likely contributors first. Some inputs (including the
            // cap fix and generated HUD) have no direct filename in the ZIP.
            string msg=error.Message;
            var options=Items.OrderByDescending(m=>msg.IndexOf(m.Title,StringComparison.OrdinalIgnoreCase)>=0?2:
                m.Entries!=null&&m.Entries.Keys.Any(k=>msg.IndexOf(Path.GetFileName(k),StringComparison.OrdinalIgnoreCase)>=0)?1:0).ToArray();
            Item omit=choose(options,msg);
            if(omit==null)return false;
            if(!Items.Contains(omit))throw new InvalidOperationException("The selected mod changed.");
            Skipped.Add(omit.Title);
            Items=Items.Where(m=>m!=omit).ToArray();
            if(omit==cached||(HasCache&&(MoviePack(omit)||omit.Extension==Extras.Fast)))ClearCache();
            return true;
        }
        internal string Review(Action<string> status){
            for(;;)try{return Plan(Items,status,this);}
            catch(InvalidDataException e){if(!Skip(e))return null;}
        }
        void ClearCache(){
            if(cache!=null&&Directory.Exists(cache)&&!Link(cache))CleanScratch(cache);
            cache=null;cached=null;deferred.Clear();
        }
        internal void StageFull(Item m,string root,Action<string> status){
            if(!HasCache&&(Items.Length==1||!Items.Any(x=>x.Buttons||Squad(x)))){
                Intake.Extract(m.Source??m.Path,m.Entries,root,status,m.Variant);
                return;
            }
            if(!HasCache){
                string path=Path.Combine(Path.GetDirectoryName(root),"Overhaul");
                try{Intake.Extract(m.Source??m.Path,m.Entries,path,status,m.Variant);}
                catch{if(Directory.Exists(path)&&!Link(path))CleanScratch(path);throw;}
                cache=path;cached=m;
            }
            if(cached!=m)throw new IOException("The cached overhaul no longer matches the selection.");
            status("Preparing shared overhaul files");
            // Keep the original maps until all edits pass. Unrelated map,
            // movie and texture data only moves once, even after a conflict.
            var needed=new HashSet<string>(Items.Where(Squad).SelectMany(x=>x.Entries.Keys)
                .Select(x=>Path.GetFileName(x)),CI){"SRGame.upk","Startup_INT.upk"};
            deferred.Clear();
            foreach(string file in Directory.EnumerateFiles(cache,"*",SearchOption.AllDirectories)){
                var rel=file.Substring(cache.Length+1);
                if((IsPackage(file)&&!needed.Contains(Path.GetFileName(file)))||
                   CI.Equals(Path.GetExtension(file),".bik")||CI.Equals(Path.GetExtension(file),".tfc")){
                    deferred.Add(rel);continue;
                }
                var dest=Path.Combine(root,rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.Copy(file,dest);
            }
        }
        internal void FinishFull(string root){
            if(!HasCache)return;
            foreach(string rel in deferred){
                string dest=Path.Combine(root,rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.Move(Path.Combine(cache,rel),dest);
            }
            ClearCache();
        }
        internal string Install(Action<string> status){
            string dir=Path.Combine(Local,"Staging",Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string root=Path.Combine(dir,"Set");
            try{
                for(;;){
                    string[] hud;
                    try{hud=Stage(Items,root,status,this);}
                    catch(InvalidDataException e){
                        if(!Skip(e))return null;
                        if(Directory.Exists(root)&&!Link(root))CleanScratch(root);
                        status("Rechecking remaining mods");
                        if(Review(status)==null)return null;
                        continue;
                    }
                    return InstallStage(Items,root,hud,status);
                }
            }finally{
                if(Directory.Exists(dir)&&!Link(dir))
                    try{CleanScratch(dir);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
    }
    public static string Apply(Item[] items,Action<string> status){
        string dir=Path.Combine(Local,"Staging",Guid.NewGuid().ToString("N"));
        string root=Path.Combine(dir,"Set");
        Directory.CreateDirectory(dir);
        try {
            var hud=Stage(items,root,status);
            return InstallStage(items,root,hud,status);
        }finally{
            if(Directory.Exists(dir)&&!Link(dir)) {
                try { CleanScratch(dir); } catch(IOException){} catch(UnauthorizedAccessException){}
            }
        }
    }
    // Only remove this run's private temporary output. Never traverse directory links.
    static void CleanScratch(string folder) {
        foreach(string file in Directory.GetFiles(folder))if(!Link(file))File.Delete(file);
        foreach(string child in Directory.GetDirectories(folder))if(!Link(child))CleanScratch(child);
        Directory.Delete(folder);
    }
    public static string Restore(Action<string> status){
        string result=Engine.Restore(Game,status);
        if(Engine.Active(Game).Count==0&&File.Exists(Memory))File.WriteAllText(Memory,"");
        return result;
    }
 }
 internal static class Program {
  [STAThread] public static void Main(string[] args) {
    LoaderForm.EnableDpi();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
    if(!Directory.Exists(Path.Combine(Service.Game,@"SRGame\CookedPCConsole"))||
       !File.Exists(Path.Combine(Service.Game,@"Binaries\Win32\SpecOpsTheLine.exe"))){
        MessageBox.Show("Extract the entire ZIP into your Spec Ops game folder, next to Binaries and SRGame. Then open the loader there.","Spec Ops Mod Loader",MessageBoxButtons.OK,MessageBoxIcon.Information);
        return;
    }
    if(!Service.CanMerge){
        MessageBox.Show("The SOTL Loader folder is missing or incomplete. Extract the entire ZIP again, keeping the folders together.","Spec Ops Mod Loader",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        return;
    }
    using(var form=new LoaderForm()){
        Application.Run(form);
    }
  }
 }
}
