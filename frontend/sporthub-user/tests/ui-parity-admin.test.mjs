import test from 'node:test';
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { loadComponent, render, element, icons } from './helpers/render-component.mjs';

const require = createRequire(import.meta.url);
const React = require('react');
const router = require('react-router-dom');
const button = ({ variant, size, ...props }) => element('button', props);
const input = props => element('input', props);
const selectable = ({ label, options, ...props }) => element('select', {
  ...props, 'aria-label': label, onChange: event => props.onChange(event.target.value),
}, options.map(option => element('option', { key: option.value, value: option.value }, option.label)));
const views = loadComponent('admin/components/admin-tournament-matches.jsx', {
  'react-router-dom': router, 'lucide-react': icons,
  '@/components/ui/button': { Button: button }, '@/components/ui/input': { Input: input },
  '@/components/shared/searchable-select': { __esModule: true, default: selectable },
  '@/services/tournament-workflow': { matchStates: { SCHEDULED: 'Chưa bắt đầu', COMPLETED: 'Đã hoàn tất' } },
});
const WithRouter = ({ children, entry = '/admin/matches' }) => element(router.MemoryRouter, { initialEntries: [entry] }, children);

test('matches catalog uses the URL and browser history to scope detail', async () => {
  let reads = 0;
  const { default: Matches } = loadComponent('admin/pages/matches.jsx', {
    'react-router-dom': router, 'lucide-react': icons, '@/components/ui/input': { Input: input },
    '@/components/shared/venue-api': {
      RemoteState: () => null,
      useRemote: load => {
        const [data, setData] = React.useState(null);
        React.useEffect(() => { void load().then(setData); }, [load]);
        return { data };
      },
    },
    '@/services/tournamentService': { tournamentService: { list: async () => {
      reads++;
      return [{ id: 7, name: 'Giải Đà Nẵng', sportName: 'Tennis' }, { id: 8, name: 'Giải khác' }];
    } } },
    '@/services/tournament-workflow': { tournamentStates: {} },
    '@/admin/components/admin-tournament-matches': views,
    './tournament-detail': { __esModule: true, default: ({ matchesTournamentId }) => element('p', null, 'Giải được chọn: ' + matchesTournamentId) },
  });
  function Page() {
    const navigate = router.useNavigate();
    return element(React.Fragment, null, element(Matches), element('button', { onClick: () => navigate(-1) }, 'Back'), element('button', { onClick: () => navigate(1) }, 'Forward'));
  }
  const view = await render(() => element(WithRouter, null, element(Page)));
  try {
    assert.equal(reads, 1);
    assert.match(view.container.textContent, /Giải Đà Nẵng/);
    assert.doesNotMatch(view.container.textContent, /Giải được chọn/);
    await React.act(async () => view.container.querySelector('a[href$="?tournamentId=7"]').click());
    assert.match(view.container.textContent, /Giải được chọn: 7/);
    assert.equal(reads, 1);
    await view.event(view.container.querySelector('button'), 'click');
    assert.match(view.container.textContent, /Giải khác/);
    await view.event(view.container.querySelectorAll('button')[1], 'click');
    assert.match(view.container.textContent, /Giải được chọn: 7/);
    assert.equal(views.searchText('Đà Nẵng'), 'da nang');
  } finally { await view.cleanup(); }
});

test('match cards preserve the selected match and standings preserve server position and points', async () => {
  const tournament = { id: 2, name: 'Giải Tennis', sportName: 'Tennis' };
  const matches = [
    { id: 4, tournamentId: 2, team1Name: 'Đội Thanh', team2Name: 'Đội An', status: 'SCHEDULED' },
    { id: 8, tournamentId: 2, team1Name: 'Đội Chi', team2Name: 'Đội Bình', status: 'COMPLETED', team1Score: 2, team2Score: 1 },
  ];
  const rows = [{ teamId: 2, group: 'Group A', rank: 1, teamName: 'Đội Chi', points: 4 },
    { teamId: 1, group: 'Group B', rank: 1, teamName: 'Đội Bình', points: 3 }];
  const opened = [];
  const view = await render(() => element(WithRouter, null,
    element(views.AdminTournamentMatches, { tournament, matches, onOperate: match => opened.push(match) }),
    element(views.GroupStandings, { rows })));
  try {
    assert.match(view.container.textContent, /Chưa xếp lịch/);
    assert.match(view.container.textContent, /2 : 1/);
    await view.event(view.container.querySelectorAll('article button')[1], 'click');
    assert.deepEqual(opened, [matches[1]]);
    assert.equal(view.container.querySelectorAll('table').length, 2);
    assert.match(view.container.querySelectorAll('table')[0].tBodies[0].rows[0].textContent, /Đội Chi.*4/);
  } finally { await view.cleanup(); }
});

