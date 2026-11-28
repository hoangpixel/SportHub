import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { fileURLToPath } from 'node:url';
import { createServer } from 'vite';

const base = process.env.SPORTHUB_RECURRING_API_URL;
if (!base) throw new Error('Use tests/Run-RecurringBookingValidation.ps1 with its isolated test database.');
async function http(path, { method = 'GET', token, body, status = 200 } = {}) {
  const response = await fetch(base + path, { method, headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: 'Bearer ' + token } : {}) }, body: body === undefined ? undefined : JSON.stringify(body) });
  const data = await response.json();
  assert.equal(response.status, status, method + ' ' + path + ': ' + JSON.stringify(data));
  return data;
}
const login = async () => (await http('/auth/login', { method: 'POST', body: { usernameOrEmail: 'weekly_customer', password: 'Weekly_Test_2026!' } })).accessToken;
const token = await login();
globalThis.localStorage = { getItem: key => key === 'accessToken' ? token : null };
const server = await createServer({ root: fileURLToPath(new URL('..', import.meta.url)), server: { middlewareMode: true, hmr: false }, appType: 'custom' });
try {
  const { getRecurringBookingPreview, weeklyBookingDates } = await server.ssrLoadModule('/src/services/recurringBookingPreview.js');
  const { createPrivateBooking } = await server.ssrLoadModule('/src/services/bookingService.js');
  const { default: client } = await server.ssrLoadModule('/src/config/axiosClient.js');
  client.defaults.baseURL = base;
  const calls = [];
  const interceptor = client.interceptors.request.use(config => { calls.push({ method: config.method, url: config.url }); return config; });
  const response = await http('/courts?pageSize=100');
  const courts = response.items ?? response;
  const court = name => { const found = courts.find(item => item.name === name); assert.ok(found, name); return found; };
  const tomorrow = new Date(Date.now() + 7 * 3600000 + 86400000);
  while (tomorrow.getUTCDay() !== 3) tomorrow.setUTCDate(tomorrow.getUTCDate() + 1);
  const startDate = tomorrow.toISOString().slice(0, 10);
  const dates = weeklyBookingDates(startDate);
  const before = await http('/bookings/mine', { token });
  const persisted = rows => rows.map(row => [row.id, row.status, row.bookingDate, row.totalAmount]);
  for (const name of ['Weekly Free', 'Weekly Booking Conflict', 'Weekly Match Conflict']) {
    const request = { courtId: court(name).id, startDate, startTime: '18:00', endTime: '19:00' };
    const preview = await getRecurringBookingPreview(request);
    assert.deepEqual(preview.rows.map(row => row.date), dates);
    assert.deepEqual(preview.rows.map(row => row.status), name === 'Weekly Free'
      ? ['AVAILABLE', 'AVAILABLE', 'AVAILABLE', 'AVAILABLE'] : ['AVAILABLE', 'AVAILABLE', 'CONFLICT', 'AVAILABLE']);
    assert.deepEqual(preview.rows.map(row => row.price), [150000, 175000, 175000, 175000]);
    assert.equal(preview.savedCount, 0);
    assert.equal(preview.referenceTotal, 675000);
    assert.deepEqual(await getRecurringBookingPreview(request), preview);
    console.log('WEEKLY_READ_PASS ' + name + ' courtId=' + request.courtId + ' dates=' + dates.join(',') + ' saved=0');
  }
  assert.equal(calls.length, 24);
  assert.ok(calls.every(call => call.method === 'get' && call.url.endsWith('/availability')));
  assert.deepEqual(persisted(await http('/bookings/mine', { token })), persisted(before));
  client.interceptors.request.eject(interceptor);
  const legacy = court('Weekly Private Legacy');
  const slots = await http('/courts/' + legacy.id + '/availability?date=' + dates[1]);
  const request = { courtId: legacy.id, date: dates[1], timeSlotIds: [slots[0].timeSlotId], expectedTotal: 175000, requestId: randomUUID() };
  const created = await createPrivateBooking(request);
  assert.equal(created.status, 'PENDING');
  const replay = await createPrivateBooking(request);
  assert.equal(replay.id, created.id);
  const reloaded = await http('/bookings/' + created.id, { token: await login() });
  assert.equal(reloaded.totalAmount, 175000);
  assert.equal(reloaded.bookingDate.slice(0, 10), dates[1]);
  assert.equal(reloaded.slots.length, 1);
  assert.equal((await http('/bookings/mine', { token })).length, before.length + 1);
  console.log('PRIVATE_LEGACY_PASS bookingId=' + created.id + ' replay=same-id fresh-read=one-session');
  console.log('RECURRING_READINESS_HTTP_PASS: real FE service/API/MySQL; no series write endpoint implemented or invoked.');
} finally {
  await server.close();
}
