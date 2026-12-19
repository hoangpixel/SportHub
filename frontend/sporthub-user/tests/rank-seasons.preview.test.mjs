import test,{before,after} from 'node:test';
import assert from 'node:assert/strict';
import {createServer} from 'vite';
import {createRequire} from 'node:module';
const require=createRequire(import.meta.url),React=require('react'),{renderToStaticMarkup}=require('react-dom/server');
let server,ui,api,client;
before(async()=>{server=await createServer({server:{middlewareMode:true,hmr:false},appType:'custom'});ui=await server.ssrLoadModule('/src/admin/components/season-finalization-preview.jsx');({seasonService:api}=await server.ssrLoadModule('/src/services/seasonService.js'));({default:client}=await server.ssrLoadModule('/src/config/axiosClient.js'));});
after(async()=>{await server?.close();});
const base={name:'Mùa thử',sportId:3,status:'CLOSING',version:3,matchParticipantCount:1,completedMatchCount:1,pendingMatchCount:0,candidateGatePassed:true,blockers:[],expectedSnapshotCount:1,totalEloBefore:609,totalEloAfter:304,total:1,page:1,size:20,items:[{userId:123,finalPosition:9,finalTier:'GOLD',finalRating:609,nextSeasonInitialRating:304,rankedMatches:1,wins:1,losses:0,draws:0}],capturedAtUtc:'2026-11-17T00:00:00Z',evidenceFingerprint:'A'.repeat(64),policyId:'RANK_SEASON_FINALIZATION_V1'};

