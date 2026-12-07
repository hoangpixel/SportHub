import test, { beforeEach, afterEach } from 'node:test';
import assert from 'node:assert/strict';
import React, { act } from 'react';
import { readFileSync } from 'node:fs';
import { element, loadComponent, render } from './helpers/render-component.mjs';
import * as contract from '../src/services/support-chat/support-contract.js';

let storage, claims, calls, overrides, ui, commits, realtimeCallback;
const customer = { id: 100, username: 'customer', fullName: null, avatarUrl: null, roles: ['USER'] };
const operator = { ...customer, id: 7, username: 'operator', roles: ['STAFF'] };
const conversation = (id = 10, extra = {}) => ({ id, subject: 'Topic ' + id, customer, assignedStaff: null,
  status: 'OPEN', venueId: null, tournamentId: null, createdAt: '2026-11-26T00:00:00Z', updatedAt: '2026-11-26T00:00:00Z', version: 4, ...extra });
const message = (id = 20, conversationId = 10, content = 'private customer text') => ({ id, conversationId, sender: customer,
  content, sentAt: '2026-11-26T00:00:00Z', editedAt: null, messageType: 'TEXT' });
const page = (content = [], number = 0, size = 10, total = content.length) => ({ content, number, size, totalElements: total,
  totalPages: Math.ceil(total / size), numberOfElements: content.length, first: number === 0, last: number >= Math.ceil(total / size) - 1, empty: !content.length });
const service = {};
for (const name of ['getConversations', 'getConversation', 'getMessages', 'sendMessage', 'assignConversation', 'updateConversationStatus', 'searchCustomers', 'contactVenues', 'createConversation']) service[name] = async (...args) => {
  calls.push({ name, args }); if (overrides[name]) return overrides[name](...args);
  if (name === 'contactVenues') return { requiresVenue: false, venues: [] };
  if (name === 'searchCustomers') return page([customer], args[0].page, 8);
  if (name === 'createConversation') return conversation(456, { version: 0, assignedStaff: operator });
  if (name === 'getConversations') return page([conversation()], args[0].page);
  if (name === 'getConversation') return conversation(args[0]);
  if (name === 'getMessages') return page([message(20, args[0])], args[1].page, 30);
  if (name === 'sendMessage') return { conversation: conversation(args[0], { version: 21, assignedStaff: operator }), message: { ...message(30, args[0], args[1].content), sender: operator } };
  if (name === 'assignConversation') return conversation(args[0], { version: 18, assignedStaff: operator });
  return conversation(args[0], { version: 29, status: args[1].status });
};
const auth = { getAuthClaims: () => ({ ...claims, isAuthenticated: !!storage.get('accessToken') && claims.isAuthenticated }) };
const supportUI = loadComponent('components/support/support-ui.jsx', { './support-chat.css': {} });
const { default: MessagesPage } = loadComponent('admin/pages/messages.jsx', {
  '@/services/support-chat/support-realtime': { subscribeSupportRealtime: (_session, callback) => { realtimeCallback = callback; return () => { realtimeCallback = null; }; } },
  '@/components/support/support-ui': supportUI,
  'react-router-dom': { Link: ({ to, children }) => element('a', { href: to }, children) },
  '@/components/shared': { PageHeader: ({ title, description }) => element('header', null, title, description) },
  '@/services/authz': auth, '@/services/support-chat/staffChatService': service, '@/services/support-chat/support-contract': contract,
});
function Fixture() {
  return element(React.Profiler, { id: 'operator-privacy', onRender: () => commits.push({ session: storage.get('accessToken'),
    text: document.body.textContent, drafts: [...document.querySelectorAll('textarea')].map(node => node.value).join('|') }) }, element(MessagesPage));
}
beforeEach(() => {
  storage = new Map([['accessToken', 'fixture-A']]); claims = { isAuthenticated: true, roles: ['STAFF'], permissions: ['MANAGE_GENERAL_SUPPORT'], userId: '7' };
  calls = []; overrides = {}; commits = [];
  globalThis.localStorage = { getItem: key => storage.get(key) ?? null };
});
afterEach(async () => { if (ui) { await ui.cleanup(); ui = null; } delete globalThis.localStorage; });
async function mount() { ui = await render(Fixture); await ui.flush(); }
const text = () => ui.container.textContent;
const sent = name => calls.filter(item => item.name === name);
async function click(label) { const node = [...ui.container.querySelectorAll('button')].find(node => node.textContent === label); assert.ok(node, label);
  if (node.type === 'submit' && node.form) await ui.event(node.form, 'submit'); else await ui.event(node, 'click'); await ui.flush(); }
async function select(id = 10) { const node = ui.container.querySelector(`[data-conversation-id="${id}"]`); assert.ok(node); await ui.event(node, 'click'); await ui.flush(); }
async function fill(label, value) {
  const node = ui.container.querySelector(`[aria-label="${label}"]`); assert.ok(node, label);
  const props = Object.keys(node).find(key => key.startsWith('__reactProps'));
  await act(async () => node[props].onChange({ target: { value } }));
}
async function reply() { await ui.event(ui.container.querySelector('section form'), 'submit'); await ui.flush(); }
const fault = (status, outcomeUnknown = false) => Object.assign(new Error('RAW_SQL_PASSWORD_<script>'), { status, outcomeUnknown });
const deferred = () => { let resolve, reject; const promise = new Promise((yes, no) => { resolve = yes; reject = no; }); return { promise, resolve, reject }; };

