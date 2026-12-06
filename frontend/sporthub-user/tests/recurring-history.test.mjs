import test from 'node:test';
import assert from 'node:assert/strict';
import React, { act } from 'react';
import { element, icons, loadComponent, render } from './helpers/render-component.mjs';
import * as selection from '../src/services/recurring-selection.mjs';
import { shiftVenueDate } from '../src/services/court-contract.mjs';

const row = (id, extra = {}) => ({ id, status: 'REQUESTED', courtId: 12, courtName: 'Sân bóng chuyền ' + id, venueName: 'City Volleyball Center', createdAt: '2026-12-07T02:30:00Z', expiresAt: '2030-01-10T00:00:00Z', requestedTotalAmount: 400000, offeredTotalAmount: null, startDate: '2030-01-01T00:00:00', endDate: '2030-02-01T00:00:00', months: 1, sessionCount: 4, weekdays: [2], ...extra });
const quote = { revision: 'revision', endDate: '2030-02-01T00:00:00', sessions: [{ date: '2030-01-01T00:00:00', timeSlotIds: [77], total: 95000, conflict: null }], subtotal: 100000, discountPercent: 5, discountAmount: 5000, totalAmount: 95000, minSessions: 4, meetsMinimum: true, canConfirm: true };
const detail = extra => ({ ...row(1), customer: 'Khách hàng', contact: '0908123456', offerVersion: 3, requestedSelection: { courtId: 12, startDate: '2030-01-01', months: 1, weekdays: [2], timeSlotIds: [77] }, requestedQuote: quote, note: 'Chơi đều mỗi tuần', offeredSelection: null, offeredQuote: null, ...extra });
const tag = type => ({ children, ...props }) => element(type, props, children);
const button = (v, label) => [...v.container.querySelectorAll('button')].find(node => node.textContent.trim() === label);
const deferred = () => { let resolve; const promise = new Promise(done => { resolve = done; }); return { promise, resolve }; };
async function setup({ initialQuery = '?tab=recurring', rows = [row(1)], read, readRequest = async () => detail(), accept = async () => detail({ status: 'ACCEPTED', bookingGroupId: 8 }), reject = async () => detail({ status: 'REJECTED' }) } = {}) {
  const reads = [], requests = [], writes = [];
  let route;
  const ui = {
    'lucide-react': icons,
    '@/components/ui/button': { Button: ({ children, asChild, variant, size, ...props }) => asChild ? children : element('button', props, children) },
    '@/components/ui/card': { Card: tag('section'), CardContent: tag('div'), CardHeader: tag('header') },
    '@/components/ui/input': { Input: ({ onChange, ...props }) => element('input', { ...props, onInput: onChange }) },
    '@/components/ui/textarea': { Textarea: ({ onChange, ...props }) => element('textarea', { ...props, onInput: onChange }) },
    '@/services/court-contract.mjs': { shiftVenueDate },
    '@/services/recurring-selection.mjs': selection,
  };
  const { BookingHistoryDate } = loadComponent('components/shared/booking-history-date.jsx', {});
  const { RecurringQuote } = loadComponent('components/shared/recurring-selection.jsx', { ...ui, '@/services/court-contract.mjs': { venueDate: () => '2026-12-07' } });
  const { RecurringHistory } = loadComponent('user/components/recurring-history.jsx', {
    ...ui, '@/components/shared/booking-history-date': { BookingHistoryDate }, '@/components/shared/recurring-selection': { RecurringQuote },
    '@/components/shared/recurring-group-sessions': { GroupSessions: ({ groupId, customer }) => element('div', { 'data-group-id': groupId, 'data-customer': customer }, 'Các buổi đã đặt') },
    'react-router-dom': {
      useSearchParams: () => { const [query, setQuery] = React.useState(initialQuery); route = setQuery; return [new URLSearchParams(query), setQuery]; },
      Link: ({ to, children, ...props }) => element('a', { ...props, href: to, onClick: event => { event.preventDefault(); route(new URL(to, 'http://localhost').search); } }, children),
    },
    '@/services/venueService': { getCourt: async () => ({ prices: [{ timeSlotId: 77, startTime: '18:00:00', endTime: '19:00:00', price: 100000, isActive: true }], schedules: [{ dayOfWeek: 2, openTime: '07:00:00', closeTime: '22:00:00', isClosed: false }] }) },
    '@/services/recurringBookingService': { recurringApi: {
      mine: async (skip, take, status, search) => {
        reads.push({ skip, take, status, search });
        if (read) return read(skip, take, status, search);
        const filtered = rows.filter(item => (!status || item.status === status) && (!search || [item.courtName, item.venueName, '#' + item.id].some(value => value.toLowerCase().includes(search.toLowerCase()))));
        return { items: filtered.slice(skip, skip + take), total: filtered.length, skip, take };
      },
      request: async id => { requests.push(id); return readRequest(id); },
      accept: async (...args) => { writes.push(['accept', ...args]); return accept(...args); },
      reject: async (...args) => { writes.push(['reject', ...args]); return reject(...args); },
    } },
  });
  const view = await render(RecurringHistory); await view.flush();
  return { ...view, reads, requests, writes, async navigate(query) { await act(async () => route(query)); await view.flush(); } };
}
async function field(v, selector, value, event = 'input') { const node = v.container.querySelector(selector); node.value = value; await v.event(node, event); await v.flush(); }

