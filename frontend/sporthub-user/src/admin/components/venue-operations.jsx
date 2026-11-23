import { useState, useEffect } from 'react';
import { Button } from '@/components/ui/button';
import { Card, CardHeader, CardTitle, CardContent, CardDescription } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Field, RemoteState, selectClass, useRemote } from '@/components/shared/venue-api';
import { hasRole, hasPermission } from '@/services/authz';
import { decideCourtReservation } from '@/services/venueService';
import {
  apiError,
  findVenuePeople,
  getVenueStaff,
  assignVenueStaff,
  revokeVenueStaff,
  getAssignedVenues,
  getOwnerVenues,
  getSports,
  getOperationalCourts,
  setOperationalStatus,
  checkInCourt,
  finishCourtUse,
  completeCourtBooking
} from '@/services/venueService';
import { UserCheck, UserMinus, Shield, Search, CheckCircle, RefreshCw, Key, LogIn, LogOut } from 'lucide-react';

const courtStatusLabels = {
  AVAILABLE: 'Còn trống',
  RESERVED: 'Đã đặt',
  IN_USE: 'Đang sử dụng',
  MAINTENANCE: 'Đang bảo trì',
  UNAVAILABLE: 'Không khả dụng',
  INACTIVE: 'Ngừng hoạt động',
  UNKNOWN: 'Chưa xác định',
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

export function VenueStaffManager({ venueId }) {
  const staff = useRemote(() => getVenueStaff(venueId), [venueId]);
  const [userId, setUserId] = useState('');
  const [keyword, setKeyword] = useState('');
  const [status, setStatus] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');

  const run = async (action) => {
    setBusy(true);
    setError('');
    try {
      await action();
      setUserId('');
      staff.reload();
    } catch (failure) {
      setError(apiError(failure));
    } finally {
      setBusy(false);
    }
  };

  const visible = staff.data?.filter(person =>
    `${person.username} ${person.fullName || ''}`.toLocaleLowerCase().includes(keyword.toLocaleLowerCase()) &&
    (!status || String(person.isActive) === status)
  ) || [];

  return (
    <Card className="border-border shadow-xs">
      <CardHeader className="pb-3">
        <CardTitle className="text-base flex items-center gap-2">
          <UserCheck className="size-4 text-primary" /> Phân công nhân viên vận hành cơ sở
        </CardTitle>
        <CardDescription className="text-xs">
          Chủ sân phân công nhân viên phụ trách xác nhận khách đến, đổi trạng thái sân và tiếp đón khách tại cơ sở này.
        </CardDescription>
      </CardHeader>
      <CardContent className="space-y-4">
        <form onSubmit={event => { event.preventDefault(); run(() => assignVenueStaff(venueId, Number(userId))); }}>
          <fieldset disabled={busy} className="space-y-3">
            <PeoplePicker role="STAFF" value={userId} onChange={setUserId} />
            <Button type="submit" disabled={!userId} className="font-bold cursor-pointer">
              <UserCheck className="size-4 mr-1.5" /> Phân công nhân viên
            </Button>
          </fieldset>
        </form>

        {error && (
          <p role="alert" className="text-xs text-red-500 font-semibold p-2.5 rounded bg-red-50 border border-red-200">
            {error}
          </p>
        )}

        <div className="grid gap-3 sm:grid-cols-2 pt-2 border-t">
          <Field label="Tìm nhân viên đã phân công" value={keyword} onChange={setKeyword} placeholder="Tìm theo tên hoặc tên đăng nhập..." />
          <label className="space-y-1 text-xs">
            <span className="font-semibold block">Trạng thái phân công</span>
            <select className={selectClass} value={status} onChange={event => setStatus(event.target.value)}>
              <option value="">Tất cả</option>
              <option value="true">Đang phụ trách</option>
              <option value="false">Đã thu hồi</option>
            </select>
          </label>
        </div>

        <RemoteState resource={staff} />

        <div className="space-y-2">
          {visible.map(person => (
            <div key={person.userId} className="flex flex-wrap justify-between items-center gap-3 border rounded-xl p-3 bg-card">
              <div>
                <p className="font-semibold text-xs text-foreground">
                  {person.fullName || person.username} (@{person.username})
                </p>
                <p className="text-[11px] text-muted-foreground">
                  {person.isActive
                    ? person.canOperate ? '✓ Đang có quyền vận hành cơ sở' : '⚠ Đã phân công nhưng tài khoản chưa có quyền vận hành'
                    : 'Đã thu hồi quyền'}
                </p>
              </div>
              <Button
                disabled={busy}
                size="sm"
                variant={person.isActive ? 'outline' : 'default'}
                className="text-xs cursor-pointer"
                onClick={() => run(() => person.isActive ? revokeVenueStaff(venueId, person.userId) : assignVenueStaff(venueId, person.userId))}
              >
                {person.isActive ? 'Thu hồi quyền' : 'Phân công lại'}
              </Button>
            </div>
          ))}
        </div>

        {staff.data && !visible.length && (
          <p className="text-xs text-muted-foreground text-center py-4 border border-dashed rounded-lg">
            Cơ sở này hiện chưa có nhân viên nào được phân công.
          </p>
        )}
      </CardContent>
    </Card>
  );
}

export function CourtOperations({ initialVenueId = '' }) {
  const staffOnly = hasRole(['STAFF']) && !hasRole(['OWNER', 'ADMIN']);
  const venues = useRemote(staffOnly ? getAssignedVenues : getOwnerVenues);
  const sports = useRemote(getSports);
  const [filters, setFilters] = useState({ venueId: initialVenueId, sportId: '', keyword: '', status: '' });
  const courts = useRemote(() => getOperationalCourts(Object.fromEntries(Object.entries(filters).filter(([, value]) => value !== ''))), [filters]);
  const change = (key, value) => setFilters(current => ({ ...current, [key]: value }));

  return (
    <section className="space-y-4">
      <div>
        <h2 className="text-xl font-bold tracking-tight text-foreground">Vận hành sân {staffOnly ? '(Cơ sở được giao)' : ''}</h2>
        <p className="text-xs text-muted-foreground">
          Theo dõi trạng thái thời gian thực của từng sân: Sân có thể đã được đặt hoặc đang có khách sử dụng.
        </p>
      </div>

      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4 p-4 rounded-xl bg-muted/40 border border-border text-xs">
        <Field label="Tìm sân" value={filters.keyword} onChange={value => change('keyword', value)} placeholder="Tên sân..." />
        <label className="space-y-1">
          <span className="font-semibold block">Cơ sở</span>
          <select className={selectClass} value={filters.venueId} onChange={event => change('venueId', event.target.value)}>
            <option value="">Tất cả trong phạm vi</option>
            {venues.data?.map(venue => (
              <option key={venue.id} value={venue.id}>{venue.name}</option>
            ))}
          </select>
        </label>
        <label className="space-y-1">
          <span className="font-semibold block">Môn thể thao</span>
          <select className={selectClass} value={filters.sportId} onChange={event => change('sportId', event.target.value)}>
            <option value="">Tất cả môn</option>
            {sports.data?.map(sport => (
              <option key={sport.id} value={sport.id}>{sport.name}</option>
            ))}
          </select>
        </label>
        <label className="space-y-1">
          <span className="font-semibold block">Trạng thái sân</span>
          <select className={selectClass} value={filters.status} onChange={event => change('status', event.target.value)}>
            <option value="">Tất cả</option>
            {['AVAILABLE', 'RESERVED', 'IN_USE', 'MAINTENANCE', 'UNAVAILABLE', 'INACTIVE', 'UNKNOWN'].map(status => (
              <option key={status} value={status}>{courtStatusLabels[status]}</option>
            ))}
          </select>
        </label>
      </div>

      <RemoteState resource={venues} />
      <RemoteState resource={sports} />
      <RemoteState resource={courts} />

      <div className="flex justify-between items-center">
        <Button variant="outline" size="sm" onClick={() => { venues.reload(); courts.reload(); }} className="text-xs cursor-pointer">
          <RefreshCw className="size-3.5 mr-1.5" /> Làm mới dữ liệu
        </Button>
      </div>

      <div className="grid gap-4 md:grid-cols-2">
        {courts.data?.map(court => (
          <CourtOperationCard key={court.id} court={court} reload={courts.reload} />
        ))}
      </div>

      {courts.data && !courts.data.length && (
        <p className="text-xs text-muted-foreground text-center py-8 border border-dashed rounded-xl">
          Không tìm thấy sân nào trong phạm vi được phân công.
        </p>
      )}
    </section>
  );
}

function CourtOperationCard({ court, reload }) {
  const [bookingCode, setBookingCode] = useState('');
  const [status, setStatus] = useState(court.configuredStatus);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');

  const run = async (action) => {
    setBusy(true);
    setError('');
    try {
      await action();
      reload();
    } catch (failure) {
      setError(apiError(failure));
    } finally {
      setBusy(false);
    }
  };

  const canOperate = hasPermission(['OPERATE_COURTS']);

  return (
    <Card className="border-border shadow-xs">
      <CardHeader className="pb-2">
        <div className="flex items-center justify-between">
          <CardTitle className="text-base">{court.name}</CardTitle>
          <span className="text-xs font-mono font-bold px-2 py-0.5 rounded bg-muted">
            {courtStatusLabels[court.status] ?? 'Chưa xác định'}
          </span>
        </div>
        <CardDescription className="text-xs">
          {court.venueName} · Trạng thái cài đặt: {courtStatusLabels[court.configuredStatus] ?? 'Chưa xác định'}
        </CardDescription>
      </CardHeader>
      <CardContent className="space-y-3">
        {court.isOverdue && (
          <p role="alert" className="text-xs text-destructive font-semibold">
            Đã quá giờ kết thúc dự kiến. Vui lòng xác minh khách đã rời sân trước khi kết thúc phiên.
          </p>
        )}

        {!canOperate ? (
          <p className="text-xs text-muted-foreground">Bạn cần quyền vận hành sân để xác nhận khách đến tại quầy.</p>
        ) : (
          <fieldset disabled={busy} className="space-y-3">
            {court.sessionId ? (
              <Button size="sm" variant="destructive" onClick={() => run(() => finishCourtUse(court.id, court.sessionId))} className="cursor-pointer">
                <LogOut className="size-4 mr-1.5" /> Kết thúc sử dụng sân
              </Button>
            ) : (
              <form onSubmit={event => { event.preventDefault(); run(() => checkInCourt(court.id, bookingCode)); }} className="space-y-2">
                <div className="flex gap-2 items-center">
                  <Input
                    placeholder="Nhập mã đặt sân (ví dụ SH...)"
                    required
                    maxLength={50}
                    value={bookingCode}
                    onChange={e => setBookingCode(e.target.value)}
                    className="text-xs font-mono h-8"
                  />
                  <Button
                    type="submit"
                    size="sm"
                    disabled={court.configuredStatus !== 'AVAILABLE' || court.status === 'UNKNOWN' || court.status === 'INACTIVE'}
                    className="bg-emerald-600 hover:bg-emerald-700 text-white font-bold cursor-pointer whitespace-nowrap h-8"
                  >
                    <LogIn className="size-3.5 mr-1" /> Xác nhận khách đến
                  </Button>
                </div>
                <div className="flex flex-wrap gap-2">
                  <p className="text-xs text-muted-foreground">Booking PRIVATE được xác nhận tự động khi thanh toán SUCCESS; không xác nhận đơn chưa thanh toán tại quầy.</p>
                  <Button
                    type="button"
                    size="xs"
                    variant="outline"
                    disabled={!bookingCode.trim()}
                    onClick={() => run(() => decideCourtReservation(court.id, bookingCode, 'REJECTED'))}
                  >
                    Từ chối lượt đặt sân đang chờ
                  </Button>
                </div>
              </form>
            )}

            {!court.sessionId && <div className="space-y-2">
              <Button size="sm" variant="outline" disabled={!bookingCode.trim()} onClick={() => run(() => completeCourtBooking(court.id, bookingCode.trim()))}>
                Hoàn tất booking đã checkout
              </Button>
              <p className="text-xs text-muted-foreground">Dùng mã booking ở trên. Chỉ hoàn tất sau giờ kết thúc cuối cùng và khi mọi slot đã checkout.</p>
            </div>}

            {!court.sessionId && court.configuredStatus !== 'INACTIVE' && (
              <div className="flex gap-2 items-center pt-2 border-t">
                <span className="text-xs text-muted-foreground whitespace-nowrap">Đổi trạng thái:</span>
                <select
                  aria-label="Trạng thái khai thác"
                  className={selectClass}
                  value={status}
                  onChange={event => setStatus(event.target.value)}
                >
                  {['AVAILABLE', 'UNAVAILABLE', 'MAINTENANCE'].map(value => (
                    <option key={value} value={value}>{courtStatusLabels[value]}</option>
                  ))}
                </select>
                <Button size="sm" variant="outline" onClick={() => run(() => setOperationalStatus(court.id, status))} className="h-8 text-xs cursor-pointer">
                  Lưu
                </Button>
              </div>
            )}
          </fieldset>
        )}

        {error && (
          <p role="alert" className="text-xs text-red-500 font-semibold">{error}</p>
        )}
      </CardContent>
    </Card>
  );
}
