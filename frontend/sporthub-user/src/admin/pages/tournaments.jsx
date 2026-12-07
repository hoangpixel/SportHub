import { Select2 } from '@/components/ui/select2';
import { lazy, Suspense, useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import {
  CalendarDays,
  Gamepad2,
  Pencil,
  Plus,
  Search,
  ShieldAlert,
  SlidersHorizontal,
  Trophy,
  Users,
  XCircle,
} from 'lucide-react';
import { Button } from '@/components/ui/button';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { Card, CardContent } from '@/components/ui/card';
import { Progress } from '@/components/ui/progress';
import { PageHeader, StatusBadge, tournamentStatusMeta } from '@/components/shared';
import { SeasonPager } from '@/components/shared/season-ui';
import { getTournaments, apiError, setTournamentStatus } from '@/services/venueService';
import { formatMatchDuration, tournamentStates } from '@/services/tournament-workflow';
import { cn } from '@/services/utils';
import { hasPermission } from '@/services/authz';
import { showConfirmAlert, showToast } from '@/services/toast';
import { TournamentForm } from '@/admin/components/tournaments/tournament-form';

const TournamentDetailPage = lazy(() => import("@/admin/pages/tournament-detail"));
const order = { ongoing: 0, ONGOING: 0, registration: 1, UPCOMING: 1, draft: 2, finished: 3, COMPLETED: 3 };
const emptyFilters = { search: "", sport: "", status: "", format: "", from: "", to: "" };
const pageSize = 10;
const filterField = "h-10 w-full rounded-lg border bg-background px-3 text-sm";
const formatLabels = { SINGLE_ELIMINATION: "Loại trực tiếp", ROUND_ROBIN: "Vòng tròn" };
const normalizeSearch = (value) =>
  String(value ?? "")
    .toLocaleLowerCase("vi")
    .normalize("NFD")
    .replace(/\p{M}/gu, "")
    .replace(/đ/g, "d")
    .trim();

export default function TournamentsPage() {
  const [creating, setCreating] = useState(false);
  const [error, setError] = useState("");
  const [tourneyList, setTourneyList] = useState([]);
  const [loading, setLoading] = useState(true);
  const [filters, setFilters] = useState(emptyFilters);
  const [advancedOpen, setAdvancedOpen] = useState(false);
  const [page, setPage] = useState(1);
  const [preview, setPreview] = useState(null);
  const [details, setDetails] = useState(null);
  const canManage = hasPermission("MANAGE_TOURNAMENTS");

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
    return () => {
      mounted = false;
    };
  }, []);

  const sports = new Map(tourneyList.map((t) => [String(t.sportId), t.sportName || `Môn #${t.sportId}`]));
  const statuses = [...new Set(tourneyList.map((t) => t.status).filter(Boolean))];
  const formats = [...new Set(tourneyList.map((t) => t.bracketType).filter(Boolean))];
  const invalidDates = filters.from && filters.to && filters.from > filters.to;
  const terms = normalizeSearch(filters.search).split(/\s+/).filter(Boolean);
  const activeCount = Object.entries(filters).filter(([key, value]) => key !== "search" && value).length;
  const change = (key) => (event) => {
    const { value } = event.target;
    setFilters((current) => ({ ...current, [key]: value }));
    setPage(1);
  };
  const sorted = invalidDates
    ? []
    : tourneyList
        .filter((t) => {
          const searchable = normalizeSearch([t.name, t.venueName, t.sportName, `#${t.id}`].join(" "));
          const start = t.startDate?.slice(0, 10);
          const end = t.endDate?.slice(0, 10) || start;
          return (
            terms.every((term) => searchable.includes(term)) &&
            (!filters.sport || String(t.sportId) === filters.sport) &&
            (!filters.status || t.status === filters.status) &&
            (!filters.format || t.bracketType === filters.format) &&
            (!filters.from || (end && end >= filters.from)) &&
            (!filters.to || (start && start <= filters.to))
          );
        })
        .sort((a, b) => (order[a.status] ?? 2) - (order[b.status] ?? 2));
  const currentPage = Math.min(page, Math.max(1, Math.ceil(sorted.length / pageSize)));
  const visibleTournaments = sorted.slice((currentPage - 1) * pageSize, currentPage * pageSize);

  const handleSaved = async () => {
    const message = creating === true ? "Đã tạo giải đấu." : "Đã lưu thay đổi.";
    setCreating(false);
    showToast(message, "success");
    try {
      setTourneyList(await getTournaments());
    } catch (failure) {
      showToast(`Đã lưu, nhưng chưa thể tải lại danh sách. ${apiError(failure)}`, "error");
    }
  };

  return (
    <>
      <PageHeader title="Giải đấu" description="Quản lý giải đấu, đăng ký đội và thể thức thi đấu.">
        {canManage && (
          <Button onClick={() => setCreating(true)}>
            <Plus className="size-4" /> Tạo giải đấu
          </Button>
        )}
      </PageHeader>
      {creating && (
        <TournamentForm
          tournament={creating === true ? undefined : creating}
          onCancel={() => setCreating(false)}
          onSaved={handleSaved}
        />
      )}
      {error && (
        <p role="alert" className="text-destructive">
          {error}
        </p>
      )}
      {loading && <p role="status">Đang tải giải đấu…</p>}
      {!loading && !error && (
        <section aria-label="Tìm giải đấu" className="mb-4 space-y-4 rounded-2xl border bg-card p-4">
          <div className="flex flex-wrap items-center gap-2">
            <div role="search" className="relative min-w-52 flex-1">
              <Search
                aria-hidden="true"
                className="pointer-events-none absolute left-3 top-3 size-4 text-muted-foreground"
              />
              <input
                type="search"
                aria-label="Tìm theo tên giải, mã hoặc địa điểm"
                placeholder="Tên giải, mã hoặc địa điểm…"
                className={`${filterField} pl-9`}
                value={filters.search}
                onChange={change("search")}
              />
            </div>
            <Button
              type="button"
              variant="outline"
              aria-expanded={advancedOpen}
              aria-controls="tournament-advanced-filters"
              onClick={() => setAdvancedOpen((value) => !value)}
            >
              <SlidersHorizontal className="size-4" aria-hidden="true" /> Lọc nâng cao
              {activeCount > 0 && ` (${activeCount})`}
            </Button>
            {(filters.search || activeCount > 0) && (
              <Button
                type="button"
                variant="ghost"
                onClick={() => {
                  setFilters(emptyFilters);
                  setPage(1);
                }}
              >
                Đặt lại
              </Button>
            )}
          </div>
          <div id="tournament-advanced-filters" hidden={!advancedOpen}>
            <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-5">
              <label className="space-y-1 text-sm">
                <span>Môn thể thao</span>
                <Select2 className={filterField} value={filters.sport} onChange={change("sport")}>
                  <option value="">Tất cả môn</option>
                  {[...sports].map(([id, name]) => (
                    <option key={id} value={id}>
                      {name}
                    </option>
                  ))}
                </Select2>
              </label>
              <label className="space-y-1 text-sm">
                <span>Trạng thái</span>
                <Select2 className={filterField} value={filters.status} onChange={change("status")}>
                  <option value="">Tất cả trạng thái</option>
                  {statuses.map((status) => (
                    <option key={status} value={status}>
                      {tournamentStates[status] || status}
                    </option>
                  ))}
                </Select2>
              </label>
              <label className="space-y-1 text-sm">
                <span>Thể thức</span>
                <Select2 className={filterField} value={filters.format} onChange={change("format")}>
                  <option value="">Tất cả thể thức</option>
                  {formats.map((format) => (
                    <option key={format} value={format}>
                      {formatLabels[format] || format}
                    </option>
                  ))}
                </Select2>
              </label>
              <label className="space-y-1 text-sm">
                <span>Diễn ra từ ngày</span>
                <input type="date" className={filterField} value={filters.from} onChange={change("from")} />
              </label>
              <label className="space-y-1 text-sm">
                <span>Đến ngày</span>
                <input type="date" className={filterField} value={filters.to} onChange={change("to")} />
              </label>
            </div>
          </div>
          {invalidDates ? (
            <p role="alert" className="text-sm text-destructive">
              Ngày kết thúc bộ lọc phải từ ngày bắt đầu trở đi.
            </p>
          ) : (
            <p role="status" className="text-sm text-muted-foreground">
              {sorted.length} / {tourneyList.length} giải đấu
            </p>
          )}
        </section>
      )}
      {!loading && !error && !invalidDates && sorted.length === 0 && (
        <p className="rounded-2xl border bg-card p-5 text-muted-foreground">
          {tourneyList.length ? "Không tìm thấy giải phù hợp." : "Chưa có giải đấu."}
        </p>
      )}

      <section className="grid gap-4 md:grid-cols-2 xl:grid-cols-3" aria-label="Danh sách giải đấu">
        {visibleTournaments.map((t) => {
          const meta = tournamentStatusMeta[t.status?.toLowerCase()] || {
            tone: "info",
            label: tournamentStates[t.status] || t.status,
          };
          const fill = t.maxTeams > 0 ? Math.round((t.approvedTeamsCount / t.maxTeams) * 100) : 0;
          const sportName = t.sportName || `Môn #${t.sportId}`;
          const venueName = t.venueName || "Chưa chọn địa điểm";

          const startDate = t.startDate
            ? String(t.startDate).slice(0, 10).split("-").reverse().join("/")
            : "--";
          const endDate = t.endDate ? String(t.endDate).slice(0, 10).split("-").reverse().join("/") : "--";

          const editable =
            canManage && ["DRAFT", "UPCOMING", "REGISTRATION_OPEN", "REGISTRATION_CLOSED"].includes(t.status);
          const editLabel = t.status === "DRAFT" ? "Chỉnh sửa" : "Sửa ảnh giải đấu";
          const cancelable =
            canManage && ["DRAFT", "UPCOMING", "REGISTRATION_OPEN", "REGISTRATION_CLOSED"].includes(t.status);
          return (
            <Card
              key={t.id}
              onClick={(event) => {
                if (!event.target.closest("a, button")) setDetails(t);
              }}
              className={cn(
                "cursor-pointer overflow-hidden rounded-2xl",
                (t.status === "ongoing" || t.status === "ONGOING") &&
                  "border-primary/40 ring-1 ring-primary/20"
              )}
            >
              <CardContent className="flex flex-col gap-4">
                <div className="flex items-start justify-between gap-3">
                  <div className="flex items-start gap-3">
                    <div
                      className={cn(
                        "flex size-11 shrink-0 items-center justify-center rounded-xl",
                        t.status === "ongoing" || t.status === "ONGOING"
                          ? "bg-primary text-primary-foreground"
                          : "bg-accent text-accent-foreground"
                      )}
                    >
                      <Trophy className="size-5" />
                    </div>
                    <div className="flex flex-col gap-0.5">
                      <button
                        type="button"
                        onClick={() => setDetails(t)}
                        className="text-left font-semibold leading-tight text-balance hover:underline"
                      >
                        {t.name}
                      </button>
                      <span className="text-xs text-muted-foreground">
                        {sportName} · {venueName} · {t.isRanked ? "Xếp hạng" : "Phong trào"}
                      </span>
                    </div>
                  </div>
                  <StatusBadge tone={meta.tone}>{meta.label}</StatusBadge>
                </div>

                <div className="space-y-2 text-xs">
                  <p className="flex items-start gap-2">
                    <CalendarDays className="mt-0.5 size-3.5 shrink-0 text-muted-foreground" />
                    <span>
                      <span className="block text-muted-foreground">Đăng ký</span>
                      <strong>
                        {t.registrationStart
                          ? String(t.registrationStart).slice(0, 10).split("-").reverse().join("/")
                          : "—"}
                        {" – "}
                        {t.registrationEnd
                          ? String(t.registrationEnd).slice(0, 10).split("-").reverse().join("/")
                          : "—"}
                      </strong>
                    </span>
                  </p>
                  <p className="flex items-start gap-2">
                    <CalendarDays className="mt-0.5 size-3.5 shrink-0 text-muted-foreground" />
                    <span>
                      <span className="block text-muted-foreground">Thi đấu</span>
                      <strong>
                        {startDate} – {endDate}
                      </strong>
                    </span>
                  </p>
                  <p className="flex items-start gap-2">
                    <ShieldAlert className="mt-0.5 size-3.5 shrink-0 text-muted-foreground" />
                    <span>
                      <span className="block text-muted-foreground">Địa điểm</span>
                      <strong>{venueName}</strong>
                      <span className="block text-muted-foreground">Sân mặc định chưa xác định</span>
                    </span>
                  </p>
                </div>

                <div className="flex flex-col gap-1.5">
                  <div className="flex items-center justify-between text-xs">
                    <span className="flex items-center gap-1 text-muted-foreground">
                      <Users className="size-3.5" /> Đội đã duyệt
                    </span>
                    <span className="font-mono font-medium">
                      {t.approvedTeamsCount}/{t.maxTeams}
                    </span>
                  </div>
                  <Progress value={fill} />
                  <p className="text-xs text-muted-foreground">
                    {t.registeredTeamsCount} hồ sơ · {Math.max(0, t.maxTeams - t.approvedTeamsCount)} chỗ còn
                    lại
                  </p>
                </div>

                <div className="flex items-center justify-between gap-3 border-t pt-3">
                  <div className="text-xs text-muted-foreground">
                    <p>{t.registeredTeamsCount ?? 0} đội đăng ký</p>
                    <p>{formatMatchDuration(t.matchDurationMinutes)}</p>
                  </div>
                  <div className="flex flex-wrap justify-end gap-1">
                    <Button
                      variant="ghost"
                      size="icon-sm"
                      nativeButton={false}
                      render={
                        <Link to={`/admin/matches?tournamentId=${t.id}`}>
                          <Gamepad2 className="size-4" />
                        </Link>
                      }
                      title="Điều hành trận đấu"
                      aria-label="Điều hành trận đấu"
                    />
                    {editable && (
                      <Button
                        variant="ghost"
                        size="icon-sm"
                        onClick={() => setCreating(t)}
                        title={editLabel}
                        aria-label={editLabel}
                      >
                        <Pencil className="size-4" />
                      </Button>
                    )}
                    <Button
                      variant="ghost"
                      size="icon-sm"
                      onClick={() => setPreview(t)}
                      title="Xem trước thể thức"
                      aria-label="Xem trước thể thức"
                    >
                      <ShieldAlert className="size-4" />
                    </Button>
                    {cancelable && (
                      <Button
                        variant="ghost"
                        size="icon-sm"
                        className="text-destructive"
                        title="Hủy giải đấu"
                        aria-label="Hủy giải đấu"
                        onClick={async () => {
                          if (await showConfirmAlert("Hủy giải đấu?", `Bạn sắp hủy giải “${t.name}”.`)) {
                            try {
                              await setTournamentStatus(t.id, "CANCELLED", "Hủy từ trang quản lý giải đấu");
                              showToast("Đã hủy giải đấu.", "success");
                              setTourneyList((items) =>
                                items.map((item) =>
                                  item.id === t.id ? { ...item, status: "CANCELLED" } : item
                                )
                              );
                            } catch (failure) {
                              showToast(apiError(failure), "error");
                            }
                          }
                        }}
                      >
                        <XCircle className="size-4" />
                      </Button>
                    )}
                  </div>
                </div>
              </CardContent>
            </Card>
          );
        })}
      </section>
      {details && (
        <Dialog
          open
          onOpenChange={(open) => {
            if (!open) setDetails(null);
          }}
        >
          <DialogContent className="flex w-[min(94vw,80rem)] max-h-[92dvh] max-w-none flex-col gap-0 overflow-clip p-0 sm:w-[min(90vw,80rem)] sm:max-w-none">
            <DialogHeader className="shrink-0 border-b p-5 pr-14 sm:p-6 sm:pr-14">
              <DialogTitle>{details.name}</DialogTitle>
              <DialogDescription>
                {details.sportName || `Môn #${details.sportId}`}
                {" · "}
                {tournamentStatusMeta[details.status?.toLowerCase()]?.label ||
                  tournamentStates[details.status] ||
                  details.status}
              </DialogDescription>
              <p className="text-xs text-muted-foreground">
                Theo dõi thông tin, đội tham dự, nhánh đấu và kết quả giải.
              </p>
            </DialogHeader>
            <div className="min-h-0 flex-1 overflow-y-auto px-4 pb-4 sm:px-6 sm:pb-6">
              <Suspense
                fallback={
                  <p role="status" className="py-20 text-center text-muted-foreground">
                    Đang mở chi tiết giải đấu…
                  </p>
                }
              >
                <TournamentDetailPage
                  embedded
                  tournamentId={details.id}
                  onClose={() => setDetails(null)}
                  onDeleted={(id) => {
                    setDetails(null);
                    setTourneyList((items) => items.filter((item) => item.id !== id));
                  }}
                />
              </Suspense>
            </div>
            <DialogFooter className="mx-0 mb-0 mt-0 shrink-0 border-t p-3 sm:flex-row">
              <Button variant="outline" onClick={() => setDetails(null)}>
                Đóng
              </Button>
            </DialogFooter>
          </DialogContent>
        </Dialog>
      )}
      {preview && (
        <Dialog
          open
          onOpenChange={(open) => {
            if (!open) setPreview(null);
          }}
        >
          <DialogContent className="sm:max-w-lg">
            <DialogHeader>
              <DialogTitle>Xem trước thể thức</DialogTitle>
              <DialogDescription>
                {preview.name} · Dữ liệu xem trước, không ghi vào hệ thống.
              </DialogDescription>
            </DialogHeader>
            <dl className="grid gap-3 sm:grid-cols-2">
              <div>
                <dt className="text-xs text-muted-foreground">Thể thức</dt>
                <dd className="font-semibold">
                  {formatLabels[preview.bracketType] || preview.bracketType || "Chưa xác định"}
                </dd>
              </div>
              <div>
                <dt className="text-xs text-muted-foreground">Đội tối đa</dt>
                <dd className="font-semibold">{preview.maxTeams ?? "—"}</dd>
              </div>
              <div>
                <dt className="text-xs text-muted-foreground">Thời lượng trận</dt>
                <dd className="font-semibold">{formatMatchDuration(preview.matchDurationMinutes)}</dd>
              </div>
              <div>
                <dt className="text-xs text-muted-foreground">Số trận đã tạo</dt>
                <dd className="font-semibold">{preview.matchesCount ?? "—"}</dd>
              </div>
            </dl>
          </DialogContent>
        </Dialog>
      )}
      {!loading && !error && sorted.length > pageSize && (
        <SeasonPager
          total={sorted.length}
          page={currentPage}
          size={pageSize}
          onPage={setPage}
          label="Phân trang giải đấu"
          noun="giải đấu"
        />
      )}
    </>
  );
}
