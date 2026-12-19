import test from 'node:test';
import assert from 'node:assert/strict';
import { element, icons, loadComponent, render, wrapper } from './helpers/render-component.mjs';
import { venueDate } from '../src/services/court-contract.mjs';

const venues = [{ id: 7, name: 'Cơ sở được phép' }];
const response = { from: '2026-11-23', to: '2026-11-23', allVenues: true, venues, items: [] };
const failed = (status, data = '') => ({ response: { status, data } });

test('admin and owner discover recurring requests at the top and use separate list scopes', async () => {
  for (const [role, scope] of [['ADMIN', 'admin'], ['OWNER', 'owner']]) {
    let reads = 0;
    const view = await bookingsPage(async () => { reads++; return response; }, { search: '?tab=recurring', role });
    try {
      assert.equal(reads, 0);
      assert.equal(view.container.querySelector('[data-recurring-scope]').dataset.recurringScope, scope);
      assert.equal(view.container.querySelector('a[aria-current=page]').textContent, 'Yêu cầu cố định');
      assert.equal(view.container.querySelector('form'), null);
    } finally { await view.cleanup(); }
  }
});

test('staff stays on normal bookings while admin sees a recurring navigation link', async () => {
  for (const role of ['STAFF', 'ADMIN']) {
    const view = await bookingsPage(async () => response, { role });
    try {
      assert.ok(view.container.querySelector('table'));
      assert.equal(Boolean(view.container.querySelector('a[href="/admin/bookings?tab=recurring"]')), role === 'ADMIN');
      assert.equal(view.container.querySelector('[data-recurring-scope]'), null);
    } finally { await view.cleanup(); }
  }
});

async function bookingsPage(listAdminBookings, { search = '', state = null, role = 'STAFF' } = {}) {
  const { default: Page } = loadComponent('admin/pages/bookings.jsx', {
    'lucide-react': icons,
    'react-router-dom': {
      useLocation: () => ({ state }),
      useSearchParams: () => [new URLSearchParams(search)],
      Link: ({ to, ...props }) => element('a', { ...props, href: to }),
    },
    '@/services/authz': { hasRole: roles => roles.includes(role) },
    '@/admin/components/bookings/recurring-request-inbox': { RecurringRequestInbox: ({ scope }) => element('section', { 'data-recurring-scope': scope }, 'Yêu cầu đặt sân cố định') },
    '@/services/adminBookingsService': { listAdminBookings },
    '@/services/court-contract.mjs': { venueDate },
    '@/admin/components/bookings/create-customer-booking': { CreateCustomerBooking: () => null },
    '@/components/ui/tooltip': { Tooltip: wrapper, TooltipProvider: wrapper, TooltipTrigger: wrapper, TooltipContent: wrapper },
    '@/components/shared': {
      PageHeader: ({ title, children }) => element('div', null, title, children),
      StatCard: ({ label, value }) => element('div', { 'data-stat': typeof label === 'string' ? label : 'Đã thanh toán' }, value),
    },
    '@/components/ui/button': { Button: props => element('button', props) },
    '@/components/ui/input': { Input: props => element('input', { ...props, onInput: props.onChange }) },
    '@/components/ui/select2': { Select2: props => element('select', props) },
    '@/admin/components/bookings/bookings-table': {
      BookingsTable: ({ initialBookingId }) => element('table', { 'data-booking-id': initialBookingId ?? '' }, element('tbody')),
      formatBookingDate: value => value,
      formatBookingMoney: value => String(value),
    },
  });
  return render(Page);
}

test('dashboard link scopes the date and venue before selecting a booking', async () => {
  const requests = [];
  const view = await bookingsPage(async filters => { requests.push(filters); return response; },
    { search: '?bookingId=32&venueId=7&date=2026-11-23' });
  try {
    assert.equal(requests.length, 1);
    assert.equal(requests[0].dateFrom, '2026-11-23');
    assert.equal(requests[0].dateTo, '2026-11-23');
    assert.equal(requests[0].venueId, '7');
    assert.equal(view.container.querySelector('table').dataset.bookingId, '32');
  } finally { await view.cleanup(); }
});

