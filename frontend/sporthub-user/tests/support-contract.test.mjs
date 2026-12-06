import test, { beforeEach, after } from 'node:test';
import assert from 'node:assert/strict';
import { registerHooks } from 'node:module';
import { readFileSync } from 'node:fs';
import * as contract from '../src/services/support-chat/support-contract.js';

// Native ESM interception loads the actual service exports, without Vite, .env, UI or network.
// Only the shared client import in these two modules is replaced, not their implementation.
const key = Symbol.for('SportHub.Support.A0.Mock');
let calls, answer, failure, transport;
const client = {};
for (const method of ['get', 'post', 'put']) client[method] = async (...args) => {
  calls.push({ method, args }); if (transport) return transport(method, ...args); if (failure) throw failure; return answer;
};
globalThis[key] = client;
const serviceRoot = new URL('../src/services/support-chat/', import.meta.url).href;
const hook = registerHooks({ resolve(specifier, context, nextResolve) {
  if (specifier === '@/config/axiosClient' && context.parentURL?.startsWith(serviceRoot))
    return { url: 'data:text/javascript,export default globalThis[Symbol.for("SportHub.Support.A0.Mock")]', shortCircuit: true };
  return nextResolve(specifier, context);
} });
const { default: customer } = await import('../src/services/support-chat/customerChatService.js');
const { default: staff } = await import('../src/services/support-chat/staffChatService.js');
hook.deregister();
after(() => { delete globalThis[key]; });
beforeEach(() => { calls = []; answer = { status: 200, data: conversation() }; failure = undefined; transport = undefined; });
function conversation(version = 4) {
  return { id: 10, customer: { id: 100, username: 'customer', fullName: null, avatarUrl: null, roles: ['USER'] },
    assignedStaff: null, subject: null, status: 'OPEN', venueId: null, tournamentId: null, initiatedByUserId: null,
    createdAt: '2026-11-25T00:00:00Z', updatedAt: '2026-11-25T00:00:00Z', lastMessageAt: null,
    assignedAt: null, resolvedAt: null, closedAt: null, version };
}
function message() { return { id: 20, conversationId: 10, sender: conversation().customer, content: 'hello',
  sentAt: '2026-11-25T00:00:00Z', editedAt: null, messageType: 'TEXT' }; }
function page(content = [], size = 10) { return { content, number: 0, size, totalElements: content.length,
  totalPages: content.length ? 1 : 0, numberOfElements: content.length, first: true, last: true, empty: !content.length }; }
async function rejected(action) {
  await assert.rejects(action, error => error instanceof contract.SupportApiError && error.status === 400 && error.code === 'INVALID_REQUEST');
  assert.equal(calls.length, 0);
}

