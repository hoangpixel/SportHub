import test, { before, after, beforeEach } from 'node:test';
import assert from 'node:assert/strict';
import { fileURLToPath } from 'node:url';
import { createServer } from 'vite';
import { getSelectedBookingSlots } from '../src/services/bookingSelection.js';
import { bookingPage } from './helpers/booking-page.mjs';
import { loadComponent, render as renderDom, element, wrapper, icons } from './helpers/render-component.mjs';

let server, Confirm, Payment, client, fixture;
const actualSlots = [
  { timeSlotId: 43, startTime: '08:00:00', endTime: '09:00:00', price: 140, isAvailable: true, isPast: false, isOccupied: false },
  { timeSlotId: 57, startTime: '09:00:00', endTime: '10:00:00', price: 250, isAvailable: true, isPast: false, isOccupied: false },
];
const court = { id: 8, name: 'Court 8', sportName: 'Badminton' };
const selectedSlots = [{ id: 43, start: '08:00', end: '09:00', price: 140 }, { id: 57, start: '09:00', end: '10:00', price: 250 }];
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
const button = (tree, label) => nodes(tree, node => typeof node.props?.onClick === 'function' && text(node).trim() === label)[0];
const render = Component => {
  fixture.index = 0;
  if (Component === Confirm && !(8 in fixture.slots))
    fixture.slots[8] = { subtotal: 390, discount: 0, totalAmount: 390, voucherCode: null };
  return Component();
};
const receipt = { id: 901, bookingCode: 'SHtest', status: 'PENDING', subtotal: 390, discount: 0, totalAmount: 390, voucherCode: null };
const response = (config, data) => ({ status: 200, statusText: 'OK', data, headers: {}, config });
const failure = (status, message) => Object.assign(new Error(message), { response: { status, data: { message } } });

before(async () => {
  server = await createServer({ configLoader: 'runner', cacheDir: '.qa-cache/booking-private.test.mjs', optimizeDeps: { noDiscovery: true, include: [] }, root: fileURLToPath(new URL('..', import.meta.url)), server: { middlewareMode: true, hmr: false }, appType: 'custom', plugins: [{
    name: 'booking-hook-adapter', enforce: 'pre',
    transform(code, id) {
      if (!/user[\/]pages[\/](booking-confirm|court-booking|payment)\.jsx/.test(id)) return;
      return code.replace("from 'react'", "from 'booking-test-hooks'").replace("from 'react-router-dom'", "from 'booking-test-router'").replace("from '@/components/shared/use-pending-booking'", "from 'booking-test-pending'").replace("from '@/components/shared/use-booking-contact'", "from 'booking-test-contact'");
    },
    resolveId(id) { if (id.startsWith('booking-test-')) return '\0' + id; },
    load(id) {
      if (id === '\0booking-test-contact') return 'export const useBookingContact=()=>({phone:"0901234567",ready:true,validatePhone:()=>true,savePhone:async()=>"0901234567"});';
      if (id === '\0booking-test-pending') return 'export const usePendingBooking=()=>({blocked:false});';
      if (id === '\0booking-test-hooks') return 'export const useState=initial=>globalThis.__bookingTest.useState(initial); export const useRef=initial=>globalThis.__bookingTest.useRef(initial); export const useEffect=()=>{}; export const useMemo=callback=>callback();';
      if (id === '\0booking-test-router') return 'export const useLocation=()=>({state:globalThis.__bookingTest.state}); export const useNavigate=()=>(...args)=>globalThis.__bookingTest.navigations.push(args); export const useParams=()=>({courtId:8}); export const Link=()=>null;';
    },
  }] });
  ({ default: Confirm } = await server.ssrLoadModule('/src/user/pages/booking-confirm.jsx'));
  ({ SinglePaymentPage: Payment } = await server.ssrLoadModule('/src/user/pages/payment.jsx'));
  ({ default: client } = await server.ssrLoadModule('/src/config/axiosClient.js'));
});
after(async () => { await server?.close(); delete globalThis.__bookingTest; });
beforeEach(() => {
  fixture = { index: 0, slots: [], calls: [], navigations: [], state: { court, venue: { name: 'Venue' }, date: '2026-11-15', dateText: '15/11/2026', selectedSlots, totalPrice: 390, requestId: 'b637ead5-1b2a-4891-827a-bc125a573be7' } };
  fixture.useState = initial => {
    const index = fixture.index++;
    if (!(index in fixture.slots)) fixture.slots[index] = typeof initial === 'function' ? initial() : initial;
    return [fixture.slots[index], value => { fixture.slots[index] = typeof value === 'function' ? value(fixture.slots[index]) : value; }];
  };
  fixture.useRef = initial => { const index = fixture.index++; return fixture.slots[index] ??= { current: initial }; };
  globalThis.__bookingTest = fixture;
  const token = 'test-session-token';
  globalThis.localStorage = { getItem: key => key === 'accessToken' ? token : JSON.stringify({ username: 'logged-in-user' }), removeItem() {} };
  client.defaults.adapter = async config => { fixture.calls.push(config); return response(config, receipt); };
});

