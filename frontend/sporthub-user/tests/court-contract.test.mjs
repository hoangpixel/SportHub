import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import vm from 'node:vm';
import { validateAvailability, buildSlotColumns, buildCourtTimeline, courtTimelineSlots, gridCellState, pricedSelection, slotMinutes, deduplicatePrices, editableCourtStatus } from '../src/services/court-contract.mjs';
import { getBookingDurationStarts } from '../src/services/bookingSelection.js';

const date = '2099-11-19';
const slot = (id = 55, startTime = '09:00:00', endTime = '10:30:00', price = 270000) =>
  ({ timeSlotId: id, startTime, endTime, price, isAvailable: true, isPast: false, isOccupied: false });
const source = file => readFileSync(new URL(`../src/${file}`, import.meta.url), 'utf8');

test('duration suggestions use exact consecutive real slots and one price per ID', () => {
  const availability = [slot(1, '08:00:00', '09:00:00', 100), slot(2, '09:00:00', '09:30:00', 50)];
  const timeline = buildSlotColumns(availability);
  const starts = getBookingDurationStarts(availability, timeline, 90, date, 0);
  assert.deepEqual(starts.map(item => item.start), ['08:00']);
  assert.deepEqual(starts[0].indices, [0, 1]);
  assert.equal(starts[0].totalPrice, 150);
  assert.deepEqual(getBookingDurationStarts(availability, timeline, 120, date, 0), []);
  availability[1].isOccupied = true;
  availability[1].isAvailable = false;
  assert.deepEqual(getBookingDurationStarts(availability, timeline, 90, date, 0), []);
});

test('court editor normalizes legacy status without losing maintenance or suspended state', () => {
  for (const [stored, editable] of [
    ['available', 'AVAILABLE'], ['ACTIVE', 'AVAILABLE'], ['maintenance', 'MAINTENANCE'],
    ['unavailable', 'UNAVAILABLE'], ['inactive', 'UNAVAILABLE'], ['CLOSED', 'UNAVAILABLE'],
    [null, 'AVAILABLE'],
  ]) assert.equal(editableCourtStatus(stored), editable);
});

function loadService(client) {
  const code = source('services/venueService.js').replace(/^import .*;$/gm, '').replace(/^export /gm, '');
  const context = { axiosClient: client, validateAvailability, Intl, FormData,
    localStorage: { getItem() { throw new Error('Import must not read local data'); } } };
  vm.createContext(context);
  vm.runInContext(code + '\n;globalThis.service = { updateVenueSafe, getAvailability, getCourtBaseSlots, deleteVenue, deactivateCourt, getCourts, uploadImage };', context);
  // Import above must not read storage. An explicit write may inspect the current
  // session to enforce the merged in-flight identity guard.
  context.localStorage.getItem = key => key === 'accessToken' ? 'synthetic-current-session' : null;
  return context.service;
}

test('90-minute slot maps to exactly one real ID, never 55/10/11', () => {
  const columns = buildSlotColumns([slot()]);
  assert.deepEqual(columns.map(column => column.id), [55]);
  assert.equal(slotMinutes(columns[0]), 90);
  assert.equal(pricedSelection(columns, [slot()], date, 0)[0].price, 270000);
});

test('mixed court durations share a timeline without adding foreign slots or prices to another court', () => {
  const first = { baseSlots: [slot(55, '17:00:00', '18:30:00', 270000)] };
  const second = { baseSlots: [
    slot(7, '17:00:00', '17:30:00', 70000),
    slot(8, '17:30:00', '18:00:00', 70000),
    slot(9, '18:00:00', '18:30:00', 70000),
  ] };
  const timeline = buildCourtTimeline([first, second]);
  assert.deepEqual(timeline.map(column => column.label), ['17:00 - 17:30', '17:30 - 18:00', '18:00 - 18:30']);
  const firstRow = courtTimelineSlots(first, timeline);
  const secondRow = courtTimelineSlots(second, timeline);
  assert.deepEqual(firstRow.map(column => [column.id, column.columnStart, column.columnSpan]), [[55, 2, 3]]);
  assert.deepEqual(secondRow.map(column => [column.id, column.columnStart, column.columnSpan]), [[7, 2, 1], [8, 3, 1], [9, 4, 1]]);
  assert.equal(gridCellState(firstRow[0], first.baseSlots, date, 0), undefined);
  assert.equal(pricedSelection(firstRow, first.baseSlots, date, 0)[0].price, 270000);
  assert.equal(pricedSelection(secondRow, second.baseSlots, date, 0).length, 3);
  assert.deepEqual(courtTimelineSlots(first, buildCourtTimeline([first])).map(column => column.id), [55]);
});

