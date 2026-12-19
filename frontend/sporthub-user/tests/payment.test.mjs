import test, { before, after, beforeEach, afterEach } from 'node:test';
import assert from 'node:assert/strict';
import { fileURLToPath } from 'node:url';
import { createServer } from 'vite';

let server, Payment, client, service, fixture, hold;


const snapshot = { bookingId: 901, bookingCode: 'SHtest', bookingStatus: 'PENDING', bookingDate: '2026-11-25',
  subtotal: 390000, discount: 78000, totalAmount: 312000, voucherCode: 'PAY20', payOSEnabled: false, payment: null };
const attempt = { id: 71, status: 'PENDING', amount: 312000, isMock: false, provider: 'PAYOS' };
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
const render = () => { fixture.index = 0; fixture.effectIndex = 0; return Payment(); };
const tick = () => new Promise(resolve => setImmediate(resolve));
async function loaded() { render(); await tick(); return render(); }
const response = (config, data) => ({ status: 200, statusText: 'OK', data, headers: {}, config });

test('a delayed payOS response cannot replace another booking after navigation', async () => {
  let finish, pendingConfig;
  client.defaults.adapter = config => {
    if (config.method === 'post') { pendingConfig = config; return new Promise(resolve => { finish = resolve; }); }
    return Promise.resolve(response(config, config.url.includes('/902/')
      ? { ...snapshot, bookingId: 902, bookingCode: 'SHSECOND' }
      : { ...snapshot, payOSEnabled: true }));
  };
  await loaded(); render(); await tick();
  assert.equal(typeof finish, 'function');
  fixture.location.search = '?bookingId=902'; await loaded();
  finish(response(pendingConfig, { ...snapshot, payOSEnabled: true, payment: { ...attempt, orderCode: 123 } }));
  await tick(); await tick();
  assert.ok(text(render()).includes('SHSECOND'));
  assert.ok(!text(render()).includes('SHtest'));
});



test('payment polling stops after backend confirms and cleans up on leaving the page', async () => {
  const originalWindow = globalThis.window, originalInterval = globalThis.setInterval, originalClear = globalThis.clearInterval;
  const active = new Map(); let next = 1, refresh;
  globalThis.window = {};
  globalThis.setInterval = (callback, delay) => { const id = next++; active.set(id, delay); if (delay === 3000) refresh = callback; return id; };
  globalThis.clearInterval = id => active.delete(id);
  try {
    await loaded();
    assert.ok([...active.values()].includes(3000));
    client.defaults.adapter = async config => response(config, { ...snapshot, bookingStatus: 'CONFIRMED', payment: { ...attempt, status: 'SUCCESS' } });
    refresh(); await tick(); await tick(); render();
    assert.ok(![...active.values()].includes(3000));
    assert.ok(text(render()).includes('Đã thanh toán'));
    for (const effect of fixture.effects) effect?.cleanup?.();
    assert.equal(active.size, 0);
  } finally {
    globalThis.setInterval = originalInterval; globalThis.clearInterval = originalClear;
    if (originalWindow === undefined) delete globalThis.window; else globalThis.window = originalWindow;
  }
});



