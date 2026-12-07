import { useEffect, useRef, useState } from 'react';
import { PayOSCheckout } from '@/components/shared/payos-checkout';
import { Link, useLocation } from 'react-router-dom';
import { ShieldCheck, AlertCircle, CalendarDays, MapPin, Clock3, Check, ArrowLeft } from 'lucide-react';
import { Card, CardContent } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { loadBookingPayment, startPayOSPayment, newerPaymentReceipt } from '@/services/paymentService';
import { cancelPendingBooking } from '@/services/pendingBookingService';
import { remainingHoldSeconds } from '@/components/shared/booking-hold';
import { getMyBooking } from '@/services/reviewService';
import { Dialog, DialogContent, DialogTitle, DialogDescription, DialogFooter } from '@/components/ui/dialog';
import { groupPaymentSlots } from '@/services/payment-slots.mjs';
import { bookingReturnTarget } from '@/services/booking-return.mjs';
import { GroupPaymentPage } from '@/user/components/group-payment';

export default function UserPaymentPage() {
  const location = useLocation();
  const query = new URLSearchParams(location.search);
  if (query.has("bookingGroupId")) {
    const rawId = query.get("bookingGroupId");
    const groupId = Number(rawId);
    if (/^[1-9]\d*$/.test(rawId || "") && Number.isSafeInteger(groupId) && groupId <= 2147483647)
      return <GroupPaymentPage key={groupId} groupId={groupId} />;
    return (
      <div className="mx-auto max-w-xl space-y-3 px-4 py-12">
        <p role="alert">Mã nhóm đặt sân không hợp lệ.</p>
        <Link to="/my-bookings?tab=recurring" className="text-sm font-semibold underline">
          Về lịch đặt cố định
        </Link>
      </div>
    );
  }
  return <SinglePaymentPage />;
}

