import { useState } from 'react';
import {
  Banknote,
  CalendarClock,
  CheckCircle2,
  Copy,
  Download,
  ExternalLink,
  Lock,
  QrCode,
  XCircle,
} from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Tabs, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import { Sheet, SheetContent, SheetDescription, SheetHeader, SheetTitle } from '@/components/ui/sheet';
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { PayOSCheckout } from '@/components/shared/payos-checkout';
import { hasPermission, hasRole } from '@/services/authz';
import { closeOpenPlay } from '@/services/openPlayService';
import {
  cancelAdminBooking,
  confirmAdminBookingCash,
  createAdminBookingPaymentQr,
  markAdminBookingRefunded,
  runBookingOperation,
  updateAdminOpenPlayJoinDeadline,
} from '@/services/adminBookingsService';
import { OpenPlayParticipants } from '@/admin/components/bookings/open-play-participants';
import { cn } from '@/services/utils';

const pillBase =
  'inline-flex items-center gap-1.5 rounded-full border px-2.5 py-0.5 text-xs font-medium whitespace-nowrap transition-colors';

const TONE = {
  // Nhóm phân loại (Loại & Thanh toán)
  indigo:
    'border-indigo-200/80 bg-indigo-50/80 text-indigo-700 dark:border-indigo-800/60 dark:bg-indigo-950/40 dark:text-indigo-300',
  violet:
    'border-violet-200/80 bg-violet-50/80 text-violet-700 dark:border-violet-800/60 dark:bg-violet-950/40 dark:text-violet-300',
  sky: 'border-sky-200/80 bg-sky-50/80 text-sky-700 dark:border-sky-800/60 dark:bg-sky-950/40 dark:text-sky-300',
  teal: 'border-teal-200/80 bg-teal-50/80 text-teal-700 dark:border-teal-800/60 dark:bg-teal-950/40 dark:text-teal-300',

  // Nhóm trạng thái nghiệp vụ
  amber:
    'border-amber-200/90 bg-amber-50/90 text-amber-800 dark:border-amber-800/60 dark:bg-amber-950/40 dark:text-amber-300',
  orange:
    'border-orange-300/90 bg-orange-50 text-orange-800 font-semibold dark:border-orange-800/70 dark:bg-orange-950/50 dark:text-orange-300',
  emerald:
    'border-emerald-200/90 bg-emerald-50/90 text-emerald-700 dark:border-emerald-800/60 dark:bg-emerald-950/40 dark:text-emerald-300',
  blue: 'border-blue-200/90 bg-blue-50/90 text-blue-700 dark:border-blue-800/60 dark:bg-blue-950/40 dark:text-blue-300',
  rose: 'border-rose-200/90 bg-rose-50/90 text-rose-700 dark:border-rose-800/60 dark:bg-rose-950/40 dark:text-rose-300',
  slate:
    'border-slate-200/90 bg-slate-100/80 text-slate-600 dark:border-slate-700/70 dark:bg-slate-800/60 dark:text-slate-300',
  zinc: 'border-zinc-200 bg-zinc-100/70 text-zinc-500 dark:border-zinc-800 dark:bg-zinc-900/60 dark:text-zinc-400',
};

const DOT_COLOR = {
  sky: 'bg-sky-500',
  amber: 'bg-amber-500',
  orange: 'bg-orange-500',
  emerald: 'bg-emerald-500',
  blue: 'bg-blue-500',
  rose: 'bg-rose-500',
  slate: 'bg-slate-400',
  zinc: 'bg-zinc-400',
};

const typeStyles = {
  PRIVATE: ['Private', 'teal'],
  OPEN_PLAY: ['Open Play', 'sky'],
};

function resolvePaymentBadge(payment) {
  if (payment?.status === 'SUCCESS') {
    if (payment.method === 'CASH') {
      return ['Tiền mặt', 'teal'];
    }
    return ['payOS / CK', 'sky'];
  }
  return ['Chưa thanh toán', 'slate'];
}

const orderStatus = {
  PENDING: ['Chờ thanh toán', 'amber'],
  CONFIRMED: ['Đã xác nhận', 'emerald'],
  COMPLETED: ['Hoàn thành', 'blue'],
  CANCELLED: ['Đã hủy', 'rose'],
  REJECTED: ['Đã từ chối', 'rose'],
  EXPIRED: ['Hết hạn giữ chỗ', 'zinc'],
  UNVERIFIED: ['Chưa xác minh thanh toán', 'orange'],
};

