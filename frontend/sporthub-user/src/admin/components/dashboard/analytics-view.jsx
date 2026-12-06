import { useEffect, useState } from 'react';
import { Bar, BarChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';
import { RemoteState, useRemote } from '@/components/shared/venue-api';
import { getDashboard } from '@/services/dashboardService';
import { listAdminBookings } from '@/services/adminBookingsService';
import { shiftVenueDate, venueDate } from '@/services/court-contract.mjs';

const money = value => Number(value || 0).toLocaleString('vi-VN') + ' ₫';

function BookingAnalytics() {
  const [days, setDays] = useState(7);
  const today = venueDate();
  const from = shiftVenueDate(today, 1 - days);
  const resource = useRemote(async () => {
    const result = await listAdminBookings({ from, to: today });
    if (!Array.isArray(result?.items)) throw new Error('Dữ liệu thống kê đặt sân không hợp lệ.');
    return result.items;
  }, [from, today]);

  const bookings = resource.data;
  const dailyCounts = new Map();
  const venueCounts = new Map();
  for (const booking of bookings ?? []) {
    dailyCounts.set(booking.date, (dailyCounts.get(booking.date) ?? 0) + 1);
    const venues = new Set(booking.slots?.map(slot => slot.venueName).filter(Boolean));
    for (const venue of venues) venueCounts.set(venue, (venueCounts.get(venue) ?? 0) + 1);
  }
  const daily = Array.from({ length: days }, (_, index) => {
    const date = shiftVenueDate(from, index);
    return { date: date.slice(5).split('-').reverse().join('/'), bookings: dailyCounts.get(date) ?? 0 };
  });

  return <section className="space-y-4">
    <div className="flex flex-wrap items-center justify-between gap-3">
      <div><h3 className="text-lg font-bold">Thống kê lượt đặt</h3><p className="text-sm text-muted-foreground">Tổng hợp theo ngày chơi và phạm vi quản lý.</p></div>
      <label className="text-sm">Khoảng thời gian <select className="ml-2 rounded-lg border border-input p-2" value={days}
        onChange={event => setDays(Number(event.target.value))}>
        <option value={7}>7 ngày</option><option value={30}>30 ngày</option>
      </select></label>
    </div>
    <RemoteState resource={resource} />
    {bookings && <>
      <dl className="grid gap-3 sm:grid-cols-3">
        {[['Tổng lượt đặt', bookings.length],
          ['Đã xác nhận', bookings.filter(item => item.status === 'CONFIRMED').length],
          ['Hoàn tất', bookings.filter(item => item.status === 'COMPLETED').length]].map(([label, count]) => (
          <div key={label} className="rounded-xl border bg-card p-3"><dt className="text-xs text-muted-foreground">{label}</dt>
            <dd className="text-xl font-bold">{count}</dd></div>
        ))}
      </dl>
      {bookings.length === 0 ? <p role="status" className="text-sm text-muted-foreground">Không có lượt đặt trong khoảng thời gian này.</p> :
        <div className="grid gap-3 xl:grid-cols-2">
          <Card className="min-w-0"><CardHeader><CardTitle>Lượt đặt theo ngày</CardTitle></CardHeader>
            <CardContent><ResponsiveContainer width="100%" height={230}>
              <BarChart data={daily}><CartesianGrid vertical={false} stroke="var(--border)" />
                <XAxis dataKey="date" tick={{ fill: 'var(--muted-foreground)', fontSize: 11 }} />
                <YAxis allowDecimals={false} tick={{ fill: 'var(--muted-foreground)', fontSize: 11 }} />
                <Tooltip contentStyle={{ background: 'var(--card)', color: 'var(--foreground)', borderColor: 'var(--border)' }} />
                <Bar dataKey="bookings" name="Lượt đặt" fill="var(--chart-1)" />
              </BarChart>
            </ResponsiveContainer></CardContent>
          </Card>
          <Card><CardHeader><CardTitle>Lượt đặt theo cơ sở</CardTitle></CardHeader><CardContent>
            {venueCounts.size ? <ul className="divide-y">{[...venueCounts].sort((left, right) => right[1] - left[1]).map(([venue, count]) =>
              <li className="flex justify-between gap-2 py-2 text-sm" key={venue}><span>{venue}</span><strong>{count}</strong></li>)}</ul>
              : <p className="text-sm text-muted-foreground">Các lượt đặt chưa có thông tin cơ sở.</p>}
          </CardContent></Card>
        </div>}
    </>}
  </section>;
}

export function AnalyticsView() {
  const [range, setRange] = useState('7d');
  const [state, setState] = useState({ loading: true });
  useEffect(() => {
    let active = true;
    setState({ loading: true });
    getDashboard(range).then(data => { if (active) setState({ data }); })
      .catch(error => { if (active) setState({ error }); });
    return () => { active = false; };
  }, [range]);
  if (state.loading) return <p role="status" className="rounded-lg border p-4 text-sm">Đang tải số liệu vận hành…</p>;
  if (state.error) return <p role="alert" className="rounded-lg border border-destructive/30 p-4 text-sm text-destructive">Chưa tải được dashboard. Hãy thử lại sau.</p>;
  const data = state.data;
  return <div className="flex flex-col gap-6">
    <div className="flex flex-wrap items-center justify-between gap-3">
      <div><h2 className="text-xl font-bold tracking-tight">Phân tích vận hành</h2><p className="text-xs text-muted-foreground">Dữ liệu thật theo phạm vi {data.scope} và doanh thu đã đối soát.</p></div>
      <div className="flex gap-1 rounded-lg border bg-card p-1">{[['7d', '7 ngày'], ['30d', '30 ngày'], ['quarter', 'Quý']].map(([value, label]) => <button key={value} type="button" className={'rounded-md px-3 py-1.5 text-xs font-semibold ' + (range === value ? 'bg-primary text-primary-foreground' : 'hover:bg-muted')} onClick={() => setRange(value)}>{label}</button>)}</div>
    </div>
    <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
      {[['Doanh thu ròng', money(data.netRevenue)], ['Lượt đặt sân', data.totalBookings], ['Booking hoàn tất', data.completedBookings], ['Giá trị TB / booking', money(data.averageBookingValue)], ['Tỷ lệ lấp đầy', Number(data.occupancyRate || 0).toFixed(2) + '%']].map(([label, value]) => <Card key={label}><CardContent className="p-4"><p className="text-xs text-muted-foreground">{label}</p><p className="mt-2 font-mono text-xl font-bold">{value}</p></CardContent></Card>)}
    </div>
    <div className="grid gap-6 lg:grid-cols-2">
      <Card><CardHeader><CardTitle className="text-base">Doanh thu theo tháng</CardTitle></CardHeader><CardContent><div className="space-y-3">{data.monthly.length === 0 ? <p className="text-sm text-muted-foreground">Chưa có giao dịch đã thu.</p> : data.monthly.map(row => <div key={row.month} className="flex items-center justify-between gap-3 border-b pb-2 text-sm"><span>{row.month} · {row.bookings} giao dịch</span><strong className="font-mono">{money(row.revenue)}</strong></div>)}</div></CardContent></Card>
      <Card><CardHeader><CardTitle className="text-base">Doanh thu theo cơ sở</CardTitle></CardHeader><CardContent><div className="space-y-3">{data.venues.length === 0 ? <p className="text-sm text-muted-foreground">Chưa có dữ liệu theo cơ sở.</p> : data.venues.map(row => <div key={row.id} className="flex items-center justify-between gap-3 border-b pb-2 text-sm"><span>{row.name} · {row.bookings} booking</span><strong className="font-mono">{money(row.revenue)}</strong></div>)}</div></CardContent></Card>
    </div>
    <Card><CardHeader><CardTitle className="text-base">Sân có doanh thu cao</CardTitle></CardHeader><CardContent><div className="grid gap-3 sm:grid-cols-2">{data.courts.length === 0 ? <p className="text-sm text-muted-foreground">Chưa có dữ liệu theo sân.</p> : data.courts.map(row => <div key={row.id} className="rounded-lg border p-3 text-sm"><p className="font-semibold">{row.name}</p><p className="text-xs text-muted-foreground">{row.venueName} · {row.bookings} booking</p><p className="mt-1 font-mono font-bold">{money(row.revenue)}</p></div>)}</div></CardContent></Card>
    <BookingAnalytics />
  </div>;
}
