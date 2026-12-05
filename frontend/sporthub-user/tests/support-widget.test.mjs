import test, { beforeEach, afterEach } from 'node:test';
import assert from 'node:assert/strict';
import React, { act } from 'react';
import { readFileSync } from 'node:fs';
import { loadComponent, render, element, icons } from './helpers/render-component.mjs';
import * as contract from '../src/services/support-chat/support-contract.js';

let storage, calls, overrides, ui, changeOpen, commits, realtimeCallback;
const originalStorage = Object.getOwnPropertyDescriptor(globalThis, 'localStorage');
const auth = { getAuthClaims: () => ({ isAuthenticated: !!storage.get('accessToken'), roles: ['USER'], username: 'customer' }) };
const user = { id: 100, username: 'customer', roles: ['USER'], fullName: null, avatarUrl: null };
const conversation = (id = 10, extra = {}) => ({ id, customer: user, assignedStaff: null, subject: 'Topic ' + id,
  status: 'OPEN', createdAt: '2026-11-25T00:00:00Z', updatedAt: '2026-11-25T00:00:00Z', version: 4, ...extra });
const message = (id = 20, conversationId = 10, content = 'private message') => ({ id, conversationId, sender: user, content,
  sentAt: '2026-11-25T00:00:00Z', messageType: 'TEXT', editedAt: null });
const page = (content = [], number = 0, size = 10, total = content.length) => ({ content, number, size, totalElements: total,
  totalPages: Math.ceil(total / size), numberOfElements: content.length, first: number === 0,
  last: number >= Math.ceil(total / size) - 1, empty: !content.length });
const service = {};
for (const name of ['getMyConversations', 'getConversation', 'getMessages', 'createConversation', 'sendMessage']) {
  service[name] = async (...args) => {
    calls.push({ name, args });
    if (overrides[name]) return overrides[name](...args);
    if (name === 'getMyConversations') return page([conversation()], args[0].page);
    if (name === 'getConversation') return conversation(args[0]);
    if (name === 'getMessages') return page([message(20, args[0])], args[1].page, 30);
    if (name === 'createConversation') return conversation(456, { version: 0 });
    return { conversation: conversation(args[0], { version: 17 }), message: message(21, args[0], args[1].content) };
  };
}
const Link = ({ to, children, ...props }) => element('a', { ...props, href: to }, children);
const avatar = loadComponent('components/ui/user-avatar.jsx', {});
const supportUI = loadComponent('components/support/support-ui.jsx', { './support-chat.css': {}, '@/components/ui/user-avatar': avatar });
const { SupportWidget } = loadComponent('user/components/support-widget.jsx', {
  '@/services/support-chat/support-realtime': { subscribeSupportRealtime: (_session, callback) => { realtimeCallback = callback; return () => { realtimeCallback = null; }; } },
  '@/components/support/support-ui': supportUI,
  'react-router-dom': { Link }, '@/services/authz': auth,
  '@/services/support-chat/customerChatService': service, '@/services/support-chat/support-contract': contract,
});
const { UserFooter } = loadComponent('user/components/user-footer.jsx', { 'react-router-dom': { Link }, 'lucide-react': icons });
let navigations;
const { UserLayout } = loadComponent('user/components/user-layout.jsx', {
  '@/components/ui/user-avatar': () => element('span', null, 'avatar'),
  'react-router-dom': { Link, useLocation: () => ({ pathname: '/' }), useNavigate: () => path => navigations.push(path) },
  'lucide-react': icons, '@/services/utils': { cn: (...args) => args.filter(Boolean).join(' ') },
  'jwt-decode': { jwtDecode: () => ({}) }, '@/services/authz': auth,
  '@/services/season-contract': { canManageSeasons: () => false },
  '@/config/axiosClient': { get: async () => ({ data: user }) },
  '@/services/teamService': { myInvitations: async () => ({ data: { totalItems: 0 } }) },
  './user-footer': { UserFooter }, './support-widget': { SupportWidget },
  '@/hooks/use-drawer-focus': { useDrawerFocus: () => ({ openerRef: null, panelRef: null }) },
});
function Fixture({ initiallyOpen = true }) {
  const [open, setOpen] = React.useState(initiallyOpen); changeOpen = setOpen;
  return element(React.Profiler, { id: 'privacy-boundary', onRender: () => {
    commits.push({ session: storage.get('accessToken'), text: document.body.textContent,
      drafts: [...document.querySelectorAll('input,textarea')].map(node => node.value).join('|') });
  } }, element(SupportWidget, { open, onClose: () => setOpen(false) }));
}
beforeEach(() => {
  storage = new Map([['accessToken', 'test-session-a']]); calls = []; overrides = {}; navigations = []; commits = [];
  Object.defineProperty(globalThis, 'localStorage', { configurable: true, value: {
    getItem: key => storage.get(key) ?? null, setItem: (key, value) => storage.set(key, String(value)), removeItem: key => storage.delete(key),
  } });
});
afterEach(async () => {
  if (ui) { await ui.cleanup(); ui = null; }
  if (originalStorage) Object.defineProperty(globalThis, 'localStorage', originalStorage); else delete globalThis.localStorage;
});
async function mount(Component = Fixture, props) {
  ui = await render(Component, props);
  ui.window.matchMedia ??= () => ({ matches: false, addEventListener() {}, removeEventListener() {} });
  await ui.flush(); return ui;
}
const text = () => ui.container.textContent;
const buttons = () => [...ui.container.querySelectorAll('button')];
async function click(label) { const target = buttons().find(item => item.textContent.trim() === label); assert.ok(target, label); await ui.event(target, 'click'); await ui.flush(); }
async function fill(label, value) {
  const target = ui.container.querySelector(`[aria-label="${label}"]`); assert.ok(target, label);
  const prototype = target.tagName === 'TEXTAREA' ? ui.window.HTMLTextAreaElement.prototype : ui.window.HTMLInputElement.prototype;
  Object.getOwnPropertyDescriptor(prototype, 'value').set.call(target, value); await ui.event(target, 'input');
  // React's delegated input plumbing is installed before this JSDOM document in native-node tests.
  // Use the actual host React onChange handler, without copying widget logic.
  const key = Object.keys(target).find(key => key.startsWith('__reactProps'));
  await act(async () => target[key].onChange({ target: { value } }));
}
async function submit() { await ui.event(ui.container.querySelector('form'), 'submit'); await ui.flush(); }
async function select(id = 10) {
  const target = buttons().find(item => item.querySelector('span')?.textContent === '#' + id + ' — Topic ' + id);
  assert.ok(target, 'conversation ' + id); await ui.event(target, 'click'); await ui.flush();
}
async function composeCreate() { await click('Yêu cầu mới'); await fill('Chủ đề', ' New topic '); await fill('Tin nhắn đầu tiên', ' Initial text '); }
const sent = name => calls.filter(call => call.name === name);
const fault = (status, outcomeUnknown = false) => Object.assign(new Error('<script>RAW_SQL_PASSWORD</script>'), { status, outcomeUnknown });
function deferred() { let resolve, reject; const promise = new Promise((yes, no) => { resolve = yes; reject = no; }); return { promise, resolve, reject }; }

