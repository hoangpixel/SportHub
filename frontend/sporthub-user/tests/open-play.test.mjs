import test from 'node:test';
import assert from 'node:assert/strict';
import { act } from 'react';
import { loadComponent, render, element, wrapper, icons } from './helpers/render-component.mjs';
import * as venueMap from '../src/services/venue-map.mjs';

function openPlayPage({ id, listSessions, getSession, joinSession = async () => {}, leaveSession = async () => {}, updateSession, getVenues = async () => [], alert = async () => ({ isConfirmed: true }) }) {
  const levels = loadComponent('services/open-play.js', {});
  const button = { Button: ({ children, ...props }) => element('button', props, children) };
  const input = { Input: props => element('input', props) };
  const dialogComponents = {
    Dialog: ({ open, children }) => open === false ? null : element('div', { role: 'dialog' }, children),
    DialogContent: wrapper,
    DialogDescription: wrapper,
    DialogHeader: wrapper,
    DialogTitle: wrapper,
  };
  const pagination = loadComponent('components/shared/public-list-pagination.jsx', {
    '@/components/ui/button': button,
  });
  const editDialog = loadComponent('user/components/open-play-edit-dialog.jsx', {
    '@/components/ui/button': button,
    '@/components/ui/input': input,
    '@/components/ui/dialog': dialogComponents,
    '@/services/open-play': levels,
    '@/services/openPlayService': { updateOpenPlay: updateSession },
    '@/services/venueService': { apiError: error => error.message },
  });
  const { default: Page } = loadComponent('user/pages/open-play.jsx', {
    'react-router-dom': {
      Link: ({ to, children, ...props }) => element('a', { href: to, ...props }, children),
      useParams: () => ({ id }),
      useLocation: () => ({ hash: '', state: null }),
    },
    'lucide-react': icons,
    sweetalert2: { __esModule: true, default: { fire: alert } },
    '@/components/ui/button': button,
    '@/components/ui/input': input,
    '@/components/ui/card': { Card: wrapper, CardContent: wrapper },
    '@/components/ui/dialog': dialogComponents,
    '@/components/shared/public-list-pagination': pagination,
    '@/components/ui/user-avatar': { __esModule: true, default: ({ name }) => element('span', null, name) },
    '@/components/shared/AddressFilters': { __esModule: true, default: () => null },
    '@/user/components/assistant-panel': { AssistantPanel: () => null },
    '@/user/components/open-play-edit-dialog': editDialog,
    '../components/venue-location-row': loadComponent('user/components/venue-location-row.jsx', { 'lucide-react': icons }),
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
      getVenues,
    },
    '@/services/authz': { hasPermission: () => false, getAuthClaims: () => ({ isAuthenticated: true, userId: 2 }) },
    '@/services/openPlayService': {
      createOpenPlaySession: async () => {},
      getOpenPlaySession: getSession,
      joinOpenPlaySession: joinSession,
      leaveOpenPlaySession: leaveSession,
      listOpenPlaySessions: listSessions,
    },
    '@/services/open-play': levels,
    '@/services/venue-location': {
      getDistrict: venue => venue.district,
      getWard: () => '',
      sameLocation: (left, right) => left === right,
    },
    '@/services/venue-map.mjs': venueMap,
    '@/services/utils': { cn: (...values) => values.filter(Boolean).join(' ') },
  });
  return render(Page);
}

