import test from 'node:test';
import assert from 'node:assert/strict';
import { element, loadComponent, render } from './helpers/render-component.mjs';
import { recurringDate, recurringDateTime } from '../src/services/recurring-selection.mjs';

const group = { id: 5, status: 'PENDING' };
const sessions = ['PENDING', 'CONFIRMED', 'COMPLETED', 'CANCELLED'].map((status, index) => ({ id: 20 + index, bookingCode: `BG-5-2099010${index + 1}`, bookingDate: `2099-01-0${index + 1}`, status, totalAmount: 100000 }));

async function setup({ customer = true, permission = true, read = async () => ({ group, sessions }) } = {}) {
  const { GroupSessions } = loadComponent('components/shared/recurring-group-sessions.jsx', {
    'react-router-dom': { Link: ({ to, ...props }) => element('a', { ...props, href: to }) },
    '@/components/ui/button': { Button: ({ asChild, ...props }) => asChild ? props.children : element('button', props) },
    '@/services/recurringBookingService': { recurringApi: { group: read } },
    '@/services/authz': { hasPermission: () => permission },
    '@/services/recurring-selection.mjs': { recurringDate, recurringDateTime },
    '@/user/components/booking-check-in-qr': { BookingCheckInQr: ({ bookingId }) => element('button', { 'data-qr-booking': bookingId }, 'QR check-in') },
  });
  return render(GroupSessions, { groupId: 5, customer });
}

test('customer sees a distinct code for every session and QR only for confirmed bookings', async () => {
  const view = await setup();
  try {
    for (const session of sessions) assert.ok(view.container.textContent.includes(session.bookingCode));
    assert.deepEqual([...view.container.querySelectorAll('[data-qr-booking]')].map(node => node.dataset.qrBooking), ['21']);
    assert.ok(view.container.querySelector('a[href="/payment?bookingGroupId=5"]'));
    assert.equal(view.container.querySelector('a[href^="/admin/"]'), null);
  } finally { await view.cleanup(); }
});

test('management links each session to its own booking without customer QR controls', async () => {
  const view = await setup({ customer: false });
  try {
    assert.equal(view.container.querySelector('[data-qr-booking]'), null);
    assert.equal(view.container.querySelector('a[href^="/payment"]'), null);
    assert.ok(view.container.querySelector('a[href="/admin/bookings?bookingId=21&date=2099-01-02"]'));
  } finally { await view.cleanup(); }
});

test('refresh after payment exposes confirmed session QR and removes group payment action', async () => {
  let paid = false;
  const view = await setup({ read: async () => ({ group: { ...group, status: paid ? 'CONFIRMED' : 'PENDING' }, sessions: paid ? sessions.map(row => ({ ...row, status: 'CONFIRMED' })) : [] }) });
  try {
    assert.equal(view.container.querySelector('[data-qr-booking]'), null);
    paid = true;
    await view.event([...view.container.querySelectorAll('button')].find(node => node.textContent === 'Làm mới các buổi'), 'click');
    assert.equal(view.container.querySelectorAll('[data-qr-booking]').length, 4);
    assert.equal(view.container.querySelector('a[href^="/payment"]'), null);
  } finally { await view.cleanup(); }
});
