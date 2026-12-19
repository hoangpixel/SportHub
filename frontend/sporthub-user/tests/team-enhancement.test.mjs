import test, { before, after, beforeEach } from 'node:test';
import assert from 'node:assert/strict';
import { fileURLToPath } from 'node:url';
import { createServer } from 'vite';

// Execute the actual components and handlers with a deterministic hook/router adapter.
// HTTP uses the shared axios instance; this does not claim browser E2E coverage.
let server, Workspace, Invitations, Confirm, Picker, client, actions, service, fixture;
const storage = new Map();
const tick = () => new Promise(resolve => setImmediate(resolve));
const ownerTeam = { id:17, name:'Saigon Smash', sportId:3, sportName:'Cầu lông', ownerUserId:1, ownerName:'Owner', status:'ACTIVE', currentUserRole:'OWNER', canManage:true,
  memberCount:2, members:[{userId:1,fullName:'Owner',teamRole:'OWNER',status:'ACTIVE',joinedAt:'2026-11-10T00:00:00'}, {userId:2,fullName:'Member',teamRole:'MEMBER',status:'ACTIVE',joinedAt:'2026-11-10T00:00:00'}] };
function nodes(node, match) {
  if (!node || typeof node !== 'object') return [];
  if (Array.isArray(node)) return node.flatMap(n=>nodes(n,match));
  return [...(match(node)?[node]:[]),...nodes(node.props?.children,match)];
}
function text(node) {
  if(node==null || typeof node==='boolean')return '';
  if(typeof node==='string' || typeof node==='number')return String(node);
  if(Array.isArray(node))return node.map(text).join('');
  return text(node.props?.children);
}
const button = (tree,label) => nodes(tree,n=>typeof n.props?.onClick==='function' && text(n).trim()===label)[0];
function render(Component,props={}) { fixture.index=0;fixture.effects=[];return Component(props); }
async function mount(Component,props={}) {
  render(Component,props);const effects=fixture.effects.slice();fixture.cleanups=effects.map(e=>e()).filter(f=>typeof f==='function');await tick();return render(Component,props);
}
before(async()=>{
  server=await createServer({root:fileURLToPath(new URL('..',import.meta.url)),server:{middlewareMode:true,hmr:false},appType:'custom',plugins:[{
    name:'team-component-hook-adapter',enforce:'pre',
    transform(code,id) {
      const path=id.replaceAll('\\','/').split('?')[0];
      if(!path.includes('/components/teams/'))return;
      return code.replace("from 'react'","from 'team-test-hooks'").replace("from 'react-router-dom'","from 'team-test-router'").replace("from '@/services/toast'","from 'team-test-toast'");
    },
    resolveId(id){if(id.startsWith('team-test-'))return '\0'+id;},
    load(id){
      if(id==='\0team-test-hooks')return `
        export const useState=initial=>globalThis.__teamTest.useState(initial);
        export const useRef=initial=>globalThis.__teamTest.useRef(initial);
        export const useEffect=callback=>globalThis.__teamTest.effects.push(callback);
      `;
      if(id==='\0team-test-router')return 'export const useSearchParams=()=>[new URLSearchParams(globalThis.__teamTest.search),p=>{globalThis.__teamTest.search=new URLSearchParams(p).toString()}];';
      if(id==='\0team-test-toast')return 'export const showToast=(...args)=>globalThis.__teamTest.notifications.push(args);';
    }
  }]});
  ({default:Workspace}=await server.ssrLoadModule('/src/components/teams/TeamWorkspace.jsx'));
  ({default:Invitations}=await server.ssrLoadModule('/src/components/teams/TeamInvitations.jsx'));
  ({default:Confirm}=await server.ssrLoadModule('/src/components/teams/TeamMembershipConfirm.jsx'));
  ({default:Picker}=await server.ssrLoadModule('/src/components/teams/TeamLogoPicker.jsx'));
  ({default:client}=await server.ssrLoadModule('/src/config/axiosClient.js'));
  actions=await server.ssrLoadModule('/src/services/teamActions.js');
  ({default:service}=await server.ssrLoadModule('/src/services/teamService.js'));
});
after(async()=>{await server?.close();delete globalThis.__teamTest;delete globalThis.window;});
beforeEach(()=>{
  fixture={index:0,slots:[],effects:[],cleanups:[],search:'team=17',calls:[],notifications:[],team:structuredClone(ownerTeam),invites:[{id:8,teamId:17,teamName:'Saigon Smash',sportName:'Cầu lông',inviterName:'Owner',inviteeName:'Member',createdAt:'2026-11-10T00:00:00',canAccept:true}]};
  fixture.useState=initial=>{const i=fixture.index++;if(!(i in fixture.slots))fixture.slots[i]=typeof initial==='function'?initial():initial;return [fixture.slots[i],value=>{fixture.slots[i]=typeof value==='function'?value(fixture.slots[i]):value}];};
  fixture.useRef=initial=>{const i=fixture.index++;return fixture.slots[i]??=( {current:initial} );};
  globalThis.__teamTest=fixture;
  fixture.events=[]; globalThis.window={dispatchEvent:event=>{fixture.events.push(event.type);return true;}};
  storage.clear();storage.set('accessToken',`e30.${Buffer.from(JSON.stringify({exp:Date.now()/1000+3600,nameid:'2',permission:['VIEW_TEAMS','CREATE_TEAM']})).toString('base64url')}.signature`);
  globalThis.localStorage={getItem:k=>storage.get(k)??null,removeItem:k=>storage.delete(k)};
  client.defaults.adapter=async config=>{
    fixture.calls.push(config);
    let data={};
    if(config.url==='/sports')data=[{id:3,name:'Cầu lông',status:'ACTIVE'}];
    else if(config.url==='/teams/17')data=fixture.team;
    else if(config.url.includes('invitations') && config.method==='get')data={items:fixture.invites,totalItems:fixture.invites.length,totalPages:1};
    else if(config.url==='/teams/my')data={items:[fixture.team],totalItems:1,totalPages:1};
    else if(config.url==='/teams' && config.method==='get')data={items:[fixture.team],totalItems:1,totalPages:1};
    else if(config.url==='/teams' && config.method==='post')data={...fixture.team,id:42};
    return {status:200,statusText:'OK',data,headers:{},config};
  };
});
test('member sees role/leave; owner-only controls stay hidden',async()=>{
  fixture.team={...fixture.team,currentUserRole:'MEMBER',canManage:false};const tree=await mount(Workspace);
  assert.ok(text(tree).includes('Thành viên (MEMBER)'));assert.ok(button(tree,'Rời đội'));
  assert.ok(!button(tree,'Gửi lời mời'));assert.ok(!button(tree,'Vô hiệu hóa đội'));assert.ok(!button(tree,'Loại thành viên'));
});
test('leave opens confirmation; cancel makes no DELETE request',async()=>{
  fixture.team={...fixture.team,currentUserRole:'MEMBER',canManage:false};let tree=await mount(Workspace);
  button(tree,'Rời đội').props.onClick();tree=render(Workspace);
  const dialog=nodes(tree,n=>n.type===Confirm)[0];assert.equal(dialog.props.action.kind,'leave');assert.equal(fixture.calls.filter(c=>c.method==='delete').length,0);
  const content=Confirm(dialog.props);assert.ok(text(content).includes('Bạn có chắc chắn muốn rời đội Saigon Smash không?'));
  button(content,'Hủy').props.onClick();assert.equal(nodes(render(Workspace),n=>n.type===Confirm)[0].props.action,null);
  assert.equal(fixture.calls.filter(c=>c.method==='delete').length,0);
});
test('confirm leave calls the API once then returns to refreshed my-teams list',async()=>{
  fixture.team={...fixture.team,currentUserRole:'MEMBER',canManage:false};let tree=await mount(Workspace);
  button(tree,'Rời đội').props.onClick();tree=render(Workspace);const dialog=nodes(tree,n=>n.type===Confirm)[0];
  button(Confirm(dialog.props),'Xác nhận rời đội').props.onClick();await tick();
  assert.equal(fixture.calls.filter(c=>c.method==='delete' && c.url==='/teams/17/members/2').length,1);assert.equal(fixture.search,'');
});
test('owner never sees leave; removal requires explicit confirmation',async()=>{
  let tree=await mount(Workspace);assert.ok(!button(tree,'Rời đội'));assert.ok(text(tree).includes('Gửi lời mời'));
  button(tree,'Loại thành viên').props.onClick();tree=render(Workspace);const dialog=nodes(tree,n=>n.type===Confirm)[0];
  assert.equal(fixture.calls.filter(c=>c.method==='delete').length,0);assert.ok(text(Confirm(dialog.props)).includes('loại Member khỏi đội'));
  button(Confirm(dialog.props),'Xác nhận loại').props.onClick();await tick();assert.equal(fixture.calls.filter(c=>c.method==='delete').length,1);
});
test('navigation closes stale membership confirmation without calling the API',async()=>{
  let tree=await mount(Workspace);button(tree,'Loại thành viên').props.onClick();tree=render(Workspace);
  button(tree,'← Danh sách đội').props.onClick();tree=render(Workspace);
  assert.equal(nodes(tree,n=>n.type===Confirm)[0].props.action,null);assert.equal(fixture.calls.filter(c=>c.method==='delete').length,0);
});
test('my invitations show pending badge, accept action and refresh callback',async()=>{
  let changed=0;const props={revision:0,onChanged:()=>changed++};const tree=await mount(Invitations,props);
  assert.ok(text(tree).includes('Đội Saigon Smash · Cầu lông'));
  assert.equal(nodes(tree,n=>n.props?.['aria-label']==='Số lời mời đang chờ')[0].props.children,1);
  button(tree,'Chấp nhận').props.onClick();assert.ok(!fixture.calls.some(c=>c.method==='post'));
  button(render(Invitations,props),'Xác nhận').props.onClick();await tick();assert.ok(fixture.calls.some(c=>c.url==='/team-invitations/8/accept'));assert.equal(changed,1);assert.deepEqual(fixture.events,['team-invitations-changed']);
});
test('decline and owner cancel use their own invitation endpoints',async()=>{
  let tree=await mount(Invitations,{onChanged:()=>{}});button(tree,'Từ chối').props.onClick();button(render(Invitations,{onChanged:()=>{}}),'Xác nhận').props.onClick();await tick();assert.ok(fixture.calls.some(c=>c.url==='/team-invitations/8/decline'));
  tree=render(Invitations,{teamId:17,onChanged:()=>{}});button(tree,'Hủy lời mời').props.onClick();button(render(Invitations,{teamId:17,onChanged:()=>{}}),'Xác nhận').props.onClick();await tick();assert.ok(fixture.calls.some(c=>c.url==='/team-invitations/8' && c.method==='delete'));
});
test('inactive/revoked invitation disables acceptance and still allows decline',async()=>{
  fixture.invites[0].canAccept=false;const tree=await mount(Invitations,{onChanged:()=>{}});
  assert.equal(button(tree,'Chấp nhận').props.disabled,true);assert.equal(button(tree,'Từ chối').props.disabled,false);
});
test('pending invitations use recipient identity in a full-width row without a team logo',async()=>{
  fixture.invites[0]={...fixture.invites[0],inviteeName:'Người nhận tên rất dài',logoDisplayUrl:'https://example.test/team-logo.png'};
  const tree=await mount(Invitations,{teamId:17,onChanged(){}});
  const recipient=nodes(tree,n=>n.type?.name==='UserAvatar')[0];assert.equal(recipient.props.name,'Người nhận tên rất dài');assert.equal(recipient.props.src,undefined);
  const privateName=nodes(tree,n=>n.type?.name==='PrivateTextPreview')[0];assert.equal(privateName.props.value,'Người nhận tên rất dài');
  const item=nodes(tree,n=>n.type==='li')[0];assert.ok(item.props.className.includes('sm:grid-cols-[auto_minmax(0,1fr)_auto]'));
  assert.equal(nodes(tree,n=>n.type?.name==='TeamLogo').length,0);assert.ok(button(tree,'Hủy lời mời'));assert.equal(fixture.calls.filter(c=>c.method!=='get').length,0);
});
test('logo picker previews current image and accepts only bounded image files',()=>{
  let chosen=null;let tree=render(Picker,{currentUrl:'https://image.test/current.png',file:null,onChange:f=>chosen=f});
  assert.equal(nodes(tree,n=>n.type==='img')[0].props.src,'https://image.test/current.png');
  const input=nodes(tree,n=>n.type==='input')[0];
  input.props.onChange({target:{files:[new File(['bad'],'logo.exe',{type:'image/png'})],value:'x'}});assert.equal(chosen,null);
  input.props.onChange({target:{files:[new File([new Uint8Array(5*1024*1024+1)],'logo.png',{type:'image/png'})],value:'x'}});assert.equal(chosen,null);
  const valid=new File(['fixture'],'logo.webp',{type:'image/webp'});input.props.onChange({target:{files:[valid]}});assert.equal(chosen,valid);
});
test('logo preview object URL is revoked when the selected image changes',async()=>{
  const file=new File(['fixture'],'logo.png',{type:'image/png'});await mount(Picker,{file,onChange:()=>{}});
  const tree=render(Picker,{file,onChange:()=>{}});assert.ok(nodes(tree,n=>n.type==='img')[0].props.src.startsWith('blob:'));
  let revoked=false;const original=URL.revokeObjectURL;
  URL.revokeObjectURL=url=>{revoked=true;original(url);};try{fixture.cleanups.forEach(f=>f());assert.equal(revoked,true);}finally{URL.revokeObjectURL=original;}
});
test('logo upload uses multipart file; invitation endpoints preserve pagination',async()=>{
  const file=new File(['fixture'],'logo.png',{type:'image/png'});await service.uploadLogo(17,file);await service.myInvitations({page:2});await service.pendingInvitations(17,{page:3});
  const upload=fixture.calls[0];assert.equal(upload.url,'/teams/17/logo');assert.ok(upload.data instanceof FormData);assert.equal(upload.data.get('file').name,'logo.png');
  assert.equal(fixture.calls[1].params.page,2);assert.equal(fixture.calls[2].params.page,3);
});
test('logo failure preserves created team and never repeats create request',async()=>{
  const original=client.defaults.adapter;
  client.defaults.adapter=async config=>{if(config.url.endsWith('/logo')){fixture.calls.push(config);throw Object.assign(new Error('upload failed'),{response:{status:502}});}return original(config);};
  const result=await actions.saveTeamWithLogo({data:{name:'New Team',sportId:3},file:new File(['fixture'],'logo.png',{type:'image/png'})});
  assert.equal(result.team.id,42);assert.ok(result.logoError);assert.equal(fixture.calls.filter(c=>c.url==='/teams' && c.method==='post').length,1);
});
test('failed team creation never attempts logo upload',async()=>{
  client.defaults.adapter=async config=>{fixture.calls.push(config);throw Object.assign(new Error('validation'),{response:{status:400}});};
  await assert.rejects(actions.saveTeamWithLogo({data:{name:''},file:new File(['x'],'logo.png')}));assert.equal(fixture.calls.length,1);
});