export function SinglePaymentPage() {
  const location = useLocation();
  const queryId = new URLSearchParams(location.search).get("bookingId");
  const bookingId = Number(queryId ?? location.state?.bookingId);
  const validId = Number.isSafeInteger(bookingId) && bookingId > 0;
  const [receipt, setReceipt] = useState(null);
  const [details, setDetails] = useState(null);
  const [detailsError, setDetailsError] = useState("");
  const [clock, setClock] = useState({ at: Date.now(), now: Date.now() });
  const [error, setError] = useState("");
  const [pollError, setPollError] = useState("");
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [cancelOpen, setCancelOpen] = useState(false);
  const inFlight = useRef(false);
  const autoQrKey = useRef(null);
  const requestEpoch = useRef(0);

  useEffect(() => {
    let active = true;
    requestEpoch.current += 1;
    inFlight.current = false;
    setBusy(false);
    setReceipt(null);
    setCancelOpen(false);
    setDetails(null);
    setDetailsError("");
    if (validId)
      getMyBooking(bookingId)
        .then((data) => {
          if (active) setDetails(data);
        })
        .catch(() => {
          if (active) setDetailsError("Chưa tải được thông tin sân và khung giờ. Vui lòng tải lại trang.");
        });
    setError("");
    setLoading(validId);
    autoQrKey.current = null;
    if (validId)
      loadBookingPayment(bookingId)
        .then((data) => {
          if (active) {
            setReceipt(data);
          }
        })
        .catch((exception) => {
          if (active) setError(exception.response?.data?.message || exception.message);
        })
        .finally(() => {
          if (active) setLoading(false);
        });
    return () => {
      active = false;
      requestEpoch.current += 1;
    };
  }, [bookingId, validId]);

  useEffect(() => {
    if (
      typeof window === "undefined" ||
      !validId ||
      !receipt ||
      receipt.bookingStatus !== "PENDING" ||
      ["SUCCESS", "FAILED"].includes(receipt.payment?.status) ||
      receipt.payment?.reconciliationReason ||
      receipt.payment?.invalidationReason
    )
      return;
    let active = true,
      refreshing = false;
    const refresh = setInterval(() => {
      if (refreshing || inFlight.current) return;
      refreshing = true;
      loadBookingPayment(bookingId)
        .then((data) => {
          if (active && !inFlight.current) {
            setReceipt((current) => newerPaymentReceipt(current, data));
            setPollError("");
          }
        })
        .catch(() => {
          if (active)
            setPollError("Chưa đọc được trạng thái mới. Chưa có xác nhận thanh toán; đang thử lại.");
        })
        .finally(() => {
          refreshing = false;
        });
    }, 3000);
    return () => {
      active = false;
      clearInterval(refresh);
    };
  }, [
    bookingId,
    validId,
    receipt?.bookingStatus,
    receipt?.payment?.id,
    receipt?.payment?.status,
    receipt?.payment?.reconciliationReason,
    receipt?.payment?.invalidationReason,
    Boolean(receipt),
  ]);

  useEffect(() => {
    const at = Date.now();
    setClock({ at, now: at });
    const timer = setInterval(() => setClock((current) => ({ ...current, now: Date.now() })), 1000);
    return () => clearInterval(timer);
  }, [receipt?.serverNowUtc, receipt?.holdExpiresAtUtc]);

  const payOS = async () => {
    if (inFlight.current || !receipt || receipt.bookingId !== bookingId) return;
    const epoch = requestEpoch.current;
    inFlight.current = true;
    setBusy(true);
    setError("");
    try {
      const next = await startPayOSPayment(bookingId, receipt.priceRevision, receipt.totalAmount);
      if (epoch === requestEpoch.current) setReceipt((current) => newerPaymentReceipt(current, next));
    } catch (failure) {
      if (epoch === requestEpoch.current)
        setError(
          failure.response?.data?.message || "Chưa nhận được link payOS. Thử lại để dùng cùng giao dịch."
        );
    } finally {
      if (epoch === requestEpoch.current) {
        inFlight.current = false;
        setBusy(false);
      }
    }
  };

  useEffect(() => {
    if (
      !validId ||
      receipt?.bookingId !== bookingId ||
      !receipt?.payOSEnabled ||
      receipt.bookingStatus !== "PENDING" ||
      receipt.payment ||
      inFlight.current
    )
      return;
    const key = `${bookingId}:${receipt.priceRevision}`;
    if (autoQrKey.current === key) return;
    autoQrKey.current = key;
    payOS();
  }, [bookingId, validId, receipt]);
  const reload = async () => {
    const epoch = requestEpoch.current;
    try {
      const next = await loadBookingPayment(bookingId);
      if (epoch === requestEpoch.current) setReceipt((current) => newerPaymentReceipt(current, next));
    } catch (failure) {
      if (epoch === requestEpoch.current)
        setError(failure.response?.data?.message || "Không tải được trạng thái đơn.");
    }
  };
  const pendingAction = async (action) => {
    if (inFlight.current) return;
    const epoch = requestEpoch.current;
    inFlight.current = true;
    setBusy(true);
    setError("");
    try {
      await action(epoch);
    } catch (failure) {
      if (epoch === requestEpoch.current) {
        setError(failure.response?.data?.message || failure.message);
        await reload();
      }
    } finally {
      if (epoch === requestEpoch.current) {
        inFlight.current = false;
        setBusy(false);
      }
    }
  };
  const cancel = () => {
    if (!canCancel) return;
    return pendingAction(async (epoch) => {
      await cancelPendingBooking(bookingId);
      if (epoch !== requestEpoch.current) return;
      setCancelOpen(false);
      await reload();
    });
  };

  if (!validId)
    return (
      <div className="py-24 max-w-md mx-auto text-center space-y-4 px-4">
        <AlertCircle className="size-10 mx-auto text-muted-foreground" />
        <h1 className="text-xl font-bold">Chưa có mã đơn đặt sân</h1>
        <Button asChild>
          <Link to="/venues">Chọn sân</Link>
        </Button>
      </div>
    );

  const money = (amount) => Number(amount ?? 0).toLocaleString("vi-VN") + "đ";
  const remaining = receipt
    ? remainingHoldSeconds(receipt.holdExpiresAtUtc, receipt.serverNowUtc, clock.at, clock.now)
    : null;
  const confirmed = receipt?.bookingStatus === "CONFIRMED" && receipt.payment?.status === "SUCCESS";
  const expired =
    !confirmed &&
    (receipt?.bookingStatus === "EXPIRED" || (receipt?.bookingStatus === "PENDING" && remaining === 0));
  const closed = expired || ["CANCELLED", "REJECTED"].includes(receipt?.bookingStatus);
  const pending = receipt?.bookingStatus === "PENDING" && !closed;
  const canCancel = pending && details?.canCancel === true && receipt.payment?.status !== "SUCCESS";
  const canPayOS =
    receipt?.payOSEnabled &&
    pending &&
    !receipt.payment?.reconciliationReason &&
    (!receipt.payment || receipt.payment.provider === "PAYOS" || receipt.payment.orderCode) &&
    receipt.payment?.status !== "SUCCESS";
  const activeQR = canPayOS && receipt.payment?.status === "PENDING" && !receipt.payment.invalidationReason;
  const status = confirmed
    ? "Đã thanh toán"
    : expired
      ? "Đã hết hạn"
      : { PENDING: "Chờ thanh toán", CANCELLED: "Đã hủy", REJECTED: "Đã từ chối", CONFIRMED: "Đã xác nhận" }[
          receipt?.bookingStatus
        ] || "Đang cập nhật";
  const slots = groupPaymentSlots(details?.slots);
  const returnTarget = bookingReturnTarget(details);
  const date = (value) =>
    value ? new Date(value.slice(0, 10) + "T00:00:00").toLocaleDateString("vi-VN") : "Đang cập nhật";

  return (
    <div className="mx-auto max-w-6xl px-4 py-4 sm:px-6 space-y-3">
      <Link
        to="/my-bookings"
        className="inline-flex items-center gap-2 text-sm text-muted-foreground hover:text-foreground"
      >
        <ArrowLeft className="size-4" />
        Lịch đặt của tôi
      </Link>
      <div className="flex flex-wrap items-end justify-between gap-4">
        <div className="space-y-2">
          <p className="text-xs font-bold uppercase tracking-widest text-primary">SPORTHUB / ĐẶT SÂN</p>
          <h1 className="text-2xl font-extrabold tracking-tight sm:text-3xl">Thanh toán đặt sân</h1>
          <p className="text-sm text-muted-foreground">Hoàn tất thanh toán để sẵn sàng vào sân.</p>
        </div>
        {receipt && (
          <div className="flex flex-wrap items-center gap-3">
            <span
              className={`rounded-full border px-3 py-1.5 text-xs font-semibold ${confirmed ? "border-emerald-500/30 bg-emerald-500/10 text-emerald-700 dark:text-emerald-400" : closed ? "border-border bg-muted text-muted-foreground" : "border-amber-500/30 bg-amber-500/10 text-amber-800 dark:text-amber-300"}`}
            >
              {status}
            </span>
            {pending && remaining > 0 && (
              <span className="inline-flex items-center gap-2 rounded-full border border-border bg-card px-3 py-1.5 text-sm font-semibold tabular-nums">
                <Clock3 className="size-4 text-primary" />
                Giữ chỗ còn {Math.floor(remaining / 60)}:{String(remaining % 60).padStart(2, "0")}
              </span>
            )}
          </div>
        )}
      </div>
      {loading && <p role="status">Đang tải đơn từ server…</p>}
      {error && (
        <p
          role="alert"
          className="rounded-xl border border-destructive/30 bg-destructive/10 p-4 text-sm text-destructive"
        >
          {error}
        </p>
      )}
      {receipt && (
        <div className="grid items-start gap-6 lg:grid-cols-[minmax(0,1.1fr)_minmax(0,1fr)]">
          <Card className="order-2 min-w-0 rounded-2xl border-border bg-card py-0 lg:order-none lg:col-start-1 lg:row-start-1">
            <CardContent className="p-4 sm:p-5 space-y-4">
              <div className="flex items-center justify-between gap-3">
                <h2 className="text-lg font-bold">Thông tin đặt sân</h2>
                <span className="text-xs text-muted-foreground">Đơn #{receipt.bookingId}</span>
              </div>
              {detailsError && (
                <p role="alert" className="text-sm text-destructive">
                  {detailsError}
                </p>
              )}
              <div className="space-y-4">
                {slots.length ? (
                  slots.map((slot) => (
                    <div
                      key={slot.detailId}
                      className="rounded-xl border border-border bg-muted/30 p-4 space-y-2"
                    >
                      <h3 className="font-bold text-lg">{slot.courtName}</h3>
                      <p className="flex items-start gap-2 text-sm text-muted-foreground">
                        <MapPin className="mt-0.5 size-4 shrink-0" />
                        {slot.venueName}
                      </p>
                      <p className="flex flex-wrap items-center gap-x-4 gap-y-2 text-sm">
                        <span className="inline-flex items-center gap-2">
                          <CalendarDays className="size-4 text-primary" />
                          {date(slot.date)}
                        </span>
                        <span className="font-semibold">
                          {slot.startTime?.slice(0, 5)} – {slot.endTime?.slice(0, 5)}
                        </span>
                      </p>
                    </div>
                  ))
                ) : (
                  <p className="text-sm text-muted-foreground">
                    {date(receipt.bookingDate)} · Đang tải sân và khung giờ…
                  </p>
                )}
              </div>
              <dl className="space-y-3 text-sm">
                <div className="flex justify-between gap-4">
                  <dt className="text-muted-foreground">Mã đặt sân</dt>
                  <dd className="min-w-0 break-all text-right font-mono font-semibold">
                    {receipt.bookingCode || "#" + receipt.bookingId}
                  </dd>
                </div>
                <div className="flex justify-between gap-4">
                  <dt className="text-muted-foreground">Tạm tính</dt>
                  <dd>{money(receipt.subtotal)}</dd>
                </div>
                <div className="flex justify-between gap-4">
                  <dt className="text-muted-foreground">Voucher đã áp dụng</dt>
                  <dd className="break-all text-right font-semibold">
                    {receipt.voucherCode || "Không áp dụng"}
                  </dd>
                </div>
                <div className="flex justify-between gap-4">
                  <dt className="text-muted-foreground">Giảm giá</dt>
                  <dd>
                    {receipt.discount > 0 ? "−" : ""}
                    {money(receipt.discount)}
                  </dd>
                </div>
                <div className="flex items-center justify-between gap-4 border-t border-border pt-4">
                  <dt className="flex flex-wrap items-center gap-2 font-bold">
                    {receipt.payment?.isDemo ? (
                      <>
                        Giá đặt sân
                        <span className="rounded-full bg-amber-500/10 px-2 py-0.5 text-xs font-semibold text-amber-800 dark:text-amber-300">
                          Demo
                        </span>
                      </>
                    ) : (
                      "Tổng tiền"
                    )}
                  </dt>
                  <dd className="text-2xl font-extrabold text-primary tabular-nums">
                    {money(receipt.totalAmount)}
                  </dd>
                </div>
              </dl>
              <p className="flex items-center gap-2 text-xs text-muted-foreground">
                <ShieldCheck className="size-4 shrink-0" />
                Thông tin và số tiền được xác nhận bởi SportHub.
              </p>
            </CardContent>
          </Card>

          <Card className="order-1 min-w-0 rounded-2xl border-border bg-card py-0 lg:order-none lg:col-start-2 lg:row-span-2 lg:row-start-1">
            <CardContent className="p-4 sm:p-5 space-y-3">
              <h2 className="text-lg font-bold">Thanh toán</h2>
              {confirmed ? (
                <div className="py-6 text-center space-y-4" role="status">
                  <div className="mx-auto flex size-16 items-center justify-center rounded-full bg-emerald-500/10 text-emerald-700 dark:text-emerald-400">
                    <Check className="size-8" />
                  </div>
                  <h2 className="text-2xl font-bold">Đã xác nhận đặt sân</h2>
                  <p className="text-sm text-muted-foreground">
                    Thanh toán thành công. Hẹn gặp bạn trên sân!
                  </p>
                  <Button asChild className="w-full">
                    <Link to="/my-bookings">Xem lịch đặt của tôi</Link>
                  </Button>
                </div>
              ) : closed ? (
                <div className="py-6 text-center space-y-4" role="status">
                  <Clock3 className="mx-auto size-12 text-muted-foreground" />
                  <h2 className="text-2xl font-bold">{expired ? "Đã hết thời gian giữ chỗ" : status}</h2>
                  <p className="text-sm text-muted-foreground">
                    Vui lòng chọn lại khung giờ còn trống để tạo đơn mới.
                  </p>
                  {returnTarget ? (
                    <Button asChild className="w-full">
                      <Link to={returnTarget.to} state={returnTarget.state}>
                        Chọn lại khung giờ
                      </Link>
                    </Button>
                  ) : (
                    <Button className="w-full" disabled>
                      Đang tải thông tin sân…
                    </Button>
                  )}
                </div>
              ) : (
                <>
                  {receipt.onlinePaymentUnavailableReason && (
                    <p role="alert">{receipt.onlinePaymentUnavailableReason}</p>
                  )}
                  {receipt.payment && receipt.payment.provider === "HISTORICAL" && (
                    <p>Giao dịch lịch sử chỉ để đối soát; không thể tạo QR cho phương thức cũ.</p>
                  )}
                  <p className="text-sm text-muted-foreground">
                    Chuyển khoản qua payOS · tài khoản nhận tiền chung cho demo SportHub.
                  </p>
                  {activeQR ? (
                    <PayOSCheckout
                      payment={receipt.payment}
                      serverNow={receipt.serverNowUtc}
                      holdDeadline={receipt.holdExpiresAtUtc}
                      onRefresh={reload}
                      busy={busy}
                    />
                  ) : (
                    canPayOS && (
                      <Button className="w-full" disabled={busy} onClick={payOS}>
                        {busy ? "Đang tạo mã QR…" : "Thử lại QR payOS"}
                      </Button>
                    )
                  )}
                  {pending && remaining == null && (
                    <p className="text-sm text-muted-foreground">
                      Chưa xác minh được hạn giữ chỗ. Vui lòng tải lại đơn.
                    </p>
                  )}
                </>
              )}
              {receipt.payment?.reconciliationReason && (
                <p
                  role="alert"
                  className="rounded-xl bg-amber-500/10 p-4 text-sm text-amber-800 dark:text-amber-300"
                >
                  Giao dịch cần đối soát. Vui lòng liên hệ SportHub; không chuyển thêm tiền.
                </p>
              )}
              {!closed && !activeQR && receipt.payment?.orderCode && !receipt.payment.isDemo && (
                <div className="space-y-2 border-t border-border pt-4 text-sm">
                  <div className="flex justify-between gap-3">
                    <span className="text-muted-foreground">Số tiền chuyển khoản: </span>
                    <strong>{money(receipt.payment.amount)}</strong>
                  </div>
                  {receipt.payment.receivedAmount > 0 && (
                    <p className="text-muted-foreground">
                      {"Đã ghi nhận từ ngân hàng: "}
                      <strong className="text-foreground">{money(receipt.payment.receivedAmount)}</strong>
                    </p>
                  )}
                </div>
              )}
              {pollError && (
                <p role="alert" className="text-sm text-destructive">
                  {pollError}
                </p>
              )}
              {canCancel && (
                <div className="border-t border-border pt-4">
                  <Button
                    type="button"
                    variant="destructive"
                    className="w-full"
                    disabled={busy}
                    onClick={() => {
                      setError("");
                      setCancelOpen(true);
                    }}
                  >
                    Hủy đơn đặt sân
                  </Button>
                </div>
              )}
            </CardContent>
          </Card>
        </div>
      )}
      {canCancel && (
        <>
          <Dialog
            open={cancelOpen}
            onOpenChange={(open) => {
              if (!busy) setCancelOpen(open);
            }}
          >
            <DialogContent showCloseButton={false}>
              <DialogTitle>Hủy đơn đặt sân?</DialogTitle>
              <DialogDescription>Khung giờ này sẽ được mở lại cho người khác đặt.</DialogDescription>
              {error && (
                <p role="alert" className="text-sm text-destructive">
                  {error}
                </p>
              )}
              <DialogFooter>
                <Button variant="outline" autoFocus disabled={busy} onClick={() => setCancelOpen(false)}>
                  Giữ đơn
                </Button>
                <Button variant="destructive" disabled={busy} onClick={cancel}>
                  {busy ? "Đang hủy…" : "Xác nhận hủy"}
                </Button>
              </DialogFooter>
            </DialogContent>
          </Dialog>
        </>
      )}
    </div>
  );
}
