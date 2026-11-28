import test from 'node:test';
import assert from 'node:assert/strict';
import * as contract from '../src/services/court-contract.mjs';
import { loadComponent, render, element, wrapper, icons } from './helpers/render-component.mjs';

const slot = (id, startTime, endTime, flags = {}) => ({ timeSlotId: id, startTime, endTime,
  price: 100000, isPast: false, isOccupied: false, isAvailable: true, ...flags });
const court = { id: 1, venueId: 2, name: 'Sân kiểm thử', sportId: 2,
  schedules: [{ dayOfWeek: 4, openTime: '00:00:00', closeTime: '1.00:00:00', isClosed: false }] };

async function bookingPage(slots, { now = '2026-11-19T05:31:00Z', availability = slots, courts = [court] } = {}) {
  const oldNow = Date.now;
  Date.now = () => Date.parse(now);
  const calls = [];
  const navigations = [];
  const { default: Page } = loadComponent('user/pages/court-booking.jsx', {
    '@/services/court-contract.mjs': contract,
    'react-router-dom': { useParams: () => ({ courtId: '1' }), useNavigate: () => (...args) => navigations.push(args),
      Link: ({ children, to }) => element('a', { href: to }, children) },
    'lucide-react': icons,
    '@/components/ui/card': { Card: wrapper, CardContent: wrapper },
    '@/components/ui/button': { Button: ({ children, ...props }) => element('button', props, children) },
    '@/services/venueService': {
      getCourt: async id => courts.find(item => item.id === Number(id)), getCourts: async () => courts,
      getVenue: async () => ({ id: 2, name: 'Real Madrid' }),
      getCourtBaseSlots: async (id, date) => { calls.push(['base', id, date]); return typeof slots === 'function' ? slots(id, date) : slots; },
      getAvailability: async (id, date) => { calls.push(['availability', id, date]);
        if (availability instanceof Error) throw availability;
        return typeof availability === 'function' ? availability(id, date) : availability; },
      apiError: error => error.message,
      getDefaultCourtImage: () => '/images/court_default.jpg',
    },
    '@/services/utils': { cn: (...values) => values.filter(Boolean).join(' ') },
    '@/services/toast': { showToast: () => {} },
  });
  try {
    const view = await render(Page);
    await view.flush();
    return { ...view, calls, navigations, async cleanup() { await view.cleanup(); Date.now = oldNow; } };
  } catch (error) { Date.now = oldNow; throw error; }
}

test('actual booking page classifies past/current/future/conflict independently using real slot IDs', async () => {
  const data = [slot(10, '11:30:00', '12:00:00', { isPast: true, isAvailable: false }),
    slot(11, '12:30:00', '13:00:00', { isPast: true, isAvailable: false }),
    slot(12, '13:00:00', '14:00:00'),
    slot(13, '14:00:00', '15:30:00', { isOccupied: true, isAvailable: false }),
    slot(14, '15:30:00', '16:00:00', { isOccupied: true }),
    slot(15, '16:00:00', '17:00:00', { isPast: true, isAvailable: false }),
    slot(16, '17:00:00', '18:00:00', { isAvailable: false })];
  const view = await bookingPage(data);
  try {
    assert.deepEqual([...view.container.querySelectorAll('[data-slot-status]')].map(cell => cell.dataset.slotStatus),
      ['past', 'in-progress', 'available', 'occupied', 'unknown', 'unknown', 'unavailable']);
    assert.equal(view.container.querySelectorAll('button[data-slot-status]').length, 1);
    await view.event(view.container.querySelector('button[data-slot-status]'), 'mousedown', { button: 0 });
    await view.event(view.window, 'mouseup', { button: 0 });
    assert.match(view.container.textContent, /13:00/);
    assert.equal([...view.container.querySelectorAll('button')].find(button => button.textContent.includes('Tiếp tục đặt sân')).disabled, false);
    assert.ok(view.calls.every(([kind, id, date]) => ['base', 'availability'].includes(kind) && id === 1 && date === '2026-11-19'));
  } finally { await view.cleanup(); }
});

