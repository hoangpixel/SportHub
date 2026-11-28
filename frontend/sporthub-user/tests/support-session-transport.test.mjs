import test, { before, after, beforeEach } from 'node:test';
import assert from 'node:assert/strict';
import { createServer } from 'vite';
import { fileURLToPath } from 'node:url';
let server, client, customer, staff, storage, calls;
const deferred = () => { let resolve; const promise = new Promise(done => { resolve = done; }); return { promise, resolve }; };
before(async () => {
  server = await createServer({ root: fileURLToPath(new URL('..', import.meta.url)), envDir: false,
    server: { middlewareMode: true, ws: false, hmr: false }, appType: 'custom' });
  client = (await server.ssrLoadModule('/src/config/axiosClient.js')).default;
  customer = (await server.ssrLoadModule('/src/services/support-chat/customerChatService.js')).default;
  staff = (await server.ssrLoadModule('/src/services/support-chat/staffChatService.js')).default;
});
after(async () => { await server?.close(); delete globalThis.localStorage; delete globalThis.window; });
beforeEach(() => {
  storage = new Map([['accessToken', 'fixture-A'], ['user', 'fixture-user']]); calls = [];
  globalThis.localStorage = { getItem: key => storage.get(key) ?? null, removeItem: key => storage.delete(key) };
  globalThis.window = { location: { pathname: '/profile', href: '' } };
  client.defaults.adapter = async config => { calls.push(config); return { status: 200, data: {}, config, headers: {} }; };
});
for (const who of ['customer', 'staff']) test('R1 real interceptor prevents switched credential before Support dispatch: ' + who, async () => {
  const boundary = deferred();
  const interceptor = client.interceptors.request.use(async config => { await boundary.promise; return config; });
  try {
    const pending = (who === 'customer' ? customer : staff).sendMessage(10, { content: 'private A draft', expectedVersion: 4 });
    storage.set('accessToken', 'fixture-B'); boundary.resolve();
    await assert.rejects(pending, error => error.code === 'CANCELED' && error.outcomeUnknown === false &&
      !JSON.stringify(error).includes('fixture-'));
    assert.equal(calls.length, 0);
  } finally { client.interceptors.request.eject(interceptor); }
});
for (const changed of [false, true]) test('R1 late 401 invalidates only current request session; changed=' + changed, async () => {
  const dispatched = deferred(), completion = deferred();
  client.defaults.adapter = async config => { calls.push(config); dispatched.resolve(); await completion.promise;
    throw Object.assign(new Error('unauthorized'), { config, response: { status: 401, data: {}, headers: {} } }); };
  const pending = client.get('/users/me'); const checked = assert.rejects(pending);
  await dispatched.promise; if (changed) storage.set('accessToken', 'fixture-B'); completion.resolve(); await checked;
  assert.equal(storage.get('accessToken'), changed ? 'fixture-B' : undefined);
  assert.equal(window.location.href, changed ? '' : '/login');
});
test('R1 cancellation after Support adapter started stays unknown and is never replayed', async () => {
  client.defaults.adapter = async config => { calls.push(config); throw Object.assign(new Error('cancel'), { code: 'ERR_CANCELED' }); };
  await assert.rejects(() => customer.sendMessage(10, { content: 'draft', expectedVersion: 4 }), error => error.code === 'CANCELED' && error.outcomeUnknown);
  assert.equal(calls.length, 1);
});
test('R1 final adapter guard catches session change inside request transform', async () => {
  const prior = client.defaults.transformRequest;
  client.defaults.transformRequest = [...prior, data => { storage.set('accessToken', 'fixture-B'); return data; }];
  try {
    await assert.rejects(() => customer.createConversation({ subject: 'topic', initialMessage: 'draft' }),
      error => error.code === 'CANCELED' && !error.outcomeUnknown);
    assert.equal(calls.length, 0);
  } finally { client.defaults.transformRequest = prior; }
});
for (const url of ['/auth/google', '/auth/google/link']) test('R1 rejected Google credential preserves current session: ' + url, async () => {
  client.defaults.adapter = async config => { throw Object.assign(new Error('rejected credential'), {
    config, response: { status: 401, headers: {}, data: { code: 'GOOGLE_TOKEN_INVALID' } },
  }); };
  await assert.rejects(() => client.post(url, {})); assert.equal(storage.get('accessToken'), 'fixture-A'); assert.equal(window.location.href, '');
});
for (const url of ['/rank-seasons', '/auth/password/reset']) test('R1 current-session 401 retains logout behavior: ' + url, async () => {
  client.defaults.adapter = async config => { throw Object.assign(new Error('unauthorized'), { config, response: { status: 401, data: {}, headers: {} } }); };
  await assert.rejects(() => client.get(url)); assert.equal(storage.has('accessToken'), false); assert.equal(storage.has('user'), false); assert.equal(window.location.href, '/login');
});
test('R1 unchanged session reaches fake transport once with initiating bearer', async () => {
  client.defaults.adapter = async config => { calls.push(config); return { status: 201, config, headers: {}, data: {
    id: 20, customer: { id: 1, username: 'customer', roles: ['USER'] }, status: 'OPEN', version: 0,
    createdAt: '2026-11-26T00:00:00Z', updatedAt: '2026-11-26T00:00:00Z',
  } }; };
  const result = await customer.createConversation({ subject: 'topic', initialMessage: 'draft' });
  assert.equal(result.version, 0); assert.equal(calls.length, 1);
  assert.equal(calls[0].headers.get('Authorization'), 'Bearer fixture-A');
  assert.deepEqual(JSON.parse(calls[0].data), { subject: 'topic', initialMessage: 'draft' });
});
for (const changed of [false, true]) test('R1 adapter rejection without config retains safe 401 provenance; changed=' + changed, async () => {
  const dispatched = deferred(), finish = deferred();
  client.defaults.adapter = async () => { dispatched.resolve(); await finish.promise; throw { response: { status: 401 } }; };
  const pending = assert.rejects(client.get('/rank-seasons'));
  await dispatched.promise; if (changed) storage.set('accessToken', 'fixture-B'); finish.resolve(); await pending;
  assert.equal(storage.get('accessToken'), changed ? 'fixture-B' : undefined);
  assert.equal(window.location.href, changed ? '' : '/login');
});