test('A2 anonymous does not fetch protected Support', async () => { storage.clear(); await mount(); assert.equal(calls.length, 0); assert.match(text(), /đăng nhập/); });
test('A2 ineligible operator has no protected fetch', async () => { claims.permissions = []; await mount(); assert.equal(calls.length, 0); assert.match(text(), /không có quyền/); });
test('A2 loading and authorized empty inbox contain no mock fallback', async () => {
  const gate = deferred(); overrides.getConversations = () => gate.promise; await mount(); assert.match(text(), /Đang tải/);
  await act(async () => gate.resolve(page())); assert.match(text(), /Không có yêu cầu/); assert.doesNotMatch(text(), /minhhuy|staff_thuy/);
});
test('A2 inbox is bounded and canonical zero-based paging uses server totals', async () => {
  overrides.getConversations = ({ page: number }) => page([conversation(number ? 11 : 10)], number, 10, 12);
  await mount(); assert.equal(sent('getConversations')[0].args[0].size, 10); assert.equal(sent('getConversations')[0].args[0].page, 0);
  assert.ok(sent('getConversations')[0].args[0].signal instanceof AbortSignal); await click('Tải thêm hội thoại');
  assert.equal(sent('getConversations')[1].args[0].page, 1); assert.ok(ui.container.querySelector('[data-conversation-id="10"]'));
  assert.ok(ui.container.querySelector('[data-conversation-id="11"]')); assert.doesNotMatch(text(), /Tải thêm hội thoại/);
});
test('A2 status filter is server query, never local assignment filtering', async () => {
  await mount(); await fill('Trạng thái inbox', 'RESOLVED'); assert.equal(sent('getConversations').at(-1).args[0].status, 'RESOLVED');
  assert.equal(sent('getConversations').at(-1).args[0].page, 0); assert.equal(sent('getConversations').at(-1).args[0].assignedTo, undefined);
});
test('A2 selecting a conversation reads detail then its bounded message page', async () => {
  await mount(); await select(); assert.deepEqual(calls.map(item => item.name), ['getConversations', 'getConversation', 'getMessages']);
  assert.equal(sent('getMessages')[0].args[0], 10); assert.equal(sent('getMessages')[0].args[1].size, 30);
  assert.match(text(), /private customer text|Chưa phân công/);
});
test('A2 bounded DESC pages reverse for display and historical pages prepend', async () => {
  overrides.getMessages = (id, { page: number }) => page(number ? [message(18, id, 'older')] : [message(22, id, 'newest'), message(21, id, 'earlier')], number, 30, 31);
  await mount(); await select(); assert.deepEqual([...ui.container.querySelectorAll('[data-message-id]')].map(node => node.dataset.messageId), ['21', '22']);
  await click('Tin nhắn cũ hơn'); assert.match(text(), /older/); assert.match(text(), /newest/); assert.equal(sent('getMessages')[1].args[1].page, 1);
});
test('A2 message content and names remain text, never HTML', async () => {
  overrides.getMessages = id => page([{ ...message(20, id, '<img src=x onerror=alert(1)>'), sender: { ...customer, fullName: '<script>name</script>' } }], 0, 30);
  await mount(); await select(); assert.match(text(), /<img/); assert.equal(ui.container.querySelector('article img, article script'), null);
});
test('A2 unassigned GENERAL manager can reply using exact Version and server envelope', async () => {
  await mount(); await select(); await fill('Nội dung trả lời', ' first '); await reply();
  assert.deepEqual(sent('sendMessage')[0].args, [10, { content: 'first', expectedVersion: 4 }]);
  assert.equal(sent('assignConversation').length, 0); assert.equal(ui.container.querySelectorAll('[data-message-id="30"]').length, 1);
  await fill('Nội dung trả lời', 'second'); await reply(); assert.equal(sent('sendMessage')[1].args[1].expectedVersion, 21);
  assert.equal(ui.container.querySelectorAll('[data-message-id="30"]').length, 1);
});
test('A2 ordinary reply cannot be replayed by stale successful handler before rerender', async () => {
  await mount(); await select(); await fill('Nội dung trả lời', 'one');
  const form = ui.container.querySelector('section form'), key = Object.keys(form).find(key => key.startsWith('__reactProps'));
  await act(async () => { await form[key].onSubmit({ preventDefault() {} }); await form[key].onSubmit({ preventDefault() {} }); });
  assert.equal(sent('sendMessage').length, 1);
});
for (const version of [undefined, -1, '4', Number.MAX_SAFE_INTEGER + 1]) test('A2 invalid Version cannot mutate: ' + version, async () => {
  overrides.getConversation = () => conversation(10, { version }); await mount(); await select(); await fill('Nội dung trả lời', 'reply'); await reply(); assert.equal(sent('sendMessage').length, 0);
});
for (const value of ['', ' ', 'x'.repeat(10001)]) test('A2 invalid reply content length=' + value.length, async () => {
  await mount(); await select(); await fill('Nội dung trả lời', value); await reply(); assert.equal(sent('sendMessage').length, 0);
});
test('A2 GENERAL VIEW-only has no mutation controls', async () => {
  claims.permissions = ['VIEW_GENERAL_SUPPORT']; await mount(); await select(); assert.equal(ui.container.querySelector('section form'), null);
  assert.ok(![...ui.container.querySelectorAll('button')].some(node => ['Nhận xử lý', 'Cập nhật trạng thái'].includes(node.textContent)));
});
test('A2 SCOPED STAFF MANAGE_SUPPORT permits reply, not management of another assignee', async () => {
  claims.permissions = ['MANAGE_SUPPORT']; overrides.getConversation = () => conversation(10, { venueId: 9, assignedStaff: { ...operator, id: 8 } });
  await mount(); await select(); assert.ok(ui.container.querySelector('section form')); assert.ok(!text().includes('Cập nhật trạng thái')); assert.ok(!text().includes('Nhận xử lý'));
});
test('A2 OWNER SCOPED management is only a hint after backend-visible detail', async () => {
  const gate = deferred(); claims.roles = ['OWNER']; claims.permissions = ['MANAGE_SUPPORT']; overrides.getConversation = () => gate.promise;
  await mount(); await select(); assert.ok(!text().includes('Cập nhật trạng thái'));
  await act(async () => gate.resolve(conversation(10, { tournamentId: 9 }))); await ui.flush();
  assert.ok(text().includes('Cập nhật trạng thái')); assert.equal(sent('getConversation')[0].args[0], 10);
});
test('A2 OWNER GENERAL never gains GENERAL controls from scoped permission', async () => {
  claims.roles = ['OWNER']; claims.permissions = ['MANAGE_SUPPORT']; await mount(); await select(); assert.equal(ui.container.querySelector('section form'), null); assert.ok(!text().includes('Cập nhật trạng thái'));
});
test('A2 self-claim uses authenticated claim ID and returned Version', async () => {
  await mount(); await select(); await click('Nhận xử lý');
  assert.deepEqual(sent('assignConversation')[0].args, [10, { staffId: 7, expectedVersion: 4 }, { previousAssigneeId: null }]);
  await fill('Nội dung trả lời', 'reply'); await reply(); assert.equal(sent('sendMessage')[0].args[1].expectedVersion, 18);
});
test('A2 invalid actor ID disables self-claim without hard-coded fallback', async () => {
  claims.userId = 'invalid'; await mount(); await select(); const node = [...ui.container.querySelectorAll('button')].find(node => node.textContent === 'Nhận xử lý');
  assert.equal(node.disabled, true); await ui.event(node, 'click'); assert.equal(sent('assignConversation').length, 0);
});
test('A2 ADMIN reassignment to self requires reason and exact previous-assignee context', async () => {
  claims.roles = ['ADMIN']; claims.permissions = []; overrides.getConversation = () => conversation(10, { assignedStaff: { ...operator, id: 8 } });
  await mount(); await select(); await click('Nhận xử lý'); assert.equal(sent('assignConversation').length, 0);
  await fill('Lý do', ' handover '); await click('Nhận xử lý');
  assert.deepEqual(sent('assignConversation')[0].args, [10, { staffId: 7, expectedVersion: 4, reason: 'handover' }, { previousAssigneeId: 8 }]);
});
test('A2 assigned GENERAL STAFF can resolve but cannot reopen as manager', async () => {
  overrides.getConversation = () => conversation(10, { assignedStaff: operator });
  overrides.updateConversationStatus = (id, payload) => conversation(id, { assignedStaff: operator, status: payload.status, version: 29 });
  await mount(); await select();
  await fill('Trạng thái mới', 'RESOLVED'); await click('Cập nhật trạng thái');
  assert.deepEqual(sent('updateConversationStatus')[0].args, [10, { status: 'RESOLVED', expectedVersion: 4 }, { previousStatus: 'OPEN' }]);
  const options = [...ui.container.querySelector('[aria-label="Trạng thái mới"]').options].map(node => node.value); assert.ok(!options.includes('OPEN'));
});
test('A2 ADMIN reopen CLOSED requires reason; reply remains forbidden until server OPEN', async () => {
  claims.roles = ['ADMIN']; claims.permissions = []; overrides.getConversation = () => conversation(10, { status: 'CLOSED' });
  await mount(); await select(); assert.equal(ui.container.querySelector('section form'), null); await fill('Trạng thái mới', 'OPEN'); await click('Cập nhật trạng thái');
  assert.equal(sent('updateConversationStatus').length, 0); await fill('Lý do', ' reopen reason '); await click('Cập nhật trạng thái');
  assert.deepEqual(sent('updateConversationStatus')[0].args, [10, { status: 'OPEN', expectedVersion: 4, reason: 'reopen reason' }, { previousStatus: 'CLOSED' }]);
  assert.ok(ui.container.querySelector('section form')); assert.match(text(), /Đang mở/);
});
for (const kind of ['reply', 'claim', 'status']) test('A2 synchronous duplicate mutation guard: ' + kind, async () => {
  const gate = deferred(); const name = { reply: 'sendMessage', claim: 'assignConversation', status: 'updateConversationStatus' }[kind]; overrides[name] = () => gate.promise;
  claims.roles = ['ADMIN']; await mount(); await select(); if (kind === 'reply') await fill('Nội dung trả lời', 'reply');
  const node = kind === 'reply' ? ui.container.querySelector('section form') : kind === 'status' ? [...ui.container.querySelectorAll('button')].find(node => node.textContent === 'Cập nhật trạng thái') : [...ui.container.querySelectorAll('button')].find(node => node.textContent === 'Nhận xử lý');
  await act(async () => { for (let i = 0; i < 2; i++) node.dispatchEvent(new ui.window.Event(kind === 'reply' ? 'submit' : 'click', { bubbles: true, cancelable: true })); });
  assert.equal(sent(name).length, 1);
  await act(async () => gate.resolve(kind === 'reply' ? { conversation: conversation(), message: message() } : conversation()));
});
for (const status of [400, 401, 403, 404, 409, 503]) test('A2 mutation failure ' + status + ' is sanitized and never replayed', async () => {
  overrides.sendMessage = () => { throw fault(status, status === 503); }; await mount(); await select(); await fill('Nội dung trả lời', 'unsent'); await reply();
  assert.equal(sent('sendMessage').length, 1); assert.doesNotMatch(text(), /RAW_SQL|PASSWORD|<script>/);
  if ([401, 403, 404].includes(status)) assert.doesNotMatch(text(), /private customer text/);
  if ([400, 409, 503].includes(status)) assert.equal(ui.container.querySelector('[aria-label="Nội dung trả lời"]').value, 'unsent');
  if (status === 409) { assert.equal(sent('getConversation').length, 2); assert.equal(sent('getMessages').length, 2); }
  if (status === 503) assert.match(text(), /Chưa xác nhận/);
});
test('A2 unknown outcome locks stale handler before React rerender and requires deliberate recovery', async () => {
  overrides.sendMessage = () => { throw fault(503, true); }; await mount(); await select(); await fill('Nội dung trả lời', 'draft');
  const form = ui.container.querySelector('section form'), key = Object.keys(form).find(key => key.startsWith('__reactProps'));
  await act(async () => { await form[key].onSubmit({ preventDefault() {} }); await form[key].onSubmit({ preventDefault() {} }); });
  assert.equal(sent('sendMessage').length, 1); await click('Tải lại để đối soát'); await reply(); assert.equal(sent('sendMessage').length, 1);
  await click('Tôi đã kiểm tra, cho phép thao tác tiếp'); assert.equal(sent('sendMessage').length, 1); assert.equal(ui.container.querySelector('[aria-label="Nội dung trả lời"]').value, 'draft');
});
for (const next of [null, 'fixture-B']) test('A2 every session-change commit excludes protected previous state: ' + next, async () => {
  await mount(); await select(); await fill('Nội dung trả lời', 'private draft A'); commits = [];
  overrides.getConversations = () => new Promise(() => {}); if (next) storage.set('accessToken', next); else storage.clear(); await ui.event(ui.window, 'storage');
  assert.ok(commits.length > 0); for (const item of commits) assert.doesNotMatch(item.text + item.drafts, /private customer text|private draft A|Topic 10/);
});
test('A2 rapid selections abort reads and exclude late old conversation results', async () => {
  const gate = deferred(); overrides.getConversations = () => page([conversation(), conversation(11)]); overrides.getConversation = id => id === 10 ? gate.promise : conversation(id);
  await mount(); await select(); const signal = sent('getConversation')[0].args[1].signal; await select(11);
  await act(async () => gate.resolve(conversation())); assert.equal(signal.aborted, true);
  assert.equal(ui.container.querySelector('[data-active-conversation]').dataset.activeConversation, '11');
  assert.equal(sent('getMessages').filter(item => item.args[0] === 10).length, 0);
});
test('A2 late mutation success after identity switch cannot contaminate new session', async () => {
  const gate = deferred(); overrides.sendMessage = () => gate.promise; await mount(); await select(); await fill('Nội dung trả lời', 'old draft'); await reply();
  storage.set('accessToken', 'fixture-B'); overrides.getConversations = () => page(); await ui.event(ui.window, 'storage');
  await act(async () => gate.resolve({ conversation: conversation(10, { version: 99 }), message: message(99, 10, 'old success') }));
  assert.doesNotMatch(text(), /old success|old draft|Chưa xác nhận/);
});
test('A2 unmount cancels outstanding reads and ignores late messages', async () => {
  const gate = deferred(); overrides.getMessages = () => gate.promise; await mount(); await select(); const signal = sent('getMessages')[0].args[1].signal;
  await ui.cleanup(); ui = null; assert.equal(signal.aborted, true); await act(async () => gate.resolve(page([message()], 0, 30)));
});
test('A2 source uses no mock IDs, direct transport, unsafe HTML, or excluded endpoints', () => {
  const source = readFileSync(new URL('../src/admin/pages/messages.jsx', import.meta.url), 'utf8');
  assert.doesNotMatch(source, /Date\.now|INITIAL_MESSAGES|INITIAL_CONVERSATIONS|axios|fetch\(|dangerouslySetInnerHTML|contact-grants|\/events/);
  assert.doesNotMatch(source.split('function CreateOperatorConversation')[0], /searchCustomers/);
  assert.equal((source.match(/staffChatService\.searchCustomers\(/g) || []).length, 1);
});
for (const kind of ['claim', 'status']) test('A2 successful stale mutation callback cannot send a second request before commit: ' + kind, async () => {
  claims.roles = ['ADMIN']; claims.permissions = []; await mount(); await select();
  const node = [...ui.container.querySelectorAll('button')].find(node => node.textContent === (kind === 'claim' ? 'Nhận xử lý' : 'Cập nhật trạng thái'));
  const key = Object.keys(node).find(key => key.startsWith('__reactProps'));
  const handler = node[key].onClick;
  // Button callback intentionally returns void: invoke twice with microtask completion between.
  await act(async () => { handler({ preventDefault() {} }); for (let i = 0; i < 12; i++) await Promise.resolve(); handler({ preventDefault() {} }); });
  assert.equal(sent(kind === 'claim' ? 'assignConversation' : 'updateConversationStatus').length, 1);
});
test('A2 stale conflict handler cannot replay using refreshed Version', async () => {
  overrides.sendMessage = () => { throw fault(409); }; await mount(); await select(); await fill('Nội dung trả lời', 'draft');
  const form = ui.container.querySelector('section form'), key = Object.keys(form).find(key => key.startsWith('__reactProps'));
  await act(async () => { form[key].onSubmit({ preventDefault() {} }); for (let i = 0; i < 20; i++) await Promise.resolve(); form[key].onSubmit({ preventDefault() {} }); });
  assert.equal(sent('sendMessage').length, 1); assert.equal(sent('getConversation').length, 2);
});
for (const kind of ['claim', 'status']) test('A2 unknown outcome locks all mutation types: ' + kind, async () => {
  claims.roles = ['ADMIN']; overrides[kind === 'claim' ? 'assignConversation' : 'updateConversationStatus'] = () => { throw fault(503, true); };
  await mount(); await select(); await click(kind === 'claim' ? 'Nhận xử lý' : 'Cập nhật trạng thái');
  assert.match(text(), /Chưa xác nhận/); assert.equal(sent(kind === 'claim' ? 'assignConversation' : 'updateConversationStatus').length, 1);
  await fill('Nội dung trả lời', 'cannot bypass'); await reply(); assert.equal(sent('sendMessage').length, 0);
});
test('A2 Enter key and submit share the same pending lock', async () => {
  const gate = deferred(); overrides.sendMessage = () => gate.promise; await mount(); await select(); await fill('Nội dung trả lời', 'reply');
  const textarea = ui.container.querySelector('[aria-label="Nội dung trả lời"]'), key = Object.keys(textarea).find(key => key.startsWith('__reactProps'));
  await act(async () => { textarea[key].onKeyDown({ key: 'Enter', shiftKey: false, nativeEvent: { isComposing: false }, preventDefault() {} });
    ui.container.querySelector('section form').dispatchEvent(new ui.window.Event('submit', { bubbles: true, cancelable: true })); });
  assert.equal(sent('sendMessage').length, 1); await act(async () => gate.resolve({ conversation: conversation(), message: message() }));
});
test('A2 timeline retains older messages and deduplicates the sent reply', async () => {
  overrides.getMessages = (id, { page: number }) => page([message(number ? 18 : 20, id)], number, 30, 31);
  await mount(); await select(); await click('Tin nhắn cũ hơn'); await fill('Nội dung trả lời', 'new reply'); await reply();
  assert.equal(ui.container.querySelectorAll('[data-message-id="30"]').length, 1);
  assert.ok(ui.container.querySelector('[data-message-id="18"]')); assert.equal(sent('getMessages').length, 2);
});
test('A2 list error is sanitized with no successful empty substitute', async () => {
  overrides.getConversations = () => { throw fault(503); }; await mount(); assert.match(text(), /Không thể xác nhận/);
  assert.doesNotMatch(text(), /RAW_SQL|Không có yêu cầu/); assert.equal(calls.length, 1);
});
test('A2 detail 403 removes the inbox and every protected control', async () => {
  overrides.getConversation = () => { throw fault(403); }; await mount(); await select(); assert.equal(ui.container.querySelector('[data-conversation-id]'), null);
  assert.equal(ui.container.querySelector('form'), null); assert.equal(sent('getMessages').length, 0);
});
test('A2 late messages after logout cannot refill protected UI', async () => {
  const gate = deferred(); overrides.getMessages = () => gate.promise; await mount(); await select(); storage.clear();
  await act(async () => gate.resolve(page([message()], 0, 30))); await ui.event(ui.window, 'storage'); assert.doesNotMatch(text(), /private customer text|Topic 10/);
});
test('A2 old subtree render from mutation finally cannot expose data before parent session observer', async () => {
  const gate = deferred(); overrides.sendMessage = () => gate.promise;
  await mount(); await select(); await fill('Nội dung trả lời', 'private draft A'); await reply(); commits = [];
  // The next session must not be seeded with the previous session's inbox fixture
  // if its observer runs while this test is waiting for React under parallel load.
  overrides.getConversations = () => page();
  storage.set('accessToken', 'fixture-B');
  // No storage/focus event: only the OLD child's pending-state cleanup triggers a commit.
  await act(async () => gate.resolve({ conversation: conversation(), message: message(99, 10, 'old private success') }));
  assert.ok(commits.length > 0);
  for (const item of commits) assert.doesNotMatch(item.text + item.drafts, /private customer text|private draft A|Topic 10|old private success/);
});
async function missingReconciliation() {
  overrides.sendMessage = () => { throw fault(503, true); };
  await mount(); await select(); await fill('Nội dung trả lời', 'session-owned unsent draft'); await reply();
  overrides.getConversation = () => { throw fault(404); };
  await click('Tải lại để đối soát');
}
test('A2-R1 reconciliation 404 preserves draft, hides server data and offers explicit safe escape', async () => {
  await missingReconciliation();
  const saved = ui.container.querySelector('[aria-label="Bản nháp chưa gửi"]'); assert.ok(saved); assert.equal(saved.value, 'session-owned unsent draft'); assert.equal(saved.readOnly, true);
  assert.match(text(), /404 không chứng minh thao tác đã rollback/);
  assert.doesNotMatch(text(), /private customer text|Topic 10/); assert.equal(ui.container.querySelector('section form'), null);
  assert.equal(ui.container.querySelector('[data-conversation-id]'), null); assert.equal(sent('sendMessage').length, 1);
  assert.ok(![...ui.container.querySelectorAll('button')].some(node => node.textContent === 'Tôi đã kiểm tra, cho phép thao tác tiếp'));
  overrides.getConversations = () => page([conversation(11)]);
  await click('Bỏ bản nháp và về inbox'); assert.equal(sent('getConversations').length, 2); assert.equal(sent('sendMessage').length, 1);
  assert.equal(ui.container.querySelector('[aria-label="Bản nháp chưa gửi"]'), null); assert.doesNotMatch(text(), /session-owned unsent draft/);
  overrides.getConversation = id => conversation(id); await select(11); await fill('Nội dung trả lời', 'new deliberate message'); overrides.sendMessage = (id, payload) => ({ conversation: conversation(id), message: message(45, id, payload.content) }); await reply();
  assert.equal(sent('sendMessage').length, 2); assert.equal(sent('sendMessage')[1].args[0], 11); assert.equal(sent('getMessages').filter(call => call.args[0] === 10).length, 1);
});
test('A2-R1 explicit discard cannot issue duplicate inbox fetches from a stale handler', async () => {
  await missingReconciliation();
  const node = [...ui.container.querySelectorAll('button')].find(node => node.textContent === 'Bỏ bản nháp và về inbox'); assert.ok(node);
  const key = Object.keys(node).find(key => key.startsWith('__reactProps'));
  await act(async () => { node[key].onClick(); node[key].onClick(); });
  assert.equal(sent('getConversations').length, 2); assert.equal(sent('sendMessage').length, 1);
});
for (const kind of ['claim', 'status']) test('A2-R1 missing reconciliation retains reason without mutation replay: ' + kind, async () => {
  claims.roles = ['ADMIN']; const name = kind === 'claim' ? 'assignConversation' : 'updateConversationStatus';
  overrides[name] = () => { throw fault(503, true); }; await mount(); await select(); await fill('Lý do', 'session-owned reason');
  await click(kind === 'claim' ? 'Nhận xử lý' : 'Cập nhật trạng thái'); overrides.getConversation = () => { throw fault(404); }; await click('Tải lại để đối soát');
  assert.equal(ui.container.querySelector('[aria-label="Lý do chưa gửi"]').value, 'session-owned reason');
  assert.equal(sent(name).length, 1); assert.equal(ui.container.querySelector('form'), null); assert.doesNotMatch(text(), /private customer text|Topic 10/);
});
for (const status of [401, 403]) test('A2-R1 reconciliation ' + status + ' still clears draft and recovery instead of exposing them', async () => {
  overrides.sendMessage = () => { throw fault(503, true); }; await mount(); await select(); await fill('Nội dung trả lời', 'private unsent'); await reply();
  overrides.getConversation = () => { throw fault(status); }; await click('Tải lại để đối soát');
  assert.equal(ui.container.querySelector('textarea'), null); assert.doesNotMatch(text(), /private unsent|private customer text|Topic 10|Chưa xác nhận/);
  assert.equal(sent('sendMessage').length, 1);
});
for (const next of [null, 'fixture-B']) test('A2-R1 missing recovery draft is excluded from every new-session commit: ' + next, async () => {
  await missingReconciliation(); commits = []; overrides.getConversations = () => page();
  if (next) storage.set('accessToken', next); else storage.clear(); await ui.event(ui.window, 'storage');
  assert.ok(commits.length > 0); for (const item of commits) assert.doesNotMatch(item.text + item.drafts, /session-owned unsent draft|Bản nháp chưa gửi|Chưa xác nhận/);
});
test('A2-R1 late reconciliation 404 cannot add recovery state to another session', async () => {
  const gate = deferred(); overrides.sendMessage = () => { throw fault(503, true); }; await mount(); await select(); await fill('Nội dung trả lời', 'old private draft'); await reply();
  overrides.getConversation = () => gate.promise; await click('Tải lại để đối soát'); storage.set('accessToken', 'fixture-B'); overrides.getConversations = () => page();
  await ui.event(ui.window, 'storage'); commits = []; await act(async () => gate.reject(fault(404)));
  assert.doesNotMatch(text(), /old private draft|Bản nháp chưa gửi|Chưa xác nhận/); assert.equal(sent('sendMessage').length, 1);
});
test('A2-R1 normal reconciliation keeps draft and uses refreshed server Version only after deliberate resubmit', async () => {
  overrides.sendMessage = () => { throw fault(503, true); }; await mount(); await select(); await fill('Nội dung trả lời', 'reviewed draft'); await reply();
  overrides.getConversation = () => conversation(10, { version: 77 }); await click('Tải lại để đối soát');
  assert.equal(sent('sendMessage').length, 1); assert.equal(ui.container.querySelector('[aria-label="Nội dung trả lời"]').value, 'reviewed draft');
  assert.ok(!text().includes('Bỏ bản nháp và về inbox')); await click('Tôi đã kiểm tra, cho phép thao tác tiếp');
  overrides.sendMessage = (id, payload) => ({ conversation: conversation(id, { version: 78 }), message: message(45, id, payload.content) }); await reply();
  assert.deepEqual(sent('sendMessage')[1].args, [10, { content: 'reviewed draft', expectedVersion: 77 }]);
});
test('A2-R1 ordinary detail 404 does not invent unknown recovery context', async () => {
  overrides.getConversation = () => { throw fault(404); }; await mount(); await select(); assert.doesNotMatch(text(), /Chưa xác nhận|Bỏ bản nháp và về inbox/);
  overrides.getConversations = () => page(); await click('Làm mới inbox'); assert.equal(sent('getConversations').length, 2);
});
test('A2-R1 reconciliation messages 404 also hides loaded metadata and preserves draft', async () => {
  overrides.sendMessage = () => { throw fault(503, true); }; await mount(); await select(); await fill('Nội dung trả lời', 'draft'); await reply();
  overrides.getMessages = () => { throw fault(404); }; await click('Tải lại để đối soát');
  assert.equal(ui.container.querySelector('[aria-label="Bản nháp chưa gửi"]').value, 'draft'); assert.doesNotMatch(text(), /private customer text|Topic 10/); assert.equal(sent('sendMessage').length, 1);
});
test('A2-R1 a subsequent successful GET resolves missing-view state without unlocking mutation', async () => {
  await missingReconciliation(); overrides.getConversation = () => conversation(10, { version: 88 });
  await click('Tải lại để đối soát'); assert.equal(ui.container.querySelector('[aria-label="Bản nháp chưa gửi"]'), null);
  assert.equal(ui.container.querySelector('[aria-label="Nội dung trả lời"]').value, 'session-owned unsent draft');
  await reply(); assert.equal(sent('sendMessage').length, 1);
  assert.ok(!text().includes('Bỏ bản nháp và về inbox')); assert.ok(text().includes('Tôi đã kiểm tra, cho phép thao tác tiếp'));
});

async function openCreateDialog() {
  await click('Tạo cuộc hội thoại');
  await act(async () => { await new Promise(resolve => setTimeout(resolve, 240)); }); await ui.flush();
}
async function fillCreateDialog() {
  await openCreateDialog();
  const picker = ui.container.querySelector('[role="combobox"][aria-label="Khách hàng có thể liên hệ"]');
  assert.ok(picker);
  await ui.event(picker, 'mousedown', { button: 0, which: 1 });
  const option = document.querySelector('.select2-results__option--selectable');
  assert.ok(option);
  await ui.event(option, 'mouseup');
  await fill('Tin nhắn đầu tiên của operator', 'Chào bạn, SportHub có thể hỗ trợ gì?');
}

test('UI operator conversation search filters only loaded page without an API authority change', async () => {
  overrides.getConversations = () => page([conversation(10), conversation(11, { subject: 'Thanh toán' })]);
  await mount(); await fill('Tìm hội thoại trong trang', 'Thanh toán');
  assert.equal(ui.container.querySelectorAll('[data-conversation-id]').length, 1); assert.ok(ui.container.querySelector('[data-conversation-id="11"]'));
  assert.equal(sent('getConversations').length, 1);
});
test('UI operator message sides follow persisted sender identity', async () => {
  await mount(); await select(); assert.ok(!ui.container.querySelector('[data-message-id="20"]').classList.contains('support-message-own'));
  await fill('Nội dung trả lời', 'Đã nhận yêu cầu'); await reply();
  assert.ok(ui.container.querySelector('[data-message-id="30"]').classList.contains('support-message-own'));
});
test('UI operator creation validates required fields and searches canonical bounded contacts', async () => {
  await mount(); await openCreateDialog(); assert.ok(ui.container.querySelector('[role="dialog"]'));
  assert.equal([...ui.container.querySelectorAll('button')].find(b => b.textContent === 'Tạo & gửi tin nhắn').disabled, true);
  assert.equal(sent('searchCustomers')[0].args[0].size, 8); assert.ok(sent('searchCustomers')[0].args[0].signal instanceof AbortSignal);
  const picker = ui.container.querySelector('[role="combobox"][aria-label="Khách hàng có thể liên hệ"]');
  await ui.event(picker, 'mousedown', { button: 0, which: 1 });
  const list = document.querySelector('.select2-results__options');
  assert.ok(list.querySelector('.select2-results__option--selectable'));
  assert.doesNotMatch(list.textContent, /email|phone|password/);
});
test('UI operator create sends only the canonical body and opens returned conversation', async () => {
  await mount(); await fillCreateDialog(); await fill('Tiêu đề chi tiết', 'Hóa đơn đặt sân');
  await ui.event(ui.container.querySelector('[role="dialog"] form'), 'submit'); await ui.flush();
  assert.deepEqual(sent('createConversation')[0].args[0], { customerUserId: 100, subject: 'Đặt sân — Hóa đơn đặt sân', initialMessage: 'Chào bạn, SportHub có thể hỗ trợ gì?' });
  assert.equal(ui.container.querySelector('[role="dialog"]'), null); assert.equal(sent('getConversation').at(-1).args[0], 456);
});
test('UI operator create synchronous duplicate submit is locked until successful unmount', async () => {
  const gate = deferred(); overrides.createConversation = () => gate.promise; await mount(); await fillCreateDialog();
  const form = ui.container.querySelector('[role="dialog"] form'); const props = form[Object.keys(form).find(k => k.startsWith('__reactProps'))];
  await act(async () => { void props.onSubmit({ preventDefault() {} }); void props.onSubmit({ preventDefault() {} }); }); assert.equal(sent('createConversation').length, 1);
  await act(async () => gate.resolve(conversation(456, { version: 0 }))); await act(async () => props.onSubmit({ preventDefault() {} }));
  assert.equal(sent('createConversation').length, 1);
});
test('UI uncertain operator create remains locked and reconciliation is GET only', async () => {
  overrides.createConversation = () => { throw fault(503, true); }; await mount(); await fillCreateDialog();
  const form = ui.container.querySelector('[role="dialog"] form'); await ui.event(form, 'submit'); await ui.flush();
  assert.match(text(), /Chưa xác nhận kết quả tạo/); await ui.event(form, 'submit'); assert.equal(sent('createConversation').length, 1);
  await click('Kiểm tra inbox'); assert.equal(sent('createConversation').length, 1); assert.ok(sent('getConversations').length >= 2);
  await click('Tôi đã kiểm tra, đóng yêu cầu'); assert.equal(ui.container.querySelector('[role="dialog"]'), null);
});
test('UI denied contact search hides protected modal and previous conversation data', async () => {
  overrides.searchCustomers = () => { throw fault(403); }; await mount(); await select(); await openCreateDialog();
  assert.equal(ui.container.querySelector('[role="dialog"]'), null); assert.doesNotMatch(text(), /private customer text/); assert.equal(sent('createConversation').length, 0);
});
test('UI late contact response after session change cannot restore modal or customer state', async () => {
  const gate = deferred(); overrides.searchCustomers = () => gate.promise; await mount(); await openCreateDialog();
  storage.set('accessToken', 'fixture-B'); await ui.event(window, 'focus'); await ui.flush();
  await act(async () => gate.resolve(page([{ ...customer, fullName: 'OLD_PRIVATE_CONTACT' }], 0, 8)));
  assert.equal(ui.container.querySelector('[role="dialog"]'), null); assert.doesNotMatch(text(), /OLD_PRIVATE_CONTACT/);
});
test('UI create dialog closes on Escape and retains keyboard focus access', async () => {
  await mount(); await openCreateDialog(); assert.equal(document.activeElement?.getAttribute('aria-label'), 'Tìm khách hàng');
  await act(async () => document.dispatchEvent(new window.KeyboardEvent('keydown', { key: 'Escape', bubbles: true })));
  assert.equal(ui.container.querySelector('[role="dialog"]'), null); assert.equal(sent('createConversation').length, 0);
});
test('UI failed unknown-create reconciliation cannot unlock or mark the operation reviewed', async () => {
  overrides.createConversation = () => { throw fault(503, true); }; await mount(); await fillCreateDialog();
  await ui.event(ui.container.querySelector('[role="dialog"] form'), 'submit'); await ui.flush();
  overrides.getConversations = () => { throw fault(503); }; await click('Kiểm tra inbox');
  assert.ok(!text().includes('Tôi đã kiểm tra, đóng yêu cầu')); assert.equal(sent('createConversation').length, 1);
});

test('realtime operator refreshes production page via GET, preserving draft and ExpectedVersion', async () => {
  await mount(); await select(); await fill('Nội dung trả lời', 'unsent realtime draft');
  overrides.getConversation = id => conversation(id, { version: 9 });
  overrides.getMessages = id => page([message(25, id, 'new realtime message')], 0, 30);
  await act(async () => { await realtimeCallback({ type: 'message', conversationId: 10, messageId: 25 }); }); await ui.flush();
  assert.match(text(), /new realtime message/); assert.equal(ui.container.querySelector('[aria-label="Nội dung trả lời"]').value, 'unsent realtime draft');
  assert.equal(sent('sendMessage').length, 0); await reply(); assert.equal(sent('sendMessage')[0].args[1].expectedVersion, 9);
});
test('realtime operator unknown outcome cannot trigger mutation replay or automatic reconciliation', async () => {
  await mount(); await select(); await fill('Nội dung trả lời', 'ambiguous'); overrides.sendMessage = () => { throw fault(503, true); }; await reply();
  const reads = sent('getConversation').length;
  await act(async () => { await realtimeCallback({ type: 'message', conversationId: 10, messageId: 25 }); }); await ui.flush();
  assert.equal(sent('getConversation').length, reads); assert.equal(sent('sendMessage').length, 1);
});
test('realtime operator late session callback cannot fetch under another credential', async () => {
  await mount(); const old = realtimeCallback, before = calls.length; storage.set('accessToken', 'B');
  await act(async () => { await old({ type: 'resync' }); }); assert.equal(calls.length, before);
});
test('realtime operator incoming unselected conversation updates session unread badge', async () => {
  await mount(); await act(async () => { await realtimeCallback({ type: 'message', conversationId: 10, messageId: 25 }); }); await ui.flush();
  assert.equal(ui.container.querySelector('[aria-label="Tin nhắn chưa đọc"]').textContent, '1 mới');
  await select(); assert.equal(ui.container.querySelector('[aria-label="Tin nhắn chưa đọc"]'), null);
});
