import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { CalendarDays, Eye, Search, ShieldCheck, SlidersHorizontal, UserRoundPlus } from 'lucide-react';
import { PageHeader } from '@/components/shared';
import { RemoteState, useRemote } from '@/components/shared/venue-api';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { OpenPlayParticipants } from '@/admin/components/bookings/open-play-participants';
import {
  closeOpenPlay,
  getManagedOpenPlay,
  getManagedOpenPlayCourts,
  listManagedOpenPlay,
} from '@/services/openPlayService';
import { apiError } from '@/services/venueService';
import { hasRole } from '@/services/authz';

const states = {
  OPEN: "Đang nhận người",
  FULL: "Đã đầy",
  EXPIRED: "Hết hạn đăng ký",
  ENDED: "Đã kết thúc",
  CLOSED: "Đã đóng",
  CANCELLED: "Booking đã hủy",
  UNAVAILABLE: "Booking mất hiệu lực",
};
const empty = { keyword: "", courtId: "", sportId: "", day: "", status: "" };
const control = "h-10 w-full rounded-xl border border-input bg-background px-3 text-sm font-normal";
const columns = ["Buổi chơi", "Sân / Chủ kèo", "Ngày giờ", "Số người", "Còn lại", "Trạng thái", "Thao tác"];
const timeRange = (item) =>
  `${item.startsAt.slice(0, 10).split("-").reverse().join("/")} · ${item.startsAt.slice(11, 16)}–${item.endsAt.slice(11, 16)}`;

function bookingDetailsUrl(session) {
  const date = session.startsAt.slice(0, 10);
  const params = new URLSearchParams({
    bookingId: session.id,
    venueId: session.venue.id,
    type: "OPEN_PLAY",
    from: date,
    to: date,
  });
  return `/admin/bookings?${params}`;
}

