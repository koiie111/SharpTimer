from pathlib import Path
import json,re,subprocess,sys,xml.etree.ElementTree as ET,importlib.util,hashlib
r=Path(__file__).resolve().parents[1]
m=json.loads((r/'addon/contract.json').read_text(encoding='utf-8'))
cs=(r/'src/Bhop/Panorama/HudContract.cs').read_text(encoding='utf-8')
assert set(re.findall(r'\.([A-Za-z][\w-]*)',(r/'addon/panorama/styles/custom_game/bhop_ui.css').read_text(encoding='utf-8')))==set(m['classes'])
buttons=[]
for name,v in m['layouts'].items():
 p=r/'addon'/v['source'];tree=ET.parse(p)
 assert [n.get('id') for n in tree.iter() if n.get('id')]==v['ids']
 assert len(v['ids'])==len(set(v['ids']))
 assert re.findall(r'\{s:([^}]+)\}',p.read_text(encoding='utf-8'))==v['variables']
 assert name in cs
 for key in v['ids']+v['variables']:assert '"'+key+'"' in cs
 buttons+=[n.get('id') for n in tree.iter('Button') if name=='bhop_menu']
assert set(buttons)==set(m['buttons'])
assert m['pool']==10 and all('row_'+str(i) in m['layouts']['bhop_menu']['variables'] for i in range(10))
assert all(n.tag!='Button' for n in ET.parse(r/'addon/panorama/layout/custom_game/bhop_menu.xml').iter() if (n.get('id') or '').startswith('row_'))
# Generation must be reproducible. Store sources and contract before running generator.
paths=[r/'addon/contract.json',r/'src/Bhop/Panorama/HudContract.cs',*sorted((r/'addon/panorama').rglob('*.xml')),*sorted((r/'addon/panorama').rglob('*.css'))]
before={p:p.read_bytes().replace(b'\r\n',b'\n') for p in paths}
subprocess.run([sys.executable,'-X','utf8',str(r/'tools/generate-hud.py')],cwd=r,check=True)
assert all(p.read_bytes().replace(b'\r\n',b'\n')==v for p,v in before.items())
spec=importlib.util.spec_from_file_location('bhop_build',r/'tools/build-hud.py');build=importlib.util.module_from_spec(spec);spec.loader.exec_module(build)
report=json.loads((r/'addon/dist/build.json').read_text(encoding='utf-8'))
files=build.unpack((r/'addon/dist/cs2_4ill_bhop_test.vpk').read_bytes())
assert set(files)=={v['compiled'] for v in report['files']}
for v in report['files']:
 assert hashlib.sha256(files[v['compiled']]).hexdigest()==v['sha256']
 assert hashlib.sha256((r/'addon'/v['source']).read_bytes()).hexdigest()==v['source_sha256']
assert not any(report[k] for k in ['server_load','client_mount','visibility','click','lifecycle_live'])
for p,digest in report.get('image_inputs',{}).items():assert hashlib.sha256((r/'addon'/p).read_bytes()).hexdigest()==digest
print('PASS reproducible generator, XML IDs/vars/classes/buttons/pool, exact compiled VPK CRC/hash/source associations; live flags remain false')