for (const [end, minutes, price] of [['09:30:00', 30, 70000], ['10:00:00', 60, 130000], ['10:30:00', 90, 180000]]) {
  test(`${minutes}-minute slot keeps its exact backend price`, () => {
    const data = [slot(7, '09:00:00', end, price)];
    const selected = pricedSelection(buildSlotColumns(data), data, date, 0);
    assert.equal(selected[0].price, price);
    assert.equal(slotMinutes(selected[0]), minutes);
  });
}

test('zero price is valid; null price, null ID, invalid time and unknown availability are not', () => {
  assert.equal(validateAvailability([slot(55, '09:00:00', '10:00:00', 0)])[0].price, 0);
  for (const invalid of [null, {}, [null], [{ ...slot(), price: null }], [{ ...slot(), timeSlotId: null }],
    [{ ...slot(), isAvailable: undefined }], [{ ...slot(), startTime: '29:00:00' }]]) {
    assert.throws(() => validateAvailability(invalid));
  }
  assert.throws(() => pricedSelection(buildSlotColumns([slot()]), [], date, 0));
});

test('midnight TimeSpan is rendered as 24:00, preserving its ID and duration', () => {
  const data = validateAvailability([slot(9, '23:00:00', '1.00:00:00', 100)]);
  const columns = buildSlotColumns(data);
  assert.equal(columns[0].end, '24:00');
  assert.equal(slotMinutes(columns[0]), 60);
});

test('occupied, past, overlapping and non-contiguous selections are rejected', () => {
  for (const unavailable of [{ ...slot(), isOccupied: true }, { ...slot(), isPast: true }, { ...slot(), isAvailable: false }]) {
    assert.throws(() => pricedSelection(buildSlotColumns([unavailable]), [unavailable], date, 0));
  }
  for (const other of [slot(56, '10:00:00', '11:00:00'), slot(57, '11:00:00', '12:00:00')]) {
    const data = [slot(), other];
    assert.throws(() => pricedSelection(buildSlotColumns(data), data, date, 0));
  }
  const data = [slot(), slot(56, '10:30:00', '11:00:00', 50000)];
  assert.equal(pricedSelection(buildSlotColumns(data), data, date, 0).reduce((sum, item) => sum + item.price, 0), 320000);
});

test('price deduplication preserves disjoint effective periods and conflicting amounts', () => {
  const first = { timeSlotId: 1, dayOfWeek: '', price: 10, effectiveFrom: '2026-01-01', effectiveTo: '2026-01-31', isActive: true };
  const second = { ...first, effectiveFrom: '2026-02-01', effectiveTo: '2026-02-28' };
  assert.deepEqual(deduplicatePrices([first, { ...first }, second, { ...first, price: 20 }]), [first, second, { ...first, price: 20 }]);
});

test('service import performs no API writes or administrative login', async () => {
  let writes = 0;
  const service = loadService({ put: async () => { writes++; }, post: async () => { throw new Error('No admin login'); } });
  assert.equal(writes, 0);
  await service.updateVenueSafe(1, { name: 'Owner venue' });
  assert.equal(writes, 1);
});

test('base-slot service uses the existing per-court/date endpoint and validates its response', async () => {
  const calls = [];
  const service = loadService({ get: async (url, options) => {
    calls.push({ url, options });
    return { data: [slot()] };
  } });
  assert.equal((await service.getCourtBaseSlots(3, '2026-11-19'))[0].timeSlotId, 55);
  assert.equal(calls[0].url, '/courts/3/base-slots');
  assert.equal(calls[0].options.params.date, '2026-11-19');
  const invalid = loadService({ get: async () => ({ data: null }) });
  await assert.rejects(invalid.getCourtBaseSlots(3, '2026-11-19'));
  const failed = loadService({ get: async () => { throw new Error('Unavailable'); } });
  await assert.rejects(failed.getCourtBaseSlots(3, '2026-11-19'), /Unavailable/);
});

for (const status of [401, 403, 500]) {
  test(`update and availability propagate HTTP ${status}, without fallback`, async () => {
    const error = { response: { status }, message: 'Backend denied' };
    const service = loadService({ put: async () => { throw error; }, get: async () => { throw error; } });
    await assert.rejects(service.updateVenueSafe(1, {}), value => value === error);
    await assert.rejects(service.getAvailability(1, date), value => value === error);
  });
}

