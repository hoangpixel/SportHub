import { useState } from 'react';
import { Link } from 'react-router-dom';
import { ArrowUpRight, CalendarDays, Clock3, MapPin, Users } from 'lucide-react';
import { RemoteState, useRemote } from '@/components/shared/venue-api';
import { Dialog, DialogContent, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { listOpenPlaySessions } from '@/services/openPlayService';
import { formatVND, getDefaultSportImage } from '@/services/venueService';
import { ReviewMarquee } from './ReviewMarquee';

const dateParts = value => {
  const date = new Date(value);
  return {
    day: new Intl.DateTimeFormat('vi-VN', { day: '2-digit', timeZone: 'Asia/Ho_Chi_Minh' }).format(date),
    month: new Intl.DateTimeFormat('vi-VN', { month: 'long', timeZone: 'Asia/Ho_Chi_Minh' }).format(date).toLocaleUpperCase('vi'),
    date: new Intl.DateTimeFormat('vi-VN', { day: '2-digit', month: '2-digit', year: 'numeric', timeZone: 'Asia/Ho_Chi_Minh' }).format(date),
  };
};

function SessionDetails({ session }) {
  return <>
    <span className="flex gap-2 text-sm text-muted-foreground">
      <MapPin className="size-4 shrink-0" aria-hidden="true" />{[session.court.name, session.venue.name].filter(Boolean).join(' · ')}
    </span>
    <span className="flex gap-2 text-sm text-muted-foreground">
      <CalendarDays className="size-4 shrink-0" aria-hidden="true" />
      {session.startsAt.slice(0, 10).split('-').reverse().join('/')} · {session.startsAt.slice(11, 16)} – {session.endsAt.slice(11, 16)}
    </span>
    <span className="flex flex-wrap justify-between gap-2 border-t pt-2 text-xs font-semibold">
      <span className="flex items-center gap-2"><Users className="size-4" aria-hidden="true" />Còn {session.availableSlots} chỗ</span>
      <span>{formatVND(session.estimatedAmountPerPlayer)} dự kiến/người</span>
    </span>
  </>;
}

export function OpenPlayMarquee() {
  const [selectedId, setSelectedId] = useState(null);
  const resource = useRemote(() => listOpenPlaySessions({ page: 1, pageSize: 6, onlyAvailable: true }));
  const sessions = resource.data?.items ?? [];
  const selected = sessions.find(session => session.id === selectedId);
  return <section className="border-y border-border bg-muted/40 py-12">
    <div className="mx-auto max-w-7xl space-y-5 px-4 sm:px-6 lg:px-8">
      <div className="flex flex-wrap items-end justify-between gap-3">
        <div>
          <h2 className="text-2xl font-extrabold tracking-tight">Khám phá kèo Open Play</h2>
          <p className="mt-1 text-sm text-muted-foreground">Tìm buổi chơi hợp trình độ, kết nối đồng đội tại SportHub</p>
        </div>
        <Link to="/open-play" className="inline-flex items-center gap-3 rounded-full border border-border bg-card py-1 pl-4 pr-1 text-xs font-semibold text-foreground shadow-xs transition-colors hover:border-primary">
          Xem tất cả kèo <span className="grid size-7 place-items-center rounded-full bg-primary text-primary-foreground"><ArrowUpRight className="size-4" aria-hidden="true" /></span>
        </Link>
      </div>
      <RemoteState resource={resource} />
      {resource.data && !sessions.length && <p role="status" className="text-sm text-muted-foreground">Chưa có kèo còn chỗ.</p>}
      {sessions.length > 0 && <ReviewMarquee label="Kèo Open Play còn chỗ, tự cuộn ngang">
        {sessions.map(session => (
          <button type="button" key={session.id} onClick={() => setSelectedId(session.id)}
            className="group w-[min(360px,calc(100vw-3rem))] shrink-0 overflow-hidden rounded-2xl border border-border bg-card text-left shadow-xs transition-shadow hover:shadow-md focus-visible:ring-2 focus-visible:ring-ring">
            <span className="relative block h-52 overflow-hidden bg-muted">
              <img src={session.venue.imageUrl || getDefaultSportImage(session.sport.name, session.sport.id)}
                alt={session.venue.name} loading="lazy"
                className="h-full w-full object-cover transition-transform duration-500 group-hover:scale-105" />
              <span className="absolute inset-0 bg-gradient-to-t from-black/75 via-transparent to-black/20" aria-hidden="true" />
              <span className="absolute left-3 top-3 max-w-[65%] truncate rounded-full bg-card/95 px-3 py-1.5 text-[11px] font-bold text-foreground shadow-sm">
                {session.sport.name}
              </span>
              <span className="absolute right-3 top-3 rounded-full bg-primary px-3 py-1.5 text-[11px] font-bold text-primary-foreground shadow-sm">
                Còn {session.availableSlots} chỗ
              </span>
              <span className="absolute bottom-3 left-4 flex items-end gap-2 text-white">
                <span className="text-4xl font-extrabold leading-none tabular-nums">{dateParts(session.startsAt).day}</span>
                <span className="pb-0.5 text-[10px] font-bold uppercase tracking-wide">{dateParts(session.startsAt).month}</span>
              </span>
            </span>
            <span className="grid min-h-48 grid-rows-[auto_1fr_auto] gap-3 p-4">
              <span>
                <span className="mb-1.5 flex items-center gap-1.5 text-[10px] font-semibold text-muted-foreground">
                  <span className="size-1.5 rounded-full bg-primary" aria-hidden="true" />
                  {session.level}
                </span>
                <span className="line-clamp-2 block min-h-10 text-sm font-bold leading-snug text-foreground">{session.title}</span>
              </span>
              <span className="space-y-2 text-xs text-muted-foreground">
                <span className="flex items-center gap-2"><MapPin className="size-3.5 shrink-0 text-primary" aria-hidden="true" />{session.venue.name}</span>
                <span className="flex items-center gap-2"><CalendarDays className="size-3.5 shrink-0 text-primary" aria-hidden="true" />{dateParts(session.startsAt).date} · {session.startsAt.slice(11, 16)}–{session.endsAt.slice(11, 16)}</span>
              </span>
              <span className="flex items-center justify-between gap-2 border-t border-border pt-3">
                <span className="min-w-0">
                  <span className="block whitespace-nowrap text-sm font-extrabold text-foreground">{formatVND(session.estimatedAmountPerPlayer)}<span className="ml-1 text-[10px] font-normal text-muted-foreground">/người</span></span>
                  <span className="mt-0.5 flex items-center gap-1 text-[10px] text-muted-foreground"><Clock3 className="size-3" aria-hidden="true" />Thu tại sân</span>
                </span>
                <span className="shrink-0 rounded-xl bg-foreground px-3.5 py-2 text-xs font-bold text-background">Xem kèo</span>
              </span>
            </span>
          </button>
        ))}
      </ReviewMarquee>}
      {selected && <Dialog open onOpenChange={open => { if (!open) setSelectedId(null); }}>
        <DialogContent className="max-h-[90dvh] overflow-y-auto sm:max-w-md">
          <DialogHeader><DialogTitle>{selected.title}</DialogTitle></DialogHeader>
          {selected.description && <p className="break-words text-sm text-muted-foreground">{selected.description}</p>}
          <SessionDetails session={selected} />
          <p className="text-sm">Đã đăng ký {selected.participantCount}/{selected.maxPlayers} người</p>
          {selected.host?.name && <p className="break-words text-sm">Người tạo kèo <strong>{selected.host.name}</strong></p>}
          <Link to="/open-play" className="text-sm font-semibold text-primary underline">Mở trang Open Play</Link>
        </DialogContent>
      </Dialog>}
    </div>
  </section>;
}
