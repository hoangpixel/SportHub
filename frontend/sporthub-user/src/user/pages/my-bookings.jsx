import { useEffect, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { Search, Calendar, MapPin, ChevronRight, X } from 'lucide-react';
import { Card, CardContent } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { getMyBookings, getMyBooking, reviewError } from '@/services/reviewService';
import { cancelPendingBooking } from '@/services/pendingBookingService';
import { BookingHold } from '@/components/shared/booking-hold';
import { cn } from '@/services/utils';
import { RecurringHistory } from '@/user/components/recurring-history';

export default function UserMyBookingsPage() {
  const [activeTab, setActiveTab] = useState('all');
  const [params, setParams] = useSearchParams();
  const recurring = params.get('tab') === 'recurring' || params.has('recurringRequest');
  const selectTab = key => {
    if (key === 'recurring') setParams({ tab: 'recurring' });
    else {
      setActiveTab(key);
      if (recurring) setParams({});
    }
  };
  const [searchCode, setSearchCode] = useState('');
  const [bookings, setBookings] = useState([]);
  const [selectedBooking, setSelectedBooking] = useState(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [hasMore, setHasMore] = useState(false);
  const [cancelling, setCancelling] = useState(null);

  useEffect(() => {
    let active = true;
    getMyBookings().then(data => { if (active) { setBookings(data); setHasMore(data.length === 50); } })
      .catch(failure => { if (active) setError(reviewError(failure)); })
      .finally(() => { if (active) setLoading(false); });
    const timer = typeof window === 'undefined' ? null : setInterval(() => {
      getMyBookings(0, 50).then(data => { if (active) setBookings(previous => [...data, ...previous.filter(item => !data.some(fresh => fresh.id === item.id))]); }).catch(() => {});
    }, 15000);
    return () => { active = false; if (timer) clearInterval(timer); };
  }, []);

  const loadMore = async () => {
    setLoading(true); setError('');
    try { const data = await getMyBookings(bookings.length); setBookings(previous => [...previous, ...data]); setHasMore(data.length === 50); }
    catch (failure) { setError(reviewError(failure)); }
    finally { setLoading(false); }
  };
  const detail = async bookingId => {
    setError('');
    try { setSelectedBooking(await getMyBooking(bookingId)); }
    catch (failure) { setError(reviewError(failure)); }
  };
  const refreshBooking = async bookingId => {
    try { const data = await getMyBooking(bookingId); setBookings(previous => previous.map(item => item.id === bookingId ? data : item)); setSelectedBooking(previous => previous?.id === bookingId ? data : previous); }
    catch (failure) { setError(reviewError(failure)); }
  };
  const cancel = async bookingId => {
    if (cancelling != null) return;
    setCancelling(bookingId); setError('');
    try { await cancelPendingBooking(bookingId); }
    catch (failure) { setError(reviewError(failure)); }
    finally { await refreshBooking(bookingId); setCancelling(null); }
  };
  const filtered = bookings.filter(booking => (activeTab === 'all' || booking.status === activeTab)
    && (booking.bookingCode || String(booking.id)).toLowerCase().includes(searchCode.toLowerCase()));
  const money = value => value.toLocaleString('vi-VN') + 'đ';
  return (
    <div className="py-8 bg-background">
      <div className="mx-auto max-w-6xl px-4 sm:px-6 lg:px-8 space-y-6">
        <div>
          <span className="text-[11px] font-bold text-muted-foreground uppercase tracking-widest">LỊCH ĐẶT CỦA TÔI</span>
          <h1 className="text-2xl font-extrabold tracking-tight sm:text-3xl">Quản lý lịch đặt sân</h1>
          <p className="text-xs text-muted-foreground mt-1">Dữ liệu đơn và quyền đánh giá được xác nhận từ server.</p>
        </div>
        <div className="flex flex-col sm:flex-row gap-4 justify-between border-b border-border pb-4">
          <div className="flex flex-wrap gap-2">
            {[['all', 'Tất cả'], ['recurring', 'Đặt sân cố định'], ['CONFIRMED', 'Sắp tới'], ['PENDING', 'Chờ thanh toán'], ['EXPIRED', 'Hết hạn'], ['COMPLETED', 'Hoàn tất'], ['CANCELLED', 'Đã hủy'], ['REJECTED', 'Từ chối']].map(([key, label]) => (
              <button key={key} onClick={() => selectTab(key)} className={cn('rounded-full px-3 py-2 text-xs font-bold cursor-pointer', (recurring ? 'recurring' : activeTab) === key ? 'bg-foreground text-background' : 'bg-muted text-muted-foreground')}>{label}</button>
            ))}
          </div>
          <div className={cn("relative", recurring && "hidden")}><Search className="absolute left-3 top-2.5 size-4 text-muted-foreground" /><Input aria-label="Tìm mã booking" className="pl-9" placeholder="Tìm mã booking" value={searchCode} onChange={event => setSearchCode(event.target.value)} /></div>
        </div>
        {recurring ? <RecurringHistory /> : <>
        {loading && <p role="status">Đang tải lịch đặt…</p>}
        {error && <p role="alert" className="text-destructive">{error}</p>}
        {!loading && !filtered.length && <p className="text-sm text-muted-foreground">Chưa có đơn phù hợp trong dữ liệu đã tải.</p>}
        <div className="space-y-4">
          {filtered.map(booking => <Card key={booking.id} className="rounded-2xl border-border shadow-sm">
            <CardContent className="p-5 flex flex-col sm:flex-row gap-4 sm:items-center justify-between">
              <div className="space-y-2">
                <p className="font-mono text-xs font-bold">#{booking.id} · {booking.bookingCode}</p>
                <h2 className="font-bold">{booking.slots[0]?.courtName || 'Chưa xác minh sân'}</h2>
                <p className="text-xs text-muted-foreground flex items-center gap-1"><MapPin className="size-3.5" />{booking.slots[0]?.venueName}</p>
                <p className="text-xs font-mono flex gap-2 items-center"><Calendar className="size-3.5" />{booking.bookingDate?.slice(0, 10)} · {booking.status}</p>
                {booking.review && <p className="text-xs">Đã đánh giá {booking.review.rating}/5 sao</p>}
                {booking.review?.updatedAtUtc && <p className="text-xs text-muted-foreground">Đã chỉnh sửa</p>}
                {booking.status === 'PENDING' && <BookingHold deadline={booking.holdExpiresAtUtc} serverNow={booking.serverNowUtc} onExpired={() => refreshBooking(booking.id)} />}
              </div>
              <div className="space-y-3 sm:text-right">
                <p className="text-lg font-black font-mono">{money(booking.totalAmount)}</p>
                <div className="flex flex-wrap gap-2">
                  {booking.status === 'PENDING' && <Button asChild size="sm"><Link to={'/payment?bookingId=' + booking.id}>Thanh toán / đổi mã</Link></Button>}
                  {booking.canCancel && <Button size="sm" variant="destructive" disabled={cancelling != null} onClick={() => cancel(booking.id)}>Hủy đơn chờ</Button>}
                  {['CONFIRMED', 'CANCELLED'].includes(booking.status) && <Button asChild size="sm" variant="outline"><Link to={'/payment?bookingId=' + booking.id}>Thanh toán / hủy và hoàn mô phỏng</Link></Button>}
                  {booking.status === 'EXPIRED' && <Button asChild size="sm" variant="outline"><Link to="/venues">Chọn lại slot</Link></Button>}
                  {(booking.canReview || booking.review) && <Button asChild size="sm" variant="outline"><Link to={'/review-court?bookingId=' + booking.id}>{booking.review ? 'Xem đánh giá' : 'Viết đánh giá'}</Link></Button>}
                  {booking.review && <Button asChild size="sm" variant="outline"><Link to={'/review-court?bookingId=' + booking.id + '&edit=1'}>Sửa đánh giá</Link></Button>}
                  <Button size="sm" variant="ghost" onClick={() => detail(booking.id)}>Chi tiết <ChevronRight className="size-4" /></Button>
                </div>
              </div>
            </CardContent>
          </Card>)}
        </div>
        {hasMore && <Button variant="outline" disabled={loading} onClick={loadMore}>Tải thêm đơn</Button>}
        </>}
        {selectedBooking && <div className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-black/60 backdrop-blur-sm">
          <Card className="w-full max-w-2xl max-h-[90vh] overflow-y-auto rounded-2xl"><CardContent className="p-6 space-y-4">
            <div className="flex justify-between gap-3"><h2 className="font-bold text-xl">Đơn #{selectedBooking.id}</h2><Button variant="ghost" size="sm" aria-label="Đóng chi tiết" onClick={() => setSelectedBooking(null)}><X className="size-4" /></Button></div>
            <p className="font-mono text-xs break-all">{selectedBooking.bookingCode} · {selectedBooking.status}</p>
            {selectedBooking.slots.map(slot => <p className="text-sm" key={slot.detailId}>{slot.courtName} · {slot.date.slice(0, 10)} · {slot.startTime}–{slot.endTime} · {money(slot.price)}</p>)}
            <p>Tạm tính: {money(selectedBooking.subtotal)}</p><p>Giảm giá: {money(selectedBooking.discount)}</p><p className="font-bold">Tổng: {money(selectedBooking.totalAmount)}</p>
            <p className="text-xs text-muted-foreground">{selectedBooking.reviewBlockReason || 'Có thể đánh giá buổi chơi đã hoàn tất.'}</p>
            {selectedBooking.review && <p className="text-sm whitespace-pre-wrap">{selectedBooking.review.rating}/5 · {selectedBooking.review.comment || 'Không có nhận xét'}</p>}
          </CardContent></Card>
        </div>}
      </div>
    </div>
  );
}
