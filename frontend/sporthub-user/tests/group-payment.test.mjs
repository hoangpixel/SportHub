import test from 'node:test';
import assert from 'node:assert/strict';
import { act } from 'react';
import { element, icons, loadComponent, render, wrapper } from './helpers/render-component.mjs';
import { recurringDate, recurringMoney, recurringDateTime, recurringCountdown } from '../src/services/recurring-selection.mjs';
import { shiftVenueDate } from '../src/services/court-contract.mjs';
const { remainingHoldSeconds } = loadComponent('components/shared/booking-hold.jsx', {});

const group = { id: 2, courtId: 12, courtName: 'Sân bóng chuyền', venueName: 'City Club', months: 3, sessionCount: 90,
  startDate: '2099-01-01', endDate: '2099-04-01', status: 'PENDING', subtotal: 680000, discountPercent: 10, discountAmount: 68000, totalAmount: 612000,
  holdExpiresAtUtc: '2099-01-01T00:15:00Z', serverNowUtc: '2099-01-01T00:00:00Z' };
const sessions = [{ id: 20, bookingCode: 'BG-2-20990101', bookingDate: '2099-01-01', totalAmount: 612000 }];
const payment = { bookingGroupId: 2, groupStatus: 'PENDING', status: 'PENDING', amount: 612000, orderCode: 123,
  qrCode: 'stored-bank-qr', checkoutUrl: 'https://pay.payos.vn/web/stored', expiresAtUtc: '2099-01-01T00:10:00Z',
  serverNowUtc: group.serverNowUtc, holdExpiresAtUtc: group.holdExpiresAtUtc };

async function setup({ read = async () => ({ group, sessions }), readPayment = async () => payment, pay = async () => payment } = {}) {
  const originalInterval = globalThis.setInterval, originalClear = globalThis.clearInterval;
  const timers = new Map(); let timerId = 0;
  globalThis.setInterval = (callback, delay) => { const id = ++timerId; timers.set(id, { callback, delay }); return id; };
  globalThis.clearInterval = id => timers.delete(id);
  const ui = {
    '@/components/ui/button': { Button: ({ asChild, ...props }) => asChild ? props.children : element('button', props) },
    '@/components/ui/card': { Card: wrapper, CardContent: wrapper },
  };
  const { PayOSCheckout } = loadComponent('components/shared/payos-checkout.jsx', { ...ui,
    'qrcode.react': { QRCodeSVG: ({ value }) => element('svg', { 'data-qr': value }) },
    './booking-hold': { remainingHoldSeconds },
  });
  const { GroupPaymentPage } = loadComponent('user/components/group-payment.jsx', { ...ui,
    'lucide-react': icons,
    'react-router-dom': { Link: ({ to, ...props }) => element('a', { ...props, href: to }) },
    '@/components/shared/payos-checkout': { PayOSCheckout },
    '@/components/shared/booking-hold': { remainingHoldSeconds },
    '@/services/recurringBookingService': { recurringApi: { group: read, groupPayment: readPayment, payGroup: pay } },
    '@/services/recurring-selection.mjs': { recurringDate, recurringMoney, recurringDateTime, recurringCountdown },
    '@/services/court-contract.mjs': { shiftVenueDate },
  });
  try {
    const view = await render(GroupPaymentPage, { groupId: 2 });
    return { ...view, timers, async interval(delay) {
      await act(async () => { for (const timer of [...timers.values()]) if (timer.delay === delay) await timer.callback(); });
      await view.flush();
    }, async cleanup() { try { await view.cleanup(); } finally { globalThis.setInterval = originalInterval; globalThis.clearInterval = originalClear; } } };
  } catch (error) { globalThis.setInterval = originalInterval; globalThis.clearInterval = originalClear; throw error; }
}
const button = (view, name) => [...view.container.querySelectorAll('button')].find(node => node.textContent === name);

test('existing group payment renders its QR using server time with one checkout link and a compact schedule summary', async () => {
  const view = await setup();
  try {
    assert.equal(view.container.querySelector('h1').textContent, 'Thanh toán đặt sân cố định');
    assert.ok(view.container.querySelector('[data-qr="stored-bank-qr"]'));
    assert.equal(view.container.querySelectorAll('a[href="https://pay.payos.vn/web/stored"]').length, 1);
    assert.ok(view.container.querySelector('a[href="/my-bookings?tab=recurring"]'));
    assert.match(view.container.textContent, /Giữ chỗ còn 10:00/);
    assert.match(view.container.textContent, /31\/03\/2099/);
    assert.match(view.container.textContent, /City Club/);
    assert.doesNotMatch(view.container.textContent, /Chưa xác minh|Booking Group|Hosted Checkout/);
  } finally { await view.cleanup(); }
});

