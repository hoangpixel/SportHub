import { getDefaultCourtImage } from '@/services/venueService';
import { useState, useRef, useEffect } from 'react';
import { useNavigate, useLocation, Link } from 'react-router-dom';
import { AlertCircle } from 'lucide-react';
import { createPrivateBooking } from '@/services/bookingService';
import { getPrivateBookingQuote } from '@/services/bookingQuote';
import { getAvailability } from '@/services/venueService';
import { getCurrentUser } from '@/services/authz';
import { Card, CardContent } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';

export default function UserBookingConfirmPage() {
  const navigate = useNavigate();
  const location = useLocation();

  const bookingState = location.state;
  const hasValidBookingState = Boolean(bookingState?.court && /^\d{4}-\d{2}-\d{2}$/.test(bookingState.date || '')
    && Array.isArray(bookingState.selectedSlots) && bookingState.selectedSlots.length > 0
    && bookingState.selectedSlots.every(slot => slot && Number.isInteger(slot.id) && slot.id > 0
      && typeof slot.price === 'number' && Number.isFinite(slot.price) && slot.price >= 0));

  const [note, setNote] = useState('');
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState('');
  const [refreshedSlots, setRefreshedSlots] = useState(null);
  const [slotConflict, setSlotConflict] = useState(false);
  const inFlight = useRef(false);
  const attempt = useRef(null);
  const requestId = useRef(bookingState?.requestId || crypto.randomUUID());
  const currentUser = getCurrentUser();
  const [quote, setQuote] = useState(null);
  const [voucherInput, setVoucherInput] = useState('');
  const [quoting, setQuoting] = useState(false);
  const quoteVersion = useRef(0);
  const quoteBusy = useRef(false);

  const loadQuote = async voucherCode => {
    if (inFlight.current || attempt.current) return;
    const version = ++quoteVersion.current;
    quoteBusy.current = true;
    setQuoting(true);
    setQuote(null);
    setError('');
    try {
      const next = await getPrivateBookingQuote({
        courtId: bookingState.court.id, date: bookingState.date,
        timeSlotIds: bookingState.selectedSlots.map(slot => slot.id),
        requestId: requestId.current, voucherCode,
      });
      if (version === quoteVersion.current) {
        setQuote(next);
        setVoucherInput(next.voucherCode || '');
      }
    } catch (failure) {
      if (version === quoteVersion.current)
        setError(failure.response?.data?.message || failure.message || 'Không tải được báo giá.');
    } finally {
      if (version === quoteVersion.current) {
        quoteBusy.current = false;
        setQuoting(false);
      }
    }
  };

  useEffect(() => {
    if (hasValidBookingState) loadQuote(null);
    return () => { quoteVersion.current += 1; };
  }, [bookingState, hasValidBookingState]);

  // Nếu người dùng vào thẳng trang mà không chọn sân
  if (!hasValidBookingState) {
    return (
      <div className="py-24 max-w-md mx-auto text-center space-y-4 px-4">
        <AlertCircle className="size-10 mx-auto text-muted-foreground/60" />
        <h2 className="text-xl font-bold text-foreground">Chưa có thông tin đặt sân</h2>
        <p className="text-xs text-muted-foreground">
          Vui lòng chọn cơ sở, sân và khung giờ phù hợp trước khi tiến hành xác nhận đặt sân.
        </p>
        <Button asChild className="rounded-full font-bold px-6 bg-foreground text-background hover:bg-foreground/90">
          <Link to="/venues">Khám phá cơ sở & sân</Link>
        </Button>
      </div>
    );
  }

  const court = bookingState.court;
  const venue = bookingState.venue || { name: 'Cơ sở' };
  const dateText = bookingState.dateText || 'Hôm nay';
  const selectedSlots = bookingState.selectedSlots || [];

  const subtotal = quote?.subtotal;
  const total = quote?.totalAmount;
  const amount = value => Number.isFinite(value) ? value.toLocaleString('vi-VN') + 'đ' : '—';

  const handlePayment = async () => {
    if (inFlight.current || quoteBusy.current || !quote || slotConflict) return;
    inFlight.current = true;
    setSubmitting(true);
    setError('');
    attempt.current ||= {
      courtId: court.id, date: bookingState.date, timeSlotIds: selectedSlots.map(slot => slot.id),
      requestId: requestId.current, expectedTotal: total, note, voucherCode: quote.voucherCode,
    };
    try {
      const booking = await createPrivateBooking(attempt.current);
      navigate('/payment?bookingId=' + booking.id, {
        replace: true,
        state: {
          court, venue, dateText, date: bookingState.date, selectedSlots,
          bookingId: booking.id, bookingCode: booking.bookingCode, bookingStatus: booking.status,
          total: booking.totalAmount, booking,
        },
      });
    } catch (failure) {
      setError(failure.response?.data?.message || failure.message || 'Không tạo được đơn. Vui lòng thử lại.');
      if (failure.response?.status >= 400 && failure.response.status < 500 && failure.response.status !== 409) {
        attempt.current = null;
        requestId.current = crypto.randomUUID();
        setQuote(null);
      }
      if (failure.response?.status === 409) {
        setSlotConflict(true);
        try {
          const slots = await getAvailability(court.id, bookingState.date);
          setRefreshedSlots(Array.isArray(slots) ? slots.filter(slot => slot.isAvailable) : []);
        } catch {
          setError('Không tải được lịch mới. Vui lòng quay lại chọn sân; chưa chuyển sang thanh toán.');
        }
      }
    } finally {
      inFlight.current = false;
      setSubmitting(false);
    }
  };

  return (
    <div className="py-8 bg-background">
      <div className="mx-auto max-w-6xl px-4 sm:px-6 lg:px-8 space-y-6">
        <div>
          <div className="inline-flex items-center gap-2 rounded-full border border-border bg-card px-3 py-0.5 text-[11px] font-bold uppercase tracking-wider text-muted-foreground mb-2">
            XÁC NHẬN ĐẶT SÂN
          </div>
          <h1 className="text-2xl font-extrabold tracking-tight text-foreground sm:text-3xl">Thông tin liên hệ</h1>
          <p className="text-xs text-muted-foreground mt-0.5">Chúng tôi sẽ gửi xác nhận đặt sân qua thông tin này.</p>
        </div>

        <div className="grid grid-cols-1 lg:grid-cols-12 gap-8">
          {/* Left Side: Contact Form & Booking Details */}
          <div className="lg:col-span-7 space-y-6">
            <Card className="rounded-2xl border-border bg-card shadow-xs">
              <CardContent className="p-6 space-y-4">
                <div className="space-y-1.5">
                  <Label className="text-xs font-semibold text-foreground">Họ và tên</Label>
                  <Input
                    value={currentUser?.fullName || currentUser?.username || 'Tài khoản đang đăng nhập'}
                    readOnly
                    className="bg-muted text-sm font-semibold rounded-xl border-border"
                  />
                </div>

                <div className="space-y-1.5">
                  <Label className="text-xs font-semibold text-foreground">Số điện thoại</Label>
                  <Input
                    value={currentUser?.phone || 'Chưa cập nhật số điện thoại'}
                    readOnly
                    className="bg-muted text-sm font-semibold font-mono rounded-xl border-border"
                  />
                </div>

                <div className="space-y-1.5">
                  <Label className="text-xs font-semibold text-foreground">Ghi chú (không bắt buộc)</Label>
                  <textarea
                    rows={3}
                    maxLength={500}
                    disabled={submitting || !!attempt.current}
                    placeholder="Ví dụ: Cần hỗ trợ thêm, yêu cầu đặc biệt..."
                    className="w-full rounded-xl border border-border bg-card p-3 text-xs focus:outline-none focus:ring-1 focus:ring-foreground"
                    value={note}
                    onChange={(e) => setNote(e.target.value)}
                  />
                  <p className="text-[10px] text-muted-foreground text-right font-mono">{note.length}/500</p>
                </div>
              </CardContent>
            </Card>

            {/* Chi tiết đặt sân Table */}
            <Card className="rounded-2xl border-border bg-card shadow-xs overflow-hidden">
              <CardContent className="p-6 space-y-4">
                <h3 className="font-bold text-sm text-foreground">Chi tiết đặt sân</h3>

                <div className="overflow-x-auto">
                  <table className="w-full text-xs text-left">
                    <thead className="bg-muted text-muted-foreground uppercase font-bold text-[10px] border-b border-border">
                      <tr>
                        <th className="py-2.5 px-3">#</th>
                        <th className="py-2.5 px-3">Sân</th>
                        <th className="py-2.5 px-3">Khung giờ</th>
                        <th className="py-2.5 px-3 text-right">Đơn giá</th>
                        <th className="py-2.5 px-3 text-right">Thành tiền</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-border">
                      {selectedSlots.map((slot, idx) => (
                        <tr key={slot.id || idx}>
                          <td className="py-3 px-3 font-semibold">{idx + 1}</td>
                          <td className="py-3 px-3">
                            <p className="font-bold text-foreground">{court.name}</p>
                            <p className="text-[10px] text-muted-foreground">{venue.name}</p>
                          </td>
                          <td className="py-3 px-3 font-mono">
                            {slot.start} - {slot.end}
                          </td>
                          <td className="py-3 px-3 text-right font-mono">
                            {slot.price.toLocaleString('vi-VN')}đ
                          </td>
                          <td className="py-3 px-3 text-right font-mono font-bold text-foreground">
                            {slot.price.toLocaleString('vi-VN')}đ
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>

                <p className="pt-4 border-t border-border text-xs text-muted-foreground">Đặt trọn khung giờ theo bảng giá sân. Voucher và tổng tiền do server kiểm tra lại khi tạo đơn.</p>
              </CardContent>
            </Card>
          </div>

          {/* Right Side: Order Summary Card */}
          <div className="lg:col-span-5 space-y-6">
            <Card className="rounded-2xl border-border bg-card shadow-xs">
              <CardContent className="p-6 space-y-4">
                <h3 className="font-bold text-base text-foreground">Tóm tắt đơn hàng</h3>

                <div className="flex items-center gap-3 pb-4 border-b border-border">
                  <img
                    src={court.image || getDefaultCourtImage()}
                    alt={court.name}
                    className="size-16 rounded-xl object-cover shrink-0 border border-border"
                    onError={(e) => {
                      if (!e.currentTarget.src.endsWith(getDefaultCourtImage())) e.currentTarget.src = getDefaultCourtImage();
                    }}
                  />
                  <div>
                    <h4 className="font-bold text-sm text-foreground">{court.name}</h4>
                    <p className="text-xs text-muted-foreground">{venue.name}</p>
                  </div>
                </div>

                <div className="space-y-2 text-xs">
                  <div className="flex justify-between">
                    <span className="text-muted-foreground">📅 Ngày</span>
                    <span className="font-bold text-foreground font-mono">{dateText}</span>
                  </div>
                  <div className="flex justify-between">
                    <span className="text-muted-foreground">🕒 Khung giờ</span>
                    <span className="font-bold text-foreground font-mono">
                      {selectedSlots.map((s) => `${s.start}-${s.end}`).join(', ')} ({selectedSlots.length} khung giờ)
                    </span>
                  </div>
                  <div className="flex justify-between">
                    <span className="text-muted-foreground">👥 Số lượng</span>
                    <span className="font-bold text-foreground">{selectedSlots.length} khung giờ</span>
                  </div>
                </div>

                <div className="border-t border-border pt-3 space-y-2">
                  <Label htmlFor="voucherCode">Mã giảm giá</Label>
                  <Input id="voucherCode" value={voucherInput} maxLength={50}
                    disabled={submitting || quoting || Boolean(attempt.current)}
                    onChange={event => setVoucherInput(event.target.value)} />
                  <div className="flex gap-2">
                    <Button variant="outline" disabled={submitting || quoting || Boolean(attempt.current)}
                      onClick={() => loadQuote(voucherInput)}>Áp dụng mã</Button>
                    <Button variant="outline" disabled={submitting || quoting || Boolean(attempt.current)}
                      onClick={() => { setVoucherInput(''); return loadQuote(null); }}>Bỏ mã</Button>
                  </div>
                  <p className="text-xs text-muted-foreground">
                    {quoting ? 'Đang lấy báo giá từ server…' : quote?.voucherCode ? 'Mã đang áp dụng: ' + quote.voucherCode : 'Không áp dụng mã giảm giá.'}
                  </p>
                  {attempt.current && <p className="text-xs text-muted-foreground">Yêu cầu đã gửi; thử lại giữ nguyên mã và nội dung để tránh tạo hai đơn.</p>}
                </div>
                <div className="border-t border-border pt-3 space-y-2 text-xs">
                  <div className="flex justify-between">
                    <span className="text-muted-foreground">Tạm tính</span>
                    <span className="font-bold text-foreground font-mono">{amount(subtotal)}</span>
                  </div>

                </div>

                <div className="flex justify-between text-xs">
                  <span>Giảm giá</span><span className="font-mono">{amount(quote?.discount)}</span>
                </div>
                <div className="border-t border-border pt-4 flex justify-between items-center text-base font-extrabold">
                  <span className="text-foreground">Tổng cộng</span>
                  <span className="text-foreground text-xl font-mono">{amount(total)}</span>
                </div>

                {error && <p role="alert" className="text-sm text-red-600">{error}</p>}
                {refreshedSlots && (
                  <p className="text-xs text-muted-foreground">
                    Lịch vừa tải lại: {refreshedSlots.length ? refreshedSlots.map(slot => `${String(slot.startTime).slice(0, 5)}–${String(slot.endTime).slice(0, 5)}`).join(', ') : 'Không còn slot trống.'}
                  </p>
                )}
                {slotConflict && (
                  <Button variant="outline" onClick={() => navigate(`/court-booking/${court.id}`, { state: { date: bookingState.date } })}>
                    Chọn lại khung giờ
                  </Button>
                )}
                <Button
                  disabled={submitting || quoting || !quote || slotConflict}
                  onClick={handlePayment}
                  className="w-full font-bold h-11 text-sm shadow-xs mt-2 rounded-full bg-foreground text-background hover:bg-foreground/90 cursor-pointer transition-all hover:scale-[1.01] active:scale-[0.99]"
                >
                  {submitting ? 'Đang tạo đơn…' : 'Xác nhận đặt sân'}
                </Button>

                <Button
                  variant="outline"
                  className="w-full text-xs font-bold rounded-full border-border hover:bg-muted"
                  disabled={submitting}
                  onClick={() => navigate(`/court-booking/${court.id}`, { state: { date: bookingState.date } })}
                >
                  Quay lại
                </Button>
              </CardContent>
            </Card>
          </div>
        </div>
      </div>
    </div>
  );
}
