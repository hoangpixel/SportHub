import test from 'node:test';
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { buildSlotColumns, buildCourtSlotColumns, gridCellState, pricedSelection, validateAvailability, venueDate, venueTime, shiftVenueDate } from '../src/services/court-contract.mjs';

const date = '2026-11-19';
const now = Date.parse(`${date}T12:31:00+07:00`);
const slot = (id, start, end, flags = {}) => ({ timeSlotId: id, startTime: `${start}:00`, endTime: `${end}:00`,
  price: 90000, isAvailable: true, isPast: false, isOccupied: false, ...flags });
const state = (entry, clock = now) => gridCellState(buildSlotColumns([entry])[0], [entry], date, clock);

test('venue grid excludes global 60/90-minute and 06:00-19:00 catalog slots not configured on its courts', () => {
  const halfHours = Array.from({ length: 34 }, (_, index) => {
    const time = minutes => `${String(Math.floor(minutes / 60)).padStart(2, '0')}:${String(minutes % 60).padStart(2, '0')}`;
    return slot(index + 2, time(360 + index * 30), time(390 + index * 30));
  });
  const catalog = [slot(1, '06:00', '19:00'), slot(36, '06:00', '07:00'), slot(53, '06:00', '07:30'), ...halfHours];
  const columns = buildCourtSlotColumns([3, 4, 5].map(courtId => ({ courtId, baseSlots: halfHours, catalog })));
  assert.equal(columns.length, 34);
  assert.deepEqual(columns.map(column => column.id), halfHours.map(entry => entry.timeSlotId));
  assert.deepEqual(columns.slice(0, 3).map(column => column.label), ['06:00 - 06:30', '06:30 - 07:00', '07:00 - 07:30']);
  assert.equal(columns.find(column => '12:31' >= column.start && '12:31' < column.end).label, '12:30 - 13:00');
  assert.equal(columns.some(column => [1, 36, 53].includes(column.id)), false);
});

test('base slots define columns but cannot grant availability when the availability request fails', () => {
  const baseSlots = [slot(16, '13:00', '13:30')];
  const columns = buildCourtSlotColumns([{ courtId: 3, baseSlots, slots: null }]);
  assert.equal(columns.length, 1);
  assert.equal(gridCellState(columns[0], null, date, now).status, 'unknown');
  assert.throws(() => pricedSelection(columns, null, date, now));
  assert.deepEqual(buildCourtSlotColumns([{ courtId: 3, baseSlots: null, slots: null }]), []);
});

test('real configured 60/90-minute slots remain whole and dated court columns do not leak catalog data', () => {
  const hour = slot(36, '06:00', '07:00');
  const ninetyMinutes = slot(53, '06:00', '07:30');
  assert.deepEqual(buildCourtSlotColumns([{ baseSlots: [hour] }]).map(column => column.id), [36]);
  assert.deepEqual(buildCourtSlotColumns([{ baseSlots: [ninetyMinutes] }]).map(column => column.label), ['06:00 - 07:30']);
  assert.deepEqual(buildCourtSlotColumns([{ baseSlots: [] }]), []);
  assert.deepEqual(buildCourtSlotColumns([{ baseSlots: null, slots: [hour] }]).map(column => column.id), [36]);
});

test('19/11/2026 at 12:31: three courts retain independent real 30-minute slot IDs and prices', () => {
  for (const [courtId, price] of [[3, 100000], [4, 140000], [5, 90000]]) {
    const entries = [slot(14, '12:00', '12:30', { isPast: true, isAvailable: false }),
      slot(15, '12:30', '13:00', { isPast: true, isAvailable: false }), slot(16, '13:00', '13:30')]
      .map(entry => ({ ...entry, price }));
    const columns = buildSlotColumns(entries);
    assert.deepEqual(columns.map(column => column.id), [14, 15, 16], `court ${courtId}`);
    assert.equal(gridCellState(columns[0], entries, date, now).status, 'past');
    assert.equal(gridCellState(columns[1], entries, date, now).status, 'in-progress');
    assert.equal(gridCellState(columns[2], entries, date, now), undefined);
    assert.equal(pricedSelection([columns[2]], entries, date, now)[0].price, price);
    assert.throws(() => pricedSelection([columns[1]], entries, date, now));
  }
});

