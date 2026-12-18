using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Diagnostics;
using System.Security.Cryptography.X509Certificates;
namespace LineLoader {
 internal static class Shade {
    internal const string Prefix="Binaries/Win32/";
    private const string Camera=Prefix+"AO2Camera/AO2Camera.fx", License=Prefix+"ReShade-LICENSE.md";
    private static readonly StringComparer CI=StringComparer.OrdinalIgnoreCase;
    private static readonly string[] texture={".bmp",".png",".jpg",".jpeg",".dds",".tga",".webp",".hdr",".exr"};
    internal static string Target(string name){
        var p=name.Split('/');
        var leaf=p.Last();
        if(CI.Equals(name,Camera)||name.EndsWith("/"+Camera,StringComparison.OrdinalIgnoreCase))return Camera;
        if(CI.Equals(name,License)||name.EndsWith("/"+License,StringComparison.OrdinalIgnoreCase))return License;
        if(CI.Equals(leaf,"d3d9.dll"))return Prefix+"d3d9.dll";
        if(CI.Equals(leaf,"ReShade.ini"))return Prefix+"ReShade.ini";
        if(leaf.EndsWith(".ini",StringComparison.OrdinalIgnoreCase))return Prefix+leaf;
        int idx=Array.FindIndex(p,s=>CI.Equals(s,"reshade-shaders"));
        if(idx>=0&&p.Length>idx+2){
            string folder=CI.Equals(p[idx+1],"Shaders")?"Shaders":CI.Equals(p[idx+1],"Textures")?"Textures":null;
            if(folder!=null){
                string rel=Prefix+"reshade-shaders/"+folder+"/"+String.Join("/",p.Skip(idx+2));
                if(Allowed(rel))return rel;
            }
        }
        return null;
    }
    internal static bool Allowed(string path){
        if(path==null||!path.StartsWith(Prefix,StringComparison.Ordinal))return false;
        if(path==Camera||path==License)return true;
        var q=path.Substring(Prefix.Length).Split('/');
        if(q.Length>16||q.Any(s=>String.IsNullOrWhiteSpace(s)||s.Length>120||s.TrimEnd(' ','.')!=s||
            s.IndexOfAny(Path.GetInvalidFileNameChars())>=0||
            System.Text.RegularExpressions.Regex.IsMatch(s,@"^(?:NUL|CON|AUX|PRN|COM[1-9]|LPT[1-9])(?:\.|$)",System.Text.RegularExpressions.RegexOptions.IgnoreCase)))return false;
        string leaf=q.Last(),ext=Path.GetExtension(leaf).ToLowerInvariant();
        if(q.Length==1)return leaf=="d3d9.dll"||(ext==".ini" && !CI.Equals(leaf,"desktop.ini") && !CI.Equals(leaf,"steam_emu.ini"));
        if(q.Length<3||q[0]!="reshade-shaders")return false;
        return q[1]=="Shaders"?(ext==".fx"||ext==".fxh"||ext==".h"||ext==".hlsl"||ext==".inc"):
               q[1]=="Textures"&&texture.Contains(ext);
    }
    static void Require(bool ok,string text){if(!ok)throw new InvalidDataException(text);}
    internal static void Verify(string file,string rel){
        Require(Allowed(rel),"Invalid ReShade path.");
        if(rel==Prefix+"d3d9.dll"){
            const string msg="This loader supports 32-bit ReShade for Direct3D 9. Other DLLs are not installed.";
            using(var f=new BinaryReader(File.OpenRead(file))){
                Require(f.BaseStream.Length>1024&&f.BaseStream.Length<64*1024*1024&&f.ReadUInt16()==0x5a4d,msg);
                f.BaseStream.Position=60;long pe=f.ReadUInt32();
                Require(pe>=64&&pe<f.BaseStream.Length-256,msg);
                f.BaseStream.Position=pe;Require(f.ReadUInt32()==0x4550&&f.ReadUInt16()==0x14c,msg);
                f.BaseStream.Position=pe+22;Require((f.ReadUInt16()&0x2000)!=0&&f.ReadUInt16()==0x10b,msg);
            }
            var version=FileVersionInfo.GetVersionInfo(file);
            Require(CI.Equals(version.ProductName,"ReShade")&&CI.Equals(version.CompanyName,"crosire"),msg);
            try{
                var cert=X509Certificate.CreateFromSignedFile(file);
                Require(cert.Subject.IndexOf("CN=ReShade",StringComparison.OrdinalIgnoreCase)>=0,msg);
            }catch(System.Security.Cryptography.CryptographicException){throw new InvalidDataException("This ReShade DLL has no publisher certificate. Use the original 32-bit runtime.");}
        }else if(rel==Camera||rel==License){
            Require(new FileInfo(file).Length<4*1024*1024,"ReShade text file too large.");
            string text=File.ReadAllText(file);
            Require(!String.IsNullOrWhiteSpace(text)&&!text.Contains("\0"),"Invalid ReShade text file.");
            if(rel==Camera)Require(text.Contains("FoundFootage"),"Expected the AO2 Found Footage effect.");
        }else if(rel.EndsWith(".ini",StringComparison.OrdinalIgnoreCase)){
            Require(new FileInfo(file).Length<4*1024*1024,"ReShade configuration too large.");
            var lines=File.ReadAllLines(file);
            var keys=lines.Select(l=>l.Split('=')[0].Trim()).ToArray();
            Require(CI.Equals(Path.GetFileName(file),"ReShade.ini")?
                keys.Any(s=>CI.Equals(s,"EffectSearchPaths")||CI.Equals(s,"PresetPath")||CI.Equals(s,"CurrentPresetPath")):
                keys.Any(s=>CI.Equals(s,"Techniques")||CI.Equals(s,"TechniqueSorting")),
                "Unrecognized preset or configuration: "+Path.GetFileName(file));
            Require(!lines.Any(l=>l.Contains("\0")),"Invalid ReShade INI.");
        }
    }
    internal static void Prepare(string stage){
        string dir=Path.Combine(stage,Prefix),cfg=Path.Combine(dir,"ReShade.ini");
        var presets=Directory.GetFiles(dir,"*.ini").Where(p=>!CI.Equals(p,cfg)).Select(Path.GetFileName).ToArray();
        if(!File.Exists(cfg)&&presets.Length!=1)return;
        var lines=File.Exists(cfg)?File.ReadAllLines(cfg):new[]{"[GENERAL]",@"EffectSearchPaths=.\reshade-shaders\Shaders\**",@"TextureSearchPaths=.\reshade-shaders\Textures\**","PresetPath="};
        var result=Normalize(lines,presets,File.Exists(Path.Combine(stage,Camera)));
        File.WriteAllLines(cfg,result,new UTF8Encoding(false));
        Verify(cfg,Prefix+"ReShade.ini");
    }
    private static IEnumerable<string> Normalize(string[] lines,string[] presets,bool camera){
        var result=new List<string>();
        foreach(string line in lines){
            int sep=line.IndexOf('=');
            if(sep<0){result.Add(line);continue;}
            string key=line.Substring(0,sep).Trim();
            string val=line.Substring(sep+1).Trim();
            if(key.StartsWith("PostSaveCommand",StringComparison.OrdinalIgnoreCase)||CI.Equals(key,"IntermediateCachePath")||
               key.StartsWith("AddOnPath",StringComparison.OrdinalIgnoreCase))continue;
            if(CI.Equals(key,"PresetPath")||CI.Equals(key,"CurrentPresetPath")){
                var name=presets.FirstOrDefault(p=>CI.Equals(p,Path.GetFileName(val)))??(presets.Length==1?presets[0]:null);
                Require(name!=null,"Choose the matching ReShade preset with its configuration.");
                val=@".\"+name;
            }else if(CI.Equals(key,"SavePath"))val=@".\";
            else if(CI.Equals(key,"EffectSearchPaths")||CI.Equals(key,"TextureSearchPaths")){
                var dirs=new List<string>();
                foreach(string location in val.Split(',')){
                    string s=location.Trim().Replace('/','\\');
                    if(camera&&(CI.Equals(s,@".\AO2Camera")||CI.Equals(s,"AO2Camera"))){
                        dirs.Add(@".\AO2Camera");
                        continue;
                    }
                    int off=s.IndexOf("reshade-shaders\\",StringComparison.OrdinalIgnoreCase);
                    if(off>=0&&!s.Contains(".."))dirs.Add(@".\"+s.Substring(off));
                }
                val=dirs.Count>0?String.Join(",",dirs):CI.Equals(key,"EffectSearchPaths")?@".\reshade-shaders\Shaders\**":@".\reshade-shaders\Textures\**";
            }
            result.Add(key+"="+val);
        }
        return result;
    }
 }
}
