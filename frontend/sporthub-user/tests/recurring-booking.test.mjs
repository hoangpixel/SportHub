import test, { before, after, beforeEach } from 'node:test';
import assert from 'node:assert/strict';
import { fileURLToPath } from 'node:url';
import { createServer } from 'vite';

let server, preview, dates, client, Preview, fixture;
const request = { courtId: 8, startDate: '2026-11-25', startTime: '18:00', endTime: '19:00' };
const expectedDates = ['2026-11-25', '2026-12-02', '2026-12-09', '2026-12-16'];
const courts = [{ id: 8, name: 'Weekly Court' }];
const tick = () => new Promise(resolve => setImmediate(resolve));
function nodes(node, match) {
  if (!node || typeof node !== 'object') return [];
  if (Array.isArray(node)) return node.flatMap(child => nodes(child, match));
  return [...(match(node) ? [node] : []), ...nodes(node.props?.children, match)];
}
function text(node) {
  if (node == null || typeof node === 'boolean') return '';
  if (typeof node === 'string' || typeof node === 'number') return String(node);
  return Array.isArray(node) ? node.map(text).join('') : text(node.props?.children);
}
function render() { fixture.index = 0; fixture.effects = []; return Preview({ courts, courtId: 8, date: request.startDate }); }
async function readEffects() { for (const effect of fixture.effects) effect(); await tick(); return render(); }
before(async () => {
  server = await createServer({ root: fileURLToPath(new URL('..', import.meta.url)), server: { middlewareMode: true, hmr: false }, appType: 'custom', plugins: [{
    name: 'weekly-preview-hook-adapter', enforce: 'pre',
    transform(code, id) {
      if (!id.replaceAll('\\', '/').endsWith('/components/shared/recurring-booking-preview.jsx')) return;
      return code.replace("from 'react'", "from 'weekly-test-hooks'").replace("from 'react-router-dom'", "from 'weekly-test-router'");
    },
    resolveId(id) { if (id.startsWith('weekly-test-')) return '\0' + id; },
    load(id) {
      if (id === '\0weekly-test-hooks') return 'export const useState=initial=>globalThis.__weeklyTest.useState(initial);export const useEffect=effect=>globalThis.__weeklyTest.effects.push(effect);';
      if (id === '\0weekly-test-router') return 'export const useSearchParams=()=>[new URLSearchParams(globalThis.__weeklyTest.search),value=>{globalThis.__weeklyTest.search=value.toString()}];';
    },
  }] });
  ({ getRecurringBookingPreview: preview, weeklyBookingDates: dates } = await server.ssrLoadModule('/src/services/recurringBookingPreview.js'));
  ({ default: client } = await server.ssrLoadModule('/src/config/axiosClient.js'));
  ({ default: Preview } = await server.ssrLoadModule('/src/components/shared/recurring-booking-preview.jsx'));
});
after(async () => { await server?.close(); delete globalThis.__weeklyTest; });
beforeEach(() => {
  fixture = { index: 0, slots: [], effects: [], calls: [], search: '', conflict: null };
  fixture.useState = initial => {
    const index = fixture.index++;
    if (!(index in fixture.slots)) fixture.slots[index] = typeof initial === 'function' ? initial() : initial;
    return [fixture.slots[index], value => { fixture.slots[index] = typeof value === 'function' ? value(fixture.slots[index]) : value; }];
  };
  globalThis.__weeklyTest = fixture;
  globalThis.localStorage = { getItem: () => null };
  client.defaults.adapter = async config => {
    fixture.calls.push(config);
    return { status: 200, statusText: 'OK', config, headers: {}, data: [{ timeSlotId: 51, startTime: '18:00:00', endTime: '19:00:00',
      price: config.params.date === expectedDates[0] ? 150000 : 175000, isPast: false,
      isOccupied: config.params.date === fixture.conflict, isAvailable: config.params.date !== fixture.conflict }] };
  };
});
test('weekly dates use calendar days across month/year boundaries and reject invalid dates', () => {
  assert.deepEqual(dates(request.startDate), expectedDates);
  assert.deepEqual(dates('2026-12-23'), ['2026-12-23', '2026-12-30', '2027-01-06', '2027-01-13']);
  assert.throws(() => dates('2026-02-30'));
});
test('four free dates read real per-date prices without a booking/payment write', async () => {
  const result = await preview(request);
  assert.deepEqual(result.rows.map(row => row.date), expectedDates);
  assert.ok(result.rows.every(row => row.status === 'AVAILABLE'));
  assert.equal(result.referenceTotal, 675000);
  assert.equal(result.savedCount, 0);
  assert.ok(fixture.calls.every(call => call.method === 'get' && call.url === '/courts/8/availability'));
});
for (const occupancy of ['Booking', 'Match']) {
  test('third date occupied by ' + occupancy + ' is not hidden or turned into a partial booking', async () => {
    fixture.conflict = expectedDates[2];
    const result = await preview(request);
    assert.deepEqual(result.rows.map(row => row.status), ['AVAILABLE', 'AVAILABLE', 'CONFLICT', 'AVAILABLE']);
    assert.equal(result.savedCount, 0);
    assert.deepEqual(await preview(request), result);
    assert.equal(fixture.calls.length, 8);
    assert.ok(fixture.calls.every(call => call.method === 'get'));
  });
}
test('missing hours, duplicate slots, incomplete coverage and API failures fail closed', async () => {
  assert.ok((await preview(request, async () => [])).rows.every(row => row.status === 'NOT_OFFERED' && row.price === null));
  const slot = { timeSlotId: 51, startTime: '18:00:00', endTime: '19:00:00', price: 100, isAvailable: true };
  assert.ok((await preview(request, async () => [slot, slot])).rows.every(row => row.status === 'UNKNOWN'));
  assert.ok((await preview(request, async () => [{ ...slot, endTime: '18:30:00' }])).rows.every(row => row.status === 'NOT_OFFERED'));
  const result = await preview(request, async () => { throw new Error('API offline'); });
  assert.ok(result.rows.every(row => row.status === 'UNKNOWN'));
  assert.equal(result.referenceTotal, null);
  await assert.rejects(preview({ ...request, endTime: '17:00' }));
});
test('actual React preview persists its inputs in URL and F5 rereads, never claims a saved series', async () => {
  let tree = render();
  nodes(tree, node => node.type === 'form')[0].props.onSubmit({ preventDefault() {} });
  render(); tree = await readEffects();
  assert.equal(new URLSearchParams(fixture.search).get('weeklyStart'), request.startDate);
  assert.match(text(tree), /0 buổi/);
  assert.ok(nodes(tree, node => node.props?.disabled && text(node).includes('chưa hỗ trợ')).length);
  const persisted = fixture.search;
  fixture.slots = [];
  render(); tree = await readEffects();
  assert.equal(fixture.search, persisted);
  assert.match(text(tree), /2026-12-09/);
  assert.match(text(tree), /không phải lịch đã đặt/);
  assert.equal(fixture.calls.length, 8);
  assert.ok(fixture.calls.every(call => call.method === 'get'));
});
test('React shows the third conflict and zero new saves, matching the read-only operation', async () => {
  fixture.conflict = expectedDates[2];
  fixture.search = new URLSearchParams({ weeklyPreview: '1', weeklyCourt: '8', weeklyStart: request.startDate, weeklyFrom: '18:00', weeklyTo: '19:00' }).toString();
  render();
  const tree = await readEffects();
  const rows = nodes(tree, node => node.type === 'tbody')[0].props.children;
  assert.equal(rows.length, 4);
  assert.match(text(rows[2]), /2026-12-09/);
  assert.match(text(rows[2]), /Không còn trống/);
  assert.match(text(tree), /Đã lưu từ thao tác này: 0 buổi/);
  assert.ok(fixture.calls.every(call => call.method === 'get'));
});
