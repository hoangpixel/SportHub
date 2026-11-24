import { getDefaultCourtImage } from '@/services/venueService';
import { useState } from 'react';
import { useNavigate, useLocation, Link } from 'react-router-dom';
import { CheckCircle2, AlertCircle } from 'lucide-react';
import { Card, CardContent } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';

export default function UserBookingConfirmPage() {
  const navigate = useNavigate();
  const location = useLocation();

  const bookingState = location.state;

  const [voucher, setVoucher] = useState('SPORT20');
  const [appliedVoucher, setAppliedVoucher] = useState(true);
  const [note, setNote] = useState('');

  // Nếu người dùng vào thẳng trang mà không chọn sân
  if (!bookingState || !bookingState.court || !Array.isArray(bookingState.selectedSlots)
    || bookingState.selectedSlots.length === 0 || bookingState.selectedSlots.some(slot => !Number.isInteger(slot.id)
      || slot.id <= 0 || typeof slot.price !== 'number' || !Number.isFinite(slot.price) || slot.price < 0)) {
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

  const subtotal = selectedSlots.reduce((sum, slot) => sum + slot.price, 0);
  const discount = appliedVoucher ? Math.round(subtotal * 0.2) : 0;
  const total = Math.max(0, subtotal - discount);

  const handleApplyVoucher = () => {
    if (voucher.toUpperCase() === 'SPORT20') {
      setAppliedVoucher(true);
    } else {
      alert('Mã giảm giá không hợp lệ!');
    }
  };

  const handlePayment = () => {
    navigate('/payment', {
      state: {
        court,
        venue,
        dateText,
        selectedSlots,
        total,
      },
    });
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
                    value="Minh Huy"
                    readOnly
                    className="bg-muted text-sm font-semibold rounded-xl border-border"
                  />
                </div>

                <div className="space-y-1.5">
                  <Label className="text-xs font-semibold text-foreground">Số điện thoại</Label>
                  <Input
                    value="0901234567"
                    readOnly
                    className="bg-muted text-sm font-semibold font-mono rounded-xl border-border"
                  />
                </div>

                <div className="space-y-1.5">
                  <Label className="text-xs font-semibold text-foreground">Ghi chú (không bắt buộc)</Label>
                  <textarea
                    rows={3}
                    placeholder="Ví dụ: Cần hỗ trợ thêm, yêu cầu đặc biệt..."
                    className="w-full rounded-xl border border-border bg-card p-3 text-xs focus:outline-none focus:ring-1 focus:ring-foreground"
                    value={note}
                    onChange={(e) => setNote(e.target.value)}
                  />
                  <p className="text-[10px] text-muted-foreground text-right font-mono">0/200</p>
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

                {/* Voucher Box */}
                <div className="pt-4 border-t border-border flex flex-col sm:flex-row items-center gap-3">
                  <div className="flex-1 w-full flex gap-2">
                    <Input
                      placeholder="Mã giảm giá"
                      value={voucher}
                      onChange={(e) => setVoucher(e.target.value)}
                      className="bg-card text-xs font-mono font-bold uppercase rounded-full border-border"
                    />
                    <Button
                      variant="outline"
                      size="sm"
                      onClick={handleApplyVoucher}
                      className="font-bold text-xs rounded-full border-border hover:bg-muted"
                    >
                      Áp dụng
                    </Button>
                  </div>

                  {appliedVoucher && (
                    <div className="flex items-center gap-1.5 text-xs text-foreground bg-muted px-3 py-1.5 rounded-full border border-border">
                      <CheckCircle2 className="size-4 text-emerald-600" />
                      <span className="font-semibold">Giảm 20% thành công!</span>
                    </div>
                  )}
                </div>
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

                <div className="border-t border-border pt-3 space-y-2 text-xs">
                  <div className="flex justify-between">
                    <span className="text-muted-foreground">Tạm tính</span>
                    <span className="font-bold text-foreground font-mono">{subtotal.toLocaleString('vi-VN')}đ</span>
                  </div>
                  {appliedVoucher && (
                    <div className="flex justify-between text-emerald-600 font-bold">
                      <span>Giảm giá (SPORT20)</span>
                      <span className="font-mono">-{discount.toLocaleString('vi-VN')}đ</span>
                    </div>
                  )}
                </div>

                <div className="border-t border-border pt-4 flex justify-between items-center text-base font-extrabold">
                  <span className="text-foreground">Tổng cộng</span>
                  <span className="text-foreground text-xl font-mono">{total.toLocaleString('vi-VN')}đ</span>
                </div>

                <Button
                  onClick={handlePayment}
                  className="w-full font-bold h-11 text-sm shadow-xs mt-2 rounded-full bg-foreground text-background hover:bg-foreground/90 cursor-pointer transition-all hover:scale-[1.01] active:scale-[0.99]"
                >
                  Tiếp tục thanh toán
                </Button>

                <Button
                  variant="outline"
                  className="w-full text-xs font-bold rounded-full border-border hover:bg-muted"
                  onClick={() => navigate(-1)}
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
