import { CalendarClock, CheckCircle2, Hourglass, XCircle } from 'lucide-react';
import { PageHeader, StatCard } from '@/components/shared';
import { BookingsTable } from '@/admin/components/bookings/bookings-table';
import { bookings, formatVND } from '@/services/mock-data';
export default function BookingsPage() {
    const pending = bookings.filter((b) => b.status === 'pending').length;
    const confirmed = bookings.filter((b) => ['confirmed', 'checked_in'].includes(b.status)).length;
    const cancelled = bookings.filter((b) => b.status === 'cancelled').length;
    const revenue = bookings.filter((b) => b.paymentStatus === 'paid').reduce((s, b) => s + b.total - b.discount, 0);
    return (<>
      <PageHeader title="Đặt sân" description="Bảng bookings · booking_details · booking_status_histories"/>
      <section className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard label="Chờ xác nhận" value={String(pending)} hint="Cần xử lý trong 15 phút" icon={Hourglass}/>
        <StatCard label="Sắp diễn ra" value={String(confirmed)} hint="Đã xác nhận hoặc đang chơi" icon={CalendarClock}/>
        <StatCard label="Đã thanh toán" value={formatVND(revenue)} delta={6.3} icon={CheckCircle2}/>
        <StatCard label="Tỷ lệ hủy" value={`${Math.round((cancelled / bookings.length) * 100)}%`} delta={-1.8} hint="7 ngày gần nhất" icon={XCircle}/>
      </section>
      <BookingsTable />
    </>);
}