test('player profile distinguishes the approved snapshot and retains initials if an avatar fails', async () => {
  const { TournamentPlayerCard } = loadComponent('components/tournaments/TournamentPlayerProfile.jsx', {
    '@base-ui/react/popover': {},
    '@/components/ui/user-avatar': loadComponent('components/ui/user-avatar.jsx', {}),
    '@/components/shared/rank-emblem': { RankBadge: ({ tier, elo }) => element('p', null, tier + ' · ' + elo + ' Elo') },
  });
  const player = {
    name: 'Nguyễn Minh An', username: 'minhan', email: 'minhan@example.invalid',
    avatarUrl: 'https://example.invalid/avatar.png', currentRankTier: 'GOLD', currentElo: 1200,
  };
  const snapshot = { rankTierSnapshot: 'SILVER', ratingPointsSnapshot: 830 };
  const view = await render(TournamentPlayerCard, { player, snapshot, sport: 'Badminton', profile: true });
  try {
    assert.match(view.container.textContent, /Rank khi duyệt · Badminton/);
    assert.match(view.container.textContent, /SILVER · 830 Elo/);
    assert.doesNotMatch(view.container.textContent, /1200 Elo/);
    assert.match(view.container.textContent, /minhan@example\.invalid/);
    assert.equal(view.container.querySelector('img').getAttribute('src'), player.avatarUrl);
    await view.event(view.container.querySelector('img'), 'error');
    assert.match(view.container.querySelector('[role=img]').textContent, /MA/);
  } finally { await view.cleanup(); }
});

test('admin rank opens the authorized read-only profile and queries the selected sport and tier', async () => {
  const calls = [];
  const row = {
    id: 7, username: 'nguyenan', fullName: 'Nguyễn An', email: 'an@example.invalid',
    sportName: 'Tennis', ratingPoints: 910, rankTier: 'GOLD', rankedMatches: 3, wins: 2, draws: 1, losses: 0,
  };
  const { default: Ranks } = loadComponent('admin/pages/ranks.jsx', {
    '@/config/axiosClient': { __esModule: true, default: { get: async (path, options) => {
      calls.push([path, options.params]);
      return { data: { items: [row], totalItems: 1, pageSize: 25 } };
    } } },
    '@/services/sportService': { getPublicSports: async () => ({ data: [{ id: 2, name: 'Tennis' }, { id: 3, name: 'Badminton' }] }) },
    '@/services/rank-appearance': { rankAppearance: { GOLD: { label: 'Vàng' } } },
    '@/components/ui/button': { Button: button }, '@/components/ui/input': { Input: input },
    '@/components/ui/dialog': {
      Dialog: ({ open, children }) => open ? children : null,
      DialogContent: ({ children }) => element('div', { role: 'dialog' }, children),
      DialogDescription: ({ children }) => element('p', null, children),
      DialogTitle: ({ children }) => element('h2', null, children),
    },
    '@/components/shared/venue-api': {
      RemoteState: () => null,
      useRemote: (load, dependencies = []) => {
        const [data, setData] = React.useState(null);
        React.useEffect(() => { let active = true; void load().then(result => { if (active) setData(result); }); return () => { active = false; }; }, dependencies);
        return { data };
      },
    },
    '@/components/shared/avatar-preview': { __esModule: true, default: () => null },
    '@/components/ui/user-avatar': loadComponent('components/ui/user-avatar.jsx', {}),
    '@/components/shared/searchable-select': { __esModule: true, default: selectable },
    '@/components/shared/private-text-preview': { __esModule: true, default: ({ value }) => element('span', null, value) },
    '@/components/shared/rank-emblem': { RankBadge: ({ tier, elo }) => element('span', null, [tier, elo].filter(Boolean).join(' · ')) },
  });
  const view = await render(Ranks);
  try {
    assert.equal(calls[0][0], '/user-sport-ranks/admin');
    assert.equal(calls[0][1].sportId, 2);
    const tier = view.container.querySelector('select[aria-label="Bậc Rank"]');
    tier.value = 'GOLD';
    await view.event(tier, 'change');
    assert.equal(calls.at(-1)[1].tier, 'GOLD');
    await view.event([...view.container.querySelectorAll('button')].find(button => button.textContent === 'Xem chi tiết'), 'click');
    const dialog = view.container.querySelector('[role=dialog]');
    assert.match(dialog.textContent, /Tennis.*Nguyễn An.*an@example\.invalid.*GOLD · 910/);
    assert.match(dialog.textContent, /Trận xếp hạng3/);
  } finally { await view.cleanup(); }
});

test('rank backfill confirmation calls the existing API once with only the selected sport', async () => {
  const writes = [];
  const { default: Backfill } = loadComponent('admin/components/sport-rank-catch-up-dialog.jsx', {
    '@/config/axiosClient': { __esModule: true, default: { post: async (...args) => {
      writes.push(args);
      return { data: { created: 5, alreadyPresent: 3, deferredSportIds: [] } };
    } } },
    '@/components/ui/button': { Button: button },
    '@/components/ui/dialog': {
      Dialog: ({ children }) => children,
      DialogContent: ({ children }) => element('div', { role: 'dialog' }, children),
      DialogDescription: ({ children }) => element('p', null, children),
      DialogTitle: ({ children }) => element('h2', null, children),
    },
  });
  const view = await render(Backfill, { sport: { id: 7, name: 'Tennis' }, onClose: () => {} });
  try {
    assert.equal(writes.length, 0);
    const confirm = view.container.querySelectorAll('button')[1];
    await React.act(async () => { confirm.click(); confirm.click(); });
    assert.deepEqual(writes, [['/admin/user-sport-ranks/initialize-missing', null, { params: { sportId: 7 }, timeout: 60000 }]]);
    assert.match(view.container.querySelector('[role=status]').textContent, /Đã bổ sung 5 Rank.*Đã có Rank: 3/);
  } finally { await view.cleanup(); }
});
