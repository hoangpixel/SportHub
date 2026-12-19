import test from 'node:test';
import assert from 'node:assert/strict';
import { act } from 'react';
import { element, icons, loadComponent, render, wrapper } from './helpers/render-component.mjs';
import { venueDate, slotTime } from '../src/services/court-contract.mjs';

function bookingComponents(services) {
  return loadComponent('admin/components/bookings/create-customer-booking.jsx', {
    'lucide-react': icons,
    '@/components/shared/UserCombobox': loadComponent('components/shared/UserCombobox.jsx', {}),
    '@/components/ui/button': { Button: props => element('button', props) },
    '@/components/ui/input': { Input: props => element('input', { ...props, onInput: props.onChange }) },
    '@/components/ui/dialog': {
      Dialog: ({ open, children }) => open ? element('div', { role: 'dialog' }, children) : null,
      DialogContent: wrapper, DialogHeader: wrapper, DialogTitle: wrapper, DialogDescription: wrapper,
    },
    '@/services/adminBookingsService': services,
    '@/services/venueService': services,
    '@/services/court-contract.mjs': { venueDate, slotTime },
    './bookings-table': { formatBookingDate: value => value, formatBookingMoney: value => `${value} ₫` },
  });
}

test('play time stays visible before court selection and availability errors can retry without stale court slots', async () => {
  const requests = [];
  const { CreateCustomerBooking } = bookingComponents({
    customerBookingOptions: async () => ({ customers: [], venues: [{ id: 1, name: 'Cơ sở mẫu', courts: [
      { id: 1, name: 'Sân 1' }, { id: 2, name: 'Sân 2' }, { id: 3, name: 'Sân 3' },
    ] }] }),
    getAvailability: (courtId, date) => new Promise((resolve, reject) => requests.push({ courtId, date, resolve, reject })),
  });
  const view = await render(CreateCustomerBooking, { onOpenBooking: () => {} });
  const button = label => [...view.container.querySelectorAll('button')].find(button => button.textContent.trim() === label);
  const section = () => view.container.querySelector('section[aria-label="Giờ chơi"]');
  async function select(name, value) {
    const field = view.container.querySelector(`[name="${name}"]`);
    field.value = value;
    await view.event(field, field.tagName === 'INPUT' ? 'input' : 'change');
    await view.flush();
  }
  const slot = (id, start, end) => ({ timeSlotId: id, startTime: start, endTime: end, price: 100000, isAvailable: true });
  try {
    await view.event(button('Tạo phiếu cho khách'), 'click');
    await view.flush();
    assert.match(section().textContent, /Chọn cơ sở và sân/);
    assert.equal(button('Tải lại lịch sân').disabled, true);
    await select('createVenueId', '1');
    await select('playDate', '2099-12-31');
    assert.equal(requests.length, 0);
    await select('courtId', '1');
    assert.deepEqual([requests[0].courtId, requests[0].date], [1, '2099-12-31']);
    assert.match(section().textContent, /Đang tải lịch sân/);
    requests[0].reject(new Error('Network unavailable'));
    await view.flush();
    assert.match(section().querySelector('[role="alert"]').textContent, /Không kết nối được máy chủ/);
    assert.doesNotMatch(section().textContent, /Đang tải lịch sân/);
    await view.event(button('Tải lại lịch sân'), 'click');
    requests[1].resolve([slot(10, '08:00:00', '09:00:00'), { ...slot(11, '09:00:00', '10:00:00'), isOccupied: true }]);
    await view.flush();
    assert.match(section().textContent, /08:00–09:00/);
    assert.doesNotMatch(section().textContent, /09:00–10:00/);
    assert.equal(section().querySelectorAll('input[type="checkbox"]').length, 1);
    await select('courtId', '2');
    assert.doesNotMatch(section().textContent, /08:00–09:00/);
    await select('courtId', '3');
    requests[3].resolve([]);
    await view.flush();
    requests[2].resolve([slot(20, '10:00:00', '11:00:00')]);
    await view.flush();
    assert.match(section().textContent, /Không còn giờ trống/);
    assert.doesNotMatch(section().textContent, /10:00–11:00/);
    await select('createVenueId', '');
    assert.match(section().textContent, /Chọn cơ sở và sân/);
    assert.equal(section().querySelectorAll('input[type="checkbox"]').length, 0);
  } finally { await view.cleanup(); }
});

