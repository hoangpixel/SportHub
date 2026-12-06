import { useState } from 'react';
import { Download, Search } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Tabs, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import { Sheet, SheetContent, SheetDescription, SheetHeader, SheetTitle } from '@/components/ui/sheet';
import { StatusBadge } from '@/components/shared';
import { runBookingOperation } from '@/services/adminBookingsService';
import { OpenPlayParticipants } from '@/admin/components/bookings/open-play-participants';

const orderStatus = {
  PENDING: ['Chờ thanh toán', 'warning'],
  CONFIRMED: ['Đã xác nhận', 'info'],
  COMPLETED: ['Hoàn thành', 'success'],
  CANCELLED: ['Đã hủy', 'destructive'],
  REJECTED: ['Đã từ chối', 'destructive'],
  EXPIRED: ['Hết hạn giữ chỗ', 'neutral'],
  UNVERIFIED: ['Chưa xác minh thanh toán', 'warning'],
};
const paymentStatus = {
  SUCCESS: ['Đã thanh toán', 'success'],
  PENDING: ['Đang chờ giao dịch', 'warning'],
  FAILED: ['Giao dịch thất bại', 'destructive'],
  NONE: ['Chưa có giao dịch', 'neutral'],
};
const usageStatus = {
  UPCOMING: ['Sắp diễn ra', 'info'],
  AWAITING_CHECK_IN: ['Chờ check-in', 'warning'],
  PLAYING: ['Đang chơi', 'success'],
  CHECKED_OUT: ['Đã check-out', 'neutral'],
  ELAPSED: ['Đã qua giờ chơi', 'neutral'],
  NONE: ['—', 'neutral'],
};
const actions = { CHECK_IN: 'Check-in', CHECK_OUT: 'Check-out', COMPLETE: 'Hoàn tất đơn' };
const tabs = [['ALL', 'Tất cả'], ...Object.entries(orderStatus).map(([key, [label]]) => [key, label]), ['PLAYING', 'Đang chơi']];
const matchesTab = (booking, tab) => tab === 'ALL' || booking.status === tab || (tab === 'PLAYING' && booking.usage === 'PLAYING');
const matchesSearch = (booking, query) => [code(booking), booking.customer.name]
  .some(value => value.toLocaleLowerCase('vi').includes(query));
const formatMoney = new Intl.NumberFormat('vi-VN', { style: 'currency', currency: 'VND' });
export const formatBookingMoney = amount => formatMoney.format(amount);
export const formatBookingDate = date => date.split('-').reverse().join('/');
const slotTime = slot => {
  if (!slot.startsAt || !slot.endsAt) return 'Chưa có giờ';
  const endDate = slot.endsAt.slice(0, 10);
  const nextDay = endDate !== slot.startsAt.slice(0, 10) ? ` (${formatBookingDate(endDate)})` : '';
  return `${slot.startsAt.slice(11, 16)}–${slot.endsAt.slice(11, 16)}${nextDay}`;
};
const location = booking => [...new Set(booking.slots.map(slot => [slot.venueName, slot.courtName].filter(Boolean).join(' · ')))]
  .filter(Boolean).join(', ') || '—';
const code = booking => booking.bookingCode || `#${booking.id}`;

