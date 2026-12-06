import { useState } from 'react';
import { Link } from 'react-router-dom';
import { ArrowRight, BarChart3, CalendarDays, Goal, MessageSquare, Play, Trophy } from 'lucide-react';
import { VenueLocationsMap } from '@/components/shared/venue-map';
import { RemoteState, useRemote } from '@/components/shared/venue-api';
import { getOwnerVenues, getAssignedVenues, timeText } from '@/services/venueService';
import { hasPermission, hasRole } from '@/services/authz';
import { listAdminBookings } from '@/services/adminBookingsService';
import { tournamentService } from '@/services/tournamentService';
import { tournamentStates } from '@/services/tournament-workflow';
import { venueDate } from '@/services/court-contract.mjs';
import teamService from '@/services/teamService';
import staffChatService from '@/services/support-chat/staffChatService';
import { AnalyticsView } from '@/admin/components/dashboard/analytics-view';
import { cn } from '@/services/utils';

const bookingStates = { CONFIRMED: 'Đã xác nhận', PENDING: 'Chờ thanh toán', COMPLETED: 'Hoàn tất',
  CANCELLED: 'Đã hủy', EXPIRED: 'Hết hạn', REJECTED: 'Từ chối', UNVERIFIED: 'Chưa xác minh thanh toán' };