test('shared dialog prefills real slot IDs, quotes for the chosen customer and opens the saved booking', async () => {
  const quotes = [];
  const writes = [];
  const callbacks = [];
  const prefill = { venueId: 7, courtId: 12, date: '2099-12-31', slotIds: [80, 81] };
  const { CustomerBookingDialog } = bookingComponents({
    customerBookingOptions: async () => ({ customers: [{ id: 42, name: 'Khách mẫu', email: 'customer@example.test' }],
      venues: [{ id: 7, name: 'Cơ sở mẫu', courts: [{ id: 12, name: 'Sân mẫu' }] }] }),
    lookupAdminUsers: async (query) => {
      assert.equal(query, 'khach');
      return [{ id: 42, username: 'khach', fullName: 'Khách mẫu', email: 'customer@example.test' }];
    },
    getAvailability: async (courtId, date) => {
      assert.deepEqual([courtId, date], [12, '2099-12-31']);
      return [80, 81].map((id, index) => ({ timeSlotId: id, startTime: `${8 + index}:00:00`.padStart(8, '0'),
        endTime: `${9 + index}:00:00`.padStart(8, '0'), price: 100000, isAvailable: true }));
    },
    quoteCustomerBooking: async request => { quotes.push(request); return { subtotal: 200000, discount: request.voucherCode ? 30000 : 0, totalAmount: request.voucherCode ? 170000 : 200000 }; },
    createCustomerBooking: async request => { writes.push(request); return { id: 99, bookingCode: 'SH99' }; },
  });
  const view = await render(CustomerBookingDialog, { open: true, initialSelection: prefill,
    onOpenChange: value => callbacks.push({ open: value }), onCreated: (receipt, date) => callbacks.push({ created: receipt.id, date }),
    onOpenBooking: (receipt, date) => callbacks.push({ detail: receipt.id, date }) });
  try {
    await view.flush();
    assert.equal(view.container.querySelector('[name="createVenueId"]').value, '7');
    assert.equal(view.container.querySelector('[name="courtId"]').value, '12');
    assert.equal(view.container.querySelector('[name="playDate"]').value, prefill.date);
    assert.deepEqual([...view.container.querySelectorAll('input[type="checkbox"]')].map(input => [input.value, input.checked]), [['80', true], ['81', true]]);
    assert.equal(quotes.length, 0);
    const customer = view.container.querySelector('select[aria-label="Chọn tài khoản khách hàng"]');
    const trigger = customer.parentElement.querySelector('[role="combobox"]');
    await view.event(trigger, 'mousedown', { button: 0, which: 1 });
    const search = view.window.document.querySelector('.select2-search__field');
    search.value = 'khach';
    await view.event(search, 'input');
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve, 275));
    });
    const option = view.window.document.querySelector('.select2-results__option--selectable');
    assert.match(option.textContent, /Khách mẫu/);
    await view.event(option, 'mouseup');
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve, 220));
    });
    await view.flush();
    assert.equal(quotes.at(-1).customerId, 42);
    assert.deepEqual(quotes.at(-1).timeSlotIds, [80, 81]);
    const voucher = view.container.querySelector('[name="voucherCode"]');
    voucher.value = 'GIAM30K';
    await view.event(voucher, 'input');
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve, 220));
    });
    await view.flush();
    assert.equal(quotes.at(-1).voucherCode, 'GIAM30K');
    await view.event(view.container.querySelector('form'), 'submit');
    await view.flush();
    assert.equal(writes.length, 1);
    assert.equal(writes[0].customerId, 42);
    assert.deepEqual(writes[0].timeSlotIds, [80, 81]);
    assert.equal(writes[0].voucherCode, 'GIAM30K');
    assert.equal(writes[0].expectedTotal, 170000);
    assert.deepEqual(callbacks, [{ created: 99, date: prefill.date }]);
    const open = [...view.container.querySelectorAll('button')].find(button => button.textContent.trim() === 'Mở chi tiết phiếu để xác nhận tiền mặt');
    await view.event(open, 'click');
    assert.deepEqual(callbacks.slice(1), [{ open: false }, { detail: 99, date: prefill.date }]);
  } finally { await view.cleanup(); }
});