test('invitation confirmation can be cancelled without a membership write',async()=>{
  const props={onChanged:()=>{}};let tree=await mount(Invitations,props);
  button(tree,'Chấp nhận').props.onClick();tree=render(Invitations,props);button(tree,'Hủy').props.onClick();
  assert.equal(button(render(Invitations,props),'Xác nhận').props.disabled,true);
  assert.equal(fixture.calls.filter(c=>c.method!=='get').length,0);
});

test('role tabs filter only the current .NET page without changing server pagination',async()=>{
  fixture.search='';let tree=await mount(Workspace);
  const tabs=nodes(tree,n=>n.props?.value==='all'&&typeof n.props?.onValueChange==='function')[0];
  assert.ok(text(tree).includes('Saigon Smash'));tabs.props.onValueChange('joined');tree=render(Workspace);
  assert.ok(!text(tree).includes('Saigon Smash'));assert.ok(text(tree).includes('Vai trò được lọc trên trang đang xem'));
  assert.ok(fixture.calls.some(c=>c.url==='/teams/my'&&c.params.page===1));
  assert.equal(fixture.calls.filter(c=>c.method!=='get').length,0);
});

test('admin detail still obeys server canManage and cannot impersonate the owner',async()=>{
  fixture.team={...fixture.team,canManage:false,currentUserRole:null};const tree=await mount(Workspace,{admin:true});
  for(const label of ['Gửi lời mời','Vô hiệu hóa đội','Loại thành viên','Chỉnh sửa / Thay logo'])assert.ok(!button(tree,label));
  assert.equal(fixture.calls.filter(c=>c.method!=='get').length,0);
});

test('owner invitation modal preserves email DTO and never directly activates membership',async()=>{
  let tree=await mount(Workspace);button(tree,'Gửi lời mời').props.onClick();tree=render(Workspace);
  nodes(tree,n=>n.props?.id==='invite-email')[0].props.onChange({target:{value:'member@example.test'}});tree=render(Workspace);
  await nodes(tree,n=>n.type==='form' && nodes(n,x=>x.props?.id==='invite-email').length>0)[0].props.onSubmit({preventDefault(){}});await tick();
  const writes=fixture.calls.filter(c=>c.method!=='get');assert.equal(writes.length,1);assert.equal(writes[0].url,'/teams/17/invitations');
  assert.deepEqual(JSON.parse(writes[0].data),{email:'member@example.test'});
});
