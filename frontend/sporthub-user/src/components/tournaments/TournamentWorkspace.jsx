import { useEffect, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { Trophy, CalendarDays, MapPin, Users } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { Field, RemoteState, selectClass, useRemote } from '@/components/shared/venue-api';
import { tournamentService as api } from '@/services/tournamentService';
import { getSports, getVenues, getTournamentBracket, formatVND, apiError } from '@/services/venueService';
import { getAuthClaims } from '@/services/authz';
import { nominatedUsers } from '@/services/tournament-workflow';
import { Bracket } from '@/admin/components/tournaments/bracket';

const items = data => Array.isArray(data) ? data : data?.items ?? [];
const day = value => value?.slice(0, 10) || '';
const initial = { name: '', description: '', sportId: '', venueId: '', startDate: '', endDate: '', registrationStart: '', registrationEnd: '', maxTeams: 8, entryFee: 0, status: 'UPCOMING', matchDurationMinutes: '' };
const labels = { PENDING: 'Chờ duyệt', APPROVED: 'Đã duyệt', REJECTED: 'Từ chối', UPCOMING: 'Sắp diễn ra', CANCELLED: 'Đã hủy', ONGOING: 'Đang diễn ra', COMPLETED: 'Kết thúc' };

function TournamentForm({ tournament, onSaved, onCancel }) {
  const [form, setForm] = useState(() => ({ ...initial, ...tournament, ...Object.fromEntries(['startDate', 'endDate', 'registrationStart', 'registrationEnd'].map(key => [key, day(tournament?.[key])])) }));
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const options = useRemote(async () => ({ sports: items(await getSports()), venues: items(await getVenues({ pageSize: 100 })) }));
  const set = key => value => setForm(current => ({ ...current, [key]: value }));
  const submit = async event => {
    event.preventDefault(); setBusy(true); setError('');
    try {
      const data = { ...Object.fromEntries(Object.keys(initial).map(key => [key, form[key]])), sportId: Number(form.sportId), venueId: form.venueId ? Number(form.venueId) : null, maxTeams: Number(form.maxTeams), entryFee: Number(form.entryFee), matchDurationMinutes: form.matchDurationMinutes ? Number(form.matchDurationMinutes) : null };
      const saved = tournament ? await api.update(tournament.id, data) : await api.create(data);
      onSaved(saved);
    } catch (failure) { setError(apiError(failure)); } finally { setBusy(false); }
  };
  return <Card><CardContent className="p-5 space-y-4">
    <h2 className="text-xl font-semibold">{tournament ? 'Cập nhật giải đấu' : 'Tạo giải đấu'}</h2>
    <RemoteState resource={options} />
    <form onSubmit={submit} className="grid gap-4 sm:grid-cols-2">
      <Field label="Tên giải" value={form.name} onChange={set('name')} required maxLength={200} />
      <Field label="Mô tả" value={form.description} onChange={set('description')} maxLength={10000} />
      <label className="grid gap-1 text-sm">Môn thể thao<select className={selectClass} value={form.sportId} onChange={e => set('sportId')(e.target.value)} required><option value="">Chọn môn</option>{options.data?.sports.map(s => <option key={s.id} value={s.id}>{s.name}</option>)}</select></label>
      <label className="grid gap-1 text-sm">Địa điểm<select className={selectClass} value={form.venueId ?? ''} onChange={e => set('venueId')(e.target.value)}><option value="">Chưa chọn địa điểm</option>{options.data?.venues.map(v => <option key={v.id} value={v.id}>{v.name}</option>)}</select></label>
      <Field label="Mở đăng ký" type="date" value={form.registrationStart} onChange={set('registrationStart')} required />
      <Field label="Hạn đăng ký" type="date" value={form.registrationEnd} onChange={set('registrationEnd')} min={form.registrationStart} max={form.startDate} required />
      <Field label="Ngày bắt đầu" type="date" value={form.startDate} onChange={set('startDate')} min={form.registrationEnd} required />
      <Field label="Ngày kết thúc" type="date" value={form.endDate} onChange={set('endDate')} min={form.startDate} required />
      <Field label="Số đội tối đa" type="number" min={2} max={1024} value={form.maxTeams} onChange={set('maxTeams')} required />
      <Field label="Lệ phí cấu hình (VND)" type="number" min={0} step="0.01" max="9999999999.99" value={form.entryFee} onChange={set('entryFee')} required />
      <Field label="Thời lượng trận (phút, trống = theo môn)" type="number" min={1} max={1440} value={form.matchDurationMinutes} onChange={set('matchDurationMinutes')} />
      <label className="grid gap-1 text-sm">Trạng thái<select className={selectClass} value={form.status} onChange={e => set('status')(e.target.value)}><option value="UPCOMING">Sắp diễn ra / mở theo thời hạn</option><option value="CANCELLED">Hủy giải</option></select></label>
      <p className="sm:col-span-2 text-sm text-muted-foreground">Ngày đăng ký tính theo giờ Việt Nam, bao gồm hết ngày hạn đăng ký. Lệ phí chỉ là cấu hình, không xác nhận đã thu tiền. Roster/rank do module của Nghĩa kiểm tra.</p>
      {error && <p role="alert" className="sm:col-span-2 text-destructive">{error}</p>}
      <div className="flex gap-2"><Button type="submit" disabled={busy || options.loading || !!options.error}>{busy ? 'Đang lưu...' : 'Lưu giải'}</Button><Button type="button" variant="outline" disabled={busy} onClick={onCancel}>Hủy</Button></div>
    </form>
  </CardContent></Card>;
}

export default function TournamentWorkspace({ management = false, idOverride, onChanged }) {
  const params = useParams();
  const id = idOverride ?? params.id;
  const claims = getAuthClaims();
  const mayCreate = management && (claims.permissions.includes('MANAGE_TOURNAMENTS') || claims.roles.includes('ADMIN'));
  const base = management ? '/admin/tournaments' : '/tournaments';
  const [editing, setEditing] = useState(false);
  const [selectedTeam, setSelectedTeam] = useState('');
  const [nominees, setNominees] = useState('');
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState('');
  const [error, setError] = useState('');
  const [search, setSearch] = useState('');
  const [bracket, setBracket] = useState(null);
  const resource = useRemote(async () => {
    if (!id) return { tournaments: await api.list() };
    const tournament = await api.details(id);
    const approved = await api.approvedTeams(id);
    const registrations = claims.permissions.includes('REGISTER_TOURNAMENT') ? await api.registrations(id) : [];
    const teams = claims.permissions.includes('REGISTER_TOURNAMENT') ? await api.eligibleTeams(id) : [];
    return { tournament, approved, registrations, teams };
  }, [id, claims.userId]);
  useEffect(() => { setEditing(false); setSelectedTeam(''); setMessage(''); setError(''); setBracket(null); }, [id]);
  const refresh = () => { resource.reload(); onChanged?.(); };
  const saved = () => { setEditing(false); setMessage('Đã lưu cấu hình giải.'); refresh(); };
  const action = async operation => {
    setBusy(true); setError(''); setMessage('');
    try { await operation(); setSelectedTeam(''); setMessage('Thao tác thành công.'); refresh(); }
    catch (failure) { setError(apiError(failure)); }
    finally { setBusy(false); }
  };
  const t = resource.data?.tournament;
  const today = new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Ho_Chi_Minh', year: 'numeric', month: '2-digit', day: '2-digit' }).format(new Date());
  const open = t?.status === 'REGISTRATION_OPEN' && today >= day(t.registrationStart) && today <= day(t.registrationEnd) && resource.data.approved.length < t.maxTeams;
  const canManage = management && t?.canManage;
  const selectable = (resource.data?.teams ?? []).filter(team => !(resource.data?.registrations ?? []).some(r => r.teamId === team.id));

  return <section className="space-y-5 py-5" aria-label="Tournament & Registration">
    <div className="flex flex-wrap items-center justify-between gap-3"><h1 className="flex items-center gap-2 text-2xl font-bold"><Trophy className="text-primary" />{t?.name || 'Giải đấu SportHub'}</h1>{!id && mayCreate && <Button onClick={() => setEditing(true)}>Tạo giải đấu</Button>}{id && <Link className="text-sm underline" to={base}>Danh sách giải</Link>}</div>
    <RemoteState resource={resource} />
    {error && <p role="alert" className="rounded-lg border border-destructive p-3 text-destructive">{error}</p>}
    {message && <p role="status" className="rounded-lg border border-primary p-3">{message}</p>}
    {editing && <TournamentForm key={t?.id || 'new'} tournament={id ? t : null} onSaved={saved} onCancel={() => setEditing(false)} />}
    {!id && resource.data && <><Field label="Tìm giải đấu" value={search} onChange={setSearch} /><div className="grid gap-4 md:grid-cols-2 xl:grid-cols-3">{resource.data.tournaments.filter(item => item.name.toLowerCase().includes(search.toLowerCase())).map(item => <Card key={item.id}><CardContent className="space-y-3 p-5"><p className="text-xs uppercase tracking-wide text-primary">{item.sportName} · {labels[item.status] || item.status}</p><h2 className="text-xl font-semibold"><Link to={base + '/' + item.id}>{item.name}</Link></h2><p className="flex items-center gap-2 text-sm"><CalendarDays size={16} />{day(item.startDate)} — {day(item.endDate)}</p><p className="flex items-center gap-2 text-sm"><MapPin size={16} />{item.venueName || 'Chưa chọn địa điểm'}</p><p className="flex items-center gap-2 text-sm"><Users size={16} />{item.approvedTeamsCount ?? 0}/{item.maxTeams} đội đã duyệt · {item.registeredTeamsCount} hồ sơ</p><p className="text-sm">Lệ phí cấu hình: {formatVND(item.entryFee)}</p><Link className="font-medium text-primary underline" to={base + '/' + item.id}>Chi tiết và đăng ký</Link></CardContent></Card>)}</div>{resource.data.tournaments.length === 0 && <p>Chưa có giải đấu. Không sử dụng dữ liệu mock.</p>}</>}
    {t && <>
      <Card><CardContent className="space-y-3 p-5"><p>{t.description}</p><p>{t.sportName} · {t.venueName || 'Chưa chọn địa điểm'} · {labels[t.status] || t.status}</p><p>Thi đấu: {day(t.startDate)} — {day(t.endDate)}</p><p>Đăng ký: {day(t.registrationStart) || 'Chưa cấu hình'} — {day(t.registrationEnd) || 'Chưa cấu hình'} (giờ Việt Nam)</p><p>{resource.data.approved.length}/{t.maxTeams} đội đã duyệt · {t.registeredTeamsCount} hồ sơ · Lệ phí cấu hình {formatVND(t.entryFee)}</p><p className="text-sm text-muted-foreground">Không thu tiền qua màn hình này. Danh sách bị khóa khi đã có vòng đấu/trận đấu. Roster/rank thuộc module Nghĩa, chưa được xác nhận bởi đăng ký này.</p>{canManage && <Button disabled={t.registrationLocked} onClick={() => setEditing(true)}>Sửa cấu hình</Button>}{!management && <Button variant="outline" disabled={busy} onClick={async () => { setError(''); try { setBracket(await getTournamentBracket(id)); } catch (failure) { setError(apiError(failure)); } }}>Xem nhánh đấu</Button>}</CardContent></Card>
      {!management && <Card><CardContent className="space-y-3 p-5"><h2 className="text-lg font-semibold">Đăng ký đội tham gia (UC09)</h2>{!claims.isAuthenticated ? <Link to="/login" className="underline">Đăng nhập để chọn đội và xem hồ sơ của bạn</Link> : <><p>{open ? 'Đang mở đăng ký' : 'Chưa mở, đã đóng, đủ đội hoặc danh sách đã khóa'}</p><label className="grid gap-1 text-sm">Đội bạn làm chủ/đội trưởng, đúng môn<select className={selectClass} value={selectedTeam} onChange={e => setSelectedTeam(e.target.value)}><option value="">Chọn đội</option>{selectable.map(team => <option key={team.id} value={team.id}>{team.name}</option>)}</select></label>{!selectable.length && <p className="text-sm">Không còn đội phù hợp chưa đăng ký. Quản lý đội tại <Link className="underline" to="/my-teams">My Teams</Link>.</p>}<Field label="Mã thành viên thi đấu (phân cách bằng dấu phẩy)" value={nominees} onChange={setNominees} /><Button disabled={busy || !open || !selectedTeam || !nominees.trim() || !claims.permissions.includes('REGISTER_TOURNAMENT') && !claims.roles.includes('ADMIN')} onClick={() => action(() => api.register(id, selectedTeam, nominatedUsers(nominees)))}>Gửi đăng ký</Button></>}</CardContent></Card>}
      {claims.isAuthenticated && <Card><CardContent className="space-y-3 p-5"><h2 className="text-lg font-semibold">{canManage ? 'Xét duyệt hồ sơ' : 'Hồ sơ đội của bạn'}</h2><div className="overflow-x-auto"><table className="w-full text-left text-sm"><thead><tr className="border-b"><th className="p-2">Đội</th><th className="p-2">Trạng thái</th><th className="p-2">Ngày gửi</th>{canManage && <th className="p-2">Xét duyệt</th>}</tr></thead><tbody>{resource.data.registrations.map(r => <tr key={r.id} className="border-b"><td className="p-2">{r.teamName}</td><td className="p-2">{labels[r.registrationStatus] || r.registrationStatus}</td><td className="p-2">{day(r.registeredAt)}</td>{canManage && <td className="flex gap-2 p-2"><Button size="sm" disabled={busy || t.registrationLocked || r.registrationStatus !== 'PENDING'} onClick={() => action(() => api.review(id, r.id, 'APPROVED'))}>Duyệt</Button><Button size="sm" variant="outline" disabled={busy || t.registrationLocked || r.registrationStatus !== 'PENDING'} onClick={() => action(() => api.review(id, r.id, 'REJECTED'))}>Từ chối</Button></td>}</tr>)}</tbody></table></div>{!resource.data.registrations.length && <p>Chưa có hồ sơ trong phạm vi quyền của bạn.</p>}</CardContent></Card>}
      <Card><CardContent className="space-y-3 p-5"><h2 className="text-lg font-semibold">Đội đã được duyệt</h2><p className="text-sm text-muted-foreground">Chỉ APPROVED. tournamentId: {t.id}; Huy dùng teamId, còn ghép trận dùng id hồ sơ tournament_teams.</p><ul className="space-y-2">{resource.data.approved.map(r => <li key={r.id}>{r.teamName} · teamId {r.teamId} · tournamentTeamId {r.id}</li>)}</ul>{!resource.data.approved.length && <p>Chưa có đội APPROVED.</p>}</CardContent></Card>
      {bracket && (bracket.length ? <Bracket tournamentId={Number(id)} bracketRounds={bracket} /> : <p>Chưa có nhánh đấu.</p>)}
    </>}
  </section>;
}