export default function DashboardPage() {
  const venueResource = useRemote(async () => {
    const data = hasRole(['ADMIN', 'OWNER']) ? await getOwnerVenues() : await getAssignedVenues();
    if (!Array.isArray(data)) throw new Error('Dữ liệu cơ sở không hợp lệ.');
    return data.filter(venue => venue.isActive === true);
  });
  const [filter, setFilter] = useState('all');
  const [workspaceTab, setWorkspaceTab] = useState('bookings');
  const canViewBookings = hasPermission(['MANAGE_BOOKINGS', 'VIEW_OWNER_BOOKINGS']);
  const canViewSupport = hasRole(['ADMIN']) || hasPermission(['VIEW_SUPPORT', 'MANAGE_SUPPORT'])
    || (hasRole(['STAFF']) && hasPermission(['VIEW_GENERAL_SUPPORT', 'MANAGE_GENERAL_SUPPORT']));
  const canViewTeams = hasPermission('VIEW_TEAMS');
  const today = venueDate();
  const bookings = useRemote(async () => {
    if (!canViewBookings) return null;
    const result = await listAdminBookings({ from: today, to: today });
    if (!Array.isArray(result?.items)) throw new Error('Dữ liệu lịch đặt không hợp lệ.');
    return result.items;
  }, [canViewBookings, today]);
  const venues = venueResource.data || [];
  const featured = venues.slice(0, 3);
  const venueCards = venues => venues.map(venue => (
    <article key={venue.id} className="min-w-0 rounded-xl border bg-card p-3">
      {venue.imageUrl && <img src={venue.imageUrl} alt={venue.name} className="mb-2 h-20 w-full rounded-lg object-cover" />}
      <h3 className="break-words text-sm font-semibold">{venue.name}</h3>
      <p className="text-xs text-muted-foreground">{venue.totalCourts ?? '—'} sân{venue.district ? ' · ' + venue.district : ''}</p>
      {venue.openTime && venue.closeTime && <p className="mt-1 text-xs text-muted-foreground">{timeText(venue.openTime)} – {timeText(venue.closeTime)}</p>}
    </article>
  ));
  const displayedBookings = (bookings.data ?? []).filter(booking => workspaceTab === 'live'
    ? booking.usage === 'PLAYING' : filter === 'all' || booking.status === filter);
  const tabs = [
    ['bookings', 'Đặt sân', CalendarDays], ['live', 'Đang sử dụng', Play],
    ...(canViewSupport ? [['messages', 'Tin nhắn', MessageSquare]] : []),
    ...(canViewBookings ? [['analytics', 'Thống kê', BarChart3]] : []),
    ['tournaments', 'Giải đấu', Trophy], ['venues', 'Cơ sở', Goal],
  ];

  return <main className="sports-page motion-page">
    <section className="league-hero">
      <div className="hero-copy">
        <div className="league-ball"><Trophy className="size-10" aria-hidden="true" /></div>
        <h1>Quản lý sân &amp; giải đấu</h1>
      </div>
      <div className="min-w-0 space-y-3">
        <h2 className="text-sm font-semibold text-white">Cơ sở đang hoạt động</h2>
        <div className="rounded-xl bg-card px-3 empty:hidden"><RemoteState resource={venueResource} /></div>
        {venueResource.data && !featured.length && <p role="status" className="text-sm text-white">Chưa có cơ sở đang hoạt động.</p>}
        <div className="grid gap-3 sm:grid-cols-3">{venueCards(featured)}</div>
      </div>
    </section>

    <section className={cn('sports-workspace', !canViewTeams && '!grid-cols-1')}>
      <div className="workspace-main">
        <nav className="workspace-tabs" aria-label="Tổng quan quản trị">
          {tabs.map(([key, label, Icon]) => <button type="button" key={key} aria-pressed={workspaceTab === key}
            className={cn('workspace-tab shrink-0 cursor-pointer', workspaceTab === key && 'workspace-tab-active')}
            onClick={() => setWorkspaceTab(key)}><Icon className="size-4" aria-hidden="true" />{label}</button>)}
        </nav>

        {(workspaceTab === 'bookings' || workspaceTab === 'live') && <div className="space-y-4 p-4 sm:p-6">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <h2 className="text-lg font-bold">{workspaceTab === 'live' ? 'Sân đang sử dụng' : 'Lịch đặt sân hôm nay'}</h2>
            {canViewBookings && <Link to="/admin/bookings" className="text-sm font-semibold text-primary hover:underline">Quản lý đặt sân</Link>}
          </div>
          {!canViewBookings ? <p className="text-sm text-muted-foreground">Bạn không có quyền xem lịch đặt sân.</p> : <>
            {workspaceTab === 'bookings' && <label className="flex flex-wrap items-center gap-2 text-sm">Trạng thái
              <select value={filter} className="rounded-lg border border-input p-2" onChange={event => setFilter(event.target.value)}>
                <option value="all">Tất cả</option>
                {Object.entries(bookingStates).map(([key, label]) => <option key={key} value={key}>{label}</option>)}
              </select>
            </label>}
            <RemoteState resource={bookings} />
            {bookings.data && !displayedBookings.length && <p role="status" className="text-sm text-muted-foreground">
              {workspaceTab === 'live' ? 'Hiện chưa có sân đang sử dụng.' : 'Không có lượt đặt phù hợp hôm nay.'}
            </p>}
            <ul className="divide-y">{displayedBookings.map(booking => {
              const slot = booking.slots?.[0];
              return <li key={booking.id} className="grid gap-1 py-3 text-sm sm:grid-cols-[4.5rem_1fr_auto]">
                <time>{slot?.startsAt?.slice(11, 16) || '—'}</time>
                <div className="min-w-0 break-words"><strong>{slot?.courtName || booking.bookingCode || '#' + booking.id}</strong>
                  <p className="text-xs text-muted-foreground">{[slot?.venueName, booking.customer?.name].filter(Boolean).join(' · ')}</p>
                </div>
                <span className="text-xs font-semibold text-muted-foreground">{bookingStates[booking.status] ?? booking.status}</span>
              </li>;
            })}</ul>
          </>}
        </div>}
        {workspaceTab === 'analytics' && canViewBookings && <div className="p-4 sm:p-6"><AnalyticsView /></div>}
        {workspaceTab === 'tournaments' && <DashboardTournaments />}
        {workspaceTab === 'messages' && canViewSupport && <DashboardMessages />}
        {workspaceTab === 'venues' && <div className="space-y-4 p-4 sm:p-6">
          <div className="flex flex-wrap items-center justify-between gap-2"><h2 className="text-lg font-bold">Danh sách cơ sở thể thao</h2>
            <Link to="/admin/venues" className="text-sm font-semibold text-primary hover:underline">Quản lý cơ sở</Link>
          </div>
          <RemoteState resource={venueResource} />
          {venueResource.data && <VenueLocationsMap venues={venues} />}
          <div className="grid gap-3 sm:grid-cols-2">{venueCards(venues)}</div>
        </div>}
      </div>
      {canViewTeams && <DashboardTeams />}
    </section>
  </main>;
}

