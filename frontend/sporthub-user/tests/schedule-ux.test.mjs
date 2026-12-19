import test from 'node:test';
import assert from 'node:assert/strict';
import { act, useCallback, useState } from 'react';
import * as contract from '../src/services/court-contract.mjs';
import { loadComponent, render, element, wrapper, icons } from './helpers/render-component.mjs';

const now = Date.parse('2026-11-19T12:31:00+07:00');
const slot = (timeSlotId, startTime, endTime, price = 100) => ({ timeSlotId, startTime: `${startTime}:00`,
  endTime: `${endTime}:00`, price, isAvailable: true, isOccupied: false, isPast: false });
const halfHours = Array.from({ length: 34 }, (_, index) => {
  const time = minutes => `${String(Math.floor(minutes / 60)).padStart(2, '0')}:${String(minutes % 60).padStart(2, '0')}`;
  return { ...slot(index + 100, time(360 + index * 30), time(390 + index * 30)), isPeak: index === 13 };
});

test('timeline focus uses Vietnam time, gap/closed-day boundaries and real 30/60/90-minute IDs', () => {
  const columns = contract.buildSlotColumns([slot(1, '12:00', '12:30'), slot(2, '12:30', '13:30'), slot(3, '13:30', '15:00')]);
  assert.equal(contract.timelineFocusIndex(columns, '2026-11-19', now), 1);
  assert.deepEqual(columns.map(column => column.id), [1, 2, 3]);
  assert.equal(contract.timelineFocusIndex(columns, '2026-11-20', now), 0);
  assert.equal(contract.timelineFocusIndex(columns, '2026-11-18', now), 0);
  assert.equal(contract.timelineFocusIndex(columns, '2026-11-19', Date.parse('2026-11-19T01:00+07:00')), 0);
  assert.equal(contract.timelineFocusIndex(columns, '2026-11-19', Date.parse('2026-11-19T23:00+07:00')), 2);
  assert.equal(contract.timelineFocusIndex([columns[0], columns[2]], '2026-11-19', now), 1);
  const midnight = contract.buildSlotColumns([slot(9, '23:00', '1.00:00')])[0];
  assert.equal(midnight.end, '24:00');
  assert.equal(contract.isCurrentVenueSlot(midnight, '2026-11-19', Date.parse('2026-11-19T16:59:59Z')), true);
  assert.equal(contract.isCurrentVenueSlot(midnight, '2026-11-19', Date.parse('2026-11-19T17:00:00Z')), false);
});

test('peak markers use explicit API flags even at equal prices; expensive legacy rows stay unknown', () => {
  const data = [slot(1, '07:00', '07:30', 999), { ...slot(2, '07:30', '08:00', 100), isPeak: true },
    { ...slot(3, '08:00', '09:00', 100), isPeak: false }, { ...slot(4, '09:00', '10:00', 100), isPeak: true },
    slot(5, '10:00', '11:30', 1000), slot(6, '17:00', '17:30', 0)];
  assert.deepEqual([...contract.configuredPeakSlotIds(data)], [2, 4]);
  assert.deepEqual([...contract.configuredPeakSlotIds(null)], []);
  assert.deepEqual([...contract.configuredPeakSlotIds([slot(7, '17:00', '18:00', 200)])], []);
});

test('editor reads effective persisted ranges, never infers peak hours or flags from price differences', () => {
  const prices = [slot(1, '08:00', '08:30', 100), slot(2, '08:30', '09:00', 100), slot(3, '09:00', '09:30', 100),
    { ...slot(1, '08:00', '08:30', 100), dayOfWeek: 4, isPeak: false, peakStartTime: '08:30:00', peakEndTime: '09:30:00' },
    { ...slot(2, '08:30', '09:00', 200), dayOfWeek: 4, isPeak: true, peakStartTime: '08:30:00', peakEndTime: '09:30:00' },
    { ...slot(3, '09:00', '09:30', 200), dayOfWeek: 4, isPeak: true, peakStartTime: '08:30:00', peakEndTime: '09:30:00' },
    { ...slot(4, '17:00', '17:30', 999), effectiveTo: '2026-11-18' },
    { ...slot(5, '19:00', '19:30', 999), isActive: false }];
  assert.deepEqual(contract.configuredPriceDefaults(prices, 30, '2026-11-19'), {
    basePrice: '100', peakPrice: '200', peakStartTime: '08:30', peakEndTime: '09:30',
  });
  assert.equal(contract.configuredPriceDefaults(prices, 30, '2026-11-20').peakStartTime, '');
  assert.equal(contract.configuredPriceDefaults([...prices, slot(6, '11:00', '11:30', 999)], 30, '2026-11-19').peakStartTime, '08:30');
  assert.equal(contract.configuredPriceDefaults([...prices, { ...slot(6, '11:00', '11:30'), isPeak: true,
    peakStartTime: '11:00:00', peakEndTime: '12:00:00' }], 30, '2026-11-19').peakStartTime, '');
  assert.equal(contract.configuredPriceDefaults([], 30, '2026-11-19').basePrice, '');
});