for (const availability of [new Error('Availability offline'), {}, null,
  [slot(20, '23:30:00', '1.00:00:00', { isAvailable: undefined })]]) {
  test(`actual booking page fails closed on ${availability instanceof Error ? 'API failure' : JSON.stringify(availability)}`, async () => {
    const view = await bookingPage([slot(20, '23:30:00', '1.00:00:00')], { availability });
    try {
      assert.equal(view.container.querySelector('[data-slot-status]').dataset.slotStatus, 'unknown');
      assert.equal(view.container.querySelectorAll('button[data-slot-status]').length, 0);
      assert.match(view.container.textContent, /Không có dữ liệu/);
    } finally { await view.cleanup(); }
  });
}

test('actual booking page uses Vietnam date across UTC midnight and DST machine zones, preserving 24:00', async () => {
  const previousTZ = process.env.TZ;
  try {
    for (const timezone of ['America/New_York', 'UTC', 'Asia/Bangkok']) {
      process.env.TZ = timezone;
      const view = await bookingPage([slot(30, '23:30:00', '1.00:00:00')], { now: '2026-11-18T17:01:00Z' });
      try {
        assert.ok(view.calls.every(call => call[2] === '2026-11-19'));
        assert.equal(view.container.querySelector('[data-slot-status]').dataset.slotStatus, 'available');
        assert.match(view.container.textContent, /24:00/);
      } finally { await view.cleanup(); }
    }
  } finally { if (previousTZ === undefined) delete process.env.TZ; else process.env.TZ = previousTZ; }
});

test('End-user marks explicit peak slots, not equal-price normal or expensive legacy slots, with no surcharge', async () => {
  const view = await bookingPage([
    slot(41, '13:00:00', '14:00:00', { isPeak: true, peakStartTime: '13:00:00', peakEndTime: '14:00:00' }),
    slot(42, '14:00:00', '15:00:00', { isPeak: false }),
    slot(43, '15:00:00', '16:00:00', { isPeak: null, price: 999999 }),
  ]);
  try {
    const peak = view.container.querySelector('td[data-time-slot-id="41"]');
    assert.equal(peak.dataset.peak, 'true');
    assert.ok(peak.classList.contains('schedule-peak-cell'));
    assert.ok(peak.querySelector('button.bg-transparent'));
    assert.doesNotMatch(view.container.textContent, /Có sân cao điểm/);
    assert.doesNotMatch(peak.textContent, /Cao điểm/);
    assert.match(peak.querySelector('button').title, /Cao điểm \(13:00 - 14:00\)/);
    assert.ok(!view.container.querySelector('td[data-time-slot-id="42"]').hasAttribute('data-peak'));
    assert.ok(!view.container.querySelector('td[data-time-slot-id="42"]').hasAttribute('data-peak-unknown'));
    const legacy = view.container.querySelector('td[data-time-slot-id="43"]');
    assert.equal(legacy.dataset.peakUnknown, 'true');
    assert.doesNotMatch(legacy.textContent, /Cao điểm/);
    assert.deepEqual([...view.container.querySelectorAll('th[data-peak="true"]')].map(node => node.dataset.timeSlotId), ['41']);
    await view.event(peak.querySelector('button'), 'mousedown', { button: 0 });
    await view.event(view.window, 'mouseup', { button: 0 });
    assert.ok(peak.querySelector('button.bg-emerald-600'));
    await view.event([...view.container.querySelectorAll('button')].find(button => button.textContent.includes('Tiếp tục đặt sân')), 'click');
    const [route, { state }] = view.navigations[0];
    assert.equal(route, '/booking-confirm');
    assert.equal(state.totalPrice, 100000);
    assert.deepEqual(state.selectedSlots.map(item => ({ id: item.id, price: item.price })), [{ id: 41, price: 100000 }]);
  } finally { await view.cleanup(); }
});

