import { Select2 } from '@/components/ui/select2';
import { useState } from 'react';
import {
  ArrowLeft,
  CalendarDays,
  ChevronRight,
  Clock3,
  RefreshCw,
  Search,
  SlidersHorizontal,
  Swords,
  Trophy,
} from 'lucide-react';
import { Link, useSearchParams } from 'react-router-dom';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/components/ui/dialog';
import { PageHeader, StatusBadge } from '@/components/shared';
import { TournamentMatchWorkflow } from '@/admin/components/tournament-workflow';
import { getTournamentBracket, getTournaments } from '@/services/venueService';
import { hasPermission } from '@/services/authz';
import { RemoteState, useRemote } from '@/components/shared/venue-api';

const pageSize = 20;
const order = { IN_PROGRESS: 0, SCHEDULED: 1, CREATED: 2, COMPLETED: 3, CANCELLED: 4 };
const statusMeta = {
  IN_PROGRESS: ["Đang thi đấu", "success"],
  SCHEDULED: ["Chờ thi đấu", "warning"],
  CREATED: ["Chưa xếp lịch", "warning"],
  COMPLETED: ["Đã hoàn tất", "neutral"],
  CANCELLED: ["Đã hủy", "destructive"],
};
const localDate = (value) =>
  value
    ? new Intl.DateTimeFormat("vi-VN", {
        dateStyle: "short",
        timeStyle: "short",
        timeZone: "Asia/Ho_Chi_Minh",
      }).format(new Date(value))
    : "Chưa xếp lịch";
const localDay = (value) =>
  value
    ? new Intl.DateTimeFormat("vi-VN", {
        day: "2-digit",
        month: "2-digit",
        timeZone: "Asia/Ho_Chi_Minh",
      }).format(new Date(value))
    : "";
const localTime = (value) =>
  value
    ? new Intl.DateTimeFormat("vi-VN", {
        hour: "2-digit",
        minute: "2-digit",
        timeZone: "Asia/Ho_Chi_Minh",
      }).format(new Date(value))
    : "";
const dayOf = (value) =>
  value ? new Intl.DateTimeFormat("en-CA", { timeZone: "Asia/Ho_Chi_Minh" }).format(new Date(value)) : "";

const matchesPath = "/admin/matches";
const emptyFilters = { status: "", day: "", keyword: "" };
const normalizeTournamentName = (value) =>
  value.toLocaleLowerCase("vi").normalize("NFD").replace(/\p{M}/gu, "").replace(/đ/g, "d").trim();

export default function MatchesPage() {
  if (!hasPermission(["VIEW_MATCHES", "MANAGE_MATCHES"])) {
    return (
      <p role="alert" className="p-6 text-destructive">
        Bạn không có quyền xem quản lý trận đấu.
      </p>
    );
  }
  return <MatchesWorkspace />;
}