async function schedule({ waitForSlots = false, legacy = false, daySpecific = false } = {}) {
  const oldNow = Date.now;
  const oldInterval = globalThis.setInterval;
  const oldClear = globalThis.clearInterval;
  let clock = now;
  let tick;
  Date.now = () => clock;
  globalThis.setInterval = (callback, delay) => { assert.equal(delay, 30000); tick = callback; return 1; };
  globalThis.clearInterval = () => {};
  const scrolls = [];
  const writes = [];
  const reads = [];
  const navigation = [];
  let legacyData = legacy;
  const datedSlots = (id, date) => id === 3
    ? [slot(201, '06:00', '07:00'), slot(202, '12:00', '13:00', 200)]
    : halfHours.map(item => ({ ...item,
      isPeak: legacyData ? null : id === 2 ? false : daySpecific && date !== '2026-11-19'
        ? date === '2026-11-20' && item.timeSlotId === 115 : item.isPeak,
      price: legacyData && item.timeSlotId === 113 ? 999 : item.price }));
  let resolveSlots;
  const ready = waitForSlots ? new Promise(resolve => { resolveSlots = resolve; }) : Promise.resolve();
  const { ScheduleGrid } = loadComponent('admin/components/schedule/schedule-grid.jsx', {
    '@/services/court-contract.mjs': contract,
    'react-router-dom': { useNavigate: () => (...args) => navigation.push(args), useSearchParams: () => {
      const [params, setParams] = useState(() => new URLSearchParams('venueId=1'));
      const update = useCallback(value => setParams(previous => typeof value === 'function' ? value(previous) : value), []);
      return [params, update];
    } },
    'lucide-react': icons,
    '@/admin/components/schedule/time-slot-manager': { TimeSlotManager: () => null },
    '@/admin/components/bookings/create-customer-booking': { CustomerBookingDialog: ({ open, initialSelection, onCreated, onOpenBooking }) => open
      ? element('div', { role: 'dialog', 'data-prefill': JSON.stringify(initialSelection) },
        element('button', { onClick: () => onCreated({ id: 99 }, initialSelection.date) }, 'Lưu phiếu mẫu'),
        element('button', { onClick: () => onOpenBooking({ id: 99 }, initialSelection.date) }, 'Mở chi tiết phiếu')) : null },
    '@/components/ui/button': { Button: ({ children, variant, size, ...props }) => element('button', props, children) },
    '@/components/ui/card': { Card: wrapper, CardContent: ({ children, ref, ...props }) => element('div', {
      ...props, ref: node => { if (ref) ref.current = node;
        if (node) { Object.defineProperty(node, 'clientWidth', { value: 640, configurable: true });
          node.scrollTo = options => { node.scrollLeft = options.left; scrolls.push(options); }; } },
    }, children) },
    '@/components/ui/select': { Select: ({ value, onValueChange, children }) => element('select', {
      'aria-label': 'Chọn cơ sở', value, onChange: event => onValueChange(event.target.value),
    }, children), SelectTrigger: () => null, SelectValue: () => null,
    SelectContent: ({ children }) => children, SelectItem: ({ value, children }) => element('option', { value }, children) },
    '@/components/ui/dialog': { Dialog: ({ open, children }) => open ? element('div', { role: 'dialog' }, children) : null,
      DialogContent: wrapper, DialogDescription: wrapper, DialogFooter: wrapper, DialogHeader: wrapper, DialogTitle: wrapper },
    '@/components/ui/input': { Input: props => element('input', props) },
    '@/components/ui/label': { Label: props => element('label', props) },
    '@/components/shared': { StatusBadge: wrapper, bookingStatusMeta: {} },
    '@/services/venueService': {
      getOwnerVenues: async () => [{ id: 1, name: 'Real Madrid' }, { id: 2, name: 'Cơ sở khác' }],
      getOwnerCourts: async venueId => venueId === 1 ? [{ id: 1, name: 'Sân 1' }, { id: 2, name: 'Sân 2' }] : [{ id: 3, name: 'Sân 3' }],
      getCourtBaseSlots: async (id, date) => { reads.push({ api: 'base', id, date }); await ready; return datedSlots(id, date); },
      getAvailability: async (id, date) => { reads.push({ api: 'availability', id, date }); return datedSlots(id, date); },
      getCourtSchedule: async () => Array.from({ length: 7 }, (_, dayOfWeek) => ({ dayOfWeek, openTime: '00:00:00', closeTime: '24:00:00', isClosed: false })),
      reserveCourt: async () => { writes.push('reservation'); throw new Error('Not allowed during UI test'); },
      apiError: error => error.message, formatVND: value => String(value),
    },
    '@/services/toast': { showToast: () => {} },
    '@/services/utils': { cn: (...values) => values.filter(Boolean).join(' ') },
  });
  const view = await render(ScheduleGrid);
  return { ...view, scrolls, writes, reads, navigation, resolveSlots, configurePeak: () => { legacyData = false; },
    async tick(time) { clock = Date.parse(time); await act(async () => tick()); },
    async cleanup() { await view.cleanup(); Date.now = oldNow; globalThis.setInterval = oldInterval; globalThis.clearInterval = oldClear; },
  };
}