before(async () => {
  server = await createServer({ configLoader: 'runner', cacheDir: '.qa-cache/payment.test.mjs', optimizeDeps: { noDiscovery: true, include: [] }, root: fileURLToPath(new URL('..', import.meta.url)), server: { middlewareMode: true, hmr: false }, appType: 'custom', plugins: [{
    name: 'payment-hooks', enforce: 'pre',
    transform(code, id) {
      if (!/user[\/]pages[\/]payment\.jsx/.test(id)) return;
      return code.replace("from 'react'", "from 'payment-test-hooks'").replace("from 'react-router-dom'", "from 'payment-test-router'").replace("from '@/services/reviewService'", "from 'payment-test-details'");
    },
    resolveId(id) { if (id.startsWith('payment-test-')) return '\0' + id; },
    load(id) {
      if (id === '\0payment-test-hooks') return 'export const useState=initial=>globalThis.__paymentTest.useState(initial); export const useRef=initial=>globalThis.__paymentTest.useRef(initial); export const useEffect=(callback,deps)=>globalThis.__paymentTest.useEffect(callback,deps);';
      if (id === '\0payment-test-details') return 'export const getMyBooking=async()=>(globalThis.__paymentTest.details);';
      if (id === '\0payment-test-router') return 'export const useLocation=()=>globalThis.__paymentTest.location; export const Link=()=>null;';
    },
  }] });
  ({ SinglePaymentPage: Payment } = await server.ssrLoadModule('/src/user/pages/payment.jsx'));
  ({ default: client } = await server.ssrLoadModule('/src/config/axiosClient.js'));
  service = await server.ssrLoadModule('/src/services/paymentService.js');
  hold = await server.ssrLoadModule('/src/components/shared/booking-hold.jsx');
});
afterEach(() => { for (const effect of fixture.effects || []) effect?.cleanup?.(); });
after(async () => { await server?.close(); delete globalThis.__paymentTest; });
beforeEach(() => {
  fixture = { index: 0, effectIndex: 0, effects: [], slots: [], calls: [], location: { search: '?bookingId=901', state: null } };
  fixture.useState = initial => {
    const index = fixture.index++;
    if (!(index in fixture.slots)) fixture.slots[index] = initial;
    return [fixture.slots[index], value => { fixture.slots[index] = typeof value === 'function' ? value(fixture.slots[index]) : value; }];
  };
  fixture.useRef = initial => { const index = fixture.index++; return fixture.slots[index] ??= { current: initial }; };
  fixture.useEffect = (callback, deps) => {
    const index = fixture.effectIndex++;
    const previous = fixture.effects[index];
    if (JSON.stringify(deps) !== JSON.stringify(previous?.deps)) { previous?.cleanup?.(); fixture.effects[index] = { deps, cleanup: callback() }; }
  };
  fixture.details = { canCancel: true, slots: [{ detailId: 1, courtId: 2, courtName: "Sân demo", venueName: "Cơ sở demo", date: "2026-11-29", startTime: "18:00:00", endTime: "19:30:00" }] };
  globalThis.__paymentTest = fixture;
  globalThis.localStorage = { getItem: () => null };
  const storage = new Map(); globalThis.sessionStorage = { getItem: key => storage.get(key), setItem: (key, value) => storage.set(key, value), removeItem: key => storage.delete(key) };
  client.defaults.adapter = async config => { fixture.calls.push(config); return response(config, snapshot); };
});

test('reload loads owned booking by URL ID and ignores fake router money', async () => {
  fixture.location.state = { bookingId: 33, total: 1 };
  const tree = await loaded();
  assert.equal(fixture.calls[0].url, '/bookings/901/payment');
  assert.ok(text(tree).includes('#901')); assert.ok(text(tree).includes('312.000đ'));
  assert.ok(text(tree).includes('78.000đ')); assert.ok(text(tree).includes('Chờ thanh toán'));
  assert.ok(text(tree).includes('Chuyển khoản qua payOS'));
});



test('success shows backend confirmed state and disables payment actions', async () => {
 client.defaults.adapter = async config => response(config,{...snapshot,bookingStatus:'CONFIRMED',payment:{...attempt,status:'SUCCESS'}});
 const tree=await loaded(); assert.ok(text(tree).includes('Đã thanh toán'));
 assert.equal(nodes(tree,n=>typeof n.props?.onClick==='function').length,0);
});





test('payment service rejects malformed server totals', async () => {
  client.defaults.adapter = async config => response(config, { ...snapshot, totalAmount: -1 });
  await assert.rejects(service.loadBookingPayment(901), /hop le/);
});

test('public review callers keep the default of three and homepage can request ten', async () => {
  const reviews = await server.ssrLoadModule('/src/services/reviewService.js');
  client.defaults.adapter = async config => { fixture.calls.push(config); return response(config, Array.from({ length: 12 }, (_, id) => ({ id }))); };
  assert.equal((await reviews.getLatestPublicReviews()).length, 3);
  assert.equal(fixture.calls.at(-1).params.take, 3);
  assert.equal((await reviews.getLatestPublicReviews(10)).length, 10);
  assert.equal(fixture.calls.at(-1).params.take, 10);
});



