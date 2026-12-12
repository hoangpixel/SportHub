import { useLayoutEffect, useRef, useState } from 'react';
import { Trophy } from 'lucide-react';
import { cn } from '@/services/utils';
import { MatchCard } from './MatchCard';
import { groupTitle, orderBySchedule } from './competition-display';

function Connectors({ links }) {
  const ref = useRef(null);
  const [paths, setPaths] = useState([]);
  useLayoutEffect(() => {
    const frame = ref.current.parentElement;
    const anchors = new Map([...frame.querySelectorAll('[data-anchor]')].map((node) => [node.dataset.anchor, node]));
    function measure() {
      const origin = frame.getBoundingClientRect();
      setPaths(origin.width ? links.flatMap(({ from, to }) => {
        const a = anchors.get(from)?.getBoundingClientRect();
        const b = anchors.get(to)?.getBoundingClientRect();
        if (!a?.width || !b?.width || a.left === b.left) return [];
        const forward = a.left < b.left;
        const x1 = (forward ? a.right : a.left) - origin.left;
        const x2 = (forward ? b.left : b.right) - origin.left;
        const y1 = a.top + a.height / 2 - origin.top;
        const y2 = b.top + b.height / 2 - origin.top;
        const middle = (x1 + x2) / 2;
        return [{ key: from + '/' + to, d: `M ${x1} ${y1} H ${middle} V ${y2} H ${x2}` }];
      }) : []);
    }
    const observer = typeof ResizeObserver === 'undefined' ? null : new ResizeObserver(measure);
    observer?.observe(frame);
    anchors.forEach((node) => observer?.observe(node));
    window.addEventListener('resize', measure);
    measure();
    return () => {
      observer?.disconnect();
      window.removeEventListener('resize', measure);
    };
  }, [links]);
  return (
    <svg ref={ref} aria-hidden="true" className="pointer-events-none absolute inset-0 size-full text-muted-foreground/70">
      {paths.map(({ key, d }) => <path key={key} d={d} fill="none" stroke="currentColor" strokeWidth="1.5" />)}
    </svg>
  );
}

const stage = ['Chung kết', 'Bán kết', 'Tứ kết', 'Vòng 1/8', 'Vòng 1/16'];

function knockoutLanes(matches, final, places) {
  const count = 2 ** Math.max(0, Math.max(...[...places.values()].map(({ depth }) => depth)) - 1);
  const byTarget = new Map(matches.filter((match) => match !== final)
    .map((match) => [`${match.nextMatchId}:${match.nextMatchSlot}`, match]));
  if (byTarget.size !== matches.length - 1) return null;
  const positions = new Map([[final.id, '1 / -1']]);
  function place(match, start, span) {
    if (!match) return;
    positions.set(match.id, `${start + 1} / span ${span}`);
    if (span === 1) return;
    place(byTarget.get(`${match.id}:TEAM1`), start, span / 2);
    place(byTarget.get(`${match.id}:TEAM2`), start + span / 2, span / 2);
  }
  place(byTarget.get(`${final.id}:TEAM1`), 0, count);
  place(byTarget.get(`${final.id}:TEAM2`), 0, count);
  return positions.size === matches.length ? { count, positions } : null;
}

