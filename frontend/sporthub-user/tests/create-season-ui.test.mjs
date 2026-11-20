import test,{before,after,beforeEach} from 'node:test';
import assert from 'node:assert/strict';
import {createRequire} from 'node:module';
import {createServer} from 'vite';
import {validateSeasonCreation} from '../src/services/season-create-form.js';
const require=createRequire(import.meta.url),React=require('react');
let server,Create,client,fixture;
const sports=[{id:1,name:'Football'},{id:2,name:'Tennis'}];
const valid={sportId:'1',seasonNumber:'2',name:'Mùa kiểm thử',startAt:'2027-01-01T09:30',endAt:'2027-01-02T09:30'};
before(async()=>{
  server=await createServer({server:{middlewareMode:true,hmr:false},appType:'custom',plugins:[{
    name:'create-season-state-unit',enforce:'pre',
    transform(code,id){if(id.replaceAll('\\','/').endsWith('/admin/pages/rank-seasons.jsx'))return code.replace("from 'react'","from 'create-unit-state'").replace("from '@/services/toast'","from 'create-unit-toast'");},
    resolveId(id){if(id.startsWith('create-unit-'))return '\0'+id;},
    load(id){if(id==='\0create-unit-state')return 'export const useState=v=>globalThis.__createUnit.state(v);export const useRef=v=>globalThis.__createUnit.ref(v);export const useEffect=()=>{};';if(id==='\0create-unit-toast')return 'export const showToast=()=>{};';}
  }]});
  ({CreateSeasonDialog:Create}=await server.ssrLoadModule('/src/admin/pages/rank-seasons.jsx'));
  ({default:client}=await server.ssrLoadModule('/src/config/axiosClient.js'));
});
after(async()=>{await server?.close();delete globalThis.__createUnit;});
beforeEach(()=>{
  fixture={values:[],refs:[],cursor:0,refCursor:0,requests:[],created:0,closed:0,errors:[]};
  fixture.state=v=>{const i=fixture.cursor++;if(!(i in fixture.values))fixture.values[i]=v;return [fixture.values[i],v=>fixture.values[i]=typeof v==='function'?v(fixture.values[i]):v];};
  fixture.ref=v=>fixture.refs[fixture.refCursor++]??=({current:v});globalThis.__createUnit=fixture;
  globalThis.localStorage={getItem:()=>null};
  client.defaults.adapter=async config=>{fixture.requests.push(config);return {data:{code:'Created'},status:201,headers:{},config};};
});
function flatten(el,all=[]){if(!React.isValidElement(el))return all;all.push(el);React.Children.forEach(el.props.children,e=>flatten(e,all));return all;}
function tree(list=sports){fixture.cursor=0;fixture.refCursor=0;return flatten(Create({open:true,sports:list,close:()=>fixture.closed++,onCreated:()=>fixture.created++,onError:e=>fixture.errors.push(e)}));}
test('create fields validate specific API sport, integer season and full local interval',()=>{
  assert.deepEqual(validateSeasonCreation(valid,sports),{});
  for(const sportId of ['', 'all','0','999'])assert.ok(validateSeasonCreation({...valid,sportId},sports).sportId);
  assert.ok(validateSeasonCreation(valid,[]).sportId);
  assert.ok(validateSeasonCreation({...valid,endAt:valid.startAt},sports).endAt);
  assert.ok(validateSeasonCreation({...valid,startAt:'2027-02-30T09:30'},sports).startAt);
  assert.ok(validateSeasonCreation({...valid,seasonNumber:'1.5'},sports).seasonNumber);
});
test('empty form submit stays disabled and has no all-sports creation option',()=>{
  const all=tree();assert.ok(all.find(e=>e.props.type==='submit').props.disabled);
  assert.ok(!all.some(e=>e.type==='option'&&e.props.children==='Tất cả môn'));
  const empty=tree([]);assert.ok(empty.find(e=>e.props.id==='create-sportId').props.disabled);
});
test('invalid submit exposes field-specific accessible errors without a request',async()=>{
  let all=tree();await all.find(e=>e.type==='form').props.onSubmit({preventDefault(){}});all=tree();
  assert.equal(fixture.requests.length,0);
  for(const key of ['seasonNumber','name','startAt','endAt']){const input=all.find(e=>e.props.id===`create-${key}`);assert.equal(input.props['aria-invalid'],true);assert.ok(input.props['aria-describedby'].includes(`create-${key}-error`));}
});
test('double-submit uses one request and preserves exact full UTC interval',async()=>{
  tree();fixture.values[0]={...valid};let release;
  client.defaults.adapter=config=>{fixture.requests.push(config);return new Promise(resolve=>{release=()=>resolve({data:{code:'Created'},status:201,headers:{},config});});};
  const submit=tree().find(e=>e.type==='form').props.onSubmit;
  const first=submit({preventDefault(){}});await submit({preventDefault(){}});
  await new Promise(resolve=>setImmediate(resolve));
  try {assert.equal(fixture.requests.length,1);assert.equal(tree().find(e=>e.props.type==='submit').props.disabled,true);}
  finally {release?.();await first;}
  const body=JSON.parse(fixture.requests[0].data);assert.equal(body.sportId,1);assert.equal(body.startAt,new Date(valid.startAt).toISOString());assert.equal(body.endAt,new Date(valid.endAt).toISOString());assert.equal(Date.parse(body.endAt)-Date.parse(body.startAt),86400000);assert.equal(fixture.created,1);assert.equal(fixture.closed,1);
});
test('server rejection retains form values and error instead of success',async()=>{
  tree();fixture.values[0]={...valid};
  client.defaults.adapter=async()=>{throw Object.assign(new Error('Conflict'),{response:{status:409,data:{code:'AlreadyChanged'}}});};
  await tree().find(e=>e.type==='form').props.onSubmit({preventDefault(){}});
  assert.equal(fixture.created,0);assert.equal(fixture.closed,0);assert.equal(fixture.errors.length,1);assert.deepEqual(fixture.values[0],valid);assert.ok(tree().some(e=>e.props.role==='alert'));
});
