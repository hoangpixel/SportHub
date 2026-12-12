import { matchScheduleInput } from '@/services/tournament-workflow';

export const groupTitle = (name) => name.replace(/^Group\s+/i, 'Bảng ');

export function scheduledMatch(value) {
  if (!value || Number.isNaN(Date.parse(value))) return null;
  const { date, time } = matchScheduleInput(value);
  return { date, time, label: `${time} · ${date.split('-').reverse().join('/')}` };
}

export function orderBySchedule(matches) {
  const key = (match) => {
    const scheduled = scheduledMatch(match.scheduledStartAt);
    return scheduled ? `${scheduled.date}T${scheduled.time}` : '\uffff';
  };
  return [...matches].sort((a, b) => key(a).localeCompare(key(b)) || a.matchNumber - b.matchNumber);
}

export function competitionDisplay(tournament, rounds, approved, standings) {
  const teams = new Map(approved.filter((team) => team.id != null).map((team) => [team.id, {
    id: team.id, teamId: team.teamId, name: team.teamName, logo: team.logoDisplayUrl,
  }]));
  const groups = new Map();
  const knockout = [];
  const bronze = [];
  const standingsByGroup = new Map();
  for (const row of standings) {
    const group = row.group || 'Vòng bảng';
    if (!standingsByGroup.has(group)) standingsByGroup.set(group, []);
    standingsByGroup.get(group).push(row);
  }

  for (const round of [...rounds].sort((a, b) => a.roundNumber - b.roundNumber)) {
    const group = round.groupName || (tournament.bracketType === 'ROUND_ROBIN' ? 'Vòng bảng' : null);
    // Legacy round-robin rows can still coexist with explicit knockout stages.
    const isKnockout = !round.groupName && (!group || round.matches.some((match) =>
      match.isThirdPlace || match.nextMatchId != null || /chung kết|loại trực tiếp|vòng (1\/|16)/i.test(round.name)));
    const matches = [...round.matches].sort((a, b) => a.matchNumber - b.matchNumber).map((match) => ({
      ...match,
      label: match.isThirdPlace ? 'Tranh hạng ba' : `${groupTitle(round.name)} · Trận ${match.matchNumber}`,
    }));
    if (isKnockout) {
      bronze.push(...matches.filter((match) => match.isThirdPlace));
      const main = matches.filter((match) => !match.isThirdPlace);
      if (main.length) knockout.push({ ...round, matches: main });
    } else {
      if (!groups.has(group)) groups.set(group, { name: group, rounds: [], teamIds: new Set(), standings: [] });
      const item = groups.get(group);
      item.rounds.push({ ...round, matches });
      matches.forEach(({ team1Id, team2Id, team1Name, team2Name, team1LogoUrl, team2LogoUrl }) => {
        for (const [id, name, logo] of [[team1Id, team1Name, team1LogoUrl], [team2Id, team2Name, team2LogoUrl]]) {
          if (id == null) continue;
          item.teamIds.add(id);
          if (!teams.has(id)) teams.set(id, { id, name, logo });
        }
      });
    }
  }

  for (const match of [...knockout.flatMap((round) => round.matches), ...bronze]) {
    for (const side of ['team1', 'team2']) {
      const id = match[side + 'Id'];
      if (id != null && !teams.has(id)) teams.set(id, {
        id, name: match[side + 'Name'], logo: match[side + 'LogoUrl'],
      });
    }
  }

  for (const group of groups.values()) {
    group.standings = (standingsByGroup.get(group.name) ?? []).sort((a, b) => a.rank - b.rank);
    group.standings.forEach((row) => {
      group.teamIds.add(row.teamId);
      if (!teams.has(row.teamId)) teams.set(row.teamId, { id: row.teamId, name: row.teamName });
    });
    const fixtures = group.rounds.flatMap((round) => round.matches);
    const size = group.teamIds.size;
    const perTurn = Math.floor(size / 2);
    if (group.name !== 'Vòng bảng' && perTurn && fixtures.length === size * (size - 1) / 2) {
      // .NET persists the round-robin engine's sequential match numbers, without a turn field.
      for (let index = 0; index < fixtures.length; index += perTurn) {
        const chunk = fixtures.slice(index, index + perTurn);
        if (new Set(chunk.flatMap((match) => [match.team1Id, match.team2Id])).size !== 2 * perTurn ||
            chunk.some((match, offset) => match.matchNumber !== fixtures[0].matchNumber + index + offset)) break;
        if (index + perTurn === fixtures.length) group.turns = Array.from(
          { length: fixtures.length / perTurn }, (_, turn) => ({
            id: turn + 1, name: `Lượt trận ${turn + 1}`,
            matches: fixtures.slice(turn * perTurn, (turn + 1) * perTurn),
          }),
        );
      }
    }
    group.turns ??= group.rounds.map((round) => ({ ...round, name: groupTitle(round.name) }));
  }

  const finalRound = knockout.at(-1);
  const candidate = finalRound?.matches.length === 1 ? finalRound.matches[0] : null;
  const final = candidate && candidate.nextMatchId == null &&
    (/^chung kết$/i.test(finalRound.name?.trim()) ||
      knockout.some((round) => round.matches.some((match) => match.nextMatchId === candidate.id)))
    ? candidate : null;
  return { teams, groups: [...groups.values()], knockout, bronze, final };
}
