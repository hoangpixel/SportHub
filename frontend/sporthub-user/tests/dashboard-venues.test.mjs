import test from 'node:test';
import assert from 'node:assert/strict';
import { loadComponent, render, element, wrapper, icons } from './helpers/render-component.mjs';

const venues = [{ id: 1, name: 'Cơ sở thật', totalCourts: 0, imageUrl: '/real-venue.png', isActive: true },
  { id: 2, name: 'Cơ sở ngừng hoạt động', totalCourts: 99, isActive: false }];

async function dashboard(role, result = venues, bookingItems = null) {
  const reads = [];
  const service = { apiError: error => error.message, timeText: value => value,
    getOwnerVenues: async () => { reads.push('owner'); if (result instanceof Error) throw result; return result; },
    getAssignedVenues: async () => { reads.push('assigned'); if (result instanceof Error) throw result; return result; } };
  const button = { Button: ({ children, ...props }) => element('button', props, children) };
  const remote = loadComponent('components/shared/venue-api.jsx', {
    '@/components/ui/input': { Input: wrapper }, '@/components/ui/button': button, '@/services/venueService': service,
  });
  const { default: Page } = loadComponent('admin/pages/dashboard.jsx', {
    '@/components/shared/venue-api': remote,
    '@/components/shared/venue-map': { VenueLocationsMap: ({ venues }) => element('div', { 'data-map-count': venues.length }) },
    '@/services/venueService': service,
    '@/services/authz': {
      hasRole: roles => roles.includes(role),
      hasPermission: permissions => bookingItems !== null && permissions.includes('MANAGE_BOOKINGS'),
    },
    'react-router-dom': { Link: ({ to, children, ...props }) => element('a', { href: to, ...props }, children) },
    'lucide-react': icons,
    '@/services/adminBookingsService': { listAdminBookings: async query => {
      reads.push(query);
      return { items: bookingItems };
    } },
    '@/services/court-contract.mjs': { venueDate: () => '2026-12-05' },
    '@/services/tournamentService': {},
    '@/services/tournament-workflow': {},
    '@/services/teamService': {},
    '@/services/support-chat/staffChatService': {},
    '@/services/utils': { cn: (...values) => values.filter(Boolean).join(' ') },
    '@/admin/components/dashboard/analytics-view': { AnalyticsView: wrapper },
  });
  return { ...await render(Page), reads };
}

for (const role of ['ADMIN', 'OWNER', 'STAFF']) {
  test(`actual Dashboard ${role} uses scoped API and real count/image/status`, async () => {
    const view = await dashboard(role);
    try {
      assert.deepEqual(view.reads, [role === 'STAFF' ? 'assigned' : 'owner']);
      assert.match(view.container.textContent, /Cơ sở thật/);
      assert.match(view.container.textContent, /0 sân/);
      assert.doesNotMatch(view.container.textContent, /Cơ sở ngừng hoạt động|99 sân/);
      const tab = [...view.container.querySelectorAll('button')].find(button => button.textContent === 'Cơ sở');
      await view.event(tab, 'click');
      assert.equal(view.container.querySelector('[data-map-count]').dataset.mapCount, '1');
      assert.equal(view.container.querySelector('img[alt="Cơ sở thật"]').getAttribute('src'), '/real-venue.png');
    } finally { await view.cleanup(); }
  });
}

for (const result of [[], new Error('Forbidden')]) {
  test(`actual Dashboard renders ${result instanceof Error ? 'API error without public fallback' : 'empty venue state'}`, async () => {
    const view = await dashboard('OWNER', result);
    try {
      assert.deepEqual(view.reads, ['owner']);
      assert.match(view.container.textContent, result instanceof Error ? /Forbidden/ : /Chưa có cơ sở đang hoạt động/);
      assert.doesNotMatch(view.container.textContent, /Cơ sở thật/);
    } finally { await view.cleanup(); }
  });
}

test('Dashboard reads bookings for today and shows only playing bookings on the live tab', async () => {
  const view = await dashboard('OWNER', venues, [
    { id: 1, status: 'CONFIRMED', usage: 'PLAYING', slots: [{ courtName: 'Sân đang chơi', startsAt: '2026-12-05T09:00:00' }] },
    { id: 2, status: 'PENDING', usage: 'AVAILABLE', slots: [{ courtName: 'Sân chờ thanh toán' }] },
  ]);
  try {
    assert.ok(view.reads.some(read => read.from === '2026-12-05' && read.to === read.from));
    assert.match(view.container.textContent, /Sân chờ thanh toán/);
    const tab = [...view.container.querySelectorAll('button')].find(button => button.textContent === 'Đang sử dụng');
    await view.event(tab, 'click');
    assert.match(view.container.textContent, /Sân đang chơi/);
    assert.doesNotMatch(view.container.textContent, /Sân chờ thanh toán/);
  } finally { await view.cleanup(); }
});
