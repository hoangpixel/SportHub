import { useEffect, useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { ArrowRight, CalendarDays, Plus, Trophy, Users } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { Progress } from '@/components/ui/progress';
import { PageHeader, StatusBadge, tournamentStatusMeta } from '@/components/shared';
import { getTournaments, apiError } from '@/services/venueService';
import { formatTournamentFee, tournamentStates } from '@/services/tournament-workflow';
import { cn } from '@/services/utils';
import { hasPermission } from '@/services/authz';
import { TournamentForm } from '@/admin/components/tournaments/tournament-form';

const order = { ongoing: 0, ONGOING: 0, registration: 1, UPCOMING: 1, draft: 2, finished: 3, COMPLETED: 3 };

export default function TournamentsPage() {
    const navigate = useNavigate();
    const [creating, setCreating] = useState(false);
    const [error, setError] = useState('');
    const [tourneyList, setTourneyList] = useState([]);
    const [loading, setLoading] = useState(true);

    useEffect(() => {
        let mounted = true;
        async function load() {
            try {
                const apiData = await getTournaments();
                if (mounted) setTourneyList(apiData);
            } catch (failure) {
                if (mounted) setError(apiError(failure));
            } finally {
                if (mounted) setLoading(false);
            }
        }
        load();
        return () => { mounted = false; };
    }, []);

    const sorted = tourneyList.slice().sort((a, b) => (order[a.status] ?? 2) - (order[b.status] ?? 2));

    return (<>
      <PageHeader title="Giải đấu & Nhánh đấu (UC10)" description="Bảng tournaments · tournament_teams · tournament_rounds · matches (API tích hợp)">
        {hasPermission(['MANAGE_TOURNAMENTS']) && <Button onClick={() => setCreating(true)}>
          <Plus className="size-4"/> Tạo giải đấu
        </Button>}
      </PageHeader>
      {creating && <TournamentForm onCancel={() => setCreating(false)} onSaved={id => navigate(`/admin/tournaments/${id}`)} />}
      {error && <p role="alert" className="text-destructive">{error}</p>}
      {loading && <p role="status">Đang tải giải đấu…</p>}
      {!loading && !error && sorted.length === 0 && <p>Chưa có giải đấu.</p>}

      <section className="grid gap-4 md:grid-cols-2" aria-label="Danh sách giải đấu">
        {sorted.map((t) => {
            const meta = tournamentStatusMeta[t.status?.toLowerCase()] || { tone: 'info', label: tournamentStates[t.status] || t.status };
            const fill = t.maxTeams > 0 ? Math.round((t.approvedTeamsCount / t.maxTeams) * 100) : 0;
            const sportName = t.sportName || `Môn #${t.sportId}`;
            const venueName = t.venueName || 'Chưa chọn địa điểm';

            const startDate = t.startDate ? String(t.startDate).slice(0, 10).split('-').reverse().join('/') : '--';
            const endDate = t.endDate ? String(t.endDate).slice(0, 10).split('-').reverse().join('/') : '--';

            return (<Card key={t.id} className={cn((t.status === 'ongoing' || t.status === 'ONGOING') && 'border-primary/40 ring-1 ring-primary/20')}>
              <CardContent className="flex flex-col gap-4">
                <div className="flex items-start justify-between gap-3">
                  <div className="flex items-start gap-3">
                    <div className={cn('flex size-11 shrink-0 items-center justify-center rounded-lg', (t.status === 'ongoing' || t.status === 'ONGOING') ? 'bg-primary text-primary-foreground' : 'bg-accent text-accent-foreground')}>
                      <Trophy className="size-5"/>
                    </div>
                    <div className="flex flex-col gap-0.5">
                      <Link to={`/admin/tournaments/${t.id}`} className="font-semibold leading-tight text-balance hover:underline">
                        {t.name}
                      </Link>
                      <span className="text-xs text-muted-foreground">
                        {sportName} · {venueName}
                      </span>
                    </div>
                  </div>
                  <StatusBadge tone={meta.tone}>{meta.label}</StatusBadge>
                </div>

                <div className="grid grid-cols-3 gap-3 text-sm">
                  <div className="flex flex-col">
                    <span className="text-xs text-muted-foreground">Thời gian</span>
                    <span className="flex items-center gap-1 font-mono text-xs font-medium">
                      <CalendarDays className="size-3.5 text-muted-foreground"/>
                      {startDate} – {endDate}
                    </span>
                  </div>
                  <div className="flex flex-col">
                    <span className="text-xs text-muted-foreground">Lệ phí</span>
                    <span className="font-mono font-medium">{formatTournamentFee(t.entryFee)}</span>
                  </div>
                  <div className="flex flex-col">
                    <span className="text-xs text-muted-foreground">Trận đấu</span>
                    <span className="font-mono font-semibold text-primary">{t.matchesCount} trận</span>
                  </div>
                </div>

                <div className="flex flex-col gap-1.5">
                  <div className="flex items-center justify-between text-xs">
                    <span className="flex items-center gap-1 text-muted-foreground">
                      <Users className="size-3.5"/> Đội đã duyệt
                    </span>
                    <span className="font-mono font-medium">
                      {t.approvedTeamsCount}/{t.maxTeams}
                    </span>
                  </div>
                  <Progress value={fill}/>
                  <p className="text-xs text-muted-foreground">{t.registeredTeamsCount} hồ sơ · {Math.max(0, t.maxTeams - t.approvedTeamsCount)} chỗ còn lại</p>
                </div>

                <div className="flex items-center justify-between border-t pt-3">
                  <span className="text-xs text-muted-foreground">
                    Thể thức: <span className="font-medium text-foreground">{t.bracketType || 'Chưa xác định'}</span>
                  </span>
                  <Button variant="ghost" size="sm" nativeButton={false} render={<Link to={`/admin/tournaments/${t.id}`}/>}>
                    Chi tiết & Nhánh đấu <ArrowRight className="size-4"/>
                  </Button>
                </div>
              </CardContent>
            </Card>);
        })}
      </section>
    </>);
}
