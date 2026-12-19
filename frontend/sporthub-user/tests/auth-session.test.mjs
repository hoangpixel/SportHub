import test, { before, after, beforeEach } from 'node:test';
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { fileURLToPath } from 'node:url';
import { createServer } from 'vite';

// Unit-test the actual component/submit handler with a small state adapter.
// No source extraction, new test dependencies or browser globals with real sessions.
const require = createRequire(import.meta.url);
const React = require('react');
const { renderToString } = require('react-dom/server');
const { MemoryRouter } = require('react-router-dom');
let server, PasswordPage, ProtectedRoute, authService, axiosClient, isAuthenticated;
let fixture;
const storage = new Map();
const jwt = claims => `e30.${Buffer.from(JSON.stringify(claims)).toString('base64url')}.signature`;
const validToken = () => jwt({ exp: Date.now() / 1000 + 3600, role: 'USER', nameid: '2' });

before(async () => {
  server = await createServer({
    root: fileURLToPath(new URL('..', import.meta.url)),
    envDir: false,
    server: { middlewareMode: true, hmr: false },
    appType: 'custom',
    plugins: [{
      name: 'auth-session-unit-adapters',
      enforce: 'pre',
      transform(code, id) {
        const file = id.replaceAll('\\', '/').split('?')[0];
        if (file.endsWith('/user/pages/change-password.jsx')) return code
          .replace("from 'react'", "from 'sporthub-test-state'")
          .replace("from '@/services/toast'", "from 'sporthub-test-notifications'");
        if (file.endsWith('/components/auth/ProtectedRoute.jsx')) return code
          .replace("from 'react-router-dom'", "from 'sporthub-test-location'");
      },
      resolveId(source) {
        if (source.startsWith('sporthub-test-')) return '\0auth-test-' + source.slice('sporthub-test-'.length);
      },
      load(id) {
        if (id === '\0auth-test-location') return `
          import { Navigate, useLocation as routerLocation } from 'react-router-dom';
          export { Navigate };
          export const useLocation = () => globalThis.__sportHubAuthSessionTest.inspectLocation
            ? globalThis.__sportHubAuthSessionTest.location : routerLocation();
        `;
        if (id === '\0auth-test-state') return `
          export const useState = initial => globalThis.__sportHubAuthSessionTest.useState(initial);
          export const useRef = initial => { const [ref] = useState({current: initial}); return ref; };
          export const useEffect = effect => globalThis.__sportHubAuthSessionTest.effects.push(effect);
        `;
        if (id === '\0auth-test-notifications') return `
          export const showToast = () => {};
          export const showSuccessAlert = (...args) => globalThis.__sportHubAuthSessionTest.notify(...args);
          export const showErrorAlert = (...args) => globalThis.__sportHubAuthSessionTest.errors.push(args);
        `;
      },
    }],
  });
  ({ default: PasswordPage } = await server.ssrLoadModule('/src/user/pages/change-password.jsx'));
  ({ default: ProtectedRoute } = await server.ssrLoadModule('/src/components/auth/ProtectedRoute.jsx'));
  ({ authService } = await server.ssrLoadModule('/src/services/authService.js'));
  ({ default: axiosClient } = await server.ssrLoadModule('/src/config/axiosClient.js'));
  ({ isAuthenticated } = await server.ssrLoadModule('/src/services/authz.js'));
});
after(async () => { await server?.close(); delete globalThis.__sportHubAuthSessionTest; });
beforeEach(() => {
  storage.clear();
  globalThis.localStorage = {
    getItem: key => storage.get(key) ?? null,
    setItem: (key, value) => storage.set(key, String(value)),
    removeItem: key => storage.delete(key),
  };
  globalThis.window = { location: { pathname: '/change-password', href: '' } };
  fixture = { states: [], cursor: 0, calls: [], errors: [], notices: [], effects: [] };
  fixture.useState = initial => {
    const index = fixture.cursor++;
    if (!(index in fixture.states)) fixture.states[index] = initial;
    return [fixture.states[index], value => { fixture.states[index] = value; }];
  };
  fixture.notify = (...args) => { fixture.notices.push(args); return fixture.notification; };
  globalThis.__sportHubAuthSessionTest = fixture;
  axiosClient.defaults.adapter = async config => {
    fixture.calls.push(config);
    return { status: 200, statusText: 'OK', headers: {}, config, data: { hasPassword: true } };
  };
});