test('payment displays server voucher snapshot and never exposes voucher editing', async () => {
  let tree = await loaded();
  assert.ok(text(tree).includes('Voucher đã áp dụngPAY20'));
  assert.equal(button(tree, 'Kiểm tra mã'), undefined);
  assert.equal(nodes(tree, node => node.type === 'input').length, 0);
  fixture.effects.forEach(effect => effect?.cleanup?.()); fixture.effects = [];
  client.defaults.adapter = async config => response(config, { ...snapshot, voucherCode: null, discount: 0, totalAmount: 390000 });
  tree = await loaded();
  assert.ok(text(tree).includes('Voucher đã áp dụngKhông áp dụng'));
  assert.ok(text(tree).includes('390.000đ'));
});

test('cancel posts once and reloads authoritative expired/cancelled state', async () => {
  await loaded();
  client.defaults.adapter = async config => { fixture.calls.push(config); return response(config, { ...snapshot, bookingStatus: 'CANCELLED' }); };
  await button(render(), 'Hủy đơn đặt sân').props.onClick();
  assert.equal(fixture.calls.filter(call => call.url.endsWith('/cancel')).length, 0);
  await button(render(), 'Xác nhận hủy').props.onClick();
  assert.equal(fixture.calls.filter(call => call.url.endsWith('/cancel')).length, 1);
  assert.equal(button(render(), 'Tạo lần thanh toán mô phỏng'), undefined);
  assert.equal(button(render(), 'Hủy đơn đặt sân'), undefined);
  assert.ok(text(render()).includes('Chọn lại khung giờ'));
});

test('reload expired booking hides pending mutations and payment controls', async () => {
  client.defaults.adapter = async config => response(config, { ...snapshot, bookingStatus: 'EXPIRED' });
  const tree = await loaded();
  assert.equal(button(tree, 'Hủy đơn đặt sân'), undefined);
  assert.equal(button(tree, 'Kiểm tra mã'), undefined);
  assert.equal(button(tree, 'Tạo lần thanh toán mô phỏng'), undefined);
});

test('hold countdown uses server clock offset and never extends after local clock moves backwards', () => {
  assert.equal(hold.remainingHoldSeconds('2026-11-15T00:15:00Z', '2026-11-15T00:00:00Z', 10000, 70000), 840);
  assert.equal(hold.remainingHoldSeconds('2026-11-15T00:15:00Z', '2026-11-15T00:00:00Z', 10000, 0), 900);
  assert.equal(hold.remainingHoldSeconds('2026-11-15T00:15:00Z', '2026-11-15T00:00:00Z', 0, 9999999), 0);
  assert.equal(hold.remainingHoldSeconds(null, null, 0), null);
});

test('payOS uses backend amounts and reload restores the same QR attempt', async () => {
  const payment = { id: 81, status: 'PENDING', amount: 2000, isMock: false, isDemo: true,
    orderCode: 123456789012345, paymentLinkId: 'stored-link', qrCode: 'stored-bank-qr', checkoutUrl: 'https://pay.payos.vn/web/stored-link' };
  client.defaults.adapter = async config => { fixture.calls.push(config); return response(config, {
    ...snapshot, subtotal: 195000, discount: 0, totalAmount: 195000, payOSEnabled: true,
    payment: config.method === 'get' ? null : payment }); };
  await loaded();
  render(); await tick(); render();
  const call = fixture.calls.find(c => c.url.endsWith('/payos'));
  assert.deepEqual(JSON.parse(call.data), { expectedTotal: 195000 });
  assert.ok(text(render()).includes('Giá đặt sân')); assert.ok(text(render()).includes('Demo')); assert.ok(text(render()).includes('195.000đ'));
  assert.ok(!text(render()).includes('Số tiền chuyển khoản thử')); assert.ok(!text(render()).includes('2.000đ'));
  assert.equal(button(render(), 'Mô phỏng SUCCESS'), undefined);
  assert.equal(nodes(render(), n => n.props?.payment?.paymentLinkId === 'stored-link')[0].props.payment.qrCode, 'stored-bank-qr');
  fixture.effects.forEach(effect => effect?.cleanup?.()); fixture.effects = [];
  client.defaults.adapter = async config => { fixture.calls.push(config); return response(config, { ...snapshot, payment, payOSEnabled: true }); };
  await loaded();
  assert.equal(nodes(render(), n => n.props?.payment?.paymentLinkId === 'stored-link')[0].props.payment.orderCode, payment.orderCode);
  assert.equal(fixture.calls.filter(c => c.method === 'post').length, 1);
});

