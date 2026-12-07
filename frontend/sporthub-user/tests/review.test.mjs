import test, { before, after, beforeEach } from 'node:test';
import assert from 'node:assert/strict';
import { fileURLToPath } from 'node:url';
import { createServer } from 'vite';

let server, Review, History, client, fixture;
const booking = { id: 921, bookingCode: 'REV921', status: 'COMPLETED', bookingDate: '2026-11-12', totalAmount: 390000, subtotal: 390000, discount: 0,
  canReview: true, review: null, slots: [{ detailId: 1, courtName: 'Review court', venueName: 'Review venue', date: '2026-11-12', price: 390000 }] };
const saved = { id: 31, bookingId: 921, courtId: 51, userId: 7, rating: 4, comment: 'Good session', createdAt: '2026-11-14T12:00:00Z', courtName: 'Review court' };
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
const render = (Page = Review) => { fixture.index = 0; return Page(); };
const tick = () => new Promise(resolve => setImmediate(resolve));
async function loaded(Page = Review) { render(Page); await tick(); return render(Page); }
const response = (config, data) => ({ status: 200, statusText: 'OK', data, headers: {}, config });

before(async () => {
  server = await createServer({ root: fileURLToPath(new URL('..', import.meta.url)), server: { middlewareMode: true, hmr: false }, appType: 'custom', plugins: [{
    name: 'review-hooks', enforce: 'pre',
    transform(code, id) {
      if (!/user[\/]pages[\/](reviews|my-bookings)\.jsx/.test(id)) return;
      return code.replace("from 'react'", "from 'review-test-hooks'").replace("from 'react-router-dom'", "from 'review-test-router'");
    },
    resolveId(id) { if (id.startsWith('review-test-')) return '\0' + id; },
    load(id) {
      if (id === '\0review-test-hooks') return 'export const useState=initial=>globalThis.__reviewTest.useState(initial); export const useRef=initial=>globalThis.__reviewTest.useRef(initial); export const useEffect=(callback,deps)=>globalThis.__reviewTest.useEffect(callback,deps);';
      if (id === '\0review-test-router') return 'export const useLocation=()=>globalThis.__reviewTest.location; export const useSearchParams=()=>[new URLSearchParams(globalThis.__reviewTest.location.search),()=>{}]; export const useNavigate=()=>()=>{}; export const Link=()=>null;';
    },
  }] });
  ({ default: Review } = await server.ssrLoadModule('/src/user/pages/reviews.jsx'));
  ({ default: History } = await server.ssrLoadModule('/src/user/pages/my-bookings.jsx'));
  ({ default: client } = await server.ssrLoadModule('/src/config/axiosClient.js'));
});
after(async () => { await server?.close(); delete globalThis.__reviewTest; });
beforeEach(() => {
  fixture = { index: 0, slots: [], effects: new Map(), calls: [], location: { search: '?bookingId=921' }, booking: structuredClone(booking), reviews: [] };
  fixture.useState = initial => { const index = fixture.index++; const slots = fixture.slots; if (!(index in slots)) slots[index] = initial; return [slots[index], value => { slots[index] = typeof value === 'function' ? value(slots[index]) : value; }]; };
  fixture.useRef = initial => { const index = fixture.index++; return fixture.slots[index] ??= { current: initial }; };
  fixture.useEffect = (callback, deps) => { const index = fixture.index++; if (JSON.stringify(deps) !== fixture.effects.get(index)) { fixture.effects.set(index, JSON.stringify(deps)); callback(); } };
  globalThis.__reviewTest = fixture; globalThis.localStorage = { getItem: () => null };
  const testFixture = fixture;
  client.defaults.adapter = async config => {
    testFixture.calls.push(config);
    return response(config, config.url === '/reviews/mine' ? testFixture.reviews : config.url === '/bookings/mine' ? [testFixture.booking] : config.url === '/open-play/my-bookings' ? [] : testFixture.booking);
  };
});

