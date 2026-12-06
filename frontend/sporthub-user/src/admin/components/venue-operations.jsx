export { VenueStaffManager } from './venue-staff-manager';
import { useState, useEffect } from 'react';
import { Button } from '@/components/ui/button';
import { Field, RemoteState, selectClass, useRemote } from '@/components/shared/venue-api';
import { hasRole, hasPermission } from '@/services/authz';
import { VenueCheckIn } from './venue-check-in';
import {
  apiError,
  findVenuePeople,
  getAssignedVenues,
  getOwnerVenues,
  getOperationalCourts,
  setOperationalStatus
} from '@/services/venueService';

const courtStatusLabels = {
  AVAILABLE: 'Hoạt động',
  RESERVED: 'Đã đặt',
  IN_USE: 'Đang sử dụng',
  MAINTENANCE: 'Bảo trì',
  UNAVAILABLE: 'Không khả dụng',
  INACTIVE: 'Ngừng hoạt động',
  UNKNOWN: 'Chưa xác định',
};
const courtStatusTones = {
  AVAILABLE: 'border-emerald-200 bg-emerald-50 text-emerald-800',
  RESERVED: 'border-amber-200 bg-amber-50 text-amber-800',
  IN_USE: 'border-blue-200 bg-blue-50 text-blue-800',
  MAINTENANCE: 'border-orange-200 bg-orange-50 text-orange-800',
  UNAVAILABLE: 'border-red-200 bg-red-50 text-red-800',
  INACTIVE: 'border-slate-200 bg-slate-100 text-slate-700',
  UNKNOWN: 'border-slate-200 bg-slate-100 text-slate-700',
};

export function PeoplePicker({ role, value, onChange, label }) {
  const roleLabel = { STAFF: 'nhân viên', OWNER: 'chủ sân' }[role];
  const [keyword, setKeyword] = useState('');
  const [debouncedKeyword, setDebouncedKeyword] = useState('');
  const [selectedPerson, setSelectedPerson] = useState(null);

  useEffect(() => {
    const timer = setTimeout(() => {
      setDebouncedKeyword(keyword.trim());
    }, 250);
    return () => clearTimeout(timer);
  }, [keyword]);

  const people = useRemote(() => findVenuePeople(role, debouncedKeyword), [role, debouncedKeyword]);

  useEffect(() => {
    if (value && people.data) {
      const match = people.data.find(p => String(p.id) === String(value));
      if (match) setSelectedPerson(match);
    } else if (!value) {
      setSelectedPerson(null);
    }
  }, [value, people.data]);

  const handleSelect = (id) => {
    onChange(id);
    const match = people.data?.find(p => String(p.id) === String(id));
    if (match) setSelectedPerson(match);
  };

  const isSelectedInList = people.data?.some(p => String(p.id) === String(value));

  return (
    <div className="space-y-2 sm:col-span-2 p-3 bg-muted/20 border rounded-lg">
      <Field
        label={label || `Tìm tài khoản ${roleLabel}`}
        value={keyword}
        onChange={setKeyword}
        placeholder="Nhập tên hiển thị hoặc tên đăng nhập để tìm..."
      />
      <RemoteState resource={people} />

      <label className="grid gap-1 text-sm font-medium">
        <span>Chọn tài khoản {roleLabel}</span>
        <select
          required
          className={selectClass}
          value={value || ''}
          onChange={event => handleSelect(event.target.value)}
        >
          <option value="">-- Chọn {roleLabel} --</option>
          {value && !isSelectedInList && (
            <option value={value}>
              {selectedPerson
                ? `${selectedPerson.fullName || selectedPerson.username} (@${selectedPerson.username}) [Đang chọn]`
                : `Tài khoản đã chọn (#${value})`}
            </option>
          )}
          {people.data?.map(person => (
            <option key={person.id} value={person.id}>
              {person.fullName ? `${person.fullName} (@${person.username})` : `@${person.username}`} — Mã tài khoản: {person.id}
            </option>
          ))}
        </select>
      </label>

      {keyword && people.data && people.data.length > 0 && (
        <div className="space-y-1">
          <p className="text-xs text-muted-foreground">Kết quả tìm kiếm:</p>
          <div className="flex flex-wrap gap-1.5">
            {people.data.slice(0, 6).map(person => {
              const isSelected = String(value) === String(person.id);
              return (
                <button
                  key={person.id}
                  type="button"
                  onClick={() => handleSelect(String(person.id))}
                  className={`text-xs px-2.5 py-1 rounded-full border transition-colors cursor-pointer ${
                    isSelected
                      ? 'bg-primary text-primary-foreground border-primary font-medium'
                      : 'bg-background hover:bg-muted text-foreground'
                  }`}
                >
                  {person.fullName || person.username} (@{person.username})
                </button>
              );
            })}
          </div>
        </div>
      )}

      {value ? (
        <div className="flex items-center justify-between p-2 rounded bg-background border text-xs">
          <div>
            <span className="font-semibold text-primary">Tài khoản được chọn: </span>
            <span>
              {selectedPerson
                ? `${selectedPerson.fullName || selectedPerson.username} (@${selectedPerson.username}) - Mã tài khoản: ${value}`
                : `Mã tài khoản #${value}`}
            </span>
          </div>
          <button
            type="button"
            onClick={() => { onChange(''); setSelectedPerson(null); }}
            className="text-destructive hover:underline text-xs cursor-pointer"
          >
            Bỏ chọn
          </button>
        </div>
      ) : (
        <p className="text-xs text-muted-foreground">
          {people.data?.length
            ? `Hiển thị ${people.data.length} tài khoản ${roleLabel}. Bạn có thể chọn từ danh sách hoặc nhập tên để tìm.`
            : `Chưa có tài khoản ${roleLabel} phù hợp.`}
        </p>
      )}
    </div>
  );
}