test('return and cancel query parameters never confirm payment', async () => {
  fixture.location.search = '?bookingId=901&status=PAID&code=00&cancel=false&orderCode=123';
  client.defaults.adapter = async config => { fixture.calls.push(config); return response(config, { ...snapshot, payOSEnabled: true }); };
  const tree = await loaded();
  assert.ok(!text(tree).includes('Đã xác nhận thanh toán'));
  assert.equal(fixture.calls.filter(c => /mock|result/.test(c.url)).length, 0);
});

test('payOS polling confirms from backend and reports a failed refresh', async () => {
  const originalWindow = globalThis.window, originalInterval = globalThis.setInterval;
  let refresh;
  globalThis.window = {};
  globalThis.setInterval = (callback, delay) => { if (delay === 3000) refresh = callback; return 0; };
  const payment = { id: 81, status: 'PENDING', amount: 2000, isMock: false, isDemo: true, orderCode: 123 };
  try {
    client.defaults.adapter = async config => response(config, { ...snapshot, payOSEnabled: true, payment });
    await loaded();
    client.defaults.adapter = async () => { throw new Error('offline'); };
    refresh(); await tick(); await tick();
    assert.ok(text(render()).includes('Chưa đọc được trạng thái mới'));
    client.defaults.adapter = async config => response(config, { ...snapshot, bookingStatus: 'CONFIRMED', payment: { ...payment, status: 'SUCCESS' } });
    refresh(); await tick(); await tick();
    assert.ok(text(render()).includes('Đã xác nhận đặt sân'));
    assert.equal(button(render(), 'Chuyển khoản QR qua payOS'), undefined);
  } finally {
    fixture.cleanup?.(); globalThis.setInterval = originalInterval;
    if (originalWindow === undefined) delete globalThis.window; else globalThis.window = originalWindow;
  }
});

test('stale poll snapshots cannot undo confirmed payment or a newer price revision', () => {
  const confirmed = { ...snapshot, priceRevision: 2, payment: { ...attempt, status: 'SUCCESS' } };
  assert.equal(service.newerPaymentReceipt(confirmed, snapshot), confirmed);
  const revised = { ...snapshot, priceRevision: 3 };
  assert.equal(service.newerPaymentReceipt(revised, { ...snapshot, priceRevision: 2 }), revised);
});

test('checkout renders bank QR only before expiry and keeps waiting state explicit', async () => {
  const { PayOSCheckout } = await server.ssrLoadModule('/src/components/shared/payos-checkout.jsx');
  const { createElement } = await import('react');
  const { renderToStaticMarkup } = await import('react-dom/server');
  const payment = { expiresAtUtc: '2030-01-01T00:15:00Z', qrCode: 'BANK-QR', checkoutUrl: 'https://pay.payos.vn/web/test' };
  const live = renderToStaticMarkup(createElement(PayOSCheckout, { payment, serverNow: '2030-01-01T00:00:00Z' }));
  assert.ok(live.includes('<svg')); assert.ok(live.includes('Chưa nhận được xác nhận'));
  const expired = renderToStaticMarkup(createElement(PayOSCheckout, { payment, serverNow: payment.expiresAtUtc }));
  assert.ok(!expired.includes('<svg')); assert.ok(!expired.includes('https://pay.payos.vn/web/test'));
  assert.ok(expired.includes('Đã hết thời gian giữ chỗ'));
});