function renderPassword() { fixture.cursor = 0; return PasswordPage(); }
function find(element, predicate) {
  if (!React.isValidElement(element)) return;
  if (predicate(element)) return element;
  for (const child of React.Children.toArray(element.props.children)) {
    const match = find(child, predicate);
    if (match) return match;
  }
}
async function preparePassword(oldPassword = 'Password123!', next = 'ChangedPassword123!', confirm = next) {
  renderPassword();
  fixture.effects[0]();
  await new Promise(resolve => setImmediate(resolve));
  fixture.calls.length = 0;
  const tree = renderPassword();
  find(tree, el => el.props.autoComplete === 'current-password').props.onChange({ target: { value: oldPassword } });
  const newFields = [];
  function collect(el) {
    if (!React.isValidElement(el)) return;
    if (el.props.autoComplete === 'new-password') newFields.push(el);
    React.Children.forEach(el.props.children, collect);
  }
  collect(tree);
  newFields[0].props.onChange({ target: { value: next } });
  newFields[1].props.onChange({ target: { value: confirm } });
  return find(renderPassword(), el => el.type === 'form').props.onSubmit;
}
function protectedMarkup() {
  return renderToString(React.createElement(MemoryRouter, { initialEntries: ['/profile'] },
    React.createElement(ProtectedRoute, null, React.createElement('b', null, 'PRIVATE_SENTINEL'))));
}
function signedIn() {
  const token = validToken();
  storage.set('accessToken', token);
  storage.set('user', JSON.stringify({ userId: 2 }));
  return token;
}

test('password success clears session before notification, stops bearer reuse, then redirects', async () => {
  const oldToken = signedIn();
  let closeNotice, noticeOpened;
  fixture.notification = new Promise(resolve => { closeNotice = resolve; });
  const opened = new Promise(resolve => { noticeOpened = resolve; });
  fixture.notify = (...args) => { fixture.notices.push(args); noticeOpened(); return fixture.notification; };
  const pending = (await preparePassword())({ preventDefault() {} });
  await opened;
  assert.equal(fixture.calls[0].headers.Authorization, `Bearer ${oldToken}`);
  assert.equal(localStorage.getItem('accessToken'), null);
  assert.equal(localStorage.getItem('user'), null);
  assert.equal(isAuthenticated(), false);
  assert.ok(!protectedMarkup().includes('PRIVATE_SENTINEL'));
  await axiosClient.get('/users/me');
  assert.equal(fixture.calls.at(-1).headers.Authorization, undefined);
  assert.match(fixture.notices[0][0], /thành công/);
  assert.match(fixture.notices[0][1], /đăng nhập lại/i);
  assert.equal(window.location.href, '');
  closeNotice();
  await pending;
  assert.equal(window.location.href, '/login');
});

test('password API failure preserves the existing session and shows no success notice', async () => {
  const token = signedIn();
  const submit = await preparePassword();
  axiosClient.defaults.adapter = async () => { throw { response: { status: 400, data: { message: 'Wrong old password' } } }; };
  await submit({ preventDefault() {} });
  assert.equal(localStorage.getItem('accessToken'), token);
  assert.equal(window.location.href, '');
  assert.equal(fixture.notices.length, 0);
  assert.equal(fixture.errors.length, 1);
});

test('password confirmation mismatch makes no API request and keeps session', async () => {
  const token = signedIn();
  await (await preparePassword('Password123!', 'ChangedPassword123!', 'mismatch'))({ preventDefault() {} });
  assert.equal(fixture.calls.length, 0);
  assert.equal(localStorage.getItem('accessToken'), token);
});

test('normal logout still clears session and redirects without a callback', async () => {
  signedIn();
  await authService.logout();
  assert.equal(localStorage.getItem('accessToken'), null);
  assert.equal(localStorage.getItem('user'), null);
  assert.equal(window.location.href, '/login');
});

test('logout still redirects if the notification fails', async () => {
  signedIn();
  await assert.rejects(authService.logout({ beforeRedirect: async () => { throw new Error('notification failed'); } }));
  assert.equal(localStorage.getItem('accessToken'), null);
  assert.equal(window.location.href, '/login');
});

for (const [label, token] of [
  ['missing', null], ['malformed', 'bad-token'], ['literal null', 'null'], ['literal undefined', 'undefined'],
  ['expired', jwt({ exp: Date.now() / 1000 - 60 })], ['missing expiry', jwt({ nameid: '2' })],
  ['future nbf', jwt({ exp: Date.now() / 1000 + 7200, nbf: Date.now() / 1000 + 3600 })],
]) {
  test(`ProtectedRoute never renders protected content for ${label} token`, () => {
    if (token !== null) storage.set('accessToken', token);
    assert.ok(!protectedMarkup().includes('PRIVATE_SENTINEL'));
  });
}

test('ProtectedRoute redirects invalid session to login and retains the requested location', () => {
  fixture.inspectLocation = true;
  fixture.location = { pathname: '/profile', search: '?tab=account' };
  const redirect = ProtectedRoute({ children: React.createElement('b', null, 'PRIVATE_SENTINEL') });
  assert.equal(redirect.props.to, '/login');
  assert.equal(redirect.props.replace, true);
  assert.deepEqual(redirect.props.state.from, fixture.location);
});

test('ProtectedRoute still renders protected content for a valid unexpired token', () => {
  signedIn();
  assert.ok(protectedMarkup().includes('PRIVATE_SENTINEL'));
});
