'use client';
import { useState } from 'react';
import { ArrowLeft, Clock, MapPin, MessageSquareReply } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Avatar, AvatarFallback } from '@/components/ui/avatar';
import { Textarea } from '@/components/ui/textarea';
import { PageHeader, Stars } from '@/components/shared';
import { courts, findCourt, findUser, findVenue, initials, reviews, sports, venues } from '@/lib/mock-data';
import { cn } from '@/lib/utils';

function venueReviewStats(venueId) {
    const vr = reviews.filter((r) => r.venueId === venueId);
    const avg = vr.length ? vr.reduce((s, r) => s + r.rating, 0) / vr.length : 0;
    const unreplied = vr.filter((r) => !r.replied).length;
    return { count: vr.length, avg, unreplied };
}

export default function ReviewsPage() {
    const [selectedVenueId, setSelectedVenueId] = useState(null);
    const selectedVenue = selectedVenueId !== null ? findVenue(selectedVenueId) : null;

    if (selectedVenue) {
        return <VenueReviews venue={selectedVenue} onBack={() => setSelectedVenueId(null)} />;
    }

    return (
        <>
            <PageHeader title="Đánh giá" description="Chọn một cơ sở thể thao để xem và quản lý đánh giá từ khách hàng" />

            {/* ── Tổng quan nhanh ── */}
            <section className="mb-6 grid gap-3 sm:grid-cols-3">
                <Card>
                    <CardContent className="flex flex-col items-center gap-1 py-5">
                        <span className="font-mono text-3xl font-bold">
                            {(reviews.reduce((s, r) => s + r.rating, 0) / reviews.length).toFixed(1)}
                        </span>
                        <Stars value={reviews.reduce((s, r) => s + r.rating, 0) / reviews.length} />
                        <span className="text-xs text-muted-foreground">{reviews.length} đánh giá toàn hệ thống</span>
                    </CardContent>
                </Card>
                <Card>
                    <CardContent className="flex flex-col items-center gap-1 py-5">
                        <span className="font-mono text-3xl font-bold">{reviews.filter((r) => !r.replied).length}</span>
                        <span className="text-sm font-medium text-warning">Chưa phản hồi</span>
                        <span className="text-xs text-muted-foreground">Cần chủ sân phản hồi</span>
                    </CardContent>
                </Card>
                <Card>
                    <CardContent className="flex flex-col items-center gap-1 py-5">
                        <span className="font-mono text-3xl font-bold">{venues.filter((v) => reviews.some((r) => r.venueId === v.id)).length}</span>
                        <span className="text-sm font-medium">Cơ sở có đánh giá</span>
                        <span className="text-xs text-muted-foreground">trên tổng {venues.length} cơ sở</span>
                    </CardContent>
                </Card>
            </section>

            {/* ── Danh sách cơ sở ── */}
            <section className="grid gap-4 md:grid-cols-2 xl:grid-cols-3" aria-label="Danh sách cơ sở thể thao">
                {venues.map((v) => {
                    const stats = venueReviewStats(v.id);
                    const venueCourts = courts.filter((c) => c.venueId === v.id);
                    const sportNames = Array.from(new Set(venueCourts.map((c) => sports.find((s) => s.id === c.sportId)?.name).filter(Boolean)));
                    return (
                        <Card
                            key={v.id}
                            className="group cursor-pointer overflow-hidden pt-0 transition hover:border-primary/40 hover:shadow-md"
                            onClick={() => setSelectedVenueId(v.id)}
                        >
                            <div className="relative aspect-[16/9] overflow-hidden">
                                <img src={v.image} alt={v.name} className="size-full object-cover transition-transform duration-300 group-hover:scale-105" />
                                {stats.unreplied > 0 && (
                                    <div className="absolute right-3 top-3 rounded-md bg-warning px-2 py-0.5 text-[11px] font-bold text-warning-foreground shadow">
                                        {stats.unreplied} chưa phản hồi
                                    </div>
                                )}
                            </div>
                            <CardContent className="flex flex-col gap-3">
                                <div className="flex flex-col gap-1">
                                    <h3 className="text-base font-semibold leading-tight">{v.name}</h3>
                                    <span className="flex items-start gap-1 text-xs text-muted-foreground">
                                        <MapPin className="mt-0.5 size-3 shrink-0" /> {v.address}, {v.district}
                                    </span>
                                </div>
                                <div className="flex items-center justify-between">
                                    <div className="flex items-center gap-2">
                                        <Stars value={stats.avg} />
                                        <span className="font-mono text-sm font-semibold">{stats.avg ? stats.avg.toFixed(1) : '—'}</span>
                                        <span className="text-xs text-muted-foreground">({stats.count})</span>
                                    </div>
                                    <div className="flex flex-wrap gap-1">
                                        {sportNames.map((name) => (
                                            <span key={name} className="rounded-md bg-accent px-1.5 py-0.5 text-[10px] font-semibold text-accent-foreground">
                                                {name}
                                            </span>
                                        ))}
                                    </div>
                                </div>
                                <div className="flex items-center gap-3 text-xs text-muted-foreground">
                                    <span className="flex items-center gap-1"><Clock className="size-3" /> {v.openTime}–{v.closeTime}</span>
                                    <span>{venueCourts.length} sân</span>
                                </div>
                            </CardContent>
                        </Card>
                    );
                })}
            </section>
        </>
    );
}