function session(overrides = {}) {
  const playDate = new Date(Date.now() + 48 * 60 * 60 * 1000).toISOString().slice(0, 10);
  const startsAt = playDate + 'T18:00:00';
  return {
    id: 21,
    currentUserCanLeave: false,
    title: 'Buổi cầu lông cuối tuần',
    startsAt,
    endsAt: startsAt.slice(0, 11) + '20:00:00',
    joinDeadline: startsAt.slice(0, 11) + '17:00:00',
    level: 'Mọi trình độ',
    minPlayers: 2,
    participantCount: 1,
    maxPlayers: 4,
    availableSlots: 3,
    estimatedAmountPerPlayer: 50000,
    registrationStatus: 'OPEN',
    bookingStatus: 'CONFIRMED',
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

test('sidebar sorts by distance using venue coordinates and requests the current owner’s sessions', async () => {
  const queries = [];
  let venueReads = 0;
  const view = await openPlayPage({ getVenues: async () => {
    venueReads++;
    return [{ id: 1, latitude: 10.77, longitude: 106.69 }];
  }, listSessions: async query => {
    queries.push(query);
    if (query.page === 2) return { page: 2, totalPages: 2, items: [
      session({ id: 21, venue: { id: 1, name: 'Sân gần' } }),
    ] };
    return { page: 1, totalPages: 2, items: [
      session({ id: 22, venue: { id: 2, name: 'Sân xa', latitude: 10.95, longitude: 106.69 } }),
      session({ id: 23, venue: { id: 3, name: 'Sân chưa có tọa độ' } }),
    ] };
  } });
  try {
    await view.flush();
    Object.defineProperty(view.window.navigator, 'geolocation', { value: {
      getCurrentPosition: success => success({ coords: { latitude: 10.77, longitude: 106.69 } }),
    } });
    const filters = view.container.querySelector('aside');
    assert.ok(filters.querySelector('input[placeholder="Tên kèo, cơ sở, khu vực…"]'));
    const checkbox = text => [...filters.querySelectorAll('label')]
      .find(label => label.textContent.includes(text)).querySelector('input');
    await act(async () => checkbox('Gần bạn').click());
    assert.equal(venueReads, 1);
    const cards = () => [...view.container.querySelectorAll('a[href^="/open-play/"]')];
    assert.deepEqual(cards().map(card => card.getAttribute('href')), ['/open-play/21', '/open-play/22', '/open-play/23']);
    const distanceRow = name => view.container.querySelector(`span[title="${name}"]`).parentElement;
    assert.match(distanceRow('Sân gần').querySelector('strong').textContent, /0\s*km/);
    assert.match(distanceRow('Sân xa').querySelector('strong').textContent, /20[,.]\d+\s*km/);
    assert.match(view.container.textContent, /Chưa có khoảng cách/);
    assert.equal(view.container.querySelector('[aria-label="Sắp xếp kèo"]').value, 'distance');
    await act(async () => checkbox('Gần bạn').click());
    assert.deepEqual(cards().map(card => card.getAttribute('href')), ['/open-play/22', '/open-play/23', '/open-play/21']);
    assert.equal(distanceRow('Sân xa').querySelector('strong'), null);
    await act(async () => checkbox('Kèo của tôi').click());
    await view.flush();
    assert.deepEqual(queries.slice(-2), [
      { page: 1, pageSize: 50, onlyAvailable: true, ownedOnly: true },
      { page: 2, pageSize: 50, onlyAvailable: true, ownedOnly: true },
    ]);
  } finally { await view.cleanup(); }
});

test('home Open Play cards use API sessions and link directly to their detail pages', async () => {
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
    'react-router-dom': { Link: ({ to, children, ...props }) => element('a', { href: to, ...props }, children) },
    'lucide-react': icons,
    '@/components/shared/venue-api': remote,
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
    const card = view.container.querySelector('a[href="/open-play/21"]');
    assert.match(card.textContent, /Buổi cầu lông cuối tuần/);
    assert.match(card.textContent, /Còn 3 chỗ/);
    assert.match(card.textContent, /Mọi trình độ/);
    assert.match(card.textContent, /Xem kèo/);
    assert.equal(card.querySelector('img').getAttribute('src'), '/sport.png');
    assert.equal(view.container.querySelector('[role="dialog"]'), null);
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
  const alerts = [];
  const detail = () => session({
    currentUserParticipationStatus: joined ? 'JOINED' : null,
    currentUserCanLeave: joined,
    participantCount: joined ? 2 : 1,
    availableSlots: joined ? 2 : 3,
    participants: [
      { id: 1, name: 'Chủ kèo', type: 'USER', isHost: true },
      { id: 2, name: 'Khách mời', type: 'GUEST', isHost: false, phone: '0912345678' },
    ],
  });
  const view = await openPlayPage({
    listSessions: async () => pageResult([session()]),
    id: 21,
    getSession: async () => detail(),
    joinSession: async (_id, quantity) => { joinQuantities.push(quantity); joined = true; },
    leaveSession: async () => { joined = false; },
    alert: async options => { alerts.push(options); return { isConfirmed: true }; },
  });
  try {
    await view.flush();
    assert.match(view.container.textContent, /Khách mời/);
    assert.equal(view.container.querySelector('[role="dialog"]'), null);
    assert.equal(view.container.querySelector('a[href="/open-play"]').textContent.trim(), 'Tất cả kèo');
    assert.equal(view.container.querySelector('[aria-label="Số lượng người tham gia"]'), null);
    assert.doesNotMatch(view.container.textContent, /0912345678/);
    assert.doesNotMatch(view.container.textContent, /Chỉnh sửa kèo/);

    const join = [...view.container.querySelectorAll('button')].find(button => button.textContent.trim() === 'Tham gia');
    await view.event(join, 'click');
    await view.event(view.container.querySelector('[role="dialog"] form'), 'submit');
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
    assert.deepEqual(alerts.map(({ icon }) => icon), ['warning', 'success']);
    assert.match(view.container.textContent, /Tham gia/);
  } finally { await view.cleanup(); }
});

test('host edits the session and has no public participant form', async () => {
  const detail = session({
    host: { id: 2, name: 'Chủ kèo hiện tại' },
    currentUserParticipationStatus: 'JOINED', existingGroupSize: 1,
    editOptions: { maxCapacity: 8, feeLocked: true }, feePerPersonVnd: 20000,
  });
  const changes = [];
  const view = await openPlayPage({
    id: 21, getSession: async () => detail,
    updateSession: async (id, request) => {
      changes.push([id, request]);
      return { ...detail, title: 'Kèo đã sửa' };
    },
  });
  try {
    await view.flush();
    assert.doesNotMatch(view.container.textContent, /Thêm người chơi|Rời buổi chơi/);
    const edit = [...view.container.querySelectorAll('button')].find(button => button.textContent.includes('Chỉnh sửa kèo'));
    await view.event(edit, 'click');
    const dialog = view.container.querySelector('[role="dialog"]');
    assert.equal(dialog.querySelector('[name="title"]').value, detail.title);
    assert.equal(dialog.querySelector('[name="feePerPersonVnd"]').disabled, true);
    await view.event(dialog.querySelector('form'), 'submit');
    assert.equal(changes.length, 1);
    assert.equal(changes[0][0], 21);
    assert.equal(changes[0][1].feePerPersonVnd, undefined);
    assert.match(view.container.textContent, /Đã cập nhật kèo/);
    assert.equal(view.container.querySelector('#open-play-detail-title').textContent, 'Kèo đã sửa');
  } finally { await view.cleanup(); }
});

test('leaving a group asks to release all held slots', async () => {
  let leaveCalls = 0;
  let confirmation = '';
  let confirmed = false;
  const detail = session({
    currentUserCanLeave: true,
    currentUserParticipationStatus: 'JOINED',
    currentUserGroupSize: 2,
    participantCount: 3,
    availableSlots: 1,
  });
  const view = await openPlayPage({
    listSessions: async () => pageResult([session()]),
    id: 21,
    getSession: async () => detail,
    leaveSession: async () => { leaveCalls++; },
    alert: async options => {
      if (options.icon === 'warning') confirmation = options.text;
      return { isConfirmed: confirmed };
    },
  });
  try {
    await view.flush();
    assert.match(view.container.textContent, /Bạn đã tham gia \(2 người\)/);

    const leave = [...view.container.querySelectorAll('button')].find(button => button.textContent.includes('Rời buổi chơi'));
    await view.event(leave, 'click');
    await view.flush();
    assert.equal(leaveCalls, 0);
    assert.match(confirmation, /cả nhóm 2 người/);
    assert.match(confirmation, /toàn bộ 2 chỗ/);

    confirmed = true;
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
    id: 21,
    getSession: async () => session(),
    joinSession: async () => { throw new Error('Buổi chơi đã đủ người'); },
  });
  try {
    await view.flush();
    const join = [...view.container.querySelectorAll('button')].find(button => button.textContent.trim() === 'Tham gia');
    await view.event(join, 'click');
    await view.event(view.container.querySelector('[role="dialog"] form'), 'submit');
    await view.flush();
    assert.match(view.container.querySelector('[role="alert"]').textContent, /Buổi chơi đã đủ người/);
    assert.doesNotMatch(view.container.textContent, /Bạn đã tham gia buổi chơi/);
    assert.match(view.container.textContent, /1\/4 người/);
  } finally { await view.cleanup(); }
});


test('list links to the standalone detail route and retains its location filters', async () => {
  const view = await openPlayPage({
    listSessions: async () => pageResult([session()]),
    getSession: () => { throw new Error('The list should not fetch session detail'); },
  });
  try {
    await view.flush();
    assert.equal(view.container.querySelector('a[href="/open-play/21"]').textContent, 'Xem chi tiết');
    assert.match(view.container.querySelector('[aria-label="Danh sách kèo"]').textContent, /Đường A, Quận 1, TP HCM/);
    assert.ok(view.container.querySelector('aside[aria-label="Bộ lọc tìm kèo"]'));
  } finally { await view.cleanup(); }
});
