import { useEffect, useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { ArrowRight, CalendarDays, Plus, Search, SlidersHorizontal, Trophy, Users } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { Progress } from '@/components/ui/progress';
import { PageHeader, StatusBadge, tournamentStatusMeta } from '@/components/shared';
import { SeasonPager } from '@/components/shared/season-ui';
import { getTournaments, apiError } from '@/services/venueService';
import { formatTournamentFee, tournamentStates } from '@/services/tournament-workflow';
import { cn } from '@/services/utils';
import { hasPermission } from '@/services/authz';
import { TournamentForm } from '@/admin/components/tournaments/tournament-form';

const order = { ongoing: 0, ONGOING: 0, registration: 1, UPCOMING: 1, draft: 2, finished: 3, COMPLETED: 3 };
const emptyFilters = { search: '', sport: '', status: '', format: '', from: '', to: '' };
const pageSize = 10;
const filterField = 'h-10 w-full rounded-lg border bg-background px-3 text-sm';
const formatLabels = { SINGLE_ELIMINATION: 'Loại trực tiếp', ROUND_ROBIN: 'Vòng tròn' };
const normalizeSearch = value => String(value ?? '').toLocaleLowerCase('vi')
    .normalize('NFD').replace(/\p{M}/gu, '').replace(/đ/g, 'd').trim();

export default function TournamentsPage() {
    const navigate = useNavigate();
    const [creating, setCreating] = useState(false);
    const [error, setError] = useState('');
    const [tourneyList, setTourneyList] = useState([]);
    const [loading, setLoading] = useState(true);
    const [filters, setFilters] = useState(emptyFilters);
    const [advancedOpen, setAdvancedOpen] = useState(false);
    const [page, setPage] = useState(1);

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

    const sports = new Map(tourneyList.map(t => [String(t.sportId), t.sportName || `Môn #${t.sportId}`]));
    const statuses = [...new Set(tourneyList.map(t => t.status).filter(Boolean))];
    const formats = [...new Set(tourneyList.map(t => t.bracketType).filter(Boolean))];
    const invalidDates = filters.from && filters.to && filters.from > filters.to;
    const terms = normalizeSearch(filters.search).split(/\s+/).filter(Boolean);
    const activeCount = Object.entries(filters).filter(([key, value]) => key !== 'search' && value).length;
    const change = key => event => {
        const { value } = event.target;
        setFilters(current => ({ ...current, [key]: value }));
        setPage(1);
    };
    const sorted = invalidDates ? [] : tourneyList.filter(t => {
        const searchable = normalizeSearch([t.name, t.venueName, t.sportName, `#${t.id}`].join(' '));
        const start = t.startDate?.slice(0, 10);
        const end = t.endDate?.slice(0, 10) || start;
        return terms.every(term => searchable.includes(term))
            && (!filters.sport || String(t.sportId) === filters.sport)
            && (!filters.status || t.status === filters.status)
            && (!filters.format || t.bracketType === filters.format)
            && (!filters.from || (end && end >= filters.from))
            && (!filters.to || (start && start <= filters.to));
    }).sort((a, b) => (order[a.status] ?? 2) - (order[b.status] ?? 2));
    const currentPage = Math.min(page, Math.max(1, Math.ceil(sorted.length / pageSize)));
    const visibleTournaments = sorted.slice((currentPage - 1) * pageSize, currentPage * pageSize);

    return (<>
      <PageHeader title="Giải đấu & Nhánh đấu (UC10)" description="Bảng tournaments · tournament_teams · tournament_rounds · matches (API tích hợp)">
        {hasPermission(['MANAGE_TOURNAMENTS']) && <Button onClick={() => setCreating(true)}>
          <Plus className="size-4"/> Tạo giải đấu
        </Button>}
      </PageHeader>
      {creating && <TournamentForm onCancel={() => setCreating(false)} onSaved={id => navigate(`/admin/tournaments/${id}`)} />}
      {error && <p role="alert" className="text-destructive">{error}</p>}
      {loading && <p role="status">Đang tải giải đấu…</p>}
      {!loading && !error && <section aria-label="Tìm giải đấu" className="mb-4 space-y-4 rounded-2xl border bg-card p-4">
        <div className="flex flex-wrap items-center gap-2">
          <div role="search" className="relative min-w-52 flex-1">
            <Search aria-hidden="true" className="pointer-events-none absolute left-3 top-3 size-4 text-muted-foreground" />
            <input type="search" aria-label="Tìm theo tên giải, mã hoặc địa điểm" placeholder="Tên giải, mã hoặc địa điểm…"
              className={`${filterField} pl-9`} value={filters.search} onChange={change('search')} />
          </div>
          <Button type="button" variant="outline" aria-expanded={advancedOpen} aria-controls="tournament-advanced-filters"
            onClick={() => setAdvancedOpen(value => !value)}>
            <SlidersHorizontal className="size-4" aria-hidden="true" /> Lọc nâng cao{activeCount > 0 && ` (${activeCount})`}
          </Button>
          {(filters.search || activeCount > 0) && <Button type="button" variant="ghost" onClick={() => { setFilters(emptyFilters); setPage(1); }}>Đặt lại</Button>}
        </div>
        <div id="tournament-advanced-filters" hidden={!advancedOpen}>
          <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-5">
            <label className="space-y-1 text-sm"><span>Môn thể thao</span>
              <select className={filterField} value={filters.sport} onChange={change('sport')}>
                <option value="">Tất cả môn</option>
                {[...sports].map(([id, name]) => <option key={id} value={id}>{name}</option>)}
              </select>
            </label>
            <label className="space-y-1 text-sm"><span>Trạng thái</span>
              <select className={filterField} value={filters.status} onChange={change('status')}>
                <option value="">Tất cả trạng thái</option>
                {statuses.map(status => <option key={status} value={status}>{tournamentStates[status] || status}</option>)}
              </select>
            </label>
            <label className="space-y-1 text-sm"><span>Thể thức</span>
              <select className={filterField} value={filters.format} onChange={change('format')}>
                <option value="">Tất cả thể thức</option>
                {formats.map(format => <option key={format} value={format}>{formatLabels[format] || format}</option>)}
              </select>
            </label>
            <label className="space-y-1 text-sm"><span>Diễn ra từ ngày</span>
              <input type="date" className={filterField} value={filters.from} onChange={change('from')} />
            </label>
            <label className="space-y-1 text-sm"><span>Đến ngày</span>
              <input type="date" className={filterField} value={filters.to} onChange={change('to')} />
            </label>
          </div>
        </div>
        {invalidDates
          ? <p role="alert" className="text-sm text-destructive">Ngày kết thúc bộ lọc phải từ ngày bắt đầu trở đi.</p>
          : <p role="status" className="text-sm text-muted-foreground">{sorted.length} / {tourneyList.length} giải đấu</p>}
      </section>}
      {!loading && !error && !invalidDates && sorted.length === 0 &&
        <p className="rounded-2xl border bg-card p-5 text-muted-foreground">{tourneyList.length ? 'Không tìm thấy giải phù hợp.' : 'Chưa có giải đấu.'}</p>}

      <section className="grid gap-4 md:grid-cols-2" aria-label="Danh sách giải đấu">
        {visibleTournaments.map((t) => {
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
      {!loading && !error && sorted.length > pageSize && (
        <SeasonPager total={sorted.length} page={currentPage} size={pageSize} onPage={setPage}
          label="Phân trang giải đấu" noun="giải đấu" />
      )}
    </>);
}