const reads = [
  ['customer list', () => customer.getMyConversations(), '/support/conversations/my', { page: 0, size: 10 }, () => page([conversation()])],
  ['customer detail', () => customer.getConversation(10), '/support/conversations/10', undefined, conversation],
  ['customer messages', () => customer.getMessages(10), '/support/conversations/10/messages', { page: 0, size: 30 }, () => page([message()], 30)],
  ['singular alias', () => customer.getMessage(10, { page: 2, size: 5 }), '/support/conversations/10/messages', { page: 2, size: 5 }, () => ({ ...page([], 5), number: 2, first: false })],
  ['operator inbox', () => staff.getConversations({ page: 1, size: 12, status: 'RESOLVED', actorId: 99 }), '/staff/support/conversations', { page: 1, size: 12, status: 'RESOLVED' }, () => ({ ...page([conversation()], 12), number: 1, first: false })],
  ['operator contacts', () => staff.searchCustomers({ keyword: '  Player  ' }), '/staff/support/conversations/customers', { page: 0, size: 10, keyword: 'Player' }, () => page([conversation().customer])],
  ['operator default contacts', () => staff.searchCustomers(), '/staff/support/conversations/customers', { page: 0, size: 10 }, () => page()],
  ['operator detail', () => staff.getConversation(10), '/support/conversations/10', undefined, conversation],
  ['operator messages', () => staff.getMessages(10), '/support/conversations/10/messages', { page: 0, size: 30 }, () => page([message()], 30)],
];
for (const [name, invoke, url, params, data] of reads) test(name + ' uses canonical route and preserves server response', async () => {
  answer.data = data(); assert.equal(await invoke(), answer.data);
  assert.deepEqual(calls, [{ method: 'get', args: [url, { timeout: 15000, ...(params ? { params } : {}) }] }]);
});
const mutations = [
  ['create', () => customer.createConversation({ subject: '  Topic  ', initialMessage: '  Hello  ', customerUserId: 9, actorId: 9, venueId: 7, staffId: 9 }), 'post', '/support/conversations', { subject: 'Topic', initialMessage: 'Hello' }, 201, () => conversation(0)],
  ['customer reply', () => customer.sendMessage(10, { content: '  Reply  ', expectedVersion: 0, senderId: 99, permissions: ['ADMIN'] }), 'post', '/support/conversations/10/messages', { content: 'Reply', expectedVersion: 0 }, 201, () => ({ message: message(), conversation: conversation(7) })],
  ['operator reply', () => staff.sendMessage(10, { content: '  Reply  ', expectedVersion: 3, actorId: 99 }), 'post', '/staff/support/conversations/10/messages', { content: 'Reply', expectedVersion: 3 }, 201, () => ({ message: message(), conversation: conversation(8) })],
  ['reopen', () => customer.reopenConversation(10, 0), 'put', '/support/conversations/10/reopen', { expectedVersion: 0 }, 200, () => conversation(0)],
  ['assignment', () => staff.assignConversation(10, { staffId: 12, expectedVersion: 4, reason: '  handover  ', operatorId: 99 }, { previousAssigneeId: 11 }), 'put', '/staff/support/conversations/10/assign', { staffId: 12, expectedVersion: 4, reason: 'handover' }, 200, () => ({ ...conversation(5), assignedStaff: { ...conversation().customer, id: 12 } })],
  ['status', () => staff.updateConversationStatus(10, { status: 'OPEN', expectedVersion: 4, reason: '  reopen  ', roles: ['ADMIN'] }, { previousStatus: 'CLOSED' }), 'put', '/staff/support/conversations/10/status', { status: 'OPEN', expectedVersion: 4, reason: 'reopen' }, 200, () => conversation(9)],
];
for (const [name, invoke, method, url, body, status, data] of mutations) test(name + ' sends allowlisted fields and returns exact server envelope', async () => {
  answer = { status, data: data() }; assert.equal(await invoke(), answer.data);
  assert.deepEqual(calls, [{ method, args: [url, body, { timeout: 30000 }] }]);
  assert.equal(JSON.stringify(calls).includes('/api/'), false);
});
for (const value of [undefined, null, -1, 0.5, '0', NaN, Infinity, Number.MAX_SAFE_INTEGER + 1, 1n]) {
  test('invalid Version ' + String(value) + ' blocks every versioned mutation before transport', async () => {
    for (const action of [() => customer.sendMessage(10, { content: 'ok', expectedVersion: value }),
      () => staff.sendMessage(10, { content: 'ok', expectedVersion: value }), () => customer.reopenConversation(10, value),
      () => staff.assignConversation(10, { staffId: 12, expectedVersion: value }),
      () => staff.updateConversationStatus(10, { status: 'CLOSED', expectedVersion: value })]) await rejected(action);
  });
}
for (const value of [undefined, null, 0, -1, 1.5, '10', Infinity, Number.MAX_SAFE_INTEGER + 1]) {
  test('invalid ID ' + String(value) + ' never reaches transport', async () => {
    await rejected(() => customer.getConversation(value)); await rejected(() => staff.getMessages(value));
    await rejected(() => customer.sendMessage(value, { content: 'ok', expectedVersion: 0 }));
    await rejected(() => staff.assignConversation(10, { staffId: value, expectedVersion: 0 }));
  });
}
for (const [field, value] of [['subject', ' '], ['subject', 'x'.repeat(201)], ['initialMessage', '\u0085'], ['initialMessage', 'x'.repeat(10001)]])
  test('create validation ' + field + ' length=' + value.length, async () => rejected(() => customer.createConversation({ subject: 'ok', initialMessage: 'ok', [field]: value })));
