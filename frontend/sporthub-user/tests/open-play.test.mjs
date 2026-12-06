import test from 'node:test';
import assert from 'node:assert/strict';
import { loadComponent, render, element, wrapper, icons } from './helpers/render-component.mjs';

function openPlayPage({ listSessions, getSession, joinSession = async () => {}, leaveSession = async () => {} }) {
  const { default: Page } = loadComponent('user/pages/open-play.jsx', {
    'react-router-dom': {
      Link: ({ to, children, ...props }) => element('a', { href: to, ...props }, children),
      useNavigate: () => () => {},
    },
    'lucide-react': icons,
    '@/components/ui/button': { Button: ({ children, ...props }) => element('button', props, children) },
    '@/components/ui/input': { Input: props => element('input', props) },
    '@/components/ui/card': { Card: wrapper, CardContent: wrapper },
    '@/components/ui/dialog': Object.fromEntries(
      ['Dialog', 'DialogContent', 'DialogDescription', 'DialogHeader', 'DialogTitle'].map(name => [
        name,
        name === 'Dialog'
          ? ({ open, children }) => open ? element('div', null, children) : null
          : wrapper,
      ]),
    ),
    '@/components/shared/AddressFilters': { __esModule: true, default: () => null },
    '@/components/shared/OpenPlayUserCombobox': {
      __esModule: true,
      default: ({ value, onChange }) => element('button', {
        type: 'button',
        'aria-label': 'Chọn tài khoản',
        onClick: () => onChange({ id: 9, username: 'nguoidung' }),
      }, value?.username || 'Tìm username người chơi'),
    },
    '@/components/shared/SearchableSelect': {
      __esModule: true,
      default: ({ ariaLabel, selectedLabel, value }) => element('button', { 'aria-label': ariaLabel }, selectedLabel ?? value),
    },
    '@/services/venueService': {
      apiError: error => error.message,
      formatVND: value => `${value} VND`,
      getAvailability: async () => [],
      getCourts: async () => [],
      getDefaultSportImage: () => '/sport.png',
      getSports: async () => [],
    },
    '@/services/authz': { hasPermission: () => false, getAuthClaims: () => ({ isAuthenticated: true, userId: 2 }) },
    '@/services/pendingBookingRecovery': { rememberPendingBooking: () => {} },
    '@/services/openPlayService': {
      addOpenPlayGuest: async () => {},
      addOpenPlayRegisteredUser: async () => {},
      createOpenPlaySession: async () => {},
      getOpenPlaySession: getSession,
      joinOpenPlaySession: joinSession,
      leaveOpenPlaySession: leaveSession,
      listOpenPlaySessions: listSessions,
    },
    '@/services/open-play': { openPlayDate: () => '2099-01-01', openPlayLevels: ['Mọi trình độ'] },
    '@/services/venue-location': {
      getDistrict: venue => venue.district,
      getWard: () => '',
      sameLocation: (left, right) => left === right,
    },
    '@/services/utils': { cn: (...values) => values.filter(Boolean).join(' ') },
  });
  return render(Page);
}

function session(overrides = {}) {
  const startsAt = new Date(Date.now() + 24 * 60 * 60 * 1000).toISOString().slice(0, 19);
  return {
    id: 21,
    title: 'Buổi cầu lông cuối tuần',
    startsAt,
    endsAt: startsAt.slice(0, 11) + '20:00:00',
    joinDeadline: startsAt.slice(0, 11) + '17:00:00',
    level: 'Mọi trình độ',
    participantCount: 1,
    maxPlayers: 4,
    availableSlots: 3,
    estimatedAmountPerPlayer: 50000,
    registrationStatus: 'OPEN',
    currentUserParticipationStatus: null,
    description: 'Mô tả buổi chơi',
    host: { id: 1, name: 'Chủ kèo' },
    venue: { id: 4, name: 'Sân trung tâm', address: 'Đường A', district: 'Quận 1', city: 'TP HCM' },
    court: { id: 8, name: 'Sân 1' },
    sport: { id: 3, name: 'Cầu lông', iconUrl: null },
    participants: [],
    ...overrides,
  };
}