test('review reload reads owned server booking and saved review without mock data', async () => {
  fixture.booking = { ...booking, canReview: false, review: saved }; fixture.reviews = [saved];
  const tree = await loaded();
  assert.deepEqual(fixture.calls.map(call => call.url).sort(), ['/bookings/921', '/reviews/mine']);
  assert.ok(text(tree).includes('Good session')); assert.ok(text(tree).includes('4/5'));
  assert.equal(nodes(tree, node => node.type === 'form').length, 0);
});

test('server eligibility prevents review form even when payment succeeded', async () => {
  fixture.booking = { ...booking, status: 'CONFIRMED', canReview: false, reviewBlockReason: 'Session not finished' };
  const tree = await loaded(); assert.ok(text(tree).includes('Session not finished')); assert.equal(nodes(tree, node => node.type === 'form').length, 0);
});

test('submit sends only rating/comment, guards fast double submit and reloads saved result', async () => {
  await loaded();
  nodes(render(), node => node.props?.['aria-label'] === '4 sao')[0].props.onClick();
  nodes(render(), node => node.props?.maxLength === 2000)[0].props.onChange({ target: { value: 'Good session' } });
  let finish;
  client.defaults.adapter = async config => { fixture.calls.push(config); if (config.method === 'post') { await new Promise(resolve => { finish = resolve; }); fixture.booking = { ...booking, canReview: false, review: saved }; fixture.reviews = [saved]; return response(config, saved); } return response(config, config.url === '/reviews/mine' ? fixture.reviews : fixture.booking); };
  const submit = nodes(render(), node => node.type === 'form')[0].props.onSubmit;
  const first = submit({ preventDefault() {} }); await tick(); await submit({ preventDefault() {} });
  assert.equal(fixture.calls.filter(call => call.method === 'post').length, 1); finish(); await first;
  const post = fixture.calls.find(call => call.method === 'post'); assert.equal(post.url, '/bookings/921/review'); assert.deepEqual(JSON.parse(post.data), { rating: 4, comment: 'Good session' });
  assert.equal(nodes(render(), node => node.type === 'form').length, 0); assert.ok(text(render()).includes('Good session'));
});

test('duplicate conflict displays error and reconciles already persisted review', async () => {
  await loaded();
  client.defaults.adapter = async config => { if (config.method === 'post') { fixture.booking = { ...booking, canReview: false, review: saved }; fixture.reviews = [saved]; throw Object.assign(new Error('Conflict'), { response: { status: 409, data: { message: 'Already reviewed' } } }); } return response(config, config.url === '/reviews/mine' ? fixture.reviews : fixture.booking); };
  await nodes(render(), node => node.type === 'form')[0].props.onSubmit({ preventDefault() {} });
  assert.ok(text(render()).includes('Already reviewed')); assert.ok(text(render()).includes('Good session')); assert.equal(nodes(render(), node => node.type === 'form').length, 0);
});

test('forbidden owned-detail request displays server error and no form', async () => {
  client.defaults.adapter = async () => { throw Object.assign(new Error('Forbidden'), { response: { status: 403, data: { message: 'Not owner' } } }); };
  const tree = await loaded(); assert.ok(text(tree).includes('Not owner')); assert.equal(nodes(tree, node => node.type === 'form').length, 0);
});

test('history reads real bookings and links reviews only according to server eligibility', async () => {
  const tree = await loaded(History); assert.equal(fixture.calls[0].url, '/bookings/mine'); assert.ok(text(tree).includes('REV921'));
  assert.ok(nodes(tree, node => node.props?.to === '/review-court?bookingId=921').length);
  fixture.booking = { ...booking, canReview: false, status: 'CONFIRMED' }; fixture.slots = []; fixture.effects.clear();
  const confirmed = await loaded(History); assert.equal(nodes(confirmed, node => node.props?.to === '/review-court?bookingId=921').length, 0);
  assert.equal(nodes(confirmed, node => /complete-booking/.test(node.props?.to || '')).length, 0);
});