for (const value of ['', ' \n ', 'x'.repeat(10001), null]) test('reply validation length=' + value?.length, async () => {
  await rejected(() => customer.sendMessage(10, { content: value, expectedVersion: 0 }));
});
for (const status of ['open', 'Pending', 0, '', undefined]) test('invalid canonical status ' + String(status), async () => {
  await rejected(() => staff.updateConversationStatus(10, { status, expectedVersion: 0 }));
  await rejected(() => staff.getConversations({ status: status === undefined ? 'invalid' : status }));
});
for (const options of [{ page: -1 }, { page: 0.1 }, { page: '0' }, { size: 0 }, { size: 101 }, { size: 1.1 }, { page: Number.MAX_SAFE_INTEGER }, { page: 2147483647, size: 100 }])
  test('bad pagination ' + JSON.stringify(options), async () => {
    await rejected(() => customer.getMyConversations(options)); await rejected(() => customer.getMessages(10, options));
    await rejected(() => staff.getConversations(options)); await rejected(() => staff.searchCustomers(options));
  });
test('raw length checked before trimming; .NET whitespace semantics and boundaries retained', async () => {
  answer = { status: 201, data: conversation(0) };
  await customer.createConversation({ subject: 'x'.repeat(200), initialMessage: 'x'.repeat(10000) });
  await customer.createConversation({ subject: '\u0085topic\u0085', initialMessage: '\ufeff' });
  assert.deepEqual(calls[1].args[1], { subject: 'topic', initialMessage: '\ufeff' }); calls = [];
  await rejected(() => customer.createConversation({ subject: ' ' + 'x'.repeat(200), initialMessage: 'ok' }));
});
test('legacy positional pagination and non-object options cannot silently become a different canonical request', async () => {
  for (const options of [null, 1, '1', []]) {
    await rejected(() => customer.getMessages(10, options));
    await rejected(() => staff.getConversations(options));
    await rejected(() => customer.getMyConversations(options));
  }
});
test('malformed successful page is not swallowed into an empty response', async () => {
  answer.data = { ...page(), number: undefined };
  await assert.rejects(() => customer.getMyConversations(), error => error.code === 'INVALID_RESPONSE' && !error.outcomeUnknown);
  assert.equal(calls.length, 1);
});
test('reason conditional checks do not invent authority or require reason for same-state no-op', async () => {
  await rejected(() => staff.assignConversation(10, { staffId: 12, expectedVersion: 0 }, { previousAssigneeId: 11 }));
  await rejected(() => staff.updateConversationStatus(10, { status: 'OPEN', expectedVersion: 0, reason: ' ' }, { previousStatus: 'RESOLVED' }));
  await rejected(() => staff.assignConversation(10, { staffId: 12, expectedVersion: 0, reason: 'x'.repeat(501) }));
  await staff.updateConversationStatus(10, { status: 'OPEN', expectedVersion: 0 }, { previousStatus: 'OPEN' });
  answer.data = { ...conversation(), assignedStaff: { ...conversation().customer, id: 12 } };
  await staff.assignConversation(10, { staffId: 12, expectedVersion: 0, reason: null });
  assert.deepEqual(calls[0].args[1], { status: 'OPEN', expectedVersion: 0 });
  assert.deepEqual(calls[1].args[1], { staffId: 12, expectedVersion: 0 });
});
test('valid max Version and reason transmitted unchanged, optional blank reason allowed', async () => {
  answer.data = { ...conversation(), assignedStaff: { ...conversation().customer, id: 12 } };
  await staff.assignConversation(10, { staffId: 12, expectedVersion: Number.MAX_SAFE_INTEGER, reason: 'x'.repeat(500) });
  assert.equal(calls[0].args[1].expectedVersion, Number.MAX_SAFE_INTEGER);
  answer.data = { ...conversation(), status: 'RESOLVED' };
  await staff.updateConversationStatus(10, { status: 'RESOLVED', expectedVersion: 0, reason: '  ' });
  assert.equal(calls[1].args[1].reason, '');
});
test('keyword normalized after trim without overrestricting raw surrounding whitespace', async () => {
  answer.data = page(); await staff.searchCustomers({ keyword: ' '.repeat(200) + 'x'.repeat(100) + ' ' });
  assert.equal(calls[0].args[1].params.keyword.length, 100); calls = [];
  await rejected(() => staff.searchCustomers({ keyword: 'x'.repeat(101) }));
});
for (const status of [400, 401, 403, 404, 409, 503, 500]) test('safe HTTP error ' + status + ' keeps status without retry/raw details', async () => {
  failure = Object.assign(new Error('RAW_PROVIDER_SECRET'), { response: { status, data: { message: 'SQL_PASSWORD_STACK' } }, config: { password: 'PRIVATE' } });
  await assert.rejects(() => customer.sendMessage(10, { content: 'ok', expectedVersion: 0 }), error => {
    assert.equal(error.status, status); assert.equal(error.response.status, status);
    assert.equal(error.outcomeUnknown, status >= 500);
    if (status === 409) assert.equal(error.code, 'CONFLICT');
    assert.doesNotMatch(error.message + JSON.stringify(error) + error.stack, /RAW_PROVIDER_SECRET|SQL_PASSWORD_STACK|PRIVATE/);
    assert.equal(error.cause, undefined); assert.equal(error.config, undefined); return true;
  }); assert.equal(calls.length, 1);
});
for (const operation of ['create', 'reply', 'assign', 'status', 'reopen']) test('timeout on ' + operation + ' is unknown and never replayed', async () => {
  failure = Object.assign(new Error('RAW_TIMEOUT'), { code: 'ECONNABORTED' });
  const invoke = { create: () => customer.createConversation({ subject: 'ok', initialMessage: 'ok' }),
    reply: () => staff.sendMessage(10, { content: 'ok', expectedVersion: 0 }),
    assign: () => staff.assignConversation(10, { staffId: 12, expectedVersion: 0 }),
    status: () => staff.updateConversationStatus(10, { status: 'CLOSED', expectedVersion: 0 }),
    reopen: () => customer.reopenConversation(10, 0) }[operation];
  await assert.rejects(invoke, error => error.code === 'NETWORK_ERROR' && error.outcomeUnknown && error.status === undefined);
  assert.equal(calls.length, 1);
});
test('failed GET stays failed, no empty success/refetch or mutation outcome assertion', async () => {
  failure = new Error('RAW_NETWORK');
  await assert.rejects(() => customer.getMyConversations(), error => error.code === 'NETWORK_ERROR' && !error.outcomeUnknown);
  assert.equal(calls.length, 1);
});
for (const version of [undefined, -1, 0.5, '4', Number.MAX_SAFE_INTEGER + 1]) test('unsafe server Version ' + String(version) + ' fails without fabrication/replay', async () => {
  answer = { status: 201, data: { message: message(), conversation: conversation(version) } };
  // Explicit undefined must not trigger the fixture function's default parameter.
  answer.data.conversation.version = version;
  await assert.rejects(() => customer.sendMessage(10, { content: 'ok', expectedVersion: 0 }), error => error.code === 'INVALID_RESPONSE' && error.outcomeUnknown);
  assert.equal(calls.length, 1);
});
test('wrong success status or malformed reply cannot become successful empty result', async () => {
  answer = { status: 204, data: undefined };
  await assert.rejects(() => staff.assignConversation(10, { staffId: 12, expectedVersion: 0 }), error => error.code === 'INVALID_RESPONSE' && error.outcomeUnknown);
  answer = { status: 201, data: message() };
  await assert.rejects(() => customer.sendMessage(10, { content: 'ok', expectedVersion: 0 }), error => error.code === 'INVALID_RESPONSE');
  assert.equal(calls.length, 2);
});
test('empty canonical page stays exact, no inferred total/version/event relationship', async () => {
  answer.data = page(); assert.equal(await customer.getMyConversations(), answer.data);
});
test('export changes explicit; no removed list emulation or UI/Auth imports in production adapters', () => {
  assert.equal(typeof customer.getMessage, 'function'); assert.equal(typeof staff.getMessages, 'function');
  assert.equal(staff.getUnassignedConversations, undefined); assert.equal(staff.getAssignedConversations, undefined);
  for (const file of ['customerChatService.js', 'staffChatService.js', 'support-contract.js']) {
    const source = readFileSync(new URL('../src/services/support-chat/' + file, import.meta.url), 'utf8');
    assert.doesNotMatch(source, /Date\.now|setTimeout|localStorage|from ['"].*(?:react|authz|\.jsx)/);
    assert.doesNotMatch(source, /contact-grants|\/customer\/conversations/);
    if (file !== 'staffChatService.js') assert.doesNotMatch(source, /\/events/);
  }
});

async function malformed(invoke, mutation = false) {
  await assert.rejects(invoke, error => {
    assert.equal(error.code, 'INVALID_RESPONSE'); assert.equal(error.outcomeUnknown, mutation);
    assert.doesNotMatch(error.message + JSON.stringify(error), /HOSTILE|PRIVATE|Bearer/);
    assert.equal(error.cause, undefined); assert.equal(error.config, undefined); assert.equal(error.request, undefined);
    return true;
  });
  assert.equal(calls.length, 1);
}
const badConversations = [
  ['missing customer', c => { delete c.customer; }], ['null customer', c => { c.customer = null; }],
  ['customer id', c => { c.customer.id = 0; }], ['username missing', c => { delete c.customer.username; }],
  ['username null', c => { c.customer.username = null; }], ['roles missing', c => { delete c.customer.roles; }],
  ['roles scalar', c => { c.customer.roles = 'USER'; }], ['role item', c => { c.customer.roles = [null]; }],
  ['fullName type', c => { c.customer.fullName = 5; }], ['avatar type', c => { c.customer.avatarUrl = {}; }],
  ['assigned staff', c => { c.assignedStaff = { id: 12 }; }], ['scope id', c => { c.venueId = -1; }],
  ['subject type', c => { c.subject = 1; }], ['createdAt missing', c => { delete c.createdAt; }],
  ['updatedAt missing', c => { delete c.updatedAt; }], ['createdAt null', c => { c.createdAt = null; }],
  ['date invalid', c => { c.createdAt = 'HOSTILE'; }], ['date normalized', c => { c.createdAt = '2026-02-30T00:00:00Z'; }],
  ['lifecycle date', c => { c.resolvedAt = 'HOSTILE'; }], ['status invalid', c => { c.status = 'Pending'; }],
  ['unsafe Version', c => { c.version = Number.MAX_SAFE_INTEGER + 1; }],
  ['nested credential', c => { c.customer.passwordHash = 'PRIVATE'; }], ['root credential', c => { c.accessToken = 'PRIVATE'; }],
];
for (const [name, change] of badConversations) test('A0.1 malformed conversation: ' + name, async () => {
  change(answer.data); await malformed(() => customer.getConversation(10));
});
test('A0.1 legitimate nullable metadata, empty roles and DateTime precision remain unchanged', async () => {
  answer.data.customer = { id: 100, username: '', roles: [] };
  answer.data.createdAt = '2026-11-25T00:00:00.1234567'; answer.data.updatedAt = '2026-11-25T07:00:00+07:00';
  const before = JSON.stringify(answer.data); assert.equal(await staff.getConversation(10), answer.data);
  assert.equal(JSON.stringify(answer.data), before); assert.equal(answer.data.assignedStaff, null);
});
const badMessages = [
  ['missing sender', m => { delete m.sender; }], ['null sender', m => { m.sender = null; }],
  ['invalid sender', m => { m.sender.id = '100'; }], ['sender roles', m => { m.sender.roles = null; }],
  ['missing content', m => { delete m.content; }], ['null content', m => { m.content = null; }],
  ['missing SentAt', m => { delete m.sentAt; }], ['invalid SentAt', m => { m.sentAt = 'HOSTILE'; }],
  ['invalid EditedAt', m => { m.editedAt = 1; }], ['wrong conversationId', m => { m.conversationId = 11; }],
  ['invalid type', m => { m.messageType = 'PRIVATE_NOTE'; }], ['sender account data', m => { m.sender.email = 'PRIVATE'; }],
];
for (const [name, change] of badMessages) test('A0.1 malformed message: ' + name, async () => {
  const m = message(); change(m); answer.data = page([m], 30);
  await malformed(() => staff.getMessages(10));
});
test('A0.1 historical empty message string and nullable EditedAt are not invented or overrestricted', async () => {
  const m = { ...message(), content: '', editedAt: null }; answer.data = page([m], 30);
  assert.equal(await customer.getMessages(10), answer.data); assert.equal(answer.data.content[0], m);
});
for (const [name, change] of [
  ['missing message', r => { delete r.message; }], ['missing conversation', r => { delete r.conversation; }],
  ['message correlation', r => { r.message.conversationId = 11; }],
  ['requested id', r => { r.message.conversationId = 11; r.conversation.id = 11; }],
  ['nested customer', r => { r.conversation.customer = null; }],
]) test('A0.1 reply fails closed: ' + name, async () => {
  answer = { status: 201, data: { message: message(), conversation: conversation() } }; change(answer.data);
  await malformed(() => customer.sendMessage(10, { content: 'ok', expectedVersion: 0 }), true);
});
for (const kind of ['detail', 'messages', 'reopen', 'assign', 'status']) test('A0.1 request correlation: ' + kind, async () => {
  const wrong = { ...conversation(), id: 11, assignedStaff: { ...conversation().customer, id: 12 } };
  answer.data = kind === 'messages' ? page([{ ...message(), conversationId: 11 }], 30) : wrong;
  const invoke = { detail: () => staff.getConversation(10), messages: () => customer.getMessage(10),
    reopen: () => customer.reopenConversation(10, 0), assign: () => staff.assignConversation(10, { staffId: 12, expectedVersion: 0 }),
    status: () => staff.updateConversationStatus(10, { status: 'OPEN', expectedVersion: 0 }) }[kind];
  await malformed(invoke, !['detail', 'messages'].includes(kind));
});
test('A0.1 assignment response must identify requested target', async () => {
  answer.data.assignedStaff = { ...conversation().customer, id: 13 };
  await malformed(() => staff.assignConversation(10, { staffId: 12, expectedVersion: 0 }), true);
});
test('A0.1 status response must confirm requested status', async () => {
  await malformed(() => staff.updateConversationStatus(10, { status: 'CLOSED', expectedVersion: 0 }), true);
});
test('A0.1 create preserves a fresh server-issued ID instead of assuming a known conversation', async () => {
  answer = { status: 201, data: { ...conversation(0), id: 456 } };
  assert.equal(await customer.createConversation({ subject: 'new', initialMessage: 'hello' }), answer.data);
});
for (const [name, change] of [
  ['missing content', p => { delete p.content; }], ['missing size', p => { delete p.size; }],
  ['missing total', p => { delete p.totalElements; }], ['fractional total', p => { p.totalElements = 0.5; }],
  ['bad totalPages', p => { p.totalPages = 9; }], ['bad element count', p => { p.numberOfElements = 8; }],
  ['bad first', p => { p.first = false; }], ['bad empty', p => { p.empty = false; }],
  ['bad last', p => { p.last = false; }], ['wrong requested page', p => { p.number = 1; p.first = false; }],
]) test('A0.1 malformed page: ' + name, async () => {
  answer.data = page(); change(answer.data); await malformed(() => customer.getMyConversations());
});
test('A0.1 malformed item rejects the entire page, not a partial authorized result', async () => {
  answer.data = page([conversation(), { id: 11, status: 'OPEN', version: 0 }]);
  await malformed(() => customer.getMyConversations());
});
test('A0.1 contact search validates full summaries instead of accepting IDs alone', async () => {
  answer.data = page([{ id: 100 }]); await malformed(() => staff.searchCustomers());
});
// Public exports, not helper-only assertions: every route receives a finite timeout and only signal config.
const signalReads = [
  ['my', s => customer.getMyConversations({ signal: s, timeout: 0 }), () => page()],
  ['detail', s => customer.getConversation(10, { signal: s, timeout: Infinity }), conversation],
  ['messages', s => customer.getMessages(10, { signal: s }), () => page([], 30)],
  ['alias', s => customer.getMessage(10, { signal: s }), () => page([], 30)],
  ['staff inbox', s => staff.getConversations({ signal: s }), () => page()],
  ['contacts', s => staff.searchCustomers({ signal: s, timeout: 0 }), () => page()],
  ['staff detail', s => staff.getConversation(10, { signal: s }), conversation],
  ['staff messages', s => staff.getMessages(10, { signal: s }), () => page([], 30)],
];
const signalMutations = [
  ['create', s => customer.createConversation({ subject: 'ok', initialMessage: 'ok' }, { signal: s, timeout: 0 }), () => conversation(0), 201],
  ['customer reply', s => customer.sendMessage(10, { content: 'ok', expectedVersion: 0 }, { signal: s }), () => ({ message: message(), conversation: conversation() }), 201],
  ['staff reply', s => staff.sendMessage(10, { content: 'ok', expectedVersion: 0 }, { signal: s }), () => ({ message: message(), conversation: conversation() }), 201],
  ['reopen', s => customer.reopenConversation(10, 0, { signal: s }), conversation, 200],
  ['assign', s => staff.assignConversation(10, { staffId: 12, expectedVersion: 0 }, undefined, { signal: s, timeout: Infinity }), () => ({ ...conversation(), assignedStaff: { ...conversation().customer, id: 12 } }), 200],
  ['status', s => staff.updateConversationStatus(10, { status: 'OPEN', expectedVersion: 0 }, undefined, { signal: s }), conversation, 200],
];
for (const [name, invoke, data] of signalReads) test('A0.1 read signal/timeout: ' + name, async () => {
  const controller = new AbortController(); answer.data = data(); assert.equal(await invoke(controller.signal), answer.data);
  const config = calls[0].args[1]; assert.equal(config.timeout, 15000); assert.equal(config.signal, controller.signal);
  assert.equal(Object.hasOwn(config.params ?? {}, 'signal'), false); assert.equal(Object.hasOwn(config.params ?? {}, 'timeout'), false);
  assert.equal(calls.length, 1);
});
for (const [name, invoke, data, status] of signalMutations) test('A0.1 mutation signal/timeout: ' + name, async () => {
  const controller = new AbortController(); answer = { status, data: data() }; assert.equal(await invoke(controller.signal), answer.data);
  assert.deepEqual(Object.keys(calls[0].args[2]).sort(), ['signal', 'timeout']);
  assert.equal(calls[0].args[2].timeout, 30000); assert.equal(calls[0].args[2].signal, controller.signal);
  assert.equal(Object.hasOwn(calls[0].args[1], 'signal'), false); assert.equal(Object.hasOwn(calls[0].args[1], 'timeout'), false);
  assert.equal(calls.length, 1);
});
for (const [name, invoke] of [...signalReads, ...signalMutations]) test('A0.1 pre-aborted signal prevents transport: ' + name, async () => {
  const controller = new AbortController(); controller.abort(new Error('PRIVATE_REASON'));
  await assert.rejects(() => invoke(controller.signal), e => e.code === 'CANCELED' && !e.outcomeUnknown && e.status === undefined);
  assert.equal(calls.length, 0);
});
for (const mutation of [false, true]) test('A0.1 in-flight cancellation remains sanitized; mutation=' + mutation, async () => {
  const controller = new AbortController();
  transport = (_method, ...args) => new Promise((_resolve, reject) => {
    const signal = args.at(-1).signal;
    signal.addEventListener('abort', () => reject(Object.assign(new Error('HOSTILE'), {
      code: 'ERR_CANCELED', config: { headers: { Authorization: 'Bearer PRIVATE' } }, request: 'HOSTILE', cause: new Error('PRIVATE'),
    })), { once: true });
  });
  const pending = mutation ? customer.sendMessage(10, { content: 'ok', expectedVersion: 0 }, { signal: controller.signal }) : customer.getConversation(10, { signal: controller.signal });
  assert.equal(calls.length, 1); controller.abort();
  await assert.rejects(() => pending, e => {
    assert.equal(e.code, 'CANCELED'); assert.equal(e.outcomeUnknown, mutation);
    assert.doesNotMatch(e.message + JSON.stringify(e), /HOSTILE|PRIVATE|Bearer/); assert.equal(e.config, undefined);
    assert.equal(e.request, undefined); assert.equal(e.cause, undefined); return true;
  }); assert.equal(calls.length, 1);
});
for (const signal of ['invalid', {}, new AbortController()]) test('A0.1 invalid signal is a pretransport validation error: ' + (typeof signal === 'string' ? signal : signal.constructor.name), async () => {
  await rejected(() => customer.reopenConversation(10, 0, { signal }));
});
test('A0.1 arbitrary request options cannot override timeout, headers, URL or business body', async () => {
  answer = { status: 201, data: conversation(0) };
  await customer.createConversation({ subject: 'ok', initialMessage: 'ok' }, { timeout: 0, url: '/admin', headers: { Authorization: 'PRIVATE' }, data: { actorId: 999 } });
  assert.deepEqual(calls, [{ method: 'post', args: ['/support/conversations', { subject: 'ok', initialMessage: 'ok' }, { timeout: 30000 }] }]);
});

test('UI operator creation uses canonical route/body and strips client authority', async () => {
  answer = { status: 201, data: conversation(0) }; const result = await staff.createConversation({ customerUserId: 100, subject: ' Booking ', initialMessage: ' Hello ', actorId: 99, assignedStaffId: 99, venueId: 99 });
  assert.equal(result.id, answer.data.id); assert.equal(calls.length, 1); assert.equal(calls[0].method, 'post'); assert.equal(calls[0].args[0], '/staff/support/conversations');
  assert.deepEqual(calls[0].args[1], { subject: 'Booking', initialMessage: 'Hello', customerUserId: 100, venueId: 99 });
});
for (const customerUserId of [0, -1, '100', null]) test('UI operator creation rejects invalid customer ID before transport: ' + customerUserId, async () => {
  await rejected(() => staff.createConversation({ customerUserId, subject: 'Booking', initialMessage: 'Hello' }));
});

test('UI operator creation rejects a response for another customer without exposing its payload', async () => {
  answer = { status: 201, data: { ...conversation(0), customer: { ...conversation().customer, id: 999 } } };
  await assert.rejects(() => staff.createConversation({ customerUserId: 100, subject: 'Booking', initialMessage: 'Hello' }), error => error.code === 'INVALID_RESPONSE' && error.outcomeUnknown === true);
  assert.equal(calls.length, 1);
});
