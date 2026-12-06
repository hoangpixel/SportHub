import test from 'node:test';
import assert from 'node:assert/strict';
import { element, icons, loadComponent, render } from './helpers/render-component.mjs';
import { recurringSlots, toggleRecurringSlot, recurringSelectionIssue, recurringMinStartDate } from '../src/services/recurring-selection.mjs';
import { venueDate } from '../src/services/court-contract.mjs';

const price = (id, startTime, endTime, extra = {}) => ({ timeSlotId: id, startTime, endTime, price: 100, isActive: true, ...extra });
const court = { id: 12, name: 'Sân bóng chuyền 1', venueName: 'City Volleyball Center', prices: [price(77, '15:00:00', '16:00:00'), price(78, '16:00:00', '17:00:00'), price(90, '20:00:00', '21:00:00')], schedules: [{ dayOfWeek: 1, isClosed: false, openTime: '07:00:00', closeTime: '1.00:00:00' }] };
const quote = extra => ({ revision: 'server-revision', subtotal: 400, discountPercent: 5, discountAmount: 20, totalAmount: 380, minSessions: 4, meetsMinimum: true, canConfirm: true,
  sessions: [7, 14, 21, 28].map(day => ({ date: `2030-01-${day.toString().padStart(2, '0')}T00:00:00`, timeSlotIds: [77], subtotal: 100, discount: 5, total: 95, conflict: null })), ...extra });
const tag = type => ({ children, ...props }) => element(type, props, children);
const deferred = () => { let resolve, reject; const promise = new Promise((yes, no) => { resolve = yes; reject = no; }); return { promise, resolve, reject }; };
const button = (v, text) => [...v.container.querySelectorAll('button')].find(node => node.textContent.trim() === text);

async function setup({ readQuote = async () => quote(), submitRequest = async () => ({ id: 41 }), readCourt = async () => court, initialCourt = court, initialDate = '2030-01-07' } = {}) {
  const quotes = [], writes = [], navigations = [];
  const ui = {
    'lucide-react': icons,
    '@/components/ui/button': { Button: ({ children, variant, size, ...props }) => element('button', props, children) },
    '@/components/ui/input': { Input: ({ onChange, ...props }) => element('input', { ...props, onInput: onChange }) },
    '@/components/ui/textarea': { Textarea: ({ onChange, ...props }) => element('textarea', { ...props, onInput: onChange }) },
    '@/components/ui/card': { Card: tag('section'), CardHeader: tag('header'), CardContent: tag('div') },
    '@/services/court-contract.mjs': { venueDate },
    '@/services/recurring-selection.mjs': await import('../src/services/recurring-selection.mjs'),
  };
  const selectionUI = loadComponent('components/shared/recurring-selection.jsx', ui);
  const { RecurringBookingForm } = loadComponent('user/components/recurring-booking-form.jsx', {
    ...ui, '@/components/shared/recurring-selection': selectionUI,
    'react-router-dom': { Link: ({ to, children, ...props }) => element('a', { href: to, ...props }, children), useNavigate: () => path => navigations.push(path) },
    '@/services/venueService': { getCourt: readCourt },
    '@/services/recurringBookingService': { recurringApi: {
      policy: async () => ({ enabled: true, discountOne: 5, discountTwo: 10, discountThree: 15, minSessions: 4 }),
      quote: async selection => { quotes.push(structuredClone(selection)); return readQuote(selection); },
      submit: async request => { writes.push(structuredClone(request)); return submitRequest(request); },
    } },
  });
  const view = await render(RecurringBookingForm, { court: initialCourt, venue: { name: 'City Volleyball Center' }, initialDate });
  await view.flush();
  return { ...view, quotes, writes, navigations };
}
async function fill(v, selector, value, event = 'input') { const input = v.container.querySelector(selector); input.value = value; await v.event(input, event); await v.flush(); }
async function select(v) { await v.event(button(v, 'Thứ 2'), 'click'); await v.event(button(v, '15:00 – 16:00'), 'click'); }
async function preview(v) { await v.event(button(v, 'Xem lịch và giá tham khảo'), 'click'); await v.flush(); }
async function submit(v) { await v.event(v.container.querySelector('form'), 'submit'); await v.flush(); }