function MatchesWorkspace() {
  const [params] = useSearchParams();
  const tournamentId = params.get("tournamentId");
  const [search, setSearch] = useState("");
  const tournaments = useRemote(getTournaments);
  const items = Array.isArray(tournaments.data) ? tournaments.data : [];
  const tournament = items.find((item) => String(item.id) === tournamentId);
  const query = normalizeTournamentName(search);
  const results = items.filter((item) => normalizeTournamentName(item.name ?? "").includes(query));

  return (
    <>
      <PageHeader
        title="Điều hành trận đấu"
        description={
          tournamentId
            ? "Theo dõi các cặp đấu và kết quả của giải."
            : "Chọn một giải để xem và điều hành các trận đấu."
        }
      />
      <RemoteState resource={tournaments} />
      {!tournaments.loading &&
        !tournaments.error &&
        (tournamentId ? (
          tournament ? (
            <TournamentMatches key={tournament.id} tournament={tournament} />
          ) : (
            <div className="flex flex-wrap items-center justify-between gap-3 rounded-xl border bg-card p-5">
              <p role="status" className="text-sm text-muted-foreground">
                Không tìm thấy giải đấu.
              </p>
              <BackToTournaments />
            </div>
          )
        ) : (
          <section aria-labelledby="match-tournaments-heading">
            <div className="mb-4 flex flex-wrap items-center justify-between gap-3">
              <h2 id="match-tournaments-heading" className="flex items-center gap-2 text-sm font-semibold">
                <Trophy className="size-4" aria-hidden="true" />
                Danh sách giải đấu
              </h2>
              <input
                type="search"
                aria-label="Tìm giải theo tên"
                placeholder="Tìm giải theo tên..."
                className="h-9 w-full rounded-xl border bg-card px-3 text-sm sm:w-64"
                value={search}
                onChange={(event) => setSearch(event.target.value)}
              />
            </div>
            {results.length > 0 ? (
              <ul className="grid gap-3 sm:grid-cols-2 xl:grid-cols-3">
                {results.map((item) => (
                  <li key={item.id} className="min-w-0">
                    <Link
                      to={{
                        pathname: matchesPath,
                        search: new URLSearchParams({ tournamentId: String(item.id) }).toString(),
                      }}
                      className="flex h-full min-h-18 items-center gap-3 rounded-2xl border bg-card p-4 text-sm font-semibold
                  transition-colors hover:border-primary/40 hover:bg-accent/30 focus-visible:outline-2 focus-visible:outline-ring"
                    >
                      <span className="grid size-10 shrink-0 place-items-center rounded-xl bg-accent text-accent-foreground">
                        <Trophy className="size-5" aria-hidden="true" />
                      </span>
                      <span className="min-w-0 flex-1 wrap-break-word">{item.name}</span>
                      <ChevronRight className="size-4 shrink-0 text-muted-foreground" aria-hidden="true" />
                    </Link>
                  </li>
                ))}
              </ul>
            ) : (
              <p
                role="status"
                className="rounded-xl border border-dashed bg-card p-8 text-center text-sm text-muted-foreground"
              >
                {items.length ? "Không tìm thấy giải đấu phù hợp." : "Chưa có giải đấu."}
              </p>
            )}
          </section>
        ))}
    </>
  );
}

function BackToTournaments() {
  return (
    <Button
      variant="outline"
      nativeButton={false}
      render={
        <Link to={matchesPath}>
          <ArrowLeft className="size-4" aria-hidden="true" />
          Quay lại danh sách giải
        </Link>
      }
    />
  );
}