test('End-user uses Admin peak styling independently of current, past and occupied states', async () => {
  const view = await bookingPage([
    slot(51, '11:00:00', '12:00:00', { isPeak: true, isPast: true, isAvailable: false }),
    slot(52, '12:30:00', '13:00:00', { isPeak: true }),
    slot(53, '13:00:00', '14:00:00', { isPeak: true }),
    slot(54, '14:00:00', '15:30:00', { isPeak: true, isOccupied: true, isAvailable: false }),
  ]);
  try {
    assert.deepEqual([...view.container.querySelectorAll('[data-slot-status]')].map(node => node.dataset.slotStatus),
      ['past', 'in-progress', 'available', 'occupied']);
    assert.equal(view.container.querySelectorAll('td[data-peak="true"]').length, 4);
    assert.equal(view.container.querySelectorAll('button[data-slot-status]').length, 1);
    for (const id of [51, 52, 54]) {
      const cell = view.container.querySelector(`td[data-time-slot-id="${id}"]`);
      assert.equal(cell.querySelector('button'), null);
      assert.ok(cell.classList.contains('schedule-peak-cell'));
      assert.doesNotMatch(cell.textContent, /Cao điểm/);
    }
    assert.match(view.container.querySelector('td[data-time-slot-id="52"]').textContent, /Đang trong giờ/);
    const current = view.container.querySelector('th[data-current="true"]');
    assert.equal(current.dataset.timeSlotId, '52');
    assert.ok(current.classList.contains('schedule-peak-header'));
    assert.match(current.textContent, /Hiện tại/);
    assert.ok(current.querySelector('.bg-white'));
    assert.equal(current.querySelector('.animate-pulse'), null);
    assert.equal(view.container.querySelectorAll('th .schedule-peak-swatch').length, 0);
    assert.equal([...view.container.querySelectorAll('button')].find(button => button.textContent.includes('Tiếp tục đặt sân')).disabled, true);
  } finally { await view.cleanup(); }
});

test('End-user keeps persisted peak styling read-only when availability fails', async () => {
  const view = await bookingPage([slot(61, '23:00:00', '1.00:00:00', {
    isPeak: true, peakStartTime: '23:00:00', peakEndTime: '1.00:00:00',
  })], { availability: new Error('Availability offline') });
  try {
    const cell = view.container.querySelector('td[data-time-slot-id="61"]');
    assert.equal(cell.dataset.peak, 'true');
    assert.match(cell.title, /23:00 - 24:00/);
    assert.match(cell.textContent, /Không có dữ liệu/);
    assert.equal(cell.querySelector('button'), null);
    assert.equal(view.navigations.length, 0);
  } finally { await view.cleanup(); }
});

test('End-user peak metadata reloads independently by court and day, preserving real 30/90-minute IDs', async () => {
  const data = (id, date) => [
    slot(71, '13:00:00', '13:30:00', { isPeak: id === 1 && date === '2026-11-19' }),
    slot(72, '13:30:00', '15:00:00', { isPeak: id === 2 && date === '2026-11-20' }),
  ];
  const view = await bookingPage(data, { courts: [court, { ...court, id: 2, name: 'Sân thứ hai' }] });
  try {
    const peakCells = () => [...view.container.querySelectorAll('td[data-peak="true"]')]
      .map(node => `${node.dataset.courtId}:${node.dataset.timeSlotId}`);
    assert.deepEqual(peakCells(), ['1:71']);
    await view.event([...view.container.querySelectorAll('button')].find(button => button.textContent.includes('20/11')), 'click');
    assert.deepEqual(peakCells(), ['2:72']);
    assert.deepEqual([...view.container.querySelectorAll('th[data-time-slot-id]')].map(node => node.dataset.timeSlotId), ['71', '72']);
    assert.ok(view.calls.some(([kind, id, date]) => kind === 'availability' && id === 2 && date === '2026-11-20'));
    await view.event([...view.container.querySelectorAll('button')].find(button => button.textContent.includes('19/11')), 'click');
    assert.deepEqual(peakCells(), ['1:71']);
  } finally { await view.cleanup(); }
});
