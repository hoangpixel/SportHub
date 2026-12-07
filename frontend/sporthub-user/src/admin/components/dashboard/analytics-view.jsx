import { useState } from 'react';
import {
  Bar,
  BarChart,
  CartesianGrid,
  ComposedChart,
  Line,
  Pie,
  PieChart,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from 'recharts';
import { CalendarDays, CircleDollarSign, Flame, TrendingUp } from 'lucide-react';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { RemoteState, useRemote } from '@/components/shared/venue-api';
import { getDashboard } from '@/services/dashboardService';

const periods = [
  ["7d", "7 ngày qua"],
  ["30d", "30 ngày qua"],
  ["quarter", "Quý này"],
];
const colors = ["#387cf0", "#08b988", "#f59e0b", "#8b5cf6", "#ec4899", "#0891b2"];
const number = (value, digits = 0) => value.toLocaleString("vi-VN", { maximumFractionDigits: digits });
const money = (value) => (value == null ? "—" : number(value) + " ₫");
const percent = (value) => (value == null ? "—" : number(value, 1) + "%");
const displayDate = (value) => value.slice(0, 10).split("-").reverse().join("/");
const hourLabel = (hour) =>
  [Number(hour), Number(hour) + 1].map((value) => String(value).padStart(2, "0") + ":00").join("–");
const axisTick = { fill: "var(--muted-foreground)", fontSize: 11 };
const tooltip = {
  background: "var(--popover)",
  color: "var(--popover-foreground)",
  borderColor: "var(--border)",
  borderRadius: 10,
};
const panelClass =
  "min-w-0 rounded-[1.5rem] border border-border bg-card ring-0 [--card-spacing:--spacing(5)]";
function compactMoney(value) {
  if (Math.abs(value) >= 1_000_000_000) return number(value / 1_000_000_000, 1) + " Tỷ";
  if (Math.abs(value) >= 1_000_000) return number(value / 1_000_000, 1) + " Tr";
  return Math.abs(value) >= 1_000 ? number(value / 1_000, 1) + " N" : number(value);
}

function Metric({ label, value, note, icon: Icon, tone }) {
  return (
    <Card className={panelClass}>
      <CardContent className="flex min-h-28 flex-col justify-between gap-3 py-2 sm:min-h-41 sm:gap-4">
        <div className="flex items-center justify-between gap-2 text-sm text-muted-foreground">
          <span>{label}</span>
          <span className={`grid size-9 shrink-0 place-items-center rounded-xl ${tone}`}>
            <Icon className="size-5" aria-hidden="true" />
          </span>
        </div>
        <p className="font-mono text-2xl font-bold tracking-tight tabular-nums sm:text-[1.625rem]">{value}</p>
        <p className="text-sm text-muted-foreground">{note}</p>
      </CardContent>
    </Card>
  );
}

function DailyChart({ daily, from, to }) {
  return (
    <Card className={panelClass}>
      <CardHeader className="flex flex-wrap items-start justify-between gap-2">
        <div className="min-w-[min(100%,15rem)] flex-1">
          <CardTitle className="text-lg font-semibold">Giá trị đặt sân &amp; Số lượt đặt theo ngày</CardTitle>
          <CardDescription>
            Cột biểu thị giá trị đã xác nhận (VND). Đường biểu thị số lượt đặt sân.
          </CardDescription>
        </div>
        <span className="rounded-md bg-primary/10 px-2 py-1 text-xs font-semibold whitespace-nowrap text-[var(--primary-text)]">
          {displayDate(from)} – {displayDate(to)}
        </span>
      </CardHeader>
      <CardContent>
        <div className="h-[19rem] sm:h-[21rem]">
          <ResponsiveContainer width="100%" height="100%">
            <ComposedChart data={daily} margin={{ top: 8, right: 4, bottom: 4, left: 0 }}>
              <CartesianGrid vertical={false} stroke="var(--border)" strokeDasharray="3 4" />
              <XAxis
                dataKey="date"
                tickFormatter={displayDate}
                tick={axisTick}
                minTickGap={20}
                axisLine={false}
                tickLine={false}
              />
              <YAxis
                yAxisId="value"
                width={54}
                tickFormatter={compactMoney}
                tick={axisTick}
                axisLine={false}
                tickLine={false}
              />
              <YAxis
                yAxisId="count"
                orientation="right"
                width={54}
                allowDecimals={false}
                tickFormatter={(value) => number(value) + " lượt"}
                tick={axisTick}
                axisLine={false}
                tickLine={false}
              />
              <Tooltip
                contentStyle={tooltip}
                labelFormatter={displayDate}
                formatter={(value, name) => [
                  name === "Lượt đặt" ? number(value) + " lượt" : money(value),
                  name,
                ]}
              />
              <Bar
                yAxisId="value"
                name="Giá trị đã xác nhận"
                dataKey="value"
                fill={colors[0]}
                radius={[5, 5, 0, 0]}
                maxBarSize={54}
                isAnimationActive={false}
              />
              <Line
                yAxisId="count"
                name="Lượt đặt"
                dataKey="bookings"
                type="monotone"
                stroke={colors[1]}
                strokeWidth={2.5}
                dot={daily.length <= 14 ? { r: 4, fill: colors[1] } : false}
                isAnimationActive={false}
              />
            </ComposedChart>
          </ResponsiveContainer>
        </div>
      </CardContent>
    </Card>
  );
}

function SportsChart({ sports }) {
  const total = sports.reduce((sum, sport) => sum + sport.bookings, 0);
  const slices = sports.map((sport, index) => ({ ...sport, fill: colors[index % colors.length] }));
  return (
    <Card className={panelClass}>
      <CardHeader>
        <CardTitle className="text-lg font-semibold">Tỷ lệ theo Môn thể thao</CardTitle>
        <CardDescription>Tổng cộng {number(total)} lượt theo môn trong kỳ</CardDescription>
      </CardHeader>
      <CardContent className="flex grow flex-col">
        {total ? (
          <>
            <div className="h-[16rem]">
              <ResponsiveContainer width="100%" height="100%">
                <PieChart>
                  <Pie
                    data={slices}
                    dataKey="bookings"
                    nameKey="name"
                    innerRadius="54%"
                    outerRadius="80%"
                    paddingAngle={2}
                    stroke="var(--card)"
                    strokeWidth={2}
                    isAnimationActive={false}
                  />
                  <Tooltip
                    contentStyle={tooltip}
                    formatter={(value, name) => [number(value) + " lượt", name]}
                  />
                </PieChart>
              </ResponsiveContainer>
            </div>
            <ul className="grid gap-x-3 gap-y-2 border-t pt-4 sm:grid-cols-2">
              {slices.map((sport) => (
                <li key={sport.id} className="flex min-w-0 items-center gap-2 text-xs">
                  <span
                    className="size-2.5 shrink-0 rounded-full"
                    style={{ backgroundColor: sport.fill }}
                    aria-hidden="true"
                  />
                  <span className="min-w-0 flex-1 break-words text-muted-foreground">{sport.name}</span>
                  <strong className="font-mono">{percent((sport.bookings * 100) / total)}</strong>
                </li>
              ))}
            </ul>
          </>
        ) : (
          <p className="py-6 text-sm text-muted-foreground">Chưa có lượt đặt theo môn trong kỳ.</p>
        )}
      </CardContent>
    </Card>
  );
}

function OccupancyChart({ hours }) {
  return (
    <Card className={panelClass}>
      <CardHeader className="flex flex-wrap items-start justify-between gap-2">
        <div>
          <CardTitle className="text-lg font-semibold">Tỷ lệ lấp đầy theo Khung giờ</CardTitle>
          <CardDescription>Thời lượng đã đặt trên thời lượng sân mở theo lịch</CardDescription>
        </div>
        {hours.length > 0 && (
          <span className="flex items-center gap-1 text-xs font-semibold text-amber-700 dark:text-amber-400">
            <Flame className="size-4" aria-hidden="true" /> Theo lịch hoạt động thực tế
          </span>
        )}
      </CardHeader>
      <CardContent>
        {hours.length ? (
          <div style={{ height: Math.max(200, hours.length * 24 + 32) }}>
            <ResponsiveContainer width="100%" height="100%">
              <BarChart data={hours} layout="vertical" margin={{ top: 6, right: 18, bottom: 4, left: 0 }}>
                <CartesianGrid horizontal={false} stroke="var(--border)" strokeDasharray="3 4" />
                <XAxis
                  type="number"
                  domain={[0, 100]}
                  ticks={[0, 25, 50, 75, 100]}
                  tickFormatter={percent}
                  tick={axisTick}
                  axisLine={false}
                  tickLine={false}
                />
                <YAxis
                  type="category"
                  dataKey="hour"
                  tickFormatter={hourLabel}
                  interval={0}
                  width={87}
                  tick={axisTick}
                  axisLine={false}
                  tickLine={false}
                />
                <Tooltip
                  contentStyle={tooltip}
                  labelFormatter={hourLabel}
                  formatter={(value) => [percent(value), "Tỷ lệ lấp đầy"]}
                />
                <Bar
                  dataKey="occupancy"
                  fill={colors[0]}
                  radius={[0, 5, 5, 0]}
                  maxBarSize={19}
                  isAnimationActive={false}
                />
              </BarChart>
            </ResponsiveContainer>
          </div>
        ) : (
          <p className="py-6 text-sm text-muted-foreground">Chưa có lịch hoạt động để tính công suất.</p>
        )}
      </CardContent>
    </Card>
  );
}

function VenueRanking({ venues, total }) {
  const leader = venues.find((venue) => venue.value > 0);
  return (
    <Card className={panelClass}>
      <CardHeader>
        <CardTitle className="text-lg font-semibold">Giá trị đặt sân theo Cơ sở</CardTitle>
        <CardDescription>Top 4 cơ sở theo giá trị đã xác nhận</CardDescription>
      </CardHeader>
      <CardContent>
        {venues.length ? (
          <ul className="space-y-4">
            {venues.map((venue, index) => (
              <li key={venue.id} className="space-y-1.5">
                <div className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-1 text-sm">
                  <span className="min-w-0 break-words font-medium">{venue.name}</span>
                  <span className="font-mono text-xs text-muted-foreground">
                    {number(venue.bookings)}
                    {" lượt "}
                    <strong className="ml-1 text-foreground">{money(venue.value)}</strong>
                  </span>
                </div>
                <div className="h-2.5 overflow-hidden rounded-full bg-muted" aria-hidden="true">
                  <div
                    className="h-full rounded-full"
                    style={{
                      width: `${total > 0 ? Math.min(100, (venue.value * 100) / total) : 0}%`,
                      background: colors[index % colors.length],
                    }}
                  />
                </div>
              </li>
            ))}
          </ul>
        ) : (
          <p className="py-6 text-sm text-muted-foreground">Chưa có lượt đặt theo cơ sở trong kỳ.</p>
        )}
        {leader && (
          <div className="mt-5 flex flex-wrap justify-between gap-2 rounded-2xl bg-accent/60 p-3 text-sm text-muted-foreground">
            <span>Cơ sở có giá trị cao nhất</span>
            <strong className="text-[var(--primary-text)]">{leader.name}</strong>
          </div>
        )}
      </CardContent>
    </Card>
  );
}

function AnalyticsPeriod({ range }) {
  const resource = useRemote(() => getDashboard(range), [range]);
  if (!resource.data) return <RemoteState resource={resource} />;
  const { bookingAnalytics: data, from, to, totalBookings } = resource.data;
  if (!data)
    return (
      <p role="status" className="rounded-lg border p-4 text-sm text-muted-foreground">
        API chưa có dữ liệu chi tiết cho biểu đồ thống kê.
      </p>
    );

  return (
    <>
      <div className="grid gap-4 sm:grid-cols-2">
        <Metric
          label="Giá trị đặt sân đã xác nhận"
          value={money(data.confirmedValue)}
          note="Trong khoảng thời gian đã chọn"
          icon={CircleDollarSign}
          tone="bg-primary/10 text-[var(--primary-text)]"
        />
        <Metric
          label="Lượt đặt sân"
          value={number(totalBookings) + " lượt"}
          note={`Trung bình ${number(totalBookings / Math.max(1, data.daily.length), 1)} lượt/ngày`}
          icon={CalendarDays}
          tone="bg-primary/10 text-[var(--primary-text)]"
        />
        <Metric
          label="Lấp đầy giờ cao điểm"
          value={percent(data.peakOccupancy)}
          note={
            data.peakOccupancy == null
              ? "Chưa có số liệu công suất được xác minh"
              : "Theo khung giờ cao điểm đã cấu hình"
          }
          icon={Flame}
          tone="bg-amber-500/10 text-amber-700 dark:text-amber-400"
        />
        <Metric
          label="Giá trị TB / đơn"
          value={money(data.averageValue)}
          note="Giá trị bình quân của lượt đã xác nhận"
          icon={TrendingUp}
          tone="bg-purple-500/10 text-purple-700 dark:text-purple-400"
        />
      </div>
      <div className="grid gap-5 @min-[49rem]:grid-cols-[minmax(0,1.7fr)_minmax(0,1fr)]">
        <DailyChart daily={data.daily} from={from} to={to} />
        <SportsChart sports={data.sports} />
      </div>
      <div className="grid gap-5 @min-[44rem]:grid-cols-2">
        <OccupancyChart hours={data.hours} />
        <VenueRanking venues={data.venues} total={data.confirmedValue} />
      </div>
    </>
  );
}

export function AnalyticsView() {
  const [range, setRange] = useState("7d");
  return (
    <section className="@container flex min-w-0 flex-col gap-6" aria-labelledby="dashboard-analytics-title">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <h2 id="dashboard-analytics-title" className="text-2xl font-bold tracking-tight">
            Trung tâm Phân tích &amp; Thống kê
          </h2>
          <p className="mt-1 text-sm text-muted-foreground">
            Giá trị đặt sân đã xác nhận đã trừ giảm giá. Doanh thu đối soát được tính riêng.
          </p>
        </div>
        <div
          role="group"
          aria-label="Khoảng thời gian thống kê"
          className="flex max-w-full flex-wrap gap-1 rounded-2xl border bg-card p-1 text-sm"
        >
          {periods.map(([value, label]) => (
            <button
              key={value}
              type="button"
              aria-pressed={range === value}
              onClick={() => setRange(value)}
              className="cursor-pointer rounded-xl px-2.5 py-1.5 font-medium hover:bg-muted focus-visible:outline-2 focus-visible:outline-ring aria-pressed:bg-lime-300 aria-pressed:text-lime-950"
            >
              {label}
            </button>
          ))}
        </div>
      </div>
      <AnalyticsPeriod key={range} range={range} />
    </section>
  );
}
