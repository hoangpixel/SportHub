import { Select2 } from '@/components/ui/select2';
import { useEffect, useRef, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import {
  ArrowLeft,
  ArrowUpRight,
  CalendarClock,
  CalendarDays,
  ChevronLeft,
  ChevronRight,
  Clock,
  MapPin,
  MessageSquareText,
  RefreshCw,
  Search,
  Ticket,
  X,
} from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardHeader } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Textarea } from '@/components/ui/textarea';
import { BookingHistoryDate } from '@/components/shared/booking-history-date';
import { RecurringQuote } from '@/components/shared/recurring-selection';
import { GroupSessions } from '@/components/shared/recurring-group-sessions';
import { recurringApi } from '@/services/recurringBookingService';
import { getCourt } from '@/services/venueService';
import {
  recurringSlots,
  recurringWeekdays,
  recurringDate,
  recurringMoney,
} from '@/services/recurring-selection.mjs';
import { shiftVenueDate } from '@/services/court-contract.mjs';

const PAGE_SIZE = 10;
const labels = {
  REQUESTED: "Chờ chủ sân phản hồi",
  OFFERED: "Có đề nghị mới",
  ACCEPTED: "Đã đồng ý",
  REJECTED: "Đã từ chối",
  EXPIRED: "Đã hết hạn",
};
const tones = {
  REQUESTED: "bg-warning/10 text-warning-text",
  OFFERED: "bg-primary/20 text-foreground",
  ACCEPTED: "bg-accent text-success",
  REJECTED: "bg-destructive/10 text-destructive",
  EXPIRED: "bg-muted text-muted-foreground",
};
const dateTime = (value) => {
  if (!value) return "—";
  const parsed = new Date(/(?:Z|[+-]\d{2}:\d{2})$/i.test(value) ? value : value + "Z");
  return Number.isNaN(parsed.getTime())
    ? "—"
    : new Intl.DateTimeFormat("vi-VN", {
        day: "2-digit",
        month: "2-digit",
        year: "numeric",
        hour: "2-digit",
        minute: "2-digit",
        timeZone: "Asia/Ho_Chi_Minh",
      }).format(parsed);
};
const weekdays = (values) =>
  (values || [])
    .map((day) => recurringWeekdays[day - 1])
    .filter(Boolean)
    .join(", ");
const period = (start, end) =>
  start && end ? `${recurringDate(start)} – ${recurringDate(shiftVenueDate(end.slice(0, 10), -1))}` : "";
const errorMessage = (failure, fallback) =>
  ({
    401: "Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.",
    403: "Bạn không có quyền xem hoặc cập nhật yêu cầu này.",
    404: "Không tìm thấy yêu cầu đặt sân.",
    409: "Đề nghị đã thay đổi hoặc hết hạn. Hãy làm mới để kiểm tra lại.",
  })[failure?.response?.status] || fallback;

function Status({ value }) {
  return (
    <span
      className={
        "inline-flex items-center gap-1 rounded-full border border-border px-2 py-0.5 text-xs font-semibold " +
        (tones[value] || "bg-muted text-foreground")
      }
    >
      <span className="size-1 rounded-full bg-current" aria-hidden="true" />
      {labels[value] || "Đang cập nhật"}
    </span>
  );
}
function Deadline({ item }) {
  return (
    <p className="text-xs leading-relaxed text-muted-foreground">
      {item.status === "REQUESTED"
        ? "Hạn nhận phản hồi: " + dateTime(item.expiresAt)
        : item.status === "OFFERED"
          ? "Hạn phản hồi đề nghị: " + dateTime(item.expiresAt)
          : item.status === "ACCEPTED"
            ? "Yêu cầu đã được đồng ý. Xem thanh toán và mã check-in từng buổi trong chi tiết."
            : item.status === "REJECTED"
              ? "Yêu cầu đã được từ chối."
              : "Yêu cầu đã hết hạn."}
    </p>
  );
}

