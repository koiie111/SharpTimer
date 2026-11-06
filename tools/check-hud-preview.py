"""Check browser preview geometry. Browser JS exists only in local verification HTML, never in addon."""
from pathlib import Path
import argparse,json,subprocess,re
p=argparse.ArgumentParser();p.add_argument('--browser',required=True);p.add_argument('--evidence',type=Path,required=True);a=p.parse_args()
js='''<script>
(()=>{let checks=0;const check=(ok,name)=>{if(!ok)throw Error(name);checks++};
try {const root=document.querySelector('[data-id="Root"]'),r=root.getBoundingClientRect();
check(r.width>0&&r.height>0,'visible root');check(r.x>=0&&r.right<=innerWidth+1,'root horizontal bounds');check(r.y>=0&&r.bottom<=innerHeight+1,'root vertical bounds');
let prev=-1;for(const c of root.children){if(getComputedStyle(c).display==='none')continue;const b=c.getBoundingClientRect();check(b.top>=prev-1,'children overlap');prev=b.bottom;}
if(document.querySelector('.Menu')){check([...document.querySelectorAll('.Section')].filter(e=>getComputedStyle(e).display!=='none').length===1,'exactly one visible tab');}
document.body.dataset.check=JSON.stringify({ok:true,checks});}catch(e){document.body.dataset.check=JSON.stringify({ok:false,error:e.message})}})();</script>'''
count=0;pages=0
for folder,size in [('preview-final-4x3','1280,960'),('preview-final-16x9','1920,1080')]:
 for f in sorted((a.evidence/folder).glob('*.html')):
  if f.name.endswith('.check.html'):continue
  tmp=f.with_name(f.stem+'.check.html');tmp.write_text(f.read_text(encoding='utf-8')+js,encoding='utf-8')
  r=subprocess.run([a.browser,'--headless=new','--disable-gpu','--no-first-run','--window-size='+size,'--dump-dom',tmp.as_uri()],stdout=subprocess.PIPE,stderr=subprocess.PIPE,timeout=30)
  import html
  match=re.search(r'data-check="([^"]+)"',r.stdout.decode('utf-8',errors='replace'));assert match,(f,'missing result')
  result=json.loads(html.unescape(match[1]));assert result['ok'],(f,result)
  count+=result['checks'];pages+=1
print(f'PASS {count} geometry assertions / {pages} preview pages, 4:3 + 16:9. No native delivery evidence.')
