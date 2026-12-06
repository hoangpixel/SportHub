import test from 'node:test';
import assert from 'node:assert/strict';
import { act } from 'react';
import * as router from 'react-router-dom';
import { loadComponent, render, element, wrapper, icons } from './helpers/render-component.mjs';

test('match operations loads only the selected tournament and preserves the selection when clearing filters', async () => {
  const bracketCalls = [];
  const service = {
    apiError: error => error.message,
    getTournaments: async () => [{ id: 4, name: 'Cúp Cuối Tuần' }, { id: 7, name: 'Giải Mùa Đông' }],
    getTournamentBracket: async id => {
      bracketCalls.push(id);
      return [{ name: 'Chung kết', matches: [{ id: id * 10, team1Name: 'Đội giải ' + id, status: 'CREATED' }] }];
    },
  };
  const button = ({ render: link, nativeButton, variant, size, children, ...props }) =>
    link ?? element('button', props, children);
  const { useRemote, RemoteState } = loadComponent('components/shared/venue-api.jsx', {
    '@/components/ui/input': { Input: props => element('input', props) },
    '@/components/ui/button': { Button: button },
    '@/services/venueService': service,
  });
  const { default: MatchesPage } = loadComponent('admin/pages/matches.jsx', {
    'react-router-dom': router,
    'lucide-react': icons,
    '@/components/ui/button': { Button: button },
    '@/components/ui/dialog': { Dialog: wrapper, DialogContent: wrapper, DialogDescription: wrapper, DialogTitle: wrapper },
    '@/components/shared': { PageHeader: ({ title }) => element('h1', null, title), StatusBadge: wrapper },
    '@/components/shared/venue-api': { useRemote, RemoteState },
    '@/admin/components/tournament-workflow': { TournamentMatchWorkflow: () => null },
    '@/services/venueService': service,
    '@/services/authz': { hasPermission: () => true },
  });

  const view = await render(() => element(router.MemoryRouter, { initialEntries: ['/admin/matches'] }, element(MatchesPage)));
  try {
    const click = async selector => {
      await act(async () => view.container.querySelector(selector).click());
    };
    assert.deepEqual(bracketCalls, []);
    assert.match(view.container.textContent, /Danh sách giải đấu/);
    assert.equal(view.container.querySelector('[aria-label="Bộ lọc trận đấu"]'), null);

    await click('a[href="/admin/matches?tournamentId=4"]');
    assert.deepEqual(bracketCalls, [4]);
    assert.match(view.container.textContent, /Đội giải 4/);
    assert.doesNotMatch(view.container.textContent, /Giải Mùa Đông/);

    const status = view.container.querySelector('select');
    status.value = 'COMPLETED';
    await view.event(status, 'change');
    assert.match(view.container.textContent, /Chưa có trận đấu phù hợp/);
    const reset = [...view.container.querySelectorAll('button')].find(node => node.textContent === 'Xóa bộ lọc');
    await view.event(reset, 'click');
    assert.match(view.container.textContent, /Đội giải 4/);
    assert.deepEqual(bracketCalls, [4]);

    await click('a[href="/admin/matches"]');
    assert.match(view.container.textContent, /Danh sách giải đấu/);
    await click('a[href="/admin/matches?tournamentId=7"]');
    assert.deepEqual(bracketCalls, [4, 7]);
    assert.match(view.container.textContent, /Đội giải 7/);
    assert.doesNotMatch(view.container.textContent, /Đội giải 4/);
  } finally { await view.cleanup(); }
});