export function RecurringHistory() {
  const [params] = useSearchParams();
  const rawId = params.get("recurringRequest");
  const requestId =
    /^[1-9]\d*$/.test(rawId || "") && Number.isSafeInteger(Number(rawId)) && Number(rawId) <= 2147483647
      ? Number(rawId)
      : null;
  const invalidId = rawId !== null && requestId === null;
  const [page, setPage] = useState(null),
    [request, setRequest] = useState(null);
  const [skip, setSkip] = useState(0),
    [revision, setRevision] = useState(0);
  const [status, setStatus] = useState("all"),
    [searchDraft, setSearchDraft] = useState(""),
    [search, setSearch] = useState("");
  const [loading, setLoading] = useState(true),
    [error, setError] = useState("");
  const [busy, setBusy] = useState(false),
    [rejectReason, setRejectReason] = useState("");
  const [slots, setSlots] = useState([]);
  const lock = useRef(false),
    alive = useRef(false),
    currentId = useRef(requestId);
  currentId.current = requestId;
  useEffect(() => {
    alive.current = true;
    return () => {
      alive.current = false;
    };
  }, []);
  useEffect(() => {
    if (requestId) document.getElementById("my-bookings-title")?.scrollIntoView?.({ block: "start" });
  }, [requestId]);
  useEffect(() => {
    let active = true;
    setLoading(true);
    setError("");
    setRequest(null);
    setRejectReason("");
    if (invalidId) {
      setLoading(false);
      setError("Mã yêu cầu đặt sân không hợp lệ.");
      return;
    }
    if (requestId) {
      recurringApi
        .request(requestId)
        .then((value) => {
          if (active) setRequest(value);
        })
        .catch((failure) => {
          if (active) setError(errorMessage(failure, "Chưa tải được chi tiết yêu cầu. Vui lòng thử lại."));
        })
        .finally(() => {
          if (active) setLoading(false);
        });
    } else {
      setPage(null);
      recurringApi
        .mine(skip, PAGE_SIZE, status === "all" ? undefined : status, search || undefined)
        .then((value) => {
          if (!active) return;
          setPage(value);
          if (skip > 0 && skip >= value.total)
            setSkip(Math.max(0, Math.floor((value.total - 1) / PAGE_SIZE) * PAGE_SIZE));
        })
        .catch((failure) => {
          if (active) setError(errorMessage(failure, "Chưa tải được lịch đặt cố định. Vui lòng thử lại."));
        })
        .finally(() => {
          if (active) setLoading(false);
        });
    }
    return () => {
      active = false;
    };
  }, [requestId, invalidId, skip, status, search, revision]);
  useEffect(() => {
    let active = true;
    setSlots([]);
    if (request?.courtId)
      getCourt(request.courtId)
        .then((court) => {
          if (active) setSlots(recurringSlots(court) || []);
        })
        .catch(() => {});
    return () => {
      active = false;
    };
  }, [request?.courtId]);

  async function decide(accept) {
    if (
      lock.current ||
      !request ||
      request.id !== requestId ||
      request.status !== "OFFERED" ||
      !request.offeredQuote
    )
      return;
    lock.current = true;
    setBusy(true);
    setError("");
    const id = request.id;
    try {
      const next = accept
        ? await recurringApi.accept(id, request.offerVersion)
        : await recurringApi.reject(id, request.offerVersion, rejectReason.trim() || null);
      if (alive.current && currentId.current === id) {
        setRequest(next);
        setRejectReason("");
      }
    } catch (failure) {
      if (alive.current && currentId.current === id)
        setError(
          errorMessage(
            failure,
            "Chưa xác nhận được kết quả cập nhật. Hãy làm mới yêu cầu để kiểm tra trước khi thao tác lại."
          )
        );
    } finally {
      lock.current = false;
      if (alive.current) setBusy(false);
    }
  }
  const refresh = () => {
    if (!lock.current) setRevision((value) => value + 1);
  };
  const failure = error && (
    <div
      role="alert"
      className="flex flex-wrap items-center justify-between gap-2 rounded-xl border border-destructive/20 bg-destructive/10 p-3 text-sm text-destructive"
    >
      <p>{error}</p>
      <Button size="sm" variant="outline" disabled={busy || loading || invalidId} onClick={refresh}>
        Thử lại
      </Button>
    </div>
  );
  const back = (
    <Link
      to="/my-bookings?tab=recurring"
      className="inline-flex items-center gap-1.5 text-sm font-semibold hover:underline"
    >
      <ArrowLeft className="size-4" aria-hidden="true" />
      Tất cả lịch cố định
    </Link>
  );

  if (requestId || invalidId) {
    const detail = request?.id === requestId ? request : null;
    if (!detail)
      return (
        <div className="space-y-4">
          {back}
          {failure}
          {loading && (
            <p role="status" className="text-sm text-muted-foreground">
              Đang tải yêu cầu đặt sân cố định…
            </p>
          )}
        </div>
      );
    const selection = detail.offeredSelection || detail.requestedSelection;
    const quote = detail.offeredQuote || detail.requestedQuote;
    const chosen = slots.filter((slot) => selection.timeSlotIds.includes(slot.id));
    return (
      <div className="space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-3">
          {back}
          <Button size="sm" variant="outline" disabled={busy || loading} onClick={refresh}>
            <RefreshCw className="size-3.5" aria-hidden="true" />
            Làm mới
          </Button>
        </div>
        {failure}
        <Card className="gap-0 border border-border py-0 ring-0">
          <CardContent className="flex flex-wrap items-start justify-between gap-4 p-4 sm:p-5">
            <div className="flex min-w-0 items-start gap-3 sm:gap-5">
              <BookingHistoryDate value={selection.startDate} />
              <div className="min-w-0 space-y-2">
                <Status value={detail.status} />
                <h2 className="break-words text-lg font-extrabold">{detail.courtName}</h2>
                <p className="flex items-start gap-1.5 text-sm text-muted-foreground">
                  <MapPin className="mt-0.5 size-3.5 shrink-0" aria-hidden="true" />
                  {detail.venueName}
                </p>
                <p className="text-xs text-muted-foreground">
                  Yêu cầu #{detail.id} · {selection.months} tháng · {quote.sessions.length} buổi
                </p>
              </div>
            </div>
            <div className="space-y-1 sm:text-right">
              <p className="text-xs text-muted-foreground">
                {detail.offeredQuote ? "Tổng theo đề nghị" : "Tổng tham khảo"}
              </p>
              <p className="text-2xl font-extrabold tabular-nums">{recurringMoney(quote.totalAmount)}</p>
              <Deadline item={detail} />
            </div>
          </CardContent>
        </Card>
        <div className="grid items-start gap-4 lg:grid-cols-2">
          <Card className="min-w-0 rounded-2xl">
            <CardHeader>
              <h3 className="font-bold">Thông tin lịch cố định</h3>
            </CardHeader>
            <CardContent className="space-y-4 text-sm">
              <dl className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                <div>
                  <dt className="text-xs text-muted-foreground">Thời gian áp dụng</dt>
                  <dd className="mt-1 font-medium">{period(selection.startDate, quote.endDate)}</dd>
                </div>
                <div>
                  <dt className="text-xs text-muted-foreground">Ngày chơi hằng tuần</dt>
                  <dd className="mt-1 font-medium">{weekdays(selection.weekdays)}</dd>
                </div>
                {chosen.length > 0 && (
                  <div>
                    <dt className="text-xs text-muted-foreground">Khung giờ chơi</dt>
                    <dd className="mt-1 font-medium">
                      {chosen[0].startTime} – {chosen.at(-1).endTime}
                    </dd>
                  </div>
                )}
                <div>
                  <dt className="text-xs text-muted-foreground">Số liên hệ đã gửi</dt>
                  <dd className="mt-1 break-words font-medium">{detail.contact}</dd>
                </div>
              </dl>
              {detail.offeredQuote && (
                <details className="space-y-3 border-t pt-3 text-sm">
                  <summary className="cursor-pointer font-semibold">So sánh với lịch đã gửi ban đầu</summary>
                  <p>
                    {period(detail.requestedSelection.startDate, detail.requestedQuote.endDate)}
                    {" · "}
                    {weekdays(detail.requestedSelection.weekdays)}
                  </p>
                  <p>Tổng tham khảo ban đầu: {recurringMoney(detail.requestedQuote.totalAmount)}</p>
                  <div className="flex h-80 min-h-0 flex-col">
                    <RecurringQuote
                      quote={detail.requestedQuote}
                      months={detail.requestedSelection.months}
                      slots={slots}
                    />
                  </div>
                </details>
              )}
              {detail.note && (
                <div className="border-t pt-3">
                  <p className="mb-1 font-semibold">Ghi chú đã gửi</p>
                  <p className="whitespace-pre-wrap break-words [overflow-wrap:anywhere] text-muted-foreground">
                    {detail.note}
                  </p>
                </div>
              )}
              {detail.offerNote && (
                <div className="border-t pt-3">
                  <p className="mb-1 font-semibold">Phản hồi từ chủ sân</p>
                  <p className="whitespace-pre-wrap break-words [overflow-wrap:anywhere] text-muted-foreground">
                    {detail.offerNote}
                  </p>
                </div>
              )}
              {detail.rejectionReason && (
                <div className="border-t pt-3">
                  <p className="mb-1 font-semibold">Lý do từ chối</p>
                  <p className="whitespace-pre-wrap break-words [overflow-wrap:anywhere] text-muted-foreground">
                    {detail.rejectionReason}
                  </p>
                </div>
              )}
            </CardContent>
          </Card>
          <Card className="min-w-0 rounded-2xl">
            <CardHeader>
              <h3 className="font-bold">
                {detail.offeredQuote ? "Lịch và giá chủ sân đề nghị" : "Lịch và giá đã gửi"}
              </h3>
            </CardHeader>
            <CardContent className="flex h-[36rem] min-h-0 flex-col [&_ul]:max-h-none">
              <RecurringQuote quote={quote} months={selection.months} slots={slots} />
            </CardContent>
          </Card>
        </div>
        {detail.status === "OFFERED" ? (
          <Card className="rounded-2xl">
            <CardContent className="space-y-4">
              <div>
                <h3 className="font-bold">Phản hồi đề nghị từ chủ sân</h3>
                <p className="mt-1 text-sm text-muted-foreground">
                  Kiểm tra lịch điều chỉnh, các buổi và giá trước khi đồng ý. Hạn phản hồi tối đa 24 giờ. Khi
                  đồng ý, bạn có tối đa 24 giờ để thanh toán và phải hoàn tất trước buổi đầu 48 giờ; hệ thống
                  hiển thị hạn cụ thể trong nhóm.
                </p>
              </div>
              <div className="grid gap-1.5">
                <label htmlFor="recurring-reject-reason" className="text-xs font-semibold">
                  Lý do từ chối (không bắt buộc)
                </label>
                <Textarea
                  id="recurring-reject-reason"
                  rows={2}
                  maxLength={1000}
                  value={rejectReason}
                  disabled={busy}
                  onChange={(event) => setRejectReason(event.target.value)}
                />
              </div>
              <div className="flex flex-wrap gap-2">
                <Button disabled={busy || !detail.offeredQuote?.canConfirm} onClick={() => decide(true)}>
                  {busy ? "Đang cập nhật…" : "Đồng ý đề nghị"}
                </Button>
                <Button variant="outline" disabled={busy} onClick={() => decide(false)}>
                  Từ chối đề nghị
                </Button>
              </div>
            </CardContent>
          </Card>
        ) : (
          detail.status === "REQUESTED" && (
            <p className="rounded-xl border border-border bg-muted/40 p-4 text-sm text-muted-foreground">
              Yêu cầu đang chờ chủ sân phản hồi, tối đa 48 giờ và có thể ngắn hơn với lịch sát ngày. Lịch này
              chưa được giữ chỗ và chưa phát sinh thanh toán.
            </p>
          )
        )}
        {detail.bookingGroupId && (
          <GroupSessions key={detail.bookingGroupId} groupId={detail.bookingGroupId} customer />
        )}
      </div>
    );
  }

  const items = page?.items || [];
  const pageNumber = Math.floor(skip / PAGE_SIZE) + 1;
  const totalPages = Math.max(1, Math.ceil((page?.total || 0) / PAGE_SIZE));
  const stats = [
    { label: "Yêu cầu phù hợp", value: page?.total, Icon: CalendarClock },
    {
      label: "Chờ chủ sân trên trang",
      value: page ? items.filter((item) => item.status === "REQUESTED").length : null,
      Icon: Clock,
    },
    {
      label: "Có đề nghị mới trên trang",
      value: page ? items.filter((item) => item.status === "OFFERED").length : null,
      Icon: MessageSquareText,
      highlighted: true,
    },
  ];
  return (
    <div className="space-y-5">
      <dl className="grid gap-3 sm:grid-cols-3">
        {stats.map(({ label, value, Icon, highlighted }) => (
          <div key={label} className="flex items-center gap-3 rounded-2xl border border-border bg-card p-4">
            <span
              className={
                "grid size-10 shrink-0 place-items-center rounded-xl " +
                (highlighted ? "bg-primary text-primary-foreground" : "bg-muted text-success")
              }
            >
              <Icon className="size-5" aria-hidden="true" />
            </span>
            <div>
              <dt className="text-xs text-muted-foreground">{label}</dt>
              <dd className="text-2xl font-extrabold tabular-nums">{value ?? "—"}</dd>
            </div>
          </div>
        ))}
      </dl>
      <section
        className="grid gap-3 rounded-2xl border border-border bg-card p-4 sm:grid-cols-[2fr_1fr]"
        aria-label="Bộ lọc lịch cố định"
      >
        <form
          role="search"
          aria-label="Tìm lịch cố định"
          onSubmit={(event) => {
            event.preventDefault();
            setSearch(searchDraft.trim());
            setSkip(0);
          }}
          className="grid min-w-0 gap-1.5"
        >
          <label htmlFor="recurring-history-search" className="text-xs font-semibold">
            Tìm lịch cố định
          </label>
          <div className="flex min-w-0 gap-2">
            <span className="relative min-w-0 flex-1">
              <Search
                className="pointer-events-none absolute left-3 top-1/2 size-4 -translate-y-1/2 text-success"
                aria-hidden="true"
              />
              <Input
                id="recurring-history-search"
                type="search"
                autoComplete="off"
                maxLength={100}
                className="h-10 bg-background pl-9"
                placeholder="Mã yêu cầu, tên sân hoặc cơ sở…"
                value={searchDraft}
                onChange={(event) => setSearchDraft(event.target.value)}
              />
            </span>
            <Button type="submit" variant="outline" className="h-10">
              Tìm kiếm
            </Button>
          </div>
        </form>
        <div className="grid min-w-0 gap-1.5">
          <label htmlFor="recurring-history-status" className="text-xs font-semibold">
            Trạng thái
          </label>
          <Select2
            id="recurring-history-status"
            className="min-h-10 w-full rounded-lg border border-input bg-background px-3 text-sm"
            value={status}
            onChange={(event) => {
              setStatus(event.target.value);
              setSkip(0);
            }}
          >
            <option value="all">Tất cả trạng thái</option>
            {Object.entries(labels).map(([key, label]) => (
              <option key={key} value={key}>
                {label}
              </option>
            ))}
          </Select2>
        </div>
        {(searchDraft || search || status !== "all") && (
          <Button
            size="sm"
            variant="ghost"
            className="justify-self-start sm:col-span-2"
            onClick={() => {
              setSearch("");
              setSearchDraft("");
              setStatus("all");
              setSkip(0);
            }}
          >
            <X className="size-3.5" aria-hidden="true" />
            Xóa bộ lọc
          </Button>
        )}
      </section>
      {failure}
      <section className="space-y-3" aria-labelledby="recurring-history-heading">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <h2 id="recurring-history-heading" className="font-bold">
            Lịch đặt cố định
          </h2>
          <div className="flex items-center gap-3">
            <p className="text-xs text-muted-foreground">
              {page ? `${items.length} yêu cầu trên trang · ${page.total} kết quả` : "Đang tải kết quả"}
            </p>
            <Button size="sm" variant="outline" disabled={loading} onClick={refresh}>
              <RefreshCw className="size-3.5" aria-hidden="true" />
              Làm mới
            </Button>
          </div>
        </div>
        {loading && (
          <p role="status" className="text-sm text-muted-foreground">
            Đang tải lịch đặt cố định…
          </p>
        )}
        {!loading && !error && !items.length && (
          <p className="rounded-2xl border border-dashed border-border bg-card p-6 text-center text-sm text-muted-foreground">
            {search || status !== "all"
              ? "Chưa có yêu cầu phù hợp. Hãy thử từ khóa hoặc trạng thái khác."
              : "Chưa có yêu cầu đặt sân cố định. Chọn sân và gửi lịch chơi mong muốn để bắt đầu."}
          </p>
        )}
        {items.map((item) => (
          <Card key={item.id} className="gap-0 border border-border py-0 ring-0">
            <CardContent className="grid gap-4 p-4 sm:grid-cols-[minmax(0,1fr)_minmax(185px,29%)] sm:p-5">
              <div className="flex min-w-0 items-start gap-3 sm:gap-5">
                <div className="shrink-0">
                  <BookingHistoryDate value={item.startDate || item.createdAt} />
                </div>
                <div className="min-w-0 space-y-2">
                  <Status value={item.status} />
                  <h3 className="break-words text-base font-extrabold">{item.courtName}</h3>
                  <p className="flex items-start gap-1.5 text-xs text-muted-foreground">
                    <MapPin className="size-3.5 shrink-0" aria-hidden="true" />
                    {item.venueName}
                  </p>
                  {item.months > 0 && (
                    <p className="flex items-start gap-1.5 text-xs text-muted-foreground">
                      <CalendarClock className="size-3.5 shrink-0" aria-hidden="true" />
                      {item.months} tháng · {item.sessionCount} buổi
                    </p>
                  )}
                  {item.startDate && item.endDate && (
                    <p className="flex items-start gap-1.5 text-xs text-muted-foreground">
                      <CalendarDays className="size-3.5 shrink-0" aria-hidden="true" />
                      {period(item.startDate, item.endDate)}
                    </p>
                  )}
                  {item.weekdays?.length > 0 && (
                    <p className="break-words text-xs text-muted-foreground">{weekdays(item.weekdays)}</p>
                  )}
                  <p className="flex items-start gap-1.5 text-xs text-muted-foreground">
                    <Ticket className="size-3.5 shrink-0" aria-hidden="true" />
                    Yêu cầu #{item.id} · Gửi {dateTime(item.createdAt)}
                  </p>
                </div>
              </div>
              <div className="grid min-w-0 content-start gap-2 border-t border-dashed border-border pt-3 sm:border-s sm:border-t-0 sm:ps-5 sm:pt-0 sm:text-right">
                <p className="text-xs text-muted-foreground">
                  {item.offeredTotalAmount != null ? "Tổng theo đề nghị" : "Tổng tham khảo"}
                </p>
                <p className="text-2xl font-extrabold tabular-nums">
                  {Number(item.offeredTotalAmount ?? item.requestedTotalAmount).toLocaleString("vi-VN")}{" "}
                  <span className="text-[10px] font-semibold">VND</span>
                </p>
                <Button asChild size="sm" variant={item.status === "OFFERED" ? "default" : "outline"}>
                  <Link to={"/my-bookings?tab=recurring&recurringRequest=" + item.id}>
                    {item.status === "OFFERED" ? "Xem và phản hồi đề nghị" : "Xem chi tiết"}
                    <ArrowUpRight className="size-4" aria-hidden="true" />
                  </Link>
                </Button>
                <Deadline item={item} />
              </div>
            </CardContent>
          </Card>
        ))}
        <nav
          aria-label="Phân trang lịch cố định"
          className="flex flex-wrap items-center gap-2 text-xs text-muted-foreground"
        >
          <Button
            size="sm"
            variant="outline"
            disabled={loading || !page || skip === 0}
            onClick={() => setSkip(Math.max(0, skip - PAGE_SIZE))}
          >
            <ChevronLeft className="size-4" aria-hidden="true" />
            Trang trước
          </Button>
          <span>
            Trang {pageNumber} / {totalPages}
          </span>
          <Button
            size="sm"
            variant="outline"
            disabled={loading || !page || skip + PAGE_SIZE >= page.total}
            onClick={() => setSkip(skip + PAGE_SIZE)}
          >
            Trang sau
            <ChevronRight className="size-4" aria-hidden="true" />
          </Button>
          {page && page.total > 0 && (
            <span className="sm:ml-auto">
              Hiển thị {skip + 1}–{Math.min(skip + PAGE_SIZE, page.total)} / {page.total} yêu cầu
            </span>
          )}
        </nav>
      </section>
    </div>
  );
}
