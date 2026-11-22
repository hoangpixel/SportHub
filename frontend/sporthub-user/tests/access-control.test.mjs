import test,{before,after} from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {createRequire} from 'node:module';
import {createServer} from 'vite';
import {permissionGroups,sameAssignments,sensitivePermission,saveRolePermissions} from '../src/services/access-control-ui.js';
const require=createRequire(import.meta.url),React=require('react'),{renderToStaticMarkup}=require('react-dom/server');
let server,ui,api,client;
before(async()=>{server=await createServer({server:{middlewareMode:true,hmr:false},appType:'custom'});ui=await server.ssrLoadModule('/src/admin/pages/permissions.jsx');api=await server.ssrLoadModule('/src/services/accessControlService.js');({default:client}=await server.ssrLoadModule('/src/config/axiosClient.js'));});
after(async()=>{await server?.close();});
test('every source permission and future API permission appears once including season grants',()=>{
  const source=readFileSync('../../backend/SportHub.API/SportHub.API/Helpers/Permissions.cs','utf8');
  const names=[...source.matchAll(/public const string \w+ = "([A-Z_]+)"/g)].map(m=>m[1]);assert.equal(names.length,43);
  const permissions=[...names,'EXPORT_REPORT'].map((name,id)=>({id,name,description:`Mô tả ${name}`}));
  const groups=permissionGroups(permissions);assert.equal(groups.flatMap(g=>g.items).length,44);assert.equal(new Set(groups.flatMap(g=>g.items.map(p=>p.name))).size,44);
  assert.ok(groups.find(g=>g.label==='Mùa xếp hạng').items.some(p=>p.name==='FINALIZE_RANK_SEASONS'));assert.ok(groups.find(g=>g.label==='Khác'));
  const html=renderToStaticMarkup(React.createElement(ui.PermissionList,{groups,selected:['MANAGE_RANK_SEASONS'],onToggle(){}}));
  for(const name of [...names,'EXPORT_REPORT'])assert.ok(html.includes(name),name);assert.equal((html.match(/type="checkbox"/g)||[]).length,44);assert.equal((html.match(/checked=""/g)||[]).length,1);
});
test('search and module filtering preserve full role replacement payload and unknown assignments',async()=>{
  const base=['VIEW_ROLES','EXPORT_REPORT'],desired=[...base,'FINALIZE_RANK_SEASONS'];
  assert.equal(permissionGroups(desired.map(name=>({name})),'FINALIZE').flatMap(g=>g.items).length,1);
  assert.equal(permissionGroups(desired.map(name=>({name})),'','Mùa xếp hạng').flatMap(g=>g.items).length,1);
  let put;await saveRolePermissions({getRoleById:async()=>({data:{permissions:base}}),updateRolePermissions:async(id,names,expected)=>{put={id,names,expected};return {data:{permissions:names}};}},9,base,desired);
  assert.deepEqual(put,{id:9,names:desired,expected:base});assert.ok(sensitivePermission('FINALIZE_RANK_SEASONS'));assert.ok(sensitivePermission('UPDATE_USER_ROLES'));
});
test('changed baseline aborts without a PUT; already-applied request is reconciled read-only',async()=>{
  let writes=0;const api={getRoleById:async()=>({data:{permissions:['NEW_GRANT']}}),updateRolePermissions:async()=>{writes++;}};
  await assert.rejects(saveRolePermissions(api,1,['OLD_GRANT'],['FINALIZE_RANK_SEASONS']),e=>e.code==='ROLE_CHANGED');assert.equal(writes,0);
  await saveRolePermissions(api,1,['OLD_GRANT'],['NEW_GRANT']);assert.equal(writes,0);assert.ok(sameAssignments(['B','A','A'],['A','B']));
});
test('private endpoints keep existing GET and full replacement PUT DTO',async()=>{
  globalThis.localStorage={getItem:()=>null};const calls=[];client.defaults.adapter=async config=>{calls.push(config);return {data:{},status:200,headers:{},config};};
  await api.getPermissions();await api.getRoles();await api.getRoleById(5);await api.updateRolePermissions(5,['VIEW_ROLES','FINALIZE_RANK_SEASONS']);
  assert.deepEqual(calls.map(c=>[c.method,c.url]),[['get','/admin/permissions'],['get','/admin/roles'],['get','/admin/roles/5'],['put','/admin/roles/5/permissions']]);assert.deepEqual(JSON.parse(calls[3].data),{permissions:['VIEW_ROLES','FINALIZE_RANK_SEASONS']});
});
test('permission loading and empty filtered results have accessible states',()=>{
  globalThis.localStorage={getItem:()=>null};assert.ok(renderToStaticMarkup(React.createElement(ui.default)).includes('role="status"'));
  assert.ok(renderToStaticMarkup(React.createElement(ui.PermissionList,{groups:[],selected:[],onToggle(){}})).includes('Không có quyền phù hợp'));
});