test('initial load requests the current month with newest bookings first and displays zero only after success', async () => {
  let resolve;
  let request;
  const view = await bookingsPage(params => {
    request = params;
    return new Promise(done => { resolve = done; });
  });
  try {
    assert.equal(request.venueId, '');
    assert.equal(request.newestFirst, true);
    assert.equal(request.dateFrom, venueDate().slice(0, 7) + '-01');
    assert.equal(request.dateTo.slice(0, 7), request.dateFrom.slice(0, 7));
    assert.equal(view.container.querySelector('select').value, '');
    assert.equal(view.container.querySelector('input[name=dateFrom]').value, request.dateFrom);
    assert.equal(view.container.querySelector('input[name=dateTo]').value, request.dateTo);
    assert.ok(view.container.querySelector('form'));
    assert.equal(view.container.querySelectorAll('[data-stat]').length, 0);
    resolve(response);
    await view.flush();
    assert.deepEqual([...view.container.querySelectorAll('[data-stat]')].map(stat => stat.textContent), ['0', '0', '0', '0%']);
    assert.ok(view.container.querySelector('table'));
  } finally { await view.cleanup(); }
});

test('arrival from the schedule loads the created booking play date', async () => {
  const calls = [];
  const view = await bookingsPage(async filters => { calls.push(filters); return response; }, {
    state: { createdBooking: { id: 99, date: '2099-12-31' } },
  });
  try {
    await view.flush();
    assert.equal(calls[0].dateFrom, '2099-12-31');
    assert.equal(calls[0].dateTo, '2099-12-31');
    assert.match(view.container.querySelector('[data-applied-filters]').textContent, /2099-12-31/);
    assert.equal(view.container.querySelector('table').dataset.bookingId, '99');
  } finally { await view.cleanup(); }
});

test('missing route 404 keeps filters and reports API availability instead of venue access', async () => {
  const view = await bookingsPage(async () => { throw failed(404); });
  try {
    await view.flush();
    assert.match(view.container.textContent, /API quản lý đặt sân chưa khả dụng/);
    assert.doesNotMatch(view.container.textContent, /Cơ sở đã chọn không còn trong phạm vi/);
    assert.ok(view.container.querySelector('form'));
    assert.equal(view.container.querySelectorAll('[data-stat]').length, 0);
  } finally { await view.cleanup(); }
});

test('selected venue losing access preserves filters and recovers through all permitted venues', async () => {
  const requests = [];
  const view = await bookingsPage(async params => {
    requests.push(params);
    if (params.venueId) throw failed(404, { code: 'VENUE_OUT_OF_SCOPE', venues: [], allVenues: true });
    return response;
  });
  try {
    await view.flush();
    const select = view.container.querySelector('select');
    select.value = '7';
    await view.event(select, 'change');
    await view.event(view.container.querySelector('form'), 'submit');
    await view.flush();
    assert.match(view.container.querySelector('[role=alert]').textContent, /Cơ sở đã chọn/);
    assert.equal(requests.at(-1).venueId, '7');
    assert.equal(view.container.querySelectorAll('[data-stat]').length, 0);
    const recover = [...view.container.querySelectorAll('button')].find(button => button.textContent === 'Xem tất cả cơ sở được phép');
    await view.event(recover, 'click');
    await view.flush();
    assert.equal(requests.at(-1).venueId, '');
    assert.equal(view.container.querySelector('select').value, '');
    assert.equal(view.container.querySelector('[role=alert]'), null);
    assert.equal(view.container.querySelectorAll('[data-stat]').length, 4);
  } finally { await view.cleanup(); }
});

test('court labels identify their venue and changing the venue clears the selected court', async () => {
  const courts = [
    { id: 1, venueId: 7, name: 'Sân 1', venueName: 'Cơ sở được phép' },
    { id: 2, venueId: 8, name: 'Sân 1', venueName: 'Cơ sở khác' },
  ];
  const requests = [];
  const view = await bookingsPage(async filters => { requests.push(filters); return { ...response, courts }; });
  try {
    const venue = view.container.querySelector('select[name=venueId]');
    const court = view.container.querySelector('select[name=courtId]');
    assert.deepEqual([...court.options].slice(1).map(option => option.text), [
      'Sân 1 · Cơ sở được phép', 'Sân 1 · Cơ sở khác',
    ]);
    court.value = '2';
    await view.event(court, 'change');
    venue.value = '7';
    await view.event(venue, 'change');
    assert.equal(court.value, '');
    assert.deepEqual([...court.options].slice(1).map(option => option.text), ['Sân 1']);
    court.value = '1';
    await view.event(court, 'change');
    await view.event(view.container.querySelector('form'), 'submit');
    assert.equal(requests.at(-1).venueId, '7');
    assert.equal(requests.at(-1).courtId, '1');
  } finally { await view.cleanup(); }
});

