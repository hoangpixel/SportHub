import { Select2 } from '@/components/ui/select2';
import { useEffect, useState } from 'react';
import { BookingCheckInQr } from '@/user/components/booking-check-in-qr';
import { hasPermission } from '@/services/authz';
import { Link, useSearchParams } from 'react-router-dom';
import {
  ArrowUpRight,
  Calendar,
  CalendarClock,
  ChevronLeft,
  ChevronRight,
  CircleCheck,
  Clock,
  MapPin,
  Plus,
  Search,
  Star,
  Ticket,
  UsersRound,
  X,
} from 'lucide-react';
import { Card, CardContent } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Dialog, DialogContent, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { getMyBookings, getMyBooking, reviewError } from '@/services/reviewService';
import { cancelPendingBooking } from '@/services/pendingBookingService';
import { BookingHold } from '@/components/shared/booking-hold';
import { cn } from '@/services/utils';
import { groupPaymentSlots } from '@/services/payment-slots.mjs';
import { RecurringHistory } from '@/user/components/recurring-history';
import { BookingHistoryDate as BookingDate } from '@/components/shared/booking-history-date';

const PAGE_SIZE = 10;
const statusLabels = {
  PENDING: "Chờ thanh toán",
  CONFIRMED: "Đã xác nhận",
  PAID: "Đã thanh toán",
  COMPLETED: "Hoàn tất",
  CANCELLED: "Đã hủy",
  EXPIRED: "Hết hạn",
  REJECTED: "Từ chối",
};
const statusStyles = {
  PENDING: "bg-warning/10 text-warning-text",
  CONFIRMED: "bg-accent text-success",
  PAID: "bg-accent text-success",
  CANCELLED: "bg-destructive/10 text-destructive",
  REJECTED: "bg-destructive/10 text-destructive",
};
const cancellationMessages = new Map([
  ["HOLD_EXPIRED", "Đơn đã hết thời gian giữ chỗ."],
  ["CUSTOMER_CANCELLED", "Bạn đã hủy đơn đặt sân này."],
  ["ADMIN_CANCELLED", "Quản trị viên đã hủy đơn đặt sân này."],
  ["OWNER_CANCELLED", "Chủ sân đã hủy đơn đặt sân này."],
  ["OPEN_PLAY_MIN_NOT_MET", "Buổi Open Play bị hủy vì chưa đủ người tham gia."],
]);
const currency = (value) => Number(value ?? 0).toLocaleString("vi-VN");
const money = (value) => currency(value) + "đ";

function cancellationMessage(booking) {
  const reason = booking.cancellationReason?.trim();
  if (booking.status === "EXPIRED") return cancellationMessages.get("HOLD_EXPIRED");
  if (!reason) return null;

  return (
    cancellationMessages.get(reason) ??
    (/^[A-Z0-9_]+$/.test(reason) ? "Đơn đặt sân đã được hủy." : `Lý do hủy: ${reason}`)
  );
}

