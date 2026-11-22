import test,{before,after,beforeEach} from 'node:test';
import assert from 'node:assert/strict';
import {createServer} from 'vite';
let server,useSeasonRead,fixture;
before(async()=>{
  server=await createServer({server:{middlewareMode:true,hmr:false},appType:'custom',plugins:[{
    name:'season-read-unit-state',enforce:'pre',
    transform(code,id){if(id.replaceAll('\\','/').endsWith('/components/shared/season-ui.jsx'))return code.replace("from 'react'","from 'profile-read-state'");},
    resolveId(id){if(id==='profile-read-state')return '\0profile-read-state';},
    load(id){if(id==='\0profile-read-state')return `export const useState=v=>globalThis.__profileRead.useState(v);export const useEffect=(f,d)=>globalThis.__profileRead.useEffect(f,d);`;}
  }]});
  ({useSeasonRead}=await server.ssrLoadModule('/src/components/shared/season-ui.jsx'));
});
after(async()=>{fixture?.cleanup?.();await server?.close();delete globalThis.__profileRead;});
beforeEach(()=>{
  fixture?.cleanup?.();fixture={states:[],cursor:0,deps:null};
  fixture.useState=initial=>{const i=fixture.cursor++;if(!(i in fixture.states))fixture.states[i]=initial;return [fixture.states[i],v=>fixture.states[i]=typeof v==='function'?v(fixture.states[i]):v];};
  fixture.useEffect=(f,deps)=>{if(!fixture.deps||deps.some((v,i)=>!Object.is(v,fixture.deps[i]))){fixture.pending=()=>{fixture.cleanup?.();fixture.cleanup=f();};fixture.deps=deps;}};
  globalThis.__profileRead=fixture;
});
const deferred=()=>{let resolve;return {promise:new Promise(r=>resolve=r),resolve:value=>resolve(value)};};
const settle=()=>new Promise(r=>setImmediate(r));
function read(scope,request){fixture.cursor=0;return useSeasonRead(()=>request.promise,scope);}
for(const [name,oldScope,newScope] of [['sport',[1,1],[2,1]],['season',[1,1],[1,2]]])test(`rapid ${name} change hides old data and ignores late response`,async()=>{
  const old=deferred(),next=deferred();read(oldScope,old);fixture.pending();await settle();
  const changed=read(newScope,next);assert.equal(changed.data,null);assert.equal(changed.loading,true);
  fixture.pending();await settle();next.resolve({seasonId:2,elo:47});await settle();
  old.resolve({seasonId:1,elo:999});await settle();
  const final=read(newScope,next);assert.deepEqual(final.data,{seasonId:2,elo:47});assert.equal(final.loading,false);
});
