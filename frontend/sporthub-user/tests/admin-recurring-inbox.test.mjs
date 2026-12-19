import test from 'node:test';
import assert from 'node:assert/strict';
import { element, loadComponent, render, wrapper } from './helpers/render-component.mjs';
import { recurringDate, recurringDateTime, recurringWeekdays } from '../src/services/recurring-selection.mjs';

const item = { id: 8, courtName: 'Sân A', venueName: 'Cơ sở A', customer: 'Khách A', status: 'REQUESTED', sessionCount: 4, expiresAt: '2099-01-02T00:00:00Z' };
const selection = { courtId: 1, startDate: '2099-01-01', months: 1, weekdays: [2], timeSlotIds: [77] };
const detail = { ...item, courtId: 1, offerVersion: 0, contact: '0901234567', requestedSelection: selection, suggestedDiscount: 5, requestedQuote: { totalAmount: 400, sessions: [{ date: '2099-01-01', timeSlotIds: [77], total: 100 }] } };

async function inbox(scope, overrides = {}) {
  const calls = [];
  const api = {
    admin: async (...args) => { calls.push(['admin', ...args]); return { items: [item], total: 11, take: 10 }; },
    owner: async (...args) => { calls.push(['owner', ...args]); return { items: [item], total: 11, take: 10 }; },
    request: async () => detail,
    ...overrides,
  };
  const { RecurringRequestInbox } = loadComponent('admin/components/bookings/recurring-request-inbox.jsx', {
    '@/components/ui/button': { Button: props => element('button', props) },
    '@/components/ui/input': { Input: props => element('input', { ...props, onInput: props.onChange }) },
    '@/components/ui/card': { Card: wrapper, CardHeader: wrapper, CardTitle: wrapper, CardContent: wrapper },
    '@/services/recurringBookingService': { recurringApi: api },
    '@/services/venueService': { getCourt: async () => ({}) },
    '@/services/recurring-selection.mjs': { recurringDate, recurringDateTime, recurringWeekdays, recurringSlots: () => [{ id: 77, startTime: '18:00', endTime: '19:00' }] },
    './recurring-offer-editor': { RecurringOfferEditor: ({ onClose }) => element('section', { 'aria-label': 'Điều chỉnh lịch cố định' }, element('button', { onClick: onClose }, 'Đóng chỉnh lịch')) },
    '@/components/shared/recurring-group-sessions': { GroupSessions: () => null },
  });
  return { ...await render(RecurringRequestInbox, { scope }), calls };
}
const button = (view, text) => [...view.container.querySelectorAll('button')].find(node => node.textContent === text);

test('admin reads all requests with status, pagination and approval controls without schedule editing', async () => {
  const view = await inbox('admin');
  try {
    assert.deepEqual(view.calls[0], ['admin', 0, 10, 'REQUESTED']);
    await view.event(view.container.querySelector('button.w-full'), 'click');
    await view.flush();
    assert.match(view.container.textContent, /Khách A/);
    assert.match(view.container.querySelector('ul').textContent, /18:00 – 19:00/);
    assert.equal(view.container.querySelectorAll('input').length, 1);
    assert.ok(button(view, 'Đồng ý'));
    assert.equal(button(view, 'Gửi đề nghị'), undefined);
    assert.ok(button(view, 'Từ chối'));
    await view.event(button(view, 'Sau'), 'click');
    assert.deepEqual(view.calls.at(-1), ['admin', 10, 10, 'REQUESTED']);
    const select = view.container.querySelector('select');
    select.value = '';
    await view.event(select, 'change');
    assert.deepEqual(view.calls.at(-1), ['admin', 0, 10, undefined]);
    const count = view.calls.length;
    await view.event(button(view, 'Làm mới yêu cầu'), 'click');
    assert.equal(view.calls.length, count + 1);
  } finally { await view.cleanup(); }
});

