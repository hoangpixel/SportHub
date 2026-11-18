import assert from 'node:assert/strict';

const base = process.env.SPORTHUB_TOURNAMENT_API_URL;
if (!base) throw new Error('Use tests/Run-TournamentValidation.ps1; never target the application database.');
let assertions = 0;
async function request(path, { token, method = 'GET', body, status = 200 } = {}) {
  const response = await fetch(base + path, { method, headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: 'Bearer ' + token } : {}) }, body: body === undefined ? undefined : JSON.stringify(body) });
  const text = await response.text();
  assert.equal(response.status, status, method + ' ' + path + ': ' + text);
  assertions++;
  return text ? JSON.parse(text) : null;
}
async function login(username) {
  return (await request('/auth/login', { method: 'POST', body: { usernameOrEmail: username, password: 'Tournament_Test_2026!' } })).accessToken;
}
const manager = await login('tournament_manager');
const captain = await login('tournament_captain');
const outsider = await login('tournament_outsider');
const sports = await request('/sports');
const sport = sports.find(item => item.name === 'Tournament Football');
assert.ok(sport);
const date = offset => new Date(Date.now() + 7 * 3600000 + offset * 86400000).toISOString().slice(0, 10);
const configuration = { name: 'HTTP Registration Cup', sportId: sport.id, venueId: null, registrationStart: date(-1), registrationEnd: date(1), startDate: date(2), endDate: date(3), maxTeams: 2, entryFee: 100000, status: 'UPCOMING', matchDurationMinutes: null };
await request('/tournaments', { token: captain, method: 'POST', body: configuration, status: 403 });
const tournament = await request('/tournaments', { token: manager, method: 'POST', body: configuration, status: 201 });
configuration.name = 'HTTP Registration Cup Updated';
const updated = await request('/tournaments/' + tournament.id, { token: manager, method: 'PUT', body: configuration });
assert.equal(updated.name, configuration.name);
assert.equal(updated.entryFee, 100000);
await request('/tournaments/' + tournament.id, { token: outsider, method: 'PUT', body: configuration, status: 403 });
const teams = await request('/tournaments/' + tournament.id + '/eligible-teams', { token: captain });
assert.ok(teams.length >= 3);
assert.ok(teams.every(team => team.sportId === sport.id));
await request('/tournaments/' + tournament.id + '/registrations', { status: 401 });
await request('/tournaments/' + tournament.id + '/registrations', { token: outsider, method: 'POST', body: { teamId: teams[0].id }, status: 403 });
const allTeams = await request('/teams/my?size=100', { token: captain });
const wrongSport = allTeams.items.find(team => team.sportId !== sport.id);
await request('/tournaments/' + tournament.id + '/registrations', { token: captain, method: 'POST', body: { teamId: wrongSport.id }, status: 400 });
const registrations = [];
for (const team of teams.slice(0, 3)) registrations.push(await request('/tournaments/' + tournament.id + '/registrations', { token: captain, method: 'POST', body: { teamId: team.id }, status: 201 }));
assert.ok(registrations.every(item => item.registrationStatus === 'PENDING'));
await request('/tournaments/' + tournament.id + '/registrations', { token: captain, method: 'POST', body: { teamId: teams[0].id }, status: 409 });
const review = (registration, status = 200, decision = 'APPROVED') => request('/tournaments/' + tournament.id + '/registrations/' + registration.id, { token: manager, method: 'PATCH', body: { status: decision }, status });
await request('/tournaments/' + tournament.id + '/registrations/' + registrations[0].id, { token: outsider, method: 'PATCH', body: { status: 'APPROVED' }, status: 403 });
await request('/tournaments/' + tournament.id + '/bracket/generate', { token: outsider, method: 'POST', status: 403 });
await review(registrations[0]);
const outcomes = await Promise.all(registrations.slice(1).map(async registration => {
  const response = await fetch(base + '/tournaments/' + tournament.id + '/registrations/' + registration.id, { method: 'PATCH', headers: { 'Content-Type': 'application/json', Authorization: 'Bearer ' + manager }, body: JSON.stringify({ status: 'APPROVED' }) });
  const text = await response.text();
  assert.ok([200, 409].includes(response.status), text);
  return response.status;
}));
assert.deepEqual(outcomes.slice().sort(), [200, 409]);
const visible = await request('/tournaments/' + tournament.id + '/registrations', { token: manager });
assert.equal(visible.filter(item => item.registrationStatus === 'APPROVED').length, 2);
const remaining = visible.find(item => item.registrationStatus === 'PENDING');
await review(remaining, 200, 'REJECTED');
const approved = await request('/tournaments/' + tournament.id + '/approved-teams');
assert.equal(approved.length, 2);
assert.ok(approved.every(item => item.registrationStatus === 'APPROVED' && item.teamId && item.id && item.tournamentId === tournament.id));
assert.deepEqual(await request('/tournaments/' + tournament.id + '/registrations', { token: outsider }), []);
assert.equal((await request('/tournaments/' + tournament.id + '/registrations', { token: captain })).length, 3);
await request('/tournaments/' + tournament.id + '/bracket/generate', { token: manager, method: 'POST', status: 409 });
assert.deepEqual(await request('/tournaments/' + tournament.id + '/bracket'), []);
const expired = await request('/tournaments', { token: manager, method: 'POST', body: { ...configuration, name: 'Expired HTTP Cup', registrationEnd: date(-1) }, status: 201 });
await request('/tournaments/' + expired.id + '/registrations', { token: captain, method: 'POST', body: { teamId: teams[0].id }, status: 409 });
const list = await request('/tournaments');
assert.ok(list.some(item => item.id === tournament.id && item.approvedTeamsCount === 2));
console.log('TOURNAMENT_HTTP_PASS: ' + assertions + ' checked responses; real JWT/API/MySQL; capacity race 200/409; APPROVED handoff; tournamentId=' + tournament.id);