function TournamentMatches({ tournament }) {
  const bracket = useRemote(() => getTournamentBracket(tournament.id), [tournament.id]);
  const { loading, error } = bracket;
  const [filters, setFilters] = useState(emptyFilters);
  const [updates, setUpdates] = useState({});
  const [page, setPage] = useState(1);
  const [selectedId, setSelectedId] = useState(null);
  const canManage = hasPermission("MANAGE_MATCHES");
  const rounds = Array.isArray(bracket.data) ? bracket.data : [];
  const allMatches = rounds.flatMap((round) =>
    (round.matches ?? []).map((match) => ({
      ...match,
      ...updates[match.id],
      tournamentId: tournament.id,
      tournamentName: tournament.name,
      roundName: round.name,
    }))
  );
  const selected = allMatches.find((match) => match.id === selectedId);
  const today = dayOf(new Date());
  const filtered = allMatches
    .filter((match) => {
      const searchable = [match.team1Name, match.team2Name, match.tournamentName, match.roundName]
        .filter(Boolean)
        .join(" ")
        .toLocaleLowerCase("vi");
      return (
        (!filters.status || match.status === filters.status) &&
        (!filters.day || dayOf(match.scheduledStartAt) === filters.day) &&
        (!filters.keyword || searchable.includes(filters.keyword.toLocaleLowerCase("vi")))
      );
    })
    .sort(
      (a, b) =>
        (order[a.status] ?? 9) - (order[b.status] ?? 9) ||
        (a.status === "SCHEDULED" && b.status === "SCHEDULED"
          ? (dayOf(a.scheduledStartAt) === today ? -1 : 1) - (dayOf(b.scheduledStartAt) === today ? -1 : 1)
          : 0) ||
        (Date.parse(a.scheduledStartAt || "") || Infinity) -
          (Date.parse(b.scheduledStartAt || "") || Infinity) ||
        a.id - b.id
    );
  const totalPages = Math.max(1, Math.ceil(filtered.length / pageSize)),
    currentPage = Math.min(page, totalPages),
    visible = filtered.slice((currentPage - 1) * pageSize, currentPage * pageSize);
  const change = (key, value) => {
    setFilters((current) => ({ ...current, [key]: value }));
    setPage(1);
  };
  const resetFilters = () => {
    setFilters(emptyFilters);
    setPage(1);
  };
  const reloadMatches = () => {
    setUpdates({});
    setSelectedId(null);
    bracket.reload();
  };
  const inProgressCount = filtered.filter((match) => match.status === "IN_PROGRESS").length;
  return (
    <>
      <div className="mb-5 flex flex-wrap items-center justify-between gap-3">
        <h2 className="min-w-0 wrap-break-word text-lg font-semibold">{tournament.name}</h2>
        <BackToTournaments />
      </div>
      <section
        className="mb-4 flex flex-wrap items-center justify-between gap-4 rounded-2xl border bg-card p-4 sm:p-5"
        aria-label="Tổng quan điều hành"
      >
        <div className="flex items-center gap-3">
          <span className="grid size-10 shrink-0 place-items-center rounded-xl bg-accent text-accent-foreground">
            <Swords className="size-5" />
          </span>
          <div>
            <h3 className="font-semibold">Quản lý trận đấu</h3>
            <p className="text-xs text-muted-foreground">
              Đang thi đấu trước · Trận chờ hôm nay được ưu tiên
            </p>
          </div>
        </div>
        <div className="flex items-center gap-2">
          <Button
            type="button"
            variant="ghost"
            size="icon-sm"
            aria-label="Tải lại danh sách trận đấu"
            title="Tải lại danh sách trận đấu"
            onClick={reloadMatches}
            disabled={loading}
          >
            <RefreshCw className="size-4" />
          </Button>
        </div>
      </section>
      <section className="mb-5 rounded-2xl border bg-card p-4 sm:p-5" aria-label="Bộ lọc trận đấu">
        <div className="mb-4 flex items-center justify-between gap-3">
          <h3 className="flex items-center gap-2 text-sm font-semibold">
            <SlidersHorizontal className="size-4" />
            Bộ lọc trận đấu
          </h3>
          <Button
            type="button"
            variant="ghost"
            size="sm"
            onClick={resetFilters}
            disabled={!filters.keyword && !filters.status && !filters.day}
          >
            Xóa bộ lọc
          </Button>
        </div>
        <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-[1.4fr_1fr_1fr]">
          <label className="grid gap-1 text-xs font-semibold">
            <span>Tên đội</span>
            <span className="relative">
              <Search className="pointer-events-none absolute left-3 top-3 size-4 text-muted-foreground" />
              <input
                className="h-10 w-full rounded-lg border bg-background pl-9 pr-3 text-sm font-normal"
                placeholder="Tìm tên đội thi đấu..."
                value={filters.keyword}
                onChange={(event) => change("keyword", event.target.value)}
              />
            </span>
          </label>
          <label className="grid gap-1 text-xs font-semibold">
            <span>Trạng thái</span>
            <Select2
              className="h-10 rounded-lg border bg-background px-3 text-sm font-normal"
              value={filters.status}
              onChange={(event) => change("status", event.target.value)}
            >
              <option value="">Tất cả trạng thái</option>
              {Object.entries(statusMeta).map(([value, [label]]) => (
                <option key={value} value={value}>
                  {label}
                </option>
              ))}
            </Select2>
          </label>
          <label className="grid gap-1 text-xs font-semibold">
            <span>Ngày thi đấu</span>
            <input
              className="h-10 rounded-lg border bg-background px-3 text-sm font-normal"
              type="date"
              value={filters.day}
              onChange={(event) => change("day", event.target.value)}
            />
          </label>
        </div>
      </section>
      <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
        <h3 className="flex items-center gap-2 text-sm font-semibold">
          <CalendarDays className="size-4" />
          Danh sách trận đấu
        </h3>
        {!loading && !error && (
          <p className="text-xs text-muted-foreground">
            {visible.length} trận trên trang · {inProgressCount} đang thi đấu
          </p>
        )}
      </div>
      {loading && (
        <p role="status" className="rounded-xl border bg-card p-5">
          Đang tải danh sách trận đấu…
        </p>
      )}
      {error && <RemoteState resource={{ ...bracket, reload: reloadMatches }} />}
      {!loading && !error && !filtered.length && (
        <p
          role="status"
          className="rounded-xl border border-dashed bg-card p-8 text-center text-muted-foreground"
        >
          Chưa có trận đấu phù hợp.
        </p>
      )}
      {!loading && visible.length > 0 && (
        <section className="grid gap-4 md:grid-cols-2" aria-label="Danh sách trận đấu">
          {visible.map((match) => {
            const [label, tone] = statusMeta[match.status] || [match.status || "Chưa xác định", "neutral"];
            const late =
              match.status === "SCHEDULED" &&
              match.scheduledStartAt &&
              new Date(match.scheduledStartAt) < new Date();
            const showScore = match.status === "IN_PROGRESS" || match.status === "COMPLETED";
            return (
              <button
                type="button"
                key={match.id}
                onClick={() => setSelectedId(match.id)}
                aria-label={`Mở điều hành trận ${match.matchNumber ?? match.id}: ${match.team1Name || "Chưa xác định"} - ${match.team2Name || "Chưa xác định"}`}
                className={`group min-w-0 overflow-hidden rounded-xl border bg-card p-3 text-left transition-colors hover:bg-muted/30 focus-visible:z-10 focus-visible:outline-2 focus-visible:outline-ring md:p-4 ${match.status === "IN_PROGRESS" ? "border-l-4 border-l-success" : ""}`}
              >
                <div className="flex items-start justify-between gap-3 text-xs">
                  <span className="min-w-0 truncate font-semibold">{match.roundName || "Vòng đấu"}</span>
                </div>
                <div className="mt-3 grid min-w-0 gap-3 md:grid-cols-[minmax(0,1fr)_128px]">
                  <div className="min-w-0 space-y-2">
                    {[match.team1Name, match.team2Name].map((team, index) => (
                      <div key={`${match.id}-${index}`} className="flex min-w-0 items-center gap-2">
                        <span
                          className={`grid size-6 shrink-0 place-items-center rounded-md text-xs font-bold ${index === 0 ? "bg-success/10 text-success" : "bg-info/10 text-info"}`}
                        >
                          {index + 1}
                        </span>
                        <span className="min-w-0 flex-1 truncate text-sm font-medium">
                          {team || "Chưa xác định đội"}
                        </span>
                        <span className="w-6 shrink-0 text-right font-mono text-sm font-semibold">
                          {showScore
                            ? index === 0
                              ? (match.team1Score ?? "—")
                              : (match.team2Score ?? "—")
                            : "—"}
                        </span>
                      </div>
                    ))}
                  </div>
                  <div className="flex min-w-0 flex-row flex-wrap items-center justify-between gap-2 overflow-hidden border-t pt-2 md:flex-col md:items-end md:justify-start md:border-l md:border-t-0 md:pl-3 md:pt-0">
                    <StatusBadge tone={tone} className="max-w-full text-[11px]">
                      {label}
                    </StatusBadge>
                    {late && <span className="text-[10px] font-medium text-warning-text">Trễ lịch</span>}
                    {match.scheduledStartAt ? (
                      <span className="text-right text-xs text-muted-foreground">
                        <strong className="block text-foreground">{localDay(match.scheduledStartAt)}</strong>
                        {localTime(match.scheduledStartAt)}
                      </span>
                    ) : (
                      <span className="text-xs font-medium text-muted-foreground">Chưa xếp lịch</span>
                    )}
                    <span className="w-full truncate text-right text-[11px] text-muted-foreground">
                      {match.courtName || "Chưa xếp sân"}
                    </span>
                  </div>
                </div>
                <span className="mt-3 flex items-center justify-end gap-1 border-t pt-2 text-[11px] font-semibold text-muted-foreground transition-colors group-hover:text-primary">
                  Mở điều hành trận đấu
                  <Swords className="size-3.5" />
                </span>
              </button>
            );
          })}
        </section>
      )}
      {!loading && filtered.length > pageSize && (
        <nav className="mt-4 flex flex-wrap items-center gap-3" aria-label="Phân trang trận đấu">
          <Button variant="outline" disabled={page === 1} onClick={() => setPage((value) => value - 1)}>
            Trang trước
          </Button>
          <span className="text-sm">
            Trang {currentPage} / {totalPages}
          </span>
          <Button
            variant="outline"
            disabled={page >= totalPages}
            onClick={() => setPage((value) => value + 1)}
          >
            Trang sau
          </Button>
        </nav>
      )}
      {selected && (
        <Dialog
          open
          onOpenChange={(open) => {
            if (!open) setSelectedId(null);
          }}
        >
          <DialogContent className="flex max-h-[90dvh] flex-col overflow-hidden p-0 sm:max-w-3xl">
            <header className="shrink-0 border-b bg-muted/20 p-5 sm:p-6">
              <div className="mb-1 flex items-center justify-between gap-3">
                <p className="text-xs font-semibold uppercase tracking-wide text-primary">
                  {selected.tournamentName} · {selected.roundName || "Vòng đấu"}
                </p>
                <span className="rounded-full border bg-background px-2.5 py-1 text-[11px] font-semibold">
                  {statusMeta[selected.status]?.[0] || selected.status}
                </span>
              </div>
              <DialogTitle className="text-lg">
                Điều hành trận đấu #{selected.matchNumber ?? selected.id}
              </DialogTitle>
              <DialogDescription className="sr-only">
                {selected.team1Name || "Đội 1"} và {selected.team2Name || "Đội 2"} · {selected.tournamentName}
              </DialogDescription>
              <div className="mt-4 grid grid-cols-[minmax(0,1fr)_auto_minmax(0,1fr)] items-center gap-3 rounded-xl border bg-card p-4">
                <div className="min-w-0 text-center">
                  <p className="truncate text-sm font-semibold sm:text-base">
                    {selected.team1Name || "Đội 1"}
                  </p>
                </div>
                <p className="whitespace-nowrap rounded-lg bg-muted px-3 py-1.5 font-mono text-lg font-bold">
                  {selected.team1Score ?? "—"} <span className="text-xs text-muted-foreground">:</span>{" "}
                  {selected.team2Score ?? "—"}
                </p>
                <div className="min-w-0 text-center">
                  <p className="truncate text-sm font-semibold sm:text-base">
                    {selected.team2Name || "Đội 2"}
                  </p>
                </div>
              </div>
              <div className="mt-3 flex flex-wrap gap-x-4 gap-y-1 text-xs text-muted-foreground">
                <span>
                  <Clock3 className="mr-1 inline size-3.5" />
                  {localDate(selected.scheduledStartAt)}
                </span>
                <span>{selected.courtName || "Chưa xếp sân"}</span>
              </div>
            </header>
            <div className="min-h-0 flex-1 space-y-4 overflow-y-auto p-4 sm:p-6">
              {canManage ? (
                <TournamentMatchWorkflow
                  key={selected.id}
                  matchId={selected.id}
                  team1Name={selected.team1Name}
                  team2Name={selected.team2Name}
                  canManage
                  onChanged={(latest) => {
                    setUpdates((current) => ({
                      ...current,
                      [selected.id]: {
                        status: latest.status,
                        team1Score: latest.score1,
                        team2Score: latest.score2,
                      },
                    }));
                  }}
                />
              ) : (
                <p role="status">Bạn chỉ có quyền xem thông tin trận đấu.</p>
              )}
            </div>
            <footer className="flex shrink-0 flex-wrap items-center justify-between gap-3 border-t bg-background p-4">
              <Link
                className="text-sm font-semibold text-primary underline"
                to={`/admin/tournaments/${selected.tournamentId}`}
              >
                Mở trang giải đấu và xếp sân
              </Link>
              <Button type="button" variant="outline" onClick={() => setSelectedId(null)}>
                Đóng
              </Button>
            </footer>
          </DialogContent>
        </Dialog>
      )}
    </>
  );
}