test('real slots are charged once even when a 60-minute slot spans two timeline cells', () => {
  const timeline = [{ start: '08:00', end: '08:30' }, { start: '08:30', end: '09:00' }, { start: '09:00', end: '09:30' }];
  assert.deepEqual(getSelectedBookingSlots(actualSlots, timeline, [0, 1, 2]), selectedSlots.map(slot => ({ ...slot, status: 'available' })));
  assert.deepEqual(getSelectedBookingSlots([], timeline, [0]), []);
  assert.deepEqual(getSelectedBookingSlots([{ ...actualSlots[0], isAvailable: false }], timeline, [0]), []);
  assert.equal(getSelectedBookingSlots([{ ...actualSlots[0], price: 0 }], timeline, [0])[0].price, 0);
});

test('picker passes an ISO day, actual slot IDs, whole-slot prices and a stable request ID', async () => {
  const data = actualSlots.map(item => ({ ...item, isPast: false, isOccupied: false }));
  const view = await bookingPage(data, { now: '2026-11-18T17:01:00Z' });
  try {
    for (const id of [43, 57]) {
      await view.event(view.container.querySelector('td[data-time-slot-id="' + id + '"] button'), 'mousedown', { button: 0 });
      await view.event(view.window, 'mouseup', { button: 0 });
    }
    const next = [...view.container.querySelectorAll('button')].find(item => item.textContent.includes('Tiếp tục đặt sân'));
    await view.event(next, 'click');
    await view.event(next, 'click');
    const first = view.navigations[0];
    assert.equal(first[0], '/booking-confirm');
    assert.equal(first[1].state.date, '2026-11-19');
    assert.deepEqual(first[1].state.selectedSlots.map(item => ({ id: item.id, price: item.price })), [{ id: 43, price: 140 }, { id: 57, price: 250 }]);
    assert.equal(first[1].state.totalPrice, 390);
    assert.ok(first[1].state.requestId);
    assert.equal(first[1].state.requestId, view.navigations[1][1].state.requestId);
    for (const id of [43, 57]) {
      await view.event(view.container.querySelector('td[data-time-slot-id="' + id + '"] button'), 'mousedown', { button: 0 });
      await view.event(view.window, 'mouseup', { button: 0 });
    }
    assert.equal(next.disabled, true);
    await view.event(next, 'click');
    assert.equal(view.navigations.length, 2);
  } finally { await view.cleanup(); }
});

test('invalid navigation state renders reselection without a quote or booking request', async () => {
  for (const state of [null, { court, date: 'invalid', selectedSlots },
    { court, date: '2026-11-19', selectedSlots: [null] },
    { court, date: '2026-11-19', selectedSlots: { length: 1 } },
    { court, date: '2026-11-19', selectedSlots: [{ id: 43, price: '140' }] }]) {
    let writes = 0;
    const { default: Page } = loadComponent('user/pages/booking-confirm.jsx', {
      'react-router-dom': { useLocation: () => ({ state }), useNavigate: () => () => {},
        Link: ({ children, to }) => element('a', { href: to }, children) },
      'lucide-react': icons,
      './booking-payment.css': {},
      '@/components/shared/use-booking-contact': { useBookingContact: () => ({ phone: '0901234567', ready: true }) },
      '@/components/shared/booking-summary-bar': { BookingSummaryBar: () => null },
      '@/services/pendingBookingRecovery': { rememberPendingBooking: () => {} },
      '@/components/shared/use-pending-booking': { usePendingBooking: () => ({ blocked: false }) },
      '@/services/bookingService': { createPrivateBooking: async () => { writes++; } },
      '@/services/openPlayService': { createOpenPlaySession: async () => { writes++; } },
      '@/services/bookingQuote': { getPrivateBookingQuote: async () => { writes++; } },
      '@/services/venueService': { getAvailability: async () => [] },
      '@/services/authz': { getCurrentUser: () => null },
      '@/components/ui/card': { Card: wrapper, CardContent: wrapper },
      '@/components/ui/button': { Button: ({ children }) => element('div', null, children) },
      '@/components/ui/input': { Input: wrapper },
      '@/components/ui/label': { Label: wrapper },
    });
    const view = await renderDom(Page);
    try {
      await view.flush();
      assert.match(view.container.textContent, /Chưa có thông tin đặt sân/);
      assert.equal(writes, 0);
    } finally { await view.cleanup(); }
  }
});

