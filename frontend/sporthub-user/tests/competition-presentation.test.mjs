import assert from 'node:assert/strict';
import test from 'node:test';
import React from 'react';
import { renderToStaticMarkup } from 'react-dom/server';
import { createServer } from 'vite';

const vite = await createServer();
const { competitionDisplay, scheduledMatch } = await vite.ssrLoadModule('/src/components/tournaments/competition-display.js');
const { CompetitionPresentation } = await vite.ssrLoadModule('/src/components/tournaments/CompetitionPresentation.jsx');
const { MatchCard } = await vite.ssrLoadModule('/src/components/tournaments/MatchCard.jsx');
await vite.close();

function group(id, count, start = 1) {
  const circle = Array.from({ length: count }, (_, i) => start + i);
  if (count % 2) circle.push(null);
  const matches = [];
  for (let i = 1; i < circle.length; i++) {
    for (let j = 0; j < circle.length / 2; j++) {
      const team1Id = circle[j];
      const team2Id = circle.at(-1 - j);
      if (team1Id == null || team2Id == null) continue;
      const matchNumber = matches.length + 1;
      matches.push({
        id: id * 100 + matchNumber, matchNumber, team1Id, team2Id,
        team1Name: 'Cùng tên', team2Name: 'Cùng tên', status: 'COMPLETED', team1Score: 0, team2Score: 0,
      });
    }
    circle.splice(1, 0, circle.pop());
  }
  return { id, roundNumber: id, name: 'Group ' + id, groupName: 'Group ' + id, matches };
}

function knockout(id, name, matches) {
  return { id, name, roundNumber: id, matches: matches.map((match, i) => ({
    id: id * 100 + i + 1, matchNumber: i + 1, status: 'SCHEDULED', ...match,
  })) };
}

const final = knockout(10, 'Chung kết', [{}, { isThirdPlace: true }]);
const league = { bracketType: 'SINGLE_ELIMINATION', status: 'ONGOING' };
const render = (props) => renderToStaticMarkup(React.createElement(CompetitionPresentation, props));

test('empty schedule keeps approved team identities and shows no competition tabs', () => {
  const html = render({ tournament: { status: 'REGISTRATION_OPEN', maxTeams: 8 }, rounds: [],
    approved: [{ id: 14, teamName: 'Cùng tên' }, { id: 21, teamName: 'Cùng tên' }] });
  assert.match(html, /2 đội/);
  assert.match(html, /Chưa có lịch thi đấu/);
  assert.doesNotMatch(html, /Nhánh đấu|Lịch &amp; kết quả/);
});

for (const count of [3, 4, 5]) {
  test(count + ' teams in one group expose actual turns and no knockout projection', () => {
    const tournament = { ...league, maxTeams: 6 };
    const rounds = [group(1, count)];
    for (const status of ['REGISTRATION_OPEN', 'ONGOING', 'COMPLETED', 'CANCELLED']) {
      const model = competitionDisplay({ ...tournament, status }, rounds, [], []);
      assert.equal(model.teams.size, count);
      assert.equal(model.groups[0].turns.length, count % 2 ? count : count - 1);
      assert.equal(model.knockout.length, 0);
    }
    const html = render({ tournament, rounds });
    assert.match(html, /Vòng bảng/);
    assert.doesNotMatch(html, /Nhánh đấu/);
  });
}

test('4-team knockout, five-team playoff and legacy group with explicit final', () => {
  const semi = knockout(9, 'Bán kết', [{ nextMatchId: 1001, nextMatchSlot: 'TEAM1' }, { nextMatchId: 1001, nextMatchSlot: 'TEAM2' }]);
  assert.match(render({ tournament: league, rounds: [semi, final] }), /Nhánh đấu/);
  for (const bracketType of ['SINGLE_ELIMINATION', 'ROUND_ROBIN']) {
    const model = competitionDisplay({ bracketType }, [group(1, 5), final], [], []);
    assert.equal(model.groups.length, 1);
    assert.equal(model.final.id, 1001);
    assert.equal(model.bronze.length, 1);
    assert.equal(model.final.team1Id, undefined);
  }
});

for (const [count, sizes] of [[6, [3, 3]], [8, [4, 4]], [12, [4, 4, 4]], [16, [4, 4, 4, 4]],
  [24, [4, 4, 4, 4, 4, 4]], [32, [4, 4, 4, 4, 4, 4, 4, 4]]]) {
  test(count + ' teams preserve group identities and server rankings', () => {
    let entry = 1;
    const rounds = sizes.map((size, i) => {
      const round = group(i + 1, size, entry);
      entry += size;
      return round;
    });
    const standings = [{ group: 'Group 1', teamId: 1, teamName: 'Cùng tên', rank: 4 }, {
      group: 'Group 1', teamId: 2, teamName: 'Cùng tên', rank: 2,
    }];
    const data = competitionDisplay(league, [...rounds, final], [], standings);
    assert.equal(data.groups.length, sizes.length);
    assert.equal(data.teams.size, count);
    assert.deepEqual(data.groups[0].standings.map((row) => row.rank), [2, 4]);
    assert.equal(data.knockout.length, 1);
  });
}

test('match cards keep Vietnam wall time and recognize the official tie-break winner', () => {
  assert.equal(scheduledMatch('2026-12-09T09:00:00').label, '09:00 · 09/12/2026');
  assert.deepEqual(scheduledMatch('2026-12-09T02:00:00Z'), scheduledMatch('2026-12-09T09:00:00'));
  const html = renderToStaticMarkup(React.createElement(MatchCard, { match: {
    status: 'COMPLETED', team1Id: 1, team2Id: 2, team1Name: 'A', team2Name: 'B',
    team1Score: 1, team2Score: 1, winnerTeamId: 2,
  } }));
  assert.match(html, /bg-primary\/10 font-bold text-primary/);
  assert.doesNotMatch(html, /<button/);
  const waiting = renderToStaticMarkup(React.createElement(MatchCard, { match: { status: 'WAITING', team1Score: 0 } }));
  assert.match(waiting, /Chờ xác định/);
  assert.match(waiting, />—</);
});
