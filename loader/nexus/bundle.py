"""Build the independent Windows x64 distribution from a strict allowlist."""
from pathlib import Path
from zipfile import ZipFile, ZIP_DEFLATED
import hashlib, io, shutil, subprocess, sys
D=Path(__file__).resolve().parent
out=D/'release'
app=out/'SOTL Loader'
tools=app/'Tools'
python=app/'Python'
sha=lambda b:hashlib.sha256(b).hexdigest()
exe='Spec Ops Mod Loader.exe'
embed=D/'python-3.13.13-embed-amd64.zip'
modules='aifactory apply_cap campaign_layers core_addons fix game ini_merge ini_rows inno_data locale_merge lugo_cap original overlay_merge pad_data pad_overhauls scarves skel_probe skmesh squad_cap squad_layers stock texture_layers upk'.split()
modules.extend(['mp_campaign','mp_overlay','mp_guns','mp_tables','texture_ids','armour'])
pyfiles='python.exe python313.dll python3.dll vcruntime140.dll vcruntime140_1.dll LICENSE.txt _bz2.pyd _ctypes.pyd _hashlib.pyd _lzma.pyd _decimal.pyd libcrypto-3.dll libffi-8.dll select.pyd unicodedata.pyd _queue.pyd'.split()
def stage():
    package=embed.read_bytes()
    if sha(package)!='8766a8775746235e23cf5aee5027ab1060bb981d93110577adcf3508aa0cbd55':
        sys.exit('Unexpected Python dependency hash.')
    out.mkdir()
    for d in (tools,python):d.mkdir(parents=True)
    with ZipFile(io.BytesIO(package)) as z:
        for f in pyfiles:z.extract(f,python)
        with ZipFile(io.BytesIO(z.read('python313.zip'))) as lib:
            for i in lib.namelist():
                # CPython supplies zipimport as a frozen module in python313.dll.
                if i.endswith('.pyc') and i!='zipimport.pyc':lib.extract(i,python/'Lib')
    (python/'python313._pth').write_text('Lib\n.\n..\\Tools\n',encoding='ascii')
    for f in [*(i+'.py' for i in modules),'retail.tsv']:
        shutil.copyfile(D/'runtime'/f,tools/f)
    shutil.copyfile(D/'README.txt',out/'README - Spec Ops Mod Loader.txt')
    files={p.relative_to(app).as_posix():p for p in app.rglob('*') if p.is_file()}
    manifest=''.join(sha(files[k].read_bytes())+'  '+k+'\n' for k in sorted(files)).encode('ascii')
    # Keep the reviewed runtime and tools byte-identical. A runtime change
    # requires a new review and a deliberate update of this digest.
    if len(files)!=579 or sha(manifest)!='1b858440c4a5e6f84c70d2b5e60e33a1c3bbe1eddf977c99d15c2d50ca4dd02d':
        sys.exit('Runtime contents differ from the reviewed file list.')
    (D/'Runtime.sha256').write_bytes(manifest)
    (D/'Version.cs').write_text('''using System.Reflection;
[assembly: AssemblyTitle("Spec Ops Mod Loader")]
[assembly: AssemblyProduct("Spec Ops Mod Loader")]
[assembly: AssemblyDescription("Local mod manager for Spec Ops: The Line")]
[assembly: AssemblyVersion("1.0.18.0")]
[assembly: AssemblyFileVersion("1.0.18.0")]
''')
    csc=Path('C:/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe')
    subprocess.run([str(csc),'/nologo','/optimize+','/platform:anycpu','/target:winexe','/r:System.dll','/r:System.Core.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.IO.Compression.dll','/resource:../extensions/Supported.tsv,Supported','/resource:Catalog.tsv,Catalog','/resource:../Known.txt,Known','/resource:../../labels/current/Changes.tsv,Labels','/resource:Runtime.sha256,RuntimeHashes','/win32icon:../../selector/Squad.ico','/out:'+str(out/exe),'Version.cs','Program.cs','Engine.cs','Extras.cs','LoaderUI.cs','Intake.cs','Shade.cs','RuntimeIntegrity.cs'],cwd=D,check=True)
    print('Compiled',sha((out/exe).read_bytes()))
if __name__=='__main__': stage()

