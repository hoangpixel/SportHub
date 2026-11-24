import test, { before, after, beforeEach } from 'node:test';
import assert from 'node:assert/strict';
import { fileURLToPath } from 'node:url';
import { createServer } from 'vite';
import { act } from 'react';
import { render } from './helpers/render-component.mjs';

let server, GoogleSignIn, GoogleAccountLink, authService, client;
const storage = new Map();
let fixture;

before(async () => {
  server = await createServer({
    configLoader: 'native',
    resolve: { preserveSymlinks: true },
    root: fileURLToPath(new URL('..', import.meta.url)),
    envDir: fileURLToPath(new URL('./.n1-no-private-env', import.meta.url)),
    server: { middlewareMode: true, hmr: false }, appType: 'custom',
    plugins: [{ name: 'n1-google-fixture', enforce: 'pre', transform(code, id) {
      if (id.replaceAll('\\', '/').split('?')[0].endsWith('/components/auth/GoogleSignIn.jsx'))
        return code.replace('import.meta.env.VITE_GOOGLE_CLIENT_ID', 'globalThis.__n1ClientId')
          .replace('loadGoogleIdentity()', 'globalThis.__n1GoogleIdentity.load()');
    } }],
  });
  ({ default: GoogleSignIn } = await server.ssrLoadModule('/src/components/auth/GoogleSignIn.jsx'));
  ({ default: GoogleAccountLink } = await server.ssrLoadModule('/src/components/auth/GoogleAccountLink.jsx'));
  ({ authService } = await server.ssrLoadModule('/src/services/authService.js'));
  ({ default: client } = await server.ssrLoadModule('/src/config/axiosClient.js'));
});
after(async () => { await server?.close(); delete globalThis.__n1GoogleIdentity; delete globalThis.__n1ClientId; delete globalThis.localStorage; });
beforeEach(() => {
  storage.clear();
  globalThis.localStorage = { getItem: key => storage.get(key) ?? null, setItem: (key, value) => storage.set(key, String(value)), removeItem: key => storage.delete(key) };
  fixture = { requests: [], options: null, buttons: 0 };
  globalThis.__n1ClientId = 'fixture-client';
  globalThis.__n1GoogleIdentity = { load: async () => ({ initialize(options) { fixture.options = options; }, renderButton() { fixture.buttons++; } }) };
  client.defaults.adapter = async config => {
    fixture.requests.push(config);
    return { status: 200, statusText: 'OK', headers: {}, config, data: { accessToken: 'sporthub-fixture-jwt', userId: 7, roles: ['USER'], permissions: ['VIEW_TEAMS'] } };
  };
});

test('Google credential is posted once and only the existing SportHub session is stored', async () => {
  let success;
  const view = await render(GoogleSignIn, { onSuccess: value => { success = value; } });
  try {
    await view.flush();
    assert.equal(fixture.options.client_id, 'fixture-client');
    await act(async () => { await fixture.options.callback({ credential: 'synthetic-id-token' }); });
    assert.equal(fixture.requests.length, 1); assert.equal(fixture.requests[0].url, '/auth/google');
    assert.deepEqual(JSON.parse(fixture.requests[0].data), { idToken: 'synthetic-id-token' });
    assert.equal(storage.get('accessToken'), 'sporthub-fixture-jwt');
    assert.deepEqual(success.roles, ['USER']);
    assert.equal([...storage.values()].some(value => value.includes('synthetic-id-token')), false);
  } finally { await view.cleanup(); }
});

test('Google linking sends currentPassword and never replaces an existing session', async () => {
  storage.set('accessToken', 'existing-sporthub-jwt'); storage.set('user', '{"roles":["OWNER"]}');
  const view = await render(GoogleSignIn, { linking: true, currentPassword: 'fixture-current-password' });
  try {
    await view.flush();
    await act(async () => { await fixture.options.callback({ credential: 'synthetic-id-token' }); });
    assert.equal(fixture.requests[0].url, '/auth/google/link');
    assert.deepEqual(JSON.parse(fixture.requests[0].data), { idToken: 'synthetic-id-token', currentPassword: 'fixture-current-password' });
    assert.equal(fixture.requests[0].headers.Authorization, 'Bearer existing-sporthub-jwt');
    assert.equal(storage.get('accessToken'), 'existing-sporthub-jwt'); assert.equal(storage.get('user'), '{"roles":["OWNER"]}');
  } finally { await view.cleanup(); }
});