export default function AdminOpenPlayPage() {
  const [filters, setFilters] = useState(empty);
  const [keyword, setKeyword] = useState("");
  const [page, setPage] = useState(1);
  const [selected, setSelected] = useState(null);
  const [reason, setReason] = useState("");
  const [pending, setPending] = useState(false);
  const [error, setError] = useState("");
  const resource = useRemote(
    () =>
      listManagedOpenPlay({
        ...Object.fromEntries(Object.entries(filters).filter(([, value]) => value !== "")),
        page,
      }),
    [page, filters]
  );
  const courtResource = useRemote(getManagedOpenPlayCourts);
  const courts = courtResource.data ?? [];
  const sports = [...new Map(courts.map((court) => [court.sportId, court.sportName]))];
  const rows = resource.data?.items ?? [];
  const detail = useRemote(() => (selected == null ? null : getManagedOpenPlay(selected)), [selected]);
  const session = detail.data?.id === selected ? detail.data : null;
  const canClose = hasRole(["ADMIN", "OWNER"]);

  useEffect(() => {
    if (keyword.trim() === filters.keyword) return;
    const timer = setTimeout(() => {
      setFilters((previous) => ({ ...previous, keyword: keyword.trim() }));
      setPage(1);
    }, 300);
    return () => clearTimeout(timer);
  }, [keyword, filters.keyword]);

  function change(field, value) {
    setFilters((previous) => ({
      ...previous,
      [field]: value,
      ...(field === "sportId" ? { courtId: "" } : {}),
    }));
    setPage(1);
  }

  function refresh() {
    resource.reload();
    detail.reload();
  }

  async function close(event) {
    event.preventDefault();
    if (pending || !reason.trim() || !session) return;
    setPending(true);
    setError("");
    try {
      await closeOpenPlay(session.id, reason.trim());
      setReason("");
      refresh();
    } catch (failure) {
      setError(apiError(failure));
    } finally {
      setPending(false);
    }
  }

  return (
    <div className="space-y-5">
      <PageHeader
        title="Quản lý Open Play"
        description="Theo dõi buổi chơi, số chỗ và người tham gia tại các sân trong phạm vi quản lý."
      />
      <div className="flex flex-wrap items-center gap-3 rounded-2xl border border-border bg-card px-5 py-4">
        <span className="grid size-11 place-items-center rounded-xl bg-muted">
          <UserRoundPlus className="size-5" aria-hidden="true" />
        </span>
        <div>
          <strong>{resource.data ? `${resource.data.totalItems} kèo Open Play` : "Open Play"}</strong>
          <p className="text-xs text-muted-foreground">Danh sách theo bộ lọc hiện tại</p>
        </div>
        <span className="flex items-center gap-2 text-xs text-muted-foreground sm:ml-auto">
          <ShieldCheck className="size-4" aria-hidden="true" />
          Dữ liệu theo quyền quản lý
        </span>
      </div>
      <section
        className="space-y-3 rounded-2xl border border-border bg-card p-4"
        aria-label="Bộ lọc Open Play"
      >
        <div className="flex items-center justify-between">
          <h2 className="flex items-center gap-2 text-sm font-semibold">
            <SlidersHorizontal className="size-4" aria-hidden="true" />
            Bộ lọc
          </h2>
          <Button
            variant="ghost"
            size="sm"
            onClick={() => {
              setKeyword("");
              setFilters(empty);
              setPage(1);
            }}
          >
            Xóa bộ lọc
          </Button>
        </div>
        <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-[1.2fr_1.4fr_1fr_1fr_1fr]">
          <label className="grid min-w-0 gap-1.5 text-xs font-medium">
            Tìm kiếm
            <span className="relative">
              <Search
                className="pointer-events-none absolute top-3 left-3 size-4 text-muted-foreground"
                aria-hidden="true"
              />
              <input
                className={control + " pl-9"}
                value={keyword}
                maxLength={150}
                onChange={(event) => setKeyword(event.target.value)}
                placeholder="Tên kèo hoặc chủ kèo"
              />
            </span>
          </label>
          <label className="grid min-w-0 gap-1.5 text-xs font-medium">
            Sân
            <select
              className={control}
              value={filters.courtId}
              onChange={(event) => change("courtId", event.target.value)}
            >
              <option value="">Tất cả sân</option>
              {courts
                .filter((court) => !filters.sportId || String(court.sportId) === filters.sportId)
                .map((court) => (
                  <option key={court.id} value={court.id}>
                    {court.venueName} · {court.name}
                  </option>
                ))}
            </select>
          </label>
          <label className="grid min-w-0 gap-1.5 text-xs font-medium">
            Môn thể thao
            <select
              className={control}
              value={filters.sportId}
              onChange={(event) => change("sportId", event.target.value)}
            >
              <option value="">Tất cả môn</option>
              {sports.map(([id, name]) => (
                <option key={id} value={id}>
                  {name}
                </option>
              ))}
            </select>
          </label>
          <label className="grid min-w-0 gap-1.5 text-xs font-medium">
            Ngày chơi
            <input
              className={control}
              type="date"
              value={filters.day}
              onChange={(event) => change("day", event.target.value)}
            />
          </label>
          <label className="grid min-w-0 gap-1.5 text-xs font-medium">
            Trạng thái kèo
            <select
              className={control}
              value={filters.status}
              onChange={(event) => change("status", event.target.value)}
            >
              <option value="">Tất cả trạng thái</option>
              {Object.entries(states).map(([id, name]) => (
                <option key={id} value={id}>
                  {name}
                </option>
              ))}
            </select>
          </label>
        </div>
        {courtResource.error && <RemoteState resource={courtResource} />}
      </section>
      <section
        className="overflow-hidden rounded-2xl border border-border bg-card"
        aria-label="Danh sách Open Play"
        aria-busy={resource.loading}
      >
        <div className="flex flex-wrap justify-between gap-2 border-b border-border px-4 py-4">
          <h2 className="flex items-center gap-2 text-sm font-semibold">
            <CalendarDays className="size-4" aria-hidden="true" />
            Danh sách kèo
          </h2>
          <span className="text-xs text-muted-foreground">Giờ Việt Nam · UTC+7</span>
        </div>
        {(resource.loading || resource.error) && (
          <div className="px-4">
            <RemoteState resource={resource} />
          </div>
        )}
        {resource.data && !rows.length && (
          <p className="px-4 py-6 text-sm text-muted-foreground">Không có kèo phù hợp.</p>
        )}
        {rows.length > 0 && (
          <div className="overflow-x-auto" tabIndex={0} role="region" aria-label="Bảng kèo Open Play">
            <table className="w-full min-w-[810px] text-left text-sm">
              <thead className="border-b border-border bg-muted/30">
                <tr>
                  {columns.map((name) => (
                    <th key={name} scope="col" className="px-4 py-3 text-xs font-medium">
                      {name}
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody>
                {rows.map((item) => (
                  <tr key={item.id} className="border-b border-border last:border-0 hover:bg-muted/25">
                    <td className="w-[27%] px-4 py-3">
                      <strong className="break-words">{item.title}</strong>
                      <small className="block text-muted-foreground">
                        {item.sport.name} · {item.level}
                      </small>
                    </td>
                    <td className="px-4 py-3">
                      <strong className="block">{item.court.name}</strong>
                      <small className="block text-muted-foreground">{item.venue.name}</small>
                      <small className="block text-muted-foreground">{item.host.name}</small>
                    </td>
                    <td className="whitespace-nowrap px-4 py-3 text-xs">{timeRange(item)}</td>
                    <td className="whitespace-nowrap px-4 py-3">
                      <strong>{item.participantCount}</strong> / {item.maxPlayers}
                    </td>
                    <td className="whitespace-nowrap px-4 py-3">
                      <span className="rounded-md bg-muted px-2 py-1 text-xs">{item.availableSlots} chỗ</span>
                    </td>
                    <td className="whitespace-nowrap px-4 py-3">
                      <span
                        className={`inline-flex items-center gap-1.5 rounded-full border px-2 py-0.5 text-xs ${item.effectiveStatus === "OPEN" ? "border-success/20 bg-success/10 text-success" : "border-border bg-muted text-muted-foreground"}`}
                      >
                        <span className="size-1.5 rounded-full bg-current" aria-hidden="true" />
                        {states[item.effectiveStatus]}
                      </span>
                    </td>
                    <td className="px-4 py-3">
                      <Button
                        variant="outline"
                        size="sm"
                        aria-label={`Chi tiết ${item.title}`}
                        onClick={() => {
                          setSelected(item.id);
                          setReason("");
                          setError("");
                        }}
                      >
                        <Eye className="size-4" aria-hidden="true" />
                        Chi tiết
                      </Button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
        {resource.data?.totalPages > 1 && (
          <div className="flex items-center justify-end gap-2 border-t border-border px-4 py-3">
            <Button variant="outline" disabled={page === 1} onClick={() => setPage(page - 1)}>
              Trang trước
            </Button>
            <span>
              {page} / {resource.data.totalPages}
            </span>
            <Button
              variant="outline"
              disabled={page >= resource.data.totalPages}
              onClick={() => setPage(page + 1)}
            >
              Trang sau
            </Button>
          </div>
        )}
      </section>
      {selected != null && (
        <Dialog
          open
          onOpenChange={(open) => {
            if (!open && !pending) setSelected(null);
          }}
        >
          <DialogContent className="max-h-[90dvh] overflow-y-auto sm:max-w-2xl">
            <DialogHeader>
              <DialogTitle>{session?.title ?? "Chi tiết Open Play"}</DialogTitle>
              <DialogDescription>Thông tin buổi chơi và người tham gia · Giờ Việt Nam</DialogDescription>
            </DialogHeader>
            <RemoteState resource={detail} />
            {session && (
              <div className="min-w-0 space-y-4">
                <div className="flex flex-wrap gap-3">
                  <Link className="underline" to={bookingDetailsUrl(session)}>
                    Booking {session.bookingCode}
                  </Link>
                  <Link className="underline" to={`/open-play/${session.id}`}>
                    Xem kèo
                  </Link>
                </div>
                <p className="text-sm">
                  {session.startsAt.replace("T", " ").slice(0, 16)} – {session.endsAt.slice(11, 16)}
                  {" · "}
                  {session.sport.name}
                </p>
                <p className="text-sm">
                  Còn {session.availableSlots} chỗ
                  {session.existingGroupSize != null && ` · Nhóm có sẵn ${session.existingGroupSize} người`}
                </p>
                <OpenPlayParticipants
                  key={session.id}
                  bookingId={session.id}
                  hostId={session.host.id}
                  onChanged={refresh}
                  canAdd={session.effectiveStatus === "OPEN"}
                  canRemove={
                    session.bookingStatus === "CONFIRMED" &&
                    !session.closedAt &&
                    Date.parse(`${session.startsAt}+07:00`) > Date.now() &&
                    (!session.joinDeadline || Date.parse(`${session.joinDeadline}+07:00`) > Date.now())
                  }
                />
                {session.closedAt ? (
                  <p className="break-words text-sm">Lý do đóng kèo: {session.closedReason}</p>
                ) : (
                  canClose && (
                    <form onSubmit={close} className="space-y-2">
                      <label className="grid gap-1 text-sm">
                        Lý do đóng kèo
                        <textarea
                          required
                          maxLength={500}
                          value={reason}
                          className="rounded-lg border border-input bg-background p-2"
                          onChange={(event) => setReason(event.target.value)}
                        />
                      </label>
                      <Button variant="destructive" disabled={pending || !reason.trim()}>
                        Đóng kèo
                      </Button>
                    </form>
                  )
                )}
                {error && (
                  <p role="alert" className="text-sm text-destructive">
                    {error}
                  </p>
                )}
              </div>
            )}
          </DialogContent>
        </Dialog>
      )}
    </div>
  );
}