// ─────────────────────────────────────────────
//  Sub-view: Đánh giá theo cơ sở
// ─────────────────────────────────────────────
function VenueReviews({ venue, onBack }) {
    const venueReviews = reviews.filter((r) => r.venueId === venue.id);
    const avg = venueReviews.length ? venueReviews.reduce((s, r) => s + r.rating, 0) / venueReviews.length : 0;
    const dist = [5, 4, 3, 2, 1].map((star) => ({ star, count: venueReviews.filter((r) => r.rating === star).length }));
    const unreplied = venueReviews.filter((r) => !r.replied).length;

    return (
        <>
            {/* ── Nút quay lại + Header ── */}
            <div className="flex flex-col gap-4 border-b border-border pb-5">
                <button onClick={onBack} className="flex w-fit items-center gap-1 text-sm text-muted-foreground hover:text-foreground">
                    <ArrowLeft className="size-4" /> Quay lại danh sách cơ sở
                </button>
                <div className="flex flex-col gap-4 md:flex-row md:items-center md:gap-6">
                    <div className="aspect-[16/9] w-full overflow-hidden rounded-lg md:aspect-auto md:h-28 md:w-44">
                        <img src={venue.image} alt={venue.name} className="size-full object-cover" />
                    </div>
                    <div className="flex flex-1 flex-col gap-1">
                        <h2 className="text-xl font-bold">{venue.name}</h2>
                        <span className="flex items-center gap-1 text-sm text-muted-foreground">
                            <MapPin className="size-3.5" /> {venue.address}, {venue.district}
                        </span>
                        <div className="mt-1 flex items-center gap-3">
                            <Stars value={avg} />
                            <span className="font-mono text-lg font-bold">{avg.toFixed(1)}</span>
                            <span className="text-sm text-muted-foreground">{venueReviews.length} đánh giá</span>
                            {unreplied > 0 && (
                                <span className="rounded-md bg-warning px-2 py-0.5 text-xs font-semibold text-warning-foreground">
                                    {unreplied} chưa phản hồi
                                </span>
                            )}
                        </div>
                    </div>
                </div>
            </div>

            {/* ── Nội dung: phân bố sao + danh sách đánh giá ── */}
            <section className="mt-6 grid gap-4 lg:grid-cols-3">
                {/* Panel phân bố sao */}
                <Card>
                    <CardHeader>
                        <CardTitle>Phân bố đánh giá</CardTitle>
                        <CardDescription>{venueReviews.length} đánh giá · {unreplied} chưa phản hồi</CardDescription>
                    </CardHeader>
                    <CardContent className="flex flex-col gap-5">
                        <div className="flex items-end gap-3">
                            <span className="font-mono text-5xl font-bold leading-none">{avg.toFixed(1)}</span>
                            <div className="flex flex-col gap-1 pb-1">
                                <Stars value={avg} />
                                <span className="text-xs text-muted-foreground">trên 5 sao</span>
                            </div>
                        </div>
                        <ul className="flex flex-col gap-2">
                            {dist.map((d) => (
                                <li key={d.star} className="flex items-center gap-2 text-xs">
                                    <span className="w-6 font-mono">{d.star}★</span>
                                    <div className="h-2 flex-1 overflow-hidden rounded-full bg-muted">
                                        <div
                                            className="h-full rounded-full bg-warning"
                                            style={{ width: venueReviews.length ? `${(d.count / venueReviews.length) * 100}%` : '0%' }}
                                        />
                                    </div>
                                    <span className="w-4 text-right font-mono text-muted-foreground">{d.count}</span>
                                </li>
                            ))}
                        </ul>
                    </CardContent>
                </Card>

                {/* Danh sách đánh giá */}
                <div className="flex flex-col gap-3 lg:col-span-2">
                    {venueReviews.length === 0 ? (
                        <Card>
                            <CardContent className="py-12 text-center text-muted-foreground">
                                Cơ sở này chưa có đánh giá nào.
                            </CardContent>
                        </Card>
                    ) : (
                        venueReviews.map((r) => {
                            const u = findUser(r.userId);
                            const c = findCourt(r.courtId);
                            return (
                                <Card key={r.id} className={cn(!r.replied && 'border-warning/50')}>
                                    <CardContent className="flex flex-col gap-3">
                                        <div className="flex items-start gap-3">
                                            <Avatar className="size-10">
                                                <AvatarFallback className="bg-accent text-xs font-semibold text-accent-foreground">
                                                    {initials(u?.fullName ?? '')}
                                                </AvatarFallback>
                                            </Avatar>
                                            <div className="flex flex-1 flex-col gap-1">
                                                <div className="flex flex-wrap items-center gap-x-2 gap-y-1">
                                                    <span className="font-medium">{u?.fullName}</span>
                                                    <Stars value={r.rating} />
                                                    <span className="text-xs text-muted-foreground">
                                                        {r.createdAt.split('-').reverse().join('/')}
                                                    </span>
                                                    {!r.replied && (
                                                        <span className="ml-auto rounded-md bg-warning px-2 py-0.5 text-[11px] font-medium text-warning-foreground">
                                                            Chưa phản hồi
                                                        </span>
                                                    )}
                                                </div>
                                                <span className="text-xs text-muted-foreground">{c?.name}</span>
                                                <p className="text-sm text-pretty">{r.comment}</p>
                                            </div>
                                        </div>
                                        {r.replied ? (
                                            <div className="ml-13 flex gap-2 rounded-md bg-muted/60 p-3 text-sm">
                                                <MessageSquareReply className="mt-0.5 size-4 shrink-0 text-primary" />
                                                <div className="flex flex-col gap-0.5">
                                                    <span className="text-xs font-semibold">Chủ sân đã phản hồi</span>
                                                    <span className="text-muted-foreground">Cảm ơn bạn đã ghé sân, hẹn gặp lại lần sau!</span>
                                                </div>
                                            </div>
                                        ) : (
                                            <div className="ml-13 flex flex-col gap-2">
                                                <Textarea
                                                    placeholder="Viết phản hồi cho khách..."
                                                    className="min-h-16 bg-background"
                                                    aria-label={`Phản hồi đánh giá của ${u?.fullName}`}
                                                />
                                                <div className="flex justify-end">
                                                    <Button size="sm">Gửi phản hồi</Button>
                                                </div>
                                            </div>
                                        )}
                                    </CardContent>
                                </Card>
                            );
                        })
                    )}
                </div>
            </section>
        </>
    );
}
