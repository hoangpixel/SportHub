import test, { before, after, beforeEach } from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import { resolve } from 'node:path';
import { createServer } from 'vite';

const root = process.env.SPORTHUB_TOURNAMENT_SOURCE_ROOT || fileURLToPath(new URL('..', import.meta.url));
let server, service, client, calls;
before(async () => {
  server = await createServer({ root, server: { middlewareMode: true, hmr: false }, appType: 'custom' });
  ({ tournamentService: service } = await server.ssrLoadModule('/src/services/tournamentService.js'));
  ({ default: client } = await server.ssrLoadModule('/src/config/axiosClient.js'));
});
after(async () => { await server?.close(); });
beforeEach(() => {
  calls = [];
  globalThis.localStorage = { getItem: () => 'fixture-token' };
  client.defaults.adapter = async config => {
    calls.push(config);
    return { status: 200, statusText: 'OK', data: [], headers: {}, config };
  };
});
test('Tournament routes and DTOs distinguish teamId from registration id', async () => {
  await service.list(); await service.details(41); await service.eligibleTeams(41); await service.registrations(41);
  await service.register(41, '73'); await service.review(41, 901, 'APPROVED'); await service.approvedTeams(41);
  assert.deepEqual(calls.map(call => [call.method, call.url]), [
    ['get', '/tournaments'], ['get', '/tournaments/41'], ['get', '/tournaments/41/eligible-teams'],
    ['get', '/tournaments/41/registrations'], ['post', '/tournaments/41/registrations'],
    ['patch', '/tournaments/41/registrations/901'], ['get', '/tournaments/41/approved-teams'],
  ]);
  assert.deepEqual(JSON.parse(calls[4].data), { teamId: 73 });
  assert.deepEqual(JSON.parse(calls[5].data), { status: 'APPROVED' });
  assert.equal(calls[4].headers.Authorization, 'Bearer fixture-token');
});
test('Tournament create/update preserve the configuration DTO', async () => {
  const configuration = { name: 'Contract Cup', sportId: 3, venueId: null, maxTeams: 2, entryFee: 0, registrationStart: '2026-11-19', registrationEnd: '2026-11-20', startDate: '2026-11-21', endDate: '2026-11-22', status: 'UPCOMING' };
  await service.create(configuration); await service.update(41, configuration);
  assert.deepEqual(calls.map(call => [call.method, call.url, JSON.parse(call.data)]), [
    ['post', '/tournaments', configuration], ['put', '/tournaments/41', configuration],
  ]);
});
for (const failingRequest of ['details', 'bracket']) {
  test('detail load handles ' + failingRequest + ' failure and recovers on retry', async () => {
    const source = await readFile(resolve(root, 'src/admin/pages/tournament-detail.jsx'), 'utf8');
    const start = source.indexOf('const loadData = async () => {');
    assert.notEqual(start, -1, 'Expected the actual React loadData handler');
    const handler = source.slice(source.indexOf('async () => {', start), source.indexOf('    };', start) + 5);
    const state = {};
    let fail = true;
    const response = kind => fail && kind === failingRequest ? Promise.reject(new Error('Tournament API unavailable')) : Promise.resolve(kind === 'details' ? { id: 41 } : []);
    const load = new Function('tournamentId', 'getTournament', 'getTournamentBracket', 'getCourts', 'apiError', 'setTournament', 'setLoadError', 'setBracketRounds', 'setCourts', 'setLoading', 'return ' + handler)(
      41, () => response('details'), () => response('bracket'), () => Promise.resolve([]), error => error.message,
      value => { state.tournament = value; }, value => { state.error = value; }, () => {}, () => {}, value => { state.loading = value; },
    );
    await assert.doesNotReject(load);
    assert.equal(state.error, 'Tournament API unavailable');
    assert.equal(state.tournament, null);
    assert.equal(state.loading, false);
    fail = false;
    await load();
    assert.equal(state.error, '');
    assert.equal(state.tournament.id, 41);
    assert.equal(state.loading, false);
  });
}
