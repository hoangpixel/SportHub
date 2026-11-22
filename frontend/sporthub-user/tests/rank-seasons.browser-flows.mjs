import assert from 'node:assert/strict';

export async function runBrowserFlows({context,navigate,capture,layout,scan,evidence,origin}) {
  async function dialogShot(page,name){(evidence.dialogScreens??=[]).push(await capture(page,name,{viewportOnly:true,state:'dialog'}));}
  async function flow(name,test,viewport={width:1440,height:900}) {
    if(process.env.SPORTHUB_QA_FLOW && !process.env.SPORTHUB_QA_FLOW.split(',').includes(name))return;
    const ctx=await context(viewport);const page=await ctx.newPage();const errors=[];page.setDefaultTimeout(10000);page.setDefaultNavigationTimeout(20000);
    page.on('pageerror',error=>errors.push(error.message));
    await page.request.post(origin+'/__fixture/api/__qa/reset');
    try {
      const details=await test(page);assert.deepEqual(errors,[]);
      evidence.flows.push({name,passed:true,...details,...await capture(page,'flow-'+name),pageErrors:errors});console.log('PASS '+name);
    }catch(error){const result={name,passed:false,error:error.message,pageErrors:errors};if(page.url().startsWith(origin))Object.assign(result,await capture(page,'failed-flow-'+name));evidence.flows.push(result);evidence.failures.push(result);console.log('FAIL '+name+': '+error.message.split('\n')[0]);}
    finally {await ctx.close();}
  }
  async function keyboardTrap(page,dialog) {
    await dialog.waitFor();
    for(const key of ['Tab','Shift+Tab'])for(let n=0;n<16;n++){
      await page.keyboard.press(key);
      await page.waitForFunction(()=>document.querySelector('[role="dialog"]')?.contains(document.activeElement),{timeout:1000});
    }
    const focus=await page.evaluate(()=>{const style=getComputedStyle(document.activeElement);return {tag:document.activeElement.tagName,outline:style.outlineStyle,shadow:style.boxShadow};});
    assert.ok(focus.outline!=='none'||focus.shadow!=='none','No visible focus indicator');
  }
  await flow('create-keyboard-focus-restoration',async page=>{
    await navigate(page,'/admin/rank-seasons');const opener=page.getByRole('button',{name:'Tạo mùa',exact:true});
    await opener.focus();await page.keyboard.press('Enter');const dialog=page.getByRole('dialog');await keyboardTrap(page,dialog);
    assert.deepEqual(await scan(page),[],'Create dialog accessibility violations');
    await dialogShot(page,'dialog-create-320');
    await page.keyboard.press('Escape');await dialog.waitFor({state:'hidden'});
    await page.waitForFunction(()=>document.activeElement?.textContent?.trim()==='Tạo mùa',{timeout:1000});
  },{width:320,height:700});
  await flow('create-submit-utc-single-request',async page=>{
    await navigate(page,'/admin/rank-seasons');await page.getByRole('button',{name:'Tạo mùa',exact:true}).click();const dialog=page.getByRole('dialog');
    await dialog.getByRole('combobox',{name:'Môn thể thao'}).selectOption('3');await dialog.getByLabel('Số mùa',{exact:true}).fill('99');await dialog.getByLabel('Tên mùa',{exact:true}).fill('Mùa browser QA');
    await dialog.getByLabel('Bắt đầu (giờ địa phương)',{exact:true}).fill('2031-01-01T09:30');await dialog.getByLabel('Kết thúc (giờ địa phương)',{exact:true}).fill('2031-02-01T09:30');
    let release;const gate=new Promise(resolve=>release=resolve);let posts=0,payload;
    await page.route('**/__fixture/api/rank-seasons',async route=>{if(route.request().method()!=='POST')return route.continue();posts++;payload=route.request().postDataJSON();await gate;await route.continue();});
    await dialog.getByRole('button',{name:'Tạo mùa',exact:true}).click();await page.getByRole('button',{name:'Đang tạo…',exact:true}).waitFor();assert.ok(await page.getByRole('button',{name:'Đang tạo…',exact:true}).isDisabled());
    await page.keyboard.press('Enter');await page.keyboard.press('Escape');assert.ok(await dialog.isVisible());release();await dialog.waitFor({state:'hidden'});
    assert.equal(posts,1);assert.equal(payload.startAt,'2031-01-01T02:30:00.000Z');assert.equal(payload.endAt,'2031-02-01T02:30:00.000Z');assert.equal(payload.resetRatio,undefined);
    await page.getByText('Mùa browser QA',{exact:false}).first().waitFor();
  });
  await flow('admin-filters-server-pagination',async page=>{
    await navigate(page,'/admin/rank-seasons');await page.getByRole('button',{name:'Sau',exact:true}).click();await page.getByText('Trang 2 / 2',{exact:false}).waitFor();
    await page.getByRole('combobox',{name:'Nhóm mùa'}).selectOption('current');await page.getByText('Trang 1 / 1',{exact:false}).waitFor();
    await page.getByRole('combobox',{name:'Trạng thái mùa'}).selectOption('CLOSING');await page.getByRole('combobox',{name:'Môn thể thao',exact:true}).selectOption('5');
    await page.getByRole('link',{name:/Xem chi tiết mùa 4:/}).waitFor();
    const events=await (await page.request.get(origin+'/__fixture/api/__qa/events')).json();
    assert.ok(events.some(e=>e.path==='/rank-seasons'&&e.query.page==='2'));
    assert.ok(events.some(e=>e.path==='/rank-seasons'&&e.query.sportId==='5'&&e.query.status==='CLOSING'&&e.query.category==='current'));
  });
  await flow('activate-long-name-dialog',async page=>{
    await navigate(page,'/admin/rank-seasons/10');await page.getByRole('button',{name:'Kích hoạt mùa',exact:true}).click();const dialog=page.getByRole('dialog');
    await keyboardTrap(page,dialog);
    assert.ok(await dialog.evaluate(el=>el.scrollWidth<=el.clientWidth+1),'Long name clips dialog content');
    await dialogShot(page,'dialog-activate-long-name-320');
    await dialog.getByRole('button',{name:'Xác nhận',exact:true}).click();await dialog.waitFor({state:'hidden'});await page.getByRole('heading',{level:2}).locator('..').getByText('Đang diễn ra',{exact:true}).waitFor();
  },{width:320,height:700});
  await flow('close-only-closing',async page=>{
    await navigate(page,'/admin/rank-seasons/9');await page.getByRole('button',{name:'Ngừng nhận trận xếp hạng mới',exact:true}).click();const dialog=page.getByRole('dialog');
    assert.ok((await dialog.innerText()).includes('Chưa tạo bản ghi kết quả cuối mùa hoặc giảm điểm Elo'));
    await dialogShot(page,'dialog-close-1440');
    await dialog.getByRole('button',{name:'Xác nhận',exact:true}).click();await dialog.waitFor({state:'hidden'});await page.getByRole('heading',{level:2}).locator('..').getByText('Đang đối soát',{exact:true}).waitFor();
    const events=await (await page.request.get(origin+'/__fixture/api/__qa/events')).json();assert.equal(events.filter(e=>e.method==='POST').length,1);assert.equal(events.find(e=>e.method==='POST').path,'/rank-seasons/9/close');
  });
  await flow('stale-409-refresh-no-retry',async page=>{
    await navigate(page,'/admin/rank-seasons/9');await page.getByRole('button',{name:'Ngừng nhận trận xếp hạng mới',exact:true}).click();await page.request.post(origin+'/__fixture/api/__qa/stale',{data:{id:9}});
    await page.getByRole('dialog').getByRole('button',{name:'Xác nhận',exact:true}).click();await page.getByRole('dialog').waitFor({state:'hidden'});
    await page.getByRole('alert').filter({hasText:'Dữ liệu hoặc điều kiện đã thay đổi'}).waitFor();await page.getByText('Bản số 3',{exact:true}).waitFor();
    const events=await (await page.request.get(origin+'/__fixture/api/__qa/events')).json();assert.equal(events.filter(e=>e.method==='POST').length,1);assert.ok(events.some(e=>e.path==='/rank-seasons/9/readiness'));
  });
  await flow('void-validation-pending-terminal-audit',async page=>{
    await navigate(page,'/admin/rank-seasons/8');assert.equal(await page.getByRole('button',{name:'Hủy mùa rỗng',exact:true}).count(),0);
    await page.getByRole('button',{name:'Kiểm tra điều kiện hủy mùa',exact:true}).click();await page.getByRole('button',{name:'Hủy mùa rỗng',exact:true}).click();const dialog=page.getByRole('dialog');
    assert.ok((await dialog.innerText()).includes('Không thể hoàn tác. Điểm Elo được giữ nguyên'));
    const reason=dialog.getByLabel('Lý do hủy mùa (1–500 ký tự)',{exact:true});await reason.fill('   ');await dialog.getByRole('button',{name:'Xác nhận',exact:true}).click();await dialog.getByRole('alert').waitFor();
    await reason.fill('Mùa rỗng được kiểm chứng bằng browser fixture');
    let release;const gate=new Promise(resolve=>release=resolve);let posts=0;
    await page.route('**/__fixture/api/rank-seasons/8/void',async route=>{posts++;await gate;await route.continue();});
    await dialog.getByRole('button',{name:'Xác nhận',exact:true}).click();await page.getByRole('button',{name:'Đang xử lý…',exact:true}).waitFor();assert.ok(await page.getByRole('button',{name:'Đang xử lý…',exact:true}).isDisabled());await page.keyboard.press('Escape');await page.mouse.click(4,4);await page.keyboard.press('Enter');assert.ok(await dialog.isVisible());await dialogShot(page,'dialog-void-pending-390');release();
    await dialog.waitFor({state:'hidden'});await page.getByRole('heading',{name:'Lịch sử hủy mùa #44',exact:true}).waitFor();assert.equal(posts,1);assert.equal(await page.getByRole('button',{name:'Hủy mùa rỗng',exact:true}).count(),0);
    await page.waitForFunction(()=>document.activeElement?.textContent?.trim()==='Làm mới trạng thái mùa',{timeout:1000});
  },{width:390,height:844});
  await flow('leaderboard-history-immutable-position-profile-states',async page=>{
    await navigate(page,'/leaderboard');await page.getByRole('row').filter({hasText:'#1'}).first().waitFor();await page.getByRole('combobox',{name:/^Môn thể thao/}).click();await page.getByRole('option',{name:'Bóng đá',exact:true}).click();await page.getByText('Chưa có mùa hiện tại',{exact:true}).waitFor();
    await page.getByRole('combobox',{name:/^Môn thể thao/}).click();await page.getByRole('option',{name:'Cầu lông',exact:true}).click();await page.getByRole('combobox',{name:/Chọn mùa giải/}).click();await page.getByRole('combobox',{name:'Tìm mùa theo tên hoặc số mùa'}).fill('3');await page.getByRole('option').filter({has:page.getByText('SportHub · Mùa 3',{exact:true})}).click();
    for(let n=0;n<3;n++){await page.getByRole('navigation',{name:'Phân trang bảng xếp hạng',exact:true}).getByRole('button',{name:'Sau',exact:true}).click();await page.getByText(`Trang ${n+2} / 4`,{exact:false}).waitFor();}
    await page.getByRole('row').filter({hasText:'#61'}).first().waitFor();assert.ok((await page.getByRole('row').filter({hasText:'#61'}).first().innerText()).includes('939'));
    await navigate(page,'/profile');await page.getByRole('heading',{name:'Xếp hạng & lịch sử mùa của tôi',exact:true}).waitFor();
    for(const label of ['Đang đối soát kết quả','Mùa đã hủy, không reset Elo','Lịch dự kiến','Elo khởi đầu mùa kế tiếp'])assert.ok((await page.locator('main').innerText()).includes(label));
    assert.ok((await page.locator('main').innerText()).includes('#61'));
  });
  for(const mode of ['anonymous','expired','user','admin-denied'])await flow('auth-'+mode,async page=>{
    await navigate(page,'/admin/rank-seasons?fixtureAuth='+mode);
    if(['anonymous','expired'].includes(mode))assert.equal(new URL(page.url()).pathname,'/login');
    else {await page.getByRole('alert').filter({hasText:'không có quyền'}).waitFor();assert.equal(await page.getByRole('button',{name:'Tạo mùa',exact:true}).count(),0);}
  });
  await flow('revoked-403-hides-actions',async page=>{
    await navigate(page,'/admin/rank-seasons/9');let posts=0;
    await page.route('**/__fixture/api/rank-seasons/**',async route=>{if(route.request().method()==='POST')posts++;await route.fulfill({status:403,contentType:'application/json',body:JSON.stringify({message:'Permission revoked fixture'})});});
    await page.getByRole('button',{name:'Ngừng nhận trận xếp hạng mới',exact:true}).click();await page.getByRole('dialog').getByRole('button',{name:'Xác nhận',exact:true}).click();await page.getByRole('alert').filter({hasText:'không còn quyền'}).waitFor();
    assert.equal(posts,1);assert.equal(await page.getByRole('button',{name:'Ngừng nhận trận xếp hạng mới',exact:true}).count(),0);
  });
  for(const status of [401,404,500,'network'])await flow('failure-'+status,async page=>{
    let calls=0;await page.route('**/__fixture/api/rank-seasons/9?**',async route=>{calls++;if(status==='network')return route.abort('timedout');return route.fulfill({status,contentType:'application/json',body:JSON.stringify({message:'Failure fixture'})});});
    await navigate(page,'/admin/rank-seasons/9');if(status===401)await page.waitForURL('**/login');else await page.getByRole('alert').waitFor();assert.equal(calls,1);
  });
  for(const route of ['/admin/rank-seasons','/leaderboard'])await flow('drawer-keyboard-'+(route.includes('admin')?'admin':'user'),async page=>{
    await navigate(page,route);const opener=page.getByRole('button',{name:'Mở menu',exact:true});await opener.focus();await page.keyboard.press('Space');const dialog=page.getByRole('dialog');await keyboardTrap(page,dialog);assert.deepEqual(await scan(page),[]);await page.keyboard.press('Escape');await dialog.waitFor({state:'hidden'});assert.ok(await opener.evaluate(el=>el===document.activeElement));
  },{width:390,height:844});
  await flow('scheduler-read-only',async page=>{
    await navigate(page,'/admin/rank-seasons/scheduler');await page.getByRole('button',{name:'Kiểm tra lại',exact:true}).click();
    assert.ok((await page.locator('main').innerText()).includes('Lịch tự động đang tắt'));assert.ok((await page.locator('main').innerText()).includes('không phải lịch sử của toàn bộ hệ thống'));
    const events=await (await page.request.get(origin+'/__fixture/api/__qa/events')).json();assert.ok(!events.some(e=>e.method==='POST'));assert.ok(!/bật scheduler|chạy tick|force finalize/i.test(await page.locator('main').innerText()));
  });
  await flow('loading-empty-retry-500',async page=>{
    let release;const gate=new Promise(resolve=>release=resolve);let mode='loading',calls=0;
    await page.route('**/__fixture/api/rank-seasons?**',async route=>{calls++;if(mode==='loading')await gate;if(mode==='error')return route.fulfill({status:500,contentType:'application/json',body:'{"message":"Retry fixture"}'});return route.fulfill({status:200,contentType:'application/json',body:'{"total":0,"page":1,"size":20,"items":[]}'});});
    // Wait for DOM content rather than network-idle while this test deliberately holds the request.
    await page.goto(origin+'/admin/rank-seasons',{waitUntil:'domcontentloaded'});await page.getByRole('status').filter({hasText:'Đang tải dữ liệu mùa'}).waitFor();
    mode='error';release();await page.getByRole('alert').filter({hasText:'Không thể tải dữ liệu'}).waitFor();assert.equal(calls,1);
    mode='empty';await page.getByRole('button',{name:'Thử lại',exact:true}).click();await page.getByText('Chưa có dữ liệu mùa.',{exact:true}).waitFor();assert.equal(calls,2);
  });
  await flow('chunk-load-error-boundary',async page=>{
    await page.route('**/src/user/pages/leaderboard.jsx*',route=>route.abort('failed'));
    await page.goto(origin+'/leaderboard',{waitUntil:'networkidle'});await page.getByRole('heading',{name:'Không thể tải trang',exact:true}).waitFor();assert.ok(await page.getByRole('button',{name:'Tải lại trang',exact:true}).isVisible());
  });
  await flow('actual-request-timeout',async page=>{
    let release;const gate=new Promise(resolve=>release=resolve);let requests=0;
    await page.route('**/__fixture/api/rank-seasons/9?**',async route=>{requests++;await gate;try{await route.fulfill({status:200,contentType:'application/json',body:'{}'});}catch{/* Client has already timed out and cancelled this interception. */}});
    const start=performance.now();await page.goto(origin+'/admin/rank-seasons/9',{waitUntil:'domcontentloaded'});await page.getByRole('status').filter({hasText:'Đang tải dữ liệu mùa'}).waitFor();
    await page.getByRole('alert').filter({hasText:'quá thời gian chờ'}).waitFor({timeout:35000});release();
    const elapsed=performance.now()-start;assert.equal(requests,1);assert.ok(elapsed>=29000);return {elapsedMilliseconds:elapsed,configuredRequestTimeoutMilliseconds:30000};
  });
  await flow('create-backend-400-no-success',async page=>{
    let posts=0;await page.route('**/__fixture/api/rank-seasons',async route=>{if(route.request().method()!=='POST')return route.continue();posts++;await route.fulfill({status:400,contentType:'application/json',body:'{"message":"Input validation fixture"}'});});
    await navigate(page,'/admin/rank-seasons');await page.getByRole('button',{name:'Tạo mùa',exact:true}).click();const dialog=page.getByRole('dialog');
    await dialog.getByRole('combobox',{name:'Môn thể thao'}).selectOption('3');await dialog.getByLabel('Số mùa',{exact:true}).fill('99');await dialog.getByLabel('Tên mùa',{exact:true}).fill('Mùa validation');
    await dialog.getByLabel('Bắt đầu (giờ địa phương)',{exact:true}).fill('2031-01-01T09:30');await dialog.getByLabel('Kết thúc (giờ địa phương)',{exact:true}).fill('2031-02-01T09:30');await dialog.getByRole('button',{name:'Tạo mùa',exact:true}).click();
    await dialog.getByRole('alert').filter({hasText:'Dữ liệu nhập không hợp lệ'}).waitFor();assert.equal(posts,1);assert.ok(await dialog.isVisible());assert.equal(await page.locator('.swal2-toast').count(),0);
  });
  await flow('horizontal-table-keyboard-scroll',async page=>{
    await navigate(page,'/leaderboard');const region=page.getByRole('region',{name:'Bảng xếp hạng, có thể cuộn ngang',exact:true});await region.focus();
    assert.ok(await region.evaluate(el=>el.scrollWidth>el.clientWidth));await page.keyboard.press('ArrowRight');await page.waitForFunction(()=>document.querySelector('[aria-label="Bảng xếp hạng, có thể cuộn ngang"]').scrollLeft>0);
    assert.equal((await layout(page)).documentWidth,320);
  },{width:320,height:700});
  await flow('drawer-resize-restores-desktop',async page=>{
    await navigate(page,'/leaderboard');await page.getByRole('button',{name:'Mở menu',exact:true}).click();await page.getByRole('dialog').waitFor();
    await page.setViewportSize({width:1440,height:900});await page.getByRole('dialog').waitFor({state:'hidden'});
    await page.waitForFunction(()=>!document.querySelector('main').inert && document.body.style.overflow!=='hidden');
    assert.equal(await page.locator('main').evaluate(el=>el.inert),false);assert.notEqual(await page.evaluate(()=>document.body.style.overflow),'hidden');
  },{width:390,height:844});
  await flow('profile-mobile-state-screens',async page=>{
    await navigate(page,'/profile');const screenshots=[];
    for(const [state,label] of [['active','Thống kê riêng mùa hiện tại'],['closing','Đang đối soát kết quả'],['closed','Elo khởi đầu mùa kế tiếp'],['voided','Mùa đã hủy, không reset Elo'],['upcoming','Lịch dự kiến']]){
      const entry=page.locator('article').filter({hasText:label}).first();await entry.scrollIntoViewIfNeeded();assert.equal((await layout(page)).documentWidth,390);
      screenshots.push(await capture(page,'profile-mobile-'+state,{viewportOnly:true,state}));
    }
    return {stateScreens:screenshots};
  },{width:390,height:844});
  await flow('route-suspense-loading',async page=>{
    let release;const gate=new Promise(resolve=>release=resolve);
    await page.route('**/src/user/pages/leaderboard.jsx*',async route=>{await gate;await route.continue();});
    await page.goto(origin+'/leaderboard',{waitUntil:'domcontentloaded'});await page.getByRole('status').filter({hasText:'Đang tải trang…'}).waitFor();
    const loadingScreen=await capture(page,'route-suspense-loading',{viewportOnly:true,state:'route-loading'});release();await page.getByRole('heading',{name:'Bảng xếp hạng theo mùa',exact:true}).waitFor();return {loadingScreen};
  });
}
