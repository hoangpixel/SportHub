import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { ArrowRight, CalendarDays, Plus, Trophy, Users } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { Progress } from '@/components/ui/progress';
import { PageHeader, StatusBadge, tournamentStatusMeta } from '@/components/shared';
import { findSport, findUser, findVenue, formatCompactVND, tournaments as mockTournaments } from '@/services/mock-data';
import { getTournaments } from '@/services/venueService';
import { cn } from '@/services/utils';

const order = { ongoing: 0, ONGOING: 0, registration: 1, UPCOMING: 1, draft: 2, finished: 3, COMPLETED: 3 };

export default function TournamentsPage() {
    const [tourneyList, setTourneyList] = useState([]);
    const [loading, setLoading] = useState(true);

    useEffect(() => {
        let mounted = true;
        async function load() {
            try {
                const apiData = await getTournaments();
                if (mounted && apiData && apiData.length > 0) {
                    setTourneyList(apiData);
                } else if (mounted) {
                    setTourneyList(mockTournaments);
                }
            } catch {
                if (mounted) setTourneyList(mockTournaments);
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
        <Button>
          <Plus className="size-4"/> Tạo giải đấu
        </Button>
      </PageHeader>

      <section className="grid gap-4 md:grid-cols-2" aria-label="Danh sách giải đấu">
        {sorted.map((t) => {
            const meta = tournamentStatusMeta[t.status?.toLowerCase()] || { tone: 'info', label: t.status || 'Sắp diễn ra' };
            const maxTeams = t.maxTeams || 8;
            const regTeams = t.registeredTeamsCount ?? t.registeredTeams ?? 0;
            const fill = Math.round((regTeams / maxTeams) * 100);
            const sportName = t.sportName || findSport(t.sportId)?.name || 'Thể thao';
            const venueName = t.venueName || findVenue(t.venueId)?.name || 'Sân thể thao SportHub';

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
                        {sportName} · {t.bracketType || t.format || 'Loại trực tiếp'} · {venueName}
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
                    <span className="font-mono font-medium">{formatCompactVND(t.entryFee || 0)}</span>
                  </div>
                  <div className="flex flex-col">
                    <span className="text-xs text-muted-foreground">Trận đấu</span>
                    <span className="font-mono font-semibold text-primary">{t.matchesCount ?? 7} trận</span>
                  </div>
                </div>

                <div className="flex flex-col gap-1.5">
                  <div className="flex items-center justify-between text-xs">
                    <span className="flex items-center gap-1 text-muted-foreground">
                      <Users className="size-3.5"/> Đội tham dự
                    </span>
                    <span className="font-mono font-medium">
                      {regTeams}/{maxTeams}
                    </span>
                  </div>
                  <Progress value={fill}/>
                </div>

                <div className="flex items-center justify-between border-t pt-3">
                  <span className="text-xs text-muted-foreground">
                    Thể thức: <span className="font-medium text-foreground">{t.bracketType || 'Single Elimination (8 đội)'}</span>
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
