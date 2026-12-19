import test from 'node:test';
import assert from 'node:assert/strict';
import { createSupportRealtime } from '../src/services/support-chat/support-realtime-core.js';
import { supportHubUrl } from '../src/services/support-chat/support-hub-url.js';

test('support hub URL shares the Axios host and preserves proxy path base', () => {
  const page = 'https://sporthub.example.com/portal/admin';
  assert.equal(supportHubUrl('http://localhost:5170/api/', null, page), 'http://localhost:5170/hubs/support');
  assert.equal(supportHubUrl('/sporthub/api', null, page), 'https://sporthub.example.com/sporthub/hubs/support');
  assert.equal(supportHubUrl('/api', 'https://chat.example.com/service/hubs/support', page), 'https://chat.example.com/service/hubs/support');
});

const event = (id = 1) => ({ eventId: id.toString(16).padStart(32, '0'), messageId: id, conversationId: 10, timestamp: '2026-11-28T00:00:00Z' });
function fixture() {
  let session = 'A'; const connections = [], timers = new Map(); let sequence = 0;
  const manager = createSupportRealtime(token => {
    const callbacks = {}; const c = { token, callbacks, starts: 0, stops: 0, calls: [],
      on: (name, fn) => { callbacks[name] = fn; }, onreconnected: fn => { c.reconnect = fn; }, onclose: fn => { c.close = fn; },
      start: async () => { c.starts++; }, stop: async () => { c.stops++; }, invoke: async (...args) => { c.calls.push(args); } };
    connections.push(c); return c;
  }, () => session, fn => { timers.set(++sequence, fn); return sequence; }, id => timers.delete(id));
  return { manager, connections, timers, switch: value => { session = value; }, async flush() { const run = [...timers.values()]; timers.clear(); for (const fn of run) await fn(); } };
}
test('realtime anonymous or stale identity never constructs a transport', () => {
  const f = fixture(); f.manager.subscribe(null, () => {}); f.manager.subscribe('B', () => {}); assert.equal(f.connections.length, 0);
});
test('realtime session change in one listener suppresses later listeners in the same dispatch', async () => {
  const f = fixture(), seen = []; f.manager.subscribe('A', () => { f.switch('B'); });
  f.manager.subscribe('A', e => seen.push(e)); await f.flush(); assert.equal(seen.length, 0);
});
test('realtime shares one managed connection between consumers in the same session', async () => {
  const f = fixture(), a = [], b = []; const endA = f.manager.subscribe('A', e => a.push(e)), endB = f.manager.subscribe('A', e => b.push(e));
  await f.flush(); assert.equal(f.connections.length, 1); assert.equal(f.connections[0].starts, 1);
  f.connections[0].callbacks.SupportMessageCreated(event()); assert.equal(a.length, 2); assert.equal(b.length, 2);
  endA(); assert.equal(f.connections[0].stops, 0); endB(); assert.equal(f.connections[0].stops, 1);
});
test('realtime reconnect emits GET resynchronization hint without message replay', async () => {
  const f = fixture(), seen = []; f.manager.subscribe('A', e => seen.push(e)); await f.flush();
  f.connections[0].reconnect(); assert.deepEqual(seen, [{ type: 'resync' }, { type: 'resync' }]); assert.equal(f.connections[0].calls.length, 0);
});
test('realtime lifecycle hints resync status without unread or mutation dispatch', async () => {
  const f = fixture(), seen = []; f.manager.subscribe('A', e => seen.push(e)); await f.flush();
  f.connections[0].callbacks.SupportConversationChanged({ conversationId: 10, version: 8 });
  f.connections[0].callbacks.SupportConversationChanged({ conversationId: 0, version: 8 });
  assert.deepEqual(seen, [{ type: 'resync' }, { type: 'changed', conversationId: 10 }]); assert.equal(f.connections[0].calls.length, 0);
});
test('realtime duplicate messages are delivered once and acknowledged again', async () => {
  const f = fixture(), seen = []; f.manager.subscribe('A', e => seen.push(e)); await f.flush();
  f.connections[0].callbacks.SupportMessageCreated(event()); f.connections[0].callbacks.SupportMessageCreated(event());
  assert.equal(seen.filter(e => e.type === 'message').length, 1); assert.equal(f.connections[0].calls.length, 2);
  assert.equal(f.connections[0].calls[0][0], 'Acknowledge');
});
test('realtime deduplicates the post-commit hint against the outbox delivery', async () => {
  const f = fixture(), seen = []; f.manager.subscribe('A', e => seen.push(e)); await f.flush();
  const { callbacks, calls } = f.connections[0];
  callbacks.SupportConversationChanged({ conversationId: 10, version: 2, messageId: 1 });
  callbacks.SupportMessageCreated(event());
  assert.deepEqual(seen, [{ type: 'resync' }, { type: 'message', conversationId: 10, messageId: 1 }]);
  assert.equal(calls.length, 1);
});
test('realtime A to B blocks old callback, reconnect callback, and token factory before passive cleanup', async () => {
  const f = fixture(), seen = []; f.manager.subscribe('A', e => seen.push(e)); await f.flush(); const a = f.connections[0]; f.switch('B');
  a.callbacks.SupportMessageCreated(event()); a.reconnect(); assert.equal(seen.length, 1); assert.equal(a.calls.length, 0);
  await assert.rejects(async () => a.token()); f.manager.subscribe('B', () => {}); await f.flush();
  assert.equal(a.stops, 1); assert.equal(f.connections[1].token(), 'B');
});
test('realtime logout and same-user credential rotation cannot reuse A bearer', async () => {
  const f = fixture(); const stop = f.manager.subscribe('A', () => {}); await f.flush(); f.switch(null);
  await assert.rejects(async () => f.connections[0].token()); stop(); f.switch('A-refreshed'); f.manager.subscribe('A-refreshed', () => {});
  await f.flush(); assert.equal(f.connections.length, 2); assert.equal(f.connections[1].token(), 'A-refreshed');
});
for (const bad of [null, {}, { ...event(), messageId: -1 }, { ...event(), conversationId: 0 }, { ...event(), eventId: '<script>' }, { ...event(), timestamp: 'invalid' }])
  test('realtime rejects malformed event ' + JSON.stringify(bad), async () => {
    const f = fixture(), seen = []; f.manager.subscribe('A', e => seen.push(e)); await f.flush(); f.connections[0].callbacks.SupportMessageCreated(bad);
    assert.equal(seen.length, 1); assert.equal(f.connections[0].calls.length, 0);
  });
