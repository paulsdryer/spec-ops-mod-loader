"""Read data-only game files from a solid Inno 7 archive. Does not launch setup."""
from pathlib import Path,PurePosixPath
import sys,hashlib,lzma,re,struct,zlib,zipfile,os,tempfile
M=1<<20
def check(b,msg="Unrecognized setup data. Use an extracted language folder."):
 if not b:raise ValueError(msg)
def inflate(b,offset):
 crc,n,kind=struct.unpack_from('<IQB',b,offset);check(0<n<=48*M and kind in (0,1) and zlib.crc32(b[offset+4:offset+13])==crc)
 a=offset+13;end=a+n;check(end<=len(b))
 data=bytearray()
 for start in range(a,end,4100):
  block=b[start+4:min(start+4100,end)]
  check(block and zlib.crc32(block)==struct.unpack_from('<I',b,start)[0])
  data.extend(block)
 if kind:
  dsz=struct.unpack_from('<I',data,1)[0];check(data[0]==93 and 0<dsz<=64*M)
  dc=lzma.LZMADecompressor(format=lzma.FORMAT_RAW,filters=[{'id':lzma.FILTER_LZMA1,'dict_size':dsz}])
  data=dc.decompress(data[5:],max_length=96*M);check(dc.eof and not dc.unused_data)
 return data,end
def read(src):
 if src.suffix.lower()=='.exe':
  check(0<src.stat().st_size<=512*M)
  raw=src.read_bytes()
 else:
  with zipfile.ZipFile(src)as z:
   candidates=[f for f in z.infolist() if f.filename.lower().endswith('.exe') and not f.flag_bits&1]
   check(len(candidates)==1 and 0<candidates[0].file_size<=512*M,"Choose one supported language installer or a data folder.")
   raw=z.read(candidates[0])
 sig=b'Inno Setup Setup Data (7.0.0.3)'
 a=raw.rfind(sig);check(raw.startswith(b'MZ')and a>0 and raw[a+64:a+68]==bytes.fromhex('b28992dc'),"Unsupported installer format. The loader did not run it. Import its extracted SRGame folder instead.")
 meta,pos=inflate(raw,a+117)
 records,_=inflate(raw,pos)
 check(len(records)%89==0 and 1<=len(records)//89<=4096)
 start=raw.index(b'zlb\x1a')+4;prop=raw[start];check(prop<=26)
 dsz=(2+(prop&1))<<((prop>>1)+11)
 dc=lzma.LZMADecompressor(format=lzma.FORMAT_RAW,filters=[{'id':lzma.FILTER_LZMA2,'dict_size':dsz}])
 data=dc.decompress(raw[start+1:a],max_length=768*M)
 check(dc.eof and not dc.unused_data)
 seen=set()
 for m in re.finditer(rb'(?:[ -~]\x00){5,}',meta):
  path=m.group().decode('utf-16-le').replace('\\','/')
  if not path.lower().startswith('{app}/srgame/'):continue
  name=path[6:]
  if not re.fullmatch(r'SRGame/(?:(?:DLC/PCConsole/DLC1/)?Localization/INT/[a-z0-9_.-]+\.int|CookedPCConsole/[a-z0-9_.-]+\.upk)',name,re.I):continue
  check(name.lower() not in seen and '..' not in name);seen.add(name.lower())
  check(struct.unpack_from('<I',meta,m.start()-4)[0]==len(m.group()))
  # Filename is followed by optional UTF-16 conditions and the data record number.
  cond=struct.unpack_from('<I',meta,m.end()+20)[0];check(cond<=2048 and not cond%2)
  idx=struct.unpack_from('<I',meta,m.end()+109+cond)[0]
  off=89*idx;check(off+89<=len(records))
  begin,size=struct.unpack_from('<QQ',records,off+16);check(0<size<=512*M and begin+size<=len(data))
  buf=memoryview(data)[begin:begin+size]
  check(hashlib.sha256(buf).digest()==records[off+40:off+72],"Invalid language file digest.")
  check(bytes(buf[:2])==b'\xff\xfe' if name.lower().endswith('.int') else bytes(buf[:8])==bytes.fromhex('c1832a9ee4021a00'),name)
  yield name,buf
 check(any('/localization/' in n for n in seen),"This installer does not contain a supported translation.")
def write(src,dest):
 dest.parent.mkdir(parents=True,exist_ok=True)
 with tempfile.NamedTemporaryFile(dir=dest.parent,delete=False,suffix='.tmp') as tmp:p=Path(tmp.name)
 try:
  with zipfile.ZipFile(p,'w',compression=zipfile.ZIP_DEFLATED,compresslevel=2) as out:
   for name,buf in read(src):out.writestr(zipfile.ZipInfo(name,(2026,1,1,0,0,0)),buf,compress_type=zipfile.ZIP_DEFLATED,compresslevel=2)
  with zipfile.ZipFile(p)as z:
   check(z.testzip() is None);print(len(z.namelist()),'verified language files')
  os.replace(p,dest)
 finally:
  p.unlink(missing_ok=True)
if __name__=='__main__':
 try: write(Path(sys.argv[1]),Path(sys.argv[2]))
 except Exception as ex:
  print(str(ex),file=sys.stderr);sys.exit(1)
