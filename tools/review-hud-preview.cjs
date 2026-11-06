// Offline browser diagnostics only. Requires Playwright; no game, DB or network calls.
const {chromium}=require('playwright');
const fs=require('fs'),path=require('path'),{pathToFileURL}=require('url');
const args=process.argv.slice(2),arg=k=>args.includes(k)?args[args.indexOf(k)+1]:undefined;
const evidence=arg('--evidence'),before=arg('--before');
if(!evidence||!before)throw Error('--evidence <new previews> --before <original B4 evidence>');
(async()=>{
 const browser=await chromium.launch({executablePath:process.env.CHROME_PATH||'C:/Program Files/Google/Chrome/Application/chrome.exe',headless:true});
 let checks=0;const metrics=[];
 try{
 for(const [ratio,width,height] of [['4x3',1280,960],['16x9',1920,1080]]){
  const page=await browser.newPage({viewport:{width,height},deviceScaleFactor:1});
  for(const [version,base] of [['before',before],['after',evidence]]){
   const folder=path.join(base,'preview-final-'+ratio),out=path.join(evidence,version,ratio);fs.mkdirSync(out,{recursive:true});
   for(const file of fs.readdirSync(folder).filter(f=>f.endsWith('.html')&&!f.endsWith('.check.html'))){
    await page.goto(pathToFileURL(path.resolve(folder,file)).href);
    const result=await page.evaluate(()=>{
     const visible=e=>e.getBoundingClientRect().width>0&&e.getBoundingClientRect().height>0;
     const rect=e=>{const r=e.getBoundingClientRect();return {x:r.x,y:r.y,width:r.width,height:r.height,right:r.right,bottom:r.bottom}};
     const root=document.querySelector('[data-id="Root"]');
     const boxes=[root,...root.querySelectorAll('.pv-button,.Row,.Header,.Toolbar,.Tabs')].filter(visible).map(e=>({id:e.dataset.id||e.className,box:rect(e)}));
     const timeFits=[...root.querySelectorAll('.Row')].filter(e=>/^#/.test(e.textContent)).every(e=>{
      const span=e.querySelector('.pv-filled'),text=span?.firstChild;if(!text)return false;
      const range=document.createRange();range.setStart(text,0);range.setEnd(text,text.textContent.indexOf(' ·'));
      return range.getBoundingClientRect().right<=e.getBoundingClientRect().right;
     });
     const overlaps=[];
     for(const parent of [root,...root.querySelectorAll('.Header,.Toolbar,.Tabs')]){
      const children=[...parent.children].filter(visible),horizontal=getComputedStyle(parent).flexDirection==='row';
      for(let i=1;i<children.length;i++){
       const a=rect(children[i-1]),b=rect(children[i]);
       if(horizontal?b.x<a.right-1:b.y<a.bottom-1)overlaps.push(parent.className);
      }
     }
     return {viewport:[innerWidth,innerHeight],boxes,timeFits,overlaps,activeTabs:[...root.querySelectorAll('.Tabs .chosen')].map(e=>e.dataset.id),activePeriods:[...root.querySelectorAll('.Toolbar .chosen')].map(e=>e.dataset.id)};
    });
    const root=result.boxes[0].box;
    result.coveragePercent=100*root.width*root.height/(width*height);
    if(version==='after'){
     const check=(ok,label)=>{if(!ok)throw Error(file+': '+label);checks++};
     check(result.viewport[0]===width&&result.viewport[1]===height,'exact viewport');
     check(root.x>=0&&root.y>=0&&root.right<=width+1&&root.bottom<=height+1,'root bounds');
     check(result.overlaps.length===0,'header/toolbar/root overlap');
     for(const b of result.boxes)check(b.box.x>=root.x-1&&b.box.right<=root.right+1&&b.box.y>=root.y-1&&b.box.bottom<=root.bottom+1,'child bounds '+b.id);
     if(file.startsWith('bhop_menu'))check(result.activeTabs.length===1,'one active tab');
     if(file==='bhop_menu.records.html')check(result.timeFits,'time visible before long nickname');
    }
    metrics.push({version,ratio,file,...result});
    await page.screenshot({path:path.join(out,file.replace('.html','.png'))});
   }
  }
  await page.close();
 }
 fs.writeFileSync(path.join(evidence,'geometry.json'),JSON.stringify({checks,metrics},null,2)+'\n');
 console.log(`PASS ${checks} assertions; ${metrics.length} before/after pages. Browser approximation, not retail delivery.`);
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
