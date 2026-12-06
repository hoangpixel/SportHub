import { useEffect, useMemo, useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import {
  ArrowRight, CalendarDays, Check, Clock, Flame, MapPin, RotateCcw, Search, Trophy, Users,
} from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Card, CardContent } from '@/components/ui/card';
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import AddressFilters from '@/components/shared/AddressFilters';
import OpenPlayUserCombobox from '@/components/shared/OpenPlayUserCombobox';
import SearchableSelect from '@/components/shared/SearchableSelect';
import { apiError, formatVND, getAvailability, getCourts, getDefaultSportImage, getSports } from '@/services/venueService';
import { hasPermission, getAuthClaims } from '@/services/authz';
import { rememberPendingBooking } from '@/services/pendingBookingRecovery';
import {
  addOpenPlayGuest, createOpenPlaySession, getOpenPlaySession, joinOpenPlaySession,
  addOpenPlayRegisteredUser, leaveOpenPlaySession, listOpenPlaySessions,
} from '@/services/openPlayService';
import { openPlayDate, openPlayLevels } from '@/services/open-play';
import { getDistrict, getWard, sameLocation } from '@/services/venue-location';
import { cn } from '@/services/utils';

const normalize = value => String(value || '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/[đĐ]/g, 'd').toLowerCase().trim();
const dateText = value => String(value || '').slice(0, 10).split('-').reverse().join('/');
const timeText = value => String(value || '').slice(11, 16);
const toVnDate = value => {
  if (!value) return new Date(NaN);
  return /([zZ]|[+-]\d{2}:\d{2})$/.test(value) ? new Date(value) : new Date(`${value}+07:00`);
};
const expired = session => toVnDate(session.startsAt).getTime() <= Date.now();
const describeApiError = error => apiError(error);
const getCourtSportId = court => String(court?.sportId ?? court?.sport?.id ?? '');

function CreateOpenPlayDialog({ open, onOpenChange, onCreated, sports = [] }) {
  const [courts, setCourts] = useState([]);
  const [slots, setSlots] = useState([]);
  const [selectedSlots, setSelectedSlots] = useState([]);
  const [sportId, setSportId] = useState('');
  const [courtId, setCourtId] = useState('');
  const [date, setDate] = useState(openPlayDate(1));
  const [title, setTitle] = useState('');
  const [phone, setPhone] = useState('');
  const [level, setLevel] = useState('Mọi trình độ');
  const [minPlayers, setMinPlayers] = useState('2');
  const [maxPlayers, setMaxPlayers] = useState('6');
  const [initialPlayers, setInitialPlayers] = useState('1');
  const [joinDeadline, setJoinDeadline] = useState('');
  const [description, setDescription] = useState('');
  const [loadingCourts, setLoadingCourts] = useState(false);
  const [loadingSlots, setLoadingSlots] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState('');
  const [slotError, setSlotError] = useState('');

  // Reset form mỗi khi mở dialog
  useEffect(() => {
    if (!open) return;
    setTitle('');
    setPhone('');
    setSportId(String(sports[0]?.id || ''));
    setCourtId('');
    setDate(openPlayDate(1));
    setLevel('Mọi trình độ');
    setMinPlayers('2');
    setMaxPlayers('6');
    setInitialPlayers('1');
    setJoinDeadline('');
    setDescription('');
    setSlots([]);
    setSelectedSlots([]);
    setError('');
    setSlotError('');
  }, [open, sports]);

  // Tải danh sách sân khi mở dialog
  useEffect(() => {
    if (!open) return undefined;
    const controller = new AbortController();
    setLoadingCourts(true);
    getCourts({ status: 'AVAILABLE' }).then(items => {
      if (controller.signal.aborted) return;
      const active = items.filter(court => String(court.status || 'AVAILABLE').toUpperCase() === 'AVAILABLE');
      setCourts(active);
    }).catch(failure => {
      if (!controller.signal.aborted) setError(describeApiError(failure));
    }).finally(() => {
      if (!controller.signal.aborted) setLoadingCourts(false);
    });
    return () => controller.abort();
  }, [open]);

  // Lọc sân theo bộ môn đã chọn
  const filteredCourts = useMemo(() => {
    if (!sportId) return courts;
    return courts.filter(item => getCourtSportId(item) === String(sportId));
  }, [courts, sportId]);

  // Tự động chọn sân đầu tiên hợp lệ khi đổi bộ môn hoặc tải xong danh sách sân
  useEffect(() => {
    if (!open) return;
    setCourtId(current => {
      if (current && filteredCourts.some(item => String(item.id) === String(current))) {
        return current;
      }
      return String(filteredCourts[0]?.id || '');
    });
  }, [open, filteredCourts]);

  // Tải khung giờ trống theo sân & ngày
  useEffect(() => {
    if (!open || !courtId || !date) {
      setSlots([]);
      setSelectedSlots([]);
      return undefined;
    }
    const controller = new AbortController();
    setSlots([]);
    setSelectedSlots([]);
    setSlotError('');
    setLoadingSlots(true);
    getAvailability(Number(courtId), date, controller.signal).then(result => {
      if (!controller.signal.aborted) setSlots(result.filter(slot => slot.isAvailable));
    }).catch(failure => {
      if (!controller.signal.aborted) setSlotError(describeApiError(failure));
    }).finally(() => {
      if (!controller.signal.aborted) setLoadingSlots(false);
    });
    return () => controller.abort();
  }, [open, courtId, date]);

  const court = filteredCourts.find(item => item.id === Number(courtId));
  const selectedSlotItems = useMemo(
    () => slots.filter(slot => selectedSlots.includes(slot.timeSlotId)),
    [slots, selectedSlots],
  );
  const selectedCost = selectedSlotItems.reduce((sum, slot) => sum + Number(slot.price || 0), 0);

  // Hạn tham gia tối đa dựa trên khung giờ sớm nhất người dùng đã chọn
  const earliestSelectedStart = useMemo(() => {
    if (!selectedSlotItems.length) return '';
    return selectedSlotItems
      .map(slot => String(slot.startTime).slice(0, 5))
      .sort()[0];
  }, [selectedSlotItems]);

  async function submit(event) {
    event.preventDefault();
    if (submitting) return;
    setError('');

    if (!sportId) {
      setError('Vui lòng chọn môn thể thao.');
      return;
    }
    if (!selectedSlots.length) {
      setError('Chọn ít nhất một khung giờ còn trống.');
      return;
    }
    if (!phone.trim()) {
      setError('Vui lòng nhập số điện thoại liên hệ.');
      return;
    }
    if (Number(minPlayers) > Number(maxPlayers)) {
      setError('Số người tối thiểu không được lớn hơn sức chứa tối đa.');
      return;
    }
    if (!Number.isInteger(Number(initialPlayers)) || Number(initialPlayers) < 1
      || Number(initialPlayers) > Number(maxPlayers)) {
      setError('Số người có sẵn phải từ 1 đến sức chứa tối đa.');
      return;
    }

    setSubmitting(true);
    try {
      const booking = await createOpenPlaySession({
        courtId: Number(courtId),
        date,
        timeSlotIds: selectedSlots,
        requestId: crypto.randomUUID(),
        title: title.trim(),
        phone: phone.trim(),
        level,
        minPlayers: Number(minPlayers),
        maxPlayers: Number(maxPlayers),
        initialPlayers: Number(initialPlayers),
        joinDeadline: `${joinDeadline}:00`,
        note: description.trim() || null,
      });
      await onCreated(booking, court, date);
    } catch (failure) {
      setError(describeApiError(failure));
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-xl">
        <DialogHeader>
          <DialogTitle>Tạo buổi Open Play</DialogTitle>
          <DialogDescription>Chọn môn thể thao, sân và khung giờ còn trống. Booking chỉ được công khai sau khi hoàn tất thanh toán.</DialogDescription>
        </DialogHeader>
        <form className="grid gap-3" onSubmit={submit}>
          <label className="grid gap-1 text-xs font-semibold">Tên buổi chơi
            <Input required minLength={3} maxLength={100} value={title} onChange={event => setTitle(event.target.value)} />
          </label>
          <label className="grid gap-1 text-xs font-semibold">Số điện thoại liên hệ
            <Input
              type="tel"
              required
              minLength={8}
              maxLength={20}
              placeholder="Ví dụ: 0901234567"
              value={phone}
              onChange={event => setPhone(event.target.value)}
            />
          </label>
          <div className="grid gap-3 sm:grid-cols-2">
            <div className="grid gap-1 text-xs font-semibold">Môn thể thao
              <SearchableSelect ariaLabel="Môn thể thao" searchLabel="Tìm môn thể thao" value={sportId}
                options={sports.map(item => ({ value: String(item.id), label: item.name }))}
                onChange={setSportId} disabled={!sports.length} placeholder="Chọn môn thể thao" />
            </div>
            <div className="grid gap-1 text-xs font-semibold">Sân
              <SearchableSelect ariaLabel="Sân" searchLabel="Tìm sân" value={courtId}
                options={filteredCourts.map(item => ({
                  value: String(item.id),
                  label: `${item.venueName || item.venue?.name || 'Cơ sở'} · ${item.name}`,
                }))}
                onChange={setCourtId} disabled={loadingCourts || !filteredCourts.length}
                placeholder={filteredCourts.length ? 'Chọn sân' : 'Không có sân phù hợp'} />
            </div>
          </div>
          <label className="grid gap-1 text-xs font-semibold">Ngày chơi
            <Input type="date" min={openPlayDate()} value={date} onChange={event => setDate(event.target.value)} required />
          </label>
          <fieldset className="grid gap-2">
            <legend className="text-xs font-semibold">Khung giờ còn trống</legend>
            {loadingSlots && <p role="status" className="text-xs text-muted-foreground">Đang tải lịch sân…</p>}
            {slotError && <p role="alert" className="text-xs text-destructive">{slotError}</p>}
            {!loadingSlots && !slotError && slots.length === 0 && (
              <p className="text-xs text-muted-foreground">
                {courtId ? 'Không còn khung giờ trống trong ngày đã chọn.' : 'Vui lòng chọn sân để xem khung giờ trống.'}
              </p>
            )}
            <div className="grid max-h-36 gap-2 overflow-y-auto sm:grid-cols-2">
              {slots.map(slot => (
                <label key={slot.timeSlotId} className="flex items-center gap-2 rounded-lg border p-2 text-xs">
                  <input
                    type="checkbox"
                    checked={selectedSlots.includes(slot.timeSlotId)}
                    onChange={event => setSelectedSlots(previous => event.target.checked
                      ? [...previous, slot.timeSlotId] : previous.filter(id => id !== slot.timeSlotId))}
                  />
                  <span>{String(slot.startTime).slice(0, 5)}–{String(slot.endTime).slice(0, 5)} · {formatVND(slot.price)}</span>
                </label>
              ))}
            </div>
          </fieldset>
          <div className="grid gap-3 sm:grid-cols-2">
            <label className="grid gap-1 text-xs font-semibold">Trình độ
              <select value={level} onChange={event => setLevel(event.target.value)} className="h-9 rounded-xl border border-border bg-background px-2">
                {openPlayLevels.map(item => <option key={item}>{item}</option>)}
              </select>
            </label>
            <label className="grid gap-1 text-xs font-semibold">Ít nhất
              <Input
                type="number"
                min="2"
                max="100"
                required
                value={minPlayers}
                onChange={event => setMinPlayers(event.target.value)}
              />
            </label>
            <label className="grid gap-1 text-xs font-semibold">Sức chứa tối đa
              <Input
                type="number"
                min={minPlayers || '2'}
                max="100"
                required
                value={maxPlayers}
                onChange={event => setMaxPlayers(event.target.value)}
              />
            </label>
            <label className="grid gap-1 text-xs font-semibold">Số người có sẵn
              <Input
                type="number"
                min="1"
                max={maxPlayers || '1'}
                required
                value={initialPlayers}
                onChange={event => setInitialPlayers(event.target.value)}
              />
              <span className="font-normal text-muted-foreground">
                Đã bao gồm bạn (chủ kèo). Nếu có sẵn bạn đi cùng, hệ thống sẽ tự giữ chỗ trước.
              </span>
            </label>
          </div>
          <label className="grid gap-1 text-xs font-semibold">Hạn tham gia
            <Input
              type="datetime-local"
              value={joinDeadline}
              onChange={event => setJoinDeadline(event.target.value)}
              required
              max={date && earliestSelectedStart ? `${date}T${earliestSelectedStart}` : undefined}
            />
          </label>
          <label className="grid gap-1 text-xs font-semibold">Mô tả
            <textarea
              maxLength={500}
              value={description}
              onChange={event => setDescription(event.target.value)}
              className="min-h-20 rounded-xl border border-border bg-background p-2 text-sm"
            />
          </label>
          <p className="text-xs text-muted-foreground">Tổng phí sân: {formatVND(selectedCost)}. Người tạo thanh toán theo quy trình đặt sân hiện có.</p>
          {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
          <div className="flex justify-end gap-2">
            <Button type="button" variant="outline" disabled={submitting} onClick={() => onOpenChange(false)}>Đóng</Button>
            <Button type="submit" disabled={submitting || loadingCourts || loadingSlots || !courtId || !selectedSlots.length}>
              {submitting ? 'Đang tạo booking…' : 'Tiếp tục thanh toán'}
            </Button>
          </div>
        </form>
      </DialogContent>
    </Dialog>
  );
}

export default function UserOpenPlayPage() {
  const navigate = useNavigate();
  const auth = getAuthClaims();
  const [sessions, setSessions] = useState([]);
  const [sports, setSports] = useState([]);
  const [page, setPage] = useState(1);
  const [totalPages, setTotalPages] = useState(1);
  const [loading, setLoading] = useState(true);
  const [loadingMore, setLoadingMore] = useState(false);
  const [loadingDetailId, setLoadingDetailId] = useState(null);
  const [error, setError] = useState('');
  const [sport, setSport] = useState('all');
  const [city, setCity] = useState('all');
  const [district, setDistrict] = useState('all');
  const [ward, setWard] = useState('all');
  const [date, setDate] = useState('');
  const [level, setLevel] = useState('all');
  const [onlyAvailable, setOnlyAvailable] = useState(false);
  const [tab, setTab] = useState('all');
  const [sort, setSort] = useState('date');
  const [search, setSearch] = useState('');
  const [debouncedSearch, setDebouncedSearch] = useState('');
  const [selected, setSelected] = useState(null);
  const [notice, setNotice] = useState('');
  const [actionError, setActionError] = useState('');
  const [busy, setBusy] = useState(false);
  const [joinQuantity, setJoinQuantity] = useState('1');
  const [createOpen, setCreateOpen] = useState(false);
  const [revision, setRevision] = useState(0);

  useEffect(() => {
    const timer = setTimeout(() => setDebouncedSearch(search.trim()), 300);
    return () => clearTimeout(timer);
  }, [search]);

  const query = useMemo(() => ({
    page: 1, pageSize: 50,
    ...(sport !== 'all' ? { sportId: Number(sport) } : {}),
    ...(date ? { dateFrom: date, dateTo: date } : {}),
    ...(debouncedSearch ? { keyword: debouncedSearch } : {}),
    ...(onlyAvailable ? { onlyAvailable: true } : {}),
    ...(tab === 'joined' ? { joinedOnly: true } : {}),
  }), [sport, date, debouncedSearch, onlyAvailable, tab]);

  useEffect(() => {
    let active = true;
    const controller = new AbortController();
    setLoading(true);
    setError('');
    listOpenPlaySessions(query, controller.signal).then(result => {
      if (!active) return;
      setSessions(result.items);
      setPage(result.page);
      setTotalPages(result.totalPages);
    }).catch(failure => {
      if (active && !controller.signal.aborted) {
        setSessions([]);
        setError(describeApiError(failure));
      }
    }).finally(() => {
      if (active) setLoading(false);
    });
    return () => { active = false; controller.abort(); };
  }, [query, revision]);

  useEffect(() => {
    let active = true;
    getSports().then(items => { if (active) setSports(Array.isArray(items) ? items : []); })
      .catch(failure => { if (active) setError(current => current || describeApiError(failure)); });
    return () => { active = false; };
  }, []);

  const resetFilters = () => {
    setSearch(''); setSport('all'); setCity('all'); setDistrict('all'); setWard('all');
    setDate(''); setLevel('all'); setOnlyAvailable(false); setTab('all'); setSort('date');
  };
  const isJoined = session => session.currentUserParticipationStatus === 'JOINED';
  const filtered = sessions.filter(session => {
    const venue = session.venue;
    if (!venue || expired(session)) return false;
    if (city !== 'all' && !sameLocation(venue.city, city)) return false;
    if (district !== 'all' && !sameLocation(getDistrict(venue), district)) return false;
    if (ward !== 'all' && !sameLocation(getWard(venue), ward)) return false;
    if (level !== 'all' && session.level !== level) return false;
    if (onlyAvailable && session.availableSlots <= 0) return false;
    if (tab === 'joined' && !isJoined(session)) return false;
    return normalize([session.title, session.host?.name, venue.name, venue.address, getDistrict(venue), venue.city].join(' '))
      .includes(normalize(search));
  }).sort((first, second) => sort === 'price'
    ? first.estimatedAmountPerPlayer - second.estimatedAmountPerPlayer
    : first.startsAt.localeCompare(second.startsAt));

  async function refreshSelected(id) {
    setRevision(value => value + 1);
    if (!id) return;
    try { setSelected(await getOpenPlaySession(id)); } catch (failure) { setActionError(describeApiError(failure)); }
  }

  async function openDetail(sessionId) {
    if (loadingDetailId) return;
    setLoadingDetailId(sessionId);
    setJoinQuantity('1');
    setSelected(null);
    setActionError('');
    try {
      setSelected(await getOpenPlaySession(sessionId));
    } catch (failure) {
      setActionError(describeApiError(failure));
    } finally {
      setLoadingDetailId(null);
    }
  }

  async function toggleParticipation(session) {
    if (!auth.isAuthenticated) {
      setActionError('Vui lòng đăng nhập để tham gia hoặc rời buổi chơi.');
      return;
    }
    if (busy) return;
    setBusy(true);
    setActionError('');
    setNotice('');
    try {
      const joined = isJoined(session);
      const groupSize = Number(session.currentUserGroupSize || 1);
      if (joined && groupSize > 1
        && !window.confirm(`Bạn đang giữ chỗ cho cả nhóm ${groupSize} người. Rời buổi chơi sẽ trả lại toàn bộ ${groupSize} chỗ cho kèo. Bạn có chắc chắn muốn rời không?`)) {
        return;
      }
      if (joined) await leaveOpenPlaySession(session.id);
      else {
        const quantity = Number(joinQuantity);
        if (!Number.isInteger(quantity) || quantity < 1 || quantity > session.availableSlots) {
          setActionError('Số lượng người tham gia vượt quá số chỗ còn lại.');
          return;
        }
        await joinOpenPlaySession(session.id, quantity);
      }
      setJoinQuantity('1');
      setNotice(joined
        ? `Bạn đã rời buổi chơi${groupSize > 1 ? ` cùng nhóm ${groupSize} người` : ''}.`
        : `Bạn đã tham gia buổi chơi${Number(joinQuantity) > 1 ? ` (${joinQuantity} người)` : ''}.`);
      await refreshSelected(session.id);
    } catch (failure) {
      setActionError(describeApiError(failure));
    } finally {
      setBusy(false);
    }
  }

  async function loadMore() {
    if (loadingMore || page >= totalPages) return;
    setLoadingMore(true);
    setError('');
    try {
      const result = await listOpenPlaySessions({ ...query, page: page + 1 });
      setSessions(previous => [...previous, ...result.items]);
      setPage(result.page);
      setTotalPages(result.totalPages);
    } catch (failure) {
      setError(describeApiError(failure));
    } finally {
      setLoadingMore(false);
    }
  }

  async function onCreated(booking) {
    rememberPendingBooking(booking.id);
    navigate(`/payment?bookingId=${booking.id}`, { state: { bookingId: booking.id, booking, total: booking.totalAmount } });
  }

  const joinedCount = sessions.filter(isJoined).length;
  const availableCount = sessions.filter(session => !expired(session) && session.availableSlots > 0).length;
  const isSelectedJoined = selected ? isJoined(selected) : false;

  return (
    <div className="mx-auto max-w-7xl space-y-7 bg-background px-4 py-8 sm:px-6 lg:px-8">
      <section className="rounded-3xl border border-border bg-card p-6 shadow-xs sm:p-9">
        <div className="mb-3 inline-flex items-center gap-2 rounded-full border border-border bg-muted/60 px-3.5 py-1 text-[11px] font-bold uppercase tracking-wider text-muted-foreground">
          OPEN PLAY · KẾT NỐI NGƯỜI CHƠI
        </div>
        <div className="flex flex-wrap items-start justify-between gap-4">
          <div>
            <h1 className="text-3xl font-extrabold tracking-tight text-foreground sm:text-4xl">Tìm kèo hay. Gặp đồng đội mới.</h1>
            <p className="mt-2 max-w-2xl text-sm leading-relaxed text-muted-foreground">Khám phá buổi chơi công khai theo môn thể thao, khu vực và trình độ.</p>
          </div>
          {auth.isAuthenticated && <Button onClick={() => setCreateOpen(true)}>Tạo buổi chơi</Button>}
        </div>
        {!auth.isAuthenticated && <p className="mt-4 text-sm text-muted-foreground"><Link className="font-semibold underline" to="/login">Đăng nhập</Link> để tạo hoặc tham gia buổi chơi.</p>}
        <div className="mt-5 flex flex-wrap gap-2 text-xs font-semibold">
          <span className="rounded-full border border-border bg-muted/80 px-3.5 py-1.5 text-foreground">{availableCount} kèo còn chỗ</span>
          <span className="rounded-full border border-border bg-muted/80 px-3.5 py-1.5 text-foreground">{joinedCount} kèo đã tham gia</span>
        </div>
      </section>

      {notice && <p role="status" className="rounded-2xl border border-border bg-card p-3 text-sm font-semibold text-foreground">{notice}</p>}
      {actionError && <p role="alert" className="rounded-2xl border border-destructive/40 bg-card p-3 text-sm text-destructive">{actionError}</p>}

      <div className="grid gap-7 lg:grid-cols-[260px_minmax(0,1fr)]">
        <aside>
          <Card className="rounded-2xl border-border bg-card shadow-xs">
            <CardContent className="space-y-5 p-5">
              <div className="flex items-center justify-between">
                <h2 className="text-sm font-bold text-foreground">Bộ lọc tìm kèo</h2>
                <button type="button" onClick={resetFilters} className="flex cursor-pointer items-center gap-1 text-xs text-muted-foreground hover:text-foreground"><RotateCcw className="size-3" /> Xóa lọc</button>
              </div>
              <div className="space-y-1.5">
                <label className="grid gap-1.5 text-xs font-semibold text-foreground">Môn thể thao
                  <SearchableSelect ariaLabel="Môn thể thao" searchLabel="Tìm môn thể thao" value={sport}
                    options={[{ value: 'all', label: 'Tất cả môn' }, ...sports.map(item => ({ value: String(item.id), label: item.name }))]}
                    onChange={setSport} selectedLabel="Tất cả môn" placeholder="Tất cả môn"
                    className="h-9 rounded-xl border-border bg-background px-2 text-xs" />
                </label>
              </div>
              <AddressFilters city={city} district={district} ward={ward}
                onCityChange={setCity} onDistrictChange={setDistrict} onWardChange={setWard} />
              <div className="space-y-1.5">
                <label htmlFor="open-play-date" className="text-xs font-semibold text-foreground">Ngày chơi</label>
                <Input id="open-play-date" type="date" min={openPlayDate()} value={date} onChange={event => setDate(event.target.value)} className="rounded-xl border-border text-xs" />
              </div>
              <div className="space-y-1.5">
                <label htmlFor="open-play-level" className="text-xs font-semibold text-foreground">Trình độ</label>
                <select id="open-play-level" value={level} onChange={event => setLevel(event.target.value)} className="h-9 w-full rounded-xl border border-border bg-background px-2 text-xs">
                  <option value="all">Tất cả trình độ</option>
                  {openPlayLevels.map(item => <option key={item}>{item}</option>)}
                </select>
              </div>
              <label className="flex cursor-pointer items-center gap-2 text-xs font-medium">
                <input type="checkbox" className="accent-foreground" checked={onlyAvailable} onChange={event => setOnlyAvailable(event.target.checked)} />
                Chỉ hiện kèo còn chỗ
              </label>
            </CardContent>
          </Card>
        </aside>

        <section className="min-w-0 space-y-5" aria-label="Danh sách kèo">
          <div className="relative">
            <Search className="absolute left-3 top-3 size-4 text-muted-foreground" />
            <Input aria-label="Tìm kèo theo tên, sân hoặc khu vực" placeholder="Tìm tên kèo, tên sân, khu vực..."
              value={search} onChange={event => setSearch(event.target.value)} className="h-10 rounded-full border-border bg-card pl-10 text-xs" />
          </div>
          <div className="flex flex-wrap items-center justify-between gap-3">
            <div className="flex rounded-full border border-border bg-muted p-1">
              {[['all', 'Tất cả kèo'], ['joined', `Đã tham gia (${joinedCount})`]].map(([value, label]) => (
                <button key={value} type="button" aria-pressed={tab === value} onClick={() => setTab(value)}
                  className={cn('cursor-pointer rounded-full px-3.5 py-1.5 text-xs font-bold transition-all', tab === value ? 'bg-foreground text-background shadow-xs' : 'text-muted-foreground hover:text-foreground')}>{label}</button>
              ))}
            </div>
            <select aria-label="Sắp xếp kèo" value={sort} onChange={event => setSort(event.target.value)} className="h-9 rounded-full border border-border bg-card px-3 text-xs">
              <option value="date">Ngày chơi gần nhất</option><option value="price">Chi phí thấp nhất</option>
            </select>
          </div>
          {loading && <p role="status" className="rounded-2xl border bg-card p-5 text-sm">Đang tải các buổi Open Play…</p>}
          {error && <div role="alert" className="flex flex-wrap items-center justify-between gap-3 rounded-2xl border border-destructive/40 bg-card p-4 text-sm text-destructive">
            <span>{error}</span><Button variant="outline" onClick={() => setRevision(value => value + 1)}>Thử lại</Button>
          </div>}
          {!loading && !error && (
            <>
              <p className="text-xs text-muted-foreground" aria-live="polite">{filtered.length} kèo phù hợp</p>
              {filtered.length === 0 ? (
                <div className="space-y-3 rounded-2xl border border-dashed border-border bg-card p-10 text-center">
                  <Users className="mx-auto size-10 text-muted-foreground" />
                  <h2 className="font-bold text-foreground">Chưa có kèo phù hợp</h2>
                  <p className="text-xs text-muted-foreground">Thử đổi bộ lọc hoặc tạo một buổi chơi mới.</p>
                  <Button variant="outline" className="rounded-full text-xs font-bold" onClick={resetFilters}>Xóa bộ lọc</Button>
                </div>
              ) : (
                <div className="grid gap-5 sm:grid-cols-2">
                  {filtered.map(session => {
                    const hasJoined = isJoined(session);
                    const full = session.availableSlots <= 0;
                    const image = session.venue.imageUrl || getDefaultSportImage(session.sport.name, session.sport.id);
                    const isOpening = loadingDetailId === session.id;
                    return (
                      <Card key={session.id} className="gap-0 overflow-hidden rounded-2xl border border-border bg-card py-0 shadow-xs transition-all hover:border-foreground/30 hover:shadow-md">
                        <div className="relative h-36 bg-muted">
                          <img src={image} alt={session.venue.name} loading="lazy" className="h-full w-full object-cover" />
                          <span className="absolute left-3 top-3 rounded-full border border-white/20 bg-black/70 px-3 py-0.5 text-[11px] font-bold text-white">
                            {session.sport.iconUrl ? <img src={session.sport.iconUrl} className="mr-1 inline size-4 object-contain" alt="" /> : null}{session.sport.name}
                          </span>
                          <span className={cn('absolute bottom-3 right-3 flex items-center gap-1 rounded-full border px-3 py-1 text-xs font-bold shadow-md backdrop-blur-md',
                            hasJoined ? 'border-emerald-400/40 bg-emerald-600 text-white' : full ? 'border-white/20 bg-black/70 text-white/90' : 'border-warning/60 bg-warning text-warning-foreground')}>
                            {!hasJoined && !full && <Flame className="size-3.5 fill-current" />}
                            {hasJoined ? 'Đã tham gia' : full ? 'Đã đủ người' : `Còn ${session.availableSlots} chỗ`}
                          </span>
                        </div>
                        <CardContent className="space-y-4 p-5">
                          <div>
                            <span className="block text-[10px] font-bold uppercase tracking-wider text-muted-foreground">{session.level}</span>
                            <h2 className="mt-1 line-clamp-1 text-base font-bold leading-snug text-foreground">{session.title}</h2>
                          </div>
                          <div className="space-y-1.5 text-xs text-muted-foreground">
                            <p className="flex items-center gap-2"><MapPin className="size-3.5 shrink-0" />{session.venue.name} · {getDistrict(session.venue)}</p>
                            <p className="flex items-center gap-2"><CalendarDays className="size-3.5 shrink-0" />{dateText(session.startsAt)}</p>
                            <p className="flex items-center gap-2"><Clock className="size-3.5 shrink-0" />{timeText(session.startsAt)} – {timeText(session.endsAt)}</p>
                            <p className="flex items-center gap-2"><Users className="size-3.5 shrink-0" />{session.participantCount}/{session.maxPlayers} người · Chủ kèo: {session.host.name}</p>
                          </div>
                          <div className="flex flex-wrap items-center justify-between gap-3 border-t border-border pt-4">
                            <p className="font-mono text-sm font-bold text-foreground">{formatVND(session.estimatedAmountPerPlayer)}<span className="font-sans text-xs font-normal text-muted-foreground"> / người (ước tính)</span></p>
                            <Button
                              variant="outline"
                              size="sm"
                              disabled={Boolean(loadingDetailId)}
                              className="rounded-full border-border text-xs font-bold hover:bg-muted"
                              onClick={() => openDetail(session.id)}
                            >
                              {isOpening ? 'Đang tải…' : <>Chi tiết <ArrowRight className="size-3" /></>}
                            </Button>
                          </div>
                        </CardContent>
                      </Card>
                    );
                  })}
                </div>
              )}
              {page < totalPages && <div className="text-center"><Button variant="outline" disabled={loadingMore} onClick={loadMore}>{loadingMore ? 'Đang tải…' : 'Tải thêm'}</Button></div>}
            </>
          )}
        </section>
      </div>

      <Dialog open={Boolean(selected)} onOpenChange={open => { if (!open) setSelected(null); }}>
        <DialogContent className="max-h-[85vh] overflow-y-auto rounded-2xl border-border bg-card p-6 sm:max-w-lg">
          {selected && <>
            <DialogHeader>
              <DialogTitle className="pr-6 text-xl font-bold text-foreground">{selected.title}</DialogTitle>
              <DialogDescription className="text-xs text-muted-foreground">Open Play · Chủ kèo: {selected.host.name}</DialogDescription>
            </DialogHeader>
            <div className="space-y-3 text-sm">
              <p className="flex items-center gap-2 text-xs"><CalendarDays className="size-4 text-muted-foreground" />{dateText(selected.startsAt)} · {timeText(selected.startsAt)} – {timeText(selected.endsAt)}</p>
              <p className="flex items-center gap-2 text-xs"><Trophy className="size-4 text-muted-foreground" />{selected.sport.name} · {selected.level}</p>
              <p className="flex items-center gap-2 text-xs"><Users className="size-4 text-muted-foreground" />{selected.participantCount}/{selected.maxPlayers} người · {selected.availableSlots} chỗ còn lại</p>
              <div className="rounded-xl border border-border bg-muted/60 p-4">
                <Link to={`/venues/${selected.venue.id}`} className="text-sm font-bold text-foreground hover:underline">{selected.venue.name}</Link>
                <p className="text-xs text-muted-foreground">{selected.venue.address}, {getDistrict(selected.venue)}</p>
                <p className="mt-1 text-xs text-muted-foreground">Sân: {selected.court.name}</p>
              </div>
              {selected.description && <p className="text-xs leading-relaxed text-muted-foreground">{selected.description}</p>}
              <p className="text-xs text-muted-foreground">Hạn tham gia: {toVnDate(selected.joinDeadline).toLocaleString('vi-VN')}</p>
              <p className="text-sm font-bold text-foreground">Chi phí ước tính: <span className="font-mono">{formatVND(selected.estimatedAmountPerPlayer)}</span> / người</p>
              <div>
                <h3 className="mb-2 text-sm font-bold">Người tham gia</h3>
                {selected.participants.length === 0 && <p className="text-xs text-muted-foreground">Chưa có participant.</p>}
                <ul className="grid gap-2">
                  {selected.participants.map(participant => (
                    <li key={participant.id} className="flex items-center gap-2 rounded-lg bg-muted/40 p-2 text-xs">
                      {participant.avatarUrl && <img src={participant.avatarUrl} alt="" className="size-7 rounded-full object-cover" />}
                      <span className="font-medium">{participant.name}</span>
                      <span className="rounded-full border px-2 py-0.5 text-[10px]">{participant.type === 'GUEST' ? 'Guest' : 'Tài khoản'}</span>
                      {participant.isHost && <span className="ml-auto text-muted-foreground">Chủ kèo</span>}
                    </li>
                  ))}
                </ul>
              </div>
              {isSelectedJoined && selected.host.id === Number(auth.userId)
                ? <>
                  <p className="text-xs text-muted-foreground">
                    Bạn là chủ kèo và đang giữ chỗ cho {selected.currentUserGroupSize || 1} người.
                  </p>
                  <Button
                    className="w-full rounded-full font-bold"
                    variant="outline"
                    disabled={busy}
                    onClick={() => toggleParticipation(selected)}
                  >
                    <Check className="mr-1 size-4" /> Rời buổi chơi
                  </Button>
                </>
                : <>
                  {isSelectedJoined
                    ? <p className="text-xs font-semibold text-muted-foreground">
                      Bạn đã tham gia ({selected.currentUserGroupSize || 1} người).
                    </p>
                    : <label className="grid gap-1 text-xs font-semibold">
                      Số lượng người tham gia
                      <Input
                        type="number"
                        min="1"
                        max={selected.availableSlots}
                        value={joinQuantity}
                        onChange={event => setJoinQuantity(event.target.value)}
                        disabled={selected.availableSlots <= 0}
                      />
                      <span className="font-normal text-muted-foreground">
                        Chỉ cần đăng ký bằng tài khoản của bạn; người đi cùng sẽ được giữ chỗ trong cùng nhóm.
                      </span>
                    </label>}
                  <Button
                    className="w-full rounded-full font-bold"
                    variant={isSelectedJoined ? 'outline' : 'default'}
                    disabled={
                      busy ||
                      (!isSelectedJoined && (selected.registrationStatus === 'FULL' || selected.registrationStatus === 'CLOSED'
                        || !Number.isInteger(Number(joinQuantity)) || Number(joinQuantity) < 1
                        || Number(joinQuantity) > selected.availableSlots))
                    }
                    onClick={() => toggleParticipation(selected)}
                  >
                    {isSelectedJoined ? <><Check className="mr-1 size-4" /> Rời buổi chơi</>
                      : selected.registrationStatus === 'FULL' ? 'Buổi chơi đã đủ người'
                        : selected.registrationStatus === 'CLOSED' ? 'Đã đóng đăng ký' : 'Tham gia buổi chơi'}
                  </Button>
                </>}
              {actionError && <p role="alert" className="text-xs text-destructive">{actionError}</p>}
              {(selected.host.id === Number(auth.userId) || hasPermission(['MANAGE_OPEN_PLAY_PARTICIPANTS']))
                && <ManagerGuestForm session={selected} onChanged={() => refreshSelected(selected.id)} />}
            </div>
          </>}
        </DialogContent>
      </Dialog>
      <CreateOpenPlayDialog open={createOpen} onOpenChange={setCreateOpen} onCreated={onCreated} sports={sports} />
    </div>
  );
}

function ManagerGuestForm({ session, onChanged }) {
  const [mode, setMode] = useState('user');
  const [targetUser, setTargetUser] = useState(null);
  const [name, setName] = useState('');
  const [phone, setPhone] = useState('');
  const [quantity, setQuantity] = useState('1');
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);

  async function submit(event) {
    event.preventDefault();
    setBusy(true);
    setError('');
    try {
      if (mode === 'user') {
        if (!targetUser) {
          setError('Vui lòng chọn tài khoản người chơi.');
          return;
        }
        await addOpenPlayRegisteredUser(session.id, {
          userId: targetUser.id,
          username: targetUser.username,
          quantity: Number(quantity),
        });
        setTargetUser(null);
      } else {
        await addOpenPlayGuest(session.id, {
          guestName: name.trim(),
          guestPhone: phone.trim(),
          quantity: Number(quantity),
        });
        setName('');
        setPhone('');
      }
      setQuantity('1');
      await onChanged();
    } catch (failure) {
      setError(describeApiError(failure));
    } finally {
      setBusy(false);
    }
  }

  return (
    <form className="grid gap-2 rounded-lg border p-3" onSubmit={submit}>
      <h3 className="text-sm font-bold">Thêm người chơi</h3>
      <div className="grid grid-cols-2 gap-2">
        <Button type="button" variant={mode === 'user' ? 'default' : 'outline'} onClick={() => setMode('user')}>Tài khoản</Button>
        <Button type="button" variant={mode === 'guest' ? 'default' : 'outline'} onClick={() => setMode('guest')}>Guest</Button>
      </div>
      {mode === 'user'
        ? <OpenPlayUserCombobox
          bookingId={session.id}
          value={targetUser}
          onChange={setTargetUser}
          excludeUserIds={session.participants.filter(participant => participant.userId).map(participant => participant.userId)}
          disabled={busy || session.availableSlots <= 0}
        />
        : <>
          <Input aria-label="Tên Guest Open Play" placeholder="Họ tên" required minLength={2} maxLength={150} value={name} onChange={event => setName(event.target.value)} />
          <Input aria-label="Số điện thoại Guest Open Play" placeholder="Số điện thoại" required minLength={8} maxLength={20} value={phone} onChange={event => setPhone(event.target.value)} />
        </>}
      <label className="grid gap-1 text-xs font-semibold">
        Số lượng người
        <Input
          type="number"
          min="1"
          max={session.availableSlots}
          required
          value={quantity}
          onChange={event => setQuantity(event.target.value)}
          disabled={busy || session.availableSlots <= 0}
        />
      </label>
      <Button type="submit" disabled={busy || session.availableSlots <= 0
        || !Number.isInteger(Number(quantity)) || Number(quantity) < 1 || Number(quantity) > session.availableSlots
        || (mode === 'user' ? !targetUser : !name.trim() || !phone.trim())}>
        {busy ? 'Đang thêm…' : 'Thêm người chơi'}
      </Button>
      {error && <p role="alert" className="text-xs text-destructive">{error}</p>}
    </form>
  );
}