test('unauthorized, forbidden and server failures have distinct messages and no zero statistics', async () => {
  for (const [status, message] of [[401, /Phiên đăng nhập đã hết hạn/], [403, /Bạn không có quyền/], [500, /Không tải được danh sách/]]) {
    const view = await bookingsPage(async () => { throw failed(status); });
    try {
      await view.flush();
      assert.match(view.container.querySelector('[role=alert]').textContent, message);
      assert.equal(view.container.querySelectorAll('[data-stat]').length, 0);
      assert.equal(Boolean(view.container.querySelector('a[href="/login"]')), status === 401);
    } finally { await view.cleanup(); }
  }
});

test('editing the date range changes the summary only after applying and refresh preserves the applied range', async () => {
  const requests = [];
  const view = await bookingsPage(async params => {
    requests.push(params);
    return { ...response, from: params.dateFrom, to: params.dateTo };
  });
  const summary = () => view.container.querySelector('[data-applied-filters]').textContent;
  const button = text => [...view.container.querySelectorAll('button')].find(button => button.textContent === text);
  try {
    await view.flush();
    const applied = summary();
    const from = view.container.querySelector('input[name=dateFrom]');
    const to = view.container.querySelector('input[name=dateTo]');
    from.value = '2026-11-29';
    await view.event(from, 'input');
    to.value = '2026-11-29';
    await view.event(to, 'input');
    assert.equal(summary(), applied);
    assert.equal(requests.length, 1);
    await view.event(view.container.querySelector('form'), 'submit');
    await view.flush();
    assert.equal(requests.at(-1).dateFrom, '2026-11-29');
    assert.equal(requests.at(-1).dateTo, '2026-11-29');
    assert.match(summary(), /2026-11-29/);
    to.value = '2026-11-30';
    await view.event(to, 'input');
    await view.event(button(' Làm mới'), 'click');
    await view.flush();
    assert.equal(requests.at(-1).dateTo, '2026-11-29');
    assert.doesNotMatch(summary(), /2026-11-30/);
    await view.event(button('Xóa lọc'), 'click');
    await view.flush();
    assert.equal(from.value, requests[0].dateFrom);
    assert.equal(to.value, requests[0].dateTo);
    assert.equal(requests.at(-1).dateFrom, requests[0].dateFrom);
    assert.equal(requests.at(-1).dateTo, requests[0].dateTo);
  } finally { await view.cleanup(); }
});

test('current month follows Vietnam time and an end date alone selects just that day', async () => {
  const originalNow = Date.now;
  let now = Date.parse('2026-11-30T16:59:59Z');
  Date.now = () => now;
  const requests = [];
  const view = await bookingsPage(async params => {
    requests.push(params);
    return { ...response, from: params.dateFrom, to: params.dateTo };
  });
  try {
    await view.flush();
    assert.equal(requests.at(-1).dateFrom, '2026-11-01');
    now = Date.parse('2026-11-30T17:00:01Z');
    const month = [...view.container.querySelectorAll('button')].find(button => button.textContent.trim() === 'Tháng hiện tại');
    await view.event(month, 'click');
    await view.flush();
    assert.equal(requests.at(-1).dateFrom, '2026-12-01');
    const from = view.container.querySelector('input[name=dateFrom]');
    from.value = '';
    await view.event(from, 'input');
    const to = view.container.querySelector('input[name=dateTo]');
    to.value = '2026-11-29';
    await view.event(to, 'input');
    await view.event(view.container.querySelector('form'), 'submit');
    await view.flush();
    assert.equal(requests.at(-1).dateFrom, '2026-11-29');
    assert.equal(requests.at(-1).dateTo, '2026-11-29');
  } finally {
    await view.cleanup();
    Date.now = originalNow;
  }
});
