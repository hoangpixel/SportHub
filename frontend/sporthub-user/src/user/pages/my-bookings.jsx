import { useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { Search, Calendar, MapPin, Clock, ChevronRight, X, AlertCircle } from 'lucide-react';
import { Card, CardContent } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { bookings } from '@/services/mock-data';
import { cn } from '@/services/utils';

export default function UserMyBookingsPage() {
  const navigate = useNavigate();
  const [activeTab, setActiveTab] = useState('all'); // 'all' | 'upcoming' | 'unpaid' | 'completed' | 'cancelled'
  const [searchCode, setSearchCode] = useState('');
  const [selectedBooking, setSelectedBooking] = useState(null);
  const [showCancelConfirm, setShowCancelConfirm] = useState(false);

  const filteredBookings = bookings.filter((b) => {
    if (searchCode && !b.id.toLowerCase().includes(searchCode.toLowerCase())) return false;
    if (activeTab === 'upcoming') return b.status === 'confirmed';
    if (activeTab === 'unpaid') return b.status === 'pending';
    if (activeTab === 'completed') return b.status === 'completed';
    if (activeTab === 'cancelled') return b.status === 'cancelled';
    return true;
  });

  const handleCancelBooking = () => {
    alert(`Đã hủy thành công lịch đặt ${selectedBooking.id}`);
    setShowCancelConfirm(false);
    setSelectedBooking(null);
  };

  return (
    <div className="py-8 bg-background">
      <div className="mx-auto max-w-6xl px-4 sm:px-6 lg:px-8 space-y-6">
        
        {/* Title Header */}
        <div>
          <div className="inline-flex items-center gap-2 rounded-full border border-border bg-card px-3 py-0.5 text-[11px] font-bold uppercase tracking-wider text-muted-foreground mb-2">
            LỊCH ĐẶT CỦA TÔI
          </div>
          <h1 className="text-2xl font-extrabold tracking-tight text-foreground sm:text-3xl">Quản lý lịch đặt sân</h1>
          <p className="text-xs text-muted-foreground mt-0.5">
            Quản lý các đơn đặt sân, theo dõi lịch trình và trải nghiệm của bạn.
          </p>
        </div>

        {/* Filter Bar & Tabs */}
        <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-4 border-b border-border pb-4">
          <div className="flex flex-wrap gap-2">
            {[
              ['all', 'Tất cả (3)'],
              ['upcoming', 'Sắp tới (1)'],
              ['unpaid', 'Chờ thanh toán (1)'],
              ['completed', 'Hoàn tất (1)'],
              ['cancelled', 'Đã hủy (0)'],
            ].map(([tabKey, tabLabel]) => (
              <button
                key={tabKey}
                onClick={() => setActiveTab(tabKey)}
                className={cn(
                  'px-4 py-1.5 rounded-full text-xs font-bold transition-all cursor-pointer',
                  activeTab === tabKey
                    ? 'bg-foreground text-background shadow-xs'
                    : 'bg-muted/80 text-muted-foreground hover:text-foreground'
                )}
              >
                {tabLabel}
              </button>
            ))}
          </div>

          <div className="flex items-center gap-2">
            <div className="relative w-48">
              <Input
                placeholder="Tìm mã đặt sân..."
                value={searchCode}
                onChange={(e) => setSearchCode(e.target.value)}
                className="bg-card text-xs pr-8 rounded-full border-border"
              />
              <Search className="absolute right-3 top-1/2 -translate-y-1/2 size-3.5 text-muted-foreground" />
            </div>
            <Button size="sm" variant="outline" className="text-xs font-bold rounded-full border-border hover:bg-muted">
              <Calendar className="size-3.5 mr-1" /> Chọn ngày
            </Button>
          </div>
        </div>

        {/* List of Bookings */}
        <div className="space-y-4">
          {filteredBookings.map((booking) => (
            <Card key={booking.id} className="rounded-2xl border-border bg-card shadow-xs hover:shadow-md transition-all overflow-hidden">
              <CardContent className="p-5 flex flex-col sm:flex-row items-center justify-between gap-4">
                <div className="flex items-start gap-4 w-full sm:w-auto">
                  <img src={booking.image} alt={booking.courtName} className="size-20 rounded-xl object-cover shrink-0 border border-border" />
                  <div className="space-y-1">
                    <h3 className="font-bold text-base text-foreground">{booking.courtName}</h3>
                    <p className="text-xs text-muted-foreground font-semibold">{booking.venueName}</p>
                    <p className="text-xs text-muted-foreground flex items-center gap-1">
                      <MapPin className="size-3.5 text-muted-foreground shrink-0" /> {booking.address}
                    </p>
                    <div className="flex items-center gap-4 text-xs font-mono pt-1">
                      <span className="flex items-center gap-1 text-muted-foreground">
                        📅 {booking.date} ({booking.dateDayName})
                      </span>
                      <span className="flex items-center gap-1 text-muted-foreground">
                        🕒 {booking.timeSlotText}
                      </span>
                    </div>
                  </div>
                </div>

                <div className="flex sm:flex-col items-center sm:items-end justify-between w-full sm:w-auto gap-3 border-t sm:border-t-0 pt-3 sm:pt-0 border-border">
                  <div className="text-right">
                    <span className="text-lg font-black text-foreground font-mono block">{booking.total.toLocaleString('vi-VN')}đ</span>
                    <span className="text-[10px] text-muted-foreground block">Tổng thanh toán</span>
                  </div>

                  <div className="flex items-center gap-2">
                    {booking.status === 'confirmed' && (
                      <span className="rounded-full bg-muted border border-border px-3 py-1 text-xs font-semibold text-foreground">
                        ✓ Đã xác nhận
                      </span>
                    )}
                    {booking.status === 'pending' && (
                      <span className="rounded-full bg-amber-500/10 px-3 py-1 text-xs font-semibold text-amber-700 dark:text-amber-400 border border-amber-200">
                        ⏱ Chờ thanh toán
                      </span>
                    )}
                    {booking.status === 'completed' && (
                      <span className="rounded-full bg-muted border border-border px-3 py-1 text-xs font-semibold text-muted-foreground">
                        ✓ Hoàn tất
                      </span>
                    )}

                    {booking.status === 'pending' && (
                      <Button size="sm" onClick={() => navigate('/payment')} className="font-bold text-xs px-4 rounded-full bg-foreground text-background hover:bg-foreground/90">
                        Thanh toán
                      </Button>
                    )}
                    {booking.status === 'completed' && (
                      <Button asChild size="sm" variant="outline" className="font-bold text-xs px-4 rounded-full border-border hover:bg-muted">
                        <Link to="/review-court">Viết đánh giá</Link>
                      </Button>
                    )}

                    <button
                      onClick={() => setSelectedBooking(booking)}
                      className="text-xs font-bold text-foreground hover:underline flex items-center gap-0.5 ml-2 cursor-pointer"
                    >
                      Chi tiết <ChevronRight className="size-4" />
                    </button>
                  </div>
                </div>
              </CardContent>
            </Card>
          ))}
        </div>

        {/* MODAL: CHI TIẾT ĐƠN ĐẶT SÂN */}
        {selectedBooking && (
          <div className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-black/60 backdrop-blur-sm">
            <div className="w-full max-w-2xl bg-card rounded-2xl border border-border shadow-xl p-6 sm:p-8 space-y-6 max-h-[90vh] overflow-y-auto relative">
              <button
                onClick={() => setSelectedBooking(null)}
                className="absolute right-4 top-4 text-muted-foreground hover:text-foreground p-1 cursor-pointer"
              >
                <X className="size-5" />
              </button>

              <div className="flex items-center justify-between border-b border-border pb-4">
                <div>
                  <span className="text-[10px] font-bold text-muted-foreground uppercase tracking-wider block">
                    CHI TIẾT ĐƠN ĐẶT SÂN
                  </span>
                  <h2 className="text-xl font-bold text-foreground">Đơn đặt sân {selectedBooking.id}</h2>
                  <p className="text-[11px] text-muted-foreground font-mono">Đặt ngày {selectedBooking.createdAt}</p>
                </div>
                <span className="rounded-full bg-muted border border-border px-3 py-1 text-xs font-bold text-foreground">
                  ✓ {selectedBooking.status === 'confirmed' ? 'Đã xác nhận' : 'Đã hoàn tất'}
                </span>
              </div>

              <div className="grid md:grid-cols-2 gap-6">
                <div className="space-y-4">
                  <div className="flex items-center gap-3">
                    <img src={selectedBooking.image} alt={selectedBooking.courtName} className="size-14 rounded-xl object-cover border border-border" />
                    <div>
                      <h4 className="font-bold text-sm text-foreground">{selectedBooking.courtName}</h4>
                      <p className="text-xs text-muted-foreground">{selectedBooking.venueName}</p>
                    </div>
                  </div>

                  <div className="space-y-2 text-xs border-t border-border pt-3">
                    <span className="font-bold text-muted-foreground block uppercase text-[10px]">Thông tin lịch đặt</span>
                    <div className="space-y-1 font-mono">
                      <p className="font-semibold text-foreground">Thứ 7, 20/09/2026</p>
                      <p className="text-muted-foreground">🕒 18:00 - 19:00: 80.000đ</p>
                      <p className="text-muted-foreground">🕒 19:00 - 20:00: 80.000đ</p>
                    </div>
                  </div>

                  <div className="space-y-2 border-t border-border pt-3 text-xs">
                    <span className="font-bold text-muted-foreground block uppercase text-[10px]">Thông tin liên hệ</span>
                    <p className="font-semibold text-foreground">{selectedBooking.userName}</p>
                    <p className="text-muted-foreground font-mono">{selectedBooking.userPhone}</p>
                    <p className="text-muted-foreground">{selectedBooking.userEmail}</p>
                  </div>
                </div>

                <div className="space-y-4 bg-muted/60 border border-border p-4 rounded-xl flex flex-col justify-between">
                  <div className="space-y-2 text-xs">
                    <span className="font-bold text-foreground block uppercase mb-2 text-[10px]">Thanh toán</span>
                    <div className="flex justify-between">
                      <span className="text-muted-foreground">Tạm tính</span>
                      <span className="font-bold text-foreground font-mono">160.000đ</span>
                    </div>
                    <div className="flex justify-between text-emerald-600 font-bold">
                      <span>Mã giảm giá SPORT20</span>
                      <span className="font-mono">-32.000đ</span>
                    </div>
                    <div className="flex justify-between text-sm font-black pt-2 border-t border-border">
                      <span className="text-foreground">Tổng thanh toán</span>
                      <span className="text-foreground font-mono">{selectedBooking.total.toLocaleString('vi-VN')}đ</span>
                    </div>
                    <p className="text-[11px] text-muted-foreground font-medium pt-2">
                      ✓ Trạng thái: Đã thanh toán qua {selectedBooking.paymentMethod}
                    </p>
                  </div>

                  <div className="space-y-2 pt-4 border-t border-border">
                    <Button variant="outline" className="w-full text-xs font-bold rounded-full border-border hover:bg-muted" onClick={() => alert('Đang kết nối tổng đài 1900 1234')}>
                      Liên hệ hỗ trợ
                    </Button>
                    <Button variant="destructive" className="w-full text-xs font-bold rounded-full" onClick={() => setShowCancelConfirm(true)}>
                      Hủy đặt sân
                    </Button>
                  </div>
                </div>
              </div>

              {/* Confirm Cancel Popup */}
              {showCancelConfirm && (
                <div className="absolute inset-0 z-50 bg-black/70 backdrop-blur-sm rounded-2xl p-6 flex items-center justify-center text-center">
                  <div className="bg-card p-6 rounded-2xl border border-border space-y-4 max-w-sm shadow-xl">
                    <div className="size-12 rounded-full bg-muted text-foreground mx-auto flex items-center justify-center font-bold text-xl border border-border">
                      !
                    </div>
                    <h3 className="font-bold text-lg text-foreground">Hủy lịch đặt này?</h3>
                    <p className="text-xs text-muted-foreground">
                      Kiểm tra điều kiện hủy trước khi xác nhận.
                    </p>
                    <div className="flex gap-3 pt-2">
                      <Button variant="outline" className="flex-1 font-bold rounded-full border-border hover:bg-muted" onClick={() => setShowCancelConfirm(false)}>
                        Giữ lịch
                      </Button>
                      <Button variant="destructive" className="flex-1 font-bold rounded-full" onClick={handleCancelBooking}>
                        Xác nhận hủy
                      </Button>
                    </div>
                  </div>
                </div>
              )}
            </div>
          </div>
        )}

      </div>
    </div>
  );
}
