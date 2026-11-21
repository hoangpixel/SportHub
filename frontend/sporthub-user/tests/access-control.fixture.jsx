// Offline fixture only. All API operations below terminate in this in-memory adapter.
import React from 'react';
import {createRoot} from 'react-dom/client';
import {MemoryRouter} from 'react-router-dom';
import PermissionsPage from '@/admin/pages/permissions';
import UsersPage from '@/admin/pages/users';
import client from '@/config/axiosClient';
import '@/index.css';
if(import.meta.env.MODE!=='development')throw new Error('Offline fixture only');
const state=window.accessFixture={requests:[],forbid:false,roles:[{id:1,name:'ADMIN',permissions:['VIEW_ROLES','VIEW_PERMISSIONS','MANAGE_ROLE_PERMISSIONS']},{id:2,name:'MANUAL_SEASON_MANAGER',permissions:['MANAGE_RANK_SEASONS','EXPORT_REPORT']},{id:3,name:'USER',permissions:[]}],user:{id:902,username:'target-fixture',fullName:'Tài khoản thử',email:'fixture@example.test',status:'ACTIVE',roles:['USER','MANUAL_SEASON_MANAGER']}};
const claims={sub:'901',role:'ADMIN',permission:['VIEW_ROLES','VIEW_PERMISSIONS','MANAGE_ROLE_PERMISSIONS','VIEW_USERS','UPDATE_USER_ROLES'],exp:Date.now()/1000+3600};
localStorage.setItem('accessToken',`e30.${btoa(JSON.stringify(claims))}.offline`);
client.defaults.adapter=async config=>{
  const body=config.data?JSON.parse(config.data):null;state.requests.push({method:config.method,url:config.url,body});let data;
  if(config.url==='/admin/roles'&&config.method==='get')data=structuredClone(state.roles);
  else if(config.url==='/admin/permissions')data=['VIEW_ROLES','VIEW_PERMISSIONS','MANAGE_ROLE_PERMISSIONS','MANAGE_RANK_SEASONS','FINALIZE_RANK_SEASONS','EXPORT_REPORT'].map((name,id)=>({id,name,description:`Mô tả ${name}`}));
  else if(/^\/admin\/roles\/\d+$/.test(config.url))data=structuredClone(state.roles.find(r=>r.id===Number(config.url.split('/').at(-1))));
  else if(config.url.endsWith('/permissions')&&config.method==='put'){
    if(state.forbid)throw Object.assign(new Error('Forbidden fixture'),{response:{status:403,data:{message:'Quyền đã bị thu hồi trong fixture.'}}});
    const role=state.roles.find(r=>r.id===Number(config.url.split('/')[3]));role.permissions=body.permissions;data=structuredClone(role);
  }else if(config.url==='/admin/users')data={items:[{...state.user,roles:['USER']}],page:1,size:10,totalItems:1,totalPages:1};
  else if(config.url==='/admin/users/902'&&config.method==='get')data=structuredClone(state.user);
  else if(config.url==='/admin/users/902/roles'&&config.method==='put'){state.user.roles=body.roles;data=structuredClone(state.user);}
  else throw new Error('Unexpected offline request: '+config.url);
  return {data,status:200,headers:{},config};
};
createRoot(document.getElementById('root')).render(<MemoryRouter><main className="mx-auto max-w-6xl p-4"><p className="mb-5 text-xs">OFFLINE FIXTURE — không API/database thật</p>{new URLSearchParams(location.search).has('users')?<UsersPage/>:<PermissionsPage/>}</main></MemoryRouter>);
