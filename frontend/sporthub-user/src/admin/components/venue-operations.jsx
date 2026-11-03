import { useState } from 'react';
import { Button } from '@/components/ui/button';
import { Card, CardHeader, CardTitle, CardContent } from '@/components/ui/card';
import { Field, RemoteState, selectClass, useRemote } from '@/components/shared/venue-api';
import { hasRole, hasPermission } from '@/services/authz';
import { decideCourtReservation } from '@/services/venueService';
import { apiError, findVenuePeople, getVenueStaff, assignVenueStaff, revokeVenueStaff, getAssignedVenues, getOwnerVenues, getSports, getOperationalCourts, setOperationalStatus, checkInCourt, finishCourtUse } from '@/services/venueService';

export function PeoplePicker({ role, value, onChange }) {
  const [keyword, setKeyword] = useState('');
  const people = useRemote(() => findVenuePeople(role, keyword), [role, keyword]);
  return <div className="space-y-2">
    <Field label={`Tìm tài khoản ${role}`} value={keyword} onChange={text => { setKeyword(text); onChange(''); }} placeholder="Tên hoặc username" />
    <RemoteState resource={people} />
    <label className="grid gap-1 text-sm">Chọn tài khoản<select required className={selectClass} value={value || ''} onChange={event => onChange(event.target.value)}>
      <option value="">Chọn {role}</option>{people.data?.map(person => <option key={person.id} value={person.id}>{person.fullName || person.username} — {person.username} (#{person.id})</option>)}
    </select></label>
    <p className="text-xs text-muted-foreground">Tối đa 30 kết quả; nhập tên để tìm thêm.</p>
  </div>;
}

export function VenueStaffManager({ venueId }) {
  const staff = useRemote(() => getVenueStaff(venueId), [venueId]);
  const [userId, setUserId] = useState('');
  const [keyword, setKeyword] = useState('');
  const [status, setStatus] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const run = async action => {
    setBusy(true); setError('');
    try { await action(); setUserId(''); staff.reload(); } catch (failure) { setError(apiError(failure)); } finally { setBusy(false); }
  };
  const visible = staff.data?.filter(person => `${person.username} ${person.fullName || ''}`.toLocaleLowerCase().includes(keyword.toLocaleLowerCase()) && (!status || String(person.isActive) === status)) || [];
  return <Card><CardHeader><CardTitle>Phân công nhân viên cơ sở</CardTitle></CardHeader><CardContent className="space-y-4">
    <form onSubmit={event => { event.preventDefault(); run(() => assignVenueStaff(venueId, Number(userId))); }}><fieldset disabled={busy} className="space-y-3">
      <PeoplePicker role="STAFF" value={userId} onChange={setUserId} /><Button disabled={!userId}>Phân công</Button>
    </fieldset></form>
    {error && <p role="alert" className="text-destructive">{error}</p>}
    <div className="grid gap-3 sm:grid-cols-2"><Field label="Tìm nhân viên đã phân công" value={keyword} onChange={setKeyword} /><label>Trạng thái phân công<select className={selectClass} value={status} onChange={event => setStatus(event.target.value)}><option value="">Tất cả</option><option value="true">Đã phân công</option><option value="false">Đã thu hồi</option></select></label></div>
    <RemoteState resource={staff} />
    {visible.map(person => <div key={person.userId} className="flex flex-wrap justify-between items-center gap-3 border rounded-lg p-3"><div><p>{person.fullName || person.username} — {person.username}</p><p className="text-sm text-muted-foreground">{person.isActive ? person.canOperate ? 'Đang phụ trách' : 'Đã phân công nhưng tài khoản/quyền không còn hợp lệ' : 'Đã thu hồi'}</p></div><Button disabled={busy} variant="outline" onClick={() => run(() => person.isActive ? revokeVenueStaff(venueId, person.userId) : assignVenueStaff(venueId, person.userId))}>{person.isActive ? 'Thu hồi' : 'Phân công lại'}</Button></div>)}
    {staff.data && !visible.length && <p>Không có nhân viên phù hợp.</p>}
  </CardContent></Card>;
}

export function CourtOperations({ initialVenueId = '' }) {
  const staffOnly = hasRole(['STAFF']) && !hasRole(['OWNER', 'ADMIN']);
  const venues = useRemote(staffOnly ? getAssignedVenues : getOwnerVenues);
  const sports = useRemote(getSports);
  const [filters, setFilters] = useState({ venueId: initialVenueId, sportId: '', keyword: '', status: '' });
  const courts = useRemote(() => getOperationalCourts(Object.fromEntries(Object.entries(filters).filter(([, value]) => value !== ''))), [filters]);
  const change = (key, value) => setFilters(current => ({ ...current, [key]: value }));
  return <section className="space-y-4"><h2 className="text-xl font-semibold">Vận hành sân {staffOnly ? 'được phân công' : ''}</h2>
    <p className="text-sm text-muted-foreground">Trạng thái theo dữ liệu thật. RESERVED là có lịch, IN_USE là đã check-in; không tự suy ra khách đã đến từ lịch đặt.</p>
    <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4"><Field label="Tìm sân" value={filters.keyword} onChange={value => change('keyword', value)} />
      <label>Cơ sở<select className={selectClass} value={filters.venueId} onChange={event => change('venueId', event.target.value)}><option value="">Tất cả trong phạm vi</option>{venues.data?.map(venue => <option key={venue.id} value={venue.id}>{venue.name}</option>)}</select></label>
      <label>Môn thể thao<select className={selectClass} value={filters.sportId} onChange={event => change('sportId', event.target.value)}><option value="">Tất cả</option>{sports.data?.map(sport => <option key={sport.id} value={sport.id}>{sport.name}</option>)}</select></label>
      <label>Trạng thái<select className={selectClass} value={filters.status} onChange={event => change('status', event.target.value)}><option value="">Tất cả</option>{['AVAILABLE', 'RESERVED', 'IN_USE', 'MAINTENANCE', 'UNAVAILABLE', 'INACTIVE', 'UNKNOWN'].map(status => <option key={status}>{status}</option>)}</select></label>
    </div><RemoteState resource={venues} /><RemoteState resource={sports} /><RemoteState resource={courts} />
    <Button variant="outline" onClick={() => { venues.reload(); courts.reload(); }}>Làm mới trạng thái</Button>
    <div className="grid gap-4 md:grid-cols-2">{courts.data?.map(court => <CourtOperationCard key={court.id} court={court} reload={courts.reload} />)}</div>
    {courts.data && !courts.data.length && <p>Không có sân phù hợp trong phạm vi được cấp.</p>}
  </section>;
}

function CourtOperationCard({ court, reload }) {
  const [bookingCode, setBookingCode] = useState('');
  const [status, setStatus] = useState(court.configuredStatus);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const run = async action => {
    setBusy(true); setError('');
    try { await action(); reload(); } catch (failure) { setError(apiError(failure)); } finally { setBusy(false); }
  };
  const canOperate = hasPermission(['OPERATE_COURTS']);
  return <Card><CardHeader><CardTitle>{court.name}</CardTitle></CardHeader><CardContent className="space-y-3"><p>{court.venueName} · {court.status}</p>
    {court.isOverdue && <p role="alert" className="text-destructive">Quá giờ kết thúc. Xác minh khách đã rời sân trước khi kết thúc phiên; hệ thống chưa tự mở lại lịch.</p>}
    {!canOperate ? <p>Cần quyền OPERATE_COURTS. Đăng nhập lại sau khi được cấp quyền.</p> : <fieldset disabled={busy} className="space-y-3">
      {court.sessionId ? <Button onClick={() => run(() => finishCourtUse(court.id, court.sessionId))}>Kết thúc sử dụng</Button> : <form onSubmit={event => { event.preventDefault(); run(() => checkInCourt(court.id, bookingCode)); }} className="space-y-2"><Field label="Mã booking" required maxLength={50} value={bookingCode} onChange={setBookingCode} /><Button disabled={court.configuredStatus !== 'AVAILABLE' || court.status === 'UNKNOWN' || court.status === 'INACTIVE'}>Check-in đúng khung giờ</Button><div className="flex flex-wrap gap-2"><Button type="button" variant="outline" disabled={!bookingCode.trim()} onClick={() => run(() => decideCourtReservation(court.id, bookingCode, 'CONFIRMED'))}>Xác nhận booking chờ</Button><Button type="button" variant="outline" disabled={!bookingCode.trim()} onClick={() => run(() => decideCourtReservation(court.id, bookingCode, 'REJECTED'))}>Từ chối booking chờ</Button></div><p className="text-xs text-muted-foreground">Xác nhận đặt sân không phải xác nhận thanh toán.</p></form>}
      {!court.sessionId && court.configuredStatus !== 'INACTIVE' && <div className="flex gap-2"><select aria-label="Trạng thái khai thác" className={selectClass} value={status} onChange={event => setStatus(event.target.value)}>{['AVAILABLE', 'UNAVAILABLE', 'MAINTENANCE'].map(value => <option key={value}>{value}</option>)}</select><Button variant="outline" onClick={() => run(() => setOperationalStatus(court.id, status))}>Lưu</Button></div>}
    </fieldset>}
    {error && <p role="alert" className="text-destructive">{error}</p>}
  </CardContent></Card>;
}
