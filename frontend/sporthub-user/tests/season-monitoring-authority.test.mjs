import test,{before,after} from 'node:test';
import assert from 'node:assert/strict';
import {createServer} from 'vite';
import {createRequire} from 'node:module';
const require=createRequire(import.meta.url),React=require('react'),{renderToStaticMarkup}=require('react-dom/server'),{MemoryRouter}=require('react-router-dom');
let server,ui;
before(async()=>{server=await createServer({server:{middlewareMode:true,hmr:false},appType:'custom'});ui=await server.ssrLoadModule('/src/admin/components/season-monitoring.jsx');});
after(async()=>{await server?.close();});
const render=component=>renderToStaticMarkup(React.createElement(MemoryRouter,null,component));
for(const enabled of [true,false,undefined])test(`monitoring availability ${enabled} never claims a per-season lock or E2E mode`,()=>{
  const html=render(React.createElement(ui.RuntimeNotice,{enabled}));
  assert.ok(html.includes('Trang chi tiết'));assert.ok(html.includes('điều kiện chốt mùa'));
  assert.ok(html.includes('không xác nhận quyền hoàn tất'));assert.ok(!html.includes('E2E'));assert.ok(!html.includes('chưa khả dụng'));
});
test('mode is rendered only when actually supplied by backend',()=>{
  const html=render(React.createElement(ui.RuntimeNotice,{mode:'ControlledManualSandbox'}));
  assert.ok(html.includes('ControlledManualSandbox'));assert.ok(html.includes('Sandbox thủ công có kiểm soát'));
});
test('unknown runtime mode is preserved as text and never mapped to authorization',()=>{
  const html=render(React.createElement(ui.RuntimeNotice,{mode:'toString'}));
  assert.ok(html.includes('(toString)'));assert.ok(!html.includes('E2E'));
});
test('readiness no longer hardcodes finalize permission as disabled',()=>{
  const html=render(React.createElement(ui.ReadinessView,{data:{seasonId:1,status:'ACTIVE',dataReadiness:'EVIDENCE_CONSISTENT',candidateGateEligible:false,controlledFinalizeEnabled:true,ranks:{items:[]},matches:{items:[]},findings:[]},sports:[]}));
  assert.ok(html.includes('Xem tại trang chi tiết mùa'));assert.ok(!html.includes('Quyền thực hiện chốt mùa trên hệ thống'));
  assert.ok(!html.includes('Chốt mùa có kiểm soát trong E2E'));
});
test('scheduler reports automatic finalization separately from manual capability',()=>{
  const html=render(React.createElement(ui.SchedulerView,{data:{enabled:false,controlledFinalizeEnabled:true,pollIntervalSeconds:60,batchSize:20,lastTick:null}}));
  assert.ok(html.includes('Lịch tự động đang tắt'));assert.ok(html.includes('Tự động chốt mùa đang tắt'));
  assert.ok(!html.includes('Chốt mùa có kiểm soát trong E2E'));assert.ok(!html.includes('Runtime chỉ cho phép các mùa E2E'));
  const active=render(React.createElement(ui.SchedulerView,{data:{enabled:true,automaticFinalizeEnabled:true,runtimeMode:'Production'}}));
  assert.ok(active.includes('tất cả các môn'));assert.ok(active.includes('áp dụng reset Elo'));
});
