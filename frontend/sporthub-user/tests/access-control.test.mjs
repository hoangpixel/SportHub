import test,{before,after} from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {createRequire} from 'node:module';
import {createServer} from 'vite';
import {permissionGroups,sameAssignments,sensitivePermission,saveRolePermissions} from '../src/services/access-control-ui.js';
import {offlineHarnessStats} from './helpers/render-component.mjs';
const require=createRequire(import.meta.url),React=require('react'),{renderToStaticMarkup}=require('react-dom/server');
let server,ui,api,client;
before(async()=>{server=await createServer({optimizeDeps:{noDiscovery:true,include:[]},server:{middlewareMode:true,hmr:false},ssr:{external:['lucide-react']},appType:'custom'});ui=await server.ssrLoadModule('/src/admin/pages/permissions.jsx');api=await server.ssrLoadModule('/src/services/accessControlService.js');({default:client}=await server.ssrLoadModule('/src/config/axiosClient.js'));});
after(async()=>{await server?.close();});
test('every source permission and future API permission appears once including season grants',()=>{
  const source=readFileSync('../../backend/SportHub.API/SportHub.API/Helpers/Permissions.cs','utf8');
  // The baseline 43 codes plus Open Play, tournament deletion and Policy B GENERAL capabilities.
  const existing=[
    'VIEW_ADMIN_DASHBOARD','VIEW_OWNER_DASHBOARD','VIEW_USERS','CREATE_USER','UPDATE_USER','DELETE_USER','UPDATE_USER_STATUS','UPDATE_USER_ROLES',
    'VIEW_ROLES','VIEW_PERMISSIONS','MANAGE_ROLE_PERMISSIONS','VIEW_SPORTS','CREATE_SPORT','UPDATE_SPORT','DELETE_SPORT',
    'VIEW_VENUES','CREATE_VENUE','UPDATE_OWN_VENUE','VIEW_COURTS','MANAGE_OWN_COURTS','OPERATE_COURTS',
    'CREATE_BOOKING','VIEW_OWN_BOOKINGS','VIEW_OWNER_BOOKINGS','MANAGE_BOOKINGS','VIEW_PAYMENTS','REFUND_PAYMENT',
    'VIEW_VOUCHERS','MANAGE_VOUCHERS','CREATE_REVIEW','MODERATE_REVIEWS','VIEW_TEAMS','CREATE_TEAM','MANAGE_TEAMS',
    'VIEW_TOURNAMENTS','REGISTER_TOURNAMENT','MANAGE_TOURNAMENTS','VIEW_MATCHES','MANAGE_MATCHES','MANAGE_RANK_SEASONS','FINALIZE_RANK_SEASONS',
    'VIEW_SUPPORT','MANAGE_SUPPORT','MANAGE_OPEN_PLAY_PARTICIPANTS',
  ];
  assert.equal(existing.length,44);
  const expected=[...existing,'DELETE_TOURNAMENTS','VIEW_GENERAL_SUPPORT','MANAGE_GENERAL_SUPPORT'].sort();
  const constants=[...source.matchAll(/public const string (\w+) = "([A-Z_]+)"/g)];
  const names=constants.map(m=>m[2]),byMember=new Map(constants.map(m=>[m[1],m[2]]));
  assert.equal(new Set(names).size,names.length);assert.deepEqual([...names].sort(),expected);
  const all=source.match(/public static readonly string\[\] All\s*=\s*\{([\s\S]*?)\}/)[1].replace(/\/\/[^\r\n]*/g,'');
  assert.deepEqual((all.match(/\w+/g)||[]).map(member=>byMember.get(member)).sort(),expected);
  const catalog=readFileSync('../../backend/SportHub.API/SportHub.API/Helpers/PermissionCatalog.cs','utf8');
  assert.deepEqual([...catalog.matchAll(/\[Permissions\.(\w+)\]\s*=/g)].map(m=>byMember.get(m[1])).sort(),expected);
  const permissions=[...names,'EXPORT_REPORT'].map((name,id)=>({id,name,description:`Mô tả ${name}`}));
  const groups=permissionGroups(permissions),rendered=groups.flatMap(g=>g.items.map(p=>p.name));
  assert.equal(rendered.length,expected.length+1);assert.equal(new Set(rendered).size,expected.length+1);
  assert.deepEqual([...rendered].sort(),[...expected,'EXPORT_REPORT'].sort());
  assert.ok(groups.find(g=>g.label==='Mùa xếp hạng').items.some(p=>p.name==='FINALIZE_RANK_SEASONS'));assert.ok(groups.find(g=>g.label==='Khác'));
  const html=renderToStaticMarkup(React.createElement(ui.PermissionList,{groups,selected:['MANAGE_RANK_SEASONS'],onToggle(){}}));
  for(const name of [...names,'EXPORT_REPORT'])assert.ok(html.includes(name),name);assert.equal((html.match(/type="checkbox"/g)||[]).length,permissions.length);assert.equal((html.match(/checked=""/g)||[]).length,1);
});

test('offline Vite transforms modules without HTTP or WebSocket listeners',()=>{
  assert.equal(server.httpServer,null);assert.equal(server.config.server.middlewareMode,true);
  assert.equal(server.config.server.ws,false);assert.equal(server.config.server.hmr,false);assert.equal(server.config.envDir,false);
  assert.ok(offlineHarnessStats().viteInstances>=1);
  assert.equal(offlineHarnessStats().listenerAttempts,0);assert.equal(offlineHarnessStats().connectionAttempts,0);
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
