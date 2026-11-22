import test, { before, after, beforeEach } from 'node:test';
import assert from 'node:assert/strict';
import { fileURLToPath } from 'node:url';
import { createServer } from 'vite';

// Actual handlers, with the same deterministic hook adapter used by existing team component tests.
let server, pages, client, fixture;
function nodes(n,match) { if(!n||typeof n!=='object')return [];if(Array.isArray(n))return n.flatMap(x=>nodes(x,match));return [...(match(n)?[n]:[]),...nodes(n.props?.children,match)]; }
function text(n) { if(n==null||typeof n==='boolean')return '';if(typeof n!=='object')return String(n);if(Array.isArray(n))return n.map(text).join('');return text(n.props?.children); }
const button=(tree,label)=>nodes(tree,n=>typeof n.props?.onClick==='function' && text(n).trim()===label)[0];
function render(Component,props={}) { fixture.index=0;fixture.readIndex=0;return Component(props); }
const season={id:9,sportId:3,seasonNumber:1,name:'Mùa fixture',status:'ACTIVE',version:2,startAt:'2020-01-01T00:00:00Z',endAt:'2020-02-01T00:00:00Z'};
const detail=s=>({season:s,lifecycleAudits:{total:0,items:[]},voidAudit:null});
before(async()=>{
  server=await createServer({root:fileURLToPath(new URL('..',import.meta.url)),server:{middlewareMode:true,hmr:false},appType:'custom',plugins:[{
    name:'season-handler-adapter',enforce:'pre',
    transform(code,id) {if(!id.replaceAll('\\','/').endsWith('/admin/pages/rank-seasons.jsx'))return;return code.replace("from 'react'","from 'season-test-hooks'").replace("from '@/components/shared/season-ui'","from 'season-test-ui'").replace("from '@/services/toast'","from 'season-test-toast'");},
    resolveId(id){if(id.startsWith('season-test-'))return '\0'+id;},
    load(id) {
      if(id==='\0season-test-hooks')return `export const useState=x=>globalThis.__seasonTest.useState(x);export const useRef=x=>globalThis.__seasonTest.useRef(x);export const useEffect=()=>{};`;
      if(id==='\0season-test-toast')return `export const showToast=(...args)=>globalThis.__seasonTest.toasts.push(args);`;
      if(id==='\0season-test-ui')return `export const useSeasonRead=()=>globalThis.__seasonTest.reads[globalThis.__seasonTest.readIndex++];export const localDate=x=>x||'—';export const ReadState=()=>null,SeasonPager=()=>null,SeasonStatus=()=>null,SeasonSummary=()=>null;`;
    }
  }]});
  pages=await server.ssrLoadModule('/src/admin/pages/rank-seasons.jsx');({default:client}=await server.ssrLoadModule('/src/config/axiosClient.js'));
});
after(async()=>{await server?.close();delete globalThis.__seasonTest;});
beforeEach(()=>{
  fixture={index:0,readIndex:0,slots:[],calls:[],toasts:[],refreshes:0,postError:null,next:detail({...season,status:'CLOSING',version:3})};
  fixture.useState=initial=>{const i=fixture.index++;if(!(i in fixture.slots))fixture.slots[i]=typeof initial==='function'?initial():initial;return [fixture.slots[i],v=>{fixture.slots[i]=typeof v==='function'?v(fixture.slots[i]):v;}];};
  fixture.useRef=initial=>{const i=fixture.index++;return fixture.slots[i]??={current:initial};};
  fixture.reads=[{data:detail(season),loading:false,error:null,retry:()=>fixture.refreshes++},{data:[{id:3,name:'Cầu lông'}]}];
  globalThis.__seasonTest=fixture;globalThis.localStorage={getItem:()=>null,removeItem:()=>{}};
  client.defaults.adapter=async config=>{fixture.calls.push(config);if(config.method==='post' && fixture.postError)throw fixture.postError;return {status:config.url==='/rank-seasons'?201:200,statusText:'OK',headers:{},data:config.method==='post'?{code:config.url.endsWith('/void')?'Voided':config.url==='/rank-seasons'?'Created':'Transitioned'}:fixture.next,config};};
});
test('close opens explicit confirmation; duplicate submission makes one POST and awaits detail refresh',async()=>{
  let tree=render(pages.SeasonDetail,{id:9});button(tree,'Ngừng nhận trận xếp hạng mới').props.onClick();tree=render(pages.SeasonDetail,{id:9});
  assert.ok(text(tree).includes('Chưa tạo bản ghi kết quả cuối mùa hoặc giảm điểm Elo'));
  const submit=nodes(tree,n=>n.type==='form')[0].props.onSubmit;const e={preventDefault(){}};await Promise.all([submit(e),submit(e)]);
  assert.deepEqual(fixture.calls.map(c=>[c.method,c.url]),[['post','/rank-seasons/9/close'],['get','/rank-seasons/9']]);
  assert.equal(JSON.parse(fixture.calls[0].data).expectedVersion,2);assert.equal(fixture.toasts.length,1);
});
test('explicit detail refresh fetches latest version without a transition',async()=>{
  let tree=render(pages.SeasonDetail,{id:9});await button(tree,'Làm mới trạng thái mùa').props.onClick();
  tree=render(pages.SeasonDetail,{id:9});assert.deepEqual(fixture.calls.map(c=>[c.method,c.url]),[['get','/rank-seasons/9']]);
  assert.equal(button(tree,'Ngừng nhận trận xếp hạng mới'),undefined);assert.equal(fixture.toasts.length,0);
});
test('activate sends selected detail version; 409 closes confirmation, refreshes and opens readiness',async()=>{
  fixture.reads[0].data=detail({...season,status:'UPCOMING',startAt:'2020-01-01T00:00:00Z',endAt:'2099-01-01T00:00:00Z',version:1});
  fixture.postError={response:{status:409,data:{message:'Stale version'}}};
  let tree=render(pages.SeasonDetail,{id:9});button(tree,'Kích hoạt mùa').props.onClick();tree=render(pages.SeasonDetail,{id:9});await nodes(tree,n=>n.type==='form')[0].props.onSubmit({preventDefault(){}});
  tree=render(pages.SeasonDetail,{id:9});assert.equal(JSON.parse(fixture.calls[0].data).expectedVersion,1);assert.ok(text(tree).includes('Dữ liệu hoặc điều kiện đã thay đổi'));assert.equal(fixture.toasts.length,0);
  assert.ok(nodes(tree,n=>n.type?.name==='ReadinessPanel').length===1);assert.ok(fixture.calls.some(c=>c.method==='get'));
});
test('VOID requires on-demand eligible evidence and trimmed reason; refresh reveals audit',async()=>{
  fixture.reads[0].data=detail({...season,status:'CLOSING',version:3});
  let tree=render(pages.SeasonDetail,{id:9});assert.equal(button(tree,'Hủy mùa rỗng'),undefined);button(tree,'Kiểm tra điều kiện hủy mùa').props.onClick();tree=render(pages.SeasonDetail,{id:9});
  nodes(tree,n=>n.type?.name==='ReadinessPanel')[0].props.onData({version:3,emptyVoidReviewEligible:true});tree=render(pages.SeasonDetail,{id:9});button(tree,'Hủy mùa rỗng').props.onClick();tree=render(pages.SeasonDetail,{id:9});
  assert.ok(text(tree).includes('Không thể hoàn tác. Điểm Elo được giữ nguyên'));await nodes(tree,n=>n.type==='form')[0].props.onSubmit({preventDefault(){}});assert.equal(fixture.calls.length,0);
  nodes(tree,n=>n.props?.id==='void-reason')[0].props.onChange({target:{value:' Mùa rỗng đã đối soát '}});
  fixture.next={...detail({...season,status:'VOIDED',version:4}),voidAudit:{id:44,actorUserId:1,reason:'Mùa rỗng đã đối soát',policyId:'EMPTY_SEASON_VOID_V1'}};
  tree=render(pages.SeasonDetail,{id:9});await nodes(tree,n=>n.type==='form')[0].props.onSubmit({preventDefault(){}});assert.deepEqual(JSON.parse(fixture.calls[0].data),{reason:'Mùa rỗng đã đối soát'});
  tree=render(pages.SeasonDetail,{id:9});assert.ok(text(tree).includes('Lịch sử hủy mùa #44'));assert.equal(button(tree,'Hủy mùa rỗng'),undefined);
});
test('revoked grant 403 removes mutation controls and does not report success',async()=>{
  fixture.postError={response:{status:403}};let tree=render(pages.SeasonDetail,{id:9});button(tree,'Ngừng nhận trận xếp hạng mới').props.onClick();tree=render(pages.SeasonDetail,{id:9});await nodes(tree,n=>n.type==='form')[0].props.onSubmit({preventDefault(){}});
  tree=render(pages.SeasonDetail,{id:9});assert.equal(button(tree,'Ngừng nhận trận xếp hạng mới'),undefined);assert.equal(fixture.toasts.length,0);
});
test('create actual form handler validates and blocks double click during pending request',async()=>{
  const props={open:true,close:()=>{},sports:[{id:3,name:'Cầu lông'}],onCreated:()=>fixture.refreshes++,onError:()=>{}};
  let tree=render(pages.CreateSeasonDialog,props);
  nodes(tree,n=>n.props?.id==='create-sportId')[0].props.onChange({target:{value:'3'}});
  for(const [id,value] of Object.entries({name:'Mùa mới',seasonNumber:'2',startAt:'2027-01-01T09:00',endAt:'2027-02-01T09:00'})) {tree=render(pages.CreateSeasonDialog,props);nodes(tree,n=>n.props?.id===`create-${id}`)[0].props.onChange({target:{value}});}
  tree=render(pages.CreateSeasonDialog,props);const submit=nodes(tree,n=>n.type==='form')[0].props.onSubmit;await Promise.all([submit({preventDefault(){}}),submit({preventDefault(){}})]);
  assert.equal(fixture.calls.length,1);assert.equal(fixture.refreshes,1);assert.ok(JSON.parse(fixture.calls[0].data).startAt.endsWith('Z'));
});