test('A1 closed widget never fetches', async () => { await mount(Fixture, { initiallyOpen: false }); assert.equal(calls.length, 0); });

async function subjectKey(key) {
  const input = ui.container.querySelector('[aria-label="Chủ đề"]');
  await act(async () => { input.focus(); input.dispatchEvent(new window.KeyboardEvent('keydown', { key, bubbles: true, cancelable: true })); });
}
test('subject picker has no native datalist, tooltip or spellcheck popup', async () => {
  await mount(); await click('Yêu cầu mới'); const input = ui.container.querySelector('[aria-label="Chủ đề"]');
  assert.equal(input.value, 'Đặt sân'); assert.equal(input.getAttribute('spellcheck'), 'false');
  assert.equal(input.getAttribute('autocomplete'), 'off'); assert.equal(input.hasAttribute('list'), false);
  assert.equal(ui.container.querySelector('datalist,[role="tooltip"]'), null);
  assert.equal(input.getAttribute('aria-expanded'), 'false'); assert.equal(ui.container.querySelector('[role="listbox"]'), null);
});
test('subject picker opens branded list only on explicit selection and keeps actual selection', async () => {
  await mount(); await click('Yêu cầu mới'); await ui.event(ui.container.querySelector('[aria-label="Chọn chủ đề"]'), 'click');
  const list = ui.container.querySelector('[aria-label="Các chủ đề hỗ trợ"]'); assert.ok(list.classList.contains('support-subject-options'));
  assert.equal(list.querySelectorAll('[role="option"]').length, 5);
  await ui.event([...list.children].find(node => node.textContent.includes('Thanh toán')), 'click'); await ui.flush();
  const input = ui.container.querySelector('[aria-label="Chủ đề"]'); assert.equal(input.value, 'Thanh toán');
  assert.equal(input.getAttribute('aria-expanded'), 'false'); assert.equal(document.activeElement, input);
  assert.equal(sent('createConversation').length, 0);
});
test('subject picker Arrow Down/Up Home/End and Enter select without submitting', async () => {
  await mount(); await click('Yêu cầu mới'); await subjectKey('ArrowDown'); await subjectKey('ArrowDown');
  const input = ui.container.querySelector('[aria-label="Chủ đề"]');
  assert.equal(document.getElementById(input.getAttribute('aria-activedescendant')).textContent, 'Thanh toán');
  await subjectKey('ArrowUp'); await subjectKey('End'); await subjectKey('Home'); await subjectKey('ArrowDown'); await subjectKey('Enter');
  assert.equal(input.value, 'Thanh toán'); assert.equal(input.getAttribute('aria-expanded'), 'false'); assert.equal(sent('createConversation').length, 0);
});
test('subject picker Escape and Tab dismiss without changing selection or trapping focus', async () => {
  await mount(); await click('Yêu cầu mới'); await subjectKey('ArrowDown'); await subjectKey('End'); await subjectKey('Escape');
  const input = ui.container.querySelector('[aria-label="Chủ đề"]'); assert.equal(input.value, 'Đặt sân');
  assert.equal(input.getAttribute('aria-expanded'), 'false'); await subjectKey('ArrowDown'); await subjectKey('Tab');
  assert.equal(input.getAttribute('aria-expanded'), 'false'); assert.equal(sent('createConversation').length, 0);
});
test('subject picker preserves custom subjects and selected value in canonical create request', async () => {
  await mount(); await click('Yêu cầu mới'); await ui.event(ui.container.querySelector('[aria-label="Chọn chủ đề"]'), 'click');
  await ui.event([...ui.container.querySelectorAll('[role="option"]')].find(node => node.textContent.includes('Tài khoản')), 'click');
  await fill('Tin nhắn đầu tiên', 'Need account help'); await submit();
  assert.equal(sent('createConversation')[0].args[0].subject, 'Tài khoản');
});
test('subject picker panel is width-bound and viewport-height bounded using existing design tokens', () => {
  const css = readFileSync(new URL('../src/components/support/support-chat.css', import.meta.url), 'utf8');
  assert.match(css, /\.support-subject-options\{[^}]*left:0;right:0;[^}]*max-height:min\(180px,25dvh\);overflow:auto/);
  assert.match(css, /\.support-subject-options\{[^}]*var\(--popover,var\(--card\)\)/);
  assert.match(css, /\.support-subject-options>\[role=option\][^}]*var\(--primary\)/);
});

