'use client';
import Link from 'next/link';
import { AlertTriangle, ArrowRight, CalendarDays, Goal, Hourglass, Radio, Star, Trophy, Users, Wallet } from 'lucide-react';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { StatusBadge, StatCard, bookingStatusMeta, paymentStatusMeta } from '@/components/shared';
import { RevenueChart } from '@/components/dashboard/revenue-chart';
import {
    bookings, bookingsBySport, courts, findCourt, findTeam, findUser, findVenue,
    formatVND, initials, matches, notifications, revenueByDay, sports, teams, timeSlots, tournaments, venues,
} from '@/lib/mock-data';
import { Avatar, AvatarFallback } from '@/components/ui/avatar';
import { cn } from '@/lib/utils';

// ---------- derived data ----------
const today = '2026-09-07';
const todayBookings = bookings.filter((b) => b.date === today);
const pendingBookings = bookings.filter((b) => b.status === 'pending');
const availableCourts = courts.filter((c) => c.status === 'available');
const bookedSlots = todayBookings.filter((b) => b.status !== 'cancelled').reduce((sum, b) => sum + b.slotIds.length, 0);
const totalSlots = availableCourts.length * timeSlots.length;
const occupancy = totalSlots ? Math.round((bookedSlots / totalSlots) * 100) : 0;
const weeklyRevenue = revenueByDay.reduce((s, d) => s + d.revenue, 0);
const weeklyBookings = revenueByDay.reduce((s, d) => s + d.bookings, 0);
const liveMatch = matches.find((m) => m.status === 'live');
const unreadNotifications = notifications.filter((n) => !n.read);
const recentBookings = [...bookings].sort((a, b) => b.createdAt.localeCompare(a.createdAt)).slice(0, 5);
const ongoingTournaments = tournaments.filter((t) => t.status === 'ongoing' || t.status === 'registration');