export default function UserMyBookingsPage() {
  const [activeTab, setActiveTab] = useState("all");
  const [params, setParams] = useSearchParams();
  const bookingMode =
    params.get("tab") === "recurring" || params.has("recurringRequest") ? "recurring" : "single";
  const setBookingMode = (mode) => setParams(mode === "recurring" ? { tab: "recurring" } : {});
  const [searchCode, setSearchCode] = useState("");
  const [bookings, setBookings] = useState([]);
  const [selectedBooking, setSelectedBooking] = useState(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const [hasMore, setHasMore] = useState(false);
  const [cancelling, setCancelling] = useState(null);
  const [page, setPage] = useState(1);
  const [refreshKey, setRefreshKey] = useState(0);
  const [paymentHistoryOpen, setPaymentHistoryOpen] = useState(false);

  useEffect(() => {
    let active = true;
    setLoading(true);
    setError("");
    getMyBookings()
      .then((data) => {
        if (active) {
          setBookings(data);
          setHasMore(data.length === 50);
        }
      })
      .catch((failure) => {
        if (active) setError(reviewError(failure));
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    const timer =
      typeof window === "undefined"
        ? null
        : setInterval(() => {
            getMyBookings(0, 50)
              .then((data) => {
                if (active)
                  setBookings((previous) => [
                    ...data,
                    ...previous.filter((item) => !data.some((fresh) => fresh.id === item.id)),
                  ]);
              })
              .catch(() => {});
          }, 15000);
    return () => {
      active = false;
      if (timer) clearInterval(timer);
    };
  }, [refreshKey]);

  const loadMore = async () => {
    setLoading(true);
    setError("");
    try {
      const data = await getMyBookings(bookings.length);
      setBookings((previous) => [...previous, ...data]);
      setHasMore(data.length === 50);
    } catch (failure) {
      setError(reviewError(failure));
    } finally {
      setLoading(false);
    }
  };
  const detail = async (bookingId) => {
    setError("");
    try {
      setSelectedBooking(await getMyBooking(bookingId));
    } catch (failure) {
      setError(reviewError(failure));
    }
  };
  const refreshBooking = async (bookingId) => {
    try {
      const data = await getMyBooking(bookingId);
      setBookings((previous) => previous.map((item) => (item.id === bookingId ? data : item)));
      setSelectedBooking((previous) => (previous?.id === bookingId ? data : previous));
    } catch (failure) {
      setError(reviewError(failure));
    }
  };
  const cancel = async (bookingId) => {
    if (cancelling != null) return;
    setCancelling(bookingId);
    setError("");
    try {
      await cancelPendingBooking(bookingId);
    } catch (failure) {
      setError(reviewError(failure));
    } finally {
      await refreshBooking(bookingId);
      setCancelling(null);
    }
  };
  const query = searchCode.trim().toLocaleLowerCase("vi-VN");
  const filtered = bookings.filter(
    (booking) =>
      (activeTab === "all" || booking.status === activeTab) &&
      [
        booking.bookingCode,
        booking.id,
        ...(booking.slots ?? []).flatMap((slot) => [slot.courtName, slot.venueName]),
      ]
        .filter(Boolean)
        .join(" ")
        .toLocaleLowerCase("vi-VN")
        .includes(query)
  );
  const totalPages = Math.max(1, Math.ceil(filtered.length / PAGE_SIZE));
  const currentPage = Math.min(page, totalPages);
  const visibleBookings = filtered.slice((currentPage - 1) * PAGE_SIZE, currentPage * PAGE_SIZE);

  const stats = [
    { label: "Tổng lượt đặt", value: bookings.length, Icon: Ticket },
    {
      label: "Đã xác nhận / thanh toán trên trang",
      value: visibleBookings.filter((booking) => ["CONFIRMED", "PAID"].includes(booking.status)).length,
      Icon: CircleCheck,
    },
    {
      label: "Kèo Open Play trên trang",
      value: visibleBookings.filter((booking) => booking.bookingType === "OPEN_PLAY").length,
      Icon: UsersRound,
      highlighted: true,
    },
  ];
  const refresh = () => {
    setPage(1);
    setRefreshKey((value) => value + 1);
  };
  return (
    <div className="bg-background py-8 sm:py-10">
      <div className="mx-auto max-w-7xl space-y-5 px-4 sm:px-6 lg:px-8">
        <header className="flex flex-wrap items-center justify-between gap-4 pb-2">
          <div>
            <p className="text-[10px] font-bold uppercase tracking-[0.16em] text-success">
              SportHub / Lịch của bạn
            </p>
            <h1
              id="my-bookings-title"
              className="mt-2 scroll-mt-24 text-3xl font-extrabold tracking-tight sm:text-4xl"
            >
              Lịch đặt của tôi<span className="text-success">.</span>
            </h1>
            <p className="mt-2 text-sm text-muted-foreground">
              Giữ lịch chơi trong tầm tay. Sẵn sàng cho buổi hẹn trên sân.
            </p>
          </div>
          <div className="flex flex-wrap items-center gap-3">
            <button
              type="button"
              className="text-sm font-semibold text-success hover:underline"
              onClick={() => setPaymentHistoryOpen(true)}
            >
              Lịch sử thanh toán / hoàn tiền
            </button>
            <Link
              to="/venues"
              className="inline-flex min-h-9 items-center gap-2 rounded-xl bg-foreground px-4 text-sm font-semibold text-background hover:opacity-90"
            >
              <Plus className="size-4" aria-hidden="true" /> Đặt sân mới
            </Link>
          </div>
        </header>

        <div
          className="inline-flex max-w-full flex-wrap gap-1 rounded-xl border border-border bg-card p-1"
          role="group"
          aria-label="Loại lịch đặt"
        >
          {[
            ["single", "Lượt đặt lẻ", Calendar],
            ["recurring", "Lịch đặt cố định", CalendarClock],
          ].map(([key, label, Icon]) => (
            <button
              key={key}
              type="button"
              aria-pressed={bookingMode === key}
              onClick={() => setBookingMode(key)}
              className={cn(
                "inline-flex items-center gap-2 rounded-lg px-3 py-1.5 text-sm font-semibold focus-visible:outline-2 focus-visible:outline-ring",
                bookingMode === key ? "bg-primary text-primary-foreground" : "hover:bg-muted"
              )}
            >
              <Icon className="size-4" aria-hidden="true" />
              {label}
            </button>
          ))}
        </div>

        {bookingMode === "single" && (
          <>
            <dl className="grid gap-3 sm:grid-cols-3">
              {stats.map(({ label, value, Icon, highlighted }) => (
                <div
                  key={label}
                  className="flex items-center gap-3 rounded-2xl border border-border bg-card p-4"
                >
                  <span
                    className={cn(
                      "grid size-10 shrink-0 place-items-center rounded-xl",
                      highlighted ? "bg-primary text-primary-foreground" : "bg-muted text-success"
                    )}
                  >
                    <Icon className="size-5" aria-hidden="true" />
                  </span>
                  <div>
                    <dt className="text-xs text-muted-foreground">{label}</dt>
                    <dd className="text-2xl font-extrabold tabular-nums">
                      {(loading && bookings.length === 0) || (error && bookings.length === 0) ? "—" : value}
                    </dd>
                  </div>
                </div>
              ))}
            </dl>

            <section
              className="grid gap-3 rounded-2xl border border-border bg-card p-4 sm:grid-cols-[2fr_1fr]"
              aria-label="Bộ lọc lịch đặt"
            >
              <label className="grid min-w-0 gap-1.5 text-xs font-semibold">
                Tìm lịch đặt
                <span className="relative block">
                  <Search
                    className="pointer-events-none absolute left-3 top-1/2 size-4 -translate-y-1/2 text-success"
                    aria-hidden="true"
                  />
                  <Input
                    type="search"
                    autoComplete="off"
                    className="h-10 bg-background pl-9"
                    placeholder="Mã đặt sân, tên sân hoặc cơ sở…"
                    value={searchCode}
                    onChange={(event) => {
                      setSearchCode(event.target.value);
                      setPage(1);
                    }}
                  />
                </span>
              </label>
              <label className="grid min-w-0 gap-1.5 text-xs font-semibold">
                Trạng thái
                <Select2
                  className="min-h-10 w-full rounded-lg border border-input bg-background px-3 text-sm"
                  value={activeTab}
                  onChange={(event) => {
                    setActiveTab(event.target.value);
                    setPage(1);
                  }}
                >
                  <option value="all">Tất cả trạng thái</option>
                  {Object.entries(statusLabels).map(([key, label]) => (
                    <option key={key} value={key}>
                      {label}
                    </option>
                  ))}
                </Select2>
              </label>
            </section>
          </>
        )}
        {bookingMode === "single" && loading && (
          <p role="status" className="text-sm text-muted-foreground">
            Đang tải lịch đặt…
          </p>
        )}
        {bookingMode === "single" && error && (
          <p
            role="alert"
            className="rounded-xl border border-destructive/20 bg-destructive/10 p-3 text-sm text-destructive"
          >
            {error}
          </p>
        )}

        {bookingMode === "recurring" ? (
          <RecurringHistory />
        ) : (
          <section className="space-y-3" aria-labelledby="bookings-heading">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <h2 id="bookings-heading" className="font-bold">
                Lịch đã đặt
              </h2>
              <p className="text-xs text-muted-foreground">
                {visibleBookings.length} lượt phù hợp trên trang
              </p>
            </div>
            {!loading && !error && visibleBookings.length === 0 && (
              <p className="rounded-2xl border border-dashed border-border bg-card p-6 text-center text-sm text-muted-foreground">
                Chưa có lượt đặt phù hợp.
              </p>
            )}
            {visibleBookings.map((booking) => {
              const slots = groupPaymentSlots(booking.slots ?? []);
              const firstSlot = slots[0];
              const paymentUrl = "/payment?bookingId=" + booking.id;
              const cancellation = cancellationMessage(booking);
              return (
                <Card key={booking.id} className="gap-0 border border-border py-0 ring-0">
                  <CardContent className="grid gap-4 p-4 sm:grid-cols-[minmax(0,1fr)_minmax(185px,29%)] sm:p-5">
                    <div className="flex min-w-0 items-start gap-3 sm:gap-5">
                      <div className="shrink-0">
                        <BookingDate value={firstSlot?.date || booking.bookingDate} />
                      </div>
                      <div className="min-w-0 space-y-2">
                        <div className="flex flex-wrap items-center gap-2 text-xs">
                          {(firstSlot?.sportName || booking.sportName) && (
                            <span className="font-semibold">{firstSlot?.sportName || booking.sportName}</span>
                          )}
                          <span
                            className={cn(
                              "inline-flex items-center gap-1 rounded-full border border-border px-2 py-0.5 font-semibold",
                              statusStyles[booking.status] || "bg-muted text-foreground"
                            )}
                          >
                            <span className="size-1 rounded-full bg-current" aria-hidden="true" />
                            {statusLabels[booking.status] || booking.status}
                          </span>
                        </div>
                        <h3 className="break-words text-base font-extrabold">
                          {firstSlot?.courtName || "Chưa xác minh sân"}
                        </h3>
                        {firstSlot?.venueName && (
                          <p className="flex items-start gap-1.5 text-xs text-muted-foreground">
                            <MapPin className="size-3.5 shrink-0" aria-hidden="true" />
                            {firstSlot.venueName}
                          </p>
                        )}
                        {slots
                          .filter((slot) => slot.startTime && slot.endTime)
                          .map((slot) => (
                            <p
                              className="flex items-start gap-1.5 text-xs text-muted-foreground"
                              key={slot.detailIds[0]}
                            >
                              <Clock className="size-3.5 shrink-0" aria-hidden="true" />
                              <span>
                                {slot.startTime.slice(0, 5)}–{slot.endTime.slice(0, 5)} (giờ Việt Nam)
                              </span>
                            </p>
                          ))}
                        <p className="flex items-start gap-1.5 text-xs text-muted-foreground">
                          <Ticket className="size-3.5 shrink-0" aria-hidden="true" />
                          <span className="break-all">
                            Mã đặt sân: {booking.bookingCode || "#" + booking.id}
                          </span>
                        </p>
                        {booking.voucherCode && (
                          <p className="break-words text-xs font-semibold text-success">
                            Voucher: {booking.voucherCode}
                          </p>
                        )}
                        {cancellation && (
                          <p
                            className={cn(
                              "break-words text-xs",
                              booking.status === "EXPIRED" ? "text-muted-foreground" : "text-destructive"
                            )}
                          >
                            {cancellation}
                          </p>
                        )}
                        {booking.review && (
                          <p className="inline-flex items-center gap-1 text-xs font-semibold text-warning-text">
                            <Star className="size-3.5 fill-warning" aria-hidden="true" />
                            Đã đánh giá {booking.review.rating}/5 sao
                          </p>
                        )}
                        {booking.review?.updatedAtUtc && (
                          <p className="text-xs text-muted-foreground">Đã chỉnh sửa</p>
                        )}
                        {booking.status === "PENDING" && (
                          <BookingHold
                            deadline={booking.holdExpiresAtUtc}
                            serverNow={booking.serverNowUtc}
                            onExpired={() => refreshBooking(booking.id)}
                          />
                        )}
                      </div>
                    </div>
                    <div className="grid min-w-0 content-start gap-2 border-t border-dashed border-border pt-3 sm:border-s sm:border-t-0 sm:ps-5 sm:pt-0 sm:text-right">
                      <p className="text-xs text-muted-foreground">Tổng tiền đặt sân</p>
                      <p className="text-2xl font-extrabold tabular-nums">
                        {currency(booking.totalAmount)} <span className="text-[10px] font-semibold">VND</span>
                      </p>
                      {["PENDING", "CONFIRMED", "PAID", "CANCELLED"].includes(booking.status) ? (
                        <Button asChild size="sm" variant="outline">
                          <Link to={paymentUrl}>
                            Chi tiết / thanh toán <ArrowUpRight className="size-4" aria-hidden="true" />
                          </Link>
                        </Button>
                      ) : (
                        <Button size="sm" variant="outline" onClick={() => detail(booking.id)}>
                          Chi tiết / thanh toán <ArrowUpRight className="size-4" aria-hidden="true" />
                        </Button>
                      )}
                      {["PENDING", "CONFIRMED", "PAID", "CANCELLED"].includes(booking.status) && (
                        <Button size="sm" variant="ghost" onClick={() => detail(booking.id)}>
                          Xem chi tiết đặt sân
                        </Button>
                      )}
                      {booking.bookingType === "OPEN_PLAY" &&
                        ["CONFIRMED", "PAID", "CANCELLED", "COMPLETED"].includes(booking.status) && (
                          <Button asChild size="sm">
                            <Link to={`/open-play/${booking.id}`}>Xem kèo Open Play</Link>
                          </Button>
                        )}
                      {booking.status === "CONFIRMED" && hasPermission("VIEW_OWN_BOOKINGS") && (
                        <BookingCheckInQr bookingId={booking.id} />
                      )}
                      {booking.canCancel && (
                        <Button
                          size="sm"
                          variant="destructive"
                          disabled={cancelling != null}
                          onClick={() => cancel(booking.id)}
                        >
                          Hủy đơn chờ
                        </Button>
                      )}
                      {booking.status === "EXPIRED" && (
                        <Button asChild size="sm" variant="outline">
                          <Link to="/venues">Chọn lại khung giờ</Link>
                        </Button>
                      )}
                      {(booking.canReview || booking.review) && (
                        <Button asChild size="sm">
                          <Link to={"/review-court?bookingId=" + booking.id}>
                            {booking.review ? "Xem đánh giá" : "Viết đánh giá"}
                          </Link>
                        </Button>
                      )}
                      {booking.review && (
                        <Button asChild size="sm" variant="outline">
                          <Link to={"/review-court?bookingId=" + booking.id + "&edit=1"}>Sửa đánh giá</Link>
                        </Button>
                      )}
                    </div>
                  </CardContent>
                </Card>
              );
            })}
            <nav
              aria-label="Phân trang lịch đặt"
              className="flex flex-wrap items-center gap-2 text-xs text-muted-foreground"
            >
              <Button
                size="sm"
                variant="outline"
                disabled={loading || currentPage === 1}
                onClick={() => setPage(currentPage - 1)}
              >
                <ChevronLeft className="size-4" aria-hidden="true" />
                Trang trước
              </Button>
              <span>
                Trang {currentPage} / {totalPages}
              </span>
              <Button
                size="sm"
                variant="outline"
                disabled={loading || currentPage === totalPages}
                onClick={() => setPage(currentPage + 1)}
              >
                Trang sau
                <ChevronRight className="size-4" aria-hidden="true" />
              </Button>
              {hasMore && (
                <Button size="sm" variant="outline" disabled={loading} onClick={loadMore}>
                  Tải thêm đơn
                </Button>
              )}
              <Button size="sm" variant="ghost" disabled={loading} onClick={refresh}>
                Cập nhật
              </Button>
            </nav>
          </section>
        )}

        {paymentHistoryOpen && (
          <Dialog open onOpenChange={setPaymentHistoryOpen}>
            <DialogContent className="max-h-[85dvh] overflow-y-auto sm:max-w-md">
              <DialogHeader>
                <DialogTitle>Lịch sử thanh toán / hoàn tiền</DialogTitle>
              </DialogHeader>
              <p className="text-sm text-muted-foreground">Chọn lượt đặt để xem chi tiết giao dịch.</p>
              {bookings.length ? (
                <ul className="space-y-2">
                  {bookings.map((booking) => (
                    <li key={booking.id}>
                      <Link
                        to={"/payment?bookingId=" + booking.id}
                        className="flex items-center justify-between gap-2 rounded-xl border border-border p-3 text-sm font-semibold hover:bg-accent"
                      >
                        <span className="min-w-0 break-words">
                          {booking.bookingCode || "#" + booking.id}
                          {" · "}
                          {booking.slots?.[0]?.courtName || "Lượt đặt sân"}
                        </span>
                        <ArrowUpRight className="size-4 shrink-0" aria-hidden="true" />
                      </Link>
                    </li>
                  ))}
                </ul>
              ) : (
                <p className="text-sm text-muted-foreground">Chưa có lượt đặt để xem.</p>
              )}
            </DialogContent>
          </Dialog>
        )}
        {selectedBooking && (
          <div className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-black/60 backdrop-blur-sm">
            <Card className="w-full max-w-2xl max-h-[90vh] overflow-y-auto rounded-2xl">
              <CardContent className="p-6 space-y-4">
                <div className="flex justify-between gap-3">
                  <h2 className="font-bold text-xl">Đơn #{selectedBooking.id}</h2>
                  <Button
                    variant="ghost"
                    size="sm"
                    aria-label="Đóng chi tiết"
                    onClick={() => setSelectedBooking(null)}
                  >
                    <X className="size-4" />
                  </Button>
                </div>
                <p className="font-mono text-xs break-all">
                  {selectedBooking.bookingCode} · {selectedBooking.status}
                </p>
                {selectedBooking.slots.map((slot) => (
                  <p className="text-sm" key={slot.detailId}>
                    {slot.courtName} · {slot.date.slice(0, 10)} · {slot.startTime}–{slot.endTime}
                    {" · "}
                    {money(slot.price)}
                  </p>
                ))}
                <p>Tạm tính: {money(selectedBooking.subtotal)}</p>
                <p>Giảm giá: {money(selectedBooking.discount)}</p>
                <p className="font-bold">Tổng: {money(selectedBooking.totalAmount)}</p>
                <p className="text-xs text-muted-foreground">
                  {selectedBooking.reviewBlockReason || "Có thể đánh giá buổi chơi đã hoàn tất."}
                </p>
                {selectedBooking.review && (
                  <p className="text-sm whitespace-pre-wrap">
                    {selectedBooking.review.rating}
                    {"/5 · "}
                    {selectedBooking.review.comment || "Không có nhận xét"}
                  </p>
                )}
              </CardContent>
            </Card>
          </div>
        )}
      </div>
    </div>
  );
}
