import { useEffect, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import { ArrowLeft, CalendarDays, Check, Clock3, MapPin, ShieldCheck } from 'lucide-react';
import { Card, CardContent } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { PayOSCheckout } from '@/components/shared/payos-checkout';
import { remainingHoldSeconds } from '@/components/shared/booking-hold';
import { recurringApi } from '@/services/recurringBookingService';
import {
  recurringDate,
  recurringMoney,
  recurringDateTime,
  recurringCountdown,
} from '@/services/recurring-selection.mjs';
import { shiftVenueDate } from '@/services/court-contract.mjs';

const history = "/my-bookings?tab=recurring";
const failureMessage = (error, fallback) =>
  ({
    401: "Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.",
    403: "Bạn không có quyền thanh toán nhóm đặt sân này.",
    404: "Không tìm thấy nhóm đặt sân hoặc dịch vụ thanh toán chưa khả dụng.",
  })[error?.response?.status] ||
  error?.response?.data?.message ||
  fallback;

function validate(detail, payment, id) {
  const group = detail?.group;
  if (
    group?.id !== id ||
    !Array.isArray(detail.sessions) ||
    ![group.subtotal, group.discountAmount, group.totalAmount].every(
      (value) => Number.isFinite(value) && value >= 0
    ) ||
    Math.abs(group.subtotal - group.discountAmount - group.totalAmount) > 0.005 ||
    (payment &&
      (payment.bookingGroupId !== id ||
        !Number.isFinite(payment.amount) ||
        payment.amount !== group.totalAmount))
  )
    throw new Error("Không xác minh được thông tin thanh toán. Vui lòng tải lại trạng thái.");
}

export function GroupPaymentPage({ groupId }) {
  const [snapshot, setSnapshot] = useState(null);
  const [loading, setLoading] = useState(true),
    [busy, setBusy] = useState(false);
  const [error, setError] = useState(""),
    [pollError, setPollError] = useState("");
  const [now, setNow] = useState(Date.now());
  const epoch = useRef(0),
    inFlight = useRef(false),
    expiredRead = useRef(null);

  function observe(detail, payment) {
    validate(detail, payment, groupId);
    const next = { detail, payment, observedAt: Date.now() };
    setSnapshot((current) => {
      if (current?.detail.group.id === groupId) {
        if (current.payment?.status === "SUCCESS" && payment?.status !== "SUCCESS") return current;
        const previousTime = current.payment?.serverNowUtc || current.detail.group.serverNowUtc;
        const nextTime = payment?.serverNowUtc || detail.group.serverNowUtc;
        if (Date.parse(previousTime) > Date.parse(nextTime)) return current;
      }
      return next;
    });
  }

  async function reload(silent = false) {
    if (inFlight.current) return;
    const current = epoch.current;
    inFlight.current = true;
    if (!silent) {
      setBusy(true);
      setError("");
    }
    try {
      const [detail, payment] = await Promise.all([
        recurringApi.group(groupId),
        recurringApi.groupPayment(groupId),
      ]);
      if (current === epoch.current) {
        observe(detail, payment);
        setPollError("");
      }
    } catch (failure) {
      if (current === epoch.current) {
        const message = failureMessage(
          failure,
          failure.message || "Chưa tải được trạng thái thanh toán. Vui lòng thử lại."
        );
        if (silent)
          setPollError("Chưa đọc được trạng thái mới. Chưa có xác nhận thanh toán; hãy tải lại để kiểm tra.");
        else setError(message);
      }
    } finally {
      if (current === epoch.current) {
        inFlight.current = false;
        setBusy(false);
        setLoading(false);
      }
    }
  }

  useEffect(() => {
    epoch.current += 1;
    inFlight.current = false;
    expiredRead.current = null;
    setSnapshot(null);
    setError("");
    setPollError("");
    setLoading(true);
    reload();
    return () => {
      epoch.current += 1;
    };
  }, [groupId]);

  const detail = snapshot?.detail.group.id === groupId ? snapshot.detail : null;
  const group = detail?.group,
    payment = detail ? snapshot.payment : null;
  const serverNow = payment?.serverNowUtc || group?.serverNowUtc;
  const holdDeadline = payment?.holdExpiresAtUtc || group?.holdExpiresAtUtc;
  const deadline =
    payment?.expiresAtUtc && Date.parse(payment.expiresAtUtc) < Date.parse(holdDeadline)
      ? payment.expiresAtUtc
      : holdDeadline;
  const remaining = detail ? remainingHoldSeconds(deadline, serverNow, snapshot.observedAt, now) : null;
  const groupStatus = payment?.groupStatus || group?.status;
  const confirmed = ["CONFIRMED", "COMPLETED"].includes(groupStatus);
  const reconcile = Boolean(payment?.reconciliationReason);
  const expired = !confirmed && (groupStatus === "EXPIRED" || (groupStatus === "PENDING" && remaining === 0));
  const closed = expired || ["CANCELLED", "REJECTED"].includes(groupStatus);
  const failed = payment?.status === "FAILED";
  const pending = groupStatus === "PENDING" && !closed && !reconcile && !failed;
  const canPay = pending && remaining > 0 && (!payment || payment.status === "PENDING");
  const activeQR = canPay && Boolean(payment?.qrCode || payment?.checkoutUrl);
  const status = reconcile
    ? "Cần kiểm tra giao dịch"
    : confirmed
      ? "Đã thanh toán"
      : expired
        ? "Đã hết hạn"
        : groupStatus === "CANCELLED"
          ? "Đã hủy"
          : failed
            ? "Giao dịch chưa thành công"
            : "Chờ thanh toán";

  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 1000);
    return () => clearInterval(timer);
  }, []);
  useEffect(() => {
    if (!pending || !detail) return;
    const timer = setInterval(() => reload(true), 3000);
    return () => clearInterval(timer);
  }, [groupId, pending, Boolean(detail)]);
  useEffect(() => {
    if (remaining === 0 && groupStatus === "PENDING" && expiredRead.current !== groupId) {
      expiredRead.current = groupId;
      reload(true);
    }
  }, [groupId, remaining, groupStatus]);

  async function pay() {
    if (inFlight.current || !canPay) return;
    const current = epoch.current;
    inFlight.current = true;
    setBusy(true);
    setError("");
    try {
      const next = await recurringApi.payGroup(groupId);
      if (current === epoch.current) {
        observe(detail, next);
        setPollError("");
      }
    } catch (failure) {
      if (current === epoch.current)
        setError(
          failureMessage(failure, "Chưa tạo được mã thanh toán. Hãy tải lại trạng thái trước khi thử lại.")
        );
    } finally {
      if (current === epoch.current) {
        inFlight.current = false;
        setBusy(false);
      }
    }
  }

  return (
    <div className="mx-auto max-w-6xl space-y-4 px-4 py-4 sm:px-6">
      <Link
        to={history}
        className="inline-flex items-center gap-2 text-sm text-muted-foreground hover:text-foreground"
      >
        <ArrowLeft className="size-4" aria-hidden="true" />
        Lịch đặt cố định
      </Link>
      <div className="flex flex-wrap items-end justify-between gap-3">
        <div className="space-y-2">
          <p className="text-xs font-bold uppercase tracking-widest text-muted-foreground">
            SPORTHUB / LỊCH CỐ ĐỊNH
          </p>
          <h1 className="text-2xl font-extrabold tracking-tight sm:text-3xl">Thanh toán đặt sân cố định</h1>
          <p className="text-sm text-muted-foreground">Thanh toán một lần cho toàn bộ lịch đã được duyệt.</p>
        </div>
        {group && (
          <div className="flex flex-wrap items-center gap-2">
            <span
              className={
                "rounded-full border px-3 py-1.5 text-xs font-semibold " +
                (confirmed && !reconcile ? "bg-accent text-success" : "bg-muted text-foreground")
              }
            >
              {status}
            </span>
            {pending && remaining > 0 && (
              <span className="inline-flex items-center gap-1.5 rounded-full border bg-card px-3 py-1.5 text-sm font-semibold tabular-nums">
                <Clock3 className="size-4" aria-hidden="true" />
                Giữ chỗ còn {recurringCountdown(remaining)}
              </span>
            )}
          </div>
        )}
      </div>
      {loading && (
        <p role="status" className="rounded-xl border bg-card p-5 text-sm">
          Đang tải thông tin thanh toán…
        </p>
      )}
      {error && (
        <div
          role="alert"
          className="space-y-3 rounded-xl border border-destructive/30 bg-destructive/10 p-4 text-sm text-destructive"
        >
          <p>{error}</p>
          <Button size="sm" variant="outline" disabled={busy} onClick={() => reload()}>
            Tải lại trạng thái
          </Button>
        </div>
      )}
      {group && (
        <div className="grid items-start gap-5 lg:grid-cols-[minmax(0,1.1fr)_minmax(0,1fr)]">
          <Card className="min-w-0 rounded-2xl py-0">
            <CardContent className="space-y-4 p-4 sm:p-5">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <h2 className="text-lg font-bold">Thông tin lịch cố định</h2>
                <span className="text-xs text-muted-foreground">Nhóm #{group.id}</span>
              </div>
              <div className="space-y-2 rounded-xl border bg-muted/30 p-4">
                <h3 className="text-lg font-bold">{group.courtName}</h3>
                <p className="flex items-start gap-2 text-sm text-muted-foreground">
                  <MapPin className="mt-0.5 size-4 shrink-0" aria-hidden="true" />
                  {group.venueName}
                </p>
                <p className="flex items-start gap-2 text-sm">
                  <CalendarDays className="mt-0.5 size-4 shrink-0" aria-hidden="true" />
                  {recurringDate(group.startDate)}
                  {" – "}
                  {recurringDate(shiftVenueDate(group.endDate.slice(0, 10), -1))}
                </p>
                <p className="text-sm font-medium">
                  {group.months} tháng · {group.sessionCount} buổi
                </p>
              </div>
              <dl className="space-y-3 text-sm">
                <div className="flex justify-between gap-3">
                  <dt className="text-muted-foreground">Tiền sân</dt>
                  <dd>{recurringMoney(group.subtotal)}</dd>
                </div>
                <div className="flex justify-between gap-3">
                  <dt className="text-muted-foreground">
                    Ưu đãi lịch cố định{group.discountPercent > 0 ? ` (${group.discountPercent}%)` : ""}
                  </dt>
                  <dd>
                    {group.discountAmount > 0 ? "−" : ""}
                    {recurringMoney(group.discountAmount)}
                  </dd>
                </div>
                <div className="flex flex-wrap items-baseline justify-between gap-2 border-t pt-4">
                  <dt className="font-bold">Tổng thanh toán</dt>
                  <dd className="text-2xl font-extrabold tabular-nums">
                    {recurringMoney(group.totalAmount)}
                  </dd>
                </div>
              </dl>
              <details className="rounded-xl border">
                <summary className="cursor-pointer px-3 py-3 text-sm font-semibold">
                  Xem {detail.sessions.length} buổi trong lịch
                </summary>
                <ul
                  aria-label="Các buổi trong nhóm thanh toán"
                  className="max-h-64 divide-y overflow-y-auto border-t px-3"
                >
                  {detail.sessions.map((session) => (
                    <li
                      key={session.id}
                      className="flex flex-wrap items-center justify-between gap-2 py-2.5 text-xs"
                    >
                      <span>
                        <time dateTime={session.bookingDate?.slice(0, 10)}>
                          {recurringDate(session.bookingDate)}
                        </time>
                        <span className="mt-1 block break-all font-mono text-muted-foreground">
                          {session.bookingCode || "#" + session.id}
                        </span>
                      </span>
                      <span className="font-semibold tabular-nums">
                        {recurringMoney(session.totalAmount)}
                      </span>
                    </li>
                  ))}
                </ul>
              </details>
              <p className="flex items-start gap-2 text-xs text-muted-foreground">
                <ShieldCheck className="size-4 shrink-0" aria-hidden="true" />
                Sau khi thanh toán, mỗi buổi có mã QR check-in riêng trong lịch đặt cố định.
              </p>
            </CardContent>
          </Card>
          <Card className="min-w-0 rounded-2xl py-0">
            <CardContent className="space-y-4 p-4 sm:p-5">
              <h2 className="text-lg font-bold">
                {confirmed && !reconcile ? "Thanh toán thành công" : "Thanh toán qua payOS"}
              </h2>
              {pending && remaining > 0 && (
                <p className="text-xs text-muted-foreground">
                  Thanh toán trước {recurringDateTime(deadline)} (giờ Việt Nam). Tối đa 24 giờ sau khi thống
                  nhất lịch, chậm nhất trước buổi đầu 48 giờ.
                </p>
              )}
              {reconcile ? (
                <div role="alert" className="space-y-3 rounded-xl border bg-muted/40 p-4 text-sm">
                  <p className="font-semibold">Giao dịch cần được kiểm tra</p>
                  <p>Vui lòng liên hệ SportHub để đối soát; không chuyển thêm tiền.</p>
                  <Button variant="outline" disabled={busy} onClick={() => reload()}>
                    Tải lại trạng thái
                  </Button>
                </div>
              ) : confirmed ? (
                <div role="status" className="space-y-4 py-5 text-center">
                  <span className="mx-auto grid size-14 place-items-center rounded-full bg-accent text-success">
                    <Check className="size-7" aria-hidden="true" />
                  </span>
                  <p className="font-bold">Toàn bộ lịch cố định đã được xác nhận</p>
                  <p className="text-sm text-muted-foreground">
                    Mở lịch đặt để xem từng buổi và lấy mã QR khi đến sân.
                  </p>
                  <Button asChild className="w-full">
                    <Link to={history}>Xem lịch và mã check-in</Link>
                  </Button>
                </div>
              ) : closed ? (
                <div role="status" className="space-y-4 py-5 text-center">
                  <Clock3 className="mx-auto size-10 text-muted-foreground" aria-hidden="true" />
                  <p className="font-bold">{expired ? "Đã hết thời gian thanh toán" : status}</p>
                  <p className="text-sm text-muted-foreground">
                    Lịch này không còn nhận thanh toán. Hãy kiểm tra lịch trống và gửi yêu cầu mới.
                  </p>
                  <Button asChild className="w-full">
                    <Link to={`/court-booking/${group.courtId}?mode=recurring`}>Chọn lại lịch cố định</Link>
                  </Button>
                </div>
              ) : failed ? (
                <div role="alert" className="space-y-3 text-sm">
                  <p>
                    Giao dịch chưa thành công. Hãy tải lại trạng thái hoặc liên hệ SportHub nếu tài khoản đã
                    bị trừ tiền.
                  </p>
                  <Button variant="outline" disabled={busy} onClick={() => reload()}>
                    Tải lại trạng thái
                  </Button>
                </div>
              ) : activeQR ? (
                <PayOSCheckout
                  payment={payment}
                  serverNow={serverNow}
                  holdDeadline={holdDeadline}
                  onRefresh={() => reload()}
                  busy={busy}
                />
              ) : (
                <div className="space-y-4">
                  <p className="text-sm text-muted-foreground">
                    Quét QR hoặc mở trang payOS để chuyển khoản đúng tổng tiền của cả lịch cố định.
                  </p>
                  {remaining == null && (
                    <p role="status" className="rounded-xl bg-muted p-3 text-sm">
                      Chưa xác minh được hạn thanh toán. Vui lòng tải lại trạng thái.
                    </p>
                  )}
                  <Button className="w-full" disabled={busy || !canPay} onClick={pay}>
                    {busy ? "Đang xử lý…" : "Tạo mã thanh toán"}
                  </Button>
                  <Button className="w-full" variant="outline" disabled={busy} onClick={() => reload()}>
                    Tải lại trạng thái
                  </Button>
                </div>
              )}
              {pollError && (
                <p role="alert" className="text-sm text-destructive">
                  {pollError}
                </p>
              )}
            </CardContent>
          </Card>
        </div>
      )}
    </div>
  );
}
