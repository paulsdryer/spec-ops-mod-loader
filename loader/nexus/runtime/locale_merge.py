"""Combine translated menu labels and dialogue with an independent weapon HUD."""
from pathlib import Path
import sys,os,struct,hashlib,shutil,re
from original import original
from stock import retail, STAGING
from upk import Package
def expect(value,message):
 if not value: raise ValueError(message)
def export(p,i):
 e=p.exports[i]
 return p.data[e['off']:e['off']+e['size']]
def startup(src,out):
 vanilla=Package(retail('Startup_INT.upk',False))
 gun=Package(str(out));language=Package(str(src))
 msg="These HUD files use incompatible export tables. Choose just one."
 for p in (gun,language):
  expect(p.names==vanilla.names and p.imports==vanilla.imports and len(p.exports)==len(vanilla.exports) and not p.chunks,msg)
  expect(all((a['name'],a['class'],a['outer'])==(b['name'],b['class'],b['outer']) for a,b in zip(p.exports,vanilla.exports)),msg)
 data=bytearray(gun.data)
 expected=[]
 for i,e in enumerate(gun.exports):
  a,b,c=export(vanilla,i),export(gun,i),export(language,i)
  if c!=a and b!=c:
   expect(a==b and language.full_name(i+1).startswith("UI_FrontEnd_") and len(c)<65536,"These HUD packs change the same artwork or use incompatible objects.")
   data+=b'\0'*(-len(data)%16)
   struct.pack_into('<ii',data,e['entry']+32,len(c),len(data))
   data+=c;b=c
  expected.append(b)
 out.write_bytes(data)
 q=Package(str(out))
 expect(all(export(q,i)==v for i,v in enumerate(expected)),"Combined HUD failed validation.")
def textkeys(s):
 section=''
 for i,line in enumerate(s.splitlines(keepends=True)):
  if line.startswith('['):section=line.strip()
  elif '='in line and not line.lstrip().startswith(';'):
   k,v=line.rstrip('\r\n').split('=',1);yield i,(section.casefold(),k.casefold()),v
def overhaul_labels(base, donor):
 """Port weapon text deltas to the overhaul, its generated profile and DLC labels."""
 rel=Path('Localization/INT/SRGame.int')
 profile=Path('Generated/INT/SRGame.int')
 source=donor/rel
 if not source.is_file():
  expect(not (donor/profile).exists(),"Weapon labels require the matching game localization.")
  return
 def read(path):
  raw=path.read_bytes()
  expect(raw.startswith(b'\xff\xfe') and len(raw)<4194304,"Expected UTF-16 weapon text.")
  return raw.decode('utf-16')
 stock=original(rel.as_posix())
 old={k:v for _,k,v in textkeys(read(stock))}
 def weapon_key(key):
  section,field=key
  return (section.startswith(('[yweapon','[yammo','[yproj','[ypickup','[weaponfont'))
          or 'yuidataprovider_weapons' in section)
 changes={k:v for _,k,v in textkeys(read(source)) if k in old and old[k]!=v and weapon_key(k)}
 extra=base/'DLC/PCConsole/DLC1/Localization/INT/DLC__SRGame.int'
 target=base/rel
 # The game-side text is authoritative. Generated full files in third-party
 # ZIPs can include unrelated user settings or cached strings.
 for path in (target,base/profile,extra):
  if not path.exists() and path!=target:
   continue
  text=read(path if path.exists() else stock)
  lines=text.splitlines(keepends=True)
  seen=set()
  for i,k,_ in textkeys(text):
   if k in changes:
    end=lines[i][len(lines[i].rstrip('\r\n')):]
    lines[i]=lines[i].split('=',1)[0]+'='+changes[k]+end
    seen.add(k)
  expect(path!=target or seen==set(changes),"The overhaul lacks matching weapon labels.")
  if seen or path==target:
   path.parent.mkdir(parents=True,exist_ok=True)
   path.write_bytes(''.join(lines).encode('utf-16'))
   after={k:v for _,k,v in textkeys(read(path))}
   expect(all(after[k]==changes[k] for k in seen),"Weapon text did not verify.")
 print('Applied',len(changes),'weapon labels',flush=True)

def labels(base,translation,weapon,dest=None):
 read=lambda p:p.read_bytes().decode('utf-16')
 src=read(translation);lines=src.splitlines(keepends=True)
 old={key:val for _,key,val in textkeys(read(base))}
 changed={key:val for _,key,val in textkeys(read(weapon)) if key in old and old[key]!=val}
 allowed={'friendlyname','m_weaponname','m_shortname','m_weaponshortname'}
 fields={tuple(t.casefold() for t in s.split('\t')[:2])for s in (D.parent/'labels/current/Changes.tsv').read_text().splitlines()}
 count=0
 for i,key,value in textkeys(src):
  if key in changed and (key in fields or key[1] in allowed or 'weaponfont' in key[0]):
   lines[i]=lines[i].split('=',1)[0]+'='+changed[key]+lines[i][len(lines[i].rstrip('\r\n')):];count+=1
 expect(count>0,"No matching weapon text in this language file.")
 (dest or weapon).write_bytes((''.join(lines)).encode('utf-16'))
 print('Matched',count,'weapon entries',flush=True)
def merge(root):
 root=root.resolve()
 allowed=STAGING
 expect(root.is_relative_to(allowed.resolve()),"Unexpected staging path.")
 game=root/'SRGame';lang=root/'Language/SRGame'
 weapon=game/'Localization/INT/SRGame.int'
 include=lang/'DLC/PCConsole/DLC1/Localization/INT/DLC__SRGame.int'
 if weapon.exists() and include.is_file() and 'm_weaponName=' in include.read_bytes().decode('utf-16'):
  labels(original('Localization/INT/SRGame.int'),include,weapon,include)
 for f in lang.rglob('*'):
  if not f.is_file():continue
  rel=f.relative_to(lang);target=game/rel
  if not target.exists():
   target.parent.mkdir(exist_ok=True,parents=True);shutil.copyfile(f,target)
  elif rel.as_posix()=='CookedPCConsole/Startup_INT.upk':startup(f,target)
  elif rel.as_posix()=='Localization/INT/SRGame.int':
   labels(original(rel.as_posix()),f,target)
   profile=game/'Generated/INT/SRGame.int'
   if profile.is_file():profile.unlink() # private staging only; regenerate from merged game labels
  else:raise ValueError('Both mods change '+str(rel))
if __name__=='__main__':
 try:merge(Path(sys.argv[1]))
 except Exception as e:print(str(e),file=sys.stderr);sys.exit(1)