export default function DashboardPage() {
    return (
        <main className="sports-page px-4 pb-10 md:px-8 lg:px-12">
            {/* ── Hero Banner ── */}
            <section className="motion-reveal py-6">
                <div className="flex flex-col gap-1">
                    <p className="subpage-kicker">SPORTHUB ADMIN</p>
                    <h1 className="text-2xl font-bold tracking-tight md:text-3xl">
                        Xin chào, Quản trị viên 👋
                    </h1>
                    <p className="text-sm text-muted-foreground">
                        Tổng quan hoạt động hệ thống sân thể thao hôm nay — Chủ nhật, 07/09/2026
                    </p>
                </div>
                {liveMatch && (
                    <div className="mt-4 flex items-center gap-3 rounded-lg border border-destructive/30 bg-destructive/5 px-4 py-3">
                        <Radio className="size-4 text-destructive blink" />
                        <span className="text-sm font-semibold">
                            LIVE: {findTeam(liveMatch.homeTeamId)?.name} {liveMatch.homeScore} – {liveMatch.awayScore} {findTeam(liveMatch.awayTeamId)?.name}
                        </span>
                        <Link href={`/tournaments/1`} className="ml-auto text-xs font-medium text-primary hover:underline">
                            Xem giải đấu →
                        </Link>
                    </div>
                )}
            </section>

            {/* ── KPI Stat Cards ── */}
            <section className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
                <StatCard
                    label="Phiếu đặt hôm nay"
                    value={String(todayBookings.length)}
                    delta={12.5}
                    hint={`${weeklyBookings} phiếu trong tuần`}
                    icon={CalendarDays}
                />
                <StatCard
                    label="Tỷ lệ lấp sân"
                    value={`${occupancy}%`}
                    delta={5.2}
                    hint={`${bookedSlots}/${totalSlots} khung giờ`}
                    icon={Goal}
                />
                <StatCard
                    label="Chờ xác nhận"
                    value={String(pendingBookings.length)}
                    hint="Cần xử lý trong 15 phút"
                    icon={Hourglass}
                />
                <StatCard
                    label="Doanh thu tuần"
                    value={formatVND(weeklyRevenue)}
                    delta={9.7}
                    hint="7 ngày gần nhất"
                    icon={Wallet}
                />
            </section>

            {/* ── Revenue Chart + Notifications ── */}
            <section className="mt-6 grid gap-4 lg:grid-cols-3">
                <Card className="lg:col-span-2 motion-reveal">
                    <CardHeader>
                        <CardTitle>Doanh thu 7 ngày</CardTitle>
                        <CardDescription>Biểu đồ doanh thu theo ngày trong tuần</CardDescription>
                    </CardHeader>
                    <CardContent>
                        <RevenueChart />
                    </CardContent>
                </Card>

                <Card className="motion-reveal">
                    <CardHeader>
                        <CardTitle className="flex items-center gap-2">
                            <AlertTriangle className="size-4 text-warning" />
                            Cảnh báo & Thông báo
                        </CardTitle>
                        <CardDescription>{unreadNotifications.length} chưa đọc</CardDescription>
                    </CardHeader>
                    <CardContent className="flex flex-col gap-3">
                        {unreadNotifications.map((n) => (
                            <div key={n.id} className="flex items-start gap-3 rounded-lg border bg-muted/50 p-3">
                                <span className={cn(
                                    'mt-0.5 size-2 shrink-0 rounded-full',
                                    n.type === 'booking' && 'bg-warning',
                                    n.type === 'payment' && 'bg-destructive',
                                    n.type === 'match' && 'bg-success',
                                    n.type === 'review' && 'bg-chart-1',
                                    n.type === 'venue' && 'bg-primary',
                                )} />
                                <div className="flex min-w-0 flex-col gap-0.5">
                                    <span className="text-sm font-semibold leading-tight">{n.title}</span>
                                    <span className="truncate text-xs text-muted-foreground">{n.body}</span>
                                    <span className="text-[10px] text-muted-foreground">{n.time}</span>
                                </div>
                            </div>
                        ))}
                        {notifications.filter((n) => n.read).slice(0, 2).map((n) => (
                            <div key={n.id} className="flex items-start gap-3 rounded-lg p-3 opacity-60">
                                <span className="mt-0.5 size-2 shrink-0 rounded-full bg-muted-foreground" />
                                <div className="flex min-w-0 flex-col gap-0.5">
                                    <span className="text-sm leading-tight">{n.title}</span>
                                    <span className="truncate text-xs text-muted-foreground">{n.body}</span>
                                </div>
                            </div>
                        ))}
                    </CardContent>
                </Card>
            </section>

            {/* ── Recent Bookings + Quick Stats ── */}
            <section className="mt-6 grid gap-4 lg:grid-cols-3">
                <Card className="lg:col-span-2 motion-reveal">
                    <CardHeader className="flex-row items-center justify-between">
                        <div>
                            <CardTitle>Phiếu đặt gần đây</CardTitle>
                            <CardDescription>5 phiếu đặt mới nhất</CardDescription>
                        </div>
                        <Button variant="outline" size="sm" asChild>
                            <Link href="/bookings">Xem tất cả <ArrowRight className="ml-1 size-3.5" /></Link>
                        </Button>
                    </CardHeader>
                    <CardContent className="p-0">
                        <div className="divide-y">
                            {recentBookings.map((b) => {
                                const u = findUser(b.userId);
                                const c = findCourt(b.courtId);
                                const v = c ? findVenue(c.venueId) : undefined;
                                const sm = bookingStatusMeta[b.status];
                                const pm = paymentStatusMeta[b.paymentStatus];
                                return (
                                    <div key={b.id} className="flex items-center gap-3 px-4 py-3">
                                        <Avatar className="size-8">
                                            <AvatarFallback className="bg-accent text-[10px] font-semibold text-accent-foreground">
                                                {initials(u?.fullName ?? '')}
                                            </AvatarFallback>
                                        </Avatar>
                                        <div className="flex min-w-0 flex-1 flex-col leading-tight">
                                            <span className="text-sm font-medium">{u?.fullName}</span>
                                            <span className="truncate text-xs text-muted-foreground">
                                                {b.id} · {c?.name} · {v?.name}
                                            </span>
                                        </div>
                                        <div className="hidden flex-col items-end gap-1 sm:flex">
                                            <span className="font-mono text-sm font-semibold">{formatVND(b.total - b.discount)}</span>
                                            <StatusBadge tone={pm.tone} dot={false}>{pm.label}</StatusBadge>
                                        </div>
                                        <StatusBadge tone={sm.tone}>{sm.label}</StatusBadge>
                                    </div>
                                );
                            })}
                        </div>
                    </CardContent>
                </Card>

                <div className="flex flex-col gap-4">
                    {/* Booking by Sport */}
                    <Card className="motion-reveal">
                        <CardHeader>
                            <CardTitle className="text-base">Đặt sân theo môn</CardTitle>
                        </CardHeader>
                        <CardContent className="flex flex-col gap-2.5">
                            {bookingsBySport.map((item, i) => {
                                const max = bookingsBySport[0].value;
                                const pct = Math.round((item.value / max) * 100);
                                return (
                                    <div key={item.sport} className="flex flex-col gap-1">
                                        <div className="flex items-center justify-between text-sm">
                                            <span>{item.sport}</span>
                                            <span className="font-mono font-semibold">{item.value}</span>
                                        </div>
                                        <div className="h-2 overflow-hidden rounded-full bg-muted">
                                            <div
                                                className="h-full rounded-full bg-primary bar-grow"
                                                style={{ width: `${pct}%`, '--i': i }}
                                            />
                                        </div>
                                    </div>
                                );
                            })}
                        </CardContent>
                    </Card>

                    {/* Ongoing Tournaments */}
                    <Card className="motion-reveal">
                        <CardHeader className="flex-row items-center justify-between">
                            <CardTitle className="flex items-center gap-2 text-base">
                                <Trophy className="size-4 text-warning" /> Giải đấu
                            </CardTitle>
                            <Button variant="ghost" size="sm" asChild>
                                <Link href="/tournaments">Xem <ArrowRight className="ml-1 size-3" /></Link>
                            </Button>
                        </CardHeader>
                        <CardContent className="flex flex-col gap-2">
                            {ongoingTournaments.map((t) => (
                                <Link key={t.id} href={`/tournaments/${t.id}`} className="flex items-center gap-3 rounded-lg border p-3 transition hover:bg-muted/50">
                                    <div className="flex size-9 shrink-0 items-center justify-center rounded-md bg-primary/10 text-primary">
                                        <Trophy className="size-4" />
                                    </div>
                                    <div className="flex min-w-0 flex-col leading-tight">
                                        <span className="truncate text-sm font-medium">{t.name}</span>
                                        <span className="text-xs text-muted-foreground">
                                            {t.registeredTeams}/{t.maxTeams} đội · {t.format}
                                        </span>
                                    </div>
                                </Link>
                            ))}
                        </CardContent>
                    </Card>
                </div>
            </section>

            {/* ── Mini Stats Footer ── */}
            <section className="mini-stats mt-6 motion-reveal motion-delay-3">
                <div>
                    <strong>{venues.length}</strong>
                    <span>cơ sở thể thao</span>
                </div>
                <div>
                    <strong>{availableCourts.length}</strong>
                    <span>sân đang hoạt động</span>
                </div>
                <div>
                    <strong>{ongoingTournaments.length}</strong>
                    <span>giải đang diễn ra</span>
                </div>
                <div>
                    <strong>{teams.length}</strong>
                    <span>đội thể thao</span>
                </div>
            </section>
        </main>
    );
}
