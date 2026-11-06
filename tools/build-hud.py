"""Build only in a NEW explicit staging directory; no installs, game launch or Workshop calls.
Copies compiler runtime inputs, compiles exact sources, packages/roundtrips inline VPK v1.
"""
import argparse,hashlib,json,pathlib,shutil,struct,subprocess,zlib
ROOT=pathlib.Path(__file__).resolve().parents[1]
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def unpack(blob):
 sig,ver,size=struct.unpack_from('<III',blob);assert (sig,ver)==(0x55aa1234,1)
 pos=12;end=12+size;result={}
 def word():
  nonlocal pos
  stop=blob.index(b'\0',pos);s=blob[pos:stop].decode();pos=stop+1;return s
 while ext:=word():
  while folder:=word():
   while name:=word():
    crc,pre,archive,offset,length,term=struct.unpack_from('<IHHIIH',blob,pos);pos+=18
    assert pre==0 and archive==0x7fff and term==0xffff
    data=blob[end+offset:end+offset+length];assert zlib.crc32(data)==crc
    result[f'{folder}/{name}.{ext}']=data
 return result
def pack(files):
 tree=bytearray();data=bytearray()
 for ext in sorted({p.rsplit('.',1)[1] for p in files}):
  tree+=ext.encode()+b'\0'
  for folder in sorted({str(pathlib.PurePosixPath(p).parent) for p in files if p.endswith('.'+ext)}):
   tree+=folder.encode()+b'\0'
   for path,content in sorted(files.items()):
    p=pathlib.PurePosixPath(path)
    if str(p.parent)!=folder or p.suffix!='.'+ext:continue
    tree+=p.stem.encode()+b'\0'+struct.pack('<IHHIIH',zlib.crc32(content),0,0x7fff,len(data),len(content),0xffff);data+=content
   tree+=b'\0'
  tree+=b'\0'
 tree+=b'\0'
 return struct.pack('<III',0x55aa1234,1,len(tree))+tree+data
if __name__=='__main__':
 ap=argparse.ArgumentParser();ap.add_argument('--cs2',type=pathlib.Path,required=True);ap.add_argument('--stage',type=pathlib.Path,required=True);a=ap.parse_args()
 stage=a.stage.resolve();assert not stage.exists(),'use a new staging directory'
 assert ROOT not in stage.parents and a.cs2.resolve() not in stage.parents,'staging must be outside repo and CS2 install'
 compiler=a.cs2/'game/bin/win64/resourcecompiler.exe';assert compiler.is_file()
 content=stage/'content/bhop';game=stage/'game/bhop';game.mkdir(parents=True)
 shutil.copytree(a.cs2/'game/csgo/bin',game/'bin')
 core=stage/'game/core';core.mkdir()
 for p in (a.cs2/'game/core').glob('*.vpk'):shutil.copy2(p,core/p.name)
 (game/'gameinfo.gi').write_text('"GameInfo" { game "BHOP offline" FileSystem { SteamAppId 730 SearchPaths { Game bhop Game core Mod bhop } } }')
 shutil.copytree(ROOT/'addon/panorama',content/'panorama')
 shutil.copytree(ROOT/'addon/materials',content/'materials')
 extensions={'.xml':'.vxml_c','.css':'.vcss_c','.vtex':'.vtex_c'}
 sources=sorted(p for p in content.rglob('*') if p.suffix in extensions)
 expected={p.relative_to(content).as_posix().rsplit('.',1)[0]+extensions[p.suffix] for p in sources}
 evidence=[]
 for p in sources:
  out=game/(p.relative_to(content).as_posix().rsplit('.',1)[0]+extensions[p.suffix])
  assert not out.exists()
  r=subprocess.run([str(compiler),'-i',str(p),'-game',str(game),'-f','-nop4'],stdout=subprocess.PIPE,stderr=subprocess.STDOUT)
  (stage/(p.stem+'.log')).write_bytes(r.stdout)
  assert r.returncode==0 and out.is_file() and out.stat().st_size>0,(p,r.stdout.decode(errors='replace'))
  evidence.append({'source':p.relative_to(content).as_posix(),'source_sha256':sha(p),'compiled':out.relative_to(game).as_posix(),'sha256':sha(out),'bytes':out.stat().st_size})
 actual={p.relative_to(game).as_posix() for folder in ['panorama','materials'] for p in (game/folder).rglob('*') if p.is_file()};assert actual==expected,(actual,expected)
 files={name:(game/name).read_bytes() for name in expected};blob=pack(files);assert unpack(blob)==files
 outdir=ROOT/'addon/dist';outdir.mkdir(exist_ok=True);vpk=outdir/'cs2_4ill_bhop_test.vpk';vpk.write_bytes(blob)
 report={'compiler_sha256':sha(compiler),'files':evidence,'vpk_sha256':sha(vpk),'vpk_bytes':len(blob),'build':True,'server_load':False,'client_mount':False,'visibility':False,'click':False,'lifecycle_live':False}
 report['image_inputs']={p.relative_to(content).as_posix():sha(p) for p in sorted(content.rglob('*.png'))}
 (outdir/'build.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(report,indent=2))