test('availability rejects malformed API data instead of fabricating available cells', async () => {
  const service = loadService({ get: async () => ({ data: {} }) });
  await assert.rejects(service.getAvailability(1, date));
});

test('court collection follows backend pagination metadata beyond the first 100 rows', async () => {
  const calls = [];
  const service = loadService({ get: async (url, { params }) => {
    calls.push(params.pageNumber || 1);
    return { data: { page: params.pageNumber || 1, size: 100, totalPages: 2, totalItems: 101,
      items: params.pageNumber === 2 ? [{ id: 101 }] : Array.from({ length: 100 }, (_, index) => ({ id: index + 1 })) } };
  } });
  assert.equal((await service.getCourts()).length, 101);
  assert.deepEqual(calls, [1, 2]);
});

test('venue deletion and court deactivation use their respective endpoints', async () => {
  const calls = [];
  const service = loadService({
    delete: async url => calls.push(['DELETE', url]),
    put: async (url, _body, { params }) => calls.push(['PUT', url, params.isActive]),
  });
  await service.deleteVenue(4);
  await service.deactivateCourt(7);
  assert.deepEqual(calls, [['DELETE', '/owner/venues/4'], ['PUT', '/owner/courts/7/status', false]]);
});

for (const [file, handler, api, setter] of [
  ['admin/pages/venues.jsx', 'handleDeleteClick', 'deleteVenue', 'setVenueList'],
  ['admin/pages/venue-detail.jsx', 'handleDeleteCourtClick', 'deleteCourt', 'setCourtList']
]) {
  for (const fails of [true, false]) {
    test(`${handler}: ${fails ? 'failure preserves state and reports error' : 'success updates only after API resolves'}`, async () => {
      const text = source(file);
      const start = text.indexOf(`const ${handler} = `) + `const ${handler} = `.length;
      const end = text.indexOf('\n    };', start) + '\n    }'.length;
      const functionSource = text.slice(start, end).replace(/\\n/g, '\n');
      const calls = [];
      const context = { canManageCourts: true, confirmDeleteAlert: async () => true, apiError: error => error.message,
        showToast: (message, type) => calls.push(type),
        [api]: async () => { calls.push('api'); if (fails) throw new Error('Forbidden'); },
        setCourts: update => assert.deepEqual(update([{ venueId: 1 }, { venueId: 2 }]), [{ venueId: 2 }]),
        [setter]: update => {
          const rows = [{ id: 1 }, { id: 2 }];
          assert.deepEqual(update(rows), [rows[1]]);
          calls.push('state');
        } };
      vm.createContext(context);
      const callback = vm.runInContext(`(${functionSource})`, context);
      await callback({ id: 1, name: 'Court' }, { stopPropagation() {} });
      assert.deepEqual(calls, fails ? ['api', 'error'] : ['api', 'state', 'success']);
    });
  }
}

test('failed upload is rejected and FormModal never stores a blob URL', async () => {
  const service = loadService({ post: async () => { throw new Error('Upload failed'); } });
  await assert.rejects(service.uploadImage(new Blob(['image']), 'venues'));
  assert.doesNotMatch(source('components/shared/FormModal.jsx'), /createObjectURL/);
});

test('price save/apply does not close its modal', () => {
  assert.doesNotMatch(source('admin/components/schedule/court-configuration.jsx'), /onOpenChange\?\.|onClose\?\./);
  const page = source('admin/pages/venue-detail.jsx');
  assert.match(page, /onSaved=\{\(\) => reloadData\(\{ background: true \}\)\}/);
});

test('price editor closes only through its explicit close button', () => {
  const page = source('admin/pages/venue-detail.jsx');
  const handler = page.match(/<Dialog\s+open=\{!!configuringCourt\}\s+onOpenChange=\{([\s\S]*?)\}\s*>/)[1];
  for (const reason of ['close-press', 'outside-press', 'escape-key', 'focus-out', 'imperative-action', 'none']) {
    const calls = [];
    const onOpenChange = vm.runInNewContext(`(${handler})`, {
      setConfiguringCourt: value => calls.push(value)
    });
    onOpenChange(false, { reason, cancel: () => calls.push('cancelled') });
    assert.deepEqual(calls, reason === 'close-press' ? [null] : ['cancelled']);
    calls.length = 0;
    onOpenChange(true, { reason, cancel: () => calls.push('cancelled') });
    assert.deepEqual(calls, []);
  }
});
