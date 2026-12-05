import { useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { ChevronRight, Trophy } from 'lucide-react';
import { Input } from '@/components/ui/input';
import { RemoteState, useRemote } from '@/components/shared/venue-api';
import { tournamentService } from '@/services/tournamentService';
import { tournamentStates } from '@/services/tournament-workflow';
import { searchText } from '@/admin/components/admin-tournament-matches';
import TournamentDetailPage from './tournament-detail';

export default function MatchesPage() {
  const [query] = useSearchParams();
  const id = query.get('tournamentId');
  if (id === null) return <MatchTournamentList />;
  if (!/^[1-9]\d*$/.test(id) || Number(id) > 2147483647) return <div role="alert" className="space-y-2">
    <p>Mã giải đấu không hợp lệ.</p><Link to="/admin/matches">Quay lại danh sách giải</Link>
  </div>;
  return <TournamentDetailPage key={id} matchesTournamentId={Number(id)} />;
}

function MatchTournamentList() {
  const [keyword, setKeyword] = useState('');
  const resource = useRemote(tournamentService.list);
  const tournaments = resource.data?.filter(tournament => searchText(tournament.name).includes(searchText(keyword)));
  return <section className="space-y-5">
    <header className="space-y-1"><h1 className="text-2xl font-bold">Điều hành trận đấu</h1><p className="text-sm text-muted-foreground">Chọn giải để xem các trận đấu.</p></header>
    <Input className="max-w-sm" aria-label="Tìm giải theo tên" value={keyword} onChange={event => setKeyword(event.target.value)} placeholder="Tìm giải theo tên…" />
    <RemoteState resource={resource} />
    {tournaments?.length ? <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-3">
      {tournaments.map(tournament => <Link key={tournament.id} to={'?tournamentId=' + tournament.id}
        className="flex min-w-0 items-center gap-3 rounded-xl border bg-card p-4 hover:border-primary focus-visible:outline-2 focus-visible:outline-ring">
        <span className="rounded-lg bg-primary/10 p-2.5 text-primary"><Trophy size={20} aria-hidden="true" /></span>
        <span className="min-w-0 flex-1">
          <strong className="block truncate" title={tournament.name}>{tournament.name}</strong>
          <span className="block truncate text-sm text-muted-foreground">{[tournament.sportName, tournamentStates[tournament.status] || tournament.status].filter(Boolean).join(' · ')}</span>
        </span>
        <ChevronRight size={16} aria-hidden="true" />
      </Link>)}
    </div> : tournaments && <p className="rounded-xl border border-dashed p-8 text-center text-muted-foreground">{resource.data.length ? 'Không tìm thấy giải phù hợp.' : 'Chưa có giải đấu.'}</p>}
  </section>;
}
