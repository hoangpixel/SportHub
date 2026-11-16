import test, { before, after, beforeEach } from 'node:test';
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { fileURLToPath } from 'node:url';
import { createServer } from 'vite';
import { canManageSeasons, createSeasonPayload, localToUtc, voidReason, seasonAction, seasonError, runSeasonCommand } from '../src/services/season-contract.js';

const require = createRequire(import.meta.url);
const React = require('react'), { renderToString } = require('react-dom/server'), { MemoryRouter } = require('react-router-dom');
let server, client, api, admin, ui, LeaderboardView, ProfileSeasonEntry, Guard, AdminShell, App, calls;
const storage = new Map();
before(async () => {
  server = await createServer({root:fileURLToPath(new URL('..',import.meta.url)),server:{middlewareMode:true,hmr:false},appType:'custom'});
  ({default:client}=await server.ssrLoadModule('/src/config/axiosClient.js'));
  ({seasonService:api}=await server.ssrLoadModule('/src/services/seasonService.js'));
  admin=await server.ssrLoadModule('/src/admin/pages/rank-seasons.jsx');
  ui=await server.ssrLoadModule('/src/components/shared/season-ui.jsx');
  ({LeaderboardView}=await server.ssrLoadModule('/src/user/pages/leaderboard.jsx'));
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
  assert.ok(html.includes('Đã tắt'));assert.ok(html.includes('không đại diện toàn cluster'));assert.ok(!html.includes('<button'));
});
test('readiness renders proof, empty classification and blockers',()=>{
  const html=render(admin.ReadinessView,{data:{seasonId:9,dataReadiness:'BLOCKED',activity:'B_NO_ENROLLMENT_NO_STARTED_MATCH',evidenceConsistent:false,candidateGateEligible:false,findings:[{code:'MISSING_ENROLLMENT',detail:'Missing baseline',blocksEvidence:true}],ranks:{items:[]},matches:{items:[]}}});
  assert.ok(html.includes('MISSING_ENROLLMENT'));assert.ok(html.includes('B_NO_ENROLLMENT'));assert.ok(html.includes('không phải quyền finalize'));
});
test('lifecycle audit distinguishes system source from manual actors',()=>{
  const html=render(admin.LifecycleAudit,{audits:{total:2,items:[{id:1,source:'SCHEDULER',previousStatus:'UPCOMING',newStatus:'ACTIVE',previousVersion:1,newVersion:2},{id:2,source:'MANUAL',actorUserId:42,previousStatus:'ACTIVE',newStatus:'CLOSING',previousVersion:2,newVersion:3}]}});
  assert.ok(html.includes('Scheduler (hệ thống)'));assert.ok(html.includes('Manual · User #42'));assert.ok(html.includes('CLOSING'));
});
test('current/history/profile read routes preserve pagination and do not send arbitrary actor',async()=>{
  await api.seasons(3,{page:2,size:20});await api.current(3,{page:3,size:20});await api.leaderboard(9,{page:4,size:20});await api.mine({page:2,size:10});
  assert.deepEqual(calls.map(c=>c.url),['/season-rankings/sports/3/seasons','/season-rankings/sports/3/current','/season-rankings/seasons/9/leaderboard','/season-rankings/me']);assert.equal(calls[2].params.page,4);
});
test('current standings use server season counters without client baseline/cumulative substitution',()=>{
  const html=render(LeaderboardView,{data:{season,dataStatus:'CURRENT',items:[standing]}});
  assert.ok(html.includes('#61'));assert.ok(html.includes('321'));assert.ok(html.includes('đã trừ baseline ở máy chủ'));assert.ok(html.includes('>4</td>'));
});
test('historical standings keep immutable position beyond top 50',()=>{
  const html=render(LeaderboardView,{data:{season:{...season,status:'CLOSED'},dataStatus:'FINAL',items:[standing]}});
  assert.ok(html.includes('#61'));assert.ok(html.includes('snapshot bất biến'));assert.ok(html.includes('Elo cuối mùa'));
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
test('existing Auth/User/Sport/Team/Tournament routes still render through the real router',()=>{
  token({role:'ADMIN',permission:['VIEW_SPORTS','VIEW_TEAMS','MANAGE_RANK_SEASONS']});
  for(const path of ['/login','/profile','/admin/sports','/my-teams','/tournaments','/leaderboard','/admin/rank-seasons']) {
    const html=renderToString(React.createElement(MemoryRouter,{initialEntries:[path]},React.createElement(App)));
    assert.ok(html.length>100,`Route ${path} unexpectedly empty`);
  }
});
