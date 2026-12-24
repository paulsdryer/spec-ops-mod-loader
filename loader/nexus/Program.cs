using System;
using System.Text;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Reflection;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
namespace LineLoader {
 internal sealed class Item {
    public string Path,Title,Detail,Key,Variant,Extension;
    public bool Active,Unavailable;
    internal Dictionary<string,string> Entries,FolderHashes;
    internal bool EmptyImport,ReviewRequired,PreviousInstall;
    internal string[] ReviewedTargets;
    internal string PreviewHash,PreviewStamp,InstalledHash;
    internal long ReviewedTime;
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
    // These verified archives each replace all three characters in the same
    // missions. Filenames alone do not establish conflicting mesh edits.
    static readonly HashSet<string> WholeMW=new HashSet<string>(CI){
        "f14c857f0e3c22872aed3380fa6ccdc26ccb62ef053acedb58ac9368399502f4",
        "e6aacf433dac2911ab183586315e9332f81d46c9c79c9d751d44c650a7e11ad2",
        "fd100e8a114734bc5719947f1bc2ee4502035c6a66a3b9081266085f266c462f",
        "c706a4283e437dd7de092cd712cb1dcb683c4dc829141809408f6573480cd4bd"
    };
    const string Trio="a4df702b2c3d217e3427ddbb21dbfe7a60a4dfbc3119a92637e36d6f75fbd645";
    const string ArmyEnemies="2ffc531462527ff0372b81ced732d597c23270b18f4041266e98ea61a8d68143";
    const string HammerEnemies="6debdc6fd44346dbd4ba8a6fc78240f5589be3473acf6a5bf95e21d6769738ae";
    static bool ModelLayer(Item item){
        return item.Hash==Trio||item.Hash==ArmyEnemies||item.Hash==HammerEnemies;
    }
    internal static bool ModelMaps(string[] targets){
        if(targets==null)return false;
        // Preview only. Actual install uses verified model archive identities.
        return SquadWithCore(targets)||(targets.Length>=5&&targets.All(IsPackage)&&
            targets.Any(p=>CI.Equals(Path.GetFileName(p),"SP_Atrium02_09_K.upk"))&&
            targets.All(p=>Mission(Path.GetFileName(p))||CI.Equals(Path.GetFileName(p),"PrologueTransition.upk")));
    }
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
            return DigestStream(f,path,report);
    }
    internal static string DigestStream(FileStream f,string path,Action<string> report){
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
    // The full archive is checked again at Review and before extraction.
    // NTFS updates ChangeTime even when a replacement restores LastWriteTime.
    // Keep reads bounded on large archives. Fall back to the whole file on
    // volumes that do not provide a change timestamp.
    [StructLayout(LayoutKind.Sequential)]
    struct BasicInfo {
        public long Created,Accessed,Written,Changed;
        public uint Attributes;
    }
    [DllImport("kernel32.dll",ExactSpelling=true)]
    static extern bool GetFileInformationByHandleEx(Microsoft.Win32.SafeHandles.SafeFileHandle file,
        int infoClass,out BasicInfo result,int bytes);
    const long ScanLimit=8L*1024*1024;
    static string FileStamp(string path,string hash){
        var info=new FileInfo(path);
        if(info.Length<=ScanLimit||info.Length==65283993)return hash??Digest(path);
        using(var stream=Intake.Input(path))
        using(var sample=new MemoryStream()){
            BasicInfo times;
            if(!GetFileInformationByHandleEx(stream.SafeFileHandle,0,out times,Marshal.SizeOf(typeof(BasicInfo)))||times.Changed<=0)
                return hash??DigestStream(stream,path,null);
            const int size=32768;
            byte[] buf=new byte[size];
            foreach(long offset in new[]{0L,stream.Length/2,stream.Length-size}){
                if(offset<0)throw new IOException("File changed while reading.");
                stream.Position=offset;
                int read=0;
                while(read<size){
                    int count=stream.Read(buf,read,size-read);
                    if(count==0)throw new IOException("File changed while reading.");
                    read+=count;
                }
                sample.Write(buf,0,size);
            }
            using(var h=SHA256.Create())
                return stream.Length+":"+times.Written+":"+times.Changed+":"+Hex(h.ComputeHash(sample.ToArray()));
        }
    }
    static string FolderStamp(string path){
        var members=new Dictionary<string,string>(CI);
        Intake.VisitSources(path,(name,file)=>members.Add(name,FileStamp(file,null)));
        return Fingerprint(members);
    }
    static bool Filemod(string p){return Formats.Contains(Path.GetExtension(p),CI);}
    internal static bool Unsupported(string p){
        return File.Exists(p)&&!Filemod(p)&&!CI.Equals(Path.GetExtension(p),".exe");
    }
    static void KeepUnavailable(string path,HashSet<string> prior,List<string> extras,List<Item> rows,bool remember=true){
        // Preserve all installed variant keys even when the archive cannot be read.
        if(remember)extras.Add(path);
        foreach(string key in prior.Where(k=>CI.Equals(k,path)||k.StartsWith(path+"|",StringComparison.OrdinalIgnoreCase)).DefaultIfEmpty(path)){
            string variant=key.Length>path.Length?key.Substring(path.Length+1):null;
            rows.Add(new Item{Path=path,Key=key,Variant=variant,Title=Path.GetFileName(path)+(variant==null?"":" / "+variant),
                Detail="Unavailable   ·   Reconnect the source and click Refresh.",Active=prior.Contains(key),Unavailable=true});
        }
    }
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
    // Keep the original Installed.txt layout for older versions. This optional
    // companion is valid only for the exact selection file that produced it.
    static string Details {get{return Path.Combine(Local,"InstalledTargets.tsv");}}
    static string TargetsHash(IEnumerable<string> targets){
        var keys=targets.Distinct(CI).OrderBy(x=>x,CI).Select(x=>x.ToLowerInvariant());
        using(var h=SHA256.Create())return Hex(h.ComputeHash(Encoding.UTF8.GetBytes(String.Join("\n",keys))));
    }
    // Reserve both records before the game transaction. A competing writer
    // cannot start a second transaction or prevent the final status update.
    static FileStream Reserve(string path){
        try{
            Directory.CreateDirectory(Local);
            if(File.Exists(path)&&Link(path))throw new IOException();
            return new FileStream(path,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.Read);
        }catch(Exception e){
            if(!(e is IOException||e is UnauthorizedAccessException))throw;
            throw new IOException("Close any program using "+Path.GetFileName(path)+" and check write access to the loader folder. No game files were changed.",e);
        }
    }
    static void Store(FileStream stream,byte[] bytes){
        stream.Position=0;
        stream.Write(bytes,0,bytes.Length);
        stream.SetLength(bytes.Length);
        stream.Flush(true);
    }
    static byte[] LinesBytes(IEnumerable<string> rows){
        return Encoding.UTF8.GetBytes(String.Join(Environment.NewLine,rows)+Environment.NewLine);
    }
    static void SaveSelection(Item[] items){
        using(var record=Reserve(Memory))
        using(var details=Reserve(Details))SaveHeld(items,record,details);
    }
    static void SaveHeld(Item[] items,FileStream record,FileStream details){
        var bytes=LinesBytes(new[]{Game,Fingerprint(Engine.Active(Game))}.Concat(items.Select(i=>i.Key)));
        var lines=new List<string>();
        using(var h=SHA256.Create())lines.Add(Hex(h.ComputeHash(bytes)));
        foreach(var m in items){
            var keys=m.ReviewedTargets??m.Entries.Keys.ToArray();
            lines.Add(String.Join("\t",m.Key,TargetsHash(keys),m.Hash??"",m.ReviewedTime.ToString(),m.PreviewStamp??""));
        }
        Store(record,bytes);
        Store(details,LinesBytes(lines));
    }
    static Dictionary<string,string[]> ReadDetails(out bool busy){
        busy=false;
        var result=new Dictionary<string,string[]>(CI);
        try{
            if(!File.Exists(Details)||Link(Details)||new FileInfo(Details).Length>8388608)return result;
            var rows=Lines(Details);
            if(rows.Length==0||rows[0]!=Digest(Memory))return result;
            foreach(var line in rows.Skip(1)){
                var entry=line.Split('\t');
                if((entry.Length!=4&&entry.Length!=5)||entry[1].Length!=64||result.ContainsKey(entry[0])){
                    result.Clear();break;
                }
                result.Add(entry[0],entry);
            }
        }catch(FileNotFoundException){result.Clear();}
        catch(DirectoryNotFoundException){result.Clear();}
        catch(IOException){busy=true;result.Clear();}
        catch(UnauthorizedAccessException){busy=true;result.Clear();}
        return result;
    }
    static bool MatchesInstall(Item row,string[] saved){
        if(row.EmptyImport||row.ReviewRequired)return false;
        if(row.Targets!=null&&saved[1]!=TargetsHash(row.Targets))return false;
        if(saved[2].Length==0)
            return Directory.Exists(row.Path)&&saved.Length==5&&saved[4]!=""&&row.PreviewStamp==saved[4];
        if(!File.Exists(row.Path))return false;
        if(row.PreviewHash!=null)return row.PreviewHash==saved[2];
        // Older records did not record size or directory members. A file can
        // still be verified from its full saved digest. Never trust time alone.
        return (saved.Length==5&&saved[4]!=""&&saved[4]==row.PreviewStamp)||Digest(row.Path)==saved[2];
    }
    // Old records do not identify their inputs. A small, direct-copy ZIP
    // can be recognized from the actual installed bytes, never the name alone.
    static bool MatchesDirectCopy(Item row,Dictionary<string,string> active){
        if(row.PreviewHash==null||row.Targets==null||row.Targets.Length!=1||row.ReviewRequired||
            !CI.Equals(Path.GetExtension(row.Path),".zip"))return false;
        string expected;
        if(!active.TryGetValue(row.Targets[0],out expected))return false;
        try{
            var index=Intake.Index(row.Path,row.Variant);
            string name;
            if(index.Count!=1||!index.TryGetValue(row.Targets[0],out name))return false;
            using(var stream=Intake.Input(row.Path))
            using(var archive=new System.IO.Compression.ZipArchive(stream,System.IO.Compression.ZipArchiveMode.Read)){
                var entry=archive.GetEntry(name);
                if(entry==null||entry.Length>ScanLimit)return false;
                using(var f=entry.Open())
                using(var h=SHA256.Create())return Hex(h.ComputeHash(f))==expected;
            }
        }catch(InvalidDataException){return false;}
    }
    static void ApplyCatalogSelection(Item item,Record cat){
        if(cat!=null){
            item.IncludesSquad=HasLook(cat)&&cat.Ops[4]=="0";
            if(item.IncludesSquad && cat.Ops[3]=="0")
                for(int i=0;i<3;i++)if(cat.Ops[i]!="0")item.OutfitSlots|=1<<i;
        }
        if(cat!=null&&cat.Ops[3]!="0"){
            item.WeaponSet=true;
            item.IncludesSquad=cat.Ops[4]!="0"||cat.Ops.Take(3).Any(v=>v!="0");
        }
    }
    // At startup an offline archive has no previous UI row. Restore only the
    // selection rules for a verified catalog match. Keep the source unavailable.
    static void OfflineSelection(Item item,string[] saved){
        if(saved==null||saved[2].Length!=64||item.Variant!=null)return;
        ApplyCatalogSelection(item,All.FirstOrDefault(r=>r.Sha==saved[2]));
    }
    static void RestoreBadges(List<Item> rows,HashSet<string> prior,Dictionary<string,string> active,Dictionary<string,string[]> details){
        if(prior.Count==0)return;
        var bySource=rows.ToLookup(r=>r.Path,CI);
        foreach(var key in prior){
            int sep=key.IndexOf('|');
            string path=sep<0?key:key.Substring(0,sep);
            string option=sep<0?null:key.Substring(sep+1);
            string[] saved;
            bool verified=details.TryGetValue(key,out saved);
            var group=bySource[path];
            var match=group.FirstOrDefault(r=>CI.Equals(r.Key,key));
            if(match!=null){
                if(match.Unavailable){OfflineSelection(match,saved);continue;}
                try{
                    if(!verified&&MatchesDirectCopy(match,active))continue;
                    if(verified&&MatchesInstall(match,saved)){
                        if(saved[2].Length!=0)match.InstalledHash=saved[2];
                        continue;
                    }
                }
                catch(IOException){match.Unavailable=true;match.Detail="Close the file and click Refresh.";continue;}
                catch(UnauthorizedAccessException){match.Unavailable=true;match.Detail="Check file access and click Refresh.";continue;}
                match.Active=false;
                match.ReviewRequired=true;
                match.Detail=verified?"Source changed. Review this replacement before selecting it.":"Source unverified. Check the selected version before installing.";
            }
            if(!group.Any()){
                // A removed auto-discovered mod is still installed until replaced.
                var offline=new Item{Key=key,Path=path,Variant=option,Title=option??Path.GetFileName(path),
                    Active=true,Unavailable=true,Detail="Unavailable. Reconnect the source and click Refresh."};
                OfflineSelection(offline,saved);
                rows.Add(offline);
                continue;
            }
            if(match==null)foreach(var choice in group.Where(x=>!x.Active))choice.ReviewRequired=true;
            rows.Add(new Item{Key=key+"|<installed>",Path=path,Variant=option,Active=true,Unavailable=true,
                PreviousInstall=true,Title=(option??Path.GetFileNameWithoutExtension(path))+(verified?" (previous version)":" (previous version, source unverified)"),
                Detail=verified?"Installed files remain active. Restore the original source or select a replacement.":"Installed files remain active. Close other programs and refresh, or select the source again."});
        }
    }
    // Treat saved path spellings just as Scan does. Leave damaged records
    // alone and commit only if no other window has rewritten the library.
    static void WriteLibrary(string path,string[] expected,string[] next,bool ensureFile=false){
        string[] current;
        if(!TryLines(path,out current)||!expected.SequenceEqual(current))
            throw new IOException(Path.GetFileName(path)+" changed or is locked. Click Refresh before retrying.");
        if(expected.SequenceEqual(next)&&(!ensureFile||File.Exists(path)))return;
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllLines(tmp,next);
            if(File.Exists(path)){
                if(Link(path)||(File.GetAttributes(path)&FileAttributes.ReadOnly)!=0)
                    throw new IOException(Path.GetFileName(path)+" is read-only. Check file access and click Refresh.");
                File.Replace(tmp,path,null);
            }else File.Move(tmp,path);
        }finally{
            try{File.Delete(tmp);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    internal static void Forget(string path,SelectionState expected){
        Engine.Exclusive(()=>{
            if(expected==null||expected.Uncertain)
                throw new IOException("Cannot confirm active mods. Check Installed.txt and click Refresh before forgetting an import.");
            expected.Check(false);
            if(expected.Contains(path))throw new IOException("Uninstall this mod before forgetting it.");
            string saved=Path.Combine(Local,"Library.txt");
            string[] previous;
            if(!TryLines(saved,out previous)||!File.Exists(saved))throw new IOException("Check Library.txt and click Refresh before forgetting an import.");
            var next=previous.Where(raw=>{
                string normalized;
                return !SourcePath(raw,out normalized)||!CI.Equals(normalized,path);
            }).ToArray();
            // Otherwise a missing or locked primary could resurrect a forgotten
            // entry. Commit the fallback first under the same deployment lock.
            string cache=RecoveryList(Path.Combine(Local,"Library.lastgood.txt"));
            string[] oldCache;
            if(!TryLines(cache,out oldCache))
                throw new IOException("Close programs using Library.lastgood.txt and click Refresh before forgetting an import.");
            WriteLibrary(cache,oldCache,RecoveryPaths(next,oldCache,path));
            try{WriteLibrary(saved,previous,next);}
            catch{
                CacheLibrary(cache,oldCache);
                throw;
            }
            return true;
        });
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
    internal static bool LibraryUnsaved,RecordBusy,UnknownSelection;
    internal static string ScanNotice="";
    internal static bool LibraryUnavailable;
    internal static HashSet<string> ObservedImports=new HashSet<string>(CI);
    internal static HashSet<string> SavedImports=new HashSet<string>(CI);
    internal static SelectionState AtScan;
    // Retain the state shown by this window. A different loader can finish an
    // install or restore while the confirmation dialog or staging is open.
    internal sealed class SelectionState {
        readonly string[] record;
        readonly string journal;
        readonly bool busy;
        internal readonly string RetryNotice;
        internal readonly bool Uncertain;
        internal SelectionState(string[] lines,string fingerprint,bool locked,bool uncertain,string retry){
            RetryNotice=retry;
            record=lines;journal=fingerprint;busy=locked;Uncertain=uncertain;
        }
        internal bool Contains(string path){
            return record.Length>2&&CI.Equals(record[0],Game)&&record.Skip(2).Any(k=>CI.Equals(path,SourceOf(k)));
        }
        internal void Check(bool restoring,FileStream held=null){
            if(journal!=Fingerprint(Engine.Active(Game)))
                throw new IOException("The installed setup changed. Click Refresh and review the current setup.");
            // Restore must remain possible with a locked or broken record.
            if(restoring&&busy)return;
            if(!restoring&&RetryNotice!=null)throw new IOException(RetryNotice);
            string[] current;
            if(held!=null){
                held.Position=0;
                var lines=new List<string>();
                using(var reader=new StreamReader(held,Encoding.UTF8,true,1024,true)){
                    string line;
                    while((line=reader.ReadLine())!=null)lines.Add(line);
                }
                current=lines.ToArray();
            }else if(busy||!TryLines(Memory,out current)){
                if(restoring)return;
                throw new IOException("Close the program using Installed.txt and click Refresh before continuing.");
            }
            if(!record.SequenceEqual(current))
                throw new IOException("Installed.txt changed. Click Refresh and review your selection again.");
        }
    }
    static bool TryLines(string path,out string[] lines){
        lines=new string[0];
        try{lines=File.ReadAllLines(path);return true;}
        catch(FileNotFoundException){return true;}
        catch(DirectoryNotFoundException){return true;}
        catch(IOException){return false;}
        catch(UnauthorizedAccessException){return false;}
    }
    static bool SourcePath(string raw,out string path){
        path=null;
        if(String.IsNullOrWhiteSpace(raw)||raw.Length<4||!Char.IsLetter(raw[0])||raw[1]!=':'||
           raw[2]!='\\'||raw.IndexOf(':',2)>=0||raw.IndexOfAny(Path.GetInvalidPathChars())>=0||
           raw.IndexOfAny(new[]{'*','?'})>=0)return false;
        try{
            path=Path.GetFullPath(raw).TrimEnd('\\');
            return path.Length>3;
        }catch(ArgumentException){return false;}
        catch(NotSupportedException){return false;}
        catch(PathTooLongException){return false;}
    }
    static string SourceOf(string key){return key.Split('|')[0];}
    static bool ValidKey(string key){
        string path;
        return !key.EndsWith("|",StringComparison.Ordinal)&&SourcePath(SourceOf(key),out path)&&CI.Equals(path,SourceOf(key));
    }
    // A backup in use by another process must not silently become the
    // recovery source for a newer primary. While pending exists it wins.
    static string RecoveryList(string cache){
        return File.Exists(cache+".pending")?cache+".pending":cache;
    }
    static bool CacheLibrary(string cache,string[] paths){
        try{
            string[] old;
            if(File.Exists(cache)&&Link(cache))return false;
            if(!TryLines(cache,out old))return false;
            // An empty pending file supersedes a busy, nonempty fallback.
            WriteLibrary(cache,old,paths,true);
            return true;
        }catch(IOException){return false;}
        catch(UnauthorizedAccessException){return false;}
    }
    // Preserve damaged primary lines in place for repair, but don't copy
    // them over the last usable paths. A valid or empty list is authoritative.
    static string[] RecoveryPaths(string[] primary,string[] previous,string forgotten){
        string normalized;
        if(primary.All(raw=>SourcePath(raw,out normalized)))return primary;
        var result=new List<string>();
        var seen=new HashSet<string>(CI);
        foreach(string raw in primary.Concat(previous)){
            if(SourcePath(raw,out normalized)&&!CI.Equals(normalized,forgotten)&&seen.Add(normalized))
                result.Add(normalized);
        }
        return result.ToArray();
    }
    // Called under the same exclusive lock as the primary write.
    static bool SyncRecoveryList(string cache,string[] paths){
        string pending=cache+".pending";
        string normalized;
        if(paths.Any(raw=>!SourcePath(raw,out normalized))){
            string[] previous;
            if(!TryLines(RecoveryList(cache),out previous))return false;
            paths=RecoveryPaths(paths,previous,null);
        }
        if(!File.Exists(pending)&&CacheLibrary(cache,paths))return true;
        if(!CacheLibrary(pending,paths))return false;
        try{
            if(File.Exists(pending)){
                if(File.Exists(cache)){
                    if(!Link(cache))File.Replace(pending,cache,null);
                }else File.Move(pending,cache);
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return true;
    }
    // Recover only a missing library. An existing empty file is an intentional
    // empty selection. Never replace a library another window just created.
    static bool LoadLibrary(string saved,string cache,List<string> notices,out string[] previous){
        if(!TryLines(saved,out previous))return false;
        if(previous.Length!=0||File.Exists(saved))return true;
        string[] fallback;
        if(!TryLines(RecoveryList(cache),out fallback))return false;
        if(fallback.Length==0)return true;
        try{
            bool recovered=Engine.Exclusive(()=>{
                if(File.Exists(saved))return false;
                string source=RecoveryList(cache);
                if(Link(source)||!TryLines(source,out fallback))throw new IOException("Library cache unavailable.");
                if(fallback.Length==0)return false;
                string tmp=saved+"."+Guid.NewGuid().ToString("N")+".tmp";
                try{
                    File.WriteAllLines(tmp,fallback);
                    File.Move(tmp,saved);
                }finally{
                    try{File.Delete(tmp);}catch(IOException){}catch(UnauthorizedAccessException){}
                }
                return true;
            });
            if(recovered)notices.Add("Restored missing Library.txt from the last saved library. Review the imports.");
            return TryLines(saved,out previous)&&File.Exists(saved);
        }catch(IOException){return false;}
        catch(UnauthorizedAccessException){return false;}
    }
    public static List<Item> Scan(string[] extraPaths,Action<string> status) {
        return ScanPending(extraPaths,status,null);
    }
    internal static List<Item> ScanPending(string[] extraPaths,Action<string> status,HashSet<string> pending) {
        var notices=new List<string>();
        var active=Engine.Active(Game);
        var journal=Fingerprint(active);
        bool hasInstall=active.Count!=0;
        string[] rec;
        RecordBusy=!TryLines(Memory,out rec);
        string retry=RecordBusy?"Installed.txt is unavailable. Close it and click Refresh before installing.":null;
        if(active.Count==0&&rec.Length>2&&CI.Equals(rec[0],Game)){
            // A completed Restore may have been unable to clear a locked
            // selection file. Recheck the journal while holding the record.
            try{
                using(var record=Reserve(Memory))
                    if(Engine.Restored(Game,Memory)){Store(record,new byte[0]);rec=new string[0];}
            }catch(IOException){}
        }
        var prior=new HashSet<string>(CI);
        if(rec.Length>2&&CI.Equals(rec[0],Game)){
            // The earlier engine counted settings it had already handed back
            // to the player. Recognize only a verified historical match.
            if(rec[1]!=Fingerprint(active))active=Engine.LegacyActive(Game);
            if(active.Count!=0&&rec[1]==Fingerprint(active))prior.UnionWith(rec.Skip(2).Where(ValidKey));
        }
        // A direct copy can establish one badge, not completeness of the set.
        // Use one digest-checked snapshot for both the warning and the badges.
        bool detailsBusy=false;
        var details=hasInstall&&!RecordBusy?ReadDetails(out detailsBusy):new Dictionary<string,string[]>(CI);
        // A sharing violation cannot tell us which sources were replaced. Keep
        // pending checkmarks through this scan and verify them on Refresh.
        if(detailsBusy){
            prior.Clear();
            retry="InstalledTargets.tsv is unavailable. Close it and click Refresh before installing.";
        }
        if(retry!=null)notices.Add(retry);
        UnknownSelection=hasInstall&&(prior.Count==0||prior.Count!=rec.Length-2||!prior.SetEquals(details.Keys));
        AtScan=new SelectionState(rec,journal,RecordBusy,retry!=null||UnknownSelection,retry);
        if(UnknownSelection&&retry==null)notices.Add("Mods are active. Installed.txt could not confirm the full selection.");
        var input=new List<string>(extraPaths);
        AddContents(Game,input,true);AddContents(Path.Combine(Game,"Mods"),input,false);
        string saved=Path.Combine(Local,"Library.txt");
        string cache=Path.Combine(Local,"Library.lastgood.txt");
        string[] previous;
        bool readable=LoadLibrary(saved,cache,notices,out previous);
        LibraryUnavailable=!readable;
        if(!readable){
            notices.Add("Library.txt is unavailable. Close it and click Refresh to retry.");
            TryLines(RecoveryList(cache),out previous);
            previous=previous.Concat(prior.Select(SourceOf)).ToArray();
        }
        var savedPaths=new HashSet<string>(CI);
        var requested=new HashSet<string>(extraPaths.Select(v=>v.TrimEnd('\\','/')),CI);
        var rejected=new List<int>();
        for(int i=0;i<previous.Length;i++){
            string path;
            if(SourcePath(previous[i],out path)){
                if(savedPaths.Add(path))input.Add(path);
            }else rejected.Add(i);
        }
        // An install may outlive an unsaved import. Recover only verified
        // active sources that were not already discovered or remembered.
        if(readable&&hasInstall&&!UnknownSelection){
            var known=new HashSet<string>(input,CI);
            foreach(var path in prior.Select(SourceOf)){
                if(!known.Add(path))continue;
                requested.Add(path);
                input.Add(path);
            }
        }
        if(rejected.Count>0)notices.Add("Skipped invalid Library.txt "+(rejected.Count==1?"line ":"lines ")+
            String.Join(", ",rejected.Take(4).Select(i=>(i+1).ToString()))+(rejected.Count>4?" and more.":".")+" Repair the invalid lines. Recovery retains earlier valid imports.");
        ScanNotice=String.Join(" ",notices);
        var unique=new HashSet<string>(CI);var rows=new List<Item>();var extras=new List<string>();
        int direct=input.Count;
        for(int j=0;j<input.Count;j++){
            string p;
            try{p=Path.GetFullPath(input[j]).TrimEnd('\\');}
            catch(ArgumentException){continue;}
            catch(NotSupportedException){continue;}
            catch(PathTooLongException){continue;}
            if(!unique.Add(p))continue;
            bool remember=requested.Contains(p)||savedPaths.Contains(p);
            int start=rows.Count;
            try{
            bool file=File.Exists(p);
            if(!file&&!Directory.Exists(p)){
                // A disconnected drive is not a request to forget an import.
                // A previously validated pending import can go offline before retry.
                if(savedPaths.Contains(p)||(pending!=null&&pending.Contains(p)))
                    KeepUnavailable(p,prior,extras,rows);
                continue;
            }
            if(file&&!Filemod(p)&&!(j<direct&&CI.Equals(Path.GetExtension(p),".exe")))continue;
            if(Link(p)||CI.Equals(p,Game)||CI.Equals(p,Path.Combine(Game,"SRGame")))continue;
            long n=file?new FileInfo(p).Length:0;
            string title=file?Path.GetFileNameWithoutExtension(p):Path.GetFileName(p);
            var cat=All.LastOrDefault(r=>r.Size==n&&r.Name!=""&&CI.Equals(Path.GetFileName(r.Name),Path.GetFileName(p)));
            if(cat!=null)title=cat.Title;
            string kind=file?Path.GetExtension(p).Substring(1).ToUpperInvariant():"Folder";
            var item=new Item{Path=p,Key=p,Title=title,Active=prior.Contains(p),LibraryPack=cat!=null};
            ApplyCatalogSelection(item,cat);
            string previewHash=null;
            if(file && (n<=ScanLimit||n==65283993||n==166329198)){
                item.PreviewHash=previewHash=Digest(p);
                item.Extension=Extras.Classify(previewHash);
                if(item.Extension!=null){item.Title=Extras.Title(item.Extension);item.Targets=Extras.Entries(item.Extension).Keys.ToArray();}
            }
            if(file)item.PreviewStamp=FileStamp(p,previewHash);
            item.Detail=(cat!=null?Category(cat)+"    ·    ":"")+kind+
                (file?"    ·    "+(n>=1073741824?(n/1073741824d).ToString("0.00")+" GB":
                    n>=1048576?(n/1048576d).ToString("0.#")+" MB":(n/1024d).ToString("0.#")+" KB"):"");
            if(j<direct && remember)extras.Add(p);
            const string emptyHint="No supported mod files found. Check the contents and click Refresh.";
            if(file&&n==0){item.EmptyImport=true;item.Detail=emptyHint;rows.Add(item);continue;}
            if(file && n==65283993 && previewHash==MpArchive){
                item.Title=MpName;
                item.Multiplayer=true;
                item.Detail="Campaign   /   11 extra weapons   /   Regular third-person";
                rows.Add(item);continue;
            }
            if(j<direct && cat==null && item.Extension==null){
                string[] variants;
                var variantTargets=new Dictionary<string,string[]>(CI);
                try{
                    variants=kind=="EXE"?new string[0]:Intake.Variants(p,out item.WeaponSet,out item.Full,out item.Targets,out variantTargets);
                    if(!file)item.PreviewStamp=FolderStamp(p);
                    if(kind=="EXE")item.Detail="Installer archive  ·  Data only, no setup execution";
                    item.EmptyImport=kind!="EXE"&&variants.Length==0&&item.Targets!=null&&item.Targets.Length==0;
                    // Preview loose assets with the same short header checks used by Plan.
                    // Do not decompress whole archives on a library refresh.
                    if(!item.EmptyImport&&variants.Length==0&&file&&
                       (kind=="UPK"||kind=="BIK"||kind=="INI"||kind=="INT")){
                        foreach(var target in Intake.Index(p,null).Keys)
                            if(Shade.Allowed(target))Shade.Verify(p,target);
                    }
                    if(item.EmptyImport)item.Detail=emptyHint;
                    else if(item.Full){
                        item.WeaponSet=false;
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
                    else if(item.WeaponSet&&CampaignLayout(item.Targets))item.Detail="Campaign and weapons    ·    "+item.Detail;
                    else if(item.WeaponSet)item.Detail="Weapon set    ·    "+item.Detail;
                    else if(SkinMaps(item.Targets)||FlagLayout(item.Targets)||SquadWithCore(item.Targets)){
                        item.IncludesSquad=true;
                        if(n==1638786757 && CI.Equals(Path.GetFileName(p),"Salem Rios Lugo - DLC1.zip"))
                            item.OutfitSlots=7;
                        item.Detail="Squad maps    ·    "+item.Detail;
                    }
                }
                catch(Exception ex){
                    if(ex is IOException||ex is UnauthorizedAccessException)throw;
                    item.Buttons=ex.Message.StartsWith("Texture mapping detected:");
                    bool installer=ex.Message.StartsWith("Setup program detected:");
                    item.ReviewRequired=!installer&&!item.Buttons;
                    item.Detail=installer?"Installer archive  ·  Data only, no setup execution":
                        item.Buttons?"Texture pack  ·  HUD mapping checked before install":"Review required  ·  "+ex.Message;
                    variants=new string[0];
                }
                if(variants.Length>0){
                    foreach(string variant in variants){
                        string key=p+"|"+variant;
                        bool guns=variant==Intake.StandardWeapons||variant==Intake.TurretWeapons||Intake.Difficulty(variant);
                        string label=guns?System.Text.RegularExpressions.Regex.Replace(title.Split(new[]{" 20"},StringSplitOptions.None)[0].Replace("_"," "),@"-\d+(?:-\d+){2,}(?: \(\d+\))?$","")+"   /   "+variant:variant;
                        bool mini=Intake.CampaignOption(variant);
                        var selected=variantTargets[variant];
                        bool isFull=Intake.Overhaul(selected);
                        bool weapons=!isFull&&Intake.WeaponSet(selected);
                        bool bundled=weapons&&MixedSquad(selected);
                        bool hasSquad=isFull||bundled||SkinMaps(selected)||FlagLayout(selected)||SquadWithCore(selected);
                        rows.Add(new Item{Path=p,Key=key,Variant=variant,PreviewHash=previewHash,PreviewStamp=item.PreviewStamp,Title=label,WeaponSet=weapons,Full=isFull,Bundle=bundled,IncludesSquad=hasSquad,Targets=selected,Detail=mini?"Campaign Mini-Mods    ·    "+(variant==Intake.CampaignAll?"Entire collection":"Select individually"):(guns?variant:title.Replace("_"," "))+"    ·    "+kind+"    ·    Select a variant",Active=prior.Contains(key)});
                    }
                    continue;
                }
            }
            rows.Add(item);
            }catch(Exception ex){
                if(!(ex is IOException||ex is UnauthorizedAccessException))throw;
                rows.RemoveRange(start,rows.Count-start);
                KeepUnavailable(p,prior,extras,rows,remember);
            }
        }
        RestoreBadges(rows,prior,active,details);
        Directory.CreateDirectory(Local);
        LibraryUnsaved=false;
        var updated=extras.Distinct(CI).ToArray();
        if(readable){
            // Preserve damaged lines in place for manual repair. A scan alone
            // must never discard them or reorder the line numbers in the notice.
            if(rejected.Count!=0)updated=previous.Concat(updated.Where(p=>!savedPaths.Contains(p))).ToArray();
            try{
                Engine.Exclusive(()=>{
                    WriteLibrary(saved,previous,updated);
                    if(!SyncRecoveryList(cache,updated))
                        ScanNotice=("Library saved, backup unavailable. Close other programs and click Refresh. "+ScanNotice).Trim();
                    return true;
                });
            }catch(IOException){LibraryUnsaved=true;}
            catch(UnauthorizedAccessException){LibraryUnsaved=true;}
        }
        ObservedImports=savedPaths;
        if(readable&&!LibraryUnsaved)SavedImports=new HashSet<string>(extras,CI);
        return rows.OrderByDescending(x=>extras.Contains(x.Path,CI)).ThenByDescending(x=>x.Active).ToList();
    }
    static string[] Options(Item[] items) {
        var args=new[]{"0","0","0","0","0"};int flags=0;
        foreach(var m in items.Where(x=>x.Recipe!=null)){
            for(int i=0;i<4;i++){
                string opt=m.Recipe.Ops[i];if(opt=="0")continue;
                if(args[i]!="0"&&args[i]!=opt)throw Conflict("Two selections change "+Slots[i]+". Choose one "+(i==3?"weapon preset.":"look for this character."),
                    items.Where(candidate=>candidate.Recipe!=null&&candidate.Recipe.Ops[i]!="0"));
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
        RuntimeIntegrity.Verify();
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
        item.Source=item.Path;item.DataHash=null;item.FolderHashes=null;item.Buttons=false;
        item.Multiplayer=item.Hash==MpArchive;
        if(item.Multiplayer){
            // The original has an appended table, two mutually exclusive cameras
            // and unrelated co-op loadouts. Port only its regular campaign edits.
            return MpDefaults.Keys.Select(k=>"Config/"+k).Concat(new[]{"CookedPCConsole/SRGame.upk","CookedPCConsole/Startup_INT.upk"})
                .ToDictionary(k=>k,k=>MpName,CI);
        }
        if(item.Extension!=null)return Extras.Entries(item.Extension);
        if(!CI.Equals(Path.GetExtension(item.Path),".exe")||item.Hash==null){
            try{
                var entries=Intake.Inspect(item.Path,item.Variant,out item.Bytes);
                if(Directory.Exists(item.Path))
                    item.FolderHashes=entries.ToDictionary(k=>k.Key,k=>{
                        string file=Path.Combine(item.Path,k.Value);
                        using(var input=Intake.Input(file))return DigestStream(input,file,null);
                    },CI);
                return entries;
            }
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
        if(CanMerge && ((a.Full&&WeaponLayer(b))||(b.Full&&WeaponLayer(a))) &&
           (CI.Equals(key,"Localization/INT/SRGame.int")||CI.Equals(key,"Generated/INT/SRGame.int")))return true;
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
    // Field Conditions now ships both default and generated config files.
    // Match the campaign footprint independently of its ZIP or folder name.
    static bool ConfiguredCampaign(Item m){
        if(!m.Full)return false;
        var keys=m.Entries.Keys;
        return keys.Contains("Config/DefaultPawn.ini")&&CampaignLayout(keys.Where(k=>
            !(k.EndsWith(".ini",StringComparison.OrdinalIgnoreCase)&&
             (k.StartsWith("Config/",StringComparison.OrdinalIgnoreCase)||
              k.StartsWith("Generated/Config/",StringComparison.OrdinalIgnoreCase)))));
    }
    static bool FlagMaps(Item m){
        if(m.Full||m.Recipe!=null||m.Extension!=null||m.Entries==null)return false;
        return FlagLayout(m.Entries.Keys);
    }
    static bool FlagLayout(IEnumerable<string> targets){
        if(targets==null)return false;
        var paths=new HashSet<string>(targets,CI);
        if(!paths.Remove("PCConsoleTOC.txt"))return false;
        int before=paths.Count;
        foreach(string role in new[]{"Walker","Adams","Lugo"})paths.Remove("CookedPCConsole/Field"+role+".tfc");
        return paths.Count<before&&SkinMaps(paths)&&paths.All(k=>
            k.StartsWith("DLC/PCConsole/DLC1/",StringComparison.OrdinalIgnoreCase)&&
            k.EndsWith("_P.upk",StringComparison.OrdinalIgnoreCase));
    }
    static bool Squad(Item item){
        if(item.Full||item.Extension!=null||item.WeaponSet||item.Multiplayer)return false;
        if(item.Recipe==null)return SkinMaps(item.Entries.Keys)||FlagMaps(item);
        return item.Recipe.Ops[3]=="0"&&item.Recipe.Ops[4]=="0"&&item.Recipe.Ops.Take(3).Any(v=>v!="0");
    }
    // Gameplay builds include a HUD, localization and weapon edits. Keep
    // weapon-set exclusivity, but identify campaign packages by their content
    // layout, even when the archive is renamed or supplied as a folder.
    static bool CampaignLayout(IEnumerable<string> paths){
        if(paths==null)return false;
        var keys=new HashSet<string>(paths,CI);
        if(!keys.Contains(CorePath)||!keys.Contains(HudPath)||!keys.Contains("Localization/INT/SRGame.int")
           ||keys.Any(k=>!IsPackage(k)&&!CI.Equals(k,"Localization/INT/SRGame.int")))return false;
        var names=new HashSet<string>(keys.Select(k=>Path.GetFileName(k)),CI);
        return names.Contains("YGAMEINFO_SP_CONTENT_SF.upk")&&names.Contains("SP_Atrium01_01_K.upk")
            &&names.Contains("SP_CityGate01_02_K.upk")&&names.Contains("SP_Atrium01_P.upk")
            &&names.Contains("SP_Bridge_P.upk")&&names.Any(k=>k.StartsWith("AIFeedback_",StringComparison.OrdinalIgnoreCase));
    }
    static bool CampaignBuild(Item m){return m.ExternalWeapons&&CampaignLayout(m.Entries.Keys);}
    static bool WeaponLayer(Item item){return item.WeaponSet&&!item.Full&&!item.Multiplayer;}
    static string Shortage(long bytes){
        if(bytes<1073741824L)return ((bytes+1048575L)/1048576L)+" MiB";
        return (Math.Ceiling(bytes/1073741824m*100m)/100m).ToString("0.00")+" GiB";
    }
    static Item[] StagedItems(Item[] items){
        return items.Where(i=>!CoveredPreset(i,items)).ToArray();
    }
    static string Space(Item[] items){
        items=StagedItems(items);
        long n=items.Sum(m=>m.Bytes);
        if(items.Any(m=>m.Full)&&(items.Any(Squad)||items.Any(ModelLayer)||items.Any(OverhaulExtra)))n+=3L*1024*1024*1024;
        if(items.Any(m=>m.Full)&&items.Any(m=>WeaponLayer(m)||m.Multiplayer)){
            // Keep the verified base for Skip while editing private copies.
            var affected=new HashSet<string>(items.Where(WeaponLayer).SelectMany(m=>m.Entries.Keys)
                .Select(k=>Path.GetFileName(k)),CI){"SRGame.upk","Startup_INT.upk","YGAMEINFO_OFFLINE_CONTENT_SF.upk"};
            n+=768L*1024*1024+items.Where(WeaponLayer).Sum(m=>m.Bytes)+
                items.Where(m=>m.Full).SelectMany(m=>m.Entries.Keys).Where(k=>IsPackage(k)&&affected.Contains(Path.GetFileName(k))).LongCount()*32L*1024*1024;
        }
        long spare=1024L*1024*1024;
        long free=new DriveInfo(Path.GetPathRoot(Local)).AvailableFreeSpace;
        if(n+spare>free)throw new IOException("There is not enough space on "+Path.GetPathRoot(Local)+
            " to stage this selection. Free at least "+Shortage(n+spare-free)+" and retry. No game files changed.");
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
            if(item.PreviousInstall)
                throw Conflict(item.Title+" is installed from an older source. Restore the original file or select a replacement.",new[]{item});
            if(item.Unavailable||(!File.Exists(item.Path)&&!Directory.Exists(item.Path)))
                throw Conflict(item.Title+" is unavailable. Reconnect the source and click Refresh.",new[]{item});
            try{
                item.ReviewedTime=File.GetLastWriteTimeUtc(item.Path).Ticks;
                item.Hash=File.Exists(item.Path)?Digest(item.Path,status):null;
            }
            catch(IOException e){throw Unavailable(item,e);}
            catch(UnauthorizedAccessException e){throw Unavailable(item,e);}
            string preview=item.Extension;
            item.Extension=Extras.Classify(item.Hash);
            if(item.Extension!=null)item.Title=Extras.Title(item.Extension);
            else if(preview!=null)item.Title=Path.GetFileNameWithoutExtension(item.Path);
            item.Recipe=item.Extension==null?All.FirstOrDefault(r=>r.Sha==item.Hash):null;
            try{item.Entries=ReadMod(item);}
            catch(InvalidDataException ex){throw Conflict(item.Title+"\r\n"+ex.Message,new[]{item},ex);}
            catch(IOException e){throw Unavailable(item,e);}
            catch(UnauthorizedAccessException e){throw Unavailable(item,e);}
            item.ReviewedTargets=item.Entries.Keys.ToArray();
            if(item.Targets!=null&&!new HashSet<string>(item.Targets,CI).SetEquals(item.ReviewedTargets)){
                string removed=item.Targets.Except(item.ReviewedTargets,CI).FirstOrDefault();
                string added=item.ReviewedTargets.Except(item.Targets,CI).FirstOrDefault();
                throw Conflict(item.Title+" has changed since selection."+
                    (removed==null?"":"\r\nNo longer included: "+removed)+
                    (added==null?"":"\r\nNew destination: "+added)+
                    "\r\nClick Refresh and review the updated files.",new[]{item});
            }
            string currentStamp;
            try{currentStamp=item.Hash==null?FolderStamp(item.Path):FileStamp(item.Path,item.Hash);}
            catch(IOException e){throw Unavailable(item,e);}
            catch(UnauthorizedAccessException e){throw Unavailable(item,e);}
            if((item.PreviewStamp!=null&&item.PreviewStamp!=currentStamp)||
                (item.PreviewHash!=null&&item.Hash!=item.PreviewHash)||
                (item.InstalledHash!=null&&item.Hash!=item.InstalledHash))
                throw Conflict(item.Title+" has changed since selection. Click Refresh and review the updated files.",new[]{item});
            item.PreviewStamp=currentStamp;
            if(item.FolderHashes!=null){
                string stamp=Fingerprint(item.FolderHashes);
                item.Recipe=All.FirstOrDefault(r=>r.Size==-1 && r.Sha==stamp);
            }
            item.Full=Intake.Overhaul(item.Entries.Keys);
            item.Translation=!item.Full&&!CampaignLayout(item.Entries.Keys)&&!Intake.CampaignOption(item.Variant)&&(item.Entries.Keys.Any(Intake.Translation)||item.Entries.Keys.Any(x=>x.EndsWith("_LOC_INT.upk",StringComparison.OrdinalIgnoreCase)));
            item.ExternalWeapons=!item.Full&&!item.Multiplayer&&item.Recipe==null&&Intake.WeaponSet(item.Entries.Keys);
            item.WeaponSet=item.ExternalWeapons||item.Recipe!=null&&item.Recipe.Ops[3]!="0";
            item.Bundle=item.ExternalWeapons&&!item.Full&&MixedSquad(item.Entries.Keys);
            if(item.Bundle||item.Hash==Trio)item.IncludesSquad=true;
            if(batch!=null)batch.Index.Add(item,new Dictionary<string,string>(item.Entries,CI));
        }
        // A file's identity is known only after inspection. Use that same set
        // for conflict prompts, retries, the confirmation count and Installed.txt.
        items=DistinctMods(items);
        if(batch!=null)batch.Items=items;
        if(items.Any(m=>WholeMW.Contains(m.Hash))){
            var competing=items.Where(m=>WholeMW.Contains(m.Hash)||m.Hash==Trio||m.Recipe!=null&&Squad(m)).ToArray();
            if(competing.Length>1)
                throw Conflict("The MW whole squad replaces Walker, Adams and Lugo. Choose which squad replacement to skip.",competing);
        }
        var sliders=items.Where(m=>Extras.Scope(m.Extension)=="Slider").ToArray();
        if(sliders.Length>1)throw Conflict("Choose one FOV slider. Skip the slider you want to leave out.",sliders);
        var cameras=items.Where(m=>m.Hash==Fps90||Intake.FpsOption(m.Variant)).ToArray();
        if(cameras.Length>1)throw Conflict("Select one first-person camera and field of view.",cameras);
        var campaign=items.Where(m=>Intake.CampaignOption(m.Variant)).GroupBy(m=>m.Hash??m.Path,CI)
            .FirstOrDefault(g=>g.Count()>1&&g.Any(m=>m.Variant==Intake.CampaignAll));
        if(campaign!=null)throw Conflict("Choose the entire campaign collection or the individual chapters and voices.",campaign);
        var packs=items.Where(m=>m.Full).ToArray();
        int replacements=0;
        if(packs.Length>1)throw Conflict("Select one full overhaul at a time. Each supplies its own game and co-op packages.",packs);
        if(packs.Length==0&&items.Any(CampaignBuild)&&items.Any(FlagMaps)&&items.Count(Squad)>1)
            throw Conflict("Select one fitted squad for the campaign.",items.Where(Squad));
        if(packs.Length==1){
            var pack=packs[0];
            bool textures=Intake.TextureOverhaul(pack.Entries.Keys);
            bool configured=ConfiguredCampaign(pack);
            foreach(var flags in items.Where(FlagMaps))
                if(!configured||!flags.Entries.Keys.Where(IsPackage).All(pack.Entries.ContainsKey))
                    throw Conflict("These squad flags need matching Field Conditions missions.",new[]{pack,flags});
            var models=items.Where(Squad).ToArray();
            if(items.Count(m=>ModelLayer(m)&&m.Hash!=Trio)>1)
                throw Conflict("Choose one enemy model set for this overhaul.",items.Where(m=>ModelLayer(m)&&m.Hash!=Trio));
            if(items.Any(m=>m.Hash==Trio)&&(models.Length!=0||items.Any(m=>WeaponLayer(m)&&m.IncludesSquad)))
                throw Conflict("Salem, Rios and Lugo occupy all three squad slots.",items.Where(m=>m.Hash==Trio||Squad(m)||WeaponLayer(m)&&m.IncludesSquad));
            if(models.Length>1&&models.Any(m=>m.Recipe==null))
                throw Conflict("Choose one imported squad pack or separate character looks for this overhaul.",models);
            foreach(var part in items.Where(m=>m!=pack)){
                if(OverhaulCore(part)||((textures||configured)&&part.Hash==MyMix))continue;
                if(part.Buttons||models.Contains(part)||part.Multiplayer||WeaponLayer(part)||ModelLayer(part))continue;
                if(part.Extension==Extras.Fast){pack.Entries.Remove("Splash/PC/Splash.bmp");continue;}
                if(part.Entries.Keys.All(k=>Intake.Media(k)&&k.StartsWith("Movies/",StringComparison.Ordinal))){
                    foreach(string key in part.Entries.Keys)if(pack.Entries.Remove(key))replacements++;
                    continue;
                }
                if(part.Recipe!=null||part.Entries.Keys.Any(k=>pack.Entries.ContainsKey(k)
                   ||(IsPackage(k)&&pack.Entries.Keys.Any(p=>CI.Equals(Path.GetFileName(p),Path.GetFileName(k))))))
                    throw Conflict(pack.Title+" and "+part.Title+" have overlapping changes outside the supported overhaul layers.",new[]{pack,part});
            }
        }
        var difficulties=items.Where(x=>x.Variant!=null).GroupBy(x=>x.Hash??x.Path,CI)
            .FirstOrDefault(g=>g.Count()>1 && g.Any(m=>Intake.Difficulty(m.Variant)));
        if(difficulties!=null)throw Conflict("Choose one difficulty option. Each includes the main settings.",difficulties);
        var buttons=items.Where(m=>m.Buttons).ToArray();
        if(buttons.Length>1)throw Conflict("Choose one set of controller buttons.",buttons);
        var mixed=items.Where(m=>m.Bundle).ToArray();
        if(mixed.Length>1)throw Conflict("Choose one combined squad and weapon pack. You can also select a separate weapon set.",mixed);
        var weaponSets=items.Where(m=>m.WeaponSet&&!m.Bundle).ToArray();
        if(weaponSets.Length>1&&(weaponSets.Any(m=>m.ExternalWeapons)||weaponSets.Select(m=>m.Recipe.Ops[3]).Distinct().Count()>1))
            throw Conflict("These selections replace the same weapons.\r\n\r\n"+String.Join("\r\n",weaponSets.Select(m=>m.Title))+
                "\r\n\r\nSelect one weapon set. Keep the overhaul, MP Guns and compatible looks checked.",weaponSets);
        Options(items);
        var combined=items.Where(m=>HasLook(m.Recipe)&&m.Recipe.Ops[3]!="0").ToArray();
        if(combined.Length>1)throw Conflict("Select one combined squad and weapon preset.",combined);
        var seen=new Dictionary<string,Item>(CI);
        foreach(var m in items)foreach(string f in m.Entries.Keys) {
            Item prior;
            if(seen.TryGetValue(f,out prior)){
                if(CanMix(m,prior,f))continue;
                if(m.Recipe==null||prior.Recipe==null||!CanMerge)
                 throw Conflict(m.Title+" and "+prior.Title+" both replace "+Path.GetFileName(f)+". These files cannot be merged automatically. Choose one.",new[]{m,prior});
            }else seen[f]=m;
        }
        string summary=String.Join("\r\n",items.Take(8).Select(i=>batch==null?Label(i,items):batch.Name(i)));
        if(items.Length>8)summary+="\r\nPlus "+(items.Length-8)+" more.";
        if(items.Any(i=>CoveredPreset(i,items)))summary+="\r\nThe matching weapon preset is already in the squad pack. It will be installed once.";
        if(items.Any(i=>i.Hash==Trio))summary+="\r\nSalem, Rios and Lugo use all three squad slots. Their armour and headgear will be kept when combining compatible packs.";
        if(items.Any(i=>i.Hash==SquadTextures||i.Hash==GunTextures)&&items.Length>1)
            summary+="\r\nReplacement models keep their own textures. The original 4K packs supply the remaining details.";
        if(weaponSets.Length==1&&CampaignBuild(weaponSets[0])&&packs.Any(m=>Intake.TextureOverhaul(m.Entries.Keys)))
            summary+="\r\nCampaign scripts and events stay in place. High-resolution textures apply to compatible assets. Selected squad models take priority over campaign outfits.";
        else if(weaponSets.Length==1&&!weaponSets[0].Active)summary+="\r\nWeapon set for this install: "+weaponSets[0].Title+". This replaces any previously installed weapon set.";
        if(mixed.Length==1&&weaponSets.Length==1)summary+="\r\nThe separate weapon pack takes priority over bundled weapons. Shared packages will be checked against the original game.";
        bool labels=items.Any(m=>m.Entries.ContainsKey("Localization/INT/SRGame.int") || (m.Recipe!=null && m.Recipe.Ops[3]!="0"));
        var paths=items.SelectMany(m=>m.Entries.Keys).ToArray();
        if(packs.Length!=0)summary+="\r\nThe overhaul is installed first. Selected models and weapons take priority over its matching assets. Unchecked mods will be removed from the active set.";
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
        if(StagedItems(items).Sum(m=>m.Bytes)>1073741824L)summary+="\r\n"+space;
        if(items.Any(x=>x.Multiplayer))summary+="\r\nAdds 11 multiplayer weapons to campaign pickups and enemy loadouts. Keeps the selected weapon set and camera.";
        if(items.Any(x=>x.Buttons))summary+="\r\nButton textures will be added to the selected HUD.";
        if(items.Any(m=>m.Entries.Keys.Any(k=>Intake.DlcPackage(k)&&CI.Equals(Path.GetFileName(k),"SRGame.upk"))&&
                       m.Entries.Keys.Any(k=>CI.Equals(Path.GetFileName(k),"MenuMusic01.upk"))))
            summary+=UsesStartupCore(items)
                ? "\r\nThe selected gameplay changes and pause music share one backed-up SRGame.upk in CookedPCConsole. Separate soundtrack maps stay in DLC1."
                : "\r\nThe soundtrack goes in DLC1. The original CookedPCConsole core will be kept or restored.";
        if(packs.Length==0&&paths.Where(IsPackage).GroupBy(p=>Path.GetFileName(p),CI).Any(g=>g.Count()>1))
            summary+="\r\nShared packages will be checked for compatible edits before any game files change.";
        if(items.Any(m=>m.Translation))summary+="\r\nLanguage data will be installed in SRGame. No installer programs will run.";
        if(paths.Any(p=>CI.Equals(p,"Binaries/Win32/d3d9.dll")))
            summary+="\r\n\r\nReShade includes d3d9.dll. The game will load this code on startup. Install only if you trust the source.";
        if(paths.Any(Shade.Allowed))summary+="\r\nReShade files go beside SpecOpsTheLine.exe in Binaries\\Win32.";
        if(paths.Any(p=>Intake.WeaponConfig(p)||Intake.Settings(p)))summary+=packs.Length!=0&&items.Any(m=>m.Multiplayer||WeaponLayer(m))
            ?"\r\nCampaign loadouts and weapon settings will be merged with the overhaul. The originals will be backed up."
            :"\r\nThe selected game settings will replace the corresponding INIs. The originals will be backed up.";
        if(batch==null?UnknownSelection:batch.Uncertain)summary="Warning! Mods are active, but Installed.txt could not confirm all of them. "+
            "Installing will deactivate any current mods outside your selection. Check every choice before continuing.\r\n\r\n"+summary;
        return summary+"\r\n\r\nThe loader will combine these choices and back up the previous setup."+
            (items.Any(m=>m.Extension==Extras.Fast)?" Fast Launch moves the nine intro movies and splash to backup. Restore puts them back.":"")+
            (items.Any(m=>m.Extension=="Updates")?" The update check patch applies to Engine.upk.":"")+
            (items.Any(m=>Extras.Scope(m.Extension)=="Slider")?" The FOV slider uses BranchEngine.ini and FOVMod.upk.":"")+
            (labels?" It will update English weapon labels in the game and the generated profile.":"")+" Close the game first.";
    }
    static Item[] DistinctMods(Item[] items){
        var seen=new HashSet<string>(CI);
        // Loose files can have the same bytes but install under different names.
        return items.Where(i=>{
            string source=i.Hash;
            if(source==null&&i.FolderHashes!=null)source="folder:"+Fingerprint(i.FolderHashes);
            if(source==null&&i.Buttons&&i.DataHash!=null)source="buttons:"+i.DataHash;
            string targets=i.Entries==null?"":String.Join("\n",i.Entries.Keys.OrderBy(k=>k,CI));
            return seen.Add((source??i.Path)+"|"+i.Variant+"|"+targets);
        }).ToArray();
    }
    static InvalidDataException Unavailable(Item item,Exception cause){
        return Conflict(item.Title+" could not be read. Check the source and click Refresh.",new[]{item},cause);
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
    static readonly object Contributors=new object();
    static InvalidDataException Conflict(string reason,IEnumerable<Item> items,Exception inner=null){
        var error=new InvalidDataException(reason,inner);
        error.Data[Contributors]=items.Distinct().ToArray();
        return error;
    }
    // Track what actually went into each file during this attempt. The same
    // package may also be targeted by a later step which hasn't run yet.
    sealed class Sources {
        readonly Dictionary<string,HashSet<Item>> owners=new Dictionary<string,HashSet<Item>>(CI);
        internal HashSet<Item> At(string path){
            HashSet<Item> set;
            if(!owners.TryGetValue(path,out set))owners[path]=set=new HashSet<Item>();
            return set;
        }
        internal void Record(string layer,Item item){
                foreach(var key in item.Entries.Keys)
                At(Path.Combine(layer,"SRGame",key.Replace('/','\\'))).Add(item);
        }
        internal Item[] From(IEnumerable<string> files){
            return files.SelectMany(f=>At(f)).Distinct().ToArray();
        }
    }
    static InvalidDataException MergeError(InvalidDataException error,Dictionary<string,Item[][]> jobs){
        // The helper can identify the exact conflicting inputs by their zero-based
        // indices in this job. Older errors identify only the package.
        string reason=error.Message;
        var prefix=System.Text.RegularExpressions.Regex.Match(reason,@"^\[parts=([0-9]+(?:,[0-9]+)*)\]\s*");
        reason=reason.Substring(prefix.Length);
        int sep=reason.IndexOf(" - ",StringComparison.Ordinal);
        Item[][] parts;
        if(sep<=0||!jobs.TryGetValue(reason.Substring(0,sep),out parts))return error;
        if(prefix.Success){
            var selected=new List<Item[]>();
            foreach(string value in prefix.Groups[1].Value.Split(',')){
                int i;
                if(!int.TryParse(value,out i)||i<0||i>=parts.Length||parts[i].Length==0){selected.Clear();break;}
                selected.Add(parts[i]);
            }
            if(selected.Count!=0)parts=selected.ToArray();
        }
        return Conflict(reason,parts.SelectMany(group=>group),error);
    }
    // UPK identity is independent of folders. Keep raw imports separate until
    // all compiled models, language and weapon changes have been prepared.
    static void Overlay(string root,List<string> layers,HashSet<string> startup,Action<string> status,Sources sources,string bundleLayer=null){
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
        var inputs=new Dictionary<string,Item[][]>(CI);
        var settings=new List<string>();
        var settingTargets=new List<string>();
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
                sources.At(target).UnionWith(sources.At(files[0]));
                if(!CI.Equals(files[0],target))File.Move(files[0],target);
                continue;
            }
            var groups=files.GroupBy(f=>Digest(f),CI).ToArray();
            var unique=groups.Select(g=>g.First()).ToArray();
            if(IsPackage(rel)){
                if(unique.Length>1)inputs.Add(Path.GetFileName(rel),groups.Select(g=>sources.From(g)).ToArray());
            }
            sources.At(target).UnionWith(sources.From(files));
            if(unique.Length==1){
                if(!File.Exists(target)) File.Move(unique[0],target);
            }else{
                bool ini=Intake.Settings(rel.Replace('\\','/'))||Intake.WeaponConfig(rel.Replace('\\','/'));
                if(!IsPackage(rel)&&!ini)throw Conflict("Both mods change "+rel+". Choose one of these settings.",sources.At(target));
                if(ini)settingTargets.Add(target);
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
            try{ReportTool(status,"Merging packages","overlay_merge.py",request);}
            catch(InvalidDataException error){throw MergeError(error,inputs);}
        }
        if(settings.Count!=0){
            status("Combining game settings");
            var request=Path.Combine(root,"ini.json");
            // One private job per destination. Even a helper error without a
            // filename now identifies only the inputs to that particular file.
            for(int i=0;i<settings.Count;i++){
                var target=settingTargets[i];
                File.WriteAllText(request,"["+settings[i]+"]",new UTF8Encoding(false));
                try{DataTool("ini_merge.py",request);}
                catch(InvalidDataException e){
                    throw Conflict(Path.GetFileName(target)+" - "+e.Message,sources.At(target),e);
                }
            }
        }
        // Only the private scratch tree is changed. Engine verifies the complete
        // selection before it starts a transaction against the actual game.
        foreach(var file in cleanup)if(File.Exists(file))File.Delete(file);
    }
    const string Heavy="12130d0f5dbb9061b8ed14ff5a6735cb45e8bc14954c1d285074f6ac5cfaf87c";
    const string VolumeFive="059bae3aa7519e0b9b9ccec527fc25e8c388ce6fd4521a05c155836fe4cc43e2";
    const string Fps90="fe995c2fe5ab81f57374fb0ad0620b33208a002d97e49f75cfbd092677ca6b1d";
    const string MyMix="652265ad6d1d3096f5a58799d54bec04dfb5c79a5ebb9addeebdca91745ea5e4";
    // Volume Five also contains complete squad replacements. Only the
    // standalone cap variant supplies exactly one cooked core.
    internal static bool SeparateCap(Item first,Item second){
        if(first.PreviewHash!=VolumeFive||second.PreviewHash!=VolumeFive)return false;
        Func<Item,bool> cap=m=>m.Targets!=null&&m.Targets.Length==1&&CI.Equals(m.Targets[0],CorePath);
        return (cap(first)&&SkinMaps(second.Targets))||(cap(second)&&SkinMaps(first.Targets));
    }
    static bool OverhaulCore(Item m){
        return (m.Hash==Fps90||m.Hash==VolumeFive)&&m.Entries!=null&&
            m.Entries.Count==1&&m.Entries.ContainsKey(CorePath);
    }
    static bool OverhaulExtra(Item m){
        return OverhaulCore(m)||m.Hash==MyMix;
    }
    static bool CoreAddon(Item m){
        return OverhaulCore(m)||m.Hash==Heavy;
    }
    static bool MoviePack(Item m){
        return m.Extension==null&&m.Entries.Count>0&&m.Entries.Keys.All(k=>Intake.Media(k)&&k.StartsWith("Movies/",StringComparison.Ordinal));
    }
    internal static string[] Stage(Item[] items,string root,Action<string> status){return Stage(items,root,status,null);}
    // Keep archives and loose files read-only from verification through extraction.
    // Folder members are verified on their own open handles in Intake instead.
    sealed class Inputs : IDisposable {
        readonly List<FileStream> held=new List<FileStream>();
        bool Hold(string path,string hash,Action<string> status){
            var f=Intake.Input(path);
            held.Add(f);
            return hash==null||DigestStream(f,path,status)==hash;
        }
        void HoldButtons(string folder){
            // pad_data checks the pair together. Keep both local files open
            // until the same mapping and cache have been applied to the HUD.
            var files=Directory.GetFileSystemEntries(folder);
            if(files.Length==1&&Directory.Exists(files[0])){
                if(Link(files[0]))throw new InvalidDataException("Linked mod folder.");
                files=Directory.GetFileSystemEntries(files[0]);
            }
            var pair=files.Where(p=>CI.Equals(Path.GetExtension(p),".tfcmapping")||
                CI.Equals(Path.GetFileName(p),"LocalMips_0.tfc")).ToArray();
            if(pair.Length!=2)throw new InvalidDataException("Check the controller texture files.");
            foreach(string path in pair)Hold(path,null,null);
        }
        internal void Check(Item m,Action<string> status,Batch batch){
            if(batch!=null&&batch.Reusing(m))return;
            status("Reading "+m.Title);
            bool matches;
            try{
                if(m.Hash==null){
                    if(!Directory.Exists(m.Path)||Link(m.Path))throw new DirectoryNotFoundException();
                    if(m.Buttons)HoldButtons(m.Path);
                }
                matches=(m.Hash==null||Hold(m.Path,m.Hash,status))&&
                    (m.Buttons||m.DataHash==null||Hold(m.Source,m.DataHash,status));
            }catch(InvalidDataException e){throw Conflict(m.Title+"\r\n"+e.Message,new[]{m},e);}
            catch(UnauthorizedAccessException e){throw Unavailable(m,e);}
            catch(IOException e){throw Unavailable(m,e);}
            if(!matches){
                if(batch==null)throw new IOException("Mod changed. Refresh and try again.");
                throw Conflict(m.Title+" changed. Refresh and try again.",new[]{m});
            }
        }
        public void Dispose(){foreach(var f in held)f.Dispose();}
    }
    static void ExtractItem(Item m,string dest,Action<string> status){
        try{Intake.Extract(m.Source??m.Path,m.Entries,dest,status,m.Variant,m.FolderHashes);}
        catch(FileNotFoundException e){throw Unavailable(m,e);}
        catch(DirectoryNotFoundException e){throw Unavailable(m,e);}
    }
    static string[] Stage(Item[] items,string root,Action<string> status,Batch batch){
        items=StagedItems(DistinctMods(items));
        if(batch==null||!batch.HasCache)Space(items);
        using(var inputs=new Inputs()){
            foreach(var m in items.Where(i=>!MoviePack(i)))inputs.Check(m,status,batch);
            return StageVerified(items,root,status,batch);
        }
    }
    static string[] StageVerified(Item[] items,string root,Action<string> status,Batch batch){
        bool full=items.Any(m=>m.Full);
        if(full)items=items.OrderByDescending(m=>m.Full).ToArray();
        var weapons=full?items.Where(WeaponLayer).OrderByDescending(m=>m.Bundle).ToArray():new Item[0];
        var layers=new List<string>();
        var chapters=new List<string>();
        var squadInputs=new List<string>();
        var sources=new Sources();
        string bundledLayer=null;
        var addons=new List<string>();
        var known=items.Where(x=>x.Recipe!=null).ToArray();
        // A standalone campaign already supplies character meshes. Keep its
        // normal configuration, startup and MP handling, but layer the squad
        // on its staged maps just as we do on a full overhaul.
        var standalone=full?null:items.FirstOrDefault(CampaignBuild);
        var models=(full||standalone!=null)?items.Where(Squad).ToArray():new Item[0];
        bool textures=items.Any(m=>m.Full&&Intake.TextureOverhaul(m.Entries.Keys));
        var campaign=textures?weapons.SingleOrDefault(CampaignBuild):null;
        string originalWeaponHud=null,originalWeaponText=null;
        if(campaign!=null){
            status("Preparing campaign scripts and events");
            string folder=Path.Combine(root,"Campaign");
            ExtractItem(campaign,folder,status);
            originalWeaponHud=Digest(Path.Combine(folder,"SRGame",HudPath));
            originalWeaponText=Digest(Path.Combine(folder,"SRGame","Localization","INT","SRGame.int"));
        }
        bool configured=items.Any(ConfiguredCampaign);
        var extras=full?items.Where(m=>OverhaulCore(m)||((textures||configured)&&m.Hash==MyMix)).ToArray():new Item[0];
        bool withLanguage=items.Any(x=>x.Translation)&&items.Any(x=>!x.Translation&&x.Entries.ContainsKey("CookedPCConsole/SRGame.upk")&&x.Entries.ContainsKey("Localization/INT/SRGame.int"));
        foreach(Item m in items) {
            if(extras.Contains(m)){
                string folder=m.Hash==MyMix?"Soundtrack":m.Hash==Fps90?"Camera":"NoHat";
                ExtractItem(m,Path.Combine(root,folder),status);
                continue;
            }
            if(m.Buttons||m.Multiplayer||models.Contains(m)||weapons.Contains(m)||(full&&ModelLayer(m))||MoviePack(m))continue;
            status("Preparing "+m.Title);
            if(m.Extension!=null){
                Directory.CreateDirectory(Path.Combine(root,"SRGame"));
                try{Extras.Stage(m.Extension,root,m.Path,Game);}
                catch(InvalidDataException e){throw Conflict(e.Message,new[]{m},e);}
                sources.Record(root,m);
            }else {
                string dest=withLanguage&&m.Translation?Path.Combine(root,"Language"):root;
                if(!full&&(!m.WeaponSet||m.Bundle)&&!m.Translation&&m.Entries.Keys.Any(k=>IsPackage(k)||Intake.Settings(k)||Intake.WeaponConfig(k))){
                    dest=Path.Combine(root,"Layers",layers.Count.ToString());
                    layers.Add(dest);
                    if(m.Bundle&&items.Any(x=>x.WeaponSet&&!x.Bundle))bundledLayer=dest;
                    if(m.Recipe!=null && Squad(m))squadInputs.Add(dest);
                }
                try{
                    if(m.Full&&batch!=null)batch.StageFull(m,dest,status);
                    else ExtractItem(m,dest,status);
                }catch(InvalidDataException e){throw Conflict(e.Message,new[]{m},e);}
                sources.Record(dest,m);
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
        string squadMode="none";
        if(models.Length>0){
            string donor=Path.Combine(root,"Squad");
            status("Preparing the selected squad");
            var choices=new List<string>();
            foreach(var model in models){
                var layer=Path.Combine(donor,"Inputs",choices.Count.ToString());
                try{ExtractItem(model,layer,status);}
                catch(InvalidDataException e){throw Conflict(e.Message,new[]{model},e);}
                sources.Record(layer,model);
                choices.Add(layer);
            }
            Overlay(donor,choices,new HashSet<string>(CI),status,sources);
            squadMode=models.Any(m=>m.Recipe==null)?"import":models.Any(ReplacesCap)?"lugo":"look";
        }
        if(models.Length>0||extras.Length>0||campaign!=null){
            try{
                if(textures||extras.Length!=0||models.Any(FlagMaps)){
                    status(models.Any(FlagMaps)?"Checking fitted squad textures and campaign missions":"Checking overhaul, camera settings and Lugo's headgear");
                    ReportTool(status,"Overhaul","texture_layers.py",root,squadMode,
                        extras.Any(m=>m.Hash==MyMix)?"1":"0",extras.Any(m=>m.Hash==Fps90)?"1":"0",
                        extras.Any(m=>m.Hash==VolumeFive)?"1":"0",campaign!=null?"campaign":textures?"textures":(configured||models.Any(FlagMaps))?"configured":"overhaul");
                }else if(standalone!=null){
                    ReportTool(status,"Squad","squad_layers.py",root,squadMode,"--campaign");
                    sources.Record(root,standalone);
                    foreach(var model in models)sources.Record(root,model);
                }else ReportTool(status,"Squad","squad_layers.py",root,squadMode);
            }catch(InvalidDataException e){
                throw Conflict(e.Message,items.Where(m=>m.Full||m==campaign||m==standalone||models.Contains(m)||extras.Contains(m)),e);
            }
        }
        if(full)foreach(var model in items.Where(ModelLayer).OrderBy(m=>m.Hash==Trio)){
            string slot=model.Hash==Trio?"Armour":"Enemies";
            try{
                ExtractItem(model,Path.Combine(root,slot),status);
                ReportTool(status,"Layering models","overlay_merge.py","--overhaul",root,slot,slot.ToLowerInvariant());
            }catch(InvalidDataException e){
                throw Conflict(e.Message,items.Where(m=>m.Full||m==model),e);
            }
        }
        foreach(var pack in weapons.Where(m=>m!=campaign)){
            string slot=pack.Bundle?"Bundle":"Weapons";
            string donor=Path.Combine(root,slot);
            status("Preparing "+pack.Title+" over the selected overhaul");
            try{
                ExtractItem(pack,donor,status);
                string rawHud=Path.Combine(donor,@"SRGame\CookedPCConsole\Startup_INT.upk");
                if(File.Exists(rawHud))originalWeaponHud=Digest(rawHud);
                string rawText=Path.Combine(donor,@"SRGame\Localization\INT\SRGame.int");
                if(File.Exists(rawText))originalWeaponText=Digest(rawText);
                string mode=ReplacesCap(pack)?"lugo":pack.Bundle||HasLook(pack.Recipe)?"look":"weapon";
                ReportTool(status,"Layering weapons","overlay_merge.py","--overhaul",root,slot,mode);
            }catch(InvalidDataException e){
                throw Conflict(e.Message,items.Where(m=>m.Full||m==pack||m.Bundle),e);
            }
        }
        if(withLanguage){
            status("Merging language and weapon text");
            try{DataTool("locale_merge.py",root);}
            catch(InvalidDataException e){throw Conflict(e.Message,items.Where(x=>x.Translation||x.Entries.ContainsKey("Localization/INT/SRGame.int")),e);}
            foreach(var translation in items.Where(m=>m.Translation))sources.Record(root,translation);
        }
        // The campaign attaches Lugo's stock cap a second time from the core.
        // A full weapon build already supplies its integrated core.
        string core=Path.Combine(root,@"SRGame\CookedPCConsole\SRGame.upk");
        string bridge=new[]{root}.Concat(layers).Select(d=>Path.Combine(d,@"SRGame\DLC\PCConsole\DLC1\SP_Bridge_03a_k.upk")).FirstOrDefault(File.Exists);
        if(!full && (known.Any(ReplacesCap) ||
           (File.Exists(bridge)&&Digest(bridge)=="51ecb8c5997eb9a162074d490c599e3c542cf373c418ddeb2e7265f44a136b56"))){
            status("Checking Lugo's headgear");
            bool clean=!File.Exists(core);
            string expected=ReportTool(status,"Squad","apply_cap.py",root);
            if(known.Any(ReplacesCap))sources.At(core).UnionWith(known.Where(ReplacesCap));
            else sources.At(core).UnionWith(sources.At(bridge));
            if(clean&&expected!="aac89f77f0a19a67e02aab182922760abbf47861b9817fe5eefd6c83be4baac9")
                throw new InvalidDataException("The original headgear patch failed verification.");
            if(!File.Exists(core)||!CI.Equals(expected,Digest(core)))throw new InvalidDataException("Lugo's headgear could not be verified.");
        }
        bool withLugo=known.Any(ReplacesCap);
        if(addons.Count!=0){
            status("Checking shared camera and character settings");
            sources.At(core).UnionWith(items.Where(CoreAddon));
            try{DataTool("core_addons.py",new[]{root,items.Any(m=>m.WeaponSet)?"1":"0",withLugo?"1":"0"}.Concat(addons).ToArray());}
            catch(InvalidDataException error){throw Conflict(error.Message,sources.At(core),error);}
        }
        if(chapters.Count!=0){
            if(squadInputs.Count!=0){
                Overlay(root,squadInputs,StartupPackages(items),status,sources);
                layers.RemoveAll(squadInputs.Contains);
            }
            status("Checking shared chapter missions");
            try{ReportTool(status,"Merging packages","campaign_layers.py",
                new[]{root,withLugo?"lugo":known.Any(Squad)?"look":"none"}.Concat(chapters).ToArray());}
            catch(InvalidDataException e){throw Conflict(e.Message,items.Where(x=>x.Hash==Heavy||Intake.CampaignOption(x.Variant)||Squad(x)),e);}
        }
        var startup=StartupPackages(items);
        if(layers.Count!=0)Overlay(root,layers,startup,status,sources,bundledLayer);
        if(items.Any(x=>x.Entries.Keys.Any(Shade.Allowed)))
            Shade.Prepare(Path.Combine(root,"SRGame"));
        Item pad=items.SingleOrDefault(m=>m.Buttons);
        bool mp=items.Any(x=>x.Multiplayer);
        if(!full&&!mp&&(File.Exists(Path.Combine(root,"ini.json"))||items.Any(m=>m.Entries.Keys.Any(Intake.SyncDefault)))){
            status("Synchronizing game and Documents settings");
            try{DataTool("ini_merge.py","--sync",root);}
            catch(InvalidDataException e){throw Conflict(e.Message,items.Where(x=>x.Entries.Keys.Any(k=>Intake.Settings(k)||Intake.WeaponConfig(k))),e);}
        }
        string hud=Path.Combine(root,@"SRGame\CookedPCConsole\Startup_INT.upk");
        string old=originalWeaponHud??((pad!=null||mp)&&File.Exists(hud)?Digest(hud):null);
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
        }
        // A campaign host already owns its weapon classes. Only a separate donor
        // needs the MP Guns Regular asset and configuration checks.
        if(mp||weapons.Any(m=>m!=campaign)){
            try{
                if(full)status("Combining overhaul settings and selected weapon changes");
                DataTool("ini_merge.py",full?"--overhaul":"--mp",root);
                if(mp)status("Combining multiplayer weapon models, sounds and icons");
                if(full)ReportTool(status,"Campaign weapons","mp_campaign.py",root,mp?"--overhaul":"--existing");
                else ReportTool(status,"MP Guns","mp_campaign.py",root);
            }catch(InvalidDataException e){throw Conflict(e.Message,items.Where(m=>m.Full||m.Multiplayer||WeaponLayer(m)),e);}
        }
        if(pad!=null){
            status("Applying controller buttons to the selected HUD");
            try{
                if(DataTool("pad_data.py",pad.Path,"--check")!=pad.DataHash)
                    throw new InvalidDataException("The button textures changed. Refresh and try again.");
            }catch(InvalidDataException e){throw Conflict(e.Message,new[]{pad},e);}
            string stamped=DataTool(full?"pad_overhauls.py":"pad_data.py",pad.Path,root);
            if(stamped!=Digest(hud))throw new InvalidDataException("The combined button textures did not verify.");
        }
        if(batch!=null)batch.FinishFull(root);
        VerifyRoutes(root,startup);
        // Large, independent movies are last. A package conflict never restarts their extraction.
        foreach(var m in items.Where(MoviePack)){
            using(var inputs=new Inputs()){
                inputs.Check(m,status,batch);
                try{ExtractItem(m,root,status);}
                catch(InvalidDataException e){throw Conflict(e.Message,new[]{m},e);}
            }
        }
        if(originalWeaponHud!=null&&originalWeaponText!=null)
            return new[]{old,Digest(hud),originalWeaponText,Digest(Path.Combine(root,@"SRGame\Localization\INT\SRGame.int"))};
        return pad==null&&!mp&&originalWeaponHud==null?null:new[]{old,Digest(hud)};
    }
    internal static string InstallStage(Item[] items,string root,string[] hud,Action<string> status){
        return Commit(items,root,hud,status,AtScan);
    }
    static string Commit(Item[] items,string root,string[] hud,Action<string> status,SelectionState expected){
        VerifyRoutes(root,StartupPackages(items));
        // Use the same reentrant engine mutex for the final comparison, file
        // transaction and metadata write. No dialog runs while it is held.
        return Engine.Exclusive(()=>{
            if(expected!=null)expected.Check(false);
            using(var record=Reserve(Memory))
            using(var details=Reserve(Details)){
                if(expected!=null)expected.Check(false,record);
                string result=Engine.Apply(Game,root,status,items.Where(x=>x.Extension!=null).Select(x=>x.Extension).Distinct().ToArray(),hud);
                try{SaveHeld(items,record,details);}
                catch(Exception e){
                    if(!(e is IOException||e is UnauthorizedAccessException||e is InvalidOperationException))throw;
                    return result+" Game files verified, but the selection could not be saved. Check disk space and reselect your full setup before the next install.";
                }
                return result;
            }
        });
    }
    // Each attempt has its own private output. Only a successful, complete
    // attempt may start the transaction. There is no skip path inside Apply.
    internal static string Label(Item item,IEnumerable<Item> context){
        string title=String.IsNullOrWhiteSpace(item.Title)?item.Path:item.Title;
        return context.Any(m=>m!=item&&CI.Equals(m.Title,item.Title)&&!CI.Equals(m.Path,item.Path))
            ?title+"    /    "+item.Path:title;
    }
    internal sealed class Batch {
        readonly SelectionState expected;
        readonly Item[] original;
        internal bool Uncertain {get{return expected!=null&&expected.Uncertain;}}
        internal string Name(Item item){return Label(item,original);}
        internal Item[] Items;
        internal readonly List<string> Skipped=new List<string>();
        internal readonly Dictionary<Item,Dictionary<string,string>> Index=new Dictionary<Item,Dictionary<string,string>>();
        readonly Func<Item[],string,Item> choose;
        string cache;
        Item cached;
        readonly List<string> deferred=new List<string>();
        internal bool HasCache {get{return cache!=null;}}
        internal bool Reusing(Item m){return HasCache&&m==cached;}
        internal Batch(Item[] selected,Func<Item[],string,Item> ask):this(selected,ask,AtScan){}
        internal Batch(Item[] selected,Func<Item[],string,Item> ask,SelectionState state){
            expected=state;original=selected.ToArray();
            // Hash fields on existing rows may be left over from an earlier
            // cancelled review. Never omit a changed file on a stale hash.
            Items=selected.Distinct().ToArray();choose=ask;
        }
        bool Skip(InvalidDataException error){
            if(Items.Length<2||choose==null)throw error;
            // Restrict a known conflict to the inputs still selected for this
            // attempt. Keep all choices when the failing step supplied no owners.
            string msg=error.Message;
            var affected=error.Data[Contributors] as Item[];
            var options=affected==null?new Item[0]:Items.Where(affected.Contains).ToArray();
            if(options.Length==0)options=Items.OrderByDescending(m=>msg.IndexOf(m.Title,StringComparison.OrdinalIgnoreCase)>=0?2:
                m.Entries!=null&&m.Entries.Keys.Any(k=>msg.IndexOf(Path.GetFileName(k),StringComparison.OrdinalIgnoreCase)>=0)?1:0).ToArray();
            Item omit=choose(options,msg);
            if(omit==null)return false;
            if(!options.Contains(omit))throw new InvalidOperationException("The selected mod changed.");
            Skipped.Add(Name(omit));
            Items=Items.Where(m=>m!=omit).ToArray();
            if(omit==cached||(HasCache&&(MoviePack(omit)||omit.Extension==Extras.Fast)))ClearCache();
            return true;
        }
        internal string Review(Action<string> status){
            if(expected!=null)expected.Check(false);
            for(;;)try{return Plan(Items,status,this);}
            catch(InvalidDataException e){if(!Skip(e))return null;}
        }
        void ClearCache(){
            if(cache!=null&&Directory.Exists(cache)&&!Link(cache))CleanScratch(cache);
            cache=null;cached=null;deferred.Clear();
        }
        internal void StageFull(Item m,string root,Action<string> status){
            if(!HasCache&&(Items.Length==1||!Items.Any(x=>x.Buttons||Squad(x)||ModelLayer(x)||WeaponLayer(x)||x.Multiplayer||OverhaulExtra(x)))){
                ExtractItem(m,root,status);
                return;
            }
            if(!HasCache){
                string path=Path.Combine(Path.GetDirectoryName(root),"Overhaul");
                try{ExtractItem(m,path,status);}
                catch{if(Directory.Exists(path)&&!Link(path))CleanScratch(path);throw;}
                cache=path;cached=m;
            }
            if(cached!=m)throw new IOException("The cached overhaul no longer matches the selection.");
            status("Preparing shared overhaul files");
            // Keep the original maps until all edits pass. Unrelated map,
            // movie and texture data only moves once, even after a conflict.
            var needed=new HashSet<string>(Items.Where(x=>Squad(x)||ModelLayer(x)||WeaponLayer(x)||OverhaulExtra(x)).SelectMany(x=>x.Entries.Keys)
                .Select(x=>Path.GetFileName(x)),CI){"SRGame.upk","Startup_INT.upk"};
            if(Items.Any(x=>x.Multiplayer||WeaponLayer(x)))needed.Add("YGAMEINFO_OFFLINE_CONTENT_SF.upk");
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
            if(expected!=null)expected.Check(false);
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
                    return Commit(Items,root,hud,status,expected);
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
    static bool ClearSelection(){
        try{
            if(File.Exists(Memory))using(var record=Reserve(Memory)){
                if(Engine.Active(Game).Count==0)Store(record,new byte[0]);
            }
            return true;
        }catch(IOException){return false;}
        catch(UnauthorizedAccessException){return false;}
    }
    public static string Restore(Action<string> status){return RestoreChecked(status,null);}
    internal static string RestoreChecked(Action<string> status,SelectionState expected){
        return Engine.Exclusive(()=>{
            if(expected!=null)expected.Check(true);
            string result=Engine.Restore(Game,status);
            if(!ClearSelection())
                result+=" Game files restored. Close programs using Installed.txt and click Refresh to finish clearing the selection.";
            return result;
        });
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
    try { RuntimeIntegrity.Verify(); }
    catch (InvalidDataException e) {
        MessageBox.Show(e.Message,"Spec Ops Mod Loader",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        return;
    }
    using(var form=new LoaderForm()){
        Application.Run(form);
    }
  }
 }
}