test('new customer requests start at least three days ahead and recommend five days', async () => {
  const v = await setup({ initialDate: venueDate() });
  try {
    const input = v.container.querySelector('#recurring-start');
    assert.equal(input.min, recurringMinStartDate());
    assert.equal(input.value, recurringMinStartDate());
    assert.match(v.container.textContent, /ít nhất 3 ngày, khuyến nghị 5 ngày/);
    await select(v);
    await fill(v, '#recurring-start', venueDate());
    assert.equal(button(v, 'Gửi yêu cầu').disabled, true);
  } finally { await v.cleanup(); }
});

test('catalog uses real priced slots in opening hours, filters inactive and expired prices and handles midnight', () => {
  const slots = recurringSlots({ ...court, prices: [...court.prices, price(77, '15:00:00', '16:00:00'), price(1, '23:00:00', '1.00:00:00'), price(2, '03:00:00', '04:00:00'), price(3, '10:00:00', '11:00:00', { isActive: false }), price(4, '10:00:00', '11:00:00', { effectiveTo: '2020-01-01' })] }, {}, '2030-01-07');
  assert.deepEqual(slots.map(slot => slot.id), [77, 78, 90, 1]); assert.equal(slots.at(-1).endTime, '24:00');
  assert.equal(recurringSlots({ id: 12 }), null);
  assert.deepEqual(recurringSlots(court, { openTime: '16:00:00', closeTime: '20:00:00' }).map(slot => slot.id), [78]);
});

test('slot selection maintains a continuous range and resets when choosing a disconnected time', () => {
  const slots = recurringSlots(court);
  assert.deepEqual(toggleRecurringSlot(slots, [77], 78), [77, 78]);
  assert.deepEqual(toggleRecurringSlot(slots, [78], 77), [77, 78]);
  assert.deepEqual(toggleRecurringSlot(slots, [77, 78], 77), [78]);
  assert.deepEqual(toggleRecurringSlot(slots, [77, 78], 78), [77]);
  assert.deepEqual(toggleRecurringSlot(slots, [77, 78], 90), [90]);
  assert.match(recurringSelectionIssue({ startDate: '2030-01-07', months: 1, weekdays: [1], timeSlotIds: [77, 90] }, slots), /liền nhau/);
  assert.match(recurringSelectionIssue({ startDate: '2030-02-30', months: 1, weekdays: [1], timeSlotIds: [77] }, slots), /ngày bắt đầu/);
});

test('form shows human-readable slots and sends real IDs, clears quote when any schedule field changes', async () => {
  const v = await setup(); try {
    assert.match(v.container.textContent, /City Volleyball Center/); assert.doesNotMatch(v.container.textContent, /ID khung giờ/);
    assert.equal(button(v, 'Xem lịch và giá tham khảo').disabled, true);
    await select(v); await preview(v);
    assert.deepEqual(v.quotes[0], { courtId: 12, startDate: '2030-01-07', months: 1, weekdays: [1], timeSlotIds: [77] });
    assert.equal(v.container.querySelectorAll('ul[aria-label="Danh sách buổi chơi"] li').length, 4);
    assert.equal(v.writes.length, 0);
    for (const [selector, value, event] of [['#recurring-months', '2', 'change'], ['#recurring-start', '2030-01-08', 'input']]) {
      await fill(v, selector, value, event);
      assert.equal(v.container.querySelector('[aria-label="Danh sách buổi chơi"]'), null);
      assert.equal(button(v, 'Gửi yêu cầu').disabled, true); await preview(v);
    }
    await v.event(button(v, 'Thứ 3'), 'click'); assert.equal(button(v, 'Gửi yêu cầu').disabled, true); await preview(v);
    await v.event(button(v, '16:00 – 17:00'), 'click'); assert.equal(button(v, 'Gửi yêu cầu').disabled, true);
    assert.equal(v.writes.length, 0);
  } finally { await v.cleanup(); }
});

