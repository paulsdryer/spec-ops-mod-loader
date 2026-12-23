using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace LineLoader
{
    /// <summary>One already-confirmed operation at a time. Paths returned by Active are relative to SRGame.</summary>
    public static class Engine
    {
        private const string MainPackage = "CookedPCConsole/SRGame.upk";
        private const string Startup = "CookedPCConsole/Startup_INT.upk";
        private const string StockStartup = "d2cb3e26ff62f4e097183cd0300e22bd26cca7ff4c0f71bf7bcdebcd57658272";
        private static readonly Dictionary<string,string> FontsByLocale = new Dictionary<string,string>();
        private const string Locale = "Localization/INT/SRGame.int";
        private const string Profile = "Generated/INT/SRGame.int";
        private const string ConsoleCache = "Generated/Config/SREngine.ini";
        private const string ConsoleBranch = "Config/BranchEngine.ini";
        private const string Splash = "Splash/PC/Splash.bmp";
        private const string StockLocale = "7d053a4245225e6da8c3bcf78fcf04a38a4b7773610e80b1db7f32348a962099";
        private static readonly Dictionary<string,int> TextSets = new Dictionary<string,int> { { StockLocale, 2 } };
        private static readonly Dictionary<string,string[]> Fields = new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);
        private const string DLC = "DLC/PCConsole/DLC1/";
        private const string Stock = "6365e47e2b1bc0d0d3572cb97d0d488bc1d766e8470fd4b26fccb110d0f4f3c2";
        private const string ProcessName = "SpecOpsTheLine";
        // Only used to preserve the original release's journal location.
        private const string LegacyInstall = @"C:\Program Files (x86)\Steam\steamapps\common\SpecOps_TheLine";
        private static readonly Encoding Utf = new UTF8Encoding(false, true);
        private static readonly StringComparer CI = StringComparer.OrdinalIgnoreCase;
        private static readonly Dictionary<string, HashSet<string>> Known = new Dictionary<string, HashSet<string>>(CI);
        private static readonly HashSet<string> Protected = new HashSet<string>(CI);

        static Engine()
        {
            Stream resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("Known");
            Need(resource != null, "Missing embedded package catalog.");
            using (var reader = new StreamReader(resource, Utf))
            {
                string row;
                while ((row = reader.ReadLine()) != null)
                {
                    string[] fields = row.Split('\t');
                    Need(fields.Length == 2, "Broken package catalog.");
                    if (fields[0] == "!stock") Protected.Add(fields[1]);
                    else if(fields[0]=="!locale"){
                        var pair=fields[1].Split(',');
                        int column=Int32.Parse(pair[1]);
                        Need(IsDigest(pair[0]) && column>=3 && column<=7,"Bad weapon label catalog.");
                        TextSets.Add(pair[0],column);
                    }
                    else if(fields[0]=="!hud"){
                        var pair=fields[1].Split(',');
                        Need(pair.Length==2 && pair.All(IsDigest),"Invalid HUD signature.");
                        FontsByLocale.Add(pair[0],pair[1]);
                    }
                    else
                    {
                        var hashes = new HashSet<string>(fields[1].Split(new[] {','}, StringSplitOptions.RemoveEmptyEntries));
                        Need(hashes.All(IsDigest), "Invalid catalog hash.");
                        Known.Add(fields[0], hashes);
                    }
                }
            }
            Need(Known.Count != 0 && Protected.Count != 0 && !Protected.Overlaps(Known.Keys), "Invalid package catalog.");
            var labels=Assembly.GetExecutingAssembly().GetManifestResourceStream("Labels");
            if(labels!=null)using(var reader=new StreamReader(labels,Utf)){
                string line;
                while((line=reader.ReadLine())!=null){
                    var a=line.Split('\t');
                    Need(a.Length==7 || a.Length==8,"Invalid weapon text.");
                    Fields.Add(a[0]+"\t"+a[1],a);
                }
            }
        }

        private sealed class State : Dictionary<string, string>
        {
            internal State() : base(CI) {}
            internal string Get(string path)
            {
                string hash;
                return TryGetValue(path, out hash) ? hash : null;
            }
            internal bool Same(State other)
            {
                return Count == other.Count && this.All(x => x.Value == other.Get(x.Key));
            }
            internal State Standard()
            {
                var output = new State();
                foreach (var x in this)
                    if (!Custom(x.Key)) output.Add(x.Key,x.Value);
                return output;
            }
            // The first release did not manage Startup_INT. Only admit the original
            // game file when a previous session predates the extra HUD package.
            internal bool Continues(State older, bool bindingOnly, HashSet<string> released)
            {
                return older.All(x=>Get(x.Key)==x.Value || (Mutable(x.Key)&&(ContainsKey(x.Key)||released.Contains(x.Key))) ||
                    (bindingOnly && x.Key==ConsoleCache)) &&
                    this.All(x=>older.ContainsKey(x.Key) || x.Key==Profile || Managed(x.Key) ||
                    (x.Key==Startup && x.Value==StockStartup) || Extras.Stock(x.Key,x.Value));
            }
        }

        private sealed class Session
        {
            internal string Dir, Action, Origin, Marker, Pin;
            internal bool BindingOnly;
            internal State Before = new State(), After = new State();
            internal bool Extended { get { return Before.Keys.Any(Custom) || After.Keys.Any(Custom); } }
            // The pin is protected by the existing journal digest. Distinguish a
            // one-key repair from a mod that owns the entire generated ini.
            internal string PlanPin(bool bindingOnly) {
                return Digest((bindingOnly ? "ConsoleClassName only\n" : "") +
                    String.Join("\n",After.OrderBy(x=>x.Key,CI).Select(x=>x.Value + "  SRGame/" + x.Key)));
            }
        }

        private static void Need(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        private static void Closed()
        {
#if LOADER_QA
            if (File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"isolated.test"))
                && AppDomain.CurrentDomain.BaseDirectory.StartsWith(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SpecOps Loader","Staging","qa"),StringComparison.OrdinalIgnoreCase)) return;
#endif
            Process[] list = Process.GetProcessesByName(ProcessName);
            foreach (Process p in list) p.Dispose();
            Need(list.Length == 0, "Close Spec Ops: The Line before changing any game files.");
        }

        private static string Hex(byte[] bytes)
        {
            return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
        }

        private static bool IsDigest(string text)
        {
            return text.Length == 64 && text.All(c => "0123456789abcdef".IndexOf(c) >= 0);
        }

        private static string Digest(string data)
        {
            using (var h = SHA256.Create()) return Hex(h.ComputeHash(Utf.GetBytes(data)));
        }

        private static void Safe(string path)
        {
            for (string s = Path.GetFullPath(path); !String.IsNullOrEmpty(s); s = Path.GetDirectoryName(s))
            {
                FileAttributes flags;
                try { flags = File.GetAttributes(s); }
                catch (FileNotFoundException) { continue; }
                catch (DirectoryNotFoundException) { continue; }
                Need((flags & FileAttributes.ReparsePoint) == 0, "A link or junction is not allowed here: " + s);
            }
        }

        private static string Hash(string path)
        {
            Safe(path);
            using (var h = new SHA256Cng())
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1048576, FileOptions.SequentialScan))
                return Hex(h.ComputeHash(f));
        }

        private static bool Managed(string rel){
            return Intake.Settings(rel)||Intake.WeaponConfig(rel)||Intake.Cooked(rel)||Intake.Translation(rel)||Shade.Allowed(rel)
                ||Intake.Media(rel)||Intake.Texture(rel)||Intake.Coop(rel);
        }
        private static bool Mutable(string rel){
            return (Shade.Allowed(rel)&&rel.EndsWith(".ini",StringComparison.OrdinalIgnoreCase))
                || Intake.Runtime(rel);
        }
        private static bool Custom(string rel)
        {
            return Managed(rel)||Extras.Type.ContainsKey(rel) || (rel != MainPackage && !Known.ContainsKey(Path.GetFileName(rel)));
        }

        private static void Validate(string rel)
        {
            if (rel == MainPackage || rel==Locale || rel==Profile || rel==Startup || Extras.Type.ContainsKey(rel) || Managed(rel)) return;
            string name = Path.GetFileName(rel);
            Need(rel.StartsWith(DLC, StringComparison.Ordinal) && name.Length > 4 &&
                rel.EndsWith(".upk", StringComparison.OrdinalIgnoreCase) &&
                rel.Split('/').All(s => s.Length > 0 && !s.EndsWith(".") && !s.EndsWith(" ") &&
                s.IndexOfAny(Path.GetInvalidFileNameChars()) < 0), "Unsafe package path: " + rel);
            Need(!Protected.Contains(name), "This package belongs to the original DLC and cannot be replaced: " + name);
            Need(!Custom(rel) || rel == DLC + name || Intake.DlcPackage(rel), "Unexpected package in DLC1: " + rel);
        }

        private static string Item(string root, string rel)
        {
            Validate(rel);
            string path = Path.Combine(root, rel.Replace('/','\\'));
            Safe(path);
            return path;
        }

        private static string Absolute(string root)
        {
            Need(!String.IsNullOrWhiteSpace(root) && Path.IsPathRooted(root), "An absolute directory is required.");
            string path = Path.GetFullPath(root).TrimEnd('\\','/');
            Need(path.Length > 3 && Path.GetPathRoot(path).Length == 3, "Please use a local drive.");
            Safe(path);
            return path;
        }

        private static bool Inside(string path, string parent)
        {
            return CI.Equals(path,parent) || path.StartsWith(parent + "\\", StringComparison.OrdinalIgnoreCase);
        }

        private static bool SameVolume(string a,string b) {
            return CI.Equals(Path.GetPathRoot(a),Path.GetPathRoot(b));
        }

        internal static string Vault(string gameRoot) {
            gameRoot=Absolute(gameRoot);
#if LOADER_QA
            Need(File.Exists(Path.Combine(gameRoot,"isolated.test")),"Missing test marker");
            string path=Path.Combine(gameRoot,"mockapp","SpecOps Squad Backups");
#else
            string home=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            Need(!String.IsNullOrEmpty(home)&&Path.IsPathRooted(home),"Local application data is unavailable.");
            string path=Path.Combine(home,"SpecOps Squad Backups");
            // Game packages are moved into their journal by same-volume rename.
            // Keep Steam libraries on other drives outside SRGame and the mod list.
            if(!SameVolume(home,gameRoot))path=Path.Combine(gameRoot,".SpecOps Loader Backups");
            else if(!CI.Equals(gameRoot,LegacyInstall))
                path=Path.Combine(path,"Other installations",Digest(gameRoot.ToUpperInvariant()).Substring(0,16));
#endif
            Safe(path);
            return path;
        }

        private static void CreateText(string path,string value)
        {
            Safe(path);
            byte[] data = Utf.GetBytes(value);
            using (var f = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                f.Write(data,0,data.Length);
                f.Flush(true);
            }
        }

        private static string ReadText(string path)
        {
            try {
                Safe(path);
                return File.ReadAllText(path, Utf);
            }
            catch (DecoderFallbackException e) { throw BackupError(path,"contains invalid text",e); }
            catch (IOException e) { throw BackupError(path,"is missing or unreadable",e); }
            catch (UnauthorizedAccessException e) { throw BackupError(path,"cannot be accessed",e); }
        }

        private static InvalidOperationException BackupError(string path,string reason,Exception cause=null)
        {
            return new InvalidOperationException("The backup file "+reason+". Keep the backup folder and check this file before retrying.\r\n"+path,cause);
        }

        private static void VerifyBackup(string path,string expected)
        {
            try {
                if(Hash(path)!=expected)throw BackupError(path,"is damaged");
            }
            catch (IOException e) { throw BackupError(path,"is missing or unreadable",e); }
            catch (UnauthorizedAccessException e) { throw BackupError(path,"cannot be accessed",e); }
        }

        private static void Copy(string src, string dst, string expected)
        {
            Safe(src);
            Safe(dst);
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            File.Copy(src, dst, false);
            Need(Hash(dst) == expected, "The copied data did not verify: " + dst);
        }

        private static void Move(string src, string dst, string expected)
        {
            Safe(dst);
            Need(Hash(src) == expected, "File changed during deployment: " + src);
            Closed();
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            if(SameVolume(src,dst)){
                File.Move(src,dst);
                return;
            }
            // Generated profile files can be on another drive. Keep the source
            // until the complete, verified copy has been published atomically.
            string temp=Path.Combine(Path.GetDirectoryName(dst),Path.GetRandomFileName());
            Safe(temp);
            bool created=false;
            try{
                using(var input=new FileStream(src,FileMode.Open,FileAccess.Read,FileShare.Read)){
                    using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                        created=true;
                        input.CopyTo(output);
                        output.Flush(true);
                    }
                    Need(Hash(temp)==expected,"Profile transfer failed verification: "+src);
                    Closed();
                    File.Move(temp,dst);
                    created=false;
                }
                Need(Hash(src)==expected,"The source changed during transfer: "+src);
                Closed();
                File.Delete(src);
            }finally{
                if(created)try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }

        private static string FormatPlan(Session s, State before, State after, string pin)
        {
            var text = new StringBuilder();
            text.AppendLine(s.Action + "\t" + s.Origin + "\t" + pin);
            foreach (var x in before) text.AppendLine("Before\t" + x.Value + "\t" + x.Key);
            foreach (var x in after) text.AppendLine("After\t" + x.Value + "\t" + x.Key);
            return text.ToString();
        }

        private static Session ParsePlan(string text, string dir, string marker)
        {
            using (var reader = new StringReader(text))
            {
                string[] header = (reader.ReadLine() ?? "").Split('\t');
                Need(header.Length == 3 && (header[0] == "Install" || header[0] == "Restore") &&
                    header[1].StartsWith("Session-",StringComparison.Ordinal) && Path.GetFileName(header[1]) == header[1] &&
                    IsDigest(header[2]), "Invalid operation record: " + dir);
                var s = new Session {Dir = dir, Marker = marker, Action = header[0], Origin = header[1], Pin = header[2]};
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    string[] fields = line.Split('\t');
                    Need(fields.Length == 3 && (fields[0] == "Before" || fields[0] == "After") && IsDigest(fields[1]),
                        "Invalid backup entry in " + dir);
                    Validate(fields[2]);
                    State set=fields[0] == "Before" ? s.Before : s.After;
                    Need(!set.ContainsKey(fields[2]),"Duplicate backup entry in "+dir);
                    set.Add(fields[2], fields[1]);
                }
                Need(s.Before.ContainsKey(MainPackage) && s.After.ContainsKey(MainPackage), "Incomplete operation record. Inspect "+dir);
                return s;
            }
        }

        // Legacy installers can parse only the original filename catalog. Their Plan.tsv
        // is the standard subset, and its pin authenticates the full ledger if needed.
        private static void Prepare(Session s)
        {
            string pin = s.Pin;
            if (s.Extended)
            {
                string full = FormatPlan(s,s.Before,s.After,pin);
                CreateText(Path.Combine(s.Dir,"Custom.tsv"),full);
                pin = Digest(full);
            }
            string standard = FormatPlan(s,s.Before.Standard(),s.After.Standard(),pin);
            string file = Path.Combine(s.Dir,"Plan.tsv");
            CreateText(file,standard);
            string tmp = Path.Combine(s.Dir,"Staged");
            CreateText(tmp,Digest(standard));
            s.Marker = s.Extended ? "LoaderPrepared" : "Prepared";
            File.Move(tmp,Path.Combine(s.Dir,s.Marker));
        }

        private static Session ReadSession(string dir,string marker)
        {
            string standard = ReadText(Path.Combine(dir,"Plan.tsv"));
            Need(Digest(standard) == ReadText(Path.Combine(dir,marker)), "The backup record failed verification: " + dir);
            var s = ParsePlan(standard,dir,marker);
            string file = Path.Combine(dir,"Custom.tsv");
            bool extended = Path.GetFileName(dir).EndsWith("-Loader", StringComparison.Ordinal);
            Need(extended == File.Exists(file) && !s.Extended, "The custom package ledger is incomplete: " + dir);
            if (!extended) return s;
            string full = ReadText(file);
            Need(Digest(full) == s.Pin, "The custom package ledger was altered: " + dir);
            var all = ParsePlan(full,dir,marker);
            all.BindingOnly = all.After.ContainsKey(ConsoleCache) && all.Pin==all.PlanPin(true);
            Need(all.Extended && s.Action == all.Action && s.Origin == all.Origin &&
                s.Before.Same(all.Before.Standard()) && s.After.Same(all.After.Standard()), "Inconsistent backup records. Inspect "+dir);
            return all;
        }

        private static void Mark(Session r,string next)
        {
            File.Move(Path.Combine(r.Dir,r.Marker),Path.Combine(r.Dir,next));
            r.Marker = next;
        }

        private sealed class Operation
        {
            private readonly string gameRoot, game, vault;
            private readonly Action<string> status;
            private readonly List<Session> loaderSessions = new List<Session>();
            private readonly HashSet<string> customNames = new HashSet<string>(CI);
            private readonly HashSet<string> extensions = new HashSet<string>();
            private readonly HashSet<string> desired = new HashSet<string>();
            private readonly HashSet<string> watched=new HashSet<string>(CI);
            private readonly Dictionary<string,Session> first=new Dictionary<string,Session>(CI);
            // A settings mod owns its file until a switch returns the original
            // bytes (or removes a file it created). Later user edits must not
            // inherit an older mod's restore point when the journal is replayed.
            private readonly HashSet<string> releasedSettings=new HashSet<string>(CI);
            // Before 1.0.8, unrelated switches could keep writing the very
            // first backup long after a settings mod had been removed.
            private readonly Dictionary<string,string> legacyOriginals=new Dictionary<string,string>(CI);
            private string lastRestoreMarker;
            private void Remember(Session r){
                bool oldSettings=!r.Dir.EndsWith("-v2-Loader",StringComparison.Ordinal);
                // A first launch after a mod install may create the Documents file.
                // Keep its first observed copy as part of this chain's restore point.
                if(!baseline.Before.ContainsKey(Profile)&&r.Before.ContainsKey(Profile)&&!first.ContainsKey(Profile)
                    &&!profileCreated)first.Add(Profile,r);
                if(!r.Before.ContainsKey(Profile)&&r.After.ContainsKey(Profile))profileCreated=true;
                foreach(var path in r.Before.Keys.Union(r.After.Keys,CI).Where(k=>Managed(k)||Extras.Type.ContainsKey(k))){
                    if(Managed(path))watched.Add(path);
                    if(legacySummary && path==ConsoleCache && r.BindingOnly)continue;
                    if(!legacySummary && Mutable(path)){
                        Session owner;
                        bool binding=path==ConsoleCache && r.BindingOnly;
                        if(oldSettings && !binding && !legacyOriginals.ContainsKey(path))
                            legacyOriginals.Add(path,r.Before.Get(path));
                        // A later legacy rewrite of that same backup is still
                        // a release. Do not adopt an intervening player edit
                        // as the source of a new mod. New sessions may install
                        // those exact bytes deliberately after a player edit.
                        if(binding || (oldSettings && r.After.Get(path)==legacyOriginals[path]) ||
                            (first.TryGetValue(path,out owner) && r.After.Get(path)==owner.Before.Get(path))){
                            first.Remove(path);
                            releasedSettings.Add(path);
                            continue;
                        }
                        if(!first.ContainsKey(path)&&r.Before.Get(path)==r.After.Get(path))continue;
                        releasedSettings.Remove(path);
                    }
                    if(!first.ContainsKey(path))first.Add(path,r);
                }
            }
            private bool ao2Camera,profileCreated;
            internal string[] HudPair;
            internal bool ConsumeStaging;
            private string ExpectedExtra(string path) {
                return ao2Camera && path==Extras.FovFile ? Extras.AO2Hash : Extras.Modified[path];
            }
            private Session active, interrupted, baseline;
            private int sequence;
            private string payload;
            private readonly string cache;

            private string Item(string root,string rel) {
                if(CI.Equals(root,game)){
                    if(Shade.Allowed(rel)||(Intake.Settings(rel)&&rel.StartsWith("Engine/",StringComparison.Ordinal)))return Engine.Item(gameRoot,rel);
                    if(Intake.Runtime(rel)&&rel.StartsWith("Generated/",StringComparison.Ordinal)){
#if LOADER_QA
                        string cfg=Path.Combine(gameRoot,"mockdocs",Path.GetFileName(rel));
#else
                        Need(cache!=null,"No Documents profile is associated with this install.");
                        string cfg=Path.Combine(documents,"Config",Path.GetFileName(rel));
#endif
                        Safe(cfg);return cfg;
                    }
                }
                if(rel==Profile && CI.Equals(root,game)){
                    Need(cache!=null,"No Documents profile was found.");Safe(cache);return cache;
                }
                return Engine.Item(root,rel);
            }

#if !LOADER_QA
            private readonly string documents;
#endif
            private readonly bool legacySummary;
            internal Operation(string root,Action<string> progress) : this(root,progress,false) {}
            internal Operation(string root,Action<string> progress,bool legacy)
            {
                legacySummary=legacy;
                gameRoot = Absolute(root);
                game = Path.Combine(gameRoot,"SRGame");
#if LOADER_QA
                cache=Path.Combine(gameRoot,"mockdocs","SRGame.INT");
#else
                string docs=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                if(!String.IsNullOrEmpty(docs)&&Path.IsPathRooted(docs)&&Path.GetPathRoot(docs).Length==3){
                    documents=Path.Combine(docs,@"My Games\SpecOps-TheLine\SRGame");
                    cache=Path.Combine(documents,@"Localization\INT\SRGame.INT");
                }
#endif
                status = progress;
                vault = Vault(gameRoot);
                Safe(game);
                Safe(vault);
                Need(!Inside(vault,game) && !Inside(game,vault), "Backup and game folders must be separate.");
                Need(Directory.Exists(game) && Directory.Exists(Path.Combine(game,DLC)), "The game's SRGame or DLC1 folder was not found.");
                ReadHistory();
            }

            private void Report(string value)
            {
                if (status == null) return;
                // UI shutdown must never interrupt a restore or its rollback.
                try { status(value); } catch (Exception) {}
            }

            private string BackupRoot(string rel,string expected){
                // Optional files may have been introduced *after* the first
                // installation. Use the first session that actually owned them.
                Session prior;
                if(first.TryGetValue(rel,out prior)&&prior.Before.Get(rel)==expected)
                    return Path.Combine(prior.Dir,"Before");
                if(baseline!=null&&baseline.Before.Get(rel)==expected)
                    return Path.Combine(baseline.Dir,"Before");
                return null;
            }

            internal string Original(string rel,string expected){
                Need(interrupted==null,"Use Restore to recover the interrupted installation first.");
                Need(!String.IsNullOrEmpty(expected)&&IsDigest(expected),"A stock file hash is required.");
                string file=Item(BackupRoot(rel,expected)??game,rel);
                Need(File.Exists(file)&&Hash(file)==expected,
                     "A verified original is unavailable for "+rel+". Restore the original files before installing this selection.");
                return file;
            }

            private void Track(State state)
            {
                watched.UnionWith(state.Keys.Where(Managed));
                foreach (string path in state.Keys.Where(Custom)) if(!Managed(path)&&path.StartsWith(DLC,StringComparison.Ordinal))customNames.Add(Path.GetFileName(path));
            }

            private void ReadHistory()
            {
                if (!Directory.Exists(vault)) return;
                string[] marks = {"Prepared","Applied","Reverted","LoaderPrepared","LoaderApplied"};
                foreach (string dir in Directory.GetDirectories(vault,"Session-*").OrderBy(x=>x,StringComparer.Ordinal))
                {
                    Safe(dir);
                    string id = Path.GetFileName(dir);
                    var found = marks.Where(x=>File.Exists(Path.Combine(dir,x))).ToArray();
                    if (found.Length == 0)
                    {
                        // A folder such as Session-old is not a journal. Never
                        // overlook a partly written backup or pending operation.
                        Need(!File.Exists(Path.Combine(dir,"Plan.tsv")) && !File.Exists(Path.Combine(dir,"Custom.tsv")) &&
                            !File.Exists(Path.Combine(dir,"Staged")) && !Directory.Exists(Path.Combine(dir,"Before")) &&
                            !Directory.Exists(Path.Combine(dir,"Incoming")),
                            "Incomplete operation record. Inspect " + dir);
                        continue;
                    }
                    int seq;
                    Need(Int32.TryParse(id.Split('-')[1],System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture,out seq) && seq > 0,
                        "The backup folder name is invalid. Keep the backup and check its original name. " + dir);
                    Need(seq > sequence, "Ambiguous backup sequence. Inspect " + dir);
                    sequence = seq;
                    Need(found.Length == 1 && interrupted == null,"Ambiguous interrupted deployment in " + dir);
                    Session r = ReadSession(dir,found[0]);
                    if (r.Marker == "Reverted") continue;
                    Need(r.Origin == (active == null ? id : active.Origin),"The original backup record is missing. Check "+vault+" for "+r.Origin);
                    if (active != null) Need(r.Before.Continues(active.After,active.BindingOnly,releasedSettings),"Backup history does not match the previous installation. Inspect "+dir);
                    foreach(string rel in r.Before.Keys.Concat(r.After.Keys))
                        if(Extras.Type.ContainsKey(rel)&&rel!=Splash)extensions.Add(Extras.Type[rel]);
                    if (r.Marker == "Prepared" || r.Marker == "LoaderPrepared")
                    {
                        interrupted = r;
                        Track(r.Before);
                        Track(r.After);
                        continue;
                    }
                    if (r.Marker == "LoaderApplied") loaderSessions.Add(r);
                    if (active == null) baseline = r;
                    active = r.Action == "Install" ? r : null;
                    if (active == null){
                        lastRestoreMarker=Path.Combine(dir,r.Marker);
                        baseline = null;extensions.Clear();first.Clear();releasedSettings.Clear();legacyOriginals.Clear();watched.Clear();profileCreated=false;
                    }
                    else Remember(r);
                }
                if (active != null) Track(active.After);
            }

            // Installed.txt can signal a missing journal, but is never a source
            // for restore paths, file contents or ownership of any live file.
            internal bool Restored(string record){
                return active==null&&interrupted==null&&lastRestoreMarker!=null&&File.Exists(record)
                    &&File.GetLastWriteTimeUtc(record)<=File.GetLastWriteTimeUtc(lastRestoreMarker);
            }
            private void CheckMissingHistory()
            {
#if LOADER_QA
                string record=Path.Combine(gameRoot,"mockstate","Installed.txt");
#else
                string record=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SpecOps Loader","Installed.txt");
#endif
                if(!File.Exists(record))return;
                Safe(record);
                // A successful restore can precede clearing the UI's selection.
                if(lastRestoreMarker!=null && File.GetLastWriteTimeUtc(record)<=File.GetLastWriteTimeUtc(lastRestoreMarker))return;
                string[] lines;
                using(var reader=new StreamReader(new FileStream(record,FileMode.Open,FileAccess.Read,FileShare.ReadWrite)))
                    lines=Enumerable.Range(0,3).Select(i=>reader.ReadLine()).TakeWhile(line=>line!=null).ToArray();
                if(lines.Length==3 && CI.Equals(gameRoot,lines[0]) && IsDigest(lines[1]) &&
                   lines[1]!=Digest("") && !String.IsNullOrWhiteSpace(lines[2]))
                    throw new InvalidOperationException("The saved mod selection has no active backup record for this game. No files were changed. Check for a missing or moved backup folder before retrying.\r\n"+vault);
            }

            private bool FastLaunchActive()
            {
                return active!=null && extensions.Contains(Extras.Fast) &&
                    !active.After.Keys.Any(k=>Extras.Type.ContainsKey(k)&&Extras.Type[k]==Extras.Fast);
            }

            internal Dictionary<string,string> Installed()
            {
                var result = new Dictionary<string,string>(CI);
                if (active != null)
                    foreach (var x in active.After)
                        if (!(legacySummary ? x.Key==ConsoleCache && active.BindingOnly :
                                Mutable(x.Key) && !first.ContainsKey(x.Key)) &&
                            !(first.ContainsKey(x.Key)&&first[x.Key].Before.Get(x.Key)==x.Value) &&
                            !Extras.Stock(x.Key,x.Value) && x.Key!=Profile && !(x.Key==Locale && x.Value==StockLocale) && !(x.Key==Startup && x.Value==StockStartup) &&
                            (x.Key != MainPackage || x.Value != Stock)) result.Add(x.Key,x.Value);
                if(FastLaunchActive())
                    result.Add("@FastLaunch",Digest("FastLaunch"));
                return result;
            }

            internal bool Pending { get { return interrupted != null; } }

            private void Scan(string dir,string prefix,State result)
            {
                Safe(dir);
                foreach (string path in Directory.GetFiles(dir,"*.upk"))
                {
                    string name = Path.GetFileName(path);
                    if (!Known.ContainsKey(name) && !customNames.Contains(name)) continue;
                    string next = prefix + name;
                    if(Managed(next))continue; // original DLC1 co-op files are explicitly watched
                    Validate(next);
                    result.Add(next,Hash(path));
                }
                foreach (string sub in Directory.GetDirectories(dir))
                    Scan(sub,prefix + Path.GetFileName(sub) + "/",result);
            }

            private State Snapshot()
            {
                State s = new State();
                foreach(string path in watched){
                    var file=Item(game,path);
                    if(File.Exists(file))s.Add(path,Hash(file));
                }
                foreach(var entry in Extras.Type)if(extensions.Contains(entry.Value) && !s.ContainsKey(entry.Key) && File.Exists(Item(game,entry.Key)))
                    s.Add(entry.Key,Hash(Item(game,entry.Key)));
                string main = Item(game,MainPackage);
                if (File.Exists(main)) s.Add(MainPackage,Hash(main));
                if ((interrupted==null || interrupted.Before.ContainsKey(Startup) || interrupted.After.ContainsKey(Startup))
                    && File.Exists(Item(game,Startup))) s.Add(Startup,Hash(Item(game,Startup)));
                if ((active==null || active.After.ContainsKey(Locale) || interrupted!=null) && File.Exists(Item(game,Locale)))
                    s.Add(Locale,Hash(Item(game,Locale)));
                if(cache!=null && (interrupted==null || interrupted.Before.ContainsKey(Profile) || interrupted.After.ContainsKey(Profile))
                    && Fields.Count>0 && s.ContainsKey(Locale) && File.Exists(cache))s.Add(Profile,Hash(Item(game,Profile)));
                Scan(Path.Combine(game,DLC),DLC,s);
                return s;
            }

            private void VerifyLive(State current)
            {
                if (active != null)
                {
                    foreach(string path in current.Keys.Where(Managed))
                    {
                        // Steam verification can put the original splash back
                        // during Fast Launch. Keep rejecting custom replacements.
                        if(path==Splash && FastLaunchActive() && Extras.Stock(path,current.Get(path)))continue;
                        // Generated profile INIs may reappear on launch. Preserve
                        // them as the player's settings, not a prior mod's files.
                        bool protectedPath=first.ContainsKey(path) ||
                            (releasedSettings.Contains(path)&&!path.StartsWith("Generated/Config/",StringComparison.Ordinal));
                        Need(!protectedPath||active.After.ContainsKey(path),"An unrelated file now occupies "+path+". Move it aside before switching.");
                    }
                    if(current.Continues(active.After,active.BindingOnly,releasedSettings))return;
                    foreach (string path in current.Keys.Union(active.After.Keys,CI))
                    {
                        if(Mutable(path)&&(current.ContainsKey(path)||releasedSettings.Contains(path)))continue;
                        Need(current.Get(path)==active.After.Get(path),
                            "A package is missing, changed or already in use by another mod: " + path +
                            ". Nothing was overwritten. Check " + active.Dir);
                    }
                    throw new InvalidOperationException("The installed files no longer match the backup record. No files were overwritten.");
                }
                HashSet<string> knownCores;
                Need(current.Get(MainPackage) == Stock || (Known.TryGetValue("SRGame.upk",out knownCores) && knownCores.Contains(current.Get(MainPackage))),
                    "The main SRGame.upk differs from the verified original. Save your manual copy and restore the stock package first.");
                foreach (var x in current)
                {
                    if (x.Key == MainPackage || x.Key==Profile || Extras.Stock(x.Key,x.Value)||Managed(x.Key)) continue;
                    if (x.Key==Startup) {
                        Need(x.Value==StockStartup || FontsByLocale.ContainsValue(x.Value),"Unrecognized Startup_INT.upk. Your HUD has been left untouched.");
                        continue;
                    }
                    if (x.Key==Locale) {
                        Need(TextSets.ContainsKey(x.Value),"Unrecognized SRGame.int. Your localization was left untouched.");
                        continue;
                    }
                    HashSet<string> hashes;
                    Need(Known.TryGetValue(Path.GetFileName(x.Key), out hashes) && hashes.Contains(x.Value),
                        "An unrelated file already occupies " + x.Key + ". Nothing was overwritten.");
                }
            }

            private void ReadFiles(string folder,string prefix,State result)
            {
                Safe(folder);
                foreach (string f in Directory.GetFiles(folder))
                {
                    string path = prefix + Path.GetFileName(f);
                    if (CI.Equals(path,MainPackage)) path = MainPackage;
                    else if(Extras.Modified.ContainsKey(path)&&desired.Contains(Extras.Type[path])) {
                        Need(desired.Contains(Extras.Type[path]) && Hash(f)==ExpectedExtra(path),"The optional mod failed verification.");
                    }
                    else if(CI.Equals(path,Startup)) path=Startup;
                    else if(CI.Equals(path,Locale)) path=Locale;
                    else if(path==Profile || Managed(path)){
                        if(Shade.Allowed(path))Shade.Verify(f,path);
                    }
                    else
                    {
                        Need(CI.Equals(prefix,DLC) || Intake.DlcPackage(path), "Unexpected build file: " + path);
                        if(CI.Equals(prefix,DLC))path = DLC + Path.GetFileName(f);
                    }
                    Validate(path);
                    Safe(f);
                    Need(new FileInfo(f).Length > 0, "Empty build file: " + path);
                    result.Add(path,Hash(f));
                }
                foreach (string dir in Directory.GetDirectories(folder))
                {
                    string path = prefix + Path.GetFileName(dir) + "/";
                    Need(CI.Equals(path,"CookedPCConsole/") || DLC.StartsWith(path,StringComparison.OrdinalIgnoreCase) ||
                        CI.Equals(path,"Localization/") || CI.Equals(path,"Localization/INT/") || CI.Equals(path,"Config/") ||
                        path=="Generated/"||path=="Generated/INT/"||path=="Generated/Config/"||
                        path=="Engine/"||path=="Engine/Config/"||path.StartsWith(DLC,StringComparison.Ordinal)||
                        path=="Movies/"||path=="Splash/"||path=="Splash/PC/"||
                        path=="Binaries/"||path=="Binaries/Win32/"||path=="Binaries/Win32/AO2Camera/"||
                        path.StartsWith("Binaries/Win32/reshade-shaders/",StringComparison.OrdinalIgnoreCase),
                        "Unexpected build folder: " + path);
                    ReadFiles(dir,path,result);
                }
            }

            private State Build(string root)
            {
                payload = Path.Combine(Absolute(root),"SRGame");
                Need(!Inside(payload,game) && !Inside(game,payload) && !Inside(payload,vault) && !Inside(vault,payload),
                    "Use a staged build outside SRGame and the backup folder.");
                Need(Directory.Exists(payload),"The staged build is missing its SRGame folder.");
                State target = new State();
                ReadFiles(payload,"",target);
                string reuse=Path.Combine(root,"reused.tsv");
                if(ConsumeStaging && File.Exists(reuse)){
                    Safe(reuse);
                    foreach(string line in File.ReadLines(reuse)){
                        string[] pair=line.Split('\t');
                        Need(pair.Length==2 && IsDigest(pair[0]) && pair[1]==Path.GetFileName(pair[1]) &&
                            !CI.Equals(pair[1],"SRGame.upk")&&!CI.Equals(pair[1],"Startup_INT.upk"),"Invalid reused map record.");
                        string rel=DLC+pair[1];
                        Need(Intake.DlcPackage(rel)&&active!=null&&active.After.Get(rel)==pair[0]&&!target.ContainsKey(rel),
                             "A previously installed map changed. Refresh before trying again.");
                        // Snapshot and VerifyLive re-hash the actual file before
                        // preparing the transaction. Only unchanged maps stay put.
                        target.Add(rel,pair[0]);
                    }
                }
                Need(target.Count != 0 || desired.Contains(Extras.Fast), "The staged build contains no packages.");
                foreach(var file in Extras.Modified) if(desired.Contains(Extras.Type[file.Key]))
                    Need(target.Get(file.Key)==ExpectedExtra(file.Key),"The optional mod is incomplete.");
                if(target.ContainsKey(Profile))Need(target.ContainsKey(Locale),"The supplied Documents labels require the matching game SRGame.int.");
                string originalHud=target.Get(Startup);
                string originalText=target.Get(Locale);
                if(HudPair!=null){
                    Need((HudPair.Length==2||HudPair.Length==4) && originalHud==HudPair[1] && target.ContainsKey(Startup),"The combined HUD changed after staging.");
                    originalHud=HudPair[0]??StockStartup;
                    // A layered overhaul preserves unrelated text. Check the
                    // source pairing as well as both final staged digests.
                    if(HudPair.Length==4){
                        Need(originalText!=null && originalText==HudPair[3],"The combined weapon text changed after staging.");
                        originalText=HudPair[2];
                    }
                }
                if((originalHud!=null&&FontsByLocale.ContainsValue(originalHud)) ||
                    (originalText!=null&&FontsByLocale.ContainsKey(originalText))) {
                    string expected;
                    Need(originalText!=null && FontsByLocale.TryGetValue(originalText,out expected)
                        && originalHud==expected,"Choose the updated weapon ZIP with its matching held HUD and English text.");
                }
                if (!target.ContainsKey(MainPackage)) target.Add(MainPackage,Stock);
                Track(target);
                return target;
            }

            // Compare matching section/key pairs rather than copying an archive author's
            // cached profile over the player's generated labels.
            private static Dictionary<string,string> Labels(string path){
                Safe(path);
                Need(new FileInfo(path).Length<4194304,"Weapon text is too large.");
                var result=new Dictionary<string,string>(CI);
                var repeated=new HashSet<string>(CI);
                string section="";
                foreach(var raw in File.ReadLines(path,new UnicodeEncoding(false,true,true))){
                    var line=raw.TrimStart();
                    if(line.StartsWith("[")&&line.EndsWith("]")){section=line;continue;}
                    int sep=line.IndexOf('=');
                    if(section==""||sep<=0||line.StartsWith(";"))continue;
                    var key=section+"\t"+line.Substring(0,sep);
                    if(result.ContainsKey(key))repeated.Add(key);
                    result[key]=line.Substring(sep+1);
                }
                foreach(var key in repeated)result.Remove(key);
                Need(result.Count>0,"No usable weapon labels in "+Path.GetFileName(path));
                return result;
            }
            private void Localize(State before,State after)
            {
                if(before.ContainsKey(Locale) && !after.ContainsKey(Locale))after.Add(Locale,StockLocale);
                if(!before.ContainsKey(Profile))return;
                bool late=active!=null&&!active.After.ContainsKey(Profile);
                if(before.Get(Locale)==after.Get(Locale)&&(!late||after.Get(Locale)==StockLocale)){after[Profile]=before[Profile];return;}
                // An overhaul's Documents labels can differ from its game labels.
                // Reversing the merge line-by-line cannot identify all such edits.
                // Use the verified original when returning to its game language.
                if(!after.ContainsKey(Profile)&&baseline!=null&&!late&&
                    baseline.Before.Get(Locale)==after.Get(Locale)&&baseline.Before.ContainsKey(Profile)&&
                    active.After.Get(Profile)==before.Get(Profile)){
                    string original=Item(Path.Combine(baseline.Dir,"Before"),Profile);
                    string destination=Item(payload,Profile);
                    Copy(original,destination,baseline.Before[Profile]);
                    after.Add(Profile,baseline.Before[Profile]);
                    return;
                }
                // Preserve the generated profile's unrelated entries, order and line endings.
                byte[] input=File.ReadAllBytes(Item(game,Profile));
                Need(input.Length>=2 && input[0]==255 && input[1]==254 && input.Length<4194304,
                    "Unexpected generated localization format. No files changed.");
                string[] lines=new UnicodeEncoding(false,false,true).GetString(input,2,input.Length-2).Split('\n');
                bool external=!TextSets.ContainsKey(after[Locale])||!TextSets.ContainsKey(before[Locale]);
                int column=external?0:TextSets[after[Locale]];
                Dictionary<string,string> prior=null,next=null,cached=null;
                if(external){
                    prior=Labels(Item(game,Locale));
                    var fileToRead=Item(payload,Locale);
                    if(!File.Exists(fileToRead)&&after[Locale]==before[Locale])fileToRead=Item(game,Locale);
                    if(!File.Exists(fileToRead))fileToRead=Original(Locale,after[Locale]);
                    next=Labels(fileToRead);
                    if(after.ContainsKey(Profile))cached=Labels(Item(payload,Profile));
                }
                string section="";
                for(int i=0;i<lines.Length;i++) {
                    string line=lines[i].TrimEnd('\r');
                    if(line.StartsWith("[") && line.EndsWith("]")){section=line;continue;}
                    int k=line.IndexOf('=');
                    if(k<=0)continue;
                    if(external){
                        string key=section+"\t"+line.Substring(0,k),oldValue,newValue,profileValue;
                        if(!prior.TryGetValue(key,out oldValue)||!next.TryGetValue(key,out newValue))continue;
                        string current=line.Substring(k+1);
                        string[] known;
                        bool library=Fields.TryGetValue(key,out known)&&known.Skip(2).Contains(current);
                        if(oldValue!=current&&!library)continue;
                        if(cached!=null&&cached.TryGetValue(key,out profileValue))newValue=profileValue;
                        if(newValue==current)continue;
                        lines[i]=line.Substring(0,k+1)+newValue+(lines[i].EndsWith("\r")?"\r":"");
                        continue;
                    }
                    string[] values;
                    if(!Fields.TryGetValue(section+"\t"+line.Substring(0,k),out values))continue;
                    if(!values.Skip(2).Contains(line.Substring(k+1)))continue;
                    lines[i]=line.Substring(0,k+1)+values[column]+(lines[i].EndsWith("\r")?"\r":"");
                }
                string file=Item(payload,Profile);Directory.CreateDirectory(Path.GetDirectoryName(file));
                using(var output=new FileStream(file,after.ContainsKey(Profile)?FileMode.Create:FileMode.CreateNew,FileAccess.Write))
                using(var writer=new StreamWriter(output,Encoding.Unicode))writer.Write(String.Join("\n",lines));
                after[Profile]=Hash(file);
            }

            private void Rollback(Session r)
            {
                Closed();
                Report("Recovering the preceding installation");
                State now = Snapshot();
                string previous = Path.Combine(r.Dir,"Before");
                string saved = Path.Combine(r.Dir,"Recovery-" + Guid.NewGuid().ToString("N").Substring(0,8));
                foreach (var x in now)
                    Need(x.Value == r.Before.Get(x.Key) || x.Value == r.After.Get(x.Key),
                        "An unrelated file is blocking recovery: " + x.Key);
                foreach (var x in r.Before)
                    if (now.Get(x.Key) != x.Value)
                        VerifyBackup(Item(previous,x.Key),x.Value);
                foreach (var x in now)
                    if (r.Before.Get(x.Key) != x.Value)
                        Move(Item(game,x.Key),Item(saved,x.Key),x.Value);
                foreach (var x in r.Before)
                {
                    if (now.Get(x.Key) == x.Value) continue;
                    string ready = Item(Path.Combine(saved,"Ready"),x.Key);
                    Copy(Item(previous,x.Key),ready,x.Value);
                    Move(ready,Item(game,x.Key),x.Value);
                }
                Need(r.Before.Same(Snapshot()), "Recovery needs manual inspection at " + r.Dir);
                Mark(r,"Reverted");
            }

            // Until custom files are gone, an older kit must stop rather than silently
            // omit them on restore. Once clear, expose the checked standard history.
            private void ReleaseLegacy()
            {
                foreach (Session r in loaderSessions)
                    if (r.Marker == "LoaderApplied") Mark(r,"Applied");
                loaderSessions.Clear();
            }

            private void CheckPaths(string dir,State before,State after)
            {
                // Recovery uses a longer path than normal staging. Check that it
                // can be used before moving even the first installed package.
                foreach (string rel in before.Keys.Union(after.Keys,CI))
                {
                    string longest = Path.Combine(dir,"Recovery-00000000","Ready",rel.Replace('/','\\'));
                    string installed = Item(game,rel);
                    Need(SameVolume(installed,vault)||rel.StartsWith("Generated/",StringComparison.Ordinal),
                        "The target and backup vault must share a drive: "+rel);
                    foreach (string candidate in new[] {longest,installed})
                    {
                        Need(candidate.Length < 260 && Path.GetDirectoryName(candidate).Length < 248,
                            "This package name is too long for safe backup and recovery: " + rel);
                        Safe(candidate);
                    }
                    Need(!Directory.Exists(installed),"A directory occupies the selected file path: " + installed);
                }
            }

            private static void SpaceFor(string directory,long bytes){
                var volume=new DriveInfo(Path.GetPathRoot(directory));
                long free=volume.AvailableFreeSpace;
                if(free<bytes)throw new IOException("Free at least "+Math.Ceiling((bytes-free)/1073741824d*10)/10+
                    " GiB more on "+volume.Name+" to keep room for backup and recovery. No game files changed.");
            }
            private bool CanTake(string source,bool restore){
                return ConsumeStaging && source==payload && !restore &&
                    Inside(source,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"SpecOps Loader\Staging")) &&
                    CI.Equals(Path.GetPathRoot(source),Path.GetPathRoot(vault));
            }
            private byte[] consolePatch;
            private bool bindingOnly;
            private static byte[] IniBytes(byte[] bytes,bool encrypt){
                // Same AES-CBC and PKCS#7 representation as the game's generated INIs.
                byte[] key={0x9C,0x49,0xB7,0x2A,0x51,0x94,0x66,0x8F,0xE1,0xE2,0x6A,0x0A,0x4B,0x2A,0x68,0x29};
                using(var aes=Aes.Create())
                using(var transform=encrypt ? aes.CreateEncryptor(key,new byte[16]) : aes.CreateDecryptor(key,new byte[16]))
                    return transform.TransformFinalBlock(bytes,0,bytes.Length);
            }
            private static string BytesHash(byte[] bytes){
                using(var sha=SHA256.Create())return Hex(sha.ComputeHash(bytes));
            }
            private static byte[] ConsoleChange(byte[] bytes,bool slider){
                // Decode losslessly, including non-ASCII values and original line endings.
                var encoding=Encoding.GetEncoding(28591);
                bool encrypted=bytes.Length!=0 && bytes.Length%16==0;
                byte[] plain=bytes;
                if(encrypted){
                    try{plain=IniBytes(bytes,false);}
                    catch(CryptographicException){encrypted=false;}
                }
                var lines=encoding.GetString(plain).Split('\n');
                bool engine=false,changed=false;
                const string stock="Engine.Console",mod="FOVMod.FOVModConsole";
                for(int i=0;i<lines.Length;i++){
                    string raw=lines[i],trim=raw.Trim();
                    if(trim.StartsWith("[")){engine=CI.Equals(trim,"[Engine.Engine]");continue;}
                    if(!engine)continue;
                    int eq=raw.IndexOf('=');
                    if(eq<0 || !CI.Equals(raw.Substring(0,eq).Trim(),"ConsoleClassName"))continue;
                    var value=raw.Substring(eq+1).Trim();
                    if(!CI.Equals(value,slider?stock:mod))continue;
                    int start=raw.IndexOf(value,eq+1,StringComparison.Ordinal);
                    lines[i]=raw.Substring(0,start)+(slider?mod:stock)+raw.Substring(start+value.Length);
                    changed=true;
                }
                if(!changed)return null;
                byte[] updated=encoding.GetBytes(String.Join("\n",lines));
                return encrypted?IniBytes(updated,true):updated;
            }
            private void PlanConsole(State before,State after,bool supplied) {
                if(cache==null)return;
                // UE3 can keep a stale Documents class when BranchEngine files share
                // a timestamp. Select the console by the FINAL package pair.
                bool slider=after.ContainsKey(Extras.FovFile);
                string path=Item(game,ConsoleCache);
                Session owner;
                bool explicitIni=first.TryGetValue(ConsoleCache,out owner);
                bool derived=!supplied&&!explicitIni;
                if(derived){
                    // Preserve the latest graphics settings, even on Restore.
                    after.Remove(ConsoleCache);
                    if(before.ContainsKey(ConsoleCache)){
                        after.Add(ConsoleCache,before[ConsoleCache]);
                        bindingOnly=true;
                    }
                }else if(supplied)path=Item(payload,ConsoleCache);
                else {
                    path=Item(Path.Combine(owner.Dir,"Before"),ConsoleCache);
                    if(owner.Before.ContainsKey(ConsoleCache)){
                        after[ConsoleCache]=owner.Before[ConsoleCache];
                        // Releasing an explicit INI may still require a console
                        // class change when a slider remains selected.
                        bindingOnly=true;
                    }
                    else {after.Remove(ConsoleCache);return;}
                }
                if(!File.Exists(path))return; // first launch will generate it
                if(slider){
                    string hash=after[Extras.FovFile];
                    if((hash!=Extras.Modified[Extras.FovFile] && hash!=Extras.AO2Hash && hash!=Extras.AO2FullCameraHash) ||
                        after.Get(ConsoleBranch)!=Extras.Modified[ConsoleBranch])return;
                }else{
                    // Don't take ownership of a manually installed console or a custom branch.
                    if(!before.ContainsKey(Extras.FovFile)&&File.Exists(Item(game,Extras.FovFile)))return;
                    string branch=after.Get(ConsoleBranch);
                    if(branch==null&&!before.ContainsKey(ConsoleBranch)&&File.Exists(Item(game,ConsoleBranch)))
                        branch=Hash(Item(game,ConsoleBranch));
                    if(branch!=null&&!Extras.Stock(ConsoleBranch,branch))return;
                }
                if(new FileInfo(path).Length>16*1024*1024)return;
                byte[] bytes=File.ReadAllBytes(path);
                string original=BytesHash(bytes);
                Need((derived&&!before.ContainsKey(ConsoleCache)) || original==(derived?before:after).Get(ConsoleCache),
                    "SREngine.ini changed while preparing the console. Retry with the game closed.");
                consolePatch=ConsoleChange(bytes,slider);
                if(consolePatch==null)return;
                if(!watched.Contains(ConsoleCache)){
                    watched.Add(ConsoleCache);
                    before.Add(ConsoleCache,original);
                }
                bindingOnly=!supplied;
                after[ConsoleCache]=BytesHash(consolePatch);
                Report("Updating the cached console for " + (slider?"the FOV slider":"the original game"));
            }

            private void Execute(State before, State after, bool restore)
            {
                Closed();
                Need(sequence<Int32.MaxValue,"Backup sequence exhausted. Keep the backup history intact.");
                string id = "Session-" + (sequence+1).ToString("D6") + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") +
                    "-" + Guid.NewGuid().ToString("N").Substring(0,6);
                var r = new Session { Before = before, After = after, Action = restore ? "Restore" : "Install" };
                // Preserve the -Loader suffix and existing journal format so
                // earlier releases can still read the same recovery records.
                if (r.Extended) id += "-v2-Loader";
                string published = Path.Combine(vault,id);
                r.Dir = Path.Combine(vault,"Pending-" + id.Substring("Session-".Length));
                CheckPaths(published,before,after);
                r.Origin = baseline == null ? id : baseline.Origin;
                r.Pin = r.PlanPin(bindingOnly);
                string old = Path.Combine(published,"Before"), incoming = Path.Combine(r.Dir,"Incoming");
                Need(!Directory.Exists(r.Dir) && !Directory.Exists(published),"Backup path already exists.");
                // Account for files kept in the first backup and for copies needed
                // by recovery. Same-drive private staging uses renames, not copies.
                long reserve=256L*1024*1024;
                foreach(var oldFile in before){
                    string key=oldFile.Key;
                    if(oldFile.Value!=after.Get(key)||baseline==null||
                       ((Managed(key)||key==Profile)&&!first.ContainsKey(key)))
                        reserve+=new FileInfo(Item(game,key)).Length;
                }
                var sources=new Dictionary<string,string>(CI);
                int placed = 0;
                int changes = after.Count(x=>before.Get(x.Key) != x.Value);
                foreach (var x in after)
                {
                    if (before.Get(x.Key) == x.Value) continue;
                    if(x.Key==ConsoleCache && consolePatch!=null){
                        sources.Add(x.Key,null);
                        reserve+=consolePatch.Length;
                        continue;
                    }
                    bool stock = (x.Key == MainPackage && x.Value == Stock) || (x.Key==Locale && x.Value==StockLocale) || (x.Key==Startup && x.Value==StockStartup);
                    string source=BackupRoot(x.Key,x.Value);
                    if(source==null&&!restore){
                        if(stock||Extras.Stock(x.Key,x.Value)){
                            string staged=Item(payload,x.Key);
                            Need(File.Exists(staged)&&Hash(staged)==x.Value,
                                "The original "+x.Key+" is unavailable. Restore the original game files before switching this selection.");
                        }
                        source=payload;
                    }
                    Need(source!=null && File.Exists(Item(source,x.Key)),"The backup or staged file is missing: "+x.Key);
                    sources.Add(x.Key,source);
                    if(!CanTake(source,restore))reserve+=new FileInfo(Item(source,x.Key)).Length;
                }
                SpaceFor(vault,reserve);
                if(cache!=null&&!SameVolume(vault,cache)){
                    long profileBytes=0;
                    foreach(var pair in sources.Where(x=>x.Key.StartsWith("Generated/",StringComparison.Ordinal)))
                        profileBytes+=pair.Value==null?consolePatch.Length:new FileInfo(Item(pair.Value,pair.Key)).Length;
                    foreach(var pair in before.Where(x=>x.Key.StartsWith("Generated/",StringComparison.Ordinal)&&x.Value!=after.Get(x.Key)))
                        profileBytes+=new FileInfo(Item(game,pair.Key)).Length;
                    if(profileBytes>0)SpaceFor(cache,profileBytes+1024*1024);
                }
                Directory.CreateDirectory(r.Dir);
                try {
                foreach(var x in after){
                    if(before.Get(x.Key)==x.Value)continue;
                    string source=sources[x.Key];
                    Report("Preparing " + (++placed) + " of " + changes + "   " + Path.GetFileName(x.Key));
                    string dest=Item(incoming,x.Key);
                    if(x.Key==ConsoleCache && consolePatch!=null){
                        Directory.CreateDirectory(Path.GetDirectoryName(dest));
                        using(var stream=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                            stream.Write(consolePatch,0,consolePatch.Length);
                        Need(Hash(dest)==x.Value,"Staged console setting failed verification.");
                        continue;
                    }
                    string src=Item(source,x.Key);
                    if(CanTake(source,restore)){
                        // Claim only this operation's private output. User inputs and
                        // the original backups are never consumed by this shortcut.
                        Safe(src);Safe(dest);
                        Directory.CreateDirectory(Path.GetDirectoryName(dest));
                        File.Move(src,dest);
                        Need(Hash(dest)==x.Value,"Staged package changed: "+x.Key);
                    }else Copy(src,dest,x.Value);
                }
                Report("Verifying the existing files before switching");
                Need(before.Same(Snapshot()),"Files changed during preparation. No packages were moved.");
                Closed();
                Prepare(r);
                // Publish a fully written journal in one same-directory rename.
                // A crash during staging leaves all game files untouched.
                Safe(r.Dir);
                Safe(published);
                Need(CI.Equals(Path.GetDirectoryName(r.Dir),vault) && CI.Equals(Path.GetDirectoryName(published),vault),
                    "Unexpected backup path.");
                for(int attempt=0;;attempt++){
                    Closed();
                    try { Directory.Move(r.Dir,published); break; }
                    catch(IOException e){
                        // A reader may briefly hold the new directory open.
                        // Only retry this atomic publish, never a game move.
                        int reason=e.HResult & 0xffff;
                        if((reason!=5 && reason!=32 && reason!=33) ||
                           !Directory.Exists(r.Dir) || Directory.Exists(published))throw;
                        if(attempt==4)throw new InvalidOperationException(
                            "Windows could not open the backup folder for this installation. No game files were changed. Close programs using it and check write access.\r\n"+vault,e);
                        Thread.Sleep(80<<attempt);
                        Safe(r.Dir);
                        Safe(published);
                    }
                }
                } catch {
                    // This private proposal hasn't been published. Only remove
                    // this attempt's incoming files, never a backup or game file.
                    if(!Directory.Exists(published)&&Directory.Exists(r.Dir)&&CI.Equals(Path.GetDirectoryName(r.Dir),vault)){
                        foreach(string rel in sources.Keys){
                            try { File.Delete(Item(incoming,rel)); }
                            catch(IOException){} catch(UnauthorizedAccessException){}
                        }
                    }
                    throw;
                }
                r.Dir = published;
                incoming = Path.Combine(published,"Incoming");
                try
                {
                    // The first backup must include unchanged originals as well.
                    foreach (var x in before)
                    {
                        bool newProfile=x.Key==Profile && baseline!=null && !baseline.Before.ContainsKey(Profile) && !profileCreated;
                        if (x.Value == after.Get(x.Key) && (baseline==null || (Managed(x.Key)||Extras.Type.ContainsKey(x.Key)||newProfile)&&!first.ContainsKey(x.Key)))
                            Copy(Item(game,x.Key),Item(old,x.Key),x.Value);
                    }
                    Report("Backing up current packages");
                    int backed=0,backupTotal=before.Count(x=>after.Get(x.Key)!=x.Value);
                    foreach (var x in before)
                    {
                        if (x.Value == after.Get(x.Key)) continue;
                        Report("Backing up "+(++backed)+" of "+backupTotal+"   "+Path.GetFileName(x.Key));
                        Move(Item(game,x.Key),Item(old,x.Key),x.Value);
                        Need(Hash(Item(old,x.Key)) == x.Value, "Backup failed verification: " + x.Key);
                    }
                    placed = 0;
                    foreach (var x in after)
                    {
                        if (x.Value == before.Get(x.Key)) continue;
                        Report((restore ? "Restoring " : "Installing ") + (++placed) + " of " + changes +
                            "   " + Path.GetFileName(x.Key));
                        Move(Item(incoming,x.Key),Item(game,x.Key),x.Value);
                    }
                    Report("Checking installed package hashes");
                    Need(after.Same(Snapshot()),"Post-install verification failed.");
                    Mark(r,after.Keys.Any(Custom) ? "LoaderApplied" : "Applied");
                }
                catch (Exception error)
                {
                    try { Rollback(r); }
                    catch (Exception recovery)
                    {
                        throw new InvalidOperationException("Recovery is pending. Close the game and use Restore. " +
                            recovery.Message + " Backups: " + r.Dir,error);
                    }
                    throw new InvalidOperationException("The previous setup was recovered. " + error.Message,error);
                }
                if (!after.Keys.Any(Custom)) ReleaseLegacy();
            }

            internal string Change(string buildRoot,bool restore,string[] selected=null)
            {
                Closed();
                Need(CI.Equals(Path.GetPathRoot(game),Path.GetPathRoot(vault)),
                    "The game and backup location must be on the same drive.");
                string exe = Path.Combine(gameRoot,"Binaries","Win32","SpecOpsTheLine.exe");
                Safe(exe);
#if !LOADER_QA
                Need(File.Exists(exe),"Install the loader beside the Binaries and SRGame folders of Spec Ops: The Line.");
#endif
                // Hold only read access. Exclusive sharing also prevents a new game
                // launch while files are being moved between the game and the vault.
                using (FileStream gameLock = File.Exists(exe)
                    ? new FileStream(exe,FileMode.Open,FileAccess.Read,FileShare.None) : null)
                {
                    if (interrupted != null)
                    {
                        Need(restore,"A change was interrupted. Use Restore to recover the previous setup first.");
                        Rollback(interrupted);
                        if (active == null || !active.After.Keys.Any(Custom)) ReleaseLegacy();
                        return "Recovered and verified the setup from before the interruption.";
                    }
                    if (active == null) CheckMissingHistory();
                    if (active == null || !active.After.Keys.Any(Custom)) ReleaseLegacy();
                    if (restore && active == null) return "No managed installation record was found. If mods are still active, check the backup folder.\r\n"+vault;
                    if(selected!=null){
                        ao2Camera=selected.Contains(Extras.AO2);
                        Need(selected.Count(k=>Extras.Scope(k)=="Slider")<=1,"Select just one FOV slider.");
                        desired.UnionWith(selected.Select(Extras.Scope));
                    }
                    var starting=desired.Except(extensions).ToArray();
                    extensions.UnionWith(desired);
                    State after;
                    if (restore)
                    {
                        Report("Verifying the original backup");
                        after = new State();
                        // Mutable files get their current ownership interval's
                        // original below. It may postdate the first installation.
                        foreach(var previous in baseline.Before)
                            if(!Mutable(previous.Key))after.Add(previous.Key,previous.Value);
                        string prev = Path.Combine(baseline.Dir,"Before");
                        foreach (var x in after)
                            VerifyBackup(Item(prev,x.Key),x.Value);
                    }
                    else
                    {
                        Report("Reading the selected build");
                        after = Build(buildRoot);
                    }
                    Report("Checking installed files");
                    bool suppliedConsole=!restore && after.ContainsKey(ConsoleCache);
                    State before = Snapshot();
                    // Check every original that Fast Launch has already backed
                    // up, even after a switch temporarily restored the movies.
                    // Do this before moving any good copy out of the game.
                    bool managedSplash=desired.Contains(Extras.Fast) && active!=null &&
                        before.ContainsKey(Splash) && before[Splash]==active.After.Get(Splash) &&
                        !Extras.Stock(Splash,before[Splash]);
                    if(desired.Contains(Extras.Fast)){
                        foreach(var file in Extras.Original){
                            if(Extras.Type[file.Key]!=Extras.Fast || !first.ContainsKey(file.Key))continue;
                            string backup=BackupRoot(file.Key,file.Value);
                            Need(backup!=null,"Fast Launch needs a verified original backup of "+file.Key+". Check "+vault);
                            VerifyBackup(Item(backup,file.Key),file.Value);
                        }
                    }
                    foreach(var rel in Extras.Type.Where(p=>starting.Contains(p.Value)).Select(p=>p.Key)){
                        if(rel==Splash && managedSplash)continue;
                        Need(Extras.Original.ContainsKey(rel) ? before.Get(rel)==Extras.Original[rel] : !before.ContainsKey(rel),
                             "A required original file is missing or changed. No files were replaced. Check "+rel);
                    }
                    VerifyLive(before);
                    if(restore&&before.ContainsKey(Profile)&&!active.After.ContainsKey(Profile)&&!after.ContainsKey(Profile))
                        after.Add(Profile,before[Profile]);
                    foreach(var x in before)
                        if(Mutable(x.Key)&&!first.ContainsKey(x.Key)&&!after.ContainsKey(x.Key))
                            after.Add(x.Key,x.Value);
                    foreach(var x in first){
                        if(!restore && x.Key==Profile)continue;
                        if(!restore && desired.Contains(Extras.Fast) && Extras.Type.ContainsKey(x.Key) && Extras.Type[x.Key]==Extras.Fast)continue;
                        string previous=x.Value.Before.Get(x.Key);
                        if(!after.ContainsKey(x.Key)&&previous!=null)after.Add(x.Key,previous);
                    }
                    foreach(var x in Extras.Original)
                        if(extensions.Contains(Extras.Type[x.Key]) && !desired.Contains(Extras.Type[x.Key])
                           && !after.ContainsKey(x.Key)&&!first.ContainsKey(x.Key))after[x.Key]=x.Value;
                    if(before.ContainsKey(Startup) && !after.ContainsKey(Startup))after.Add(Startup,StockStartup);
                    if(!restore)Localize(before,after);
                    PlanConsole(before,after,suppliedConsole);
                    if (!restore && active != null && before.Same(after)) return "This selection is already installed and verified.";
                    Execute(before,after,restore);
                    return restore ? "Restored the original setup and verified all managed files."
                        : "Installed and verified " + after.Count(x => x.Key != MainPackage || x.Value != Stock) + " packages.";
                }
            }
        }

        internal static T Exclusive<T>(Func<T> work)
        {
#if LOADER_QA
            // A marked test installation has its own private game directory and vault.
            string name = @"Local\SpecOpsSquadTest-" + Digest(AppDomain.CurrentDomain.BaseDirectory.ToUpperInvariant()).Substring(0,16);
#else
            string name = @"Local\SpecOpsSquadDeploy-v1";
#endif
            using (var gate = new Mutex(false,name))
            {
                bool acquired;
                try { acquired = gate.WaitOne(2000); } catch (AbandonedMutexException) { acquired = true; }
                Need(acquired,"Another installer is already running. Wait for it to finish.");
                try { return work(); }
                finally { gate.ReleaseMutex(); }
            }
        }

        internal static string OriginalFile(string gameRoot,string rel,string expectedSha)
        {
            return Exclusive(() => new Operation(gameRoot,null).Original(rel,expectedSha));
        }

        public static string Apply(string gameRoot,string buildRoot,Action<string> status)
        {
            return Exclusive(() => new Operation(gameRoot,status).Change(buildRoot,false));
        }
        internal static string Apply(string gameRoot,string buildRoot,Action<string> status,string[] extras,string[] hud=null)
        {
            return Exclusive(() => new Operation(gameRoot,status){HudPair=hud,ConsumeStaging=true}.Change(buildRoot,false,extras));
        }

        public static string Restore(string gameRoot,Action<string> status)
        {
            return Exclusive(() => new Operation(gameRoot,status).Change(null,true));
        }

        public static Dictionary<string,string> Active(string gameRoot)
        {
            return Exclusive(() => new Operation(gameRoot,null).Installed());
        }

        // Reproduce the selection fingerprint written by 1.0.7 without
        // changing the game, reading mod archives or rewriting any record.
        internal static Dictionary<string,string> LegacyActive(string gameRoot)
        {
            return Exclusive(() => new Operation(gameRoot,null,true).Installed());
        }

        internal static bool Restored(string gameRoot,string record){
            return Exclusive(()=>new Operation(gameRoot,null).Restored(record));
        }
        public static bool NeedsRecovery(string gameRoot)
        {
            return Exclusive(() => new Operation(gameRoot,null).Pending);
        }
    }
}
