// Executes the actual frontend services against the runner-owned Kestrel/MySQL.
// This is service integration coverage, not a browser interaction test.
import assert from 'node:assert/strict';
import { fileURLToPath } from 'node:url';
import { createServer } from 'vite';
if (!process.env.SPORTHUB_E2E_API) throw new Error('Use the disposable integration runner.');
const server = await createServer({ root:fileURLToPath(new URL('..',import.meta.url)), server:{ middlewareMode:true, hmr:false }, appType:'custom' });
const storage = new Map();
globalThis.localStorage = { getItem:k=>storage.get(k)??null,setItem:(k,v)=>storage.set(k,String(v)),removeItem:k=>storage.delete(k) };
globalThis.window = { location:{ pathname:'/login',href:'' } };
try {
  const { default:client } = await server.ssrLoadModule('/src/config/axiosClient.js');
  client.defaults.baseURL=process.env.SPORTHUB_E2E_API; client.defaults.timeout=15000;
  const { default:teams } = await server.ssrLoadModule('/src/services/teamService.js');
  const { authService } = await server.ssrLoadModule('/src/services/authService.js');
  await authService.login({usernameOrEmail:'team_owner',password:'TeamFixturePassword123!'});
  const sports=(await client.get('/sports')).data;
  const sport=sports.find(s=>s.name==='Team Fixture Sport'); assert.ok(sport);
  const created=(await teams.create({name:'Live frontend team',sportId:sport.id})).data;
  assert.equal(created.memberCount,1); assert.equal(created.canManage,true);
  const png=Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRZkAAAAASUVORK5CYII=','base64');
  const uploaded=(await teams.uploadLogo(created.id,new File([png],'logo.png',{type:'image/png'}))).data;
  assert.ok(uploaded.logoUrl.includes(`/teams/${created.id}/`));
  const image=await fetch(uploaded.logoDisplayUrl);assert.equal(image.status,200);assert.equal(image.headers.get('content-type'),'image/png');
  assert.ok((await teams.mine()).data.items.some(t=>t.id===created.id));
  assert.equal((await teams.list({keyword:'Live frontend',sportId:sport.id})).data.totalItems,1);
  await teams.update(created.id,{name:'Live frontend updated',description:'persisted'});
  assert.equal((await teams.details(created.id)).data.name,'Live frontend updated');
  async function inviteMember() {
    const invitation = (await teams.invite(created.id,'team_member@example.test')).data;
    assert.equal((await teams.details(created.id)).data.memberCount,1);
    await authService.login({usernameOrEmail:'team_member',password:'TeamFixturePassword123!'});
    assert.ok((await teams.myInvitations()).data.items.some(i=>i.id===invitation.id));
    await teams.acceptInvitation(invitation.id);
    await authService.login({usernameOrEmail:'team_owner',password:'TeamFixturePassword123!'});
  }
  await inviteMember();
  const memberships=(await teams.members(created.id)).data; assert.equal(memberships.length,2);
  const member=memberships.find(m=>m.teamRole==='MEMBER'); assert.ok(member);
  await teams.removeMember(created.id,member.userId); assert.equal((await teams.details(created.id)).data.memberCount,1);
  await inviteMember();
  await teams.setStatus(created.id,'INACTIVE'); assert.equal((await teams.details(created.id)).data.status,'INACTIVE');
  await assert.rejects(teams.invite(created.id,'team_outsider@example.test'),e=>e.response?.status===409);
  await teams.setStatus(created.id,'ACTIVE');
  const declined=(await teams.invite(created.id,'team_limited@example.test')).data;
  await authService.login({usernameOrEmail:'team_limited',password:'TeamFixturePassword123!'});await teams.declineInvitation(declined.id);
  await authService.login({usernameOrEmail:'team_owner',password:'TeamFixturePassword123!'});
  const cancelled=(await teams.invite(created.id,'team_limited@example.test')).data;await teams.cancelInvitation(cancelled.id);
  await authService.login({usernameOrEmail:'team_member',password:'TeamFixturePassword123!'});
  const refreshed=(await teams.details(created.id)).data; assert.equal(refreshed.canManage,false); assert.equal(refreshed.currentUserRole,'MEMBER');
  await assert.rejects(teams.uploadLogo(created.id,new File([png],'logo.png',{type:'image/png'})),e=>e.response?.status===403);
  assert.ok((await teams.mine()).data.items.some(t=>t.id===created.id));
  await assert.rejects(teams.update(created.id,{name:'stolen'}),e=>e.response?.status===403);
  await teams.removeMember(created.id,member.userId);
  assert.ok(!(await teams.mine()).data.items.some(t=>t.id===created.id));
  console.log('PASS live frontend Team services: create/list/details/update, multipart logo, invite/accept/decline/cancel, re-invite, role checks and self-leave persisted in MySQL');
} finally { await server.close(); }