const refundStatusMeta = {
  REFUND_PENDING: ['Chờ hoàn tiền', 'orange'],
  REFUNDED: ['Đã hoàn tiền', 'emerald'],
};

const usageStatus = {
  UPCOMING: ['Sắp diễn ra', 'sky'],
  AWAITING_CHECK_IN: ['Chờ check-in', 'amber'],
  PLAYING: ['Đang chơi', 'emerald'],
  CHECKED_OUT: ['Đã check-out', 'slate'],
  ELAPSED: ['Đã qua giờ chơi', 'zinc'],
  NONE: null,
};

const actions = { CHECK_IN: 'Check-in', CHECK_OUT: 'Check-out', COMPLETE: 'Hoàn tất đơn' };
const tabs = [['ALL', 'Tất cả'], ...Object.entries(orderStatus).map(([key, [label]]) => [key, label])];

const formatMoney = new Intl.NumberFormat('vi-VN', { style: 'currency', currency: 'VND' });
export const formatBookingMoney = (amount) => formatMoney.format(amount);
export const formatBookingDate = (date) => date.split('-').reverse().join('/');
const slotTime = (slot) => {
  if (!slot.startsAt || !slot.endsAt) return 'Chưa có giờ';
  const endDate = slot.endsAt.slice(0, 10);
  const nextDay = endDate !== slot.startsAt.slice(0, 10) ? ` (${formatBookingDate(endDate)})` : '';
  return `${slot.startsAt.slice(11, 16)}–${slot.endsAt.slice(11, 16)}${nextDay}`;
};
const location = (booking) =>
  [...new Set(booking.slots.map((slot) => [slot.venueName, slot.courtName].filter(Boolean).join(' · ')))]
    .filter(Boolean)
    .join(', ') || '—';
const code = (booking) => booking.bookingCode || `#${booking.id}`;