const kpis = props => renderToStaticMarkup(React.createElement(ui.PreviewKpiSummary,props));
const kpiValues = html => [...html.matchAll(/<dd\b[^>]*><span[^>]*>([^<]*)<\/span>/g)].map(match=>match[1]);
test('KPI cards preserve all six API values including zero and negative floor totals',()=>{
  const html=kpis({data:{...base,matchParticipantCount:20,completedMatchCount:7,pendingMatchCount:0,expectedSnapshotCount:20,totalEloBefore:0,totalEloAfter:-2}});
  assert.deepEqual(kpiValues(html),['20','7','0','20','0','-2']);
  for(const label of ['Tổng quan kết quả cuối mùa','Người đã tham gia trận','Trận hoàn tất','Trận chưa hoàn tất','Số bản ghi thành tích cuối mùa dự kiến','Tổng Elo cuối mùa','Tổng Elo dự kiến sau giảm 50%'])assert.ok(html.includes(label),label);
  const afterCard=html.slice(html.indexOf('Tổng Elo dự kiến sau giảm 50%'));
  assert.ok(!/text-(red|destructive)|bg-(red|destructive)/.test(afterCard));
  assert.ok(!html.includes('<button'));
});
test('all KPI null and missing values remain unknown rather than becoming zero',()=>{
  for(const data of [{},{matchParticipantCount:null,completedMatchCount:null,pendingMatchCount:null,expectedSnapshotCount:null,totalEloBefore:null,totalEloAfter:null}]){
    const html=kpis({data});
    assert.deepEqual(kpiValues(html),Array(6).fill('Chưa xác định'));
    assert.ok(!html.includes('Dữ liệu đã được xác minh'));
  }
});
test('KPI success indication requires explicit candidate validation as well as zero pending',()=>{
  for(const candidateGatePassed of [false,undefined,null])assert.ok(!kpis({data:{...base,candidateGatePassed}}).includes('Dữ liệu đã được xác minh'));
  assert.ok(!kpis({data:{...base,pendingMatchCount:2}}).includes('Dữ liệu đã được xác minh'));
  assert.ok(kpis({data:base}).includes('Dữ liệu đã được xác minh'));
});
test('loading and error KPI states hide old totals and verification without mutation controls',()=>{
  for(const state of [{loading:true},{error:new Error('unavailable')}]){
    const html=kpis({data:base,...state});
    assert.deepEqual(kpiValues(html),Array(6).fill('Chưa xác định'));
    assert.ok(!html.includes('Dữ liệu đã được xác minh'));
    assert.ok(!html.includes('<button'));
    if(state.loading){assert.ok(html.includes('aria-busy="true"'));assert.ok(html.includes('role="status"'));assert.ok(html.includes('Đang tải thống kê'));}
    else assert.ok(html.includes('Chưa thể tải thống kê'));
  }
});
test('KPI layout uses responsive columns, semantic theme tokens and decorative icons without animation',()=>{
  const html=kpis({data:base});
  for(const token of ['grid-cols-1','sm:grid-cols-2','lg:grid-cols-3','bg-card','text-foreground','tabular-nums'])assert.ok(html.includes(token),token);
  assert.equal((html.match(/<dt\b/g)||[]).length,6);
  assert.equal((html.match(/<dd\b/g)||[]).length,6);
  assert.equal((html.match(/<svg[^>]*aria-hidden="true"/g)||[]).length,7);
  assert.ok(!html.includes('animate-'));
});
test('preview client only GETs the bounded backend page',async()=>{globalThis.localStorage={getItem:()=>null};let request;client.defaults.adapter=async config=>{request=config;return {data:base,status:200,headers:{},config};};assert.equal(await api.preview(8,{page:2,size:20}),base);assert.equal(request.method,'get');assert.equal(request.url,'/rank-seasons/8/finalize-preview');assert.deepEqual(request.params,{page:2,size:20});assert.equal(typeof api.finalize,'function');});
test('preview renders exact server position, Elo and counters without finalize control',()=>{const html=renderToStaticMarkup(React.createElement(ui.PreviewProjection,{data:base,sportName:'Cầu lông'}));for(const term of ['#9','609','304','Phiên bản dữ liệu: Bản số','Quyền hoàn tất và cấu hình vận hành được xác minh riêng','Thông tin kỹ thuật'])assert.ok(html.includes(term),term);assert.ok(!html.includes('Force Finalize'));assert.ok(!html.includes('Xác nhận chốt'));});
for(const [name,change,expected] of [['closed',{status:'CLOSED'},'Mùa đã chốt'],['void',{status:'VOIDED'},'Mùa đã hủy'],['empty',{candidateGatePassed:false,blockers:['EMPTY_SEASON_REQUIRES_VOID']},'Mùa rỗng'],['pending',{pendingMatchCount:1},'chưa hoàn tất'],['missing',{candidateGatePassed:false,blockers:['MISSING_ACTIVATION_PROOF']},'chưa đủ điều kiện']])test(name+' is distinct and terminal rows are hidden',()=>{const p={...base,...change};assert.ok(ui.previewState(p).includes(expected));const html=renderToStaticMarkup(React.createElement(ui.PreviewProjection,{data:p}));if(['CLOSED','VOIDED'].includes(p.status))assert.ok(!html.includes('Người chơi #123'));});
test('every known backend blocker has Vietnamese copy',()=>{for(const code of ['NOT_CLOSING','END_NOT_REACHED','MISSING_ACTIVATION_PROOF','PENDING_MATCH','EMPTY_SEASON_REQUIRES_VOID','ENROLLMENT_UNVERIFIED','CANDIDATE_EVIDENCE_REJECTED','SNAPSHOT_PLAN_INVALID'])assert.ok(ui.previewBlockers[code]);});
test('finalize sends the original server-issued intent unchanged and propagates conflict',async()=>{
  globalThis.localStorage={getItem:()=>null};
  const intent=Object.freeze({expectedVersion:3,expectedEvidenceFingerprint:'B'.repeat(64),confirmation:'FINALIZE_SEASON_V1'});
  const requests=[];
  client.defaults.adapter=async config=>{requests.push(config);return {data:{code:requests.length===1?'Finalized':'AlreadyFinalized',auditId:7},status:200,headers:{},config};};
  assert.equal((await api.finalize(8,intent)).code,'Finalized');
  assert.equal((await api.finalize(8,intent)).code,'AlreadyFinalized');
  for(const request of requests){assert.equal(request.method,'post');assert.equal(request.url,'/rank-seasons/8/finalize');assert.equal(request.timeout,60000);assert.deepEqual(JSON.parse(request.data),intent);}
  assert.equal(requests[0].data,requests[1].data);
  const conflict=Object.assign(new Error('conflict'),{response:{status:409,data:{code:'StaleVersion'}}});
  client.defaults.adapter=async()=>{throw conflict;};
  await assert.rejects(api.finalize(8,intent),error=>error===conflict);
});
test('controlled preview reflects backend E2E mode without inferring it from availability',()=>{
  const html=renderToStaticMarkup(React.createElement(ui.PreviewProjection,{data:{...base,controlledFinalizeEnabled:true,runtimeMode:'ControlledE2E'},sportName:'Cầu lông'}));
  assert.ok(html.includes('ControlledE2E'));assert.ok(html.includes('E2E có kiểm soát'));
});