test('confirm submits once while busy and navigates only after server receipt with server total', async () => {
  let finish;
  client.defaults.adapter = config => { fixture.calls.push(config); return new Promise(resolve => { finish = data => resolve(response(config, data)); }); };
  const tree = render(Confirm);
  const submit = button(tree, 'Xác nhận đặt sân');
  const pending = submit.props.onClick();
  await submit.props.onClick();
  await new Promise(resolve => setImmediate(resolve));
  assert.equal(fixture.calls.length, 1); assert.equal(fixture.navigations.length, 0);
  assert.equal(button(render(Confirm), 'Đang tạo đơn…').props.disabled, true);
  const config = fixture.calls[0]; const request = JSON.parse(config.data);
  assert.deepEqual(request.timeSlotIds, [43, 57]); assert.equal(request.date, '2026-11-15'); assert.equal(request.expectedTotal, 390);
  assert.equal(request.userId, undefined); assert.equal(config.headers.Authorization, 'Bearer test-session-token');
  finish({ ...receipt, totalAmount: 391 }); await pending;
  assert.equal(fixture.navigations[0][0], '/payment?bookingId=901');
  assert.equal(fixture.navigations[0][1].state.bookingId, 901);
  assert.equal(fixture.navigations[0][1].state.total, 391);
  assert.equal(fixture.navigations[0][1].replace, false);
});

test('409 stays on confirmation, reports conflict, refreshes numeric availability and offers reselection', async () => {
  client.defaults.adapter = async config => {
    fixture.calls.push(config);
    if (config.method === 'post') throw failure(409, 'Slot da bi dat');
    return response(config, [{ ...actualSlots[0], isAvailable: false }, actualSlots[1]]);
  };
  await button(render(Confirm), 'Xác nhận đặt sân').props.onClick();
  const tree = render(Confirm);
  assert.equal(fixture.navigations.length, 0);
  assert.ok(text(tree).includes('Slot da bi dat'));
  assert.ok(text(tree).includes('09:00–10:00'));
  assert.equal(fixture.calls[1].url, '/courts/8/availability'); assert.equal(fixture.calls[1].params.date, '2026-11-15');
  assert.equal(button(tree, 'Xác nhận đặt sân').props.disabled, true);
  button(tree, 'Chọn lại khung giờ').props.onClick();
  assert.deepEqual(fixture.navigations[0], ['/court-booking/8', { state: { date: '2026-11-15' } }]);
});

test('ambiguous network failure retries the same request and does not create a new idempotency token', async () => {
  client.defaults.adapter = async config => { fixture.calls.push(config); if (fixture.calls.length === 1) throw new Error('timeout'); return response(config, receipt); };
  await button(render(Confirm), 'Xác nhận đặt sân').props.onClick();
  assert.equal(fixture.navigations.length, 0);
  await button(render(Confirm), 'Xác nhận đặt sân').props.onClick();
  assert.deepEqual(JSON.parse(fixture.calls[0].data), JSON.parse(fixture.calls[1].data));
  assert.equal(fixture.navigations[0][1].state.bookingId, 901);
});

test('voucher uses server quote amounts and passes the code and net total to booking', async () => {
  const quoted = { subtotal: 400, discount: 80, totalAmount: 320, voucherCode: 'SAVE20' };
  client.defaults.adapter = async config => {
    fixture.calls.push(config);
    return response(config, config.url.endsWith('/quote') ? quoted : { ...receipt, ...quoted });
  };
  nodes(render(Confirm), node => node.props?.id === 'voucherCode')[0].props.onChange({ target: { value: ' save20 ' } });
  await button(render(Confirm), 'Áp dụng mã').props.onClick();
  assert.ok(text(render(Confirm)).includes('320đ'));
  assert.ok(text(render(Confirm)).includes('80đ'));
  assert.equal(fixture.calls[0].url, '/bookings/quote');
  assert.deepEqual(JSON.parse(fixture.calls[0].data).timeSlotIds, [43, 57]);
  await button(render(Confirm), 'Xác nhận đặt sân').props.onClick();
  const payload = JSON.parse(fixture.calls[1].data);
  assert.equal(payload.expectedTotal, 320);
  assert.equal(payload.voucherCode, 'SAVE20');
  assert.equal(fixture.navigations[0][1].state.booking.discount, 80);
  assert.equal(fixture.navigations[0][1].state.booking.voucherCode, 'SAVE20');
  assert.equal(fixture.navigations[0][1].state.booking.totalAmount, 320);
});