test('recurring cards use the shared booking date, schedule metadata, price and correctly named response deadline', async () => {
  const v = await setup(); try {
    assert.ok(v.container.querySelector('time[datetime="2030-01-01"]'));
    assert.match(v.container.textContent, /1 tháng · 4 buổi/); assert.match(v.container.textContent, /01\/01\/2030 – 31\/01\/2030/);
    assert.match(v.container.textContent, /Hạn nhận phản hồi/); assert.doesNotMatch(v.container.textContent, /Đề nghị hết hạn/);
    assert.equal(button(v, 'Trang trước').disabled, true); assert.equal(button(v, 'Trang sau').disabled, true);
    assert.ok(v.container.querySelector('a[href="/my-bookings?tab=recurring&recurringRequest=1"]'));
  } finally { await v.cleanup(); }
});

test('search and status reset server pagination and clear filters restores all requests', async () => {
  const v = await setup({ rows: Array.from({ length: 12 }, (_, index) => row(index + 1, { status: index % 2 ? 'OFFERED' : 'REQUESTED' })) }); try {
    await v.event(button(v, 'Trang sau'), 'click'); await v.flush(); assert.equal(v.reads.at(-1).skip, 10);
    await field(v, '#recurring-history-status', 'OFFERED', 'change'); assert.equal(v.reads.at(-1).skip, 0); assert.equal(v.reads.at(-1).status, 'OFFERED');
    await field(v, '#recurring-history-search', '  #2  '); await v.event(v.container.querySelector('form[role="search"]'), 'submit'); await v.flush();
    assert.deepEqual(v.reads.at(-1), { skip: 0, take: 10, status: 'OFFERED', search: '#2' });
    await v.event(button(v, 'Xóa bộ lọc'), 'click'); await v.flush();
    assert.deepEqual(v.reads.at(-1), { skip: 0, take: 10, status: undefined, search: undefined });
    assert.equal(v.container.querySelector('#recurring-history-search').value, '');
  } finally { await v.cleanup(); }
});

test('list failures do not appear as zero results and allow retry', async () => {
  let attempts = 0; const v = await setup({ read: async () => { if (++attempts === 1) throw new Error('private database error'); return { items: [], total: 0 }; } }); try {
    assert.match(v.container.textContent, /Chưa tải được lịch đặt cố định/); assert.doesNotMatch(v.container.textContent, /private database error|Chưa có yêu cầu đặt sân/);
    await v.event(button(v, 'Thử lại'), 'click'); await v.flush(); assert.match(v.container.textContent, /Chưa có yêu cầu đặt sân/);
  } finally { await v.cleanup(); }
});

test('request details show real sessions and contact, with no accept action before an offer', async () => {
  const v = await setup({ initialQuery: '?tab=recurring&recurringRequest=1' }); try {
    assert.deepEqual(v.requests, [1]); assert.equal(v.reads.length, 0);
    assert.match(v.container.textContent, /0908123456|18:00 – 19:00/); assert.match(v.container.textContent, /Chơi đều mỗi tuần/);
    assert.ok(v.container.querySelector('[aria-label="Danh sách buổi chơi"]'));
    assert.equal(button(v, 'Đồng ý đề nghị'), undefined); assert.match(v.container.textContent, /chưa được giữ chỗ/);
  } finally { await v.cleanup(); }
});

test('accept is guarded against duplicate clicks and opens the returned booking group', async () => {
  const wait = deferred(); const v = await setup({ initialQuery: '?recurringRequest=1', readRequest: async () => detail({ status: 'OFFERED', offeredQuote: quote }), accept: () => wait.promise });
  try {
    const accept = button(v, 'Đồng ý đề nghị'); await v.event(accept, 'click'); await v.event(accept, 'click');
    assert.deepEqual(v.writes, [['accept', 1, 3]]);
    wait.resolve(detail({ status: 'ACCEPTED', offeredQuote: quote, bookingGroupId: 8 })); await v.flush();
    assert.ok(v.container.querySelector('[data-group-id="8"][data-customer="true"]'));
    assert.equal(button(v, 'Đồng ý đề nghị'), undefined);
  } finally { wait.resolve(detail({ status: 'ACCEPTED' })); await v.cleanup(); }
});

test('a failed rejection keeps its reason and does not fabricate a successful transition', async () => {
  const v = await setup({ initialQuery: '?recurringRequest=1', readRequest: async () => detail({ status: 'OFFERED', offeredQuote: quote }), reject: async () => { throw Object.assign(new Error('conflict'), { response: { status: 409 } }); } });
  try {
    await field(v, '#recurring-reject-reason', '  Muốn đổi giờ  '); await v.event(button(v, 'Từ chối đề nghị'), 'click'); await v.flush();
    assert.deepEqual(v.writes, [['reject', 1, 3, 'Muốn đổi giờ']]);
    assert.match(v.container.textContent, /Đề nghị đã thay đổi hoặc hết hạn/);
    assert.equal(v.container.querySelector('textarea').value, '  Muốn đổi giờ  '); assert.ok(button(v, 'Đồng ý đề nghị'));
  } finally { await v.cleanup(); }
});

test('late responses cannot replace a different request and invalid IDs never fetch details', async () => {
  const wait = deferred(); const v = await setup({ initialQuery: '?recurringRequest=1', readRequest: id => id === 1 ? wait.promise : Promise.resolve(detail({ id: 2, courtName: 'Sân mới' })) });
  try {
    await v.navigate('?recurringRequest=2'); assert.match(v.container.textContent, /Sân mới/);
    wait.resolve(detail()); await v.flush(); assert.match(v.container.textContent, /Sân mới/); assert.doesNotMatch(v.container.textContent, /Sân bóng chuyền 1/);
    await v.navigate('?recurringRequest=bad'); assert.match(v.container.textContent, /Mã yêu cầu đặt sân không hợp lệ/); assert.deepEqual(v.requests, [1, 2]);
  } finally { wait.resolve(detail()); await v.cleanup(); }
});
