import assert from 'node:assert/strict';
import path from 'node:path';

export async function polishFlows({browser,origin,folder,AxeBuilder}) {
  const results=[],api=origin+'/__fixture/api';
  async function flow(name,test,viewport={width:390,height:844},theme='light') {
    const context=await browser.newContext({viewport,locale:'vi-VN',timezoneId:'Asia/Bangkok',colorScheme:theme});
    await context.addInitScript(theme=>localStorage.setItem('theme',theme),theme);
    await context.route('**/*',r=>new URL(r.request().url()).origin===origin?r.continue():r.abort());
    const page=await context.newPage();page.setDefaultTimeout(12000);const errors=[],requests=[];
    page.on('pageerror',e=>errors.push(e.message));page.on('request',r=>{if(r.url().startsWith(api)){const u=new URL(r.url());requests.push({method:r.method(),path:u.pathname,query:Object.fromEntries(u.searchParams)});}});
    const goto=async route=>{await page.goto(origin+route,{waitUntil:'networkidle'});assert.equal(new URL(page.url()).origin,origin);};
    const shot=async suffix=>page.screenshot({path:path.join(folder,`${name}-${suffix}.png`),fullPage:true});
    try {
      await test({page,context,requests,goto,shot});assert.deepEqual(errors,[]);assert.ok(requests.every(r=>r.method==='GET'));
      assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth),false);
      const scan=await new AxeBuilder({page}).withTags(['wcag2a','wcag2aa','wcag21a','wcag21aa']).analyze();assert.deepEqual(scan.violations,[]);
      await shot('final');results.push({name,passed:true,requests});console.log('PASS '+name);
    }catch(e){await shot('failed');results.push({name,passed:false,error:e.message,requests});throw Object.assign(e,{polishResults:results});}
    finally{await context.close();}
  }
  const trigger=page=>page.getByRole('combobox',{name:/Chọn mùa giải/});
  const search=page=>page.getByRole('combobox',{name:'Tìm mùa theo tên hoặc số mùa'});
  const optionsPager=page=>page.getByRole('navigation',{name:'Phân trang kết quả tìm mùa',exact:true});
  const playersPager=page=>page.getByRole('navigation',{name:'Phân trang bảng xếp hạng',exact:true});
  const option= (page,number)=>page.getByRole('option').filter({has:page.getByText(`SportHub · Mùa ${number}`,{exact:true})});
  const choose=async(page,number)=>{await trigger(page).click();await search(page).fill(String(number));await option(page,number).click();};
  const boardRequests=requests=>requests.filter(r=>/\/(current|leaderboard)$/.test(r.path));
  const fulfill=(route,data,status=200)=>route.fulfill({status,contentType:'application/json',body:JSON.stringify(data)});

  await flow('admin-links-counts-long-name',async({page,goto,shot})=>{
    await goto('/admin/rank-seasons');const tools=page.getByRole('navigation',{name:'Công cụ quản lý mùa giải'});
    for(const [label,path] of [['Kiểm tra điều kiện','readiness'],['Lịch tự động','scheduler']]){
      const link=tools.getByRole('link',{name:label,exact:true});assert.equal(await link.getAttribute('href'),'/admin/rank-seasons/'+path);assert.ok((await link.getAttribute('class')).includes('border-border'));assert.equal(await link.getAttribute('role'),null);
      const border=await link.evaluate(e=>({width:getComputedStyle(e).borderTopWidth,color:getComputedStyle(e).borderTopColor}));assert.equal(border.width,'1px');assert.ok(!['transparent','rgba(0, 0, 0, 0)'].includes(border.color));
    }
    assert.equal(await page.getByRole('columnheader',{name:'Người chơi đầu mùa',exact:true}).getAttribute('title'),'Số người chơi đã được ghi nhận dữ liệu xếp hạng khi bắt đầu mùa giải.');
    const active=page.getByRole('row').filter({has:page.getByRole('link',{name:/Xem chi tiết mùa 5:/})});assert.equal((await active.getByRole('cell').nth(4).innerText()).trim(),'0');
    const upcoming=page.getByRole('row').filter({has:page.getByRole('link',{name:/Xem chi tiết mùa 6:/})});assert.ok((await upcoming.getByRole('cell').nth(4).innerText()).includes('Chưa xác định'));
    const title=upcoming.locator('[title]').first();const full=await title.getAttribute('title');assert.ok(full.length>100);
    const layout=await title.evaluate(e=>({height:e.getBoundingClientRect().height,line:parseFloat(getComputedStyle(e).lineHeight)}));assert.ok(layout.height<=layout.line*2+1);
    await title.focus();assert.ok((await title.innerText()).includes(full));await shot('full-name-focus');
    await tools.getByRole('link',{name:'Kiểm tra điều kiện',exact:true}).click();await page.getByRole('heading',{name:'Kiểm tra điều kiện mùa giải',exact:true}).waitFor();
    await goto('/admin/rank-seasons');await page.getByRole('link',{name:/Xem chi tiết mùa 5:/}).click();await page.getByRole('heading',{name:'SportHub · Mùa 5',exact:true}).waitFor();assert.equal(new URL(page.url()).pathname,'/admin/rank-seasons/9');
  },{width:1440,height:900});
  await flow('picker-pagination-selection-search-player-pages',async({page,requests,goto,shot})=>{
    await goto('/leaderboard');assert.equal(await playersPager(page).count(),1);assert.equal(await page.getByRole('navigation',{name:'Phân trang danh sách mùa',exact:true}).count(),0);
    assert.equal(requests.filter(r=>r.path.endsWith('/seasons')).length,0,'Options should load on demand');
    await trigger(page).click();await option(page,33).waitFor();assert.ok((await optionsPager(page).innerText()).includes('25 mùa'));await shot('open');
    await optionsPager(page).getByRole('button',{name:'Sau',exact:true}).click();await option(page,3).waitFor();assert.ok((await optionsPager(page).innerText()).includes('Trang 2 / 2'));
    await option(page,3).click();await page.getByRole('heading',{name:'SportHub · Mùa 3',exact:true}).waitFor();assert.ok((await trigger(page).innerText()).includes('Mùa 3'));assert.equal(await optionsPager(page).count(),0);
    const count=boardRequests(requests).length;await trigger(page).click();await option(page,33).waitFor();await optionsPager(page).getByRole('button',{name:'Sau',exact:true}).click();await option(page,3).waitFor();
    await search(page).fill('no such season');await page.getByText('Không tìm thấy mùa giải phù hợp.',{exact:true}).waitFor();assert.equal(boardRequests(requests).length,count);assert.ok((await trigger(page).innerText()).includes('Mùa 3'));
    await page.getByRole('button',{name:'Xóa tìm kiếm mùa',exact:true}).click();await option(page,33).waitFor();await search(page).fill('SportHub · Mùa 12');await option(page,12).waitFor();await shot('name-search');
    assert.ok(requests.some(r=>r.query.search==='SportHub · Mùa 12' && r.query.page==='1'));
    await search(page).fill('3');await option(page,3).waitFor();await page.keyboard.press('Escape');await search(page).waitFor({state:'hidden'});
    assert.ok(await trigger(page).evaluate(e=>e===document.activeElement));
    for(let i=0;i<3;i++){await playersPager(page).getByRole('button',{name:'Sau',exact:true}).click();await playersPager(page).getByText(`Trang ${i+2} / 4 · 65 người chơi`,{exact:true}).waitFor();}
    const row=page.getByRole('row').filter({has:page.getByRole('cell',{name:'#61',exact:true})});await row.waitFor();assert.ok((await row.innerText()).includes('939'));
    await choose(page,2);await page.getByText('Mùa đã hủy, không reset Elo và không có thành tích cuối mùa.',{exact:true}).waitFor();assert.ok((await playersPager(page).innerText()).includes('Trang 1 / 1 · 0 người chơi'));assert.equal(await page.locator('tbody tr').count(),0);
    await trigger(page).click();await page.getByRole('button',{name:'Về mùa hiện tại',exact:true}).click();await page.getByRole('heading',{name:'SportHub · Mùa 5',exact:true}).waitFor();assert.ok((await playersPager(page).innerText()).includes('Trang 1 / 4'));
  },{width:390,height:844});
  await flow('picker-keyboard-arrows-enter-escape',async({page,goto,shot})=>{
    await goto('/leaderboard');await trigger(page).focus();await page.keyboard.press('Enter');await option(page,33).waitFor();assert.ok(await search(page).evaluate(e=>e===document.activeElement));
    await search(page).fill('33');await option(page,33).waitFor();await page.keyboard.press('ArrowDown');await page.keyboard.press('ArrowUp');await page.keyboard.press('ArrowDown');await page.keyboard.press('Enter');
    await page.getByRole('heading',{name:'SportHub · Mùa 33',exact:true}).waitFor();assert.ok(await trigger(page).evaluate(e=>e===document.activeElement));
    await page.keyboard.press('Space');await search(page).waitFor();await page.keyboard.press('Tab');await page.keyboard.press('Shift+Tab');await shot('focus');await page.keyboard.press('Escape');assert.ok(await trigger(page).evaluate(e=>e===document.activeElement));
  },{width:320,height:700},'dark');
  await flow('picker-loading-error-retry-and-stale-search',async({page,context,goto,shot})=>{
    let release;const gate=new Promise(resolve=>release=resolve);let mode='loading';
    await page.route(api+'/season-rankings/sports/3/seasons*',async route=>{if(mode==='loading'){await gate;return fulfill(route,{},500);}return route.fallback();});
    await goto('/leaderboard');await trigger(page).click();await page.getByRole('status').filter({hasText:'Đang tải dữ liệu mùa'}).waitFor();await shot('loading');mode='ok';release();await page.getByRole('alert').waitFor();await shot('error');await page.getByRole('button',{name:'Thử lại',exact:true}).click();await option(page,33).waitFor();
    let slowRelease;const slowGate=new Promise(resolve=>slowRelease=resolve);
    await page.route(api+'/season-rankings/sports/3/seasons*',async route=>{const q=new URL(route.request().url()).searchParams.get('search');if(q==='slow'){await slowGate;return fulfill(route,{total:1,page:1,size:20,items:[{id:999,sportId:3,seasonNumber:999,name:'STALE SEARCH',status:'CLOSED'}]});}return route.fallback();});
    await search(page).fill('slow');await page.waitForRequest(r=>new URL(r.url()).searchParams.get('search')==='slow');await search(page).fill('33');await option(page,33).waitFor();slowRelease();await page.waitForTimeout(350);assert.equal(await page.getByText('STALE SEARCH',{exact:true}).count(),0);assert.ok(await option(page,33).isVisible());
  });
  await flow('sport-season-switch-hide-old-board-stale-safe',async({page,requests,goto,shot})=>{
    await goto('/leaderboard');await playersPager(page).getByRole('button',{name:'Sau',exact:true}).click();await playersPager(page).getByText('Trang 2 / 4 · 65 người chơi',{exact:true}).waitFor();
    let release;const gate=new Promise(resolve=>release=resolve);
    await page.route(api+'/season-rankings/seasons/7/leaderboard*',async route=>{await gate;return route.fallback();});
    await choose(page,3);await page.getByRole('status').filter({hasText:'Đang tải dữ liệu mùa'}).waitFor();assert.equal(await page.getByRole('heading',{name:'SportHub · Mùa 5',exact:true}).count(),0);assert.equal(await page.locator('tbody tr').count(),0);await shot('season-loading');
    await page.getByRole('combobox',{name:/^Môn thể thao/}).click();await page.getByRole('option',{name:'Bóng đá',exact:true}).click();await page.getByText('Chưa có mùa hiện tại',{exact:true}).waitFor();assert.ok((await trigger(page).innerText()).includes('Mùa hiện tại'));release();await page.waitForTimeout(350);assert.equal(await page.getByRole('heading',{name:'SportHub · Mùa 3',exact:true}).count(),0);
    assert.ok(requests.some(r=>r.path.endsWith('/seasons/7/leaderboard')&&r.query.page==='1'));assert.ok(requests.some(r=>r.path.endsWith('/sports/4/current')&&r.query.page==='1'));
    await trigger(page).click();const sportOptions=page.getByRole('listbox',{name:'Kết quả tìm mùa giải'});await sportOptions.getByRole('option').first().waitFor();assert.ok((await sportOptions.getByRole('option').innerText()).includes('Mùa 6'));await sportOptions.getByRole('option').click();await page.getByText('Lịch dự kiến — chưa có thành tích',{exact:true}).waitFor();assert.equal(await page.locator('tbody tr').count(),0);await shot('upcoming-long-name');
    await page.getByRole('combobox',{name:/^Môn thể thao/}).click();await page.getByRole('option',{name:'Bóng rổ',exact:true}).click();await page.getByText('Đang đối soát kết quả — chưa chốt mùa',{exact:true}).waitFor();await page.getByText('Đang đối soát',{exact:true}).waitFor();
  },{width:320,height:700},'dark');
  await flow('rapid-season-switch-late-board-and-player-loading',async({page,requests,goto,shot})=>{
    await goto('/leaderboard');let releasePage;const pageGate=new Promise(resolve=>releasePage=resolve);
    await page.route(api+'/season-rankings/sports/3/current*',async route=>{if(new URL(route.request().url()).searchParams.get('page')==='2')await pageGate;return route.fallback();});
    const next=playersPager(page).getByRole('button',{name:'Sau',exact:true});await next.focus();await page.keyboard.press('Enter');await page.getByRole('status').filter({hasText:'Đang tải dữ liệu mùa'}).waitFor();assert.equal(await next.isDisabled(),true);assert.equal(await page.locator('tbody tr').count(),0);await shot('player-loading');releasePage();await page.getByRole('cell',{name:'#21',exact:true}).waitFor();assert.ok(await next.evaluate(e=>e===document.activeElement));
    let release;const gate=new Promise(resolve=>release=resolve);await page.route(api+'/season-rankings/seasons/7/leaderboard*',async route=>{await gate;return route.fallback();});
    await choose(page,3);await page.getByRole('status').filter({hasText:'Đang tải dữ liệu mùa'}).waitFor();await choose(page,2);await page.getByText('Mùa đã hủy, không reset Elo và không có thành tích cuối mùa.',{exact:true}).waitFor();release();await page.waitForTimeout(350);
    assert.ok((await trigger(page).innerText()).includes('Mùa 2'));assert.equal(await page.getByRole('heading',{name:'SportHub · Mùa 3',exact:true}).count(),0);assert.equal(await page.locator('tbody tr').count(),0);assert.ok(requests.some(r=>r.path.endsWith('/seasons/6/leaderboard')&&r.query.page==='1'));
  });
  return results;
}