test('owner keeps its scoped inbox and approves the original schedule', async () => {
  const view = await inbox('owner');
  try {
    assert.deepEqual(view.calls[0], ['owner', 0, 10, 'REQUESTED']);
    await view.event(view.container.querySelector('button.w-full'), 'click');
    assert.ok(button(view, 'Đồng ý'));
    assert.ok(button(view, 'Từ chối'));
    await view.event(button(view, 'Điều chỉnh lịch'), 'click');
    assert.ok(view.container.querySelector('[aria-label="Điều chỉnh lịch cố định"]'));
    assert.equal(view.container.querySelector('select').disabled, true);
    assert.equal(button(view, 'Đồng ý'), undefined);
    await view.event(button(view, 'Đóng chỉnh lịch'), 'click');
    assert.equal(button(view, 'Đồng ý').disabled, false);
  } finally { await view.cleanup(); }
});

test('approval uses the management decision API and prevents duplicate requests', async () => {
  let finish, calls = 0;
  const view = await inbox('admin', { approve: (id, version) => {
    assert.equal(id, 8); assert.equal(version, 0);
    calls++;
    return new Promise(resolve => { finish = resolve; });
  } });
  try {
    await view.event(view.container.querySelector('button.w-full'), 'click');
    const approve = button(view, 'Đồng ý');
    await view.event(approve, 'click');
    await view.event(approve, 'click');
    assert.equal(calls, 1);
    finish({ ...detail, status: 'ACCEPTED', bookingGroupId: 4 });
    await view.flush();
    assert.match(view.container.querySelector('[role=status]').textContent, /Đã đồng ý yêu cầu/);
    assert.equal(button(view, 'Đồng ý'), undefined);
  } finally { await view.cleanup(); }
});

test('rejection requires a reason and a failed decision preserves the current request', async () => {
  const calls = [];
  const view = await inbox('owner', { managerReject: async (...args) => {
    calls.push(args); throw { response: { data: { message: 'Yêu cầu đã thay đổi.' } } };
  } });
  try {
    await view.event(view.container.querySelector('button.w-full'), 'click');
    await view.event(button(view, 'Từ chối'), 'click');
    assert.equal(calls.length, 0);
    assert.match(view.container.querySelector('[role=alert]').textContent, /Nhập lý do/);
    const input = view.container.querySelector('input');
    input.value = '  Không còn giờ trống  ';
    await view.event(input, 'input');
    await view.event(button(view, 'Từ chối'), 'click');
    assert.deepEqual(calls[0], [8, 0, 'Không còn giờ trống']);
    assert.match(view.container.querySelector('[role=alert]').textContent, /Yêu cầu đã thay đổi/);
    assert.equal(input.value, '  Không còn giờ trống  ');
    assert.ok(button(view, 'Đồng ý'));
  } finally { await view.cleanup(); }
});

test('legacy offers cannot be approved on behalf of a customer', async () => {
  const view = await inbox('admin', { request: async () => ({ ...detail, status: 'OFFERED', offeredQuote: detail.requestedQuote, offeredSelection: selection }) });
  try {
    await view.event(view.container.querySelector('button.w-full'), 'click');
    assert.equal(button(view, 'Đồng ý'), undefined);
    assert.match(view.container.textContent, /Đang chờ khách xác nhận/);
  } finally { await view.cleanup(); }
});

test('failed list can be retried without showing a false empty state', async () => {
  let reads = 0;
  const view = await inbox('admin', { admin: async () => {
    if (++reads === 1) throw new Error('offline');
    return { items: [], total: 0, take: 10 };
  } });
  try {
    assert.match(view.container.querySelector('[role=alert]').textContent, /Không tải được/);
    assert.doesNotMatch(view.container.textContent, /Không có yêu cầu phù hợp/);
    await view.event(button(view, 'Làm mới yêu cầu'), 'click');
    assert.equal(view.container.querySelector('[role=alert]'), null);
    assert.match(view.container.textContent, /Không có yêu cầu phù hợp/);
  } finally { await view.cleanup(); }
});
