// Native Edge geometry smoke tests against isolated fixtures; no real API/MySQL acceptance.
// Uses the installed browser directly, without adding browser-test dependencies.
import {createServer} from 'vite';
import {spawn} from 'node:child_process';
import {mkdir,writeFile,readFile,access} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {randomUUID} from 'node:crypto';
import path from 'node:path';
import assert from 'node:assert/strict';

const edge=path.join(process.env['ProgramFiles(x86)']||'C:/Program Files (x86)','Microsoft/Edge/Application/msedge.exe');
await access(edge);
const folder=path.join(tmpdir(),`SportHub-ui-polish-browser-${randomUUID()}`);await mkdir(folder);
const server=await createServer({envDir:false,cacheDir:path.join(folder,'vite-cache'),server:{host:'127.0.0.1',port:5197,strictPort:true,hmr:false}});await server.listen();
const results={scope:'OFFLINE_FIXTURES_ONLY_NO_API_OR_MYSQL',folder,checks:[],failures:[]};
const widths=[1280,1366,1440,1920,820,390];
const passwordOnly=process.argv.includes('--password-only');
const seasonsOnly=process.argv.includes('--seasons-only');
const profileOnly=process.argv.includes('--profile-only');
const accountOnly=passwordOnly||seasonsOnly||profileOnly||process.argv.includes('--account-only');
const cases=(passwordOnly?['password']:seasonsOnly?['seasons']:profileOnly?['profile']:accountOnly?['profile','matches','seasons']:['matches']).flatMap(screen=>widths.flatMap(width=>['light','dark'].map(theme=>({width,theme,screen}))));
if(process.argv.includes('--smoke'))cases.splice(1);
let browser,ws,sequence=0;
const pending=new Map();
const sleep=ms=>new Promise(resolve=>setTimeout(resolve,ms));
function command(method,params={},sessionId){return new Promise((resolve,reject)=>{
  const id=++sequence,timer=setTimeout(()=>{pending.delete(id);reject(Error(`Browser command timeout: ${method}`));},10000);
  pending.set(id,{resolve:value=>{clearTimeout(timer);resolve(value);},reject:error=>{clearTimeout(timer);reject(error);}});
  ws.send(JSON.stringify({id,method,params,...sessionId?{sessionId}:{}}));
});}
async function capture(width,theme,screen,index){
  const screenshot=`${screen}-${width}-${theme}.png`;
  const {targetId}=await command('Target.createTarget',{url:'about:blank'});
  const {sessionId}=await command('Target.attachToTarget',{targetId,flatten:true});
  await command('Emulation.setDeviceMetricsOverride',{width,height:1000,deviceScaleFactor:1,mobile:false},sessionId);
  await command('Page.navigate',{url:`http://127.0.0.1:5197/tests/profile-history.fixture.html?screen=${screen}&theme=${theme}`},sessionId);
  let raw;const deadline=Date.now()+15000;
  while(!raw&&Date.now()<deadline){await sleep(150);const value=await command('Runtime.evaluate',{expression:'document.getElementById("fixture-geometry")?.textContent',returnByValue:true},sessionId);raw=value.result?.value;}
  assert.ok(raw,`${screen}/${width}/${theme}: fixture geometry missing`);
  const geometry=JSON.parse(raw);
  if(accountOnly)assert.deepEqual(geometry.accountContainer,geometry.navbarContainer,'account must match the navbar container dimensions');
  const evaluate=async expression=>(await command('Runtime.evaluate',{expression,returnByValue:true},sessionId)).result?.value;
  if(profileOnly){
    const ui=await evaluate(`(()=>{const main=document.querySelector('main'),overview=main.querySelector('[data-profile-overview]'),parts=[...overview.children].map(el=>{const r=el.getBoundingClientRect();return {x:r.x,y:r.y,width:r.width,height:r.height,centerY:r.y+r.height/2};});return {parts,heights:[...main.querySelectorAll('form [data-slot="input"],form [data-slot="select-trigger"]')].map(el=>el.getBoundingClientRect().height),googleSection:main.textContent.includes('Liên kết tài khoản Google'),passwordInputs:main.querySelectorAll('input[type="password"]').length};})()`);
    assert.ok(ui.heights.length>=6);assert.ok(ui.heights.every(h=>h===44));assert.equal(ui.googleSection,false);assert.equal(ui.passwordInputs,0);
    if(width>=1280){assert.ok(ui.parts[0].x<ui.parts[1].x);assert.ok(Math.abs(ui.parts[0].centerY-ui.parts[1].centerY)<1);}else assert.ok(ui.parts[0].y<ui.parts[1].y);
    for(const [prefix,image] of [['Bậc ',true],['Xem ảnh ',true],['Tên đăng nhập:',false],['Email:',false]]){
      const target=await evaluate(`(()=>{const el=document.querySelector('[data-profile-overview] button[aria-label^="${prefix}"]');if(!el)return null;el.scrollIntoView({block:'center'});const r=el.getBoundingClientRect();return {x:r.x+r.width/2,y:r.y+r.height/2,text:el.textContent};})()`);
      assert.ok(target,`hover trigger missing: ${prefix}`);
      await command('Input.dispatchMouseEvent',{type:'mouseMoved',x:target.x,y:target.y},sessionId);
      let popup;const until=Date.now()+3000;
      do{await sleep(100);popup=await evaluate(`(()=>{const el=document.querySelector('[role="dialog"]');if(!el)return null;const image=el.querySelector('[data-image-preview]');const r=image?.getBoundingClientRect();return {text:el.textContent,width:r?.width,height:r?.height,portalled:!el.closest('[data-profile-overview]')};})()`);}while((!popup||(image&&Math.abs((popup.width??0)-230)>0.1))&&Date.now()<until);
      assert.ok(popup,`real mouse hover must open: ${prefix}`);assert.equal(popup.portalled,true);
      if(image){assert.ok(Math.abs(popup.width-230)<0.1);assert.ok(Math.abs(popup.height-230)<0.1);}else assert.ok(popup.text.includes(target.text));
      await command('Input.dispatchMouseEvent',{type:'mouseMoved',x:0,y:0},sessionId);await sleep(350);
    }
    await evaluate('window.scrollTo(0,0)');
    geometry.rankAvatarAndPrivateTextHoverVerified=true;
    geometry.profilePolishVerified=true;
  }
  if(accountOnly&&(screen==='profile'||screen==='password')&&width>=1280){
    for(const next of screen==='password'?['profile','password']:['matches','seasons','profile']){
      const href=next==='profile'?'/profile':next==='password'?'/change-password':`/profile/${next}`;
      await evaluate(`document.querySelector('nav[aria-label="Quản lý tài khoản"] a[href="${href}"]').click()`);
      let current;const until=Date.now()+10000;
      do{await sleep(100);current=await evaluate('window.measureAccountGeometry?.()');}while((!current?.ready||current.screen!==next)&&Date.now()<until);
      assert.equal(current?.screen,next,'real sidebar link must switch the route');assert.equal(current.ready,true);
      assert.deepEqual(current.sidebar,geometry.sidebar,'sidebar must not shift when switching tabs');
      assert.deepEqual(current.content,geometry.content,'content must have identical horizontal bounds');
      assert.equal(current.cardPadding,geometry.cardPadding,'card padding must be shared');
      assert.equal(current.pageOverflow,false);
    }
    geometry.routeSwitchAlignmentVerified=true;
  }
  if(accountOnly&&width===1280&&(screen==='matches'||screen==='seasons')){
    await command('Input.dispatchKeyEvent',{type:'keyDown',key:'Tab',windowsVirtualKeyCode:9},sessionId);
    const target=await evaluate(`(()=>{const el=[...document.querySelectorAll('table button.truncate')].find(el=>el.scrollWidth>el.clientWidth);if(!el)return null;el.focus();return {text:el.textContent};})()`);
    assert.ok(target,'long table text must use ellipsis');
    let preview;const until=Date.now()+4000;
    do{await sleep(100);preview=await evaluate(`(()=>{const el=document.querySelector('[role="dialog"]');if(!el)return null;const r=el.getBoundingClientRect();return {text:el.textContent,portalled:!el.closest('table')&&!el.closest('[data-slot="card"]'),inViewport:r.left>=0&&r.right<=innerWidth&&r.top>=0&&r.bottom<=innerHeight};})()`);}while(!preview&&Date.now()<until);
    assert.ok(preview?.text.includes(target.text),'keyboard preview must expose full untruncated text');
    assert.equal(preview.portalled,true,'preview must escape card/table overflow');assert.equal(preview.inViewport,true);
    geometry.keyboardTextPreviewVerified=true;
    await command('Input.dispatchKeyEvent',{type:'keyDown',key:'Escape',windowsVirtualKeyCode:27},sessionId);
    await sleep(250);
  }
  if(accountOnly&&screen==='seasons'){
    await evaluate(`[...document.querySelectorAll('button[aria-label^="Xem chi tiết"]')].find(el=>el.getClientRects().length).click()`);
    let modal;const until=Date.now()+4000;
    do{await sleep(150);modal=await evaluate(`(()=>{const el=document.querySelector('[data-slot="dialog-content"]');if(!el)return null;const r=el.getBoundingClientRect();return {width:r.width,center:r.x+r.width/2,viewportCenter:document.documentElement.clientWidth/2,text:el.textContent,portalled:!el.closest('table')};})()`);}while(!modal&&Date.now()<until);
    assert.ok(modal?.text.includes('Tỷ lệ thắng'));assert.ok(modal.text.includes('Elo cuối mùa'));assert.equal(modal.portalled,true);
    // Dialog scroll locking changes clientWidth; compare with the pre-open navbar/content center.
    const contentCenter=geometry.navbarContainer.x+geometry.navbarContainer.width/2;
    if(width>=768)assert.equal(Math.round(modal.width),720);assert.ok(Math.abs(modal.center-contentCenter)<1);
    geometry.seasonModalVerified=true;
    const shot=await command('Page.captureScreenshot',{format:'png'},sessionId);await writeFile(path.join(folder,`modal-${width}-${theme}.png`),Buffer.from(shot.data,'base64'));
    await command('Input.dispatchKeyEvent',{type:'keyDown',key:'Escape',windowsVirtualKeyCode:27},sessionId);await sleep(250);
  }
  const image=await command('Page.captureScreenshot',{format:'png'},sessionId);
  await writeFile(path.join(folder,screenshot),Buffer.from(image.data,'base64'));
  await writeFile(path.join(folder,`${screen}-${width}-${theme}.json`),JSON.stringify(geometry,null,2));
  await command('Target.closeTarget',{targetId});
  return {geometry,screenshot};
}
for(const screen of accountOnly?[]:['team-user','team-admin','invitations','invitations-empty','seasons']){
  for(const [width,theme] of [[1280,'light'],[1440,'dark'],[390,'light']])cases.push({width,theme,screen});
}
try{
  const profile=path.join(folder,'edge-profile');
  browser=spawn(edge,['--headless=new','--disable-gpu','--no-first-run','--no-default-browser-check','--disable-background-networking',`--user-data-dir=${profile}`,'--remote-debugging-port=0','about:blank'],{windowsHide:true,stdio:'ignore'});
  let active;const deadline=Date.now()+10000;
  while(!active&&Date.now()<deadline){try{active=(await readFile(path.join(profile,'DevToolsActivePort'),'utf8')).trim().split('\n');}catch{await sleep(100);}}
  assert.ok(active,'isolated browser did not start');
  ws=new WebSocket(`ws://127.0.0.1:${active[0]}${active[1]}`);
  await new Promise((resolve,reject)=>{ws.addEventListener('open',resolve,{once:true});ws.addEventListener('error',reject,{once:true});});
  ws.addEventListener('message',event=>{const message=JSON.parse(event.data);const handler=pending.get(message.id);if(handler){pending.delete(message.id);message.error?handler.reject(Error(message.error.message)):handler.resolve(message.result);}});
  for(const [index,{width,theme,screen}] of cases.entries()){
    const {geometry,screenshot}=await capture(width,theme,screen,index);
    assert.equal(geometry.width,width,'actual viewport must match requested width');
    assert.equal(geometry.ready,true,`${screen}: UI did not finish rendering`);
    assert.equal(geometry.pageOverflow,false,`${screen}/${width}: page overflow`);
    assert.equal(geometry.allRequestsGet,true,'fixture must not issue a write');
    if(screen==='matches'){
      assert.equal(geometry.tableVisible,width>=1280);
      assert.equal(geometry.tableOverflow,false,'all six columns must fit');
      assert.equal(geometry.filterCount,3);
      if(width>=1280){assert.equal(geometry.tableColumns,6);assert.ok(Math.max(...geometry.filterTops)-Math.min(...geometry.filterTops)<=2,'filters must share one row');}
      if(width>=768)assert.equal(geometry.sidebarWidth,256,'profile sidebar width must stay stable');
    }
    if((screen==='matches'||screen==='seasons')&&width>=1280){assert.equal(geometry.headersCentered,true);assert.equal(geometry.cellsCentered,true);assert.equal(geometry.uniformCellPadding,true);assert.ok(geometry.ellipsisCount>0);}
    if(screen==='team-user'||screen==='team-admin'||screen==='invitations')assert.equal(geometry.invitationRows,2);
    results.checks.push({...geometry,screenshot});
    console.log(`PASS ${screen} ${width}px ${theme}`);
  }
}catch(error){results.failures.push(error.message);process.exitCode=1;}
finally{if(ws?.readyState===WebSocket.OPEN){try{await command('Browser.close');}catch{}ws.close();}else browser?.kill();await server.close();await writeFile(path.join(folder,'results.json'),JSON.stringify(results,null,2));}
console.log(JSON.stringify({pass:results.checks.length,fail:results.failures.length,failures:results.failures,folder}));