test('manual sandbox preview names the separate runtime scope',()=>{
  const html=renderToStaticMarkup(React.createElement(ui.PreviewProjection,{data:{...base,controlledFinalizeEnabled:true,runtimeMode:'ControlledManualSandbox'}}));
  assert.ok(html.includes('ControlledManualSandbox'));assert.ok(html.includes('Sandbox thủ công có kiểm soát'));assert.ok(!html.includes('E2E cô lập'));
});
test('active completion and closing finalize retain exact original intent after timeout',async()=>{
  const active=ui.finalizationIntent({...base,status:'ACTIVE',canFinalize:true});
  assert.equal(active.operation,'complete');assert.ok(Object.isFrozen(active));
  const closing=ui.finalizationIntent({...base,canFinalize:true});assert.equal(closing.operation,'finalize');
  const calls=[];let lost=true;
  const fake={complete:async(id,body)=>{calls.push({id,body});if(lost){lost=false;throw Object.assign(new Error('timeout'),{isAxiosError:true});}return {code:'AlreadyFinalized'};},finalize:async()=>{throw new Error('wrong endpoint');}};
  await assert.rejects(ui.sendFinalizationIntent(1,active,fake));assert.equal(calls.length,1);
  assert.equal((await ui.sendFinalizationIntent(1,active,fake)).code,'AlreadyFinalized');
  assert.deepEqual(calls[0],calls[1]);assert.equal(calls[0].body.expectedVersion,base.version);
  assert.equal(calls[0].body.confirmation,'FINALIZE_SEASON_V1');assert.ok(!('operation' in calls[0].body));
});
test('ineligible or terminal preview cannot produce confirmation intent',()=>{
  for(const p of [{...base,canFinalize:false},{...base,status:'CLOSED',canFinalize:true},{...base,canFinalize:true,evidenceFingerprint:'bad'}])assert.throws(()=>ui.finalizationIntent(p));
});
test('completion preview GET and atomic command POST use separate actual endpoints',async()=>{
  globalThis.localStorage={getItem:()=>null};const requests=[];
  client.defaults.adapter=async config=>{requests.push(config);return {data:{code:'Finalized'},status:200,headers:{},config};};
  await api.completionPreview(1,{page:1,size:20});assert.equal(requests[0].method,'get');assert.equal(requests[0].url,'/rank-seasons/1/completion-preview');
  const body={expectedVersion:2,expectedEvidenceFingerprint:'A'.repeat(64),confirmation:'FINALIZE_SEASON_V1'};
  await api.complete(1,body);assert.equal(requests[1].method,'post');assert.equal(requests[1].url,'/rank-seasons/1/complete');assert.deepEqual(JSON.parse(requests[1].data),body);
});

