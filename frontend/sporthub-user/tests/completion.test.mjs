import test, { before, after, beforeEach, afterEach } from 'node:test';
import assert from 'node:assert/strict';
import { fileURLToPath } from 'node:url';
import { createServer } from 'vite';

let server, Reviews, AdminVouchers, AdminReviews, AdminPayments, PaymentReconciliation, client, vouchers, fixture;
const receipt = { bookingId: 501, bookingStatus: 'CONFIRMED', totalAmount: 312000 };
const quote = { bookingId: 501, paidAmount: 312000, percentage: 100, refundAmount: 312000, retainedAmount: 0, policyVersion: 'A-20261110', quotedAtUtc: '2030-01-01T00:00:00Z', mockEnabled: true, reason: 'Snapshot policy' };
const response = (config, data) => ({ status: 200, statusText: 'OK', headers: {}, config, data });
const tick = () => new Promise(resolve => setImmediate(resolve));
function nodes(node, predicate) {
  if (!node || typeof node !== 'object') return [];
  if (Array.isArray(node)) return node.flatMap(child => nodes(child, predicate));
  return [...(predicate(node) ? [node] : []), ...nodes(node.props?.children, predicate)];
}
function text(node) {
  if (node == null || typeof node === 'boolean') return '';
  if (typeof node !== 'object') return String(node);
  return Array.isArray(node) ? node.map(text).join('') : text(node.props?.children);
}
const button = (tree, label) => nodes(tree, node => typeof node.props?.onClick === 'function' && text(node).includes(label))[0];
const render = (Component = Reviews, props = fixture.props) => { fixture.index = 0; return Component(props); };
async function loaded(Component = Refund, props = fixture.props) { render(Component, props); await tick(); return render(Component, props); }

before(async () => {
  server = await createServer({ root: fileURLToPath(new URL('..', import.meta.url)), server: { middlewareMode: true, hmr: false }, appType: 'custom', plugins: [{
    name: 'completion-hooks', enforce: 'pre',
    transform(code, id) {
      if (!['/components/shared/court-reviews.jsx', '/admin/pages/vouchers.jsx', '/admin/pages/reviews.jsx', '/admin/pages/payments.jsx'].some(path => id.endsWith(path))) return;
      return code.replace("from 'react'", "from 'completion-hooks'").replace("from '@/services/authz'", "from 'completion-authz'")
        .replace("from '@/components/shared/venue-api'", "from 'completion-venue-api'")
        .replace("from '@/components/shared'", "from 'completion-shared'");
    },
    resolveId(id) { if (id.startsWith('completion-')) return '\0' + id; },
    load(id) {
      if (id === '\0completion-hooks') return 'export const useState=value=>globalThis.__completion.useState(value); export const useRef=value=>globalThis.__completion.useRef(value); export const useEffect=(callback,deps)=>globalThis.__completion.useEffect(callback,deps); export const useLayoutEffect=useEffect;';
      if (id === '\0completion-authz') return 'export const hasPermission=()=>true; export const hasRole=roles=>!!globalThis.__completion.isAdmin && roles.includes("ADMIN");';
      if (id === '\0completion-venue-api') return 'export const useRemote=(load,deps=[])=>{const [state,setState]=globalThis.__completion.useState({data:null,error:"",loading:true});globalThis.__completion.useEffect(()=>{let active=true;setState({data:null,error:"",loading:true});Promise.resolve().then(load).then(data=>{if(active)setState({data,error:"",loading:false})}).catch(error=>{if(active)setState({data:null,error:error.message,loading:false})});return()=>{active=false}},deps);return {...state,reload:()=>{}}}; export const RemoteState=()=>null;';
      if (id === '\0completion-shared') return 'export const PageHeader=()=>null; export const StatCard=()=>null; export const StatusBadge=({children})=>children; export const paymentStatusMeta={};';
    },
  }] });
  ({ CourtReviews: Reviews } = await server.ssrLoadModule('/src/components/shared/court-reviews.jsx'));
  ({ default: AdminVouchers } = await server.ssrLoadModule('/src/admin/pages/vouchers.jsx'));
  ({ default: AdminReviews } = await server.ssrLoadModule('/src/admin/pages/reviews.jsx'));
  ({ default: AdminPayments, PaymentReconciliation } = await server.ssrLoadModule('/src/admin/pages/payments.jsx'));
  ({ default: client } = await server.ssrLoadModule('/src/config/axiosClient.js'));
  vouchers = await server.ssrLoadModule('/src/services/voucherAdminService.js');
});
after(async () => { await server?.close(); delete globalThis.__completion; });
beforeEach(() => {
  fixture = { index: 0, slots: [], effects: new Map(), cleanups: new Map(), calls: [], reloads: 0 };
  fixture.props = { receipt, onChanged: async () => { fixture.reloads++; } };
  fixture.useState = value => { const index = fixture.index++; if (!(index in fixture.slots)) fixture.slots[index] = typeof value === 'function' ? value() : value; return [fixture.slots[index], next => { fixture.slots[index] = typeof next === 'function' ? next(fixture.slots[index]) : next; }]; };
  fixture.useRef = value => { const index = fixture.index++; return fixture.slots[index] ??= { current: value }; };
  fixture.useEffect = (callback, deps) => {
    const index = fixture.index++;
    if (fixture.effects.get(index) !== JSON.stringify(deps)) {
      fixture.cleanups.get(index)?.();
      fixture.effects.set(index, JSON.stringify(deps));
      fixture.cleanups.set(index, callback());
    }
  };
  globalThis.__completion = fixture; globalThis.localStorage = { getItem: () => null };
  const storage = new Map(); globalThis.sessionStorage = { getItem: key => storage.get(key), setItem: (key, value) => storage.set(key, value) };
  client.defaults.adapter = async config => { fixture.calls.push(config); return response(config, {}); };
});
afterEach(() => { for (const cleanup of fixture.cleanups.values()) cleanup?.(); });









