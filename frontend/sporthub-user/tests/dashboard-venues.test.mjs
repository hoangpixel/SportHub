import test from 'node:test';
import assert from 'node:assert/strict';
import { loadComponent, render, element, wrapper, icons } from './helpers/render-component.mjs';

const venues = [{ id: 1, name: 'Cơ sở thật', totalCourts: 0, imageUrl: '/real-venue.png', isActive: true },
  { id: 2, name: 'Cơ sở ngừng hoạt động', totalCourts: 99, isActive: false }];

async function dashboard(role, result = venues, bookingItems = null,
  permissions = ['VIEW_VENUES', ...(bookingItems ? ['MANAGE_BOOKINGS', 'VIEW_MATCHES', 'VIEW_TEAMS'] : [])]) {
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
    '@/components/ui/user-avatar': { __esModule: true, default: ({ name }) => element('span', null, name.slice(0, 2)) },
    '@/components/shared/venue-map': { VenueLocationsMap: ({ venues }) => element('div', { 'data-map-count': venues.length }) },
    '@/services/venueService': service,
    '@/services/authz': {
      hasRole: roles => roles.includes(role),
      hasPermission: required => required.some(name => permissions.includes(name)),
    },
    'react-router-dom': { Link: ({ to, children, ...props }) => element('a', { href: to, ...props }, children) },
    'lucide-react': icons,
    '@/services/adminBookingsService': { listAdminBookings: async query => {
      reads.push(query);
      return { items: bookingItems };
    } },
    '@/services/court-contract.mjs': { venueDate: () => '2026-12-05' },
    '@/services/dashboardService': { getDashboardCompetition: async () => {
      reads.push('competition');
      return { matches: [{ id: 5, tournamentId: 12, tournamentName: 'Giải có trận thật', team1Name: 'Đội A', team2Name: 'Đội B',
        actualStartAt: '2026-12-05T11:00:00Z' }], tournaments: [], teams: [{ id: 1, name: 'Đội đã duyệt' }] };
    } },
    '@/services/tournament-workflow': { tournamentStates: {} },
    '@/services/support-chat/staffChatService': { default: { getConversations: async () => ({ content: [], totalElements: 0 }) } },
    '@/services/support-chat/support-realtime': { subscribeSupportRealtime: () => () => {} },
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
      assert.doesNotMatch(view.container.textContent, /Cơ sở ngừng hoạt động|99 sân/);
      const tab = [...view.container.querySelectorAll('button')].find(button => button.textContent === 'Cơ sở');
      if (role === 'STAFF') {
        assert.equal(tab.getAttribute('aria-pressed'), 'true');
        assert.doesNotMatch(view.container.querySelector('nav').textContent, /Đặt sân|Trực tiếp|Thống kê|Giải đấu|Tin nhắn/);
        assert.equal(view.container.querySelector('aside'), null);
      }
      await view.event(tab, 'click');
      assert.equal(view.container.querySelector('[data-map-count]').dataset.mapCount, '1');
      assert.equal(view.container.querySelector('img[alt="Cơ sở thật"]').getAttribute('src'), '/real-venue.png');
      assert.match(view.container.textContent, /0 sân/);
      await view.event(view.container.querySelector('img[alt="Cơ sở thật"]'), 'error');
      const hero = view.container.querySelector('.overview-hero-card');
      assert.equal(hero.querySelector('img'), null);
      assert.match(hero.textContent, /Xem chi tiết/);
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

test('Dashboard links scoped bookings, groups confirmed statuses, and uses competition matches for live', async () => {
  const view = await dashboard('OWNER', venues, [
    { id: 1, date: '2026-12-05', status: 'COMPLETED', bookingCode: 'DONE1', slots: [{ venueId: 1, courtName: 'Sân đã chơi', startsAt: '2026-12-05T09:00:00', endsAt: '2026-12-05T10:00:00' }] },
    { id: 2, status: 'PENDING', usage: 'AVAILABLE', slots: [{ courtName: 'Sân chờ thanh toán' }] },
  ]);
  try {
    assert.ok(view.reads.some(read => read.from === '2026-12-05' && read.to === read.from));
    assert.match(view.container.textContent, /Sân chờ thanh toán/);
    await view.event([...view.container.querySelectorAll('button')].find(button => button.textContent === 'Đã xác nhận'), 'click');
    const row = view.container.querySelector('.overview-booking-row');
    assert.match(row.textContent, /DONE1|09:00–10:00/);
    assert.equal(row.getAttribute('href'), '/admin/bookings?bookingId=1&date=2026-12-05&venueId=1');
    assert.doesNotMatch(view.container.textContent, /Sân chờ thanh toán/);
    const tab = [...view.container.querySelectorAll('button')].find(button => button.textContent === 'Trực tiếp');
    await view.event(tab, 'click');
    assert.match(view.container.textContent, /Đội A – Đội B/);
    assert.equal(view.container.querySelector('.overview-list-link').getAttribute('href'), '/admin/matches?tournamentId=12');
    assert.match(view.container.textContent, /18:00/);
    assert.match(view.container.textContent, /Đội đã duyệt/);
    assert.doesNotMatch(view.container.textContent, /Sân đã chơi|Sân chờ thanh toán/);
  } finally { await view.cleanup(); }
});
