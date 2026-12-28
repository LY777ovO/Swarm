"""Build a universal AppKit bundle from the staged, allowlisted release files."""
import os, sys, shutil, struct, subprocess, plistlib, zipfile
from pathlib import Path
from tempfile import TemporaryDirectory
root=Path(__file__).resolve().parents[1]
out=Path(sys.argv[1]).resolve()
src=out/'Swarm'
zig=shutil.which('zig') or root/'.swarm/build-tools/ziglang/zig.exe'
cache=root/'.swarm/zig-cache'
cache.mkdir(exist_ok=True,parents=True)
env=dict(os.environ,ZIG_GLOBAL_CACHE_DIR=str(cache))
fat=bytearray(struct.pack('>II',0xcafebabe,2)+bytes(40))
with TemporaryDirectory() as tmp:
    for i,(target,arch) in enumerate([('x86_64',0x1000007),('aarch64',0x100000c)]):
        binary=Path(tmp)/target
        subprocess.run([zig,'cc','-target',target+'-macos.12.0','-Os','mac/Swarm.c','-o',binary],cwd=src,env=env,check=True)
        data=binary.read_bytes()
        magic,cpu,sub,kind=struct.unpack_from('<IIII',data)
        assert (magic,cpu,kind)==(0xfeedfacf,arch,2)
        fat.extend(bytes(-len(fat)%16384))
        struct.pack_into('>IIIII',fat,8+i*20,cpu,sub,len(fat),len(data),14)
        fat.extend(data)
        print(target,len(data))
plist=plistlib.dumps(dict(CFBundleExecutable='Swarm',CFBundleName='Swarm',CFBundleIconFile='Swarm.icns',
 CFBundleIdentifier='app.swarm.desktop.preview',CFBundlePackageType='APPL',CFBundleVersion='6',
 CFBundleShortVersionString='0.2.4',LSMinimumSystemVersion='12.0',NSHighResolutionCapable=True,
 NSAppTransportSecurity=dict(NSAllowsLocalNetworking=True)))
logo=(src/'docs/media/logo.png').read_bytes()
icon=struct.pack('>4sI4sI',b'icns',16+len(logo),b'ic09',8+len(logo))+logo
files=['cli.mjs','package.json','docs/media/logo.svg','mac/index.html','mac/style.css','mac/server.mjs','mac/app.js','skills/swarm/SKILL.md']
for folder in ('lib','public','demo'):
    files.extend(f.relative_to(src).as_posix() for f in (src/folder).rglob('*') if f.is_file())
path=out/'Swarm-macOS-Universal.zip'
with zipfile.ZipFile(path,'x',compression=zipfile.ZIP_DEFLATED) as z:
    def write(name,data,mode=0o100644):
        info=zipfile.ZipInfo('Swarm.app/Contents/'+name)
        info.create_system=3
        info.external_attr=mode<<16
        z.writestr(info,data,compress_type=zipfile.ZIP_DEFLATED)
    write('MacOS/Swarm',fat,0o100755)
    write('Info.plist',plist)
    write('Resources/Swarm.icns',icon)
    for f in files:
        write('Resources/'+f,(src/f).read_bytes())
    z.write(src/'docs/macos.md','README.md')
with zipfile.ZipFile(path) as z:
    assert z.testzip() is None
    binary=z.getinfo('Swarm.app/Contents/MacOS/Swarm')
    assert binary.external_attr>>16==0o100755 and z.read(binary)==fat
    assert plistlib.loads(z.read('Swarm.app/Contents/Info.plist'))['CFBundleExecutable']=='Swarm'
