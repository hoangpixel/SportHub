import { useState } from 'react';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { Field, RemoteState, selectClass, useRemote } from '@/components/shared/venue-api';
import { getSports, getVenues, apiError } from '@/services/venueService';
import { tournamentService as api } from '@/services/tournamentService';

const initial = { name: '', description: '', sportId: '', venueId: '', startDate: '', endDate: '', registrationStart: '', registrationEnd: '', isRanked: false, maxTeams: 8, entryFee: 0, matchDurationMinutes: 90, options: { fourTeams: 0, twelveTeams: 0, hasFinal: false, hasThirdPlace: false, tieBreaker: 0 } };

export function TournamentForm({ tournament, onSaved, onCancel }) {
  const [form, setForm] = useState(() => tournament ? { ...initial, ...Object.fromEntries(Object.keys(initial).filter(key => tournament[key] != null).map(key => [key, tournament[key]])), ...Object.fromEntries(["startDate", "endDate", "registrationStart", "registrationEnd"].map(key => [key, tournament[key]?.slice(0, 10) ?? ""])) } : initial);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const options = useRemote(async () => {
    const [sports, venues] = await Promise.all([getSports(), getVenues()]);
    return { sports, venues };
  });
  const set = key => value => setForm(current => ({ ...current, [key]: value }));
  const option = (key, value) => setForm(current => ({ ...current, options: { ...current.options, [key]: value } }));
  const submit = async event => {
    event.preventDefault(); setBusy(true); setError('');
    try {
      const data = {
        ...form,
        sportId: Number(form.sportId),
        venueId: form.venueId ? Number(form.venueId) : null,
        maxTeams: Number(form.maxTeams),
        entryFee: Number(form.entryFee),
        matchDurationMinutes: Number(form.matchDurationMinutes),
      };
      const saved = tournament ? await api.update(tournament.id, data) : await api.create(data);
      onSaved(tournament?.id ?? saved.id);
    } catch (failure) { setError(apiError(failure)); } finally { setBusy(false); }
  };
  return <Dialog open onOpenChange={open => { if (!open && !busy) onCancel(); }}>
    <DialogContent className="sm:max-w-3xl" showCloseButton={!busy}>
    <DialogHeader className="pr-10">
      <DialogTitle>{tournament ? 'Sửa cấu hình giải' : 'Tạo giải đấu'}</DialogTitle>
    </DialogHeader>
    <RemoteState resource={options} />
    <form onSubmit={submit} aria-busy={busy}>
    <fieldset disabled={busy} className="grid min-w-0 gap-4 sm:grid-cols-2">
      <Field label="Tên giải" value={form.name} onChange={set('name')} required maxLength={200} />
      <Field label="Mô tả" value={form.description} onChange={set('description')} maxLength={10000} />
      <label className="grid gap-1 text-sm">Môn thể thao<select className={selectClass} value={form.sportId} onChange={e => set('sportId')(e.target.value)} disabled={!!tournament} required><option value="">Chọn môn</option>{options.data?.sports.filter(s => s.status === 'ACTIVE' || s.id === tournament?.sportId).map(s => <option key={s.id} value={s.id}>{s.name}</option>)}</select></label>
      <label className="grid gap-1 text-sm">Địa điểm
        <select className={selectClass} value={form.venueId} onChange={event => set('venueId')(event.target.value)}>
          <option value="">Chưa chọn địa điểm</option>
          {tournament?.venueId && options.data && !options.data.venues.some(venue => venue.id === tournament.venueId) &&
            <option value={tournament.venueId}>{tournament.venueName || `Địa điểm #${tournament.venueId}`}</option>}
          {options.data?.venues.map(venue => <option key={venue.id} value={venue.id}>{venue.name}</option>)}
        </select>
      </label>
      <Field label="Mở đăng ký" type="date" value={form.registrationStart} onChange={set('registrationStart')} required />
      <Field label="Hạn đăng ký" type="date" value={form.registrationEnd} onChange={set('registrationEnd')} min={form.registrationStart} max={form.startDate} required />
      <Field label="Ngày bắt đầu" type="date" value={form.startDate} onChange={set('startDate')} min={form.registrationEnd} required />
      <Field label="Ngày kết thúc" type="date" value={form.endDate} onChange={set('endDate')} min={form.startDate} required />
      <Field label="Lệ phí cấu hình (VND)" type="number" min={0} max="9999999999.99" step="0.01" value={form.entryFee} onChange={set('entryFee')} required />
      <Field label="Thời lượng trận (phút)" type="number" min={1} max={1440} value={form.matchDurationMinutes} onChange={set('matchDurationMinutes')} required />
      <label className="flex items-center gap-2 text-sm">
        <input type="checkbox" checked={form.isRanked} onChange={event => set('isRanked')(event.target.checked)} />
        Tính điểm xếp hạng Elo
      </label>
      {form.isRanked && <p className="text-sm text-muted-foreground sm:col-span-2">
        Có thể lưu giải trước khi tạo mùa. Mỗi trận Elo sẽ thuộc mùa xếp hạng đang hoạt động của môn tại thời điểm bắt đầu trận.
      </p>}
      <label className="grid gap-1 text-sm">Số đội tối đa
        <select className={selectClass} value={form.maxTeams} onChange={event => set('maxTeams')(event.target.value)}>
          {[3,4,5,6,7,8,9,10,11,12,16,24,32].map(count => <option key={count}>{count}</option>)}
        </select>
      </label>
      {Number(form.maxTeams) >= 4 && <label className="grid gap-1 text-sm">Thể thức khi có 4 đội
        <select className={selectClass} value={form.options.fourTeams} onChange={event => option('fourTeams', Number(event.target.value))}>
          <option value={0}>Vòng tròn</option><option value={1}>Loại trực tiếp</option>
        </select>
      </label>}
      {Number(form.maxTeams) >= 12 && <label className="grid gap-1 text-sm">Thể thức khi có 12 đội
        <select className={selectClass} value={form.options.twelveTeams} onChange={event => option('twelveTeams', Number(event.target.value))}>
          <option value={0}>3 bảng</option><option value={1}>4 bảng</option>
        </select>
      </label>}
      <label className="grid gap-1 text-sm">Ưu tiên khi bằng điểm
        <select className={selectClass} value={form.options.tieBreaker} onChange={event => option('tieBreaker', Number(event.target.value))}>
          <option value={0}>Đối đầu</option><option value={1}>Hiệu số chung</option>
        </select>
      </label>
      <label className="flex items-center gap-2 text-sm"><input type="checkbox" checked={form.options.hasFinal} onChange={event => option('hasFinal', event.target.checked)} /> Chung kết sau vòng tròn 3 hoặc 5 đội</label>
      {Number(form.maxTeams) >= 5 && <label className="flex items-center gap-2 text-sm"><input type="checkbox" checked={form.options.hasThirdPlace} onChange={event => option('hasThirdPlace', event.target.checked)} /> Tranh hạng ba sau vòng tròn 5 đội</label>}
      {error && <p role="alert" className="sm:col-span-2 text-destructive">{error}</p>}
      <div className="flex gap-2"><Button type="submit" disabled={busy || options.loading || !!options.error}>{busy ? 'Đang lưu...' : 'Lưu giải'}</Button><Button type="button" variant="outline" disabled={busy} onClick={onCancel}>Hủy</Button></div>
    </fieldset>
    </form>
    </DialogContent>
  </Dialog>;
}