test('realtime customer refreshes actual widget via GET and preserves an unsent draft', async () => {
  await mount(); await select(); await fill('Nội dung trả lời', 'keep my draft');
  overrides.getConversation = id => conversation(id, { version: 8 });
  overrides.getMessages = (id, options) => page([message(25, id, 'live REST result')], options.page, options.size);
  await act(async () => { await realtimeCallback({ type: 'message', conversationId: 10, messageId: 25 }); }); await ui.flush();
  assert.match(text(), /live REST result/); assert.equal(ui.container.querySelector('[aria-label="Nội dung trả lời"]').value, 'keep my draft');
  assert.equal(sent('sendMessage').length, 0); await submit(); assert.equal(sent('sendMessage')[0].args[1].expectedVersion, 8);
});
test('realtime customer unknown outcome defers GET reconciliation and never replays POST', async () => {
  await mount(); await select(); await fill('Nội dung trả lời', 'uncertain'); overrides.sendMessage = () => { throw fault(503, true); }; await submit();
  const reads = sent('getConversation').length;
  await act(async () => { await realtimeCallback({ type: 'resync' }); }); await ui.flush();
  assert.equal(sent('getConversation').length, reads); assert.equal(sent('sendMessage').length, 1);
});
test('realtime closed widget accumulates session unread without fetching protected messages', async () => {
  await mount(Fixture, { initiallyOpen: false });
  await act(async () => { await realtimeCallback({ type: 'message', conversationId: 10, messageId: 25 }); });
  assert.equal(calls.length, 0); assert.equal(ui.container.querySelector('[aria-label="Tin nhắn hỗ trợ chưa đọc"]').textContent, '1');
  storage.set('accessToken', 'B'); await act(async () => window.dispatchEvent(new window.Event('storage'))); await ui.flush();
  assert.equal(ui.container.querySelector('[aria-label="Tin nhắn hỗ trợ chưa đọc"]'), null);
});
test('realtime old customer callback is inert immediately after credential switch', async () => {
  await mount(); const old = realtimeCallback, before = calls.length; storage.set('accessToken', 'B');
  await act(async () => { await old({ type: 'resync' }); }); assert.equal(calls.length, before);
});
test('realtime customer 403 clears server data and suppresses subsequent hints', async () => {
  await mount(); await select(); overrides.getConversation = () => { throw fault(403); };
  await act(async () => { await realtimeCallback({ type: 'message', conversationId: 10, messageId: 25 }); }); await ui.flush();
  assert.doesNotMatch(text(), /private message/); const before = calls.length;
  await act(async () => { await realtimeCallback({ type: 'message', conversationId: 10, messageId: 26 }); });
  assert.equal(calls.length, before); assert.equal(ui.container.querySelector('[aria-label="Tin nhắn chưa đọc"]'), null);
});
test('A1 unauthenticated open widget requires login without protected calls', async () => { storage.clear(); await mount(); assert.match(text(), /đăng nhập/); assert.equal(calls.length, 0); });
test('A1 loading then empty list without fake conversations', async () => {
  const gate = deferred(); overrides.getMyConversations = () => gate.promise; await mount(); assert.match(text(), /Đang tải/);
  await act(async () => gate.resolve(page())); assert.match(text(), /Chưa có yêu cầu/); assert.doesNotMatch(text(), /staff_thuy|Trực tuyến/);
});
test('A1 list uses canonical bounded paging, nullable metadata and server values', async () => {
  overrides.getMyConversations = ({ page: number }) => page([conversation(number ? 11 : 10)], number, 10, 12);
  await mount(); assert.match(text(), /Chưa phân công/); assert.match(text(), /12 yêu cầu/);
  await click('Trang sau'); assert.equal(sent('getMyConversations')[1].args[0].page, 1);
  assert.equal(sent('getMyConversations')[0].args[0].size, 10); assert.ok(sent('getMyConversations')[0].args[0].signal instanceof AbortSignal);
  assert.match(text(), /#11/); await click('Trang trước'); assert.match(text(), /#10/);
});
test('A1 selection loads detail before bounded messages and shows server sender text', async () => {
  await mount(); await select(); assert.deepEqual(calls.map(call => call.name), ['getMyConversations', 'getConversation', 'getMessages']);
  assert.equal(sent('getMessages')[0].args[0], 10); assert.equal(sent('getMessages')[0].args[1].size, 30);
  assert.match(text(), /private message/); assert.match(text(), /customer/);
});
test('A1 messages reverse only the bounded DESC page; older pages replace rather than concatenate', async () => {
  overrides.getMessages = (id, { page: number }) => page(number ? [message(18, id, 'older')] : [message(22, id, 'newest'), message(21, id, 'earlier')], number, 30, 31);
  await mount(); await select(); assert.deepEqual([...ui.container.querySelectorAll('[data-message-id]')].map(node => node.textContent.includes('newest')), [false, true]);
  await click('Tin cũ hơn'); assert.equal(sent('getMessages')[1].args[1].page, 1); assert.match(text(), /older/); assert.doesNotMatch(text(), /newest/);
});
test('A1 safe React text rendering does not execute message HTML', async () => {
  overrides.getMessages = id => page([message(20, id, '<img src=x onerror=alert(1)>')], 0, 30);
  await mount(); await select(); assert.match(text(), /<img/); assert.equal(ui.container.querySelector('article img'), null);
});
for (const field of ['Chủ đề', 'Tin nhắn đầu tiên']) for (const value of ['', ' ', 'x'.repeat(field === 'Chủ đề' ? 201 : 10001)]) {
  test('A1 create validation ' + field + ' length=' + value.length, async () => {
    await mount(); await composeCreate(); await fill(field, value); await submit(); assert.equal(sent('createConversation').length, 0); assert.match(text(), /không hợp lệ/);
  });
}
test('A1 create sends only subject/message, follows server ID 456 and never fabricates a message', async () => {
  await mount(); await composeCreate(); await submit(); assert.deepEqual(sent('createConversation')[0].args, [{ subject: 'New topic', initialMessage: 'Initial text' }]);
  assert.equal(sent('getConversation').at(-1).args[0], 456); assert.equal(sent('getMessages').at(-1).args[0], 456);
  assert.equal(sent('createConversation').length, 1); assert.doesNotMatch(text(), /staff_hotline|đã tiếp nhận/);
});
for (const kind of ['create', 'reply']) test('A1 synchronous double submit guard: ' + kind, async () => {
  const gate = deferred(); overrides[kind === 'create' ? 'createConversation' : 'sendMessage'] = () => gate.promise;
  await mount(); if (kind === 'create') await composeCreate(); else { await select(); await fill('Nội dung trả lời', 'reply'); }
  const form = ui.container.querySelector('form');
  await act(async () => { form.dispatchEvent(new ui.window.Event('submit', { bubbles: true, cancelable: true })); form.dispatchEvent(new ui.window.Event('submit', { bubbles: true, cancelable: true })); });
  assert.equal(sent(kind === 'create' ? 'createConversation' : 'sendMessage').length, 1);
  assert.ok(buttons().find(item => item.type === 'submit').disabled);
  await act(async () => gate.resolve(kind === 'create' ? conversation(456, { version: 0 }) : { message: message(21), conversation: conversation(10, { version: 37 }) }));
});
test('A1 reply uses exact Version and response envelope, no local increment or duplicate insertion', async () => {
  await mount(); await select(); await fill('Nội dung trả lời', ' First '); await submit();
  assert.deepEqual(sent('sendMessage')[0].args, [10, { content: 'First', expectedVersion: 4 }]);
  assert.equal(ui.container.querySelectorAll('[data-message-id="21"]').length, 1);
  await fill('Nội dung trả lời', 'Second'); await submit(); assert.equal(sent('sendMessage')[1].args[1].expectedVersion, 17);
  assert.equal(ui.container.querySelectorAll('[data-message-id="21"]').length, 1);
});
test('A1 RESOLVED reply reflects server OPEN state and Version', async () => {
  overrides.getConversation = () => conversation(10, { status: 'RESOLVED', version: 9 }); await mount(); await select(); assert.match(text(), /Đã xử lý/);
  await fill('Nội dung trả lời', 'again'); await submit(); assert.match(text(), /Đang mở/); assert.equal(sent('sendMessage')[0].args[1].expectedVersion, 9);
});
test('A1 CLOSED conversation has no reply composer', async () => {
  overrides.getConversation = () => conversation(10, { status: 'CLOSED' }); await mount(); await select(); assert.equal(ui.container.querySelector('form'), null); assert.match(text(), /đã đóng/);
});
for (const version of [undefined, -1, '4', Number.MAX_SAFE_INTEGER + 1]) test('A1 unsafe detail Version cannot be submitted: ' + String(version), async () => {
  overrides.getConversation = () => conversation(10, { version }); await mount(); await select(); await fill('Nội dung trả lời', 'reply'); await submit(); assert.equal(sent('sendMessage').length, 0);
});
for (const status of [400, 401, 403, 404, 409, 503]) test('A1 reply error ' + status + ' preserves correct privacy/recovery boundary', async () => {
  overrides.sendMessage = () => { throw fault(status, status === 503); }; await mount(); await select(); await fill('Nội dung trả lời', 'unsent'); await submit();
  assert.doesNotMatch(text(), /RAW_SQL|PASSWORD|<script>/); assert.equal(sent('sendMessage').length, 1);
  if ([401, 403, 404].includes(status)) assert.doesNotMatch(text(), /private message/);
  if ([400, 409, 503].includes(status)) assert.equal(ui.container.querySelector('[aria-label="Nội dung trả lời"]').value, 'unsent');
  if (status === 409) { assert.equal(sent('getConversation').length, 2); assert.equal(sent('getMessages').length, 2); }
  if (status === 503) assert.match(text(), /Chưa xác nhận/);
});
for (const status of [401, 403, 404]) test('A1 detail error ' + status + ' clears protected context', async () => {
  overrides.getConversation = () => { throw fault(status); }; await mount(); await select(); assert.equal(sent('getMessages').length, 0); assert.doesNotMatch(text(), /private message/);
});
for (const code of ['NETWORK_ERROR', 'CANCELED', 'INVALID_RESPONSE']) test('A1 uncertain create ' + code + ' retains draft and never auto replays', async () => {
  overrides.createConversation = () => { throw Object.assign(fault(undefined, true), { code }); }; await mount(); await composeCreate(); await submit();
  assert.equal(ui.container.querySelector('[aria-label="Chủ đề"]').value, ' New topic '); assert.equal(ui.container.querySelector('[aria-label="Tin nhắn đầu tiên"]').value, ' Initial text ');
  await submit(); assert.equal(sent('createConversation').length, 1); await click('Tải lại để đối soát');
  assert.equal(sent('createConversation').length, 1); assert.match(text(), /khóa chống tạo trùng/); assert.match(text(), /Bản nháp/);
  assert.ok(buttons().find(node => node.textContent.includes('Tôi đã kiểm tra')));
});
test('A1 generic create 409 refreshes list only and preserves create draft', async () => {
  overrides.createConversation = () => { throw fault(409); }; await mount(); await composeCreate(); await submit();
  assert.equal(sent('getMyConversations').length, 2); assert.equal(sent('getConversation').length, 0); assert.equal(sent('createConversation').length, 1);
  await click('Yêu cầu mới'); assert.equal(ui.container.querySelector('[aria-label="Chủ đề"]').value, ' New topic ');
});
test('A1 selection generation prevents late conversation A from contaminating B', async () => {
  const gate = deferred(); overrides.getMyConversations = () => page([conversation(10), conversation(11)]);
  overrides.getConversation = id => id === 10 ? gate.promise : conversation(id);
  await mount(); await select(10); await click('Danh sách'); await select(11);
  const oldSignal = sent('getConversation')[0].args[1].signal; assert.equal(oldSignal.aborted, true);
  await act(async () => gate.resolve(conversation(10))); assert.match(text(), /#11/); assert.doesNotMatch(text(), /#10/);
  assert.equal(sent('getMessages').filter(call => call.args[0] === 10).length, 0);
});
test('A1 close aborts read and ignores even a valid late response after reopening', async () => {
  const gate = deferred(); overrides.getMyConversations = () => gate.promise; await mount(); const signal = sent('getMyConversations')[0].args[0].signal;
  await click('Đóng'); assert.equal(signal.aborted, true); overrides.getMyConversations = () => page(); await act(async () => changeOpen(true));
  await act(async () => gate.resolve(page([conversation(99)]))); assert.doesNotMatch(text(), /#99/); assert.match(text(), /Chưa có yêu cầu/);
});
test('A1 unmount aborts in-flight reads', async () => { const gate = deferred(); overrides.getMyConversations = () => gate.promise; await mount(); const signal = calls[0].args[0].signal; await ui.cleanup(); ui = null; assert.equal(signal.aborted, true); });
for (const next of [null, 'test-session-b']) test('A1 logout/identity change clears private messages and drafts: ' + next, async () => {
  await mount(); await select(); await fill('Nội dung trả lời', 'sensitive draft'); if (next) storage.set('accessToken', next); else storage.clear();
  overrides.getMyConversations = () => page(); await ui.event(ui.window, 'storage'); assert.doesNotMatch(text(), /private message|sensitive draft/);
  assert.equal(ui.container.querySelector('[aria-label="Nội dung trả lời"]'), null);
});
test('A1 late read after logout cannot repopulate UI even before storage event', async () => {
  const gate = deferred(); overrides.getMessages = () => gate.promise; await mount(); await select(); storage.clear();
  await act(async () => gate.resolve(page([message()], 0, 30))); assert.doesNotMatch(text(), /private message/);
  await ui.event(ui.window, 'storage'); assert.match(text(), /đăng nhập/);
});
test('A1 pending mutation closed then reopened requires reconciliation and ignores old success', async () => {
  const gate = deferred(); overrides.sendMessage = () => gate.promise; await mount(); await select(); await fill('Nội dung trả lời', 'keep me');
  await submit(); await click('Đóng'); await act(async () => changeOpen(true));
  await act(async () => gate.resolve({ conversation: conversation(10, { version: 888 }), message: message(999, 10, 'late old response') }));
  assert.doesNotMatch(text(), /late old response/); assert.match(text(), /Chưa xác nhận/); assert.equal(sent('sendMessage').length, 1);
});
test('A1 late mutation after account change cannot contaminate new session', async () => {
  const gate = deferred(); overrides.sendMessage = () => gate.promise; await mount(); await select(); await fill('Nội dung trả lời', 'old draft'); await submit();
  storage.set('accessToken', 'test-session-b'); overrides.getMyConversations = () => page(); await ui.event(ui.window, 'storage');
  await act(async () => gate.resolve({ conversation: conversation(10), message: message(999, 10, 'old private success') }));
  assert.doesNotMatch(text(), /old private success|old draft|Chưa xác nhận/);
});
test('A1 footer replaces broken route with explicit callback; other links preserved', async () => {
  let opened = 0; await mount(UserFooter, { onOpenSupport: () => opened++ }); await click('Liên hệ hỗ trợ'); assert.equal(opened, 1);
  assert.equal(ui.container.querySelector('[href="/chat-support"]'), null); assert.ok(ui.container.querySelector('[href="/venues"]')); assert.ok(ui.container.querySelector('[href="/my-bookings"]'));
});
test('A1 actual UserLayout footer and floating button open/close the actual widget', async () => {
  // UserLayout's unrelated responsive effect needs matchMedia before its first effect.
  const LayoutFixture = () => { window.matchMedia ??= () => ({ matches: false, addEventListener() {}, removeEventListener() {} }); return element(UserLayout, null, element('p', null, 'main preserved')); };
  await mount(LayoutFixture); assert.equal(calls.length, 0); await click('Liên hệ hỗ trợ'); assert.equal(sent('getMyConversations').length, 1);
  assert.match(text(), /main preserved/); await click('Đóng'); assert.equal(ui.container.querySelector('[aria-label="SportHub Support"]'), null);
  await ui.event(ui.container.querySelector('[title="Chat hỗ trợ nhanh"]'), 'click'); assert.ok(ui.container.querySelector('[aria-label="SportHub Support"]'));
});
test('A1 unauthenticated layout footer navigates to existing login and never fetches', async () => {
  storage.clear(); const LayoutFixture = () => { window.matchMedia ??= () => ({ matches: false, addEventListener() {}, removeEventListener() {} }); return element(UserLayout); };
  await mount(LayoutFixture); await click('Liên hệ hỗ trợ'); assert.deepEqual(navigations, ['/login']); assert.equal(calls.length, 0);
});
test('A1 source scope contains no active mock, direct transport, fabricated IDs or unsafe HTML', () => {
  const source = readFileSync(new URL('../src/user/components/support-widget.jsx', import.meta.url), 'utf8');
  const layout = readFileSync(new URL('../src/user/components/user-layout.jsx', import.meta.url), 'utf8');
  assert.doesNotMatch(source, /dangerouslySetInnerHTML|axios|fetch\(|Date\.now|version\s*\+|setTimeout|\/customer\/conversations|reopenConversation/);
  assert.doesNotMatch(layout, /mockMessagesDb|staff_hotline|supportConversations|handleSendWidgetMsg/);
});
test('A1 list failure is sanitized and never replaced with mock data', async () => {
  overrides.getMyConversations = () => { throw fault(503); }; await mount();
  assert.match(text(), /Không thể xác nhận/); assert.doesNotMatch(text(), /RAW_SQL|Topic|private message/);
  assert.equal(sent('getMyConversations').length, 1);
});
test('A1 400 create preserves both fields without automatic retry', async () => {
  overrides.createConversation = () => { throw fault(400); }; await mount(); await composeCreate(); await submit();
  assert.equal(ui.container.querySelector('[aria-label="Chủ đề"]').value, ' New topic ');
  assert.equal(ui.container.querySelector('[aria-label="Tin nhắn đầu tiên"]').value, ' Initial text ');
  assert.equal(sent('createConversation').length, 1);
});
for (const value of ['', ' ', 'x'.repeat(10001)]) test('A1 invalid reply text length=' + value.length + ' never invokes service', async () => {
  await mount(); await select(); await fill('Nội dung trả lời', value); await submit(); assert.equal(sent('sendMessage').length, 0);
});
test('A1 created Version zero remains a valid server token for first reply', async () => {
  overrides.getConversation = id => conversation(id, { version: 0 }); await mount(); await composeCreate(); await submit();
  await fill('Nội dung trả lời', 'followup'); await submit(); assert.deepEqual(sent('sendMessage')[0].args, [456, { content: 'followup', expectedVersion: 0 }]);
});
test('A1 unknown reply requires successful read reconciliation AND deliberate acknowledgement', async () => {
  overrides.sendMessage = () => { throw fault(503, true); }; await mount(); await select(); await fill('Nội dung trả lời', 'unsent'); await submit();
  await submit(); assert.equal(sent('sendMessage').length, 1); await click('Tải lại để đối soát');
  await submit(); assert.equal(sent('sendMessage').length, 1); assert.equal(ui.container.querySelector('[aria-label="Nội dung trả lời"]').value, 'unsent');
  await click('Tôi đã kiểm tra, cho phép gửi tiếp'); assert.equal(sent('sendMessage').length, 1);
  overrides.sendMessage = (id, payload) => ({ conversation: conversation(id, { version: 22 }), message: message(44, id, payload.content) });
  await submit(); assert.equal(sent('sendMessage').length, 2); assert.match(text(), /unsent/);
});
test('A1 reply from older page preserves confirmed envelope separately; explicit refresh loads page zero', async () => {
  overrides.getMessages = (id, { page: number }) => page([message(number ? 18 : 20, id)], number, 30, 31);
  await mount(); await select(); await click('Tin cũ hơn'); await fill('Nội dung trả lời', 'reply'); await submit();
  assert.equal(sent('getMessages').length, 2);
  assert.ok(ui.container.querySelector('[aria-label="Tin nhắn vừa gửi"] [data-message-id="21"]'));
  assert.ok(ui.container.querySelector('[data-message-id="18"]'));
  await fill('Nội dung trả lời', 'another'); await submit(); assert.equal(sent('sendMessage').at(-1).args[1].expectedVersion, 17);
  await click('Tải trang tin mới nhất');
  assert.equal(sent('getMessages').at(-1).args[1].page, 0); assert.equal(ui.container.querySelector('[data-message-id="18"]'), null);
});
test('A1 401 blocks further protected reads for the same rejected session', async () => {
  overrides.sendMessage = () => { throw fault(401); }; await mount(); await select(); await fill('Nội dung trả lời', 'secret'); await submit();
  const count = calls.length; await click('Đóng'); await act(async () => changeOpen(true)); assert.equal(calls.length, count); assert.match(text(), /đăng nhập/);
});
test('A1 unknown outcome locks the old submit handler synchronously before React rerenders', async () => {
  overrides.createConversation = () => { throw fault(503, true); };
  await mount(); await composeCreate();
  const form = ui.container.querySelector('form');
  const propsKey = Object.keys(form).find(key => key.startsWith('__reactProps'));
  const submitHandler = form[propsKey].onSubmit;
  await act(async () => {
    await submitHandler({ preventDefault() {} });
    await submitHandler({ preventDefault() {} });
  });
  assert.equal(sent('createConversation').length, 1);
});
for (const viaLogout of [false, true]) test('R1 every commit excludes previous-session content before passive cleanup; logout=' + viaLogout, async () => {
  await mount(); await select(); await fill('Nội dung trả lời', 'account A secret draft'); commits = [];
  overrides.getMyConversations = () => new Promise(() => {});
  if (viaLogout) { storage.clear(); await ui.event(ui.window, 'storage'); }
  storage.set('accessToken', 'test-session-b'); await ui.event(ui.window, 'storage');
  assert.ok(commits.some(item => item.session === 'test-session-b'));
  for (const item of commits.filter(item => item.session === 'test-session-b'))
    assert.doesNotMatch(item.text + item.drafts, /private message|account A secret draft|Topic 10/);
});

test('UI customer history search keeps server pagination metadata intact', async () => {
  overrides.getMyConversations = () => page([conversation(10), conversation(11, { subject: 'Thanh toán' })]);
  await mount(); await fill('Tìm yêu cầu trong trang', 'Thanh toán');
  assert.doesNotMatch(text(), /Topic 10/); assert.match(text(), /Thanh toán/); assert.match(text(), /2 yêu cầu/); assert.equal(sent('getMyConversations').length, 1);
});
test('UI customer history dropdown exposes searchable session-owned history', async () => {
  await mount(); await select(); const toggle = ui.container.querySelector('[aria-controls="support-history-options"]');
  await ui.event(toggle, 'click'); await ui.flush(); assert.equal(toggle.getAttribute('aria-expanded'), 'true');
  assert.ok(ui.container.querySelector('[aria-label="Tìm lịch sử trong trang"]')); assert.match(ui.container.querySelector('#support-history-options').textContent, /Topic 10/);
});
test('UI customer quick reply edits a draft and never sends automatically', async () => {
  await mount(); await select(); await click('Thanh toán');
  assert.match(ui.container.querySelector('[aria-label="Nội dung trả lời"]').value, /thanh toán/); assert.equal(sent('sendMessage').length, 0);
});
test('UI customer message sides use conversation customer identity', async () => {
  await mount(); await select(); assert.ok(ui.container.querySelector('[data-message-id="20"]').classList.contains('support-message-own'));
});
test('UI customer detailed title stays within existing canonical subject field', async () => {
  await mount(); await composeCreate(); await fill('Tiêu đề chi tiết yêu cầu', 'Chi tiết'); await submit();
  assert.equal(sent('createConversation').length, 1); assert.ok(sent('createConversation')[0].args[0].subject.endsWith(' — Chi tiết'));
  assert.deepEqual(Object.keys(sent('createConversation')[0].args[0]).sort(), ['initialMessage', 'subject']);
});