test('completion action is prominent, enabled only by completion authorization and render never submits',()=>{
  let clicked=0;
  const data={...base,canFinalize:true,hasFinalizePermission:true,controlledFinalizeEnabled:true,matchParticipantCount:20,completedMatchCount:7,expectedSnapshotCount:20};
  const html=renderToStaticMarkup(React.createElement(ui.CompletionActions,{data,onConfirm:()=>clicked++}));
  for(const term of ['Hoàn tất mùa giải','Kết thúc mùa giải &amp; Reset Elo 50%','Đủ điều kiện hoàn tất','Người đã tham gia trận','Trận hoàn tất','Snapshot dự kiến','min-h-12','whitespace-normal','aria-describedby'])assert.ok(html.includes(term),term);
  assert.ok(!/<button[^>]*\sdisabled(?:=|\s|>)/.test(html));assert.equal(clicked,0);
  assert.ok(!html.includes('Đóng nhận trận, kiểm tra lại dữ liệu'));
  assert.ok(!html.includes('sticky')); // top action stays in flow, never overlays the table
});
for(const [name,data,flags,reason] of [
  ['before end',{...base,canFinalize:false,blockers:['END_NOT_REACHED']},{},'Chưa đến thời điểm'],
  ['permission',{...base,canFinalize:false,hasFinalizePermission:false},{},'FINALIZE_RANK_SEASONS'],
  ['runtime',{...base,canFinalize:false,hasFinalizePermission:true,controlledFinalizeEnabled:false},{},'Cấu hình vận hành'],
  ['evidence',{...base,canFinalize:false,hasFinalizePermission:true,controlledFinalizeEnabled:true,blockers:['PENDING_MATCH']},{},'Còn trận'],
  ['loading',{...base,canFinalize:true},{loading:true},'Đang tải'],
  ['error',{...base,canFinalize:true},{error:new Error('read failed')},'tải lại'],
  ['busy',{...base,canFinalize:true},{busy:true},'Vui lòng chờ'],
  ['unknown request',{...base,canFinalize:true},{intent:{expectedVersion:3}},'yêu cầu trước'],
])test(`completion button disabled with explanation: ${name}`,()=>{
  const html=renderToStaticMarkup(React.createElement(ui.CompletionActions,{data,...flags}));
  assert.match(html,/<button[^>]*\sdisabled(?:=|\s|>)/);assert.ok(html.includes(reason));
  assert.ok(!html.includes('Đủ điều kiện hoàn tất'));assert.ok(ui.completionActionState(data,flags).disabled);
});
test('exact-name confirmation remains required and cannot confirm while busy',()=>{
  assert.equal(ui.canConfirmSeason(base.name,base.name),true);
  for(const typed of ['',base.name+' ',base.name.toUpperCase()])assert.equal(ui.canConfirmSeason(base.name,typed),false);
  assert.equal(ui.canConfirmSeason(base.name,base.name,true),false);
  assert.equal(ui.canConfirmSeason(undefined,''),false);
});
test('terminal season has no new reset action and zero counts differ from missing counts',()=>{
  const closed=renderToStaticMarkup(React.createElement(ui.CompletionActions,{data:{...base,status:'CLOSED',canFinalize:false,matchParticipantCount:0,expectedSnapshotCount:null}}));
  assert.ok(!closed.includes('<button'));assert.ok(closed.includes('Không thực hiện reset lần nữa'));
  assert.ok(closed.includes('>0</dd>'));assert.ok(closed.includes('Chưa xác định'));
});
test('all twenty projected players and technical fingerprint remain available',()=>{
  const p={...base,items:Array.from({length:20},(_,i)=>({...base.items[0],userId:100+i,finalPosition:i+1})),total:20};
  const html=renderToStaticMarkup(React.createElement(ui.PreviewProjection,{data:p}));
  assert.equal((html.match(/Người chơi #/g)||[]).length,20);assert.ok(html.includes('609'));assert.ok(html.includes('304'));assert.ok(html.includes(p.evidenceFingerprint));
});
