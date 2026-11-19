// Live frontend-service/API check. Invoked by the integration runner while its
// disposable API/database are alive; no browser E2E or mocked HTTP is claimed.
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { fileURLToPath } from 'node:url';
import { createServer } from 'vite';

const base = process.env.SPORTHUB_E2E_API;
if (!base) throw new Error('SPORTHUB_E2E_API must point at the runner-owned disposable API.');
const server = await createServer({ root: fileURLToPath(new URL('..', import.meta.url)), server: { middlewareMode: true }, appType: 'custom' });
const storage = new Map();
globalThis.localStorage = { getItem: key => storage.get(key) ?? null, setItem: (key,value) => storage.set(key,String(value)), removeItem: key => storage.delete(key) };
globalThis.window = { location: { pathname: '/login', href: '' } };
let checks = 0;
async function raw(method,path,token,body,expected=200) {
  const response = await fetch(base + path, { method, signal:AbortSignal.timeout(15000), headers: { ...(token ? { Authorization: `Bearer ${token}` } : {}), 'Content-Type': 'application/json' }, body: body ? JSON.stringify(body) : undefined });
  assert.equal(response.status,expected,`${method} ${path}`);
  return expected===200 || expected===201 ? response.json() : null;
}
try {
  const { default: client } = await server.ssrLoadModule('/src/config/axiosClient.js');
  client.defaults.baseURL = base;
  client.defaults.timeout = 15000;
  const { authService } = await server.ssrLoadModule('/src/services/authService.js');
  const { userService } = await server.ssrLoadModule('/src/services/userService.js');
  const { getAuthClaims } = await server.ssrLoadModule('/src/services/authz.js');
  const name = `e2e_${crypto.randomUUID().replaceAll('-','')}`;
  const first = 'FixturePassword123!', next = 'ChangedFixture123!';
  const registered = await authService.register({ username:name,email:`${name}@example.test`,password:first,fullName:'Live auth fixture' });
  await authService.login({usernameOrEmail:name,password:first});
  const oldToken = storage.get('accessToken');
  assert.ok(getAuthClaims().roles.includes('USER'));
  assert.equal((await userService.getProfile()).id,registered.id);
  await assert.rejects(client.get('/admin/users'),error=>error.response?.status===403);
  checks++;

  await authService.login({usernameOrEmail:'audit_admin',password:'AdminPassword123!'});
  const admin = storage.get('accessToken');
  assert.ok(getAuthClaims().roles.includes('ADMIN'));
  await client.get('/admin/users');
  await authService.login({usernameOrEmail:name,password:first});
  checks++;

  await userService.changePassword({oldPassword:first,newPassword:next,confirmPassword:next});
  let acknowledged = false;
  await authService.logout({ beforeRedirect: async () => {
    assert.equal(storage.get('accessToken'),undefined);
    assert.equal(storage.get('user'),undefined);
    assert.equal(getAuthClaims().isAuthenticated,false);
    acknowledged = true;
  }});
  assert.ok(acknowledged);
  assert.equal(window.location.href,'/login');
  await raw('GET','/users/me',oldToken,null,401);
  await assert.rejects(authService.login({usernameOrEmail:name,password:first}),error=>error.response?.status===401);
  await authService.login({usernameOrEmail:name,password:next});
  const current = storage.get('accessToken');
  assert.equal((await userService.getProfile()).id,registered.id);
  checks++;

  for (const status of ['BANNED','INACTIVE']) {
    await raw('PUT',`/admin/users/${registered.id}/status`,admin,{status});
    await raw('GET','/users/me',current,null,401);
    await raw('PUT',`/admin/users/${registered.id}/status`,admin,{status:'ACTIVE'});
  }
  checks++;
  await raw('PUT',`/admin/users/${registered.id}/roles`,admin,{roles:['STAFF']});
  await raw('GET','/admin/users',current);
  await raw('PUT',`/admin/users/${registered.id}/roles`,admin,{roles:['USER']});
  await raw('GET','/admin/users',current,null,403);
  const role = await raw('POST','/admin/roles',admin,{name:`E2E_${crypto.randomUUID().replaceAll('-','')}`,permissions:['VIEW_USERS']},201);
  await raw('PUT',`/admin/users/${registered.id}/roles`,admin,{roles:[role.name]});
  await raw('GET','/admin/users',current);
  await raw('PUT',`/admin/roles/${role.id}/permissions`,admin,{permissions:[]});
  await raw('GET','/admin/users',current,null,403);
  checks++;

  const require = createRequire(import.meta.url);
  const React = require('react'), { renderToString } = require('react-dom/server'), { MemoryRouter } = require('react-router-dom');
  const { default: ProtectedRoute } = await server.ssrLoadModule('/src/components/auth/ProtectedRoute.jsx');
  storage.set('accessToken',`e30.${Buffer.from(JSON.stringify({exp:Date.now()/1000-60})).toString('base64url')}.fixture`);
  const markup = renderToString(React.createElement(MemoryRouter,null,React.createElement(ProtectedRoute,null,React.createElement('b',null,'PROTECTED_LIVE_FIXTURE'))));
  assert.ok(!markup.includes('PROTECTED_LIVE_FIXTURE'));
  checks++;
  console.log(`FRONTEND_API_E2E Passed=${checks} Failed=0; real frontend services + real disposable API, SSR guard; no browser E2E.`);
} catch (error) {
  // Axios errors contain request credentials/headers: never dump the object.
  console.error('FRONTEND_API_E2E Failed=1:', error.response?.status ?? error.message);
  process.exitCode = 1;
} finally { await server.close(); }