test('a group with no payment yet still counts down and guards duplicate payment creation', async () => {
  let finish, writes = 0;
  const view = await setup({ readPayment: async () => null, pay: () => { writes++; return new Promise(resolve => { finish = resolve; }); } });
  try {
    assert.match(view.container.textContent, /Giữ chỗ còn 15:00/);
    const create = button(view, 'Tạo mã thanh toán');
    assert.equal(create.disabled, false);
    await view.event(create, 'click'); await view.event(create, 'click');
    assert.equal(writes, 1);
    finish(payment); await view.flush();
    assert.ok(view.container.querySelector('[data-qr]'));
  } finally { await view.cleanup(); }
});

test('polling confirms payment, removes QR, offers session codes and stops polling', async () => {
  let paid = false;
  const view = await setup({ readPayment: async () => paid ? { ...payment, groupStatus: 'CONFIRMED', status: 'SUCCESS' } : payment });
  try {
    paid = true; await view.interval(3000);
    assert.match(view.container.textContent, /Toàn bộ lịch cố định đã được xác nhận/);
    assert.equal(view.container.querySelector('[data-qr]'), null);
    assert.ok(view.container.querySelector('a').href.endsWith('?tab=recurring'));
    assert.equal([...view.timers.values()].filter(timer => timer.delay === 3000).length, 0);
  } finally { await view.cleanup(); }
});

test('expired or cancelled groups never expose old bank links or payment creation', async () => {
  for (const state of ['EXPIRED', 'CANCELLED']) {
    const view = await setup({ readPayment: async () => ({ ...payment, groupStatus: state }) });
    try {
      assert.equal(view.container.querySelector('[data-qr]'), null);
      assert.equal(view.container.querySelector('a[href^="https://pay."]'), null);
      assert.equal(button(view, 'Tạo mã thanh toán'), undefined);
      assert.ok(view.container.querySelector('a[href="/court-booking/12?mode=recurring"]'));
    } finally { await view.cleanup(); }
  }
});

test('reconciliation prevents further payment even if a bank success was received', async () => {
  const view = await setup({ readPayment: async () => ({ ...payment, status: 'SUCCESS', reconciliationReason: 'LATE_PAYMENT' }) });
  try {
    assert.match(view.container.textContent, /không chuyển thêm tiền/);
    assert.equal(view.container.querySelector('[data-qr]'), null);
    assert.equal(button(view, 'Tạo mã thanh toán'), undefined);
    assert.doesNotMatch(view.container.textContent, /Toàn bộ lịch cố định đã được xác nhận/);
  } finally { await view.cleanup(); }
});

test('missing server time fails closed and read failures can be retried without inventing payment data', async () => {
  let reads = 0;
  const view = await setup({ read: async () => {
    if (++reads === 1) throw new Error('Mất kết nối');
    return { group: { ...group, serverNowUtc: null }, sessions };
  }, readPayment: async () => null });
  try {
    assert.match(view.container.querySelector('[role=alert]').textContent, /Mất kết nối/);
    await view.event(button(view, 'Tải lại trạng thái'), 'click');
    assert.match(view.container.textContent, /Chưa xác minh được hạn thanh toán/);
    assert.equal(button(view, 'Tạo mã thanh toán').disabled, true);
  } finally { await view.cleanup(); }
});

test('poll failures keep the known transaction and explicitly report unverified status', async () => {
  let reads = 0;
  const view = await setup({ readPayment: async () => { if (++reads > 1) throw new Error('offline'); return payment; } });
  try {
    await view.interval(3000);
    assert.match(view.container.querySelector('[role=alert]').textContent, /Chưa đọc được trạng thái mới/);
    assert.ok(view.container.querySelector('[data-qr]'));
    assert.doesNotMatch(view.container.textContent, /Toàn bộ lịch cố định đã được xác nhận/);
  } finally { await view.cleanup(); }
});