test('past/current/future boundaries are based on actual UTC+7 instants', () => {
  const entry = slot(16, '13:00', '13:30');
  assert.equal(state(entry, Date.parse(`${date}T12:59:59+07:00`)), undefined);
  assert.equal(state(entry, Date.parse(`${date}T13:00:00+07:00`)).status, 'in-progress');
  assert.equal(state(entry, Date.parse(`${date}T13:29:59+07:00`)).status, 'in-progress');
  assert.equal(state(entry, Date.parse(`${date}T13:30:00+07:00`)).status, 'past');
});

test('midnight TimeSpan remains the next midnight, never an invalid Date', () => {
  const entry = { ...slot(40, '23:30', '24:00'), endTime: '1.00:00:00' };
  assert.equal(state(entry, Date.parse(`${date}T23:29:59+07:00`)), undefined);
  assert.equal(state(entry, Date.parse(`${date}T23:45:00+07:00`)).status, 'in-progress');
  assert.equal(state(entry, Date.parse('2026-11-20T00:00:00+07:00')).status, 'past');
  assert.equal(buildSlotColumns([entry])[0].id, 40);
});

test('API failure, missing flags, mismatched times and future isPast are unknown, never selectable', () => {
  const entry = slot(16, '13:00', '13:30');
  const column = buildSlotColumns([entry])[0];
  for (const availability of [null, undefined, [{ ...entry, isPast: true, isAvailable: false }],
    [{ ...entry, isOccupied: undefined }], [{ ...entry, startTime: '14:00:00', endTime: '14:30:00' }]]) {
    assert.deepEqual(gridCellState(column, availability, date, now), { status: 'unknown', label: 'Không có dữ liệu' });
    assert.throws(() => pricedSelection([column], availability, date, now));
  }
  assert.throws(() => validateAvailability([{ ...entry, isPast: undefined }]));
});

test('closed schedule, missing price, occupied and unknown are distinct per court', () => {
  const entry = slot(16, '13:00', '13:30');
  const column = buildSlotColumns([entry])[0];
  const schedule = [{ dayOfWeek: 4, openTime: '06:00:00', closeTime: '23:00:00', isClosed: false }];
  assert.equal(gridCellState(column, [], date, now, schedule).status, 'no-price');
  assert.equal(gridCellState(column, [], date, now, [{ ...schedule[0], isClosed: true }]).status, 'unavailable');
  assert.equal(gridCellState(column, [], date, now).status, 'unknown');
  assert.equal(state({ ...entry, isAvailable: false }).status, 'unavailable');
  assert.equal(state({ ...entry, isOccupied: true, isAvailable: false }).status, 'occupied');
  assert.equal(state(entry), undefined);
});

test('venue date and day navigation use Vietnam calendar even around DST and midnight', () => {
  assert.equal(venueDate(Date.parse('2026-11-18T17:00:00Z')), date);
  assert.equal(venueTime(now), '12:31');
  assert.equal(shiftVenueDate('2026-03-08', 1), '2026-03-09');
  assert.equal(shiftVenueDate('2026-11-01', -1), '2026-10-31');
  assert.equal(shiftVenueDate('2026-12-31', 1), '2027-01-01');
});

test('host timezone and DST do not change grid status or the venue date', () => {
  const contract = new URL('../src/services/court-contract.mjs', import.meta.url).href;
  const script = `import { venueDate, venueTime, gridCellState, buildSlotColumns } from ${JSON.stringify(contract)};
    const now = ${now}; const entry = ${JSON.stringify(slot(16, '13:00', '13:30'))};
    console.log(JSON.stringify([venueDate(now), venueTime(now),
      gridCellState(buildSlotColumns([entry])[0], [entry], '${date}', now) ?? 'available']));`;
  for (const timezone of ['UTC', 'Asia/Bangkok', 'America/New_York', 'Europe/Berlin']) {
    const result = execFileSync(process.execPath, ['--input-type=module', '-e', script], {
      env: { ...process.env, TZ: timezone }, encoding: 'utf8'
    });
    assert.deepEqual(JSON.parse(result), [date, '12:31', 'available'], timezone);
  }
});