function exportBookings(bookings) {
  const cell = value => {
    const raw = String(value ?? '');
    const safe = /^[\s\uFEFF]*[=+\-@]|^[\t\r\n]/.test(raw) ? "'" + raw : raw;
    return '"' + safe.replaceAll('"', '""') + '"';
  };
  const rows = [['Mã phiếu', 'Khách hàng', 'Cơ sở / Sân', 'Ngày chơi', 'Khung giờ', 'Tiền phải trả (VND)', 'Thanh toán', 'Trạng thái đơn', 'Sử dụng sân'],
    ...bookings.map(booking => [
      code(booking), booking.customer.name, location(booking), formatBookingDate(booking.date),
      booking.slots.map(slot => `${formatBookingDate(slot.date)} ${slotTime(slot)}`).join(', '), booking.totalAmount,
      paymentStatus[booking.payment?.status ?? 'NONE'][0], orderStatus[booking.status][0], usageStatus[booking.usage][0],
    ])];
  const csv = '\uFEFF' + rows.map(row => row.map(cell).join(',')).join('\r\n');
  const url = URL.createObjectURL(new Blob([csv], { type: 'text/csv;charset=utf-8' }));
  const link = document.createElement('a');
  link.href = url;
  link.download = 'dat-san.csv';
  link.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

function BookingBadge({ meta }) {
  return <StatusBadge tone={meta?.[1] ?? 'neutral'} className={meta?.[1] === 'warning' ? 'text-amber-900 dark:text-amber-200' : undefined}>
    {meta?.[0] ?? '—'}
  </StatusBadge>;
}

export function BookingsTable({ bookings, loading, onRefresh, initialBookingId = null }) {
  const [tab, setTab] = useState('ALL');
  const [query, setQuery] = useState('');
  const [activeId, setActiveId] = useState(initialBookingId);
  const matching = bookings.filter(booking => matchesSearch(booking, query.trim().toLocaleLowerCase('vi')));
  const rows = matching.filter(booking => matchesTab(booking, tab));
  const selected = bookings.find(booking => booking.id === activeId);

  return (
    <div className="flex flex-col gap-4">
      <div className="flex flex-wrap items-center gap-2">
        <div className="relative min-w-48">
          <Search className="pointer-events-none absolute left-2.5 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" />
          <Input value={query} onChange={event => setQuery(event.target.value)} placeholder="Mã phiếu, tên khách…"
            className="bg-card pl-8" aria-label="Tìm phiếu đặt" />
        </div>
        <Button variant="outline" onClick={() => exportBookings(rows)} disabled={loading || rows.length === 0}>
          <Download /> Xuất CSV
        </Button>
      </div>
      <Tabs value={tab} onValueChange={setTab}>
        <TabsList className="h-auto w-fit max-w-full flex-wrap justify-start">
          {tabs.map(([value, label]) => (
            <TabsTrigger key={value} value={value} className="gap-1.5 px-2.5">
              {label}
              <span className="rounded bg-background/80 px-1 font-mono text-xs">
                {matching.filter(booking => matchesTab(booking, value)).length}
              </span>
            </TabsTrigger>
          ))}
        </TabsList>
      </Tabs>
      <Card>
        <CardContent className="p-0">
          <Table>
            <TableHeader>
              <TableRow>
                <TableHead>Mã phiếu</TableHead>
                <TableHead>Khách hàng</TableHead>
                <TableHead>Cơ sở / Sân</TableHead>
                <TableHead>Ngày chơi</TableHead>
                <TableHead className="text-right">Tiền phải trả</TableHead>
                <TableHead>Thanh toán</TableHead>
                <TableHead>Trạng thái đơn</TableHead>
                <TableHead>Sử dụng sân</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {rows.map(booking => (
                <TableRow key={booking.id}>
                  <TableCell><Button variant="link" className="h-auto max-w-40 whitespace-normal break-all px-0 py-1 text-left font-mono"
                    onClick={() => setActiveId(booking.id)}>{code(booking)}</Button></TableCell>
                  <TableCell className="whitespace-normal">{booking.customer.name}</TableCell>
                  <TableCell className="whitespace-normal">{location(booking)}</TableCell>
                  <TableCell>{formatBookingDate(booking.date)}</TableCell>
                  <TableCell className="text-right font-mono">{formatBookingMoney(booking.totalAmount)}</TableCell>
                  <TableCell><BookingBadge meta={paymentStatus[booking.payment?.status ?? 'NONE']} /></TableCell>
                  <TableCell><BookingBadge meta={orderStatus[booking.status]} /></TableCell>
                  <TableCell><BookingBadge meta={usageStatus[booking.usage]} /></TableCell>
                </TableRow>
              ))}
              {rows.length === 0 && (
                <TableRow>
                  <TableCell colSpan={8} className="py-10 text-center text-muted-foreground">
                    {bookings.length ? 'Không có phiếu đặt phù hợp.' : 'Chưa có đơn trong khoảng ngày đã chọn'}
                  </TableCell>
                </TableRow>
              )}
            </TableBody>
          </Table>
        </CardContent>
      </Card>
      <BookingSheet key={selected?.id} booking={selected} loading={loading} onClose={() => setActiveId(null)} onRefresh={onRefresh} />
    </div>
  );
}

function BookingSheet({ booking, loading, onClose, onRefresh }) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  if (!booking) return null;

  async function operate() {
    setBusy(true);
    setError('');
    try {
      await runBookingOperation(booking);
    } catch (error) {
      setError(error.response?.status === 409
        ? 'Lịch sân hoặc trạng thái đơn vừa thay đổi. Danh sách đang được tải lại.'
        : 'Không thực hiện được thao tác. Danh sách đang được tải lại.');
    } finally {
      onRefresh();
      setBusy(false);
    }
  }

  return (
    <Sheet open onOpenChange={open => { if (!open) onClose(); }}>
      <SheetContent className="flex w-full flex-col gap-0 overflow-y-auto sm:max-w-md">
        <SheetHeader>
          <SheetTitle>Phiếu đặt sân {code(booking)}</SheetTitle>
          <SheetDescription>Ngày chơi {formatBookingDate(booking.date)}</SheetDescription>
        </SheetHeader>
        <div className="grid gap-5 px-4 pb-6">
          <section className="rounded-lg border p-3">
            <h3 className="text-sm text-muted-foreground">Khách đặt</h3>
            <p className="font-semibold">{booking.customer.name}</p>
            <p className="break-all text-sm">{[booking.customer.phone, booking.customer.email].filter(Boolean).join(' · ')}</p>
            {booking.createdBy && <p className="mt-2 text-sm text-muted-foreground">Người lập phiếu · {booking.createdBy.name}</p>}
          </section>
          {booking.bookingType === 'OPEN_PLAY' && <OpenPlayParticipants bookingId={booking.id} hostId={booking.customer.id} />}
          <dl className="grid grid-cols-[1fr_auto] items-center gap-2 text-sm">
            <dt>Trạng thái đơn</dt><dd><BookingBadge meta={orderStatus[booking.status]} /></dd>
            <dt>Thanh toán</dt><dd><BookingBadge meta={paymentStatus[booking.payment?.status ?? 'NONE']} /></dd>
            <dt>Sử dụng sân</dt><dd><BookingBadge meta={usageStatus[booking.usage]} /></dd>
            {booking.payment?.isMock && <dd className="col-span-2 text-muted-foreground">Giao dịch mô phỏng</dd>}
          </dl>
          <section className="grid gap-2">
            <h3 className="font-semibold">Khung giờ đặt</h3>
            {booking.slots.length === 0 && <p className="text-sm text-muted-foreground">Chưa có thông tin khung giờ.</p>}
            <ul className="divide-y rounded-lg border">
              {booking.slots.map(slot => (
                <li key={slot.id} className="flex items-center justify-between gap-3 px-3 py-2 text-sm">
                  <div>
                    <p className="font-medium">{[slot.venueName, slot.courtName].filter(Boolean).join(' · ') || 'Chưa có thông tin sân'}</p>
                    <p className="text-muted-foreground">{formatBookingDate(slot.date)} · {slotTime(slot)}</p>
                  </div>
                  <span className="shrink-0 font-mono">{formatBookingMoney(slot.price)}</span>
                </li>
              ))}
            </ul>
            <dl className="grid grid-cols-[1fr_auto] gap-2 rounded-lg bg-muted/50 p-3 text-sm">
              <dt>Tiền sân</dt><dd className="text-right">{formatBookingMoney(booking.subtotal)}</dd>
              <dt>Giảm giá {booking.voucherCode && <span className="text-muted-foreground">({booking.voucherCode})</span>}</dt>
              <dd className="text-right">{formatBookingMoney(booking.discount)}</dd>
              <dt className="font-semibold">Tiền phải trả</dt><dd className="text-right font-semibold">{formatBookingMoney(booking.totalAmount)}</dd>
            </dl>
          </section>
          {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
          {booking.action && <Button onClick={operate} disabled={busy || loading}>{actions[booking.action.type]}</Button>}
        </div>
      </SheetContent>
    </Sheet>
  );
}
