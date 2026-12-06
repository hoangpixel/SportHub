import test from 'node:test';
import assert from 'node:assert/strict';
import { element, icons, loadComponent, render } from './helpers/render-component.mjs';
import * as selectionHelpers from '../src/services/recurring-selection.mjs';
import { venueDate } from '../src/services/court-contract.mjs';

const selection = { courtId: 1, startDate: '2030-01-07', months: 1, weekdays: [1], timeSlotIds: [77] };
const request = { id: 8, courtId: 1, offerVersion: 2, requestedSelection: selection, requestedQuote: { discountPercent: 5 } };
const court = { prices: [77, 78].map((id, index) => ({ timeSlotId: id, startTime: `${18 + index}:00:00`, endTime: `${19 + index}:00:00`, price: 100000 })), schedules: [{ dayOfWeek: 1, isClosed: false, openTime: '06:00:00', closeTime: '22:00:00' }] };
const quote = { revision: 'checked-revision', subtotal: 400000, discountPercent: 5, discountAmount: 20000, totalAmount: 380000,
  minSessions: 2, meetsMinimum: true, canConfirm: true, sessions: [7, 14, 21, 28].map(day => ({ date: `2030-01-${String(day).padStart(2, '0')}`, timeSlotIds: [77], total: 95000 })) };
const button = (view, name) => [...view.container.querySelectorAll('button')].find(node => node.textContent.trim() === name);

async function setup({ preview = async () => quote, send = async () => ({ ...request, status: 'OFFERED' }) } = {}) {
  const reads = [], writes = [], saved = [];
  const ui = {
    'lucide-react': icons,
    '@/components/ui/button': { Button: ({ variant, size, ...props }) => element('button', props) },
    '@/components/ui/input': { Input: ({ onChange, ...props }) => element('input', { ...props, onInput: onChange }) },
    '@/components/ui/textarea': { Textarea: ({ onChange, ...props }) => element('textarea', { ...props, onInput: onChange }) },
    '@/services/court-contract.mjs': { venueDate },
    '@/services/recurring-selection.mjs': selectionHelpers,
  };
  const shared = loadComponent('components/shared/recurring-selection.jsx', ui);
  const { RecurringOfferEditor } = loadComponent('admin/components/bookings/recurring-offer-editor.jsx', { ...ui,
    '@/components/shared/recurring-selection': shared,
    '@/services/venueService': { getCourt: async () => court },
    '@/services/recurringBookingService': { recurringApi: {
      offerQuote: async (id, body) => { reads.push([id, structuredClone(body)]); return preview(body); },
      managerOffer: async (id, body) => { writes.push([id, structuredClone(body)]); return send(body); },
    } },
  });
  return { ...await render(RecurringOfferEditor, { request, onClose: () => {}, onSaved: value => saved.push(value) }), reads, writes, saved };
}

test('manager previews before sending and changing discount invalidates the checked quote', async () => {
  const view = await setup();
  try {
    assert.equal(view.container.querySelector('#recurring-months').disabled, true);
    assert.equal(button(view, 'Gửi lịch điều chỉnh cho khách').disabled, true);
    await view.event(button(view, 'Xem lại lịch và giá'), 'click');
    assert.equal(view.reads[0][1].version, 2);
    assert.equal(button(view, 'Gửi lịch điều chỉnh cho khách').disabled, false);
    const discount = view.container.querySelector('#recurring-offer-discount');
    discount.value = '10'; await view.event(discount, 'input');
    assert.equal(button(view, 'Gửi lịch điều chỉnh cho khách').disabled, true);
    await view.event(button(view, 'Xem lại lịch và giá'), 'click');
    await view.event(button(view, 'Gửi lịch điều chỉnh cho khách'), 'click');
    assert.equal(view.writes[0][1].discountPercent, 10);
    assert.equal(view.writes[0][1].revision, 'checked-revision');
    assert.equal(Object.hasOwn(view.writes[0][1], 'expiresAt'), false);
    assert.equal(view.saved.length, 1);
  } finally { await view.cleanup(); }
});

test('manager excludes and restores an individual session with a fresh price check', async () => {
  const view = await setup();
  try {
    await view.event(button(view, 'Xem lại lịch và giá'), 'click');
    await view.event(button(view, 'Bỏ buổi'), 'click');
    assert.equal(button(view, 'Gửi lịch điều chỉnh cho khách').disabled, true);
    await view.event(button(view, 'Xem lại lịch và giá'), 'click');
    assert.deepEqual(view.reads.at(-1)[1].selection.excludedDates, ['2030-01-07']);
    await view.event(button(view, 'Khôi phục buổi'), 'click');
    await view.event(button(view, 'Xem lại lịch và giá'), 'click');
    assert.deepEqual(view.reads.at(-1)[1].selection.excludedDates, []);
  } finally { await view.cleanup(); }
});

test('unknown send result blocks a blind retry', async () => {
  const view = await setup({ send: async () => { throw new Error('lost response'); } });
  try {
    await view.event(button(view, 'Xem lại lịch và giá'), 'click');
    await view.event(button(view, 'Gửi lịch điều chỉnh cho khách'), 'click');
    assert.match(view.container.querySelector('[role=alert]').textContent, /làm mới yêu cầu/);
    assert.equal(button(view, 'Gửi lịch điều chỉnh cho khách').disabled, true);
  } finally { await view.cleanup(); }
});
