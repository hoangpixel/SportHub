// Offline-only DOM verification; every non-fixture network request is aborted.
import {createServer} from 'vite';
import {createRequire} from 'node:module';
import {mkdir,writeFile} from 'node:fs/promises';
import path from 'node:path';
import assert from 'node:assert/strict';
const require=createRequire(path.resolve('../../.local-database/rank-seasons-phase10/tools/package.json')),{chromium}=require('playwright');
const folder=path.resolve('../../.local-database/rank-hover-offline/browser');await mkdir(folder,{recursive:true});
const server=await createServer({server:{host:'127.0.0.1',port:5200,strictPort:true}});await server.listen();
let browser;const results={scope:'OFFLINE_FIXTURE_NO_API_OR_DATABASE',checks:[],screenshots:[],failures:[]};
try{
  browser=await chromium.launch({channel:'msedge',headless:true});
  for(const [width,theme,touch,motion] of [[1440,'light',false,'no-preference'],[1440,'dark',false,'reduce'],[390,'light',true,'no-preference'],[390,'dark',true,'reduce']]){
    const context=await browser.newContext({viewport:{width,height:900},colorScheme:theme,hasTouch:touch,isMobile:touch,reducedMotion:motion});
    await context.addInitScript(theme=>document.addEventListener('DOMContentLoaded',()=>document.documentElement.classList.toggle('dark',theme==='dark')),theme);
    await context.route('**/*',r=>{const u=new URL(r.request().url());return u.origin==='http://127.0.0.1:5200'&&!u.pathname.startsWith('/api')?r.continue():r.abort();});
    const page=await context.newPage();page.setDefaultTimeout(12000);
    await page.goto('http://127.0.0.1:5200/tests/profile-rank.fixture.html',{waitUntil:'networkidle'});
    const summary=page.getByRole('region',{name:'Xếp hạng hiện tại'}),trigger=summary.getByRole('button',{name:'Bậc Sắt',exact:true});await trigger.waitFor();
    const before=await trigger.boundingBox();if(touch)await trigger.tap();else await trigger.hover();
    const popup=page.getByRole('dialog',{name:'Bậc Sắt',exact:true});await popup.waitFor();
    await page.waitForTimeout(230);
    const after=await trigger.boundingBox();assert.equal(before.width,after.width);assert.equal(before.height,after.height);assert.equal(before.x,after.x);assert.equal(before.y,after.y);
    const expectedHero=Math.min(250,width-64,900-104);
    assert.equal(await popup.locator('img').evaluate(img=>img.parentElement.getBoundingClientRect().width),expectedHero);
    const box=await popup.boundingBox();assert.ok(box.x>=0&&box.x+box.width<=width&&box.y>=0&&box.y+box.height<=900);
    if(motion==='reduce')assert.equal(await popup.evaluate(el=>getComputedStyle(el).transitionDuration),'0s');
    if(!touch){await popup.hover();await page.waitForTimeout(250);assert.equal(await popup.isVisible(),true);}
    const file=`preview-${width}-${theme}.png`;await page.screenshot({path:path.join(folder,file)});results.screenshots.push(file);
    if(touch){await page.touchscreen.tap(2,2);await popup.waitFor({state:'hidden'});}else{
      await page.mouse.move(1,1);await popup.waitFor({state:'hidden'});await page.keyboard.press('Tab');await trigger.focus();await popup.waitFor();
      await page.setViewportSize({width:320,height:320});await page.waitForTimeout(250);
      assert.equal(await popup.locator('img').evaluate(img=>img.parentElement.getBoundingClientRect().width),216);
      const small=await popup.boundingBox();assert.ok(small.x>=0&&small.y>=0&&small.x+small.width<=320&&small.y+small.height<=320,JSON.stringify(small));
      await page.keyboard.press('Escape');await popup.waitFor({state:'hidden'});assert.equal(await trigger.evaluate(el=>el===document.activeElement),true);await page.setViewportSize({width,height:900});
    }
    const leaderboard=page.getByRole('region',{name:'Leaderboard offline'}),tableTrigger=leaderboard.getByRole('button',{name:'Bậc Kim cương',exact:true});await tableTrigger.scrollIntoViewIfNeeded();
    if(touch)await tableTrigger.tap();else await tableTrigger.hover();
    const tablePopup=page.getByRole('dialog',{name:'Bậc Kim cương',exact:true});await tablePopup.waitFor();await page.waitForTimeout(230);assert.equal(await tablePopup.evaluate(el=>el.closest('table')===null),true);assert.equal(await tablePopup.locator('img').evaluate(img=>img.parentElement.getBoundingClientRect().width),200);
    await page.keyboard.press('Escape');await tablePopup.waitFor({state:'hidden'});
    const fallback=leaderboard.getByRole('button',{name:'Bậc Chưa xác định',exact:true});if(touch)await fallback.tap();else await fallback.hover();
    const unknown=page.getByRole('dialog',{name:'Bậc Chưa xác định',exact:true});await unknown.waitFor();assert.equal(await unknown.locator('img').count(),0);await page.keyboard.press('Escape');
    assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth),false);assert.ok((await page.evaluate(()=>window.rankFixture.requests)).every(r=>r.method==='get'));
    results.checks.push(`${width}/${theme}: ${touch?'tap/outside':'hover/safe pointer/focus/Escape'}, profile preview 250px, table preview 200px, fixed geometry, viewport clamp/collision, portal table, fallback, ${motion}`);await context.close();
  }
}catch(error){results.failures.push(String(error));process.exitCode=1;}
finally{await browser?.close();await server.close();await writeFile(path.join(folder,'results.json'),JSON.stringify(results,null,2));}
console.log(JSON.stringify(results,null,2));