function DashboardTournaments() {
  const resource = useRemote(async () => {
    const data = await tournamentService.list();
    if (!Array.isArray(data)) throw new Error('Dữ liệu giải đấu không hợp lệ.');
    return data.filter(item => ['REGISTRATION_OPEN', 'ONGOING'].includes(item.status));
  });
  return <section className="space-y-4 p-4 sm:p-6">
    <h2 className="text-lg font-bold">Giải đấu đang thi đấu hoặc mở đăng ký</h2>
    <RemoteState resource={resource} />
    {resource.data && !resource.data.length && <p role="status">Chưa có giải đấu phù hợp.</p>}
    <ul className="grid gap-3 sm:grid-cols-2">{resource.data?.map(item => (
      <li key={item.id} className="space-y-1 rounded-xl border p-3 text-sm">
        <Link to={'/admin/matches?tournamentId=' + item.id} className="font-semibold text-primary hover:underline">{item.name}</Link>
        <p>{tournamentStates[item.status]}</p>
        <p className="text-xs text-muted-foreground">{item.registeredTeamsCount} / {item.maxTeams} đội đăng ký</p>
      </li>
    ))}</ul>
  </section>;
}

function DashboardMessages() {
  const resource = useRemote(async () => (await staffChatService.getConversations({ page: 0, size: 5 })).content);
  return <section className="space-y-4 p-4 sm:p-6">
    <div className="flex flex-wrap items-center justify-between gap-2"><h2 className="text-lg font-bold">Hội thoại hỗ trợ</h2>
      <Link to="/admin/messages" className="text-sm font-semibold text-primary hover:underline">Mở hộp thư</Link>
    </div>
    <RemoteState resource={resource} />
    {resource.data && !resource.data.length && <p role="status">Chưa có hội thoại trong phạm vi quản lý.</p>}
    <ul className="divide-y">{resource.data?.map(item => (
      <li key={item.id} className="py-3 text-sm"><strong>{item.customer.fullName || item.customer.username}</strong>
        <p className="break-words text-muted-foreground">#{item.id}{item.subject ? ' · ' + item.subject : ''}</p>
      </li>
    ))}</ul>
  </section>;
}

function DashboardTeams() {
  const resource = useRemote(async () => {
    const { data } = await teamService.list({ page: 1, size: 9 });
    if (!Array.isArray(data?.items)) throw new Error('Dữ liệu đội thể thao không hợp lệ.');
    return data.items;
  });
  return <aside className="standings-panel">
    <h2 className="text-lg font-bold">Đội thể thao</h2>
    <RemoteState resource={resource} />
    {resource.data && !resource.data.length && <p role="status">Chưa có đội thể thao.</p>}
    <ul className="club-grid">{resource.data?.map(team => <li key={team.id} className="club-item">
      {team.logoUrl ? <img src={team.logoUrl} alt="" className="size-10 rounded-full object-cover" />
        : <span className="club-avatar" aria-hidden="true">{team.name.slice(0, 2)}</span>}
      <span>{team.name}</span>
    </li>)}</ul>
    <Link to="/admin/teams" className="view-all">Xem danh sách đội <ArrowRight className="size-4" aria-hidden="true" /></Link>
  </aside>;
}