test('server deadline counts down locally and hides QR and actions at zero before the next poll', async () => {
  const originalNow = Date.now, originalInterval = globalThis.setInterval;
  let now = 10000, advance;
  Date.now = () => now;
  globalThis.setInterval = (callback, delay) => { if (delay === 1000) advance = callback; return 0; };
  const data = { ...snapshot, mockEnabled: false, payOSEnabled: true,
    serverNowUtc: '2030-01-01T00:00:33Z', holdExpiresAtUtc: '2030-01-01T00:15:00Z',
    payment: { id: 81, status: 'PENDING', isMock: false, amount: 2000, provider: 'PAYOS', qrCode: 'REAL-PROVIDER-QR', expiresAtUtc: '2030-01-01T00:15:00Z' } };
  try {
    client.defaults.adapter = async config => response(config, data);
    let tree = await loaded();
    assert.ok(text(tree).includes('Giữ chỗ còn 14:27'));
    assert.ok(text(tree).includes('Sân demo')); assert.ok(text(tree).includes('Cơ sở demo'));
    assert.ok(text(tree).includes('18:00 – 19:30'));
    assert.equal(nodes(tree, n => n.props?.payment?.qrCode === 'REAL-PROVIDER-QR').length, 1);
    now += 1000; advance();
    assert.ok(text(render()).includes('Giữ chỗ còn 14:26'));
    now += 867000; advance(); tree = render();
    assert.ok(text(tree).includes('Đã hết thời gian giữ chỗ'));
    assert.ok(text(tree).includes('Chọn lại khung giờ'));
    assert.ok(!text(tree).includes('Giữ chỗ còn'));
    assert.equal(nodes(tree, n => n.props?.payment?.qrCode === 'REAL-PROVIDER-QR').length, 0);
    assert.equal(button(tree, 'Chuyển khoản QR qua payOS'), undefined);
    assert.equal(button(tree, 'Hủy đơn đặt sân'), undefined);
  } finally { Date.now = originalNow; globalThis.setInterval = originalInterval; }
});

test('reload uses the refreshed backend clock and never restarts the reservation duration', async () => {
  const data = { ...snapshot, mockEnabled: false, serverNowUtc: '2030-01-01T00:00:33Z', holdExpiresAtUtc: '2030-01-01T00:15:00Z' };
  client.defaults.adapter = async config => response(config, data);
  assert.ok(text(await loaded()).includes('Giữ chỗ còn 14:27'));
  fixture.effects.forEach(effect => effect?.cleanup?.()); fixture.effects = []; fixture.slots = [];
  client.defaults.adapter = async config => response(config, { ...data, serverNowUtc: '2030-01-01T00:02:33Z' });
  assert.ok(text(await loaded()).includes('Giữ chỗ còn 12:27'));
});

test('disabled mock never labels a real confirmed booking as simulated', async () => {
  client.defaults.adapter = async config => response(config, { ...snapshot, bookingStatus: 'CONFIRMED', mockEnabled: false,
    payment: { id: 81, status: 'SUCCESS', isMock: false, isDemo: true, amount: 2000, orderCode: 123 } });
  const tree = await loaded();
  assert.ok(text(tree).includes('Đã xác nhận đặt sân'));
  assert.ok(text(tree).includes('Xem lịch đặt của tôi'));
  assert.ok(!text(tree).includes('Thanh toán mô phỏng'));
  assert.equal(nodes(tree, n => n.props?.receipt && n.props?.onChanged).length, 0);
});

test('keeping a booking closes confirmation without posting a cancellation', async () => {
  await loaded();
  button(render(), 'Hủy đơn đặt sân').props.onClick();
  assert.equal(nodes(render(), n => n.props?.open === true).length, 1);
  assert.ok(text(render()).includes('Khung giờ này sẽ được mở lại cho người khác đặt.'));
  button(render(), 'Giữ đơn').props.onClick();
  assert.equal(nodes(render(), n => n.props?.open === true).length, 0);
  assert.equal(fixture.calls.filter(call => call.url.endsWith('/cancel')).length, 0);
});

