import test, {before, after, beforeEach} from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {createServer} from 'vite';
import {JSDOM} from 'jsdom';

let server, api, client, storage, requests, fetches;
let importDom;
const previousGlobals = new Map();
before(async()=>{
  // The merged venue page imports Leaflet through FormModal. Supply a local DOM
  // for its browser-only module initialization; JSDOM does not load map tiles.
  importDom=new JSDOM('<!doctype html><html><body></body></html>');
  for(const [key,value] of Object.entries({window:importDom.window,document:importDom.window.document,navigator:importDom.window.navigator})){
    previousGlobals.set(key,Object.getOwnPropertyDescriptor(globalThis,key));
    Object.defineProperty(globalThis,key,{value,configurable:true,writable:true});
  }
  server=await createServer({server:{middlewareMode:true,hmr:false},appType:'custom'});
  api=await server.ssrLoadModule('/src/services/venueService.js');
  ({default:client}=await server.ssrLoadModule('/src/config/axiosClient.js'));
  await server.ssrLoadModule('/src/admin/pages/venue-detail.jsx');
});
after(async()=>{
  await server?.close();importDom?.window.close();
  for(const [key,descriptor] of previousGlobals){if(descriptor)Object.defineProperty(globalThis,key,descriptor);else delete globalThis[key];}
  delete globalThis.localStorage;delete globalThis.fetch;
});
beforeEach(()=>{
  storage=new Map([['accessToken','synthetic-current-session'],['user','synthetic-current-user']]);
  globalThis.localStorage={getItem:k=>storage.get(k)??null,setItem:(k,v)=>storage.set(k,v),removeItem:k=>storage.delete(k)};
  globalThis.window={location:{pathname:'/admin/venues/7',href:'/admin/venues/7'}};
  requests=[];fetches=[];
  globalThis.fetch=async (...args)=>{fetches.push(args);throw Error('Unexpected fetch; offline test only');};
  client.defaults.adapter=async config=>{requests.push(config);return {status:204,data:null,headers:{},config};};
});
const payload={name:'Synthetic venue',description:'Synthetic metadata',isActive:true};
function fail(status){client.defaults.adapter=async config=>{
  requests.push(config);const error=new Error('Synthetic rejected response');error.config=config;
  if(status)error.response={status,data:{},headers:{},config};throw error;
};}
function snapshot(){return [...storage.entries()];}

test('venue source contains no authentication fallback or automatic persistence entry point',()=>{
  const source=readFileSync(new URL('../src/services/venueService.js',import.meta.url),'utf8');
  for(const pattern of [/\/auth\/login/,/usernameOrEmail\s*:/,/password\s*:/i,/localStorage\.setItem\s*\(\s*['"](?:accessToken|user)['"]/,/autoSyncLocalFacilitiesToBackend/,/setTimeout\s*\(/,/fetch\s*\(/]){
    assert.equal(pattern.test(source),false,'Forbidden venue authentication/background-write pattern');
  }
  const page=readFileSync(new URL('../src/admin/pages/venue-detail.jsx',import.meta.url),'utf8');
  const load=page.slice(page.indexOf('const reloadData ='),page.indexOf('const handleUpdateVenueSubmit ='));
  assert.equal(/persistFacilitiesToBackend\s*\(|updateVenueSafe\s*\(|updateVenue\s*\(/.test(load),false,'Page initialization must not mutate venue');
});
test('authorized explicit venue update retains one PUT, exact payload and current session',async()=>{
  const before=snapshot();assert.equal(await api.updateVenueSafe(7,payload),true);
  assert.equal(requests.length,1);assert.equal(requests[0].url,'/owner/venues/7');assert.equal(requests[0].method,'put');
  assert.deepEqual(JSON.parse(requests[0].data),payload);assert.equal(requests[0].headers.Authorization,'Bearer synthetic-current-session');
  assert.deepEqual(snapshot(),before);assert.equal(fetches.length,0);
});
test('401 follows existing logout/login flow and never switches principal or reauthenticates',async()=>{
  fail(401);await assert.rejects(api.updateVenueSafe(7,payload));
  assert.equal(requests.length,1);assert.equal(fetches.length,0);
  assert.equal(storage.has('accessToken'),false);assert.equal(storage.has('user'),false);
  assert.equal(window.location.href,'/login');
});
test('403 rejects without login, retry, redirect or session changes',async()=>{
  fail(403);const before=snapshot();await assert.rejects(api.updateVenueSafe(7,payload));
  assert.equal(requests.length,1);assert.equal(fetches.length,0);assert.deepEqual(snapshot(),before);
  assert.equal(window.location.href,'/admin/venues/7');assert.equal(api.apiError({response:{status:403}}).includes('quyền'),true);
});
for(const status of [400,404,409,500,undefined])test(`venue failure ${status??'network'} never escalates or replays writes`,async()=>{
  fail(status);const before=snapshot();await assert.rejects(api.updateVenueSafe(7,payload));
  assert.equal(requests.length,1);assert.equal(fetches.length,0);assert.deepEqual(snapshot(),before);
});
test('anonymous request carries no bearer and is rejected through the same 401 flow',async()=>{
  storage.clear();fail(401);await assert.rejects(api.updateVenueSafe(7,payload));
  assert.equal(requests.length,1);assert.equal(requests[0].headers.Authorization,undefined);
  assert.equal(fetches.length,0);assert.equal(storage.size,0);assert.equal(window.location.href,'/login');
});
test('duplicate in-flight command shares one mutation and does not queue a second write',async()=>{
  let release;client.defaults.adapter=async config=>{requests.push(config);await new Promise(r=>{release=r;});return {status:204,data:null,headers:{},config};};
  const first=api.updateVenueSafe(7,payload),second=api.updateVenueSafe(7,{...payload});assert.equal(first,second);
  await new Promise(resolve=>setImmediate(resolve));assert.equal(requests.length,1);
  await assert.rejects(api.updateVenueSafe(7,{...payload,name:'Different intent'}));
  storage.set('accessToken','synthetic-other-session');await assert.rejects(api.updateVenueSafe(7,payload));
  assert.equal(requests.length,1);release();await first;
  assert.equal(storage.get('accessToken'),'synthetic-other-session');assert.equal(fetches.length,0);
});
test('failure releases the lock; a later explicit retry uses only the current user',async()=>{
  fail(403);await assert.rejects(api.updateVenueSafe(7,payload));
  client.defaults.adapter=async config=>{requests.push(config);return {status:204,data:null,headers:{},config};};
  assert.equal(await api.updateVenueSafe(7,payload),true);assert.equal(requests.length,2);
  assert.equal(requests.every(r=>r.url==='/owner/venues/7'&&r.headers.Authorization==='Bearer synthetic-current-session'),true);
});
