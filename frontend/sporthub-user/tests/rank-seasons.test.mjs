import test, { before, after, beforeEach } from 'node:test';
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { PassThrough } from 'node:stream';
import { fileURLToPath } from 'node:url';
import { createServer } from 'vite';
import { canManageSeasons, createSeasonPayload, localToUtc, voidReason, seasonAction, seasonError, runSeasonCommand } from '../src/services/season-contract.js';
import { diagnosticCopy, readinessCopy, outcomeCopy, activityCopy, lifecycleCopy, installationCopy, diagnosticText, readinessText, outcomeText, activityText, lifecycleText, installationText, actionText, needsReview } from '../src/services/season-monitoring-copy.js';
import { rankAppearance, getRankAppearance } from '../src/services/rank-appearance.js';

const require = createRequire(import.meta.url);
const React = require('react'), { renderToString, renderToPipeableStream } = require('react-dom/server'), { MemoryRouter } = require('react-router-dom');
let server, client, api, admin, ui, rankUI, picker, SportLeaderboard, LeaderboardView, ProfileSeasonEntry, Guard, AdminShell, App, calls;
const storage = new Map();
before(async () => {
  server = await createServer({root:fileURLToPath(new URL('..',import.meta.url)),server:{middlewareMode:true,hmr:false},appType:'custom'});
  ({default:client}=await server.ssrLoadModule('/src/config/axiosClient.js'));
  ({seasonService:api}=await server.ssrLoadModule('/src/services/seasonService.js'));
  admin=await server.ssrLoadModule('/src/admin/pages/rank-seasons.jsx');
  ui=await server.ssrLoadModule('/src/components/shared/season-ui.jsx');
  rankUI=await server.ssrLoadModule('/src/components/shared/rank-tier.jsx');
  ({LeaderboardView,SportLeaderboard}=await server.ssrLoadModule('/src/user/pages/leaderboard.jsx'));
  picker=await server.ssrLoadModule('/src/components/shared/season-picker.jsx');
  ({ProfileSeasonEntry}=await server.ssrLoadModule('/src/user/components/profile-season-history.jsx'));
  ({default:Guard}=await server.ssrLoadModule('/src/components/auth/SeasonAdminRoute.jsx'));
  ({default:App}=await server.ssrLoadModule('/src/App.jsx'));
  ({AdminShell}=await server.ssrLoadModule('/src/admin/components/admin-shell.jsx'));
});
after(async()=>{await server?.close();});
beforeEach(()=>{
  calls=[];storage.clear();
  globalThis.localStorage={getItem:key=>storage.get(key)??null,removeItem:key=>storage.delete(key)};
  globalThis.window={location:{pathname:'/admin/rank-seasons',href:''}};
  globalThis.document={documentElement:{classList:{contains:()=>false}}};
  client.defaults.adapter=async config=>{calls.push(config);return {status:200,statusText:'OK',headers:{},data:{},config};};
});
const render=(Component,props={})=>renderToString(React.createElement(MemoryRouter,null,React.createElement(Component,props))).replace(/<!--.*?-->/g,'');
const token=claims=>storage.set('accessToken',`e30.${Buffer.from(JSON.stringify({exp:Date.now()/1000+3600,...claims})).toString('base64url')}.fixture`);
const season={id:9,sportId:3,sportName:'Cầu lông',seasonNumber:2,name:'Mùa thu',status:'ACTIVE',startAt:'2026-11-01T00:00:00Z',endAt:'2026-12-01T00:00:00Z',closedAt:'2026-12-02T00:00:00Z'};
const standing={userId:7,position:61,ratingPoints:321,rankTier:'GOLD',rankedMatches:4,wins:2,losses:1,draws:1,nextSeasonInitialRating:160};
test('strict grant never accepts ADMIN or OWNER fallback',()=>{
  assert.equal(canManageSeasons({isAuthenticated:true,roles:['ADMIN'],permissions:[]}),false);
  assert.equal(canManageSeasons({isAuthenticated:true,roles:[],permissions:['MANAGE_RANK_SEASONS']}),true);
  token({role:'ADMIN'});assert.ok(render(Guard,{children:'secret action'}).includes('không có quyền'));assert.ok(!render(Guard,{children:'secret action'}).includes('secret action'));
  token({permission:'MANAGE_RANK_SEASONS'});assert.ok(render(Guard,{children:'authorized content'}).includes('authorized content'));
});
test('anonymous and expired token never render privileged children',()=>{
  assert.ok(!render(Guard,{children:'privileged'}).includes('privileged'));
  token({exp:Date.now()/1000-1,permission:'MANAGE_RANK_SEASONS'});assert.ok(!render(Guard,{children:'privileged'}).includes('privileged'));
});
test('sidebar season link requires explicit permission even for ADMIN',()=>{
  token({role:'ADMIN'});assert.ok(!render(AdminShell,{children:'content'}).includes('Mùa xếp hạng'));
  token({role:'USER',permission:'MANAGE_RANK_SEASONS'});assert.ok(render(AdminShell,{children:'content'}).includes('Mùa xếp hạng'));
});
test('create validates positive IDs/name/interval and sends UTC once',()=>{
  const form={sportId:'3',seasonNumber:'2',name:' Mùa thu ',startAt:'2026-11-01T09:30',endAt:'2026-12-01T09:30'};
  const body=createSeasonPayload(form);
  assert.equal(body.startAt,new Date(form.startAt).toISOString());assert.ok(body.startAt.endsWith('Z'));assert.equal(body.name,'Mùa thu');assert.equal(body.resetRatio,undefined);
  for(const change of [{sportId:''},{seasonNumber:'0'},{seasonNumber:'2.2'},{name:' '},{name:'x'.repeat(151)},{endAt:form.startAt},{startAt:'invalid'},{startAt:'2026-02-30T09:30'}]) assert.throws(()=>createSeasonPayload({...form,...change}));
  assert.throws(()=>localToUtc(body.startAt)); // ISO Z cannot be converted twice.
});
test('VOID reason is trimmed and bounded before network access',()=>{
  assert.equal(voidReason(' empty season '),'empty season');assert.throws(()=>voidReason('  '));assert.throws(()=>voidReason('x'.repeat(501)));
});
test('activate/close visibility respects UTC interval',()=>{
  assert.equal(seasonAction({...season,status:'UPCOMING'},Date.parse('2026-11-05Z')),'activate');
  assert.equal(seasonAction({...season,status:'UPCOMING'},Date.parse(season.endAt)),null);
  assert.equal(seasonAction(season,Date.parse(season.endAt)),'close');
  assert.equal(seasonAction({...season,status:'CLOSING'},Date.parse(season.endAt)),null);
});
test('admin API mapping preserves server filters/audit pagination',async()=>{
  await api.list({sportId:3,category:'current',status:'CLOSING',page:3,size:20});await api.detail(9,{auditPage:2,auditSize:10});
  assert.equal(calls[0].url,'/rank-seasons');assert.equal(calls[0].params.page,3);assert.equal(calls[0].params.category,'current');assert.equal(calls[1].params.auditPage,2);
});
test('create handles 201 and AlreadyExists 200 as different outcomes',async()=>{
  for(const [status,code] of [[201,'Created'],[200,'AlreadyExists']]) {client.defaults.adapter=async config=>({status,statusText:'OK',headers:{},data:{code},config});const result=await api.create({});assert.equal(result.httpStatus,status);assert.equal(result.code,code);}
});
test('activate/close send expectedVersion; no arbitrary transition route',async()=>{
  await api.transition(9,'activate',2);await api.transition(9,'close',3);
  assert.deepEqual(calls.map(c=>[c.url,JSON.parse(c.data)]),[['/rank-seasons/9/activate',{expectedVersion:2}],['/rank-seasons/9/close',{expectedVersion:3}]]);
  assert.throws(()=>api.transition(9,'finalize',3));assert.equal(calls.length,2);
});
test('conflict and response uncertainty refresh exactly once without POST retry',async()=>{
  const conflict=Object.assign(new Error('stale'),{response:{status:409,data:{message:'Version changed'}}});let posts=0,reads=0;
  await assert.rejects(runSeasonCommand(async()=>{posts++;throw conflict;},async()=>{reads++;}),error=>error===conflict);
  assert.equal(posts,1);assert.equal(reads,1);
  const result=await runSeasonCommand(async()=>({code:'AlreadyActive'}),async()=>{reads++;});assert.equal(result.code,'AlreadyActive');assert.equal(reads,2);
});
test('VOID only sends reason and propagates blockers without auto retry',async()=>{
  await api.void(9,' duplicate ');assert.deepEqual(JSON.parse(calls[0].data),{reason:'duplicate'});
  assert.throws(()=>api.void(9,' '));assert.equal(calls.length,1);
  client.defaults.adapter=async config=>{calls.push(config);throw {response:{status:409,data:{code:'EvidenceMismatch'}}};};
  await assert.rejects(api.void(9,'reviewed'));assert.equal(calls.length,2);
});
test('readiness/scheduler endpoints are GET only',async()=>{
  await api.readiness(null,{sportId:3,page:2,size:10});await api.readiness(9,{page:2,size:10});await api.scheduler();
  assert.deepEqual(calls.map(c=>[c.method,c.url]),[['get','/rank-seasons/readiness'],['get','/rank-seasons/9/readiness'],['get','/rank-seasons/scheduler']]);
  const html=render(admin.SchedulerView,{data:{enabled:false,pollIntervalSeconds:60,batchSize:50,instanceId:'fixture-instance',lastTick:null}});
  assert.ok(html.includes('Lịch tự động đang tắt'));assert.ok(html.includes('không phải lịch sử của toàn bộ hệ thống'));assert.ok(!html.includes('<button'));
});
test('readiness renders proof, empty classification and blockers',()=>{
  const html=render(admin.ReadinessView,{data:{seasonId:9,dataReadiness:'BLOCKED',activity:'B_NO_ENROLLMENT_NO_STARTED_MATCH',evidenceConsistent:false,candidateGateEligible:false,findings:[{code:'MISSING_ENROLLMENT',detail:'Missing baseline',blocksEvidence:true}],ranks:{items:[]},matches:{items:[]}}});
  assert.ok(html.includes('Thiếu dữ liệu xếp hạng đầu mùa'));assert.ok(html.includes('Chưa có dữ liệu đầu mùa và chưa có trận bắt đầu'));assert.ok(html.includes('Trang chi tiết cho biết điều kiện chốt mùa'));assert.ok(html.includes('Thông tin giám sát không xác nhận quyền hoàn tất'));
  assert.ok(html.includes('MISSING_ENROLLMENT'));assert.ok(html.includes('Thông tin kỹ thuật'));assert.ok(!html.includes('<details open'));
});
test('Vietnamese presentation covers actual diagnostics, activity, readiness, lifecycle and tick codes',()=>{
  assert.deepEqual(Object.keys(diagnosticCopy),['CLEAN','LEGACY_BASELINE_OBSERVED','MISSING_ACTIVATION_PROOF','MISSING_ENROLLMENT','MISSING_SEASON_PROVENANCE','MISSING_RESULT_SEQUENCE','RECEIPT_CHAIN_MISMATCH','COUNTER_BASELINE_MISMATCH','WRONG_SPORT_OR_ROSTER','PENDING_MATCH','EMPTY_SEASON','NOT_YET_ACTIVATED','SNAPSHOT_MISMATCH','VOIDED_WITHOUT_RESET','VOID_AUDIT_MISMATCH','UNKNOWN_OR_UNVERIFIABLE']);
  for(const [map,read] of [[diagnosticCopy,diagnosticText],[readinessCopy,readinessText],[outcomeCopy,outcomeText],[activityCopy,activityText],[lifecycleCopy,lifecycleText],[installationCopy,installationText]])for(const code of Object.keys(map)) {
    const translated=read(code);assert.notEqual(translated,code);assert.ok(translated.length>0);
  }
  assert.equal(actionText('CLOSE'),'Chuyển sang đối soát');
  assert.equal(outcomeText('AlreadyClosing')[0],'Mùa đang đối soát');
  assert.equal(Object.keys(outcomeCopy).length,11);
  assert.equal(outcomeText('Finalized')[0],'Đã chốt mùa');
  assert.equal(outcomeText('BLOCKED_MatchCompletionBlocked')[0],'Chưa đủ điều kiện chốt mùa');
});
test('unknown and missing codes stay unverified, including inherited property names',()=>{
  for(const code of ['NEW_SERVER_STATE','toString','__proto__',undefined,null]) {
    assert.equal(diagnosticText(code)[0],'Chưa đủ thông tin để xác minh');
    assert.equal(readinessText(code)[0],'Chưa đủ thông tin để xác minh');
    assert.equal(outcomeText(code)[0],'Chưa đủ thông tin để xác minh');assert.equal(needsReview(code),true);
    assert.ok(activityText(code).startsWith('Chưa'));assert.ok(lifecycleText(code).startsWith('Chưa'));assert.ok(installationText(code).startsWith('Chưa'));
  }
});
test('readiness summary counts sports on current page and never fabricates season totals',()=>{
  const html=render(admin.ReadinessView,{sports:[{id:3,name:'Cầu lông'}],data:{total:31,dataReadiness:'BLOCKED_OR_UNPROVEN',items:[{id:3,seasonCount:7,matchCount:21,dataReadiness:'BLOCKED_PENDING_MATCH',findingCount:1,findings:[{code:'PENDING_MATCH',blocksEvidence:true,detail:'Raw English reason'}]},{id:4,seasonCount:4,dataReadiness:'EVIDENCE_CONSISTENT',findings:[]}]}});
  assert.ok(html.includes('Cầu lông'));assert.ok(html.includes('Tổng số môn được đánh giá'));assert.ok(html.includes('>31</dd>'));assert.ok(html.includes('Chỉ tính các môn trên trang này'));
  assert.ok(html.includes('Dữ liệu có mục cần đối soát'));assert.ok(html.includes('Có trận đấu chưa hoàn tất'));
  assert.ok(!html.includes('Mùa giải đã kiểm tra'));assert.ok(!html.includes('<button'));assert.ok(!html.includes('<details open'));
  const visible=html.replace(/<details[\s\S]*?<\/details>/g,'');assert.ok(!visible.includes('Raw English reason'));assert.ok(!visible.includes('BLOCKED_PENDING_MATCH'));
});
test('readiness no-data and verified states both defer completion authorization to season detail',()=>{
  for(const data of [{total:0,items:[],dataReadiness:'NOT_ESTABLISHED_NO_DATA'},{total:1,items:[{id:3,seasonCount:0,findings:[]}],dataReadiness:'NOT_ESTABLISHED_NO_DATA'}]) {
    const html=render(admin.ReadinessView,{data});assert.ok(html.includes('Chưa có dữ liệu mùa giải để kiểm tra.'));assert.ok(html.includes('không xác nhận quyền hoàn tất'));assert.ok(!html.includes('All checks passed'));
  }
  const html=render(admin.ReadinessView,{data:{total:1,dataReadiness:'EVIDENCE_CONSISTENT',items:[]}});assert.ok(html.includes('Dữ liệu xác minh nhất quán'));assert.ok(html.includes('không xác nhận quyền hoàn tất'));
  const pageOnly=render(admin.ReadinessView,{data:{total:11,dataReadiness:'BLOCKED_OR_UNPROVEN',items:[{id:3,seasonCount:0,dataReadiness:'NOT_ESTABLISHED_NO_DATA',findings:[]}]}});
  assert.ok(!pageOnly.includes('Chưa có dữ liệu mùa giải để kiểm tra.'));
});
test('scheduler enabled, disabled, unknown, no tick and actual outcomes are read only',()=>{
  for(const enabled of [true,false,undefined]) {
    const html=render(admin.SchedulerView,{data:{enabled,pollIntervalSeconds:60,batchSize:50,instanceId:'test-server',lastTick:null}});
    assert.ok(html.includes(enabled===true?'Lịch tự động đang hoạt động':enabled===false?'Lịch tự động đang tắt':'Chưa xác định trạng thái lịch tự động'));
    assert.ok(html.includes('Chưa có lần kiểm tra nào được ghi nhận'));assert.ok(html.includes('Chưa ghi nhận lần kiểm tra tự động nào.'));assert.ok(html.includes('Sơ đồ mô tả quy trình'));assert.ok(!html.includes('<button'));assert.ok(!html.includes('role="switch"'));
  }
  const html=render(admin.SchedulerView,{data:{enabled:true,lastTick:{startedAtUtc:'2026-11-17T05:00:00Z',completedAtUtc:'2026-11-17T05:01:00Z',cancelled:true,items:[...Object.keys(outcomeCopy),'NEW_SERVER_STATE'].map((outcome,i)=>({seasonId:i+1,action:'CLOSE',outcome,changed:outcome==='Transitioned'}))}}});
  for(const code of Object.keys(outcomeCopy))assert.ok(html.includes(outcomeText(code)[0]));assert.ok(html.includes('Lần kiểm tra đã dừng'));assert.ok(html.includes('Chưa đủ thông tin để xác minh'));assert.ok(html.includes('/admin/rank-seasons/1'));assert.ok(!html.includes('<button'));
});
test('lifecycle audit distinguishes system source from manual actors',()=>{
  const html=render(admin.LifecycleAudit,{audits:{total:2,items:[{id:1,source:'SCHEDULER',previousStatus:'UPCOMING',newStatus:'ACTIVE',previousVersion:1,newVersion:2},{id:2,source:'MANUAL',actorUserId:42,previousStatus:'ACTIVE',newStatus:'CLOSING',previousVersion:2,newVersion:3}]}});
  assert.ok(html.includes('Hệ thống · Hệ thống'));assert.ok(html.includes('Thủ công · Người dùng #42'));assert.ok(html.includes('Đang đối soát'));
});
test('current/history/profile read routes preserve pagination and do not send arbitrary actor',async()=>{
  await api.seasons(3,{page:2,size:20});await api.current(3,{page:3,size:20});await api.leaderboard(9,{page:4,size:20});await api.mine({page:2,size:10});
  assert.deepEqual(calls.map(c=>c.url),['/season-rankings/sports/3/seasons','/season-rankings/sports/3/current','/season-rankings/seasons/9/leaderboard','/season-rankings/me']);assert.equal(calls[2].params.page,4);
});
test('current standings use server season counters without client baseline/cumulative substitution',()=>{
  const html=render(LeaderboardView,{data:{season,dataStatus:'CURRENT',items:[standing]}});
  assert.ok(html.includes('#61'));assert.ok(html.includes('321'));assert.ok(html.includes('đã đối chiếu dữ liệu đầu mùa tại máy chủ'));assert.ok(html.includes('>4</td>'));
});
test('historical standings keep immutable position beyond top 50',()=>{
  const html=render(LeaderboardView,{data:{season:{...season,status:'CLOSED'},dataStatus:'FINAL',items:[standing]}});
  assert.ok(html.includes('#61'));assert.ok(html.includes('bản ghi kết quả đã chốt và không thay đổi'));assert.ok(html.includes('Elo cuối mùa'));
});
test('own profile exposes final only for CLOSED, not CLOSING/VOIDED/UPCOMING',()=>{
  for(const [status,dataStatus] of [['CLOSED','FINAL'],['CLOSING','PROVISIONAL_CLOSING'],['VOIDED','VOIDED_NO_ACHIEVEMENT'],['UPCOMING','SCHEDULED']]) {
    const html=render(ProfileSeasonEntry,{entry:{season:{...season,status},dataStatus,current:standing,final:standing}});
    assert.equal(html.includes('Elo khởi đầu mùa kế tiếp'),status==='CLOSED');
    assert.equal(html.includes('#61'),['CLOSED','CLOSING'].includes(status));
    if(status==='VOIDED')assert.ok(html.includes('không reset Elo'));
    if(status==='CLOSING')assert.ok(html.includes('Đang đối soát kết quả'));
  }
});
test('loading, empty, network retry and server pagination are accessible',()=>{
  assert.ok(render(ui.ReadState,{loading:true}).includes('role="status"'));
  assert.ok(render(ui.ReadState,{empty:true}).includes('Chưa có dữ liệu'));
  assert.ok(render(ui.ReadState,{error:new Error('network'),retry:()=>{}}).includes('Thử lại'));
  const html=render(ui.SeasonPager,{total:65,page:3,size:20,onPage:()=>{}});assert.ok(html.includes('65'));assert.ok(html.includes('Phân trang mùa'));
});
test('401 clears expired session; 403 propagates and must hide mutation UI',async()=>{
  storage.set('accessToken','old');storage.set('user','old');
  client.defaults.adapter=async()=>{throw {response:{status:401}};};await assert.rejects(api.mine({}));assert.equal(storage.has('accessToken'),false);assert.equal(window.location.href,'/login');
  client.defaults.adapter=async()=>{throw {response:{status:403}};};await assert.rejects(api.list({}));assert.ok(seasonError({response:{status:403}}).includes('không còn quyền'));
});
test('error statuses never become a success message',()=>{
  for(const status of [400,401,403,404,409,500])assert.ok(seasonError({response:{status,data:{message:'backend detail'}}}).includes('backend detail'));
});
test('season requests have bounded timeouts and timeout errors preserve uncertainty',async()=>{
  await api.current(3,{page:1});await api.readiness(9,{});await api.transition(9,'close',2);
  assert.equal(calls[0].timeout,30000);assert.equal(calls[1].timeout,60000);assert.equal(calls[2].timeout,30000);
  assert.ok(seasonError({code:'ECONNABORTED'}).includes('làm mới trạng thái'));
});
test('Admin season tools remain outlined semantic links with unchanged routes',()=>{
  const html=render(admin.default);
  for(const path of ['readiness','scheduler'])assert.match(html,new RegExp(`<a[^>]*class="[^"]*border-border[^"]*"[^>]*href="/admin/rank-seasons/${path}"`));
  assert.ok(html.includes('Công cụ quản lý mùa giải'));assert.ok(!html.includes('Enrollments'));assert.ok(!html.match(/<a[^>]*class="[^"]*border-transparent/));
});
test('Admin enrollment zero, unknown counts, action names and long full names remain distinct',()=>{
  const name='Mùa_xếp_hạng_dài_'.repeat(9);
  const html=render(admin.SeasonAdminTable,{sports:[{id:3,name:'Cầu lông'}],items:[{...season,id:1,seasonNumber:1,name,enrollmentCount:0},{...season,id:2,seasonNumber:2,enrollmentCount:null},{...season,id:3,seasonNumber:3}]});
  assert.ok(html.includes('Người chơi đầu mùa'));assert.ok(html.includes(admin.enrollmentHelp));assert.ok(html.includes('title="'+admin.enrollmentHelp+'"'));
  assert.ok(html.includes('>0</td>'));assert.equal((html.match(/Chưa xác định<\/td>/g)||[]).length,5);
  assert.ok(html.includes('Thao tác'));assert.ok(html.includes('aria-label="Xem chi tiết mùa 1: '+name+'"'));assert.ok(html.includes('href="/admin/rank-seasons/1"'));
  assert.ok(html.includes('line-clamp-2'));assert.ok(html.includes('title="'+name+'"'));assert.ok(html.includes('min-w-[1080px]'));assert.ok(html.includes('có thể cuộn ngang'));assert.ok(!html.includes('<button'));
});
test('Season picker keeps selected object without its option page and offers Vietnamese loading UI',()=>{
  const selected={...season,name:'Mùa ở trang khác',seasonNumber:33,status:'CLOSED'};
  const html=render(picker.SeasonPicker,{sportId:3,value:selected,onChange:()=>{}});
  assert.ok(html.includes('Chọn mùa giải'));assert.ok(html.includes('Mùa 33 — Mùa ở trang khác · Đã chốt mùa'));assert.ok(html.includes('class="sporthub-select2'));assert.ok(!html.includes('Phân trang danh sách mùa'));
  assert.equal(picker.seasonOptionLabel({...selected,status:'NEW_STATE'}),'Mùa 33 — Mùa ở trang khác · Chưa xác định trạng thái');
  const initial=render(SportLeaderboard,{sportId:3});assert.ok(initial.includes('Đang tải dữ liệu mùa'));assert.ok(!initial.includes('Phân trang kết quả tìm mùa'));
});
test('Season search extends GET params and player pager labels its own dataset',async()=>{
  await api.seasons(3,{page:2,size:20,search:'Mùa %_ 5'});assert.equal(calls[0].method,'get');assert.equal(calls[0].url,'/season-rankings/sports/3/seasons');assert.deepEqual(calls[0].params,{page:2,size:20,search:'Mùa %_ 5'});
  const html=render(ui.SeasonPager,{total:65,page:1,size:20,noun:'người chơi',label:'Phân trang bảng xếp hạng',onPage:()=>{}});assert.ok(html.includes('65 người chơi'));assert.ok(html.includes('Trang 1 / 4'));
});
test('Rank tier, lifecycle and data status use Vietnamese without changing machine values',()=>{
  assert.equal(ui.rankTierLabel('DIAMOND'),'Kim cương');assert.equal(ui.rankTierLabel('EMERALD'),'Lục bảo');assert.equal(ui.rankTierLabel('NEW_TIER'),'Chưa xác định');
  assert.ok(render(ui.SeasonStatus,{status:'VOIDED'}).includes('Đã hủy mùa'));assert.ok(render(ui.SeasonStatus,{status:'CLOSING'}).includes('Đang đối soát'));assert.ok(!render(ui.DataNotice,{status:'NEW_CODE'}).includes('NEW_CODE'));
});
test('All ten rank badges have Vietnamese labels, distinct tokens and decorative icons',()=>{
  assert.deepEqual(Object.keys(rankAppearance),['IRON','BRONZE','SILVER','GOLD','PLATINUM','EMERALD','DIAMOND','MASTER','GRANDMASTER','CHALLENGER']);
  assert.equal(new Set(Object.values(rankAppearance).map(x=>x.accent)).size,10);
  for(const [tier,appearance] of Object.entries(rankAppearance)) {
    const html=render(rankUI.RankTierBadge,{tier});assert.ok(html.includes(appearance.label));assert.ok(html.includes('data-rank-tier="'+tier+'"'));assert.ok(html.includes('aria-hidden="true"'));assert.ok(!html.includes('tabindex'));assert.ok(!html.includes('<button'));assert.ok(!html.includes('<img'));
  }
});
test('Rank foreground contrast covers badge, table and hovered row in both themes',()=>{
  const luminance=hex=>{const rgb=hex.slice(1).match(/../g).map(x=>parseInt(x,16)/255).map(x=>x<=0.04045?x/12.92:((x+0.055)/1.055)**2.4);return rgb[0]*0.2126+rgb[1]*0.7152+rgb[2]*0.0722;};
  const contrast=(a,b)=>{const x=luminance(a),y=luminance(b);return (Math.max(x,y)+0.05)/(Math.min(x,y)+0.05);};
  for(const appearance of [...Object.values(rankAppearance),getRankAppearance(null)])for(const theme of ['light','dark']) {
    const {foreground,background}=appearance[theme];
    for(const bg of [background,...(theme==='light'?['#FFFFFF','#F8FAFC','#F1F5F9']:['#131B2E','#1A253A','#0B0F17'])])assert.ok(contrast(foreground,bg)>=4.5,`${appearance.label} ${theme} on ${bg}: ${contrast(foreground,bg)}`);
  }
});
test('Unknown tier uses neutral fallback including null and inherited property names',()=>{
  for(const tier of ['FUTURE_TIER','toString','__proto__',null,undefined]) {
    const html=render(rankUI.RankTierBadge,{tier});assert.ok(html.includes('Chưa xác định'));assert.ok(html.includes('data-rank-tier="UNKNOWN"'));assert.ok(!html.includes('rank-tier-elite'));
  }
});
test('Elo renders exact server values, zero and negative scores without inventing changes or tiers',()=>{
  for(const value of [0,-16,321,950]) {
    const html=render(rankUI.EloValue,{value,tier:'IRON'});assert.ok(html.endsWith(`${value}</span>`));assert.ok(html.includes('tabular-nums'));assert.ok(html.includes('Điểm Elo:'));assert.ok(!html.includes('+16'));
  }
  for(const value of [null,undefined,NaN])assert.ok(render(rankUI.EloValue,{value}).includes('Chưa xác định'));
  const html=render(ui.Standings,{items:[{...standing,ratingPoints:950,rankTier:'IRON'}]});assert.ok(html.includes('data-rank-tier="IRON"'));assert.ok(html.includes('>Sắt<'));assert.ok(html.includes('950'));
});
test('Profile history reuses rank badges and exact final Elo but does not derive the next tier',()=>{
  const html=render(ProfileSeasonEntry,{entry:{season:{...season,status:'CLOSED'},dataStatus:'FINAL',current:null,final:standing}});
  assert.equal((html.match(/class="[^"]*rank-tier /g)||[]).length,1);assert.ok(html.includes('>Vàng<'));assert.ok(html.includes('160</span>'));assert.ok(html.includes('#61'));
});
test('Admin last-update help describes data concurrency and keeps version values',()=>{
  const html=render(admin.SeasonAdminTable,{items:[{...season,version:3}],sports:[]});
  assert.ok(html.includes('Phiên bản dữ liệu'));assert.ok(html.includes('title="'+admin.seasonVersionHelp+'"'));assert.ok(html.includes('aria-describedby="season-version-help"'));assert.ok(html.includes('>Bản số 3</td>'));assert.ok(!html.includes('>Phiên bản</th>'));
});
test('existing Auth/User/Sport/Team/Tournament routes still render through the real router',async()=>{
  token({role:'ADMIN',permission:['VIEW_SPORTS','VIEW_TEAMS','MANAGE_RANK_SEASONS']});
  for(const path of ['/login','/profile','/admin/sports','/my-teams','/tournaments','/leaderboard','/admin/rank-seasons']) {
    const html=await new Promise((resolve,reject)=>{
      const output=new PassThrough();let content='';output.on('data',data=>content+=data);output.on('end',()=>resolve(content));
      const stream=renderToPipeableStream(React.createElement(MemoryRouter,{initialEntries:[path]},React.createElement(App)),{onAllReady(){stream.pipe(output);},onError:reject});
    });
    assert.ok(html.length>100,`Route ${path} unexpectedly empty`);
    assert.ok(!html.includes('Đang tải trang…'),`Route ${path} only rendered a Suspense fallback`);
  }
});