test('public court reviews use server statistics and pagination', async () => {
  client.defaults.adapter = async config => { fixture.calls.push(config); return response(config, { averageRating: 4.5, total: 6, items: [{ id: 1, rating: 5, comment: 'Real saved review', author: 'Player', createdAt: '2030-01-01' }] }); };
  const props = { courtId: 7 }; const tree = await loaded(Reviews, props);
  const summary = nodes(tree, node => node.type?.name === 'RatingSummary')[0];
  assert.deepEqual(summary?.props, { averageRating: 4.5, reviewCount: 6 });
  assert.ok(text(tree).includes('Real saved review'));
  button(tree, 'Sau').props.onClick(); await loaded(Reviews, props);
  assert.equal(fixture.calls.at(-1).url, '/courts/7/reviews'); assert.equal(fixture.calls.at(-1).params.skip, 5);
});

test('admin voucher service creates edits disables and reads usage via actual API contracts', async () => {
  const data = { code: 'ADMIN20', discountType: 'PERCENT', discountValue: 20, minAmount: 0, expiryDate: '2030-01-01T00:00', usageLimit: 10, isActive: true };
  await vouchers.saveAdminVoucher(null, data); await vouchers.saveAdminVoucher(4, data); await vouchers.setVoucherActive(4, false); await vouchers.listVoucherUsages(4, 20);
  assert.deepEqual(fixture.calls.map(call => [call.method, call.url]), [['post', '/admin/vouchers'], ['put', '/admin/vouchers/4'], ['patch', '/admin/vouchers/4/active'], ['get', '/admin/vouchers/4/usages']]);
  assert.deepEqual(JSON.parse(fixture.calls[2].data), { isActive: false });
});

test('admin screens read API lists instead of mock collections', async () => {
  client.defaults.adapter = async config => { fixture.calls.push(config); return response(config,
    config.url === '/admin/reviews/filters' ? { venues: [], courts: [] } : { items: [], total: 0 }); };
  await loaded(AdminVouchers); assert.equal(fixture.calls[0].url, '/admin/vouchers');
  fixture.slots = []; fixture.effects.clear(); await loaded(AdminReviews); assert.equal(fixture.calls.at(-1).url, '/admin/reviews');
});

test('payment reports render scoped backend revenue and reserve review actions for admin', async () => {
  const report = { revenue: 90000, legacyUnattributedRevenue: 0, note: 'Revenue is not a withdrawable balance',
    records: [{ id: 8, bookingId: null, bookingGroupId: 10, orderCode: 123, amount: 90000, receivedAmount: 90000, status: 'SUCCESS' }],
    allocations: Array.from({ length: 3 }, () => ({ paymentId: 8, ownerId: 2, venueId: 6, courtId: 12, amount: 30000 })),
    reviewNotes: [] };
  const adminReport = { totalItems: 1, totalReceived: 90000, successfulCount: 1, failedCount: 0, refundTotal: 0,
    methods: [], items: [{ id: 8, bookingId: 10, bookingCode: 'SHREPORT', orderCode: 123, amount: 90000, receivedAmount: 90000,
      status: 'SUCCESS', method: 'BankTransfer', paidAt: null, bookingRefundStatus: 'REFUNDED',
      reconciliationReason: 'ADMIN_CANCELLED_REFUND_REQUIRED' }] };
  client.defaults.adapter = async config => {
    fixture.calls.push(config);
    return response(config, config.url === '/admin/payments' ? adminReport : report);
  };
  let tree = await loaded(AdminPayments);
  assert.equal(fixture.calls[0].url, '/admin/payments');
  const rows = current => {
    const component = nodes(current, node => node.type?.name === 'PaymentRows')[0];
    return component.type(component.props);
  };
  assert.match(text(rows(tree)), /90\.000/);
  assert.match(text(rows(tree)), /SHREPORT/);
  const status = nodes(rows(tree), node => node.type?.name === 'PaymentStatus')[0];
  const statusText = text(status.type(status.props));
  assert.match(statusText, /Đã hoàn tiền/);
  assert.doesNotMatch(statusText, /cần hoàn tiền/);
  assert.equal(nodes(tree, n => n.type === 'textarea').length, 0);
  fixture.isAdmin = true;
  fixture.slots = []; fixture.effects.clear(); fixture.cleanups.clear(); fixture.calls = [];
  tree = await loaded(PaymentReconciliation);
  assert.equal(fixture.calls[0].url, '/payments');
  assert.match(text(rows(tree)), /Nhóm đặt sân #10/);
  assert.doesNotMatch(text(rows(tree)), /#null/);
  assert.match(text(rows(tree)), /1 phân bổ/);
  assert.equal(nodes(tree, n => n.type === 'textarea').length, 0);
  button(rows(tree), 'Chi tiết').props.onClick({ currentTarget: null });
  tree = render(PaymentReconciliation);
  const allocation = nodes(tree, node => node.type?.name === 'Allocations')[0];
  assert.match(text(allocation.type(allocation.props)), /Sân #1290\.000\s*₫.*3 × 30\.000\s*₫/);
  nodes(tree, n => n.type === 'textarea')[0].props.onChange({ target: { value: 'Bank statement reviewed' } });
  const form = nodes(render(PaymentReconciliation), n => n.type === 'form')[0];
  await form.props.onSubmit({ preventDefault() {} });
  const post = fixture.calls.find(call => call.method === 'post');
  assert.equal(post.url, '/payments/8/review');
  assert.deepEqual(JSON.parse(post.data), { note: 'Bank statement reviewed' });
});