test('empty currentPassword or missing credential never sends a linking request', async () => {
  const view = await render(GoogleSignIn, { linking: true, currentPassword: '' });
  try {
    await view.flush(); await act(async () => { await fixture.options.callback({ credential: 'synthetic' }); });
    assert.match(view.container.textContent, /mật khẩu SportHub/); assert.equal(fixture.requests.length, 0);
  } finally { await view.cleanup(); }
});

test('missing frontend configuration fails closed without loading GIS', async () => {
  globalThis.__n1ClientId = '';
  const view = await render(GoogleSignIn);
  try { await view.flush(); assert.match(view.container.textContent, /chưa được cấu hình/); assert.equal(fixture.options, null); assert.equal(fixture.requests.length, 0); }
  finally { await view.cleanup(); }
});

for (const [status, code, text] of [[401, 'GOOGLE_TOKEN_INVALID', /không hợp lệ/], [409, 'GOOGLE_EMAIL_CONFLICT', /liên kết Google/],
  [403, 'GOOGLE_LINK_PASSWORD_INVALID', /Mật khẩu SportHub/], [503, 'GOOGLE_AUTH_NOT_CONFIGURED', /chưa được cấu hình/]]) {
  test(`Google ${code} shows safe feedback without storing the token or elevating permissions`, async () => {
    client.defaults.adapter = async config => { throw { config, response: { status, data: { code, message: 'synthetic-id-token MUST NOT BE RENDERED' } } }; };
    const view = await render(GoogleSignIn);
    try {
      await view.flush(); await act(async () => { await fixture.options.callback({ credential: 'synthetic-id-token' }); });
      assert.match(view.container.textContent, text); assert.doesNotMatch(view.container.textContent, /MUST NOT|synthetic-id-token/);
      assert.equal(storage.size, 0);
    } finally { await view.cleanup(); }
  });
}

test('duplicate GIS callbacks serialize one request and failure is not automatically retried', async () => {
  let reject;
  client.defaults.adapter = config => { fixture.requests.push(config); return new Promise((_, fail) => { reject = fail; }); };
  const view = await render(GoogleSignIn);
  try {
    await view.flush(); let pending;
    await act(async () => {
      pending = fixture.options.callback({ credential: 'synthetic' });
      await fixture.options.callback({ credential: 'synthetic' });
      await new Promise(resolve => setImmediate(resolve));
    });
    assert.equal(fixture.requests.length, 1);
    await act(async () => { reject(new Error('fixture timeout')); await pending; });
    assert.equal(fixture.requests.length, 1); assert.match(view.container.textContent, /kiểm tra trạng thái/);
  } finally { await view.cleanup(); }
});

test('unmounted Google widget ignores callbacks and does not send a request', async () => {
  const view = await render(GoogleSignIn); await view.flush(); const callback = fixture.options.callback;
  await view.cleanup(); await callback({ credential: 'synthetic' }); assert.equal(fixture.requests.length, 0);
});

test('Google-only and already-linked profile sections do not offer password setup or unlink', async () => {
  for (const props of [{ hasPassword: false, googleLinked: true }, { hasPassword: false, googleLinked: false }]) {
    const view = await render(GoogleAccountLink, props);
    try { assert.equal(view.container.querySelector('input'), null); assert.doesNotMatch(view.container.textContent, /unlink|OTP|thiết lập mật khẩu/i); }
    finally { await view.cleanup(); }
  }
});

test('password login keeps the existing endpoint/session contract', async () => {
  const result = await authService.login({ usernameOrEmail: ' fixture ', password: 'fixture-password' });
  assert.equal(fixture.requests[0].url, '/auth/login');
  assert.deepEqual(JSON.parse(fixture.requests[0].data), { usernameOrEmail: 'fixture', password: 'fixture-password' });
  assert.equal(storage.get('accessToken'), result.accessToken);
});

test('invalid Google credential during link preserves SportHub session but invalid bearer still clears it', async () => {
  const view = await render(GoogleSignIn, { linking: true, currentPassword: 'fixture-password' });
  try {
    await view.flush(); storage.set('accessToken', 'existing-session'); storage.set('user', 'existing-user');
    client.defaults.adapter = async config => { throw { config, response: { status: 401, data: { code: 'GOOGLE_TOKEN_INVALID' } } }; };
    await assert.rejects(authService.linkGoogle('synthetic', 'fixture-password'));
    assert.equal(storage.get('accessToken'), 'existing-session'); assert.equal(storage.get('user'), 'existing-user');
    client.defaults.adapter = async config => { throw { config, response: { status: 401, data: {} } }; };
    await assert.rejects(authService.linkGoogle('synthetic', 'fixture-password'));
    assert.equal(storage.size, 0);
  } finally { await view.cleanup(); }
});