const pageResult = items => ({ items, page: 1, totalPages: 1 });

test('home Open Play preview shows only API sessions and their actual details', async () => {
  const reads = [];
  const venueService = {
    apiError: error => error.message,
    formatVND: value => value + ' VND',
    getDefaultSportImage: () => '/sport.png',
  };
  const remote = loadComponent('components/shared/venue-api.jsx', {
    '@/components/ui/input': { Input: wrapper }, '@/components/ui/button': { Button: wrapper },
    '@/services/venueService': venueService,
  });
  const { OpenPlayMarquee } = loadComponent('user/components/OpenPlayMarquee.jsx', {
    'react-router-dom': { Link: wrapper },
    'lucide-react': icons,
    '@/components/shared/venue-api': remote,
    '@/components/ui/dialog': { Dialog: wrapper, DialogContent: wrapper, DialogHeader: wrapper, DialogTitle: wrapper },
    '@/services/openPlayService': { listOpenPlaySessions: async query => {
      reads.push(query);
      return pageResult([session()]);
    } },
    '@/services/venueService': venueService,
    './ReviewMarquee': { ReviewMarquee: wrapper },
  });
  const view = await render(OpenPlayMarquee);
  try {
    assert.deepEqual(reads, [{ page: 1, pageSize: 6, onlyAvailable: true }]);
    assert.match(view.container.textContent, /Khám phá kèo Open Play/);
    assert.match(view.container.textContent, /Xem tất cả kèo/);
    const card = view.container.querySelector('button');
    assert.match(card.textContent, /Buổi cầu lông cuối tuần/);
    assert.match(card.textContent, /Còn 3 chỗ/);
    assert.match(card.textContent, /Mọi trình độ/);
    assert.match(card.textContent, /Xem kèo/);
    assert.equal(card.querySelector('img').getAttribute('src'), '/sport.png');
    await view.event(card, 'click');
    assert.match(view.container.textContent, /Mô tả buổi chơi/);
    assert.match(view.container.textContent, /Đã đăng ký 1\/4 người/);
  } finally { await view.cleanup(); }
});

test('Open Play list shows loading, then its empty state', async () => {
  let resolveList;
  const view = await openPlayPage({
    listSessions: () => new Promise(resolve => { resolveList = resolve; }),
    getSession: async () => session(),
  });
  try {
    assert.match(view.container.textContent, /Đang tải các buổi Open Play/);
    resolveList(pageResult([]));
    await view.flush();
    assert.match(view.container.textContent, /Chưa có kèo phù hợp/);
  } finally { await view.cleanup(); }
});

test('Open Play list reports API errors', async () => {
  const view = await openPlayPage({
    listSessions: async () => { throw new Error('Không tải được kèo'); },
    getSession: async () => session(),
  });
  try {
    await view.flush();
    assert.equal(view.container.querySelector('[role="alert"]')?.textContent.includes('Không tải được kèo'), true);
    assert.match(view.container.textContent, /Thử lại/);
  } finally { await view.cleanup(); }
});

test('joined-session tab is requested as an account-specific server filter', async () => {
  const queries = [];
  const view = await openPlayPage({
    listSessions: async query => { queries.push(query); return pageResult([]); },
    getSession: async () => session(),
  });
  try {
    await view.flush();
    const joinedTab = [...view.container.querySelectorAll('button')].find(button => button.textContent.includes('Đã tham gia'));
    await view.event(joinedTab, 'click');
    await view.flush();
    assert.equal(queries[queries.length - 1].joinedOnly, true);
  } finally { await view.cleanup(); }
});

