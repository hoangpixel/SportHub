import test, { before, after, beforeEach } from 'node:test';
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { fileURLToPath } from 'node:url';
import { PassThrough } from 'node:stream';
import { readFileSync } from 'node:fs';
import { createServer } from 'vite';
const require = createRequire(import.meta.url), React = require('react');
const { renderToString, renderToPipeableStream } = require('react-dom/server');
const { MemoryRouter } = require('react-router-dom');
let server, App, AdminShell, eligible;
const storage = new Map();
before(async () => {
  server = await createServer({ root: fileURLToPath(new URL('..', import.meta.url)), envDir: false,
    server: { middlewareMode: true, hmr: false, ws: false }, appType: 'custom' });
  App = (await server.ssrLoadModule('/src/App.jsx')).default;
  AdminShell = (await server.ssrLoadModule('/src/admin/components/admin-shell.jsx')).AdminShell;
  eligible = (await server.ssrLoadModule('/src/admin/pages/messages.jsx')).supportOperatorEligible;
});
after(async () => { await server?.close(); delete globalThis.localStorage; delete globalThis.window; delete globalThis.document; });
beforeEach(() => {
  storage.clear(); globalThis.localStorage = { getItem: key => storage.get(key) ?? null };
  globalThis.window = { matchMedia: () => ({ matches: false }) };
  globalThis.document = { documentElement: { classList: { contains: () => false } } };
});
function login(roles, permissions) {
  storage.set('accessToken', `e30.${Buffer.from(JSON.stringify({ exp: Date.now() / 1000 + 3600, nameid: '7', roles, permissions })).toString('base64url')}.fixture`);
}
const rows = [
  ['ADMIN global without permissions', ['ADMIN'], [], true],
  ['STAFF GENERAL VIEW', ['STAFF'], ['VIEW_GENERAL_SUPPORT'], true],
  ['STAFF GENERAL MANAGE', ['STAFF'], ['MANAGE_GENERAL_SUPPORT'], true],
  ['STAFF scoped VIEW', ['STAFF'], ['VIEW_SUPPORT'], true],
  ['STAFF scoped MANAGE', ['STAFF'], ['MANAGE_SUPPORT'], true],
  ['OWNER scoped VIEW', ['OWNER'], ['VIEW_SUPPORT'], true],
  ['OWNER scoped MANAGE', ['OWNER'], ['MANAGE_SUPPORT'], true],
  ['OWNER GENERAL alone denied', ['OWNER'], ['MANAGE_GENERAL_SUPPORT'], false],
  ['OWNER+STAFF explicit GENERAL', ['OWNER', 'STAFF'], ['VIEW_GENERAL_SUPPORT'], true],
  ['OWNER+STAFF without permissions', ['OWNER', 'STAFF'], [], false],
  ['STAFF no permission', ['STAFF'], [], false],
  ['USER cannot gain operator access with permission', ['USER'], ['MANAGE_SUPPORT', 'MANAGE_GENERAL_SUPPORT'], false],
];
async function renderApp() {
  return new Promise((resolve, reject) => {
    const output = new PassThrough(); let html = '';
    output.on('data', chunk => { html += chunk; }); output.on('end', () => resolve(html)); output.on('error', reject);
    const stream = renderToPipeableStream(React.createElement(MemoryRouter, { initialEntries: ['/admin/messages'] }, React.createElement(App)),
      { onAllReady() { stream.pipe(output); }, onError: reject });
  });
}
for (const [label, roles, permissions, allowed] of rows) test('A2 production route/sidebar eligibility: ' + label, async () => {
  login(roles, permissions);
  assert.equal(eligible({ isAuthenticated: true, roles, permissions }), allowed);
  const sidebar = renderToString(React.createElement(MemoryRouter, { initialEntries: ['/admin/messages'] }, React.createElement(AdminShell, null, 'other content')));
  assert.equal(sidebar.includes('href="/admin/messages"'), allowed);
  const app = await renderApp(); assert.equal(app.includes('Tin nhắn khách hàng'), allowed);
  if (!allowed) assert.ok(!app.includes('Quyền thao tác được máy chủ kiểm tra'));
});
test('A2 sidebar has no fabricated unread badge and preserves unrelated navigation', () => {
  login(['STAFF'], ['VIEW_GENERAL_SUPPORT', 'VIEW_VENUES', 'VIEW_COURTS']);
  const html = renderToString(React.createElement(MemoryRouter, null, React.createElement(AdminShell, null, 'main content')));
  const link = html.match(/href="\/admin\/messages"[^>]*>([\s\S]*?)<\/a>/); assert.ok(link);
  assert.equal(link[1].replace(/<[^>]*>/g, '').trim(), 'Tin nhắn');
  for (const path of ['/admin/venues', '/admin/schedule', '/admin']) assert.ok(html.includes(`href="${path}"`));
  assert.ok(html.includes('main content'));
});
test('A2 anonymous/expired claims do not become Support eligibility', () => {
  assert.equal(eligible({ isAuthenticated: false, roles: ['ADMIN'], permissions: [] }), false);
});
test('A2 App change is restricted to Messages route; no new Support routing', () => {
  const source = readFileSync(new URL('../src/App.jsx', import.meta.url), 'utf8');
  assert.equal((source.match(/path="\/admin\/messages"/g) ?? []).length, 1);
  assert.doesNotMatch(source, /path="\/chat-support"/);
});
