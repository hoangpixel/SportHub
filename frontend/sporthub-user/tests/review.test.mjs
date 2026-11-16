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
      if (id === '\0review-test-router') return 'export const useLocation=()=>globalThis.__reviewTest.location; export const Link=()=>null;';
    },
  }] });
  ({ default: Review } = await server.ssrLoadModule('/src/user/pages/reviews.jsx'));
  ({ default: History } = await server.ssrLoadModule('/src/user/pages/my-bookings.jsx'));
  ({ default: client } = await server.ssrLoadModule('/src/config/axiosClient.js'));
});
after(async () => { await server?.close(); delete globalThis.__reviewTest; });
beforeEach(() => {
  fixture = { index: 0, slots: [], effects: new Map(), calls: [], location: { search: '?bookingId=921' }, booking: structuredClone(booking), reviews: [] };
  fixture.useState = initial => { const index = fixture.index++; if (!(index in fixture.slots)) fixture.slots[index] = initial; return [fixture.slots[index], value => { fixture.slots[index] = typeof value === 'function' ? value(fixture.slots[index]) : value; }]; };
  fixture.useRef = initial => { const index = fixture.index++; return fixture.slots[index] ??= { current: initial }; };
  fixture.useEffect = (callback, deps) => { const index = fixture.index++; if (JSON.stringify(deps) !== fixture.effects.get(index)) { fixture.effects.set(index, JSON.stringify(deps)); callback(); } };
  globalThis.__reviewTest = fixture; globalThis.localStorage = { getItem: () => null };
  client.defaults.adapter = async config => { fixture.calls.push(config); return response(config, config.url === '/reviews/mine' ? fixture.reviews : config.url === '/bookings/mine' ? [fixture.booking] : fixture.booking); };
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

