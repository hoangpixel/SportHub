import test, { before, after, beforeEach } from 'node:test';
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { fileURLToPath } from 'node:url';
import { createServer } from 'vite';

const require = createRequire(import.meta.url);
const React = require('react');
const { renderToString } = require('react-dom/server');
const { MemoryRouter } = require('react-router-dom');
let server, service, client, Workspace, calls;
const storage = new Map();
before(async () => {
  server = await createServer({ root: fileURLToPath(new URL('..', import.meta.url)), server: { middlewareMode: true, hmr: false }, appType: 'custom' });
  ({ default: client } = await server.ssrLoadModule('/src/config/axiosClient.js'));
  ({ default: service } = await server.ssrLoadModule('/src/services/teamService.js'));
  ({ default: Workspace } = await server.ssrLoadModule('/src/components/teams/TeamWorkspace.jsx'));
});
after(async () => { await server?.close(); });
beforeEach(() => {
  calls = []; storage.clear();
  globalThis.localStorage = { getItem: key => storage.get(key) ?? null, removeItem: key => storage.delete(key) };
  client.defaults.adapter = async config => { calls.push(config); return { status: 200, statusText: 'OK', data: {}, headers: {}, config }; };
});
test('team reads call real contract and preserve 1-based pagination', async () => {
  await service.list({ page: 2, size: 12, sportId: 3, keyword: 'Smash' });
  await service.mine({ page: 1 }); await service.details(17); await service.members(17);
  assert.deepEqual(calls.map(c => [c.method, c.url]), [['get','/teams'],['get','/teams/my'],['get','/teams/17'],['get','/teams/17/members']]);
  assert.equal(calls[0].params.page, 2); assert.equal(calls[0].params.sportId, 3);
});
test('team writes use backend DTOs; member removal uses userId', async () => {
  await service.create({ name: 'Smash', sportId: 3 }); await service.update(17, { name: 'New Name' });
  await service.setStatus(17,'INACTIVE'); await service.invite(17,' player@example.test '); await service.removeMember(17,91);
  assert.deepEqual(calls.map(c => [c.method, c.url]), [['post','/teams'],['put','/teams/17'],['patch','/teams/17/status'],['post','/teams/17/invitations'],['delete','/teams/17/members/91']]);
  assert.deepEqual(JSON.parse(calls[3].data),{ email:'player@example.test' });
  assert.deepEqual(JSON.parse(calls[2].data),{ status:'INACTIVE' });
});
test('team service uses shared JWT interceptor and propagates conflict', async () => {
  storage.set('accessToken','fixture-token');
  await service.mine(); assert.equal(calls[0].headers.Authorization,'Bearer fixture-token');
  client.defaults.adapter = async () => { throw Object.assign(new Error('duplicate'),{ response:{ status:409, data:{ message:'Duplicate member' } } }); };
  await assert.rejects(service.invite(17,'member@example.test'), e => e.response.status === 409);
});
function render(permissions, admin = false) {
  const token = `e30.${Buffer.from(JSON.stringify({ exp: Date.now()/1000+3600, nameid:'1', permission:permissions })).toString('base64url')}.signature`;
  storage.set('accessToken',token);
  return renderToString(React.createElement(MemoryRouter,null,React.createElement(Workspace,{ admin })));
}
test('team page hides create action without CREATE_TEAM and starts with loading state', () => {
  const html = render(['VIEW_TEAMS']);
  assert.ok(!html.includes('Tạo đội mới')); assert.ok(html.includes('Đang tải danh sách đội'));
});
test('team page shows authorized create action and admin mode', () => {
  const html = render(['VIEW_TEAMS','CREATE_TEAM'],true);
  assert.ok(html.includes('Tạo đội mới')); assert.ok(html.includes('Quản lý đội thể thao'));
});
