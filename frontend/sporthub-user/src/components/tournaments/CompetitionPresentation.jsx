import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { Button } from '@/components/ui/button';
import { CompetitionBracket } from './CompetitionBracket';
import { MatchCard, TeamLogo } from './MatchCard';
import { competitionDisplay, groupTitle, orderBySchedule } from './competition-display';

function TeamGrid({ teams }) {
  return (
    <ul className="grid grid-cols-2 gap-2 sm:grid-cols-3 xl:grid-cols-4">
      {teams.map((team) => (
        <li key={team.id} className="flex min-w-0 items-center gap-2 rounded-lg border bg-card p-2 text-sm font-medium">
          <TeamLogo name={team.name} url={team.logo} />
          <span className="min-w-0 break-words">{team.name || `Đội #${team.id}`}</span>
        </li>
      ))}
    </ul>
  );
}

function GroupStandings({ group, teams, management }) {
  const columns = [
    ['played', 'Đã đấu'], ['wins', 'Thắng'], ['draws', 'Hòa'], ['losses', 'Thua'],
    ['goalDifference', 'Hiệu số'],
    ...(management ? [['goalsFor', 'Bàn thắng'], ['goalsAgainst', 'Bàn thua'], ['fairPlay', 'Fair Play'], ['drawLot', 'Bốc thăm']] : []),
    ['points', 'Điểm'],
  ];
  return group.standings.length ? (
    <div className="overflow-x-auto rounded-xl border bg-card" role="region" aria-label={`Bảng xếp hạng · ${groupTitle(group.name)}`} tabIndex={0}>
      <table className="w-full text-sm">
        <caption className="sr-only">Bảng xếp hạng {groupTitle(group.name)}</caption>
        <thead className="bg-muted/50 text-xs">
          <tr>
            <th scope="col" className="p-2">Hạng</th>
            <th scope="col" className="p-2 text-left">Đội</th>
            {columns.map(([key, label]) => <th key={key} scope="col" className="whitespace-nowrap p-2">{label}</th>)}
          </tr>
        </thead>
        <tbody className="divide-y">
          {group.standings.map((row) => (
            <tr key={row.teamId}>
              <td className="p-2 text-center font-semibold tabular-nums">{row.rank ?? '—'}</td>
              <th scope="row" className="min-w-28 p-2 text-left font-medium">
                <span className="flex items-center gap-2">
                  <TeamLogo name={row.teamName} url={teams.get(row.teamId)?.logo} />
                  <span className="break-words">{row.teamName}</span>
                </span>
              </th>
              {columns.map(([key]) => <td key={key} className="p-2 text-center tabular-nums">{row[key] ?? '—'}</td>)}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  ) : <p className="text-sm text-muted-foreground">Chưa có bảng xếp hạng cho bảng này.</p>;
}

function Schedule({ rounds, onSelectMatch }) {
  return rounds.map((round) => (
    <section key={round.id} className="space-y-2">
      <h4 className="text-sm font-semibold">{round.name}</h4>
      <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-3">
        {orderBySchedule(round.matches).map((match) => (
          <MatchCard key={match.id} match={match} onSelect={onSelectMatch && (() => onSelectMatch(match))} />
        ))}
      </div>
    </section>
  ));
}

function GroupView({ group, teams, management, onSelectMatch }) {
  return (
    <section className="min-w-0 space-y-4">
      <h3 className="font-semibold">{groupTitle(group.name)}</h3>
      <TeamGrid teams={[...group.teamIds].map((id) => teams.get(id))} />
      <GroupStandings group={group} teams={teams} management={management} />
      <Schedule rounds={group.turns} onSelectMatch={onSelectMatch} />
    </section>
  );
}

export function CompetitionPresentation({
  tournament, rounds, approved = [], standings = [], onSelectMatch, management = false,
  onReload, refreshing, standingsError, header,
}) {
  const { teams, groups, knockout, bronze, final } = competitionDisplay(tournament, rounds, approved, standings);
  const hasGroups = groups.some((group) => group.rounds.some((round) => round.matches.length));
  const hasKnockout = knockout.length > 0 || bronze.length > 0;
  const defaultTab = hasGroups ? 'group' : 'knockout';
  return (
    <section aria-label="Vòng đấu, bảng xếp hạng và lịch thi đấu" className="min-w-0 space-y-4">
      <header className="flex flex-wrap items-center justify-between gap-2">
        <h3 className="font-semibold">Đội chính thức <span className="ml-1 rounded-full bg-muted px-2 py-1 text-xs">{teams.size} đội</span></h3>
        <div className="flex flex-wrap items-center gap-2">
          {header?.(final)}
          {onReload && <Button variant="outline" size="sm" onClick={onReload} disabled={refreshing}>Tải lại kết quả</Button>}
        </div>
      </header>
      {teams.size > 0 ? <TeamGrid teams={[...teams.values()]} /> :
        <p className="text-sm text-muted-foreground">Chưa có đội chính thức.</p>}
      {standingsError && <p role="alert" className="text-sm text-destructive">{standingsError}</p>}
      {hasGroups || hasKnockout ? (
        <Tabs key={defaultTab} defaultValue={defaultTab} className="min-w-0">
          <TabsList aria-label="Nội dung thi đấu" className="h-auto max-w-full flex-wrap">
            {hasGroups && <TabsTrigger value="group">Vòng bảng</TabsTrigger>}
            {hasKnockout && <TabsTrigger value="knockout">Nhánh đấu</TabsTrigger>}
            <TabsTrigger value="schedule">Lịch &amp; kết quả</TabsTrigger>
          </TabsList>
          {hasGroups && (
            <TabsContent value="group" className="min-w-0">
              {groups.length === 1 ? (
                <GroupView group={groups[0]} teams={teams} management={management} onSelectMatch={onSelectMatch} />
              ) : (
                <Tabs key={groups.map((group) => group.name).join('|')} defaultValue={groups[0].name} className="min-w-0">
                  <TabsList aria-label="Các bảng" className="h-auto max-w-full flex-wrap">
                    {groups.map((group) => <TabsTrigger key={group.name} value={group.name}>{groupTitle(group.name)}</TabsTrigger>)}
                  </TabsList>
                  {groups.map((group) => (
                    <TabsContent key={group.name} value={group.name} className="min-w-0">
                      <GroupView group={group} teams={teams} management={management} onSelectMatch={onSelectMatch} />
                    </TabsContent>
                  ))}
                </Tabs>
              )}
            </TabsContent>
          )}
          {hasKnockout && (
            <TabsContent value="knockout" className="min-w-0 rounded-xl border bg-card">
              <CompetitionBracket bracketRounds={knockout} bronze={bronze} groups={groups} onSelectMatch={onSelectMatch} />
            </TabsContent>
          )}
          <TabsContent value="schedule" className="min-w-0 space-y-5">
            {groups.map((group) => (
              <section key={group.name} className="space-y-3">
                <h3 className="font-semibold">{groupTitle(group.name)}</h3>
                <Schedule rounds={group.turns} onSelectMatch={onSelectMatch} />
              </section>
            ))}
            <Schedule rounds={knockout} onSelectMatch={onSelectMatch} />
            {bronze.length > 0 && <Schedule rounds={[{ id: 'bronze', name: 'Tranh hạng ba', matches: bronze }]} onSelectMatch={onSelectMatch} />}
          </TabsContent>
        </Tabs>
      ) : <p className="rounded-xl border border-dashed p-6 text-center text-sm text-muted-foreground">Chưa có lịch thi đấu.</p>}
    </section>
  );
}
