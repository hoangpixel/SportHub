import { useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { PageHeader } from '@/components/shared';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';
import { Field, RemoteState, selectClass, useRemote } from '@/components/shared/venue-api';
import { hasRole } from '@/services/authz';
import { showToast } from '@/services/toast';
import { apiError, apiTime, timeText, createCourt, createVenue, getOwnerCourts, getOwnerVenues, getSports, updateCourt, updateVenue } from '@/services/venueService';
import { CourtConfiguration } from '@/admin/components/schedule/court-configuration';
import { PeoplePicker, VenueStaffManager, CourtOperations } from '@/admin/components/venue-operations';

export function VenueManagement() {
  return hasRole(['STAFF']) && !hasRole(['ADMIN', 'OWNER']) ? <CourtOperations /> : <OwnerVenueManagement />;
}

function OwnerVenueManagement() {
  const resource = useRemote(getOwnerVenues);
  const [search, setSearch] = useState('');
  const [editing, setEditing] = useState(null);
  const venues = resource.data?.filter(venue => `${venue.name} ${venue.address} ${venue.city} ${venue.ownerUsername || ''} ${venue.ownerName || ''}`.toLocaleLowerCase().includes(search.toLocaleLowerCase())) || [];
  return <div className="space-y-6">
    <PageHeader title="Cơ sở & Sân" description="Dữ liệu thật từ hệ thống, giới hạn theo quyền sở hữu"><Button onClick={() => setEditing({})}>Thêm cơ sở</Button></PageHeader>
    <Field label="Tìm cơ sở / chủ sở hữu" value={search} onChange={setSearch} placeholder="Tên cơ sở, địa chỉ hoặc tài khoản Owner" />
    {editing && <VenueEditor key={editing.id ?? 'new'} initial={editing} onCancel={() => setEditing(null)} onSaved={() => { setEditing(null); resource.reload(); }} />}
    <RemoteState resource={resource} />
    <div className="grid gap-4 md:grid-cols-2 xl:grid-cols-3">{venues.map(venue => <Card key={venue.id}><CardHeader><CardTitle><Link to={`/admin/venues/${venue.id}`}>{venue.name}</Link></CardTitle></CardHeader><CardContent className="space-y-3">
      <p>{[venue.address, venue.ward, venue.district, venue.city].filter(Boolean).join(', ')}</p><p className="text-sm text-muted-foreground">{venue.totalCourts} sân · {venue.isActive ? 'Hoạt động' : 'Ngừng hoạt động'} · {venue.ownerName || venue.ownerUsername || `Owner #${venue.ownerId}`}</p>
      <div className="flex gap-3"><Button variant="outline" onClick={() => setEditing(venue)}>Sửa cơ sở</Button><Link className="underline self-center" to={`/admin/venues/${venue.id}`}>Quản lý sân</Link></div>
    </CardContent></Card>)}</div>
    {resource.data && !venues.length && <p>Không có cơ sở phù hợp.</p>}
  </div>;
}

function VenueEditor({ initial, onCancel, onSaved }) {
  const [form, setForm] = useState({ ...initial, isActive: initial.isActive ?? true, openTime: timeText(initial.openTime), closeTime: timeText(initial.closeTime) });
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');
  const change = (key, value) => setForm(current => ({ ...current, [key]: value }));
  const submit = async event => {
    event.preventDefault(); setSaving(true); setError('');
    try {
      const payload = { ...form, ownerId: Number(form.ownerId || 0), openTime: form.openTime ? apiTime(form.openTime) : null, closeTime: form.closeTime ? apiTime(form.closeTime) : null };
      if (initial.id) await updateVenue(initial.id, payload); else await createVenue(payload);
      showToast('Đã lưu cơ sở.', 'success'); onSaved();
    } catch (failure) { setError(apiError(failure)); }
    finally { setSaving(false); }
  };
  return <Card><CardHeader><CardTitle>{initial.id ? 'Sửa cơ sở' : 'Thêm cơ sở'}</CardTitle></CardHeader><CardContent><form onSubmit={submit}><fieldset disabled={saving} className="grid gap-4 sm:grid-cols-2">
    {[['name', 'Tên cơ sở', 200], ['address', 'Số nhà, đường', 255], ['ward', 'Phường / xã', 100], ['district', 'Quận / huyện', 100], ['city', 'Tỉnh / thành phố', 100], ['phoneNumber', 'Liên hệ', 20], ['imageUrl', 'Đường dẫn ảnh', 500], ['description', 'Mô tả', 4000]].map(([key, label, maxLength]) => <Field key={key} label={label} value={form[key]} onChange={value => change(key, value)} maxLength={maxLength} required={key === 'name' || key === 'address'} />)}
    <Field label="Giờ mở cửa (HH:mm)" value={form.openTime} onChange={value => change('openTime', value)} pattern="([01][0-9]|2[0-3]):[0-5][0-9]" />
    <Field label="Giờ đóng cửa (HH:mm)" value={form.closeTime} onChange={value => change('closeTime', value)} pattern="(([01][0-9]|2[0-3]):[0-5][0-9]|24:00)" />
    {!initial.id && hasRole(['ADMIN']) && <PeoplePicker role="OWNER" value={form.ownerId} onChange={value => change('ownerId', value)} />}
    {initial.id && <label className="flex gap-2 items-center"><input type="checkbox" checked={form.isActive} onChange={event => change('isActive', event.target.checked)} />Hoạt động</label>}
    {error && <p role="alert" className="text-destructive sm:col-span-2">{error}</p>}
    <div className="flex gap-3"><Button type="submit">Lưu cơ sở</Button><Button type="button" variant="outline" onClick={onCancel}>Hủy</Button></div>
  </fieldset></form></CardContent></Card>;
}

export function ManagedVenueDetail() {
  const { id } = useParams();
  return hasRole(['STAFF']) && !hasRole(['ADMIN', 'OWNER']) ? <CourtOperations initialVenueId={id} /> : <OwnerVenueDetail />;
}

function OwnerVenueDetail() {
  const { id } = useParams();
  const resource = useRemote(() => Promise.all([getOwnerVenues(), getOwnerCourts(id), getSports()]), [id]);
  if (!resource.data) return <RemoteState resource={resource} />;
  const venue = resource.data[0].find(item => item.id === Number(id));
  if (!venue) return <p>Không tìm thấy cơ sở trong phạm vi quản lý. <Link to="/admin/venues">Quay lại</Link></p>;
  return <ManagedCourts key={id} venue={venue} courts={resource.data[1]} sports={resource.data[2]} reload={resource.reload} />;
}

function ManagedCourts({ venue, courts, sports, reload }) {
  const [editing, setEditing] = useState(null);
  const [selectedCourt, setSelectedCourt] = useState('');
  const [search, setSearch] = useState('');
  const [status, setStatus] = useState('');
  const [sportId, setSportId] = useState('');
  const visible = courts.filter(court => court.name.toLocaleLowerCase().includes(search.toLocaleLowerCase()) && (!status || court.status === status) && (!sportId || court.sportId === Number(sportId)));
  return <div className="space-y-6"><Link className="underline" to="/admin/venues">Quay lại cơ sở</Link>
    <PageHeader title={venue.name} description={[venue.address, venue.ward, venue.district, venue.city].filter(Boolean).join(', ')}><Button disabled={!venue.isActive} onClick={() => setEditing({})}>Thêm sân</Button></PageHeader>
    <div className="grid gap-3 sm:grid-cols-2"><Field label="Tìm sân" value={search} onChange={setSearch} /><label className="grid gap-1.5 text-sm">Trạng thái<select className={selectClass} value={status} onChange={event => setStatus(event.target.value)}><option value="">Tất cả</option>{['AVAILABLE', 'MAINTENANCE', 'UNAVAILABLE', 'INACTIVE'].map(value => <option key={value}>{value}</option>)}</select></label></div>
    <label className="grid gap-1 text-sm">Lọc môn thể thao<select className={selectClass} value={sportId} onChange={event => setSportId(event.target.value)}><option value="">Tất cả</option>{sports.map(sport => <option key={sport.id} value={sport.id}>{sport.name}</option>)}</select></label>
    {editing && <CourtEditor key={editing.id ?? 'new'} initial={editing} venueId={venue.id} sports={sports} onCancel={() => setEditing(null)} onSaved={() => { setEditing(null); reload(); }} />}
    <div className="grid gap-4 md:grid-cols-2">{visible.map(court => <Card key={court.id}><CardHeader><CardTitle>{court.name}</CardTitle></CardHeader><CardContent className="space-y-3"><p>{sports.find(sport => sport.id === court.sportId)?.name} · {court.courtType || 'Chưa có loại sân'} · {court.capacity ?? '—'} người · {court.status}</p><div className="flex flex-wrap gap-2"><Button variant="outline" onClick={() => setEditing(court)}>Sửa sân</Button><Button onClick={() => setSelectedCourt(String(court.id))}>Lịch & bảng giá</Button></div></CardContent></Card>)}</div>
    {!visible.length && <p>Chưa có sân phù hợp.</p>}
    {selectedCourt && <section className="space-y-4"><h2 className="text-xl font-semibold">Lịch & giá — {courts.find(court => court.id === Number(selectedCourt))?.name}</h2><CourtConfiguration key={selectedCourt} courtId={Number(selectedCourt)} /></section>}
    <VenueStaffManager venueId={venue.id} />
    <CourtOperations initialVenueId={venue.id} />
  </div>;
}

function CourtEditor({ initial, venueId, sports, onCancel, onSaved }) {
  const [form, setForm] = useState({ ...initial, sportId: initial.sportId || '', status: initial.status || 'AVAILABLE' });
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');
  const change = (key, value) => setForm(current => ({ ...current, [key]: value }));
  const submit = async event => {
    event.preventDefault(); setSaving(true); setError('');
    try {
      const payload = { ...form, venueId, sportId: Number(form.sportId), capacity: form.capacity ? Number(form.capacity) : null, isActive: form.status !== 'INACTIVE' };
      if (initial.id) await updateCourt(initial.id, payload); else await createCourt(payload);
      showToast('Đã lưu sân.', 'success'); onSaved();
    } catch (failure) { setError(apiError(failure)); }
    finally { setSaving(false); }
  };
  return <Card><CardHeader><CardTitle>{initial.id ? 'Sửa sân' : 'Thêm sân'}</CardTitle></CardHeader><CardContent><form onSubmit={submit}><fieldset disabled={saving} className="grid gap-4 sm:grid-cols-2">
    <Field label="Tên sân" value={form.name} onChange={value => change('name', value)} maxLength="150" required />
    <label className="grid gap-1.5 text-sm">Môn thể thao<select className={selectClass} required value={form.sportId} onChange={event => change('sportId', event.target.value)}><option value="">Chọn môn</option>{!sports.some(sport => sport.id === Number(form.sportId)) && form.sportId && <option value={form.sportId}>Môn #{form.sportId} (ngừng hoạt động)</option>}{sports.map(sport => <option key={sport.id} value={sport.id}>{sport.name}</option>)}</select></label>
    <Field label="Loại sân" value={form.courtType} onChange={value => change('courtType', value)} maxLength="100" />
    <Field label="Sức chứa" type="number" min="1" max="10000" value={form.capacity} onChange={value => change('capacity', value)} />
    <Field label="Đường dẫn ảnh" value={form.imageUrl} onChange={value => change('imageUrl', value)} maxLength="500" />
    <Field label="Mô tả" value={form.description} onChange={value => change('description', value)} />
    <label className="grid gap-1.5 text-sm">Trạng thái<select className={selectClass} value={form.status} onChange={event => change('status', event.target.value)}>{['AVAILABLE', 'MAINTENANCE', 'UNAVAILABLE', 'INACTIVE'].map(value => <option key={value}>{value}</option>)}</select></label>
    {error && <p role="alert" className="text-destructive sm:col-span-2">{error}</p>}
    <div className="flex gap-3"><Button type="submit">Lưu sân</Button><Button type="button" variant="outline" onClick={onCancel}>Hủy</Button></div>
  </fieldset></form></CardContent></Card>;
}
