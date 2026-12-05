import { useState } from 'react';
import { Link } from 'react-router-dom';
import { ArrowLeft, CalendarDays, Swords } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import SearchableSelect from '@/components/shared/searchable-select';
import { matchStates } from '@/services/tournament-workflow';

export const searchText = value => String(value ?? '').trim().toLocaleLowerCase('vi')
  .normalize('NFD').replace(/\p{M}/gu, '').replaceAll('đ', 'd');

export function AdminTournamentMatches({ tournament, matches, onOperate }) {
  const [keyword, setKeyword] = useState('');
  const [status, setStatus] = useState('');
  const [day, setDay] = useState('');
  const statuses = [...new Set(matches.map(match => match.status))].filter(Boolean);
  const keywordFilter = searchText(keyword);
  const filtered = matches.filter(match =>
    (!status || match.status === status) &&
    (!day || (match.scheduledStartAt && new Intl.DateTimeFormat('sv-SE').format(new Date(match.scheduledStartAt)) === day)) &&
    [match.team1Name, match.team2Name].some(name => searchText(name).includes(keywordFilter)));
  return <section className="space-y-5">
    <header className="flex flex-wrap items-center justify-between gap-3">
      <div className="min-w-0">
        <p className="text-sm text-muted-foreground">{tournament.sportName}</p>
        <h1 className="break-words text-2xl font-bold">{tournament.name}</h1>
      </div>
      <Link to="/admin/matches" className="inline-flex items-center gap-2 rounded-lg border px-3 py-2 text-sm font-semibold hover:bg-muted">
        <ArrowLeft size={16} aria-hidden="true" /> Quay lại danh sách giải
      </Link>
    </header>
    <div className="grid gap-3 rounded-xl border bg-card p-4 sm:grid-cols-3">
      <label className="grid gap-1 text-sm">Tên đội<Input value={keyword} onChange={event => setKeyword(event.target.value)} placeholder="Tìm theo tên đội" /></label>
      <SearchableSelect label="Trạng thái trận" value={status} onChange={setStatus} options={[{value:'',label:'Tất cả trạng thái'}, ...statuses.map(value => ({value,label:matchStates[value] || value}))]} />
      <label className="grid gap-1 text-sm">Ngày thi đấu<Input type="date" value={day} onChange={event => setDay(event.target.value)} /></label>
    </div>
    {filtered.length ? <div className="grid gap-3 lg:grid-cols-2">
      {filtered.map(match => <article key={match.id} className="min-w-0 space-y-3 rounded-xl border bg-card p-4">
        <div className="flex flex-wrap justify-between gap-2 text-sm text-muted-foreground">
          <span>{match.roundName}</span>
          <span>{matchStates[match.status] || match.status}</span>
        </div>
        <div className="grid grid-cols-[minmax(0,1fr)_auto_minmax(0,1fr)] items-center gap-3 text-center font-semibold">
          <span className="truncate" title={match.team1Name}>{match.team1Name || 'Chờ xác định'}</span>
          <span className="rounded-lg bg-muted px-3 py-1 tabular-nums">{match.team1Score ?? '–'} : {match.team2Score ?? '–'}</span>
          <span className="truncate" title={match.team2Name}>{match.team2Name || 'Chờ xác định'}</span>
        </div>
        <div className="flex flex-wrap items-center justify-between gap-2 border-t pt-3">
          <p className="flex items-center gap-2 text-xs text-muted-foreground"><CalendarDays size={14} aria-hidden="true" />{match.scheduledStartAt ? new Date(match.scheduledStartAt).toLocaleString('vi-VN') : 'Chưa xếp lịch'}</p>
          <Button variant="outline" size="sm" onClick={() => onOperate(match)}>Xếp sân / Tỉ số</Button>
        </div>
      </article>)}
    </div> : <div className="rounded-xl border border-dashed p-8 text-center">
      <Swords className="mx-auto mb-3 text-muted-foreground" aria-hidden="true" />
      <p>{matches.length ? 'Không tìm được trận phù hợp.' : 'Giải chưa có trận đấu.'}</p>
    </div>}
  </section>;
}

export function GroupStandings({ rows }) {
  const groups = new Map();
  for (const row of rows) {
    const group = row.group || '';
    const standings = groups.get(group) ?? [];
    standings.push(row);
    groups.set(group, standings);
  }
  const fields = ['rank', 'teamName', 'played', 'wins', 'draws', 'losses', 'goalsFor', 'goalsAgainst', 'goalDifference', 'points', 'fairPlay', 'drawLot'];
  const labels = ['Hạng', 'Đội', 'Trận', 'Thắng', 'Hòa', 'Thua', 'Bàn thắng', 'Bàn thua', 'Hiệu số', 'Điểm', 'Fair play', 'Bốc thăm'];
  return <div className="space-y-4">
    {[...groups].map(([group, standings]) => <section key={group} className="overflow-hidden rounded-xl border bg-card">
      <h3 className="border-b px-4 py-3 font-semibold">{group || 'Bảng xếp hạng'}</h3>
      <div className="overflow-x-auto"><table className="w-full min-w-max text-center text-sm">
        <thead className="bg-muted/60 text-muted-foreground"><tr>{labels.map((label, index) =>
          <th key={label} scope="col" className={index === 1 ? 'px-3 py-2 text-left' : 'px-3 py-2'}>{label}</th>)}</tr></thead>
        <tbody>{standings.map((row, index) => <tr key={row.teamId} className={'border-t ' + (index === 0 ? 'bg-primary/5' : '')}>
          {fields.map(field => <td key={field} className={'px-3 py-2 tabular-nums ' + (field === 'teamName' ? 'max-w-48 truncate text-left font-medium' : field === 'points' ? 'font-bold text-primary' : '')}
            title={field === 'teamName' ? row.teamName : undefined}>{row[field] ?? '—'}</td>)}
        </tr>)}</tbody>
      </table></div>
    </section>)}
  </div>;
}