test('payment card owns the secondary cancellation action and adjacent display slots merge', async () => {
  const first = { detailId: 1, courtId: 7, courtName: 'Sân gộp', venueName: 'Cơ sở A', date: '2026-11-29', startTime: '17:00:00', endTime: '18:00:00' };
  fixture.details.slots = [first, { ...first, detailId: 2, startTime: '18:00:00', endTime: '19:00:00' }];
  const tree = await loaded();
  const paymentCard = nodes(tree, node => node.props?.className?.includes('lg:row-span-2'))[0];
  const cancel = button(paymentCard, 'Hủy đơn đặt sân');
  assert.ok(cancel);
  assert.equal(cancel.props.variant, 'destructive');
  const voucherCard = nodes(tree, node => node.props?.className?.includes('lg:row-start-2'))[0];
  assert.equal(button(voucherCard, 'Hủy đơn đặt sân'), undefined);
  assert.equal(nodes(tree, node => node.type === 'h3' && text(node) === 'Sân gộp').length, 1);
  assert.ok(text(tree).includes('17:00 – 19:00'));
});

test('backend cancellation eligibility is required even for a pending booking', async () => {
  fixture.details.canCancel = false;
  const tree = await loaded();
  assert.equal(button(tree, 'Hủy đơn đặt sân'), undefined);
  assert.equal(button(tree, 'Kiểm tra mã'), undefined);
});

test('cancellation failure keeps the confirmation open and does not claim cancellation', async () => {
  await loaded();
  button(render(), 'Hủy đơn đặt sân').props.onClick();
  client.defaults.adapter = async config => {
    if (config.url.endsWith('/cancel')) throw Object.assign(new Error('conflict'), { response: { data: { message: 'Không thể hủy lúc này' } } });
    return response(config, snapshot);
  };
  await button(render(), 'Xác nhận hủy').props.onClick();
  const tree = render();
  assert.ok(text(tree).includes('Không thể hủy lúc này'));
  assert.ok(text(tree).includes('Chờ thanh toán'));
  assert.equal(nodes(tree, n => n.props?.open === true).length, 1);
});

test('QR displays transfer amount from API for both historical demo and normal payments', async () => {
  const { PayOSCheckout } = await server.ssrLoadModule('/src/components/shared/payos-checkout.jsx');
  const { createElement } = await import('react');
  const { renderToStaticMarkup } = await import('react-dom/server');
  const payment = { expiresAtUtc: '2030-01-01T00:15:00Z', qrCode: 'BANK-QR', amount: 2000 };
  const renderQR = isDemo => renderToStaticMarkup(createElement(PayOSCheckout, { payment: { ...payment, isDemo }, serverNow: '2030-01-01T00:00:00Z' }));
  const demo = renderQR(true);
  assert.ok(demo.includes('Quét mã để thanh toán'));
  assert.ok(demo.includes('Kiểm tra số tiền trong ứng dụng trước khi xác nhận'));
  assert.ok(demo.includes('2.000đ')); assert.ok(!demo.includes('Số tiền chuyển khoản thử'));
  assert.ok(renderQR(false).includes('2.000đ'));
});

test('new full-price QR displays the backend total before and after voucher', async () => {
  const { PayOSCheckout } = await server.ssrLoadModule('/src/components/shared/payos-checkout.jsx');
  const { createElement } = await import('react');
  const { renderToStaticMarkup } = await import('react-dom/server');
  for (const [amount, formatted] of [[200000, '200.000đ'], [180000, '180.000đ']]) {
    const html = renderToStaticMarkup(createElement(PayOSCheckout, {
      payment: { amount, isMock: false, isDemo: false, expiresAtUtc: '2030-01-01T00:15:00Z', qrCode: 'FAKE-QR' },
      serverNow: '2030-01-01T00:00:00Z',
    }));
    assert.ok(html.includes(formatted));
    assert.ok(!html.includes('2.000đ'));
  }
});
