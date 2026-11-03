import { PageHeader } from '@/components/shared';
import { useState } from 'react';
import { CourtConfiguration } from '@/admin/components/schedule/court-configuration';
import { RemoteState, selectClass, useRemote } from '@/components/shared/venue-api';
import { getOwnerCourts, getSports } from '@/services/venueService';
import { hasRole } from '@/services/authz';
import { TimeSlotManager } from '@/admin/components/schedule/time-slot-manager';
import { CourtOperations } from '@/admin/components/venue-operations';
export default function SchedulePage() {
    return hasRole(['STAFF']) && !hasRole(['ADMIN', 'OWNER']) ? <CourtOperations /> : <OwnerSchedulePage />;
}
function OwnerSchedulePage() {
    const courts = useRemote(() => getOwnerCourts());
    const sports = useRemote(getSports);
    const [courtId, setCourtId] = useState('');
    const [filters, setFilters] = useState({ keyword: '', venueId: '', sportId: '', status: '' });
    const change = (key, value) => { setFilters(current => ({ ...current, [key]: value })); setCourtId(''); };
    const venues = [...new Map((courts.data || []).map(court => [court.venueId, court.venueName])).entries()];
    const visible = courts.data?.filter(court => court.name.toLocaleLowerCase().includes(filters.keyword.toLocaleLowerCase())
        && (!filters.venueId || court.venueId === Number(filters.venueId)) && (!filters.sportId || court.sportId === Number(filters.sportId)) && (!filters.status || court.status === filters.status)) || [];
    return (<>
      <PageHeader title="Lịch sân & Bảng giá" description="Cấu hình lịch theo tuần và giá hiệu lực cho từng sân"/>
      <div className="space-y-6">
        <RemoteState resource={courts} />
        <RemoteState resource={sports} />
        <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
          <label>Tìm sân<input className={selectClass} value={filters.keyword} onChange={event => change('keyword', event.target.value)} /></label>
          <label>Cơ sở<select className={selectClass} value={filters.venueId} onChange={event => change('venueId', event.target.value)}><option value="">Tất cả</option>{venues.map(([id, name]) => <option key={id} value={id}>{name}</option>)}</select></label>
          <label>Môn<select className={selectClass} value={filters.sportId} onChange={event => change('sportId', event.target.value)}><option value="">Tất cả</option>{sports.data?.map(sport => <option key={sport.id} value={sport.id}>{sport.name}</option>)}</select></label>
          <label>Trạng thái<select className={selectClass} value={filters.status} onChange={event => change('status', event.target.value)}><option value="">Tất cả</option>{['AVAILABLE', 'MAINTENANCE', 'UNAVAILABLE', 'INACTIVE'].map(status => <option key={status}>{status}</option>)}</select></label>
        </div>
        <label className="grid gap-2 text-sm">Chọn sân<select className={selectClass} value={courtId} onChange={event => setCourtId(event.target.value)}>
          <option value="">Chọn sân để cấu hình</option>{visible.map(court => <option key={court.id} value={court.id}>{court.venueName} — {court.name}</option>)}
        </select></label>
        {courtId && <CourtConfiguration key={courtId} courtId={Number(courtId)} />}
        {hasRole(['ADMIN']) && <TimeSlotManager />}
        <CourtOperations />
      </div>
    </>);
}