test('Join updates the public session and never renders participant phone data', async () => {
  let joined = false;
  const joinQuantities = [];
  const detail = () => session({
    currentUserParticipationStatus: joined ? 'JOINED' : null,
    participantCount: joined ? 2 : 1,
    availableSlots: joined ? 2 : 3,
    participants: [
      { id: 1, name: 'Chủ kèo', type: 'USER', isHost: true },
      { id: 2, name: 'Khách mời', type: 'GUEST', isHost: false, phone: '0912345678' },
    ],
  });
  const view = await openPlayPage({
    listSessions: async () => pageResult([session()]),
    getSession: async () => detail(),
    joinSession: async (_id, quantity) => { joinQuantities.push(quantity); joined = true; },
    leaveSession: async () => { joined = false; },
  });
  try {
    await view.flush();
    const details = [...view.container.querySelectorAll('button')].find(button => button.textContent.includes('Chi tiết'));
    await view.event(details, 'click');
    await view.flush();
    assert.match(view.container.textContent, /Khách mời/);
    assert.doesNotMatch(view.container.textContent, /0912345678/);

    const join = [...view.container.querySelectorAll('button')].find(button => button.textContent.includes('Tham gia buổi chơi'));
    await view.event(join, 'click');
    await view.flush();
    assert.equal(joined, true);
    assert.deepEqual(joinQuantities, [1]);
    assert.match(view.container.textContent, /Bạn đã tham gia buổi chơi/);
    assert.match(view.container.textContent, /Rời buổi chơi/);
    assert.doesNotMatch(view.container.textContent, /0912345678/);

    const leave = [...view.container.querySelectorAll('button')].find(button => button.textContent.includes('Rời buổi chơi'));
    await view.event(leave, 'click');
    await view.flush();
    assert.equal(joined, false);
    assert.match(view.container.textContent, /Bạn đã rời buổi chơi/);
    assert.match(view.container.textContent, /Tham gia buổi chơi/);
  } finally { await view.cleanup(); }
});

test('leaving a group asks to release all held slots', async () => {
  let leaveCalls = 0;
  let confirmation = '';
  const detail = session({
    host: { id: 2, name: 'Chủ kèo hiện tại' },
    currentUserParticipationStatus: 'JOINED',
    currentUserGroupSize: 2,
    participantCount: 3,
    availableSlots: 1,
  });
  const view = await openPlayPage({
    listSessions: async () => pageResult([session()]),
    getSession: async () => detail,
    leaveSession: async () => { leaveCalls++; },
  });
  try {
    await view.flush();
    const details = [...view.container.querySelectorAll('button')].find(button => button.textContent.includes('Chi tiết'));
    await view.event(details, 'click');
    await view.flush();
    assert.match(view.container.textContent, /chủ kèo và đang giữ chỗ cho 2 người/);

    const leave = [...view.container.querySelectorAll('button')].find(button => button.textContent.includes('Rời buổi chơi'));
    view.window.confirm = message => { confirmation = message; return false; };
    await view.event(leave, 'click');
    await view.flush();
    assert.equal(leaveCalls, 0);
    assert.match(confirmation, /cả nhóm 2 người/);
    assert.match(confirmation, /toàn bộ 2 chỗ/);

    view.window.confirm = message => { confirmation = message; return true; };
    await view.event(leave, 'click');
    await view.flush();
    assert.equal(leaveCalls, 1);
  } finally { await view.cleanup(); }
});

test('join service sends the requested quantity in its API body', async () => {
  const requests = [];
  const service = loadComponent('services/openPlayService.js', {
    '@/config/axiosClient': {
      post: async (...args) => { requests.push(args); return { data: {} }; },
    },
  });
  await service.joinOpenPlaySession(21, 3);
  assert.deepEqual(requests, [['/open-play/21/join', { quantity: 3 }]]);
});

test('Join failures are visible and do not claim a successful registration', async () => {
  const view = await openPlayPage({
    listSessions: async () => pageResult([session()]),
    getSession: async () => session(),
    joinSession: async () => { throw new Error('Buổi chơi đã đủ người'); },
  });
  try {
    await view.flush();
    const details = [...view.container.querySelectorAll('button')].find(button => button.textContent.includes('Chi tiết'));
    await view.event(details, 'click');
    await view.flush();
    const join = [...view.container.querySelectorAll('button')].find(button => button.textContent.includes('Tham gia buổi chơi'));
    await view.event(join, 'click');
    await view.flush();
    assert.match(view.container.querySelector('[role="alert"]').textContent, /Buổi chơi đã đủ người/);
    assert.doesNotMatch(view.container.textContent, /Bạn đã tham gia buổi chơi/);
    assert.match(view.container.textContent, /1\/4 người/);
  } finally { await view.cleanup(); }
});