export function CourtOperations({ initialVenueId = '' }) {
  const canView = hasPermission('VIEW_COURTS');
  const canOperate = hasPermission('OPERATE_COURTS');
  const staffOnly = hasRole(['STAFF']) && !hasRole(['OWNER', 'ADMIN']);
  const venues = useRemote(() => initialVenueId ? null : (staffOnly ? getAssignedVenues() : getOwnerVenues()), [initialVenueId, staffOnly]);
  const [filters, setFilters] = useState({ venueId: initialVenueId, keyword: '', status: '' });
  const venueId = initialVenueId || filters.venueId;
  const courts = useRemote(() => canView ? getOperationalCourts(Object.fromEntries(
    Object.entries({ ...filters, venueId }).filter(([, value]) => value !== ''))) : null, [filters, venueId, canView]);
  const change = (key, value) => setFilters(current => ({ ...current, [key]: value }));
  const venueName = courts.data?.[0]?.venueName || (initialVenueId ? 'cơ sở này' : 'cơ sở được quản lý');

  return (
    <div className="space-y-4">
      {canOperate && venueId && <VenueCheckIn key={venueId} venueId={venueId} />}
      {canOperate && !venueId && <p className="text-sm text-muted-foreground">Chọn cơ sở để mở màn hình check-in.</p>}

    <section className="space-y-4 rounded-2xl border border-border bg-card p-5">
      <div>
        <h2 className="text-base font-semibold tracking-tight text-foreground">Vận hành sân</h2>
        <p className="mt-1 text-xs text-muted-foreground">
          Xem trạng thái cấu hình sân tại {venueName}. Có thể chỉnh sửa trạng thái trong tab Sân.
        </p>
      </div>

      {canView && <div className="grid gap-3 rounded-xl border border-border bg-muted/40 p-4 text-xs sm:grid-cols-2">
        <Field label="Tìm sân" value={filters.keyword} onChange={value => change('keyword', value)} placeholder="Tên sân..." />
        {!initialVenueId && <label className="space-y-1">
          <span className="font-semibold block">Cơ sở</span>
          <select className={selectClass} value={filters.venueId} onChange={event => change('venueId', event.target.value)}>
            <option value="">Tất cả trong phạm vi</option>
            {venues.data?.map(venue => (
              <option key={venue.id} value={venue.id}>{venue.name}</option>
            ))}
          </select>
        </label>}
        <label className="space-y-1">
          <span className="font-semibold block">Trạng thái sân</span>
          <select className={selectClass} value={filters.status} onChange={event => change('status', event.target.value)}>
            <option value="">Tất cả</option>
            {['AVAILABLE', 'RESERVED', 'IN_USE', 'MAINTENANCE', 'UNAVAILABLE', 'INACTIVE', 'UNKNOWN'].map(status => (
              <option key={status} value={status}>{courtStatusLabels[status]}</option>
            ))}
          </select>
        </label>
      </div>}

      <RemoteState resource={venues} />
      <RemoteState resource={courts} />

      <div className="grid gap-3 md:grid-cols-2">
        {courts.data?.map(court => (
          <CourtOperationCard key={court.id} court={court} />
        ))}
      </div>

      {courts.data && !courts.data.length && (
        <p className="rounded-xl border border-dashed py-8 text-center text-xs text-muted-foreground">
          Không tìm thấy sân nào trong phạm vi được phân công.
        </p>
      )}
    </section>
    </div>
  );
}

function CourtOperationCard({ court }) {
  return (
    <article className="flex min-w-0 items-center justify-between gap-3 rounded-xl border border-border bg-card px-4 py-3">
      <h3 className="min-w-0 break-words text-sm font-medium">{court.name}</h3>
      <span className={`shrink-0 rounded-full border px-2 py-0.5 text-xs font-medium ${courtStatusTones[court.status] ?? courtStatusTones.UNKNOWN}`}>
        <span aria-hidden="true">●</span> {courtStatusLabels[court.status] ?? 'Chưa xác định'}
      </span>
    </article>
  );
}

export function CourtStatusControl({ court, venueActive, onSaved }) {
  const current = String(court.status).toUpperCase();
  const [selection, setSelection] = useState(current);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const unavailable = busy || !venueActive || current === 'INACTIVE';

  async function save(event) {
    event.preventDefault();
    if (unavailable || selection === current) return;
    setBusy(true);
    setError('');
    try {
      await setOperationalStatus(court.id, selection);
      await onSaved();
    } catch (failure) {
      setError(apiError(failure));
    } finally {
      setBusy(false);
    }
  }

  if (current === 'INACTIVE' || !venueActive) return null;
  return <form onSubmit={save} className="mt-2 grid gap-1.5">
    <select aria-label={'Trạng thái vận hành của ' + court.name} className={selectClass}
      disabled={unavailable} value={selection} onChange={event => { setSelection(event.target.value); setError(''); }}>
      {['AVAILABLE', 'UNAVAILABLE', 'MAINTENANCE'].map(status => (
        <option key={status} value={status}>{courtStatusLabels[status]}</option>
      ))}
    </select>
    <Button type="submit" variant="outline" size="xs" disabled={unavailable || selection === current}>Lưu trạng thái</Button>
    {error && <p role="alert" className="max-w-48 whitespace-normal text-xs text-destructive">{error}</p>}
  </form>;
}