export function CompetitionBracket({ bracketRounds, bronze = [], groups = [], onSelectMatch }) {
  const rounds = [...bracketRounds].sort((a, b) => a.roundNumber - b.roundNumber);
  const ordered = (round) => [...round.matches].sort((a, b) => a.matchNumber - b.matchNumber);
  const all = rounds.flatMap(ordered);
  const matches = all.filter((match) => !match.isThirdPlace);
  const byId = new Map(matches.map((match) => [match.id, match]));
  const last = rounds.at(-1) ? ordered(rounds.at(-1)).filter((match) => !match.isThirdPlace) : [];
  const final = last.length === 1 ? last[0] : null;
  const places = new Map();
  const labels = new Map();
  for (const match of matches) {
    let node = match;
    let depth = 0;
    let side;
    const seen = new Set();
    while (node && node !== final && !seen.has(node.id)) {
      seen.add(node.id);
      side = node.nextMatchSlot;
      node = byId.get(node.nextMatchId);
      depth++;
    }
    if (node && node === final) places.set(match.id, { depth, side });
    const name = node && node === final ? stage[depth] : null;
    labels.set(match.id, name ? name + (depth ? ` · Trận ${match.matchNumber}` : '') : match.label);
  }

  const links = matches.filter((match) => byId.has(match.nextMatchId) && match.id !== match.nextMatchId)
    .map((match) => ({ from: `match-${match.id}`, to: `match-${match.nextMatchId}` }));
  const incoming = new Map(matches.filter((match) => byId.has(match.nextMatchId) && match.nextMatchSlot)
    .map((match) => [`${match.nextMatchId}-${match.nextMatchSlot}`, labels.get(match.id)]));
  const confirmed = { TEAM1: [], TEAM2: [] };
  const groupRows = groups.filter((group) => group.rounds.every((round) =>
    round.matches.length && round.matches.every((match) => match.status === 'COMPLETED')))
    .flatMap((group) => group.standings.map((row) => ({ ...row, group: group.name })));
  const openingIds = new Set(rounds[0]?.matches.map((match) => match.id));
  for (const match of matches) {
    if (!openingIds.has(match.id)) continue;
    for (const [side, teamId] of [['TEAM1', match.team1Id], ['TEAM2', match.team2Id]]) {
      if (incoming.has(`${match.id}-${side}`) || teamId == null) continue;
      const rows = groupRows.filter((row) => row.teamId === teamId);
      if (rows.length !== 1) continue;
      const row = rows[0];
      const half = places.get(match.id)?.side || side;
      if (!confirmed[half]) continue;
      const key = `qualifier-${match.id}-${side}`;
      confirmed[half].push({ ...row, key });
      links.push({ from: key, to: `match-${match.id}` });
    }
  }

  const card = (match, gridRow) => {
    const source = (side) => {
      const label = incoming.get(`${match.id}-${side}`);
      return label ? `Thắng ${label.toLocaleLowerCase('vi')}` : undefined;
    };
    return (
      <div key={match.id} data-anchor={`match-${match.id}`} data-bracket-match={match.id} style={gridRow ? { gridRow } : undefined}>
        <MatchCard match={{ ...match, label: labels.get(match.id), team1Source: source('TEAM1'), team2Source: source('TEAM2') }}
          onSelect={onSelectMatch && (() => onSelectMatch(match))} isFinal={match === final} />
      </div>
    );
  };
  const staged = final && places.size === matches.length &&
    matches.every((match) => match === final || ['TEAM1', 'TEAM2'].includes(places.get(match.id)?.side));
  const lanes = staged ? knockoutLanes(matches, final, places) : null;
  const stageRows = lanes && { gridTemplateRows: `repeat(${lanes.count}, minmax(0, 1fr))` };
  const thirdPlaces = [...all.filter((match) => match.isThirdPlace), ...bronze];
  const stageHeight = lanes && `${Math.max(lanes.count * 16 + 4, groups.length && thirdPlaces.length ? 36 : 20)}rem`;
  const column = (key, label, items, mirrored = false) => items.length > 0 && (
    <section key={key} style={mirrored ? { height: stageHeight } : undefined}
      className={cn('flex shrink-0 flex-col gap-4 py-4', groups.length ? 'w-48 px-3' : 'w-64 px-4')}>
      <h3 className="text-center text-xs font-bold text-muted-foreground">{label}</h3>
      {mirrored ? (
        <div className="grid min-h-0 flex-1 items-center" style={stageRows}>
          {items.map((match) => card(match, lanes.positions.get(match.id)))}
        </div>
      ) : (
        <div className="flex flex-1 flex-col justify-around gap-4">{items.map((match) => card(match))}</div>
      )}
    </section>
  );
  const qualify = (side) => confirmed[side].length > 0 && (
    <aside className="flex w-32 shrink-0 flex-col justify-center gap-3 px-2 py-4" aria-label="Suất đi tiếp đã xác nhận">
      {[...new Set(confirmed[side].map((row) => row.group))].map((group) => (
        <section key={group} data-anchor={`standings-${side}-${group}`} className="relative z-10 rounded-lg border bg-card text-xs">
          <h3 className="rounded-t-lg bg-muted/50 p-2 font-semibold">Xếp hạng {groupTitle(group).toLocaleLowerCase('vi')}</h3>
          {confirmed[side].filter((row) => row.group === group).map((row) => (
            <div key={row.key} data-anchor={row.key} className="border-t p-2">
              <span className="block text-muted-foreground">
                {({ 1: 'Nhất', 2: 'Nhì', 3: 'Ba' })[row.rank] ?? `Hạng ${row.rank}`} {groupTitle(row.group).toLocaleLowerCase('vi')}
              </span>
              <strong className="break-words">{row.teamName}</strong>
            </div>
          ))}
        </section>
      ))}
    </aside>
  );
  const depths = [...new Set([...places.values()].map((item) => item.depth))].filter(Boolean).sort((a, b) => b - a);
  const half = (side, order) => order.map((depth) => column(side + depth, stage[depth] || 'Loại trực tiếp',
    matches.filter((match) => places.get(match.id)?.depth === depth && places.get(match.id)?.side === side), true));
  const leftGroups = groups.slice(0, Math.ceil(groups.length / 2));
  const rightGroups = groups.slice(leftGroups.length);
  function groupColumn(items, side) {
    return items.length > 0 && (
      <aside className="flex w-48 shrink-0 flex-col justify-center gap-6 px-3 py-4">
        {items.map((group) => {
          const fixtures = group.turns.flatMap((turn) => turn.matches);
          const completed = fixtures.filter((match) => match.status === 'COMPLETED').length;
          return (
            <section key={group.name} aria-label={`Vòng bảng · ${groupTitle(group.name)}`} className="space-y-3">
              <header className="rounded-lg border bg-muted/50 p-2 text-xs">
                <h3 className="font-semibold">{groupTitle(group.name)}</h3>
                <p className="text-muted-foreground">{group.teamIds.size} đội · {completed}/{fixtures.length} trận hoàn tất</p>
              </header>
              {group.turns.map((turn) => (
                <div key={turn.id} className="space-y-2">
                  <h4 className="text-xs font-medium text-muted-foreground">{turn.name}</h4>
                  {orderBySchedule(turn.matches).map((match) => (
                    <div key={match.id} data-anchor={`group-${side}-match-${match.id}`}>
                      <MatchCard match={match} onSelect={onSelectMatch && (() => onSelectMatch(match))} />
                    </div>
                  ))}
                </div>
              ))}
            </section>
          );
        })}
      </aside>
    );
  }
  for (const [side, items] of [['TEAM1', leftGroups], ['TEAM2', rightGroups]]) {
    for (const group of items) {
      if (!confirmed[side].some((row) => row.group === group.name)) continue;
      for (const match of group.turns.flatMap((turn) => turn.matches)) {
        links.push({ from: `group-${side}-match-${match.id}`, to: `standings-${side}-${group.name}` });
      }
    }
  }
  const bronzeCards = thirdPlaces.length > 0 && (
    <section aria-label="Tranh hạng ba" className="space-y-2">
      <h3 className="text-center text-sm font-semibold">Tranh hạng ba</h3>
      {thirdPlaces.map((match) => <MatchCard key={match.id} match={match}
        onSelect={onSelectMatch && (() => onSelectMatch(match))} />)}
    </section>
  );

  if (!all.length && !bronze.length) return <p className="p-6 text-sm text-muted-foreground">Chưa có trận đấu.</p>;
  return (
    <div className="min-w-0 max-w-full">
      {groups.length > 0 && <h3 className="border-b px-4 py-3 text-sm font-semibold">Sơ đồ từ vòng bảng đến chung kết</h3>}
      <div className="overflow-x-auto p-3 sm:p-5" role="region" aria-label="Sơ đồ nhánh đấu" tabIndex={0}>
        <div className={cn('relative mx-auto flex w-max min-w-full justify-center', lanes && 'items-center')}>
          <Connectors links={links} />
          {groupColumn(leftGroups, 'TEAM1')}
          {qualify('TEAM1')}
          {lanes ? (
            <>
              {half('TEAM1', depths)}
              <section style={{ height: stageHeight }}
                className={cn('grid shrink-0 grid-rows-[auto_minmax(0,1fr)] gap-4 py-4', groups.length ? 'w-48 px-3' : 'w-64 px-4')}>
                <span aria-hidden="true" className="text-xs">&nbsp;</span>
                <div className="grid min-h-0 items-center" style={stageRows}>
                  <div className="relative row-span-full">
                    <div className="absolute inset-x-0 bottom-full mb-3 grid gap-3">
                      <Trophy className="mx-auto size-8 animate-bounce text-warning-text motion-reduce:animate-none" aria-hidden="true" />
                      <h3 className="text-center font-bold text-warning-text">Chung kết</h3>
                    </div>
                    {card(final)}
                    {groups.length > 0 && bronzeCards && <div className="absolute inset-x-0 top-full mt-3">{bronzeCards}</div>}
                  </div>
                </div>
              </section>
              {half('TEAM2', [...depths].reverse())}
            </>
          ) : rounds.map((round) => column(round.id, round.name, ordered(round).filter((match) => !match.isThirdPlace)))}
          {qualify('TEAM2')}
          {groupColumn(rightGroups, 'TEAM2')}
        </div>
      </div>
      {(!lanes || !groups.length) && bronzeCards && <div className="mx-auto max-w-xs p-4">{bronzeCards}</div>}
    </div>
  );
}