test('actual ScheduleGrid scrolls only after slots load, highlights current header and per-court configured peaks', async () => {
  const view = await schedule({ waitForSlots: true });
  try {
    assert.equal(view.scrolls.length, 0);
    await act(async () => view.resolveSlots());
    assert.equal(view.scrolls.at(-1).left, 1300);
    const header = view.container.querySelector('[role="columnheader"][data-current="true"]');
    assert.equal(header.dataset.timeSlotId, '113');
    assert.match(header.textContent, /Hiện tại.*12:30 - 13:00/);
    assert.equal(header.dataset.peak, 'true');
    assert.ok(header.classList.contains('schedule-peak-header'));
    assert.doesNotMatch(header.className, /ring-|bg-emerald|border-r-emerald/);
    assert.ok(header.querySelector('span.bg-primary'));
    const peakCell = view.container.querySelector('[role="gridcell"][data-peak="true"][data-current="true"]');
    assert.ok(peakCell.classList.contains('schedule-peak-cell'));
    assert.ok(!peakCell.classList.contains('schedule-current-cell'));
    assert.match(peakCell.textContent, /Đang trong giờ/);
    assert.ok(peakCell.querySelector('.bg-transparent'));
    assert.equal(view.container.querySelectorAll('[role="gridcell"][data-peak="true"]').length, 1);
    assert.equal(view.container.querySelectorAll('[role="gridcell"][data-current="true"]').length, 2);
    assert.equal(view.container.querySelectorAll('[role="columnheader"][data-time-slot-id]').length, 34);
    const selectable = view.container.querySelector('button[aria-label="Đặt Sân 1 lúc 13:00 - 13:30"]');
    await view.event(selectable, 'click');
    assert.match(view.container.textContent, /Tạo phiếu đặt sân/);
    assert.equal(view.container.querySelectorAll('[role="dialog"]').length, 0);
    assert.deepEqual(view.writes, []);
  } finally { await view.cleanup(); }
});

test('actual ScheduleGrid recalculates date/venue focus and follows current slot on its 30-second clock', async () => {
  const view = await schedule();
  try {
    assert.equal(view.scrolls.at(-1).left, 1300);
    await view.event(view.container.querySelector('button[aria-label="Ngày sau"]'), 'click');
    assert.equal(view.scrolls.at(-1).left, 0);
    assert.equal(view.container.querySelectorAll('[data-current="true"]').length, 0);
    const today = [...view.container.querySelectorAll('button')].find(button => button.textContent === 'Hôm nay');
    await view.event(today, 'click');
    assert.equal(view.scrolls.at(-1).left, 1300);
    view.container.querySelector('.schedule-timeline-scroll').scrollLeft = 0;
    await view.tick('2026-11-19T13:01:00+07:00');
    assert.equal(view.scrolls.at(-1).left, 1400);
    assert.equal(view.container.querySelector('[role="columnheader"][data-current="true"]').dataset.timeSlotId, '114');
    const venue = view.container.querySelector('select');
    venue.value = '2';
    await view.event(venue, 'change');
    assert.equal(view.scrolls.at(-1).left, 200);
    assert.deepEqual([...view.container.querySelectorAll('[role="columnheader"][data-time-slot-id]')].map(node => node.dataset.timeSlotId), ['201', '-2', '202']);
    assert.deepEqual(view.writes, []);
  } finally { await view.cleanup(); }
});

