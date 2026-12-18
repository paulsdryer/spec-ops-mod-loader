using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
namespace LineLoader {
    // Pinned, verified data-only conversions. Never run an archive script.
    internal static class Extras {
        internal const string Fast="Fast";
        internal const string AO2="AO2";
        internal const string FovFile="CookedPCConsole/FOVMod.upk";
        internal const string AO2Hash="47df926626b9405376c1ad25b59691e52f7e496eb132282a70c3cc34b51e780f";
        // v1.5.0 Full ships the original camera, before the standalone menu fixes.
        internal const string AO2FullCameraHash="3b5b4362160da0bcbbdc988b39b7a276444019e87ac24d14ed75bc47a8d35e08";
        internal static string Scope(string kind){return kind==AO2?"Slider":kind;}
        internal static readonly Dictionary<string,string> Type=new Dictionary<string,string>();
        internal static readonly Dictionary<string,string> Original=new Dictionary<string,string>();
        internal static readonly Dictionary<string,string> Modified=new Dictionary<string,string>();
        static Extras(){
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Supported")){
                if(stream==null)return;
                using(var reader=new StreamReader(stream)){
                    string line;
                    while((line=reader.ReadLine())!=null){
                        var a=line.Split('\t'); Type.Add(a[1],a[0]);
                        if(a[2]!="-")Original.Add(a[1],a[2]);
                        if(a[3]!="-")Modified.Add(a[1],a[3]);
                    }
                }
            }
        }
        internal static bool Stock(string path,string value){string hash;return Original.TryGetValue(path,out hash)&&value==hash;}
        internal static string Classify(string h) {
            switch(h){
                case "861471b8848052858f2c22d92c13f4e1d9587356156619a3d60cbfadde0d6a54":return AO2;
                case "7b19135eba1e108cd595b5d8c9aad8d8a4c573ec55fc1101403a4c8bf1bb5458":return Fast;
                case "a835e629f329f2171012b7c3b75972cf8821c3822d2776b4f2b8e4cb546eeaa5":return "Slider";
                case "891988381a7bf7b5be98b54e75a73b31d1bf5eec6520f8dc66731929c00e5a9d":return "Updates";
            }
            return null;
        }
        internal static string Title(string kind) {
            if(kind==AO2)return "AO2 FOV Slider";
            return kind==Fast ? "Fast Launch" : kind=="Slider" ? "Spec Ops FOV Slider" : "Disable Update Check";
        }
        internal static Dictionary<string,string> Entries(string kind) {
            return Type.Where(p=>p.Value==Scope(kind)).ToDictionary(p=>p.Key,p=>kind,StringComparer.OrdinalIgnoreCase);
        }
        static string Hash(Stream input) {
            using(var sha=SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();
        }
        static string Hash(byte[] data) {
            using(var input=new MemoryStream(data,false))return Hash(input);
        }
        static void Require(bool ok){
            if(!ok)throw new InvalidDataException("The selected add-on or its original game data failed verification.");
        }
        static byte[] Member(ZipArchive zip,string path,int size) {
            var entry=zip.Entries.SingleOrDefault(e=>e.FullName.Replace('\\','/')==path);
            Require(entry!=null && entry.Length==size);
            using(var input=entry.Open())
            using(var reader=new BinaryReader(input)){
                var result=reader.ReadBytes(size);
                Require(result.Length==size && input.ReadByte()==-1);
                return result;
            }
        }
        internal static void Stage(string kind,string root,string source,string gameRoot) {
            // Read only the selected archive. Fast Launch is represented by the
            // transaction's list of original movies and splash, never its BAT.
            using(var file=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.Read)){
                Require(file.Length<=1024*1024 && kind!=null && Classify(Hash(file))==kind);
                if(kind==Fast)return;
                file.Position=0;
                using(var zip=new ZipArchive(file,ZipArchiveMode.Read)){
                    foreach(string rel in Entries(kind).Keys){
                        byte[] output;
                        if(kind=="Updates"){
                            var patch=Member(zip,"DisableUpdateCheck/Game/SRGame/"+rel+".PackagePatch",376);
                            var original=Engine.OriginalFile(gameRoot,rel,Original[rel]);
                            output=UpdatePatch(original,patch,Original[rel]);
                        }else{
                            string prefix=kind==AO2?"SRGame/":"Spec Ops FOV Slider/Install/SRGame/";
                            output=Member(zip,prefix+rel,rel==FovFile?(kind==AO2?21993:14607):1184);
                        }
                        Require(Hash(output)==(kind==AO2&&rel==FovFile?AO2Hash:Modified[rel]));
                        var dest=Path.Combine(root,"SRGame",rel);
                        Directory.CreateDirectory(Path.GetDirectoryName(dest));
                        using(var f=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                            f.Write(output,0,output.Length);
                    }
                }
            }
        }

        // Disable Update Check supplies one export in a PackagePatch. Both input
        // hashes are pinned, so only this known package layout can reach here.
        static int I(byte[] data,int at){return BitConverter.ToInt32(data,at);}
        static void Put(byte[] data,int at,int value){Buffer.BlockCopy(BitConverter.GetBytes(value),0,data,at,4);}
        static byte[] UpdatePatch(string original,byte[] patch,string expected) {
            byte[] raw;
            using(var f=new FileStream(original,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var reader=new BinaryReader(f)){
                Require(f.Length==1571567);
                raw=reader.ReadBytes((int)f.Length);
            }
            Require(Hash(raw)==expected && I(raw,109)==2 && I(raw,113)==4);
            Require(I(patch,0)==2 && BitConverter.ToInt64(patch,4)==20192 &&
                BitConverter.ToInt64(patch,12)==191 && BitConverter.ToInt64(patch,20)==32720 &&
                I(patch,28)==1 && BitConverter.ToInt64(patch,32)==1227 && I(patch,40)==66);
            // Keep the summary following the compression table, clearing the
            // compression flag, codec and chunk count for the uncompressed UPK.
            var result=new byte[6036498];
            Buffer.BlockCopy(raw,0,result,0,109);
            Put(result,21,I(raw,21)&~0x02000000);
            Buffer.BlockCopy(raw,181,result,117,160);
            int offset=277,compressed=341;
            for(int chunk=117;chunk<181;chunk+=16){
                int size=I(raw,chunk+4),packed=I(raw,chunk+12);
                Require(I(raw,chunk)==offset && I(raw,chunk+8)==compressed &&
                    BitConverter.ToUInt32(raw,compressed)==0x9e2a83c1u &&
                    I(raw,compressed+4)==131072 && I(raw,compressed+12)==size);
                int count=(size+131071)/131072,table=compressed+16,pos=table+count*8,end=offset+size;
                Require(I(raw,compressed+8)==compressed+packed-pos);
                for(int b=0;b<count;b++,table+=8){
                    int bytes=I(raw,table),length=I(raw,table+4);
                    Require(bytes>0 && bytes<=raw.Length-pos && length>0 &&
                        length<=131072 && length<=end-offset);
                    new LzoBlock(raw,pos,bytes,result,offset,length).Expand();
                    pos+=bytes;
                    offset+=length;
                }
                compressed+=packed;
                Require(offset==end && pos==compressed);
            }
            // Export 1227 is OnlineSubsystem.CheckForMCPUpdatesAndShowUI.
            const int export=692693;
            Require(offset==6036431 && compressed==raw.Length &&
                I(result,export+32)==125 && I(result,export+36)==3054036);
            Put(result,export+32,66);
            Put(result,export+36,6036432);
            Buffer.BlockCopy(patch,44,result,6036432,66);
            return result;
        }

        // Bounded LZO1X decoder for the verified retail Engine package only.
        sealed class LzoBlock {
            readonly byte[] data,dest;
            readonly int end,first,last;
            int p,q;
            internal LzoBlock(byte[] src,int at,int size,byte[] target,int start,int length){
                data=src;p=at;end=at+size;dest=target;q=first=start;last=start+length;
                Require(last<=dest.Length);
            }
            int Read(){Require(p<end);return data[p++];}
            int Extended(int n,int mask){
                if(n!=0)return n;
                int v;
                while((v=Read())==0)mask+=255;
                return mask+v;
            }
            void Literals(int n){
                Require(n<=end-p && n<=last-q);
                Buffer.BlockCopy(data,p,dest,q,n);p+=n;q+=n;
            }
            internal void Expand(){
                int preceding=0;
                if(data[p]>17){preceding=Read()-17;Literals(preceding);}
                for(;;){
                    int token=Read(),length,distance;
                    if(token<16){
                        if(preceding==0){
                            preceding=Extended(token,15)+3;
                            Literals(preceding);
                            continue;
                        }
                        length=preceding>=4?3:2;
                        distance=(preceding>=4?2049:1)+(token>>2)+(Read()<<2);
                    }else if(token>=64){
                        length=(token>>5)+1;
                        distance=1+((token>>2)&7)+(Read()<<3);
                    }else{
                        int mask=token>=32?31:7;
                        length=Extended(token&mask,mask)+2;
                        distance=(Read()|(Read()<<8))>>2;
                        if(token>=32)distance++;
                        else{
                            distance+=(token&8)<<11;
                            if(distance==0){Require(p==end && q==last);return;}
                            distance+=16384;
                        }
                    }
                    Require(distance<=q-first && length<=last-q);
                    // Matches may overlap their own output.
                    while(length-->0){dest[q]=dest[q-distance];q++;}
                    preceding=data[p-2]&3;
                    Literals(preceding);
                }
            }
        }
    }
}