test('customer can request a conflicting schedule for owner review, validates contact and prevents duplicate submission', async () => {
  const wait = deferred(); const v = await setup({ readQuote: async () => quote({ canConfirm: false, sessions: quote().sessions.map(session => ({ ...session, conflict: 'Trung lich' })) }), submitRequest: () => wait.promise });
  try {
    await select(v); await preview(v); assert.match(v.container.textContent, /4 buổi cần xem lại giờ/);
    assert.equal(button(v, 'Gửi yêu cầu').disabled, false);
    await submit(v); assert.equal(v.writes.length, 0); assert.match(v.container.textContent, /Nhập số điện thoại/);
    await fill(v, '#recurring-contact', ' 0908123456 '); await fill(v, '#recurring-note', '  Nhóm chơi buổi chiều  ');
    await submit(v); await submit(v); assert.equal(v.writes.length, 1);
    assert.equal(v.writes[0].contact, '0908123456'); assert.equal(v.writes[0].note, 'Nhóm chơi buổi chiều');
    assert.equal(button(v, 'Thứ 2').disabled, true);
    wait.resolve({ id: 41 }); await v.flush(); assert.deepEqual(v.navigations, ['/my-bookings?tab=recurring&recurringRequest=41']);
  } finally { wait.resolve({ id: 41 }); await v.cleanup(); }
});

test('loading and failed quotes remove the previous result and cannot submit', async () => {
  let reads = 0; const wait = deferred(); const v = await setup({ readQuote: () => ++reads === 1 ? quote() : wait.promise });
  try {
    await select(v); await preview(v); await preview(v);
    assert.match(v.container.textContent, /Đang kiểm tra lịch/); assert.equal(v.container.querySelector('[aria-label="Danh sách buổi chơi"]'), null);
    await submit(v); assert.equal(v.writes.length, 0);
    wait.reject(Object.assign(new Error('private backend detail'), { response: { status: 401 } })); await v.flush();
    assert.match(v.container.textContent, /Vui lòng đăng nhập/); assert.doesNotMatch(v.container.textContent, /private backend detail/);
    assert.equal(button(v, 'Gửi yêu cầu').disabled, true);
  } finally { wait.resolve(quote()); await v.cleanup(); }
});

test('catalog failure can retry with real slots and no fabricated price', async () => {
  let reads = 0; const v = await setup({ initialCourt: { id: 12, name: court.name }, readCourt: async () => { if (++reads === 1) throw new Error('offline'); return court; } });
  try {
    assert.match(v.container.textContent, /Chưa tải được khung giờ/);
    assert.equal(button(v, 'Xem lịch và giá tham khảo').disabled, true);
    await v.event(button(v, 'Tải lại khung giờ'), 'click'); await v.flush();
    assert.ok(button(v, '15:00 – 16:00')); assert.doesNotMatch(v.container.textContent, /Chưa tải được khung giờ/);
  } finally { await v.cleanup(); }
});

test('unknown submission outcome leads to history instead of an automatic duplicate retry', async () => {
  const v = await setup({ submitRequest: async () => { throw new Error('network lost'); } }); try {
    await select(v); await preview(v); await fill(v, '#recurring-contact', '0908123456'); await submit(v);
    assert.match(v.container.textContent, /Chưa xác định yêu cầu đã được gửi/);
    assert.equal(button(v, 'Gửi yêu cầu'), undefined);
    await submit(v); assert.equal(v.writes.length, 1); assert.deepEqual(v.navigations, []);
    assert.ok(v.container.querySelector('a[href="/my-bookings?tab=recurring"]'));
  } finally { await v.cleanup(); }
});