test('schedule opens the shared dialog with selected real slots and routes the saved receipt to booking management', async () => {
  const view = await schedule();
  try {
    await view.flush();
    await view.event(view.container.querySelector('button[aria-label="Đặt Sân 1 lúc 13:00 - 13:30"]'), 'click');
    await view.event(view.container.querySelector('button[aria-label="Đặt Sân 1 lúc 13:30 - 14:00"]'), 'click');
    const create = [...view.container.querySelectorAll('button')].find(button => button.textContent.includes('Tạo phiếu đặt sân ('));
    await view.event(create, 'click');
    const dialog = view.container.querySelector('[role="dialog"]');
    assert.deepEqual(JSON.parse(dialog.dataset.prefill), { venueId: 1, courtId: 1, date: '2026-11-19', slotIds: [114, 115] });
    await view.event([...dialog.querySelectorAll('button')].find(button => button.textContent === 'Lưu phiếu mẫu'), 'click');
    await view.flush();
    assert.deepEqual(JSON.parse(view.container.querySelector('[role="dialog"]').dataset.prefill).slotIds, [114, 115]);
    await view.event([...dialog.querySelectorAll('button')].find(button => button.textContent === 'Mở chi tiết phiếu'), 'click');
    assert.deepEqual(view.navigation, [['/admin/bookings', { state: { createdBooking: { id: 99, date: '2026-11-19' } } }]]);
    assert.deepEqual(view.writes, []);
  } finally { await view.cleanup(); }
});

test('actual ScheduleGrid shows legacy peak as unknown without styling the most expensive slot as peak', async () => {
  const view = await schedule({ legacy: true });
  try {
    assert.equal(view.container.querySelectorAll('[data-peak="true"]').length, 0);
    assert.equal(view.container.querySelectorAll('[role="gridcell"][data-peak-unknown="true"]').length, 68);
    assert.equal(view.container.querySelectorAll('[role="columnheader"][data-peak-unknown="true"]').length, 34);
    assert.match(view.container.textContent, /Cao điểm chưa xác định \(dữ liệu cũ\)/);
    assert.match(view.container.textContent, /Dữ liệu cũ chỉ có giá/);
    view.configurePeak();
    await view.event([...view.container.querySelectorAll('button')].find(button => button.textContent === 'Tải lại cấu hình cao điểm'), 'click');
    assert.equal(view.container.querySelectorAll('[role="gridcell"][data-peak="true"]').length, 1);
    assert.doesNotMatch(view.container.textContent, /Dữ liệu cũ chỉ có giá/);
    assert.deepEqual(view.writes, []);
  } finally { await view.cleanup(); }
});

test('actual ScheduleGrid reloads date-specific metadata without leaking peak flags between days or courts', async () => {
  const view = await schedule({ daySpecific: true });
  try {
    const peakIds = () => [...view.container.querySelectorAll('[role="columnheader"][data-peak="true"]')].map(node => node.dataset.timeSlotId);
    assert.deepEqual(peakIds(), ['113']);
    await view.event(view.container.querySelector('button[aria-label="Ngày sau"]'), 'click');
    assert.deepEqual(peakIds(), ['115']);
    assert.equal(view.container.querySelectorAll('[role="gridcell"][data-peak="true"]').length, 1);
    assert.equal(view.container.querySelectorAll('[data-current="true"]').length, 0);
    assert.ok(view.reads.some(read => read.api === 'base' && read.date === '2026-11-20'));
    assert.ok(view.reads.some(read => read.api === 'availability' && read.date === '2026-11-20'));
    await view.event(view.container.querySelector('button[aria-label="Ngày trước"]'), 'click');
    assert.deepEqual(peakIds(), ['113']);
    await view.event(view.container.querySelector('button[aria-label="Ngày trước"]'), 'click');
    assert.deepEqual(peakIds(), []);
    assert.deepEqual(view.writes, []);
  } finally { await view.cleanup(); }
});
