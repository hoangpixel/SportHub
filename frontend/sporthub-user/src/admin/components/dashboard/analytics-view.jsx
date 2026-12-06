import { useState } from 'react';
import { Bar, BarChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';
import { RemoteState, useRemote } from '@/components/shared/venue-api';
import { listAdminBookings } from '@/services/adminBookingsService';
import { shiftVenueDate, venueDate } from '@/services/court-contract.mjs';

export function AnalyticsView() {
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

  return <section className="space-y-4" aria-label="Thống kê đặt sân">
    <div className="flex flex-wrap items-center justify-between gap-3">
      <div><h2 className="text-lg font-bold">Thống kê đặt sân</h2><p className="text-sm text-muted-foreground">Tổng hợp theo ngày chơi và phạm vi quản lý.</p></div>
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
