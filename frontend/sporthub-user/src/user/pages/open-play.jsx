import { useState } from 'react';
import { Link } from 'react-router-dom';
import { Search, MapPin, CalendarDays, Clock, Users, ArrowRight, RotateCcw, Check, Trophy, Flame } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Card, CardContent } from '@/components/ui/card';
import { Dialog, DialogContent, DialogHeader, DialogTitle, DialogDescription } from '@/components/ui/dialog';
import AddressFilters from '@/components/shared/AddressFilters';
import { sports, venues, formatVND } from '@/services/mock-data';
import { createOpenPlaySessions, openPlayDate, openPlayLevels } from '@/services/open-play';
import { getDistrict, getWard, sameLocation } from '@/services/venue-location';
import { cn } from '@/services/utils';

const normalize = (value) => value.normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/[đĐ]/g, 'd').toLowerCase().trim();
const displayDate = (date) => date.split('-').reverse().join('/');

export default function UserOpenPlayPage() {
  const [sessions] = useState(createOpenPlaySessions);
  const [joined, setJoined] = useState([]);
  const [search, setSearch] = useState('');
  const [sport, setSport] = useState('all');
  const [city, setCity] = useState('all');
  const [district, setDistrict] = useState('all');
  const [ward, setWard] = useState('all');
  const [date, setDate] = useState('');
  const [level, setLevel] = useState('all');
  const [onlyAvailable, setOnlyAvailable] = useState(false);
  const [tab, setTab] = useState('all');
  const [sort, setSort] = useState('date');
  const [selectedId, setSelectedId] = useState(null);
  const [notice, setNotice] = useState('');

  const participantCount = (session) => session.participants + Number(joined.includes(session.id));
  const isExpired = (session) => new Date(session.date + 'T' + session.startTime + ':00+07:00').getTime() <= Date.now();
  const selected = sessions.find((session) => session.id === selectedId);
  const selectedVenue = selected && venues.find((venue) => venue.id === selected.venueId);
  const filtered = sessions.filter((session) => {
    const venue = venues.find((item) => item.id === session.venueId);
    if (!venue || isExpired(session)) return false;
    if (sport !== 'all' && session.sportId !== Number(sport)) return false;
    if (city !== 'all' && !sameLocation(venue.city || venue.province, city)) return false;
    if (district !== 'all' && !sameLocation(getDistrict(venue), district)) return false;
    if (ward !== 'all' && !sameLocation(getWard(venue), ward)) return false;
    if (date && session.date !== date) return false;
    if (level !== 'all' && session.level !== level) return false;
    if (onlyAvailable && participantCount(session) >= session.capacity) return false;
    if (tab === 'joined' && !joined.includes(session.id)) return false;
    return normalize([session.title, session.host, venue.name, venue.address, venue.district, venue.city].join(' ')).includes(normalize(search));
  }).sort((first, second) => sort === 'price'
    ? first.fee - second.fee
    : (first.date + first.startTime).localeCompare(second.date + second.startTime));

  const resetFilters = () => {
    setSearch(''); setSport('all'); setCity('all'); setDistrict('all'); setWard('all');
    setDate(''); setLevel('all'); setOnlyAvailable(false); setTab('all'); setSort('date');
  };

  const toggleJoin = (session) => {
    const hasJoined = joined.includes(session.id);
    if (!hasJoined && (isExpired(session) || participantCount(session) >= session.capacity)) return;
    setJoined((previous) => hasJoined ? previous.filter((id) => id !== session.id) : [...previous, session.id]);
    setNotice(hasJoined ? 'Đã rời kèo trong bản demo.' : 'Đã tham gia kèo trong bản demo. Chưa có đăng ký hoặc thanh toán thực tế.');
  };

  return (
    <div className="mx-auto max-w-7xl px-4 py-8 sm:px-6 lg:px-8 space-y-7 bg-background">
      <section className="rounded-3xl border border-border bg-card p-6 sm:p-9 shadow-xs">
        <div className="inline-flex items-center gap-2 rounded-full border border-border bg-muted/60 px-3.5 py-1 text-[11px] font-bold uppercase tracking-wider text-muted-foreground mb-3">
          OPEN PLAY · KẾT NỐI NGƯỜI CHƠI
        </div>
        <h1 className="text-3xl sm:text-4xl font-extrabold tracking-tight text-foreground">Tìm kèo hay. Gặp đồng đội mới.</h1>
        <p className="mt-2 max-w-2xl text-sm leading-relaxed text-muted-foreground">Chưa đủ người chơi? Khám phá các buổi giao lưu phù hợp với môn thể thao, khu vực và trình độ của bạn.</p>
        <div className="mt-5 flex flex-wrap gap-2 text-xs font-semibold">
          <span className="rounded-full bg-muted/80 px-3.5 py-1.5 border border-border text-foreground">
            {sessions.filter((session) => !isExpired(session) && participantCount(session) < session.capacity).length} kèo đang tìm người
          </span>
          <span className="rounded-full bg-muted/80 px-3.5 py-1.5 border border-border text-foreground">
            {joined.length} kèo đã tham gia
          </span>
        </div>
      </section>

      <p className="rounded-2xl border border-border bg-muted/30 p-3 text-xs text-muted-foreground">
        Bản demo Open Play: dữ liệu mẫu; tham gia/rời kèo chỉ có hiệu lực trong trang hiện tại và được đặt lại khi tải lại hoặc rời trang.
      </p>
      {notice && <p role="status" className="rounded-2xl border border-border bg-card p-3 text-sm text-foreground font-semibold">{notice}</p>}

      <div className="grid gap-7 lg:grid-cols-[260px_minmax(0,1fr)]">
        <aside>
          <Card className="rounded-2xl border-border bg-card shadow-xs">
            <CardContent className="p-5 space-y-5">
              <div className="flex items-center justify-between">
                <h2 className="font-bold text-sm text-foreground">Bộ lọc tìm kèo</h2>
                <button type="button" onClick={resetFilters} className="flex items-center gap-1 text-xs text-muted-foreground hover:text-foreground cursor-pointer"><RotateCcw className="size-3" /> Xóa lọc</button>
              </div>
              <div className="space-y-1.5">
                <label htmlFor="open-play-sport" className="text-xs font-semibold text-foreground">Môn thể thao</label>
                <select id="open-play-sport" value={sport} onChange={(event) => setSport(event.target.value)} className="h-9 w-full rounded-xl border border-border bg-background px-2 text-xs">
                  <option value="all">Tất cả môn</option>
                  {sports.map((item) => <option key={item.id} value={item.id}>{item.name}</option>)}
                </select>
              </div>
              <AddressFilters city={city} district={district} ward={ward} onCityChange={setCity} onDistrictChange={setDistrict} onWardChange={setWard} />
              <p className="text-[11px] text-muted-foreground">Bộ địa chỉ 3 cấp trước tháng 7/2025.</p>
              <div className="space-y-1.5">
                <label htmlFor="open-play-date" className="text-xs font-semibold text-foreground">Ngày chơi</label>
                <Input id="open-play-date" type="date" min={openPlayDate()} value={date} onChange={(event) => setDate(event.target.value)} className="rounded-xl border-border text-xs" />
              </div>
              <div className="space-y-1.5">
                <label htmlFor="open-play-level" className="text-xs font-semibold text-foreground">Trình độ</label>
                <select id="open-play-level" value={level} onChange={(event) => setLevel(event.target.value)} className="h-9 w-full rounded-xl border border-border bg-background px-2 text-xs">
                  <option value="all">Tất cả trình độ</option>
                  {openPlayLevels.map((item) => <option key={item} value={item}>{item}</option>)}
                </select>
              </div>
              <label className="flex items-center gap-2 text-xs font-medium cursor-pointer"><input type="checkbox" className="accent-foreground" checked={onlyAvailable} onChange={(event) => setOnlyAvailable(event.target.checked)} /> Chỉ hiện kèo còn chỗ</label>
            </CardContent>
          </Card>
        </aside>

        <section className="min-w-0 space-y-5" aria-label="Danh sách kèo">
          <div className="relative">
            <Search className="absolute left-3 top-3 size-4 text-muted-foreground" />
            <Input aria-label="Tìm kèo theo tên, sân hoặc khu vực" placeholder="Tìm tên kèo, tên sân, khu vực..." value={search} onChange={(event) => setSearch(event.target.value)} className="h-10 pl-10 bg-card rounded-full border-border text-xs" />
          </div>
          <div className="flex flex-wrap items-center justify-between gap-3">
            <div className="flex rounded-full border border-border bg-muted p-1">
              {[['all', 'Tất cả kèo'], ['joined', 'Đã tham gia (' + joined.length + ')']].map(([value, label]) => (
                <button key={value} type="button" aria-pressed={tab === value} onClick={() => setTab(value)} className={cn('rounded-full px-3.5 py-1.5 text-xs font-bold transition-all cursor-pointer', tab === value ? 'bg-foreground text-background shadow-xs' : 'text-muted-foreground hover:text-foreground')}>{label}</button>
              ))}
            </div>
            <select aria-label="Sắp xếp kèo" value={sort} onChange={(event) => setSort(event.target.value)} className="h-9 rounded-full border border-border bg-card px-3 text-xs">
              <option value="date">Ngày chơi gần nhất</option><option value="price">Chi phí thấp nhất</option>
            </select>
          </div>
          <p className="text-xs text-muted-foreground" aria-live="polite">{filtered.length} kèo phù hợp</p>
          {filtered.length === 0 ? (
            <div className="rounded-2xl border border-dashed border-border bg-card p-10 text-center space-y-3">
              <Users className="mx-auto size-10 text-muted-foreground" />
              <h2 className="font-bold text-foreground">Chưa có kèo phù hợp</h2>
              <p className="text-xs text-muted-foreground">Thử đổi bộ lọc hoặc khám phá các kèo đang tìm người.</p>
              <Button variant="outline" className="rounded-full font-bold text-xs" onClick={resetFilters}>Xem tất cả kèo</Button>
            </div>
          ) : (
            <div className="grid gap-5 sm:grid-cols-2">
              {filtered.map((session) => {
                const venue = venues.find((item) => item.id === session.venueId);
                const sportInfo = sports.find((item) => item.id === session.sportId);
                const count = participantCount(session);
                const hasJoined = joined.includes(session.id);
                const full = count >= session.capacity;
                return (
                  <Card key={session.id} className="overflow-hidden rounded-2xl border border-border bg-card shadow-xs hover:shadow-md hover:border-foreground/30 transition-all duration-200 py-0 gap-0">
                    <div className="relative h-36 bg-muted">
                      <img src={venue.image} alt={venue.name} loading="lazy" className="h-full w-full object-cover" />
                      <span className="absolute left-3 top-3 rounded-full bg-black/70 backdrop-blur-md px-3 py-0.5 text-[11px] font-bold text-white border border-white/20">
                        {sportInfo?.icon} {sportInfo?.name}
                      </span>
                      <span className={cn(
                        'absolute bottom-3 right-3 rounded-full px-3 py-1 text-xs font-bold shadow-md backdrop-blur-md flex items-center gap-1 border',
                        hasJoined
                          ? 'bg-emerald-600 text-white border-emerald-400/40'
                          : full
                            ? 'bg-black/70 text-white/90 border-white/20'
                            : 'bg-warning text-warning-foreground font-black border-warning/60 shadow-amber-500/20'
                      )}>
                        {!hasJoined && !full && <Flame className="size-3.5 text-slate-950 fill-slate-950 shrink-0 animate-pulse" />}
                        {hasJoined ? 'Đã tham gia' : full ? 'Đã đủ người' : `Còn ${session.capacity - count} chỗ`}
                      </span>
                    </div>
                    <CardContent className="p-5 space-y-4">
                      <div>
                        <span className="text-[10px] font-bold uppercase tracking-wider text-muted-foreground block">{session.level}</span>
                        <h2 className="mt-1 font-bold text-base leading-snug text-foreground line-clamp-1">{session.title}</h2>
                      </div>
                      <div className="space-y-1.5 text-xs text-muted-foreground">
                        <p className="flex items-center gap-2"><MapPin className="size-3.5 shrink-0" />{venue.name} · {getDistrict(venue)}</p>
                        <p className="flex items-center gap-2"><CalendarDays className="size-3.5 shrink-0" />{displayDate(session.date)}</p>
                        <p className="flex items-center gap-2"><Clock className="size-3.5 shrink-0" />{session.startTime} – {session.endTime}</p>
                        <p className="flex items-center gap-2"><Users className="size-3.5 shrink-0" />{count}/{session.capacity} người · Chủ kèo: {session.host}</p>
                      </div>
                      <div className="flex flex-wrap items-center justify-between gap-3 border-t border-border pt-4">
                        <p className="text-sm font-bold text-foreground font-mono">{formatVND(session.fee)}<span className="text-xs font-normal text-muted-foreground"> / người</span></p>
                        <Button variant="outline" size="sm" className="rounded-full text-xs font-bold border-border hover:bg-muted" onClick={() => setSelectedId(session.id)}>Chi tiết <ArrowRight className="size-3" /></Button>
                      </div>
                    </CardContent>
                  </Card>
                );
              })}
            </div>
          )}
        </section>
      </div>

      <Dialog open={Boolean(selected)} onOpenChange={(open) => { if (!open) setSelectedId(null); }}>
        <DialogContent className="sm:max-w-lg max-h-[85vh] overflow-y-auto p-6 rounded-2xl bg-card border-border">
          {selected && selectedVenue && <>
            <DialogHeader>
              <DialogTitle className="pr-6 text-xl font-bold text-foreground">{selected.title}</DialogTitle>
              <DialogDescription className="text-xs text-muted-foreground">Open Play · Chủ kèo: {selected.host}</DialogDescription>
            </DialogHeader>
            <div className="space-y-3 text-sm">
              <p className="flex items-center gap-2 text-xs"><CalendarDays className="size-4 text-muted-foreground" />{displayDate(selected.date)} · {selected.startTime} – {selected.endTime}</p>
              <p className="flex items-center gap-2 text-xs"><Trophy className="size-4 text-muted-foreground" />{sports.find((item) => item.id === selected.sportId)?.name} · {selected.level}</p>
              <p className="flex items-center gap-2 text-xs"><Users className="size-4 text-muted-foreground" />{participantCount(selected)}/{selected.capacity} người tham gia</p>
              <div className="rounded-xl bg-muted/60 p-4 space-y-1 border border-border">
                <Link to={'/venues/' + selectedVenue.id} className="font-bold text-foreground hover:underline text-sm">{selectedVenue.name}</Link>
                <p className="text-xs text-muted-foreground">{selectedVenue.address}, {selectedVenue.district}</p>
              </div>
              <p className="leading-relaxed text-xs text-muted-foreground">{selected.description}</p>
              <p className="font-bold text-sm text-foreground">Chi phí dự kiến: <span className="font-mono">{formatVND(selected.fee)}</span> / người</p>
              <p className="text-xs text-muted-foreground">Vui lòng đến trước giờ chơi 15 phút.</p>
            </div>
            <Button
              className={cn("rounded-full font-bold", joined.includes(selected.id) ? "border-border" : "bg-foreground text-background hover:bg-foreground/90")}
              variant={joined.includes(selected.id) ? 'outline' : 'default'}
              disabled={!joined.includes(selected.id) && (participantCount(selected) >= selected.capacity || isExpired(selected))}
              onClick={() => toggleJoin(selected)}
            >
              {joined.includes(selected.id) ? <><Check className="size-4 mr-1" /> Đã tham gia · Rời kèo</> : isExpired(selected) ? 'Kèo đã bắt đầu' : participantCount(selected) >= selected.capacity ? 'Kèo đã đủ người' : 'Tham gia kèo ngay'}
            </Button>
            {notice && <p role="status" className="text-xs text-muted-foreground text-center">{notice}</p>}
          </>}
        </DialogContent>
      </Dialog>
    </div>
  );
}