test('booking history explains cancellation reasons in Vietnamese', async () => {
  const cases = [
    ['EXPIRED', 'HOLD_EXPIRED', 'Đơn đã hết thời gian giữ chỗ.'],
    ['EXPIRED', null, 'Đơn đã hết thời gian giữ chỗ.'],
    ['CANCELLED', 'CUSTOMER_CANCELLED', 'Bạn đã hủy đơn đặt sân này.'],
    ['CANCELLED', 'OPEN_PLAY_MIN_NOT_MET', 'Buổi Open Play bị hủy vì chưa đủ người tham gia.'],
    ['CANCELLED', 'INTERNAL_CODE', 'Đơn đặt sân đã được hủy.'],
    ['CANCELLED', 'Sân đang bảo trì', 'Lý do hủy: Sân đang bảo trì'],
  ];
  for (const [status, cancellationReason, message] of cases) {
    fixture.booking = { ...booking, canReview: false, status, cancellationReason };
    fixture.slots = [];
    fixture.effects.clear();
    const rendered = text(await loaded(History));
    assert.ok(rendered.includes(message));
    assert.doesNotMatch(rendered, /HOLD_EXPIRED|CUSTOMER_CANCELLED|OPEN_PLAY_MIN_NOT_MET|INTERNAL_CODE/);
  }
});


test('edit link opens a prefilled review form even for an old hidden review', async () => {
  fixture.location.search = '?bookingId=921&edit=1';
  fixture.booking = { ...booking, canReview: false, review: { ...saved, isHidden: true } }; fixture.reviews = [fixture.booking.review];
  const tree = await loaded(); assert.equal(nodes(tree, node => node.type === 'form').length, 1);
  assert.equal(nodes(tree, node => node.props?.maxLength === 2000)[0].props.value, 'Good session');
  assert.equal(nodes(tree, node => node.props?.['aria-label'] === '4 sao')[0].props['aria-pressed'], true);
  assert.match(text(tree), /Đánh giá đang bị ẩn/);
});
test('editing uses PUT on the existing review and reloads the edited label without creating a second review', async () => {
  fixture.location.search = '?bookingId=921&edit=1'; fixture.booking = { ...booking, canReview: false, review: saved }; fixture.reviews = [saved];
  await loaded(); nodes(render(), n => n.props?.['aria-label'] === '3 sao')[0].props.onClick();
  nodes(render(), n => n.props?.maxLength === 2000)[0].props.onChange({ target: { value: 'Edited session' } });
  client.defaults.adapter = async config => { fixture.calls.push(config); if(config.method === 'put') { const updated = { ...saved, rating: 3, comment: 'Edited session', updatedAtUtc: '2026-11-27T10:00:00Z' }; fixture.booking = { ...booking, canReview: false, review: updated }; fixture.reviews = [updated]; return response(config, updated); } return response(config, config.url === '/reviews/mine' ? fixture.reviews : fixture.booking); };
  await nodes(render(), n => n.type === 'form')[0].props.onSubmit({ preventDefault() {} });
  const write = fixture.calls.find(c => c.method === 'put'); assert.equal(write.url, '/bookings/921/review'); assert.deepEqual(JSON.parse(write.data), { rating: 3, comment: 'Edited session' });
  assert.equal(fixture.calls.some(c => c.method === 'post'), false); assert.match(text(render()), /Đã chỉnh sửa/); assert.match(text(render()), /Edited session/);
  assert.equal(nodes(render(), n => n.type === 'form').length, 0);
});
test('history exposes edit for an existing review and shows its edited label', async () => {
  fixture.booking = { ...booking, canReview: false, review: { ...saved, updatedAtUtc: '2026-11-27T10:00:00Z' } };
  const tree = await loaded(History);
  assert.equal(nodes(tree, n => n.props?.to === '/review-court?bookingId=921&edit=1').length, 1); assert.match(text(tree), /Đã chỉnh sửa/);
});
test('canceling an edit makes no write and restores the saved view', async () => {
  fixture.location.search = '?bookingId=921&edit=1'; fixture.booking = { ...booking, canReview: false, review: saved }; fixture.reviews = [saved];
  await loaded(); const cancel=nodes(render(), n => n.props?.onClick && text(n) === 'Hủy chỉnh sửa')[0]; cancel.props.onClick();
  assert.equal(nodes(render(), n => n.type === 'form').length, 0); assert.equal(fixture.calls.filter(c => ['put','post'].includes(c.method)).length, 0);
});
