import test,{before,after,beforeEach} from 'node:test';
import assert from 'node:assert/strict';
import {createServer} from 'vite';
import {createRequire} from 'node:module';
const require=createRequire(import.meta.url),React=require('react');
let server,Page,historyComponent,client,fixture;
before(async()=>{
  server=await createServer({server:{middlewareMode:true,hmr:false},appType:'custom',plugins:[{
    name:'profile-form-unit-adapter',enforce:'pre',
    transform(code,id){if(id.replaceAll('\\','/').endsWith('/user/pages/profile.jsx'))return code.replace("from 'react'","from 'profile-unit-state'").replace("from '@/services/toast'","from 'profile-unit-notices'");},
    resolveId(id){if(id.startsWith('profile-unit-'))return '\0'+id;},
    load(id){if(id==='\0profile-unit-state')return `export const useState=v=>globalThis.__profileUnit.useState(v); export const useEffect=f=>globalThis.__profileUnit.effects.push(f); export const useRef=v=>({current:v});`;
      if(id==='\0profile-unit-notices')return `export const showToast=(...a)=>globalThis.__profileUnit.notices.push(a); export const showErrorAlert=(...a)=>globalThis.__profileUnit.errors.push(a);`;}
  }]});
  ({default:Page}=await server.ssrLoadModule('/src/user/pages/profile.jsx'));
  ({default:historyComponent}=await server.ssrLoadModule('/src/user/components/profile-season-history.jsx'));
  ({default:client}=await server.ssrLoadModule('/src/config/axiosClient.js'));
});
after(async()=>{await server?.close();delete globalThis.__profileUnit;});
const profile={id:2,username:'user01',email:'user01@example.test',fullName:'Nguyễn Demo',phone:'0900000000',gender:'Nam',dateOfBirth:null,address:'Demo',city:'Hà Nội',avatarUrl:'',roles:['USER']};
beforeEach(()=>{
  fixture={states:[],cursor:0,effects:[],notices:[],errors:[],requests:[],events:[]};
  fixture.useState=initial=>{const i=fixture.cursor++;if(!(i in fixture.states))fixture.states[i]=typeof initial==='function'?initial():initial;return [fixture.states[i],v=>fixture.states[i]=typeof v==='function'?v(fixture.states[i]):v];};
  globalThis.__profileUnit=fixture;
  const storage=new Map();globalThis.localStorage={getItem:k=>storage.get(k)??null,setItem:(k,v)=>storage.set(k,v),removeItem:k=>storage.delete(k)};
  globalThis.window={dispatchEvent:e=>fixture.events.push(e)};
  client.defaults.adapter=async config=>{fixture.requests.push(config);return {data:config.method==='get'?profile:{...profile,...JSON.parse(config.data)},status:200,headers:{},config};};
});
function tree(){fixture.cursor=0;return Page();}
function flatten(el,all=[]){if(!React.isValidElement(el))return all;all.push(el);React.Children.forEach(el.props.children,e=>flatten(e,all));return all;}
async function loaded(){tree();fixture.effects[0]();await new Promise(resolve=>setImmediate(resolve));return tree();}
test('profile defaults to editable form without embedding the ranking history',async()=>{
  const all=flatten(await loaded());
  const history=all.findIndex(e=>e.type===historyComponent),heading=all.findIndex(e=>e.type==='h2'&&e.props.children==='Hồ sơ cá nhân');
  assert.equal(history,-1);assert.ok(heading>all.findIndex(e=>e.type==='h1'));
  assert.equal(all.filter(e=>e.type==='form').length,1);
  assert.ok(all.find(e=>e.props.id==='profile-name').props.required);
  assert.ok(all.find(e=>e.props.id==='profile-username').props.disabled);
});
test('saving edited name retains existing profile PUT contract without ranking mutation',async()=>{
  let all=flatten(await loaded());all.find(e=>e.props.id==='profile-name').props.onChange({target:{value:'Tên mới'}});
  all=flatten(tree());await all.find(e=>e.type==='form').props.onSubmit({preventDefault(){}});
  const write=fixture.requests.filter(r=>r.method!=='get');assert.equal(write.length,1);assert.equal(write[0].method,'put');assert.equal(write[0].url,'/users/me');
  const payload=JSON.parse(write[0].data);assert.equal(payload.fullName,'Tên mới');assert.equal(payload.phone,profile.phone);assert.equal(payload.city,profile.city);assert.equal(payload.dateOfBirth,null);
  assert.equal(fixture.errors.length,0);assert.equal(fixture.events.length,1);assert.equal(fixture.notices.at(-1)[1],'success');
});
test('avatar validation still rejects unsupported or oversized files without upload',async()=>{
  const all=flatten(await loaded()),file=all.find(e=>e.type==='input'&&e.props.type==='file');
  file.props.onChange({target:{files:[{type:'application/pdf',size:10}]}});
  file.props.onChange({target:{files:[{type:'image/png',size:6*1024*1024}]}});
  assert.equal(fixture.errors.length,2);assert.equal(fixture.requests.filter(r=>r.method!=='get').length,0);
  assert.equal(file.props.accept,'image/jpeg,image/png,image/webp');
});
test('profile API failure keeps error feedback instead of success notice',async()=>{
  const all=flatten(await loaded());client.defaults.adapter=async()=>{throw {response:{status:400,data:{message:'Invalid profile fixture'}}};};
  await all.find(e=>e.type==='form').props.onSubmit({preventDefault(){}});
  assert.equal(fixture.notices.length,0);assert.equal(fixture.errors.length,1);assert.equal(fixture.errors[0][1],'Invalid profile fixture');
});