test('realtime failed initial connect retries only transport startup, not REST mutations', async () => {
  const f = fixture(); const end = f.manager.subscribe('A', () => {}); f.connections[0].start = async () => { throw new Error('offline'); };
  await f.flush(); assert.equal(f.timers.size, 1); end(); assert.equal(f.timers.size, 0); assert.equal(f.connections[0].calls.length, 0);
});
test('realtime failed start plus onclose schedules only one retry', async () => {
  const f = fixture(); const end = f.manager.subscribe('A', () => {}); const c = f.connections[0];
  c.start = async () => { c.close(); throw new Error('synthetic failed handshake'); };
  await f.flush(); assert.equal(f.timers.size, 1); end(); assert.equal(f.timers.size, 0);
});
test('realtime StrictMode remount waits for prior stop before starting replacement', async () => {
  const f = fixture(); const end = f.manager.subscribe('A', () => {}); await f.flush();
  let finish; f.connections[0].stop = () => new Promise(resolve => { finish = resolve; }); end();
  const endNext = f.manager.subscribe('A', () => {}); const flushed = f.flush(); await Promise.resolve();
  assert.equal(f.connections[1].starts, 0); finish(); await flushed;
  assert.equal(f.connections[1].starts, 1); endNext();
});
test('realtime repeated onclose while start is pending cannot overlap start calls', async () => {
  const f = fixture(), end = f.manager.subscribe('A', () => {}); const c = f.connections[0];
  let finish; c.start = () => { c.starts++; return new Promise(resolve => { finish = resolve; }); };
  const initial = f.flush(); await Promise.resolve(); await Promise.resolve();
  assert.equal(c.starts, 1); c.close(); c.close(); assert.equal(f.timers.size, 0);
  finish(); await initial; assert.equal(c.starts, 1); end();
});
test('realtime logout during failed startup never schedules retry', async () => {
  const f = fixture(), end = f.manager.subscribe('A', () => {}); const c = f.connections[0];
  let fail; c.start = () => new Promise((_yes, no) => { fail = no; });
  const initial = f.flush(); await Promise.resolve(); await Promise.resolve();
  f.switch(null); end(); fail(new Error('synthetic failed start')); await initial;
  assert.equal(f.timers.size, 0); assert.equal(c.stops, 1); c.close(); assert.equal(f.timers.size, 0);
});
test('realtime session change while replacement waits on stop cannot dispatch its start', async () => {
  const f = fixture(), end = f.manager.subscribe('A', () => {}); await f.flush();
  let finish; f.connections[0].stop = () => new Promise(resolve => { finish = resolve; }); end();
  const endNext = f.manager.subscribe('A', () => {}); const next = f.flush(); await Promise.resolve();
  f.switch('B'); finish(); await next; assert.equal(f.connections[1].starts, 0); endNext();
});
test('realtime seen IDs are bounded while persisted REST pages own final deduplication', async () => {
  const f = fixture(); let count = 0; f.manager.subscribe('A', e => { if (e.type === 'message') count++; }); await f.flush();
  for (let i = 1; i <= 2050; i++) f.connections[0].callbacks.SupportMessageCreated(event(i));
  assert.equal(count, 2050); f.connections[0].callbacks.SupportMessageCreated(event(2050)); assert.equal(count, 2050);
});