function exportBookings(bookings) {
  const cell = (value) => {
    const raw = String(value ?? '');
    const safe = /^[\s\uFEFF]*[=+\-@]|^[\t\r\n]/.test(raw) ? "'" + raw : raw;
    return '"' + safe.replaceAll('"', '""') + '"';
  };
  const rows = [
    [
      'Mã phiếu',
      'Loại',
      'Khách hàng',
      'SĐT',
      'Cơ sở / Sân',
      'Ngày chơi',
      'Khung giờ',
      'Tiền phải trả (VND)',
      'Thanh toán',
      'Trạng thái đơn',
      'Hoàn tiền',
      'Sử dụng sân',
    ],
    ...bookings.map((booking) => [
      code(booking),
      typeStyles[booking.bookingType]?.[0] ?? 'Private',
      booking.customer.isGuest ? `${booking.customer.name} (Guest)` : booking.customer.name,
      booking.customer.phone || '',
      location(booking),
      formatBookingDate(booking.date),
      booking.slots.map((slot) => `${formatBookingDate(slot.date)} ${slotTime(slot)}`).join(', '),
      booking.totalAmount,
      resolvePaymentBadge(booking.payment)[0],
      orderStatus[booking.status]?.[0] ?? booking.status,
      refundStatusMeta[booking.refundStatus]?.[0] ?? '—',
      usageStatus[booking.usage]?.[0] ?? 'Chưa nhận sân',
    ]),
  ];
  const csv = '\uFEFF' + rows.map((row) => row.map(cell).join(',')).join('\r\n');
  const url = URL.createObjectURL(new Blob([csv], { type: 'text/csv;charset=utf-8' }));
  const link = document.createElement('a');
  link.href = url;
  link.download = 'dat-san.csv';
  link.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

function PillBadge({ meta, dot = false }) {
  if (!meta) return <span className="text-xs text-muted-foreground">—</span>;
  const [label, tone] = meta;
  return (
    <span className={cn(pillBase, TONE[tone] ?? TONE.slate)}>
      {dot && <span className={cn('size-1.5 shrink-0 rounded-full', DOT_COLOR[tone] ?? 'bg-slate-400')} />}
      {label}
    </span>
  );
}

export function BookingsTable({
  bookings,
  loading,
  onRefresh,
  initialBookingId = null,
  statusFilter = 'ALL',
  statusCounts = {},
  onStatusChange,
  canManageBookings = false,
  canRefund = false,
}) {
  const [activeId, setActiveId] = useState(initialBookingId);
  const selected = bookings.find((booking) => booking.id === activeId);

  return (
    <div className="flex flex-col gap-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <Tabs value={statusFilter} onValueChange={(val) => onStatusChange?.(val)}>
          <TabsList className="h-auto w-fit max-w-full flex-wrap justify-start">
            {tabs.map(([value, label]) => (
              <TabsTrigger key={value} value={value} className="gap-1.5 px-2.5">
                {label}
                <span className="rounded bg-background/80 px-1 font-mono text-xs">
                  {statusCounts[value] ?? 0}
                </span>
              </TabsTrigger>
            ))}
          </TabsList>
        </Tabs>
        <Button
          variant="outline"
          onClick={() => exportBookings(bookings)}
          disabled={loading || bookings.length === 0}
        >
          <Download /> Xuất CSV
        </Button>
      </div>

      <Card>
        <CardContent className="p-0">
          <Table>
            <TableHeader>
              <TableRow>
                <TableHead>Mã phiếu</TableHead>
                <TableHead>Loại</TableHead>
                <TableHead>Khách hàng</TableHead>
                <TableHead>Cơ sở / Sân</TableHead>
                <TableHead>Ngày chơi</TableHead>
                <TableHead className="text-right">Tiền phải trả</TableHead>
                <TableHead>Thanh toán</TableHead>
                <TableHead>Trạng thái đơn</TableHead>
                <TableHead>Hoàn tiền</TableHead>
                <TableHead>Sử dụng sân</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {bookings.map((booking) => (
                <TableRow key={booking.id}>
                  <TableCell>
                    <Button
                      variant="link"
                      className="h-auto max-w-40 whitespace-normal break-all px-0 py-1 text-left font-mono"
                      onClick={() => setActiveId(booking.id)}
                    >
                      {code(booking)}
                    </Button>
                  </TableCell>
                  <TableCell>
                    <PillBadge meta={typeStyles[booking.bookingType] ?? typeStyles.PRIVATE} />
                  </TableCell>
                  <TableCell className="whitespace-normal">
                    <span className="font-medium">{booking.customer.name}</span>
                    {booking.customer.isGuest && (
                      <span className="ml-1.5 rounded-md border border-slate-200 bg-slate-100/80 px-1.5 py-0.5 text-[10px] font-medium text-slate-600 dark:border-slate-700 dark:bg-slate-800 dark:text-slate-300">
                        Guest
                      </span>
                    )}
                    {booking.customer.phone && (
                      <span className="block text-xs text-muted-foreground">{booking.customer.phone}</span>
                    )}
                  </TableCell>
                  <TableCell className="whitespace-normal">{location(booking)}</TableCell>
                  <TableCell>{formatBookingDate(booking.date)}</TableCell>
                  <TableCell className="text-right font-mono">
                    {formatBookingMoney(booking.totalAmount)}
                  </TableCell>
                  <TableCell>
                    <PillBadge meta={resolvePaymentBadge(booking.payment)} />
                  </TableCell>
                  <TableCell>
                    <PillBadge meta={orderStatus[booking.status]} dot />
                  </TableCell>
                  <TableCell>
                    <PillBadge meta={refundStatusMeta[booking.refundStatus]} dot />
                  </TableCell>
                  <TableCell>
                    <PillBadge meta={usageStatus[booking.usage]} dot />
                  </TableCell>
                </TableRow>
              ))}
              {bookings.length === 0 && (
                <TableRow>
                  <TableCell colSpan={10} className="py-10 text-center text-muted-foreground">
                    Không có phiếu đặt phù hợp bộ lọc hiện tại.
                  </TableCell>
                </TableRow>
              )}
            </TableBody>
          </Table>
        </CardContent>
      </Card>

      <BookingSheet
        key={selected?.id}
        booking={selected}
        loading={loading}
        canManageBookings={canManageBookings}
        canRefund={canRefund}
        onClose={() => setActiveId(null)}
        onRefresh={onRefresh}
      />
    </div>
  );
}

function BookingSheet({ booking, loading, canManageBookings, canRefund, onClose, onRefresh }) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');

  // QR payment modal
  const [qrReceipt, setQrReceipt] = useState(null);
  const [qrCopied, setQrCopied] = useState(false);

  // Cash confirm form
  const [cashOpen, setCashOpen] = useState(false);
  const [cashNote, setCashNote] = useState('');

  // Cancel form
  const [cancelOpen, setCancelOpen] = useState(false);
  const [cancelReason, setCancelReason] = useState('');

  // Refund mark-paid form
  const [refundOpen, setRefundOpen] = useState(false);
  const [refundNote, setRefundNote] = useState('');

  // Edit JoinDeadline form
  const [deadlineOpen, setDeadlineOpen] = useState(false);
  const [deadlineValue, setDeadlineValue] = useState(() =>
    booking?.joinDeadline ? booking.joinDeadline.slice(0, 16) : ''
  );
  const [deadlineReason, setDeadlineReason] = useState('');

  // Close Open Play manually
  const [closeOpenPlayOpen, setCloseOpenPlayOpen] = useState(false);
  const [closeOpenPlayReason, setCloseOpenPlayReason] = useState('');

  if (!booking) return null;

  const isExpired = booking.status === 'EXPIRED';
  const canCreateQr =
    !isExpired && canManageBookings && booking.status === 'PENDING' && booking.payment?.status !== 'SUCCESS';
  const canConfirmCash =
    !isExpired && canManageBookings && booking.status === 'PENDING' && booking.payment?.status !== 'SUCCESS';
  const canCancel =
    !isExpired &&
    canManageBookings &&
    !booking.hasUsage &&
    ['PENDING', 'CONFIRMED', 'UNVERIFIED'].includes(booking.status);
  const canMarkRefunded = canRefund && booking.refundStatus === 'REFUND_PENDING';
  const canEditDeadline =
    canManageBookings &&
    booking.bookingType === 'OPEN_PLAY' &&
    booking.status === 'CONFIRMED' &&
    !booking.openPlayClosedAt;
  const canCloseOpenPlay =
    booking.bookingType === 'OPEN_PLAY' &&
    booking.status === 'CONFIRMED' &&
    !booking.openPlayClosedAt &&
    hasPermission(['MANAGE_OPEN_PLAY_PARTICIPANTS']) &&
    hasRole(['ADMIN', 'OWNER']);

  async function operate() {
    setBusy(true);
    setError('');
    setNotice('');
    try {
      await runBookingOperation(booking);
      setNotice('Đã thực hiện thao tác vận hành sân.');
    } catch (err) {
      setError(
        err.response?.data?.message ||
          (err.response?.status === 409
            ? 'Lịch sân hoặc trạng thái đơn vừa thay đổi. Danh sách đang được tải lại.'
            : 'Không thực hiện được thao tác.')
      );
    } finally {
      onRefresh();
      setBusy(false);
    }
  }

  async function openPaymentQr() {
    setBusy(true);
    setError('');
    setNotice('');
    setQrCopied(false);
    try {
      const receipt = await createAdminBookingPaymentQr(booking.id);
      setQrReceipt(receipt);
    } catch (err) {
      setError(err.response?.data?.message || 'Không tạo được mã QR thanh toán payOS.');
      if (err.response?.status === 409) onRefresh();
    } finally {
      setBusy(false);
    }
  }

  async function copyCheckoutUrl() {
    const url = qrReceipt?.payment?.checkoutUrl;
    if (!url) return;
    try {
      await navigator.clipboard.writeText(url);
      setQrCopied(true);
    } catch {
      setError(`Link thanh toán: ${url}`);
    }
  }

  async function submitConfirmCash(event) {
    event.preventDefault();
    setBusy(true);
    setError('');
    setNotice('');
    try {
      await confirmAdminBookingCash(booking.id, {
        requestId: crypto.randomUUID(),
        receivedAmount: booking.totalAmount,
        note: cashNote.trim() || null,
      });
      setCashOpen(false);
      setCashNote('');
      setNotice('Đã xác nhận thu tiền mặt và chuyển đơn sang Đã xác nhận.');
      onRefresh();
    } catch (err) {
      setError(err.response?.data?.message || 'Không xác nhận được thanh toán tiền mặt.');
      if (err.response?.status === 409) onRefresh();
    } finally {
      setBusy(false);
    }
  }

  async function submitCancel(event) {
    event.preventDefault();
    if (!cancelReason.trim()) return;
    setBusy(true);
    setError('');
    setNotice('');
    try {
      await cancelAdminBooking(booking.id, cancelReason.trim());
      setCancelOpen(false);
      setCancelReason('');
      setNotice('Đã hủy đơn đặt sân.');
      onRefresh();
    } catch (err) {
      setError(err.response?.data?.message || 'Không hủy được đơn đặt sân.');
      if (err.response?.status === 409) onRefresh();
    } finally {
      setBusy(false);
    }
  }

  async function submitMarkRefunded(event) {
    event.preventDefault();
    setBusy(true);
    setError('');
    setNotice('');
    try {
      await markAdminBookingRefunded(booking.id, refundNote.trim());
      setRefundOpen(false);
      setRefundNote('');
      setNotice('Đã xác nhận hoàn tiền thành công.');
      onRefresh();
    } catch (err) {
      setError(err.response?.data?.message || 'Không cập nhật được trạng thái hoàn tiền.');
    } finally {
      setBusy(false);
    }
  }

  async function submitDeadline(event) {
    event.preventDefault();
    if (!deadlineValue) return;
    setBusy(true);
    setError('');
    setNotice('');
    try {
      await updateAdminOpenPlayJoinDeadline(booking.id, {
        joinDeadline: `${deadlineValue}:00`,
        reason: deadlineReason.trim() || null,
      });
      setDeadlineOpen(false);
      setDeadlineReason('');
      setNotice('Đã cập nhật thời gian chốt tham gia Open Play.');
      onRefresh();
    } catch (err) {
      setError(err.response?.data?.message || 'Không cập nhật được thời gian chốt.');
    } finally {
      setBusy(false);
    }
  }

  async function submitCloseOpenPlay(event) {
    event.preventDefault();
    if (!closeOpenPlayReason.trim()) return;
    setBusy(true);
    setError('');
    setNotice('');
    try {
      await closeOpenPlay(booking.id, closeOpenPlayReason.trim());
      setCloseOpenPlayOpen(false);
      setCloseOpenPlayReason('');
      setNotice('Đã đóng nhận người thủ công cho buổi Open Play.');
      onRefresh();
    } catch (err) {
      setError(err.response?.data?.message || 'Không thể đóng nhận người cho buổi Open Play.');
    } finally {
      setBusy(false);
    }
  }

  return (
    <>
      <Sheet
        open
        onOpenChange={(open) => {
          if (!open) onClose();
        }}
      >
        <SheetContent className="flex w-full flex-col gap-0 overflow-y-auto sm:max-w-lg">
          <SheetHeader>
            <SheetTitle>Phiếu đặt sân {code(booking)}</SheetTitle>
            <SheetDescription>
              {booking.bookingType === 'OPEN_PLAY' ? 'Open Play' : 'Private Booking'}
              {" · Ngày chơi "}
              {formatBookingDate(booking.date)}
            </SheetDescription>
          </SheetHeader>
          <div className="grid gap-5 px-4 pb-6">
            <section className="rounded-lg border p-3">
              <h3 className="text-sm text-muted-foreground">Khách đặt</h3>
              <p className="font-semibold">
                {booking.customer.name}
                {booking.customer.isGuest && (
                  <span className="ml-2 rounded-md border border-slate-200 bg-slate-100/80 px-1.5 py-0.5 text-xs font-medium text-slate-600 dark:border-slate-700 dark:bg-slate-800 dark:text-slate-300">
                    Khách vãng lai
                  </span>
                )}
              </p>
              <p className="break-all text-sm">
                {[booking.customer.phone, booking.customer.email].filter(Boolean).join(' · ')}
              </p>
              {booking.createdBy && (
                <p className="mt-2 text-sm text-muted-foreground">
                  Người lập phiếu · {booking.createdBy.name}
                </p>
              )}
            </section>

            {booking.bookingType === 'OPEN_PLAY' && (
              <OpenPlayParticipants
                bookingId={booking.id}
                hostId={booking.customer.id}
                canAdd={booking.status === 'CONFIRMED' && !booking.openPlayClosedAt}
                canRemove={booking.status === 'CONFIRMED' && !booking.openPlayClosedAt}
                onChanged={onRefresh}
              />
            )}

            <dl className="grid grid-cols-[1fr_auto] items-center gap-2 text-sm">
              <dt>Loại</dt>
              <dd>
                <PillBadge meta={typeStyles[booking.bookingType] ?? typeStyles.PRIVATE} />
              </dd>
              <dt>Trạng thái đơn</dt>
              <dd>
                <PillBadge meta={orderStatus[booking.status]} dot />
              </dd>
              <dt>Thanh toán</dt>
              <dd>
                <PillBadge meta={resolvePaymentBadge(booking.payment)} />
              </dd>
              {booking.payment?.reconciliationReason && (
                <>
                  <dt>Đối soát</dt>
                  <dd className="font-mono text-xs text-amber-700 dark:text-amber-300">
                    {booking.payment.reconciliationReason}
                  </dd>
                </>
              )}
              {refundStatusMeta[booking.refundStatus] && (
                <>
                  <dt>Hoàn tiền</dt>
                  <dd>
                    <PillBadge meta={refundStatusMeta[booking.refundStatus]} dot />
                  </dd>
                  {booking.refundAmount != null && (
                    <>
                      <dt>Số tiền hoàn</dt>
                      <dd className="font-mono font-semibold">{formatBookingMoney(booking.refundAmount)}</dd>
                    </>
                  )}
                </>
              )}
              <dt>Sử dụng sân</dt>
              <dd>
                <PillBadge meta={usageStatus[booking.usage]} dot />
              </dd>
              {booking.joinDeadline && (
                <>
                  <dt>Hạn chốt Open Play</dt>
                  <dd className="font-mono text-xs">
                    {booking.joinDeadline.slice(0, 16).replace('T', ' ')} (UTC+7)
                  </dd>
                </>
              )}
              {booking.openPlayClosedAt && (
                <dd className="col-span-2 rounded bg-muted p-2 text-xs">
                  Đã đóng nhận người lúc {booking.openPlayClosedAt.slice(0, 16).replace('T', ' ')} (UTC+7)
                </dd>
              )}
              {booking.cancelReasonText && (
                <dd className="col-span-2 rounded bg-destructive/10 p-2 text-xs text-destructive">
                  Lý do hủy: {booking.cancelReasonText}
                </dd>
              )}
              {booking.refundNote && (
                <dd className="col-span-2 rounded bg-muted p-2 text-xs">
                  Ghi chú hoàn tiền: {booking.refundNote}
                </dd>
              )}
            </dl>

            <section className="grid gap-2">
              <h3 className="font-semibold">Khung giờ đặt</h3>
              {booking.slots.length === 0 && (
                <p className="text-sm text-muted-foreground">Chưa có thông tin khung giờ.</p>
              )}
              <ul className="divide-y rounded-lg border">
                {booking.slots.map((slot) => (
                  <li key={slot.id} className="flex items-center justify-between gap-3 px-3 py-2 text-sm">
                    <div>
                      <p className="font-medium">
                        {[slot.venueName, slot.courtName].filter(Boolean).join(' · ') ||
                          'Chưa có thông tin sân'}
                      </p>
                      <p className="text-muted-foreground">
                        {formatBookingDate(slot.date)} · {slotTime(slot)}
                      </p>
                    </div>
                    <span className="shrink-0 font-mono">{formatBookingMoney(slot.price)}</span>
                  </li>
                ))}
              </ul>
              <dl className="grid grid-cols-[1fr_auto] gap-2 rounded-lg bg-muted/50 p-3 text-sm">
                <dt>Tiền sân</dt>
                <dd className="text-right">{formatBookingMoney(booking.subtotal)}</dd>
                <dt>
                  {"Giảm giá "}
                  {booking.voucherCode && (
                    <span className="text-muted-foreground">({booking.voucherCode})</span>
                  )}
                </dt>
                <dd className="text-right">{formatBookingMoney(booking.discount)}</dd>
                <dt className="font-semibold">Tiền phải trả</dt>
                <dd className="text-right font-semibold">{formatBookingMoney(booking.totalAmount)}</dd>
              </dl>
            </section>

            {error && (
              <p
                role="alert"
                className="rounded-md border border-destructive/40 p-2.5 text-sm text-destructive"
              >
                {error}
              </p>
            )}
            {notice && (
              <p
                role="status"
                className="rounded-md border border-emerald-500/40 p-2.5 text-sm text-emerald-700 dark:text-emerald-300"
              >
                {notice}
              </p>
            )}

            <div className="grid gap-2">
              {booking.action && (
                <Button onClick={operate} disabled={busy || loading}>
                  {actions[booking.action.type]}
                </Button>
              )}

              {canCreateQr && (
                <Button type="button" variant="outline" disabled={busy || loading} onClick={openPaymentQr}>
                  <QrCode className="size-4" /> Tạo QR thanh toán
                </Button>
              )}

              {canConfirmCash && !cashOpen && (
                <Button
                  type="button"
                  variant="default"
                  disabled={busy || loading}
                  onClick={() => setCashOpen(true)}
                >
                  <Banknote className="size-4" /> Xác nhận thu tiền mặt (
                  {formatBookingMoney(booking.totalAmount)})
                </Button>
              )}
              {cashOpen && (
                <form onSubmit={submitConfirmCash} className="grid gap-2 rounded-lg border p-3">
                  <p className="text-sm font-semibold">Xác nhận thanh toán Tiền mặt</p>
                  <p className="text-xs text-muted-foreground">
                    Số tiền cần thu: <strong>{formatBookingMoney(booking.totalAmount)}</strong>
                  </p>
                  <Input
                    placeholder="Ghi chú (tùy chọn)"
                    maxLength={500}
                    value={cashNote}
                    onChange={(e) => setCashNote(e.target.value)}
                  />
                  <div className="flex gap-2">
                    <Button
                      type="button"
                      variant="outline"
                      disabled={busy}
                      onClick={() => setCashOpen(false)}
                    >
                      Đóng
                    </Button>
                    <Button type="submit" disabled={busy}>
                      {busy ? 'Đang xử lý…' : 'Xác nhận đã thu tiền mặt'}
                    </Button>
                  </div>
                </form>
              )}

              {canEditDeadline && !deadlineOpen && (
                <Button
                  type="button"
                  variant="outline"
                  disabled={busy || loading}
                  onClick={() => setDeadlineOpen(true)}
                >
                  <CalendarClock className="size-4" /> Sửa thời gian chốt tham gia
                </Button>
              )}
              {deadlineOpen && (
                <form onSubmit={submitDeadline} className="grid gap-2 rounded-lg border p-3">
                  <p className="text-sm font-semibold">
                    Sửa hạn chốt tham gia (trước giờ chơi ≥ 1 tiếng · UTC+7)
                  </p>
                  <Input
                    type="datetime-local"
                    required
                    value={deadlineValue}
                    onChange={(e) => setDeadlineValue(e.target.value)}
                  />
                  <Input
                    placeholder="Lý do chỉnh sửa (tùy chọn)"
                    maxLength={500}
                    value={deadlineReason}
                    onChange={(e) => setDeadlineReason(e.target.value)}
                  />
                  <div className="flex gap-2">
                    <Button
                      type="button"
                      variant="outline"
                      disabled={busy}
                      onClick={() => setDeadlineOpen(false)}
                    >
                      Đóng
                    </Button>
                    <Button type="submit" disabled={busy || !deadlineValue}>
                      {busy ? 'Đang lưu…' : 'Lưu hạn chốt'}
                    </Button>
                  </div>
                </form>
              )}

              {canCloseOpenPlay && !closeOpenPlayOpen && (
                <Button
                  type="button"
                  variant="outline"
                  disabled={busy || loading}
                  onClick={() => setCloseOpenPlayOpen(true)}
                >
                  <Lock className="size-4" /> Đóng nhận người thủ công
                </Button>
              )}
              {closeOpenPlayOpen && (
                <form onSubmit={submitCloseOpenPlay} className="grid gap-2 rounded-lg border p-3">
                  <p className="text-sm font-semibold">Đóng nhận người cho buổi Open Play</p>
                  <Input
                    required
                    minLength={1}
                    maxLength={500}
                    placeholder="Nhập lý do đóng nhận người..."
                    value={closeOpenPlayReason}
                    onChange={(e) => setCloseOpenPlayReason(e.target.value)}
                  />
                  <div className="flex gap-2">
                    <Button
                      type="button"
                      variant="outline"
                      disabled={busy}
                      onClick={() => setCloseOpenPlayOpen(false)}
                    >
                      Đóng
                    </Button>
                    <Button type="submit" disabled={busy || !closeOpenPlayReason.trim()}>
                      {busy ? 'Đang xử lý…' : 'Xác nhận đóng nhận người'}
                    </Button>
                  </div>
                </form>
              )}

              {canMarkRefunded && !refundOpen && (
                <Button
                  type="button"
                  variant="outline"
                  disabled={busy || loading}
                  onClick={() => setRefundOpen(true)}
                >
                  <CheckCircle2 className="size-4" /> Xác nhận đã hoàn tiền
                </Button>
              )}
              {refundOpen && (
                <form onSubmit={submitMarkRefunded} className="grid gap-2 rounded-lg border p-3">
                  <p className="text-sm font-semibold">
                    Xác nhận đã hoàn tiền ({formatBookingMoney(booking.refundAmount ?? booking.totalAmount)})
                  </p>
                  <Input
                    placeholder="Ghi chú hoàn tiền (tùy chọn)"
                    maxLength={500}
                    value={refundNote}
                    onChange={(e) => setRefundNote(e.target.value)}
                  />
                  <div className="flex gap-2">
                    <Button
                      type="button"
                      variant="outline"
                      disabled={busy}
                      onClick={() => setRefundOpen(false)}
                    >
                      Đóng
                    </Button>
                    <Button type="submit" disabled={busy}>
                      {busy ? 'Đang xử lý…' : 'Xác nhận đã hoàn'}
                    </Button>
                  </div>
                </form>
              )}

              {canCancel && !cancelOpen && (
                <Button
                  type="button"
                  variant="destructive"
                  disabled={busy || loading}
                  onClick={() => setCancelOpen(true)}
                >
                  <XCircle className="size-4" /> Hủy đơn đặt sân
                </Button>
              )}
              {cancelOpen && (
                <form
                  onSubmit={submitCancel}
                  className="grid gap-2 rounded-lg border border-destructive/40 p-3"
                >
                  <p className="text-sm font-semibold text-destructive">Hủy đơn đặt sân</p>
                  <Input
                    required
                    minLength={1}
                    maxLength={500}
                    placeholder="Nhập lý do hủy (bắt buộc)..."
                    value={cancelReason}
                    onChange={(e) => setCancelReason(e.target.value)}
                  />
                  <div className="flex gap-2">
                    <Button
                      type="button"
                      variant="outline"
                      disabled={busy}
                      onClick={() => setCancelOpen(false)}
                    >
                      Quay lại
                    </Button>
                    <Button type="submit" variant="destructive" disabled={busy || !cancelReason.trim()}>
                      {busy ? 'Đang hủy…' : 'Xác nhận hủy'}
                    </Button>
                  </div>
                </form>
              )}
            </div>
          </div>
        </SheetContent>
      </Sheet>

      <Dialog
        open={Boolean(qrReceipt)}
        onOpenChange={(open) => {
          if (!open) setQrReceipt(null);
        }}
      >
        <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-md">
          <DialogHeader>
            <DialogTitle>QR thanh toán payOS · {code(booking)}</DialogTitle>
            <DialogDescription>
              Quét mã QR hoặc gửi liên kết thanh toán dưới đây cho khách ({booking.customer.name}).
            </DialogDescription>
          </DialogHeader>
          {qrReceipt?.payment && (
            <div className="space-y-4">
              <PayOSCheckout
                payment={qrReceipt.payment}
                serverNow={qrReceipt.serverNowUtc}
                holdDeadline={qrReceipt.holdExpiresAtUtc}
                onRefresh={openPaymentQr}
                busy={busy}
              />
              {qrReceipt.payment.checkoutUrl && (
                <div className="space-y-2">
                  <div className="flex items-center gap-2">
                    <Input readOnly value={qrReceipt.payment.checkoutUrl} className="font-mono text-xs" />
                    <Button type="button" variant="outline" size="sm" onClick={copyCheckoutUrl}>
                      <Copy className="size-4" /> {qrCopied ? 'Đã chép' : 'Sao chép'}
                    </Button>
                  </div>
                  <Button asChild variant="outline" className="w-full" size="sm">
                    <a href={qrReceipt.payment.checkoutUrl} target="_blank" rel="noreferrer">
                      <ExternalLink className="size-4" /> Mở trang thanh toán payOS
                    </a>
                  </Button>
                </div>
              )}
            </div>
          )}
        </DialogContent>
      </Dialog>
    </>
  );
}