test('removing a voucher fetches full price from the server before creating a no-code booking', async () => {
  fixture.slots[8] = { subtotal: 390, discount: 78, totalAmount: 312, voucherCode: 'SAVE20' };
  client.defaults.adapter = async config => {
    fixture.calls.push(config);
    return response(config, config.url.endsWith('/quote') ? { subtotal: 390, discount: 0, totalAmount: 390, voucherCode: null } : receipt);
  };
  await button(render(Confirm), 'Bỏ mã').props.onClick();
  assert.equal(JSON.parse(fixture.calls[0].data).voucherCode, null);
  assert.ok(text(render(Confirm)).includes('390đ'));
  await button(render(Confirm), 'Xác nhận đặt sân').props.onClick();
  assert.equal(JSON.parse(fixture.calls[1].data).expectedTotal, 390);
  assert.equal(JSON.parse(fixture.calls[1].data).voucherCode, null);
});

test('invalid voucher quote cannot submit stale discount and quote in flight blocks confirmation', async () => {
  let rejectQuote;
  client.defaults.adapter = config => { fixture.calls.push(config); return new Promise((resolve, reject) => { rejectQuote = reject; }); };
  const tree = render(Confirm);
  const quoting = button(tree, 'Áp dụng mã').props.onClick();
  await button(tree, 'Xác nhận đặt sân').props.onClick();
  await new Promise(resolve => setImmediate(resolve));
  assert.equal(fixture.calls.length, 1);
  rejectQuote(failure(422, 'Voucher da het han'));
  await quoting;
  assert.ok(text(render(Confirm)).includes('Voucher da het han'));
  assert.equal(button(render(Confirm), 'Xác nhận đặt sân').props.disabled, true);
  await button(render(Confirm), 'Xác nhận đặt sân').props.onClick();
  assert.equal(fixture.calls.length, 1);
});

test('ambiguous voucher booking retry keeps code and net amount and locks edits', async () => {
  fixture.slots[8] = { subtotal: 390, discount: 78, totalAmount: 312, voucherCode: 'SAVE20' };
  client.defaults.adapter = async config => {
    fixture.calls.push(config);
    if (fixture.calls.length === 1) throw new Error('lost response');
    return response(config, { ...receipt, subtotal: 390, discount: 78, totalAmount: 312, voucherCode: 'SAVE20' });
  };
  await button(render(Confirm), 'Xác nhận đặt sân').props.onClick();
  assert.equal(button(render(Confirm), 'Bỏ mã').props.disabled, true);
  assert.equal(nodes(render(Confirm), node => node.props?.id === 'voucherCode')[0].props.disabled, true);
  await button(render(Confirm), 'Xác nhận đặt sân').props.onClick();
  assert.deepEqual(JSON.parse(fixture.calls[0].data), JSON.parse(fixture.calls[1].data));
  assert.equal(fixture.navigations[0][1].state.total, 312);
});

test('definitive voucher rejection unlocks code removal and requests a fresh quote', async () => {
  fixture.slots[8] = { subtotal: 390, discount: 78, totalAmount: 312, voucherCode: 'SAVE20' };
  client.defaults.adapter = async config => {
    fixture.calls.push(config);
    if (fixture.calls.length === 1) throw failure(422, 'Voucher expired after quote');
    return response(config, config.url.endsWith('/quote') ? { subtotal: 390, discount: 0, totalAmount: 390, voucherCode: null } : receipt);
  };
  await button(render(Confirm), 'Xác nhận đặt sân').props.onClick();
  assert.equal(button(render(Confirm), 'Bỏ mã').props.disabled, false);
  assert.equal(button(render(Confirm), 'Xác nhận đặt sân').props.disabled, true);
  await button(render(Confirm), 'Bỏ mã').props.onClick();
  await button(render(Confirm), 'Xác nhận đặt sân').props.onClick();
  const before = JSON.parse(fixture.calls[0].data), after = JSON.parse(fixture.calls[2].data);
  assert.notEqual(after.requestId, before.requestId);
  assert.equal(after.voucherCode, null);
  assert.equal(after.expectedTotal, 390);
  assert.equal(fixture.navigations[0][1].state.bookingId, 901);
});

test('503 and malformed success never navigate to payment', async () => {
  client.defaults.adapter = async config => { fixture.calls.push(config); throw failure(503, 'Unknown Match data'); };
  await button(render(Confirm), 'Xác nhận đặt sân').props.onClick();
  assert.ok(text(render(Confirm)).includes('Unknown Match data')); assert.equal(fixture.calls.length, 1);
  client.defaults.adapter = async config => response(config, { totalAmount: 390 });
  await button(render(Confirm), 'Xác nhận đặt sân').props.onClick();
  assert.equal(fixture.navigations.length, 0);
});

test('payment requires a real booking ID rather than trusting a state total', () => {
  fixture.state = { total: 390 };
  assert.ok(text(render(Payment)).includes('Chưa có mã đơn đặt sân'));
});

