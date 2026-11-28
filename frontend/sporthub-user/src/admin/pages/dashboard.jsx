import { VenueLocationsMap } from '@/components/shared/venue-map';
import { RemoteState, useRemote } from '@/components/shared/venue-api';
import { getOwnerVenues, getAssignedVenues, timeText } from '@/services/venueService';
import { hasRole } from '@/services/authz';
import { Link } from 'react-router-dom';
import { useState } from 'react';
import { ArrowLeft, ArrowRight, BarChart3, CalendarDays, ChevronDown, Flame, Filter, Goal, MoreHorizontal, Play, Trophy, Zap, MapPin, Clock, Users, MessageSquare } from 'lucide-react';
import { bookings, bookingsBySport, courts, findTeam, matches, teams, tournaments, sports } from '@/services/mock-data';
import { cn } from '@/services/utils';
import { AnalyticsView } from '@/admin/components/dashboard/analytics-view';

const upcomingBookings = [
    { time: '09:30', date: '12 Sep', venue: 'Sân Thống Nhất', court: 'Sân 5A', sport: 'Bóng đá', customer: 'Nguyễn Văn A', status: 'confirmed', players: 10 },
    { time: '10:30', date: '12 Sep', venue: 'CLB Cầu lông Phú Thọ', court: 'Sân CL 1', sport: 'Cầu lông', customer: 'Trần Thị B', status: 'confirmed', players: 4 },
    { time: '11:30', date: '12 Sep', venue: 'Pickleball Sala Garden', court: 'Sân PK 1', sport: 'Pickleball', customer: 'Lê Văn C', status: 'pending', players: 4 },
    { time: '14:00', date: '12 Sep', venue: 'Sân Thống Nhất', court: 'Sân 7A', sport: 'Bóng đá', customer: 'Phạm Đức D', status: 'confirmed', players: 14 },
    { time: '16:30', date: '12 Sep', venue: 'Tennis Lan Anh', court: 'Sân TN 2', sport: 'Tennis', customer: 'Hoàng Văn E', status: 'confirmed', players: 2 },
    { time: '18:00', date: '12 Sep', venue: 'Sân Thống Nhất', court: 'Sân 5B', sport: 'Bóng đá', customer: 'Đỗ Minh F', status: 'pending', players: 10 },
];

export default function DashboardPage() {
    const venueResource = useRemote(async () => {
        let data;
        if (hasRole(['ADMIN', 'OWNER'])) data = await getOwnerVenues();
        else data = await getAssignedVenues();
        if (!Array.isArray(data)) throw new Error('Dữ liệu cơ sở không hợp lệ.');
        return data.filter(venue => venue.isActive === true);
    });
    const venues = venueResource.data || [];
    const [tab, setTab] = useState('Tất cả');
    const [workspaceTab, setWorkspaceTab] = useState('bookings'); // 'bookings' | 'analytics' | 'messages' | 'tournaments' | 'venues'
    const [followed, setFollowed] = useState(false);
    const [liveMode, setLiveMode] = useState(false);

    const live = matches.find((match) => match.status === 'live');
    const liveHome = live ? findTeam(live.homeTeamId) : teams[0];
    const liveAway = live ? findTeam(live.awayTeamId) : teams[1];
    const featured = venues.filter((venue) => venue.isActive === true).slice(0, 3);
    const ongoingTournaments = tournaments.filter((t) => t.status === 'ongoing' || t.status === 'registration');

    // Lọc đặt sân theo tab
    const filteredBookings = upcomingBookings.filter((b) => {
        if (tab === 'Đã xác nhận') return b.status === 'confirmed';
        if (tab === 'Chờ duyệt') return b.status === 'pending';
        return true;
    });

    return (<main className="sports-page motion-page">
      <section className="league-hero motion-reveal motion-reveal-hero">
        <div className="hero-copy motion-reveal motion-delay-1">
          <div className="league-ball">
            <Trophy className="size-10 text-emerald-300 drop-shadow-sm" strokeWidth={1.8}/>
          </div>
          <div className="subpage-heading-accent">
            <p className="eyebrow">SPORTHUB ADMIN</p>
            <h1>Quản lý Sân &amp; Giải đấu</h1>
          </div>
          <button className={cn('follow-button', followed && 'follow-button-active')} onClick={() => setFollowed(!followed)}>
            {followed ? 'Đang theo dõi' : 'Theo dõi'}
          </button>
        </div>
        <div className="hero-match-grid motion-reveal motion-delay-2">
          <LiveMatchCard home={liveHome?.name ?? 'FC Sài Gòn Xanh'} away={liveAway?.name ?? 'Thủ Đức United'} homeScore={live?.homeScore ?? 2} awayScore={live?.awayScore ?? 0} live/>
          <LiveMatchCard home="Bình Thạnh Warriors" away="Gò Vấp Rangers" homeScore={0} awayScore={1} live/>
          <RemoteState resource={venueResource} />
          {featured.slice(0, 2).map(venue => <LiveMatchCard key={venue.id} home={venue.name}
            away={`${venue.totalCourts} sân`} image={venue.imageUrl} time="Đang hoạt động" />)}
          {!venueResource.loading && !venueResource.error && featured.length === 0 && <p role="status">Chưa có cơ sở đang hoạt động.</p>}
        </div>
      </section>

      <section className="sports-workspace motion-reveal motion-reveal-workspace">
        <div className="workspace-main">
          {/* Thanh công cụ chọn tính năng Workspace */}
          <div className="workspace-tabs">
            <button
              className={cn('workspace-tab cursor-pointer', workspaceTab === 'bookings' && 'workspace-tab-active')}
              onClick={() => setWorkspaceTab('bookings')}
            >
              <Zap className="size-4"/>Đặt sân
            </button>
            <button
              className={cn('workspace-tab workspace-tab-live cursor-pointer', liveMode && 'workspace-tab-live-active')}
              onClick={() => {
                setLiveMode((value) => !value);
                setWorkspaceTab('bookings');
              }}
              aria-pressed={liveMode}
            >
              <span className="live-button-icon"><Play className="size-4"/></span>
              <span>{liveMode ? 'Đang diễn ra' : 'Trực tiếp'}</span>
              <span className="live-button-dot" aria-hidden="true"/>
            </button>
            <button
              className={cn('workspace-tab cursor-pointer', workspaceTab === 'messages' && 'workspace-tab-active')}
              onClick={() => setWorkspaceTab('messages')}
            >
              <div className="relative">
                <MessageSquare className="size-4" />
                <span className="absolute -top-1 -right-2 flex size-3.5 items-center justify-center rounded-full bg-warning font-mono text-[8px] font-bold text-warning-foreground">
                  3
                </span>
              </div>
              Tin nhắn
            </button>
            <button
              className={cn('workspace-tab cursor-pointer', workspaceTab === 'analytics' && 'workspace-tab-active')}
              onClick={() => setWorkspaceTab('analytics')}
            >
              <BarChart3 className="size-4"/>Thống kê
            </button>
            <button
              className={cn('workspace-tab cursor-pointer', workspaceTab === 'tournaments' && 'workspace-tab-active')}
              onClick={() => setWorkspaceTab('tournaments')}
            >
              <Trophy className="size-4"/>Giải đấu
            </button>
            <button
              className={cn('workspace-tab cursor-pointer', workspaceTab === 'venues' && 'workspace-tab-active')}
              onClick={() => setWorkspaceTab('venues')}
            >
              <Goal className="size-4"/>Cơ sở
            </button>
          </div>

          {/* TAB 1: THỐNG KÊ (ANALYTICS) */}
          {workspaceTab === 'analytics' && (
            <div className="p-4 sm:p-6">
              <AnalyticsView />
            </div>
          )}

          {/* TAB 2: ĐẶT SÂN (BOOKINGS - MẶC ĐỊNH) */}
          {workspaceTab === 'bookings' && (
            <div className="games-panel">
              <div className="panel-heading">
                <div>
                  <h2>Lịch đặt <span>sân hôm nay</span></h2>
                  <div className="game-filter-tabs">
                    {['Tất cả', 'Đã xác nhận', 'Chờ duyệt'].map((item) => (
                      <button
                        key={item}
                        onClick={() => setTab(item)}
                        className={cn(tab === item && 'game-filter-active')}
                      >
                        {item}
                      </button>
                    ))}
                  </div>
                </div>
                <div className="heading-actions">
                  <button className="date-button cursor-pointer">
                    <CalendarDays className="size-4"/>12 SEP <ChevronDown className="size-3"/>
                  </button>
                  <button className="filter-button cursor-pointer">
                    <Filter className="size-4"/> LỌC
                  </button>
                </div>
              </div>
              <div className="league-row">
                <span className="country-mark">⚽</span>
                <span>Hôm nay</span>
                <span className="league-logo">📅</span>
                <strong>Lịch đặt sân</strong>
                <ChevronDown className="size-3"/>
                <span className="ml-auto">Sân</span>
                <span>Môn</span>
                <span>SL</span>
                <span>Trạng thái</span>
              </div>
              <div className="games-list">
                {filteredBookings.map((row) => (
                  <BookingRow key={row.time} row={row} pending={row.status === 'pending'}/>
                ))}
              </div>
            </div>
          )}

          {/* TAB 3: GIẢI ĐẤU (TOURNAMENTS) */}
          {workspaceTab === 'tournaments' && (
            <div className="p-4 sm:p-6 flex flex-col gap-4">
              <div className="flex items-center justify-between">
                <div>
                  <h2 className="text-lg font-bold">Giải đấu đang diễn ra &amp; Mở đăng ký</h2>
                  <p className="text-xs text-muted-foreground">Theo dõi tiến độ tổ chức và số đội đăng ký</p>
                </div>
                <Link to="/tournaments" className="text-xs font-semibold text-primary hover:underline">
                  Xem tất cả giải đấu →
                </Link>
              </div>
              <div className="grid gap-3 sm:grid-cols-2">
                {ongoingTournaments.map((t) => (
                  <div key={t.id} className="flex flex-col gap-2 rounded-xl border bg-card p-4">
                    <div className="flex items-start justify-between gap-2">
                      <h3 className="font-semibold text-sm leading-tight">{t.name}</h3>
                      <span className={cn('rounded px-2 py-0.5 text-[11px] font-bold', t.status === 'ongoing' ? 'bg-primary text-primary-foreground' : 'bg-accent text-accent-foreground')}>
                        {t.status === 'ongoing' ? 'Đang diễn ra' : 'Đăng ký'}
                      </span>
                    </div>
                    <div className="flex items-center justify-between text-xs text-muted-foreground mt-2">
                      <span>Đội tham gia: <b>{t.registeredTeams}/{t.maxTeams}</b></span>
                      <span>Thể thức: <b>{t.format}</b></span>
                    </div>
                  </div>
                ))}
              </div>
            </div>
          )}

          {/* TAB 4: CƠ SỞ (VENUES) */}
          {workspaceTab === 'venues' && (
            <div className="p-4 sm:p-6 flex flex-col gap-4">
              <div className="flex items-center justify-between">
                <div>
                  <h2 className="text-lg font-bold">Danh sách cơ sở thể thao</h2>
                  <p className="text-xs text-muted-foreground">Tình trạng hoạt động và số lượng sân</p>
                </div>
                <Link to="/admin/venues" className="text-xs font-semibold text-primary hover:underline">
                  Quản lý cơ sở →
                </Link>
              </div>
              <RemoteState resource={venueResource} />
              {venueResource.data && <VenueLocationsMap venues={venues} />}
              {!venueResource.loading && !venueResource.error && venues.length === 0 && <p role="status">Chưa có cơ sở đang hoạt động.</p>}
              <div className="grid gap-3 sm:grid-cols-2">
                {venues.map((v) => (
                  <div key={v.id} className="flex items-center gap-3 rounded-xl border bg-card p-3">
                    <img src={v.imageUrl} alt={v.name} className="size-14 rounded-lg object-cover"/>
                    <div className="flex flex-col gap-0.5">
                      <span className="font-semibold text-sm">{v.name}</span>
                      <span className="text-xs text-muted-foreground">{v.district}</span>
                      <span className="text-[11px] font-medium text-primary">{v.totalCourts} sân · Mở {timeText(v.openTime) || '—'} - {timeText(v.closeTime) || '—'}</span>
                    </div>
                  </div>
                ))}
              </div>
            </div>
          )}

          {/* TAB 5: TIN NHẮN (MESSAGES) */}
          {workspaceTab === 'messages' && (
            <div className="p-4 sm:p-6 flex flex-col gap-4">
              <div className="flex items-center justify-between">
                <div>
                  <h2 className="text-lg font-bold">Tin nhắn &amp; Phản hồi gần nhất</h2>
                  <p className="text-xs text-muted-foreground">Tin nhắn từ khách đặt sân và đối tác</p>
                </div>
                <Link to="/messages" className="text-xs font-semibold text-primary hover:underline">
                  Mở hộp thư →
                </Link>
              </div>
              <div className="flex flex-col divide-y rounded-xl border bg-card">
                <div className="p-3.5 flex items-start gap-3">
                  <div className="size-8 rounded-full bg-primary/10 flex items-center justify-center font-bold text-xs text-primary">NV</div>
                  <div className="flex flex-col gap-1">
                    <div className="flex items-center gap-2">
                      <span className="text-xs font-semibold">Nguyễn Văn A</span>
                      <span className="text-[10px] text-muted-foreground">10 phút trước</span>
                    </div>
                    <p className="text-xs text-muted-foreground">Anh ơi cho em hỏi sân 5A tối nay có cho thuê thêm bóng không ạ?</p>
                  </div>
                </div>
                <div className="p-3.5 flex items-start gap-3">
                  <div className="size-8 rounded-full bg-accent flex items-center justify-center font-bold text-xs text-accent-foreground">TT</div>
                  <div className="flex flex-col gap-1">
                    <div className="flex items-center gap-2">
                      <span className="text-xs font-semibold">Trần Thị B</span>
                      <span className="text-[10px] text-muted-foreground">1 giờ trước</span>
                    </div>
                    <p className="text-xs text-muted-foreground">Bên em đã chuyển khoản cọc lịch sân cầu lông sáng thứ 7 rồi nhé.</p>
                  </div>
                </div>
              </div>
            </div>
          )}

          <div className="gallery-strip">
            <span><Flame className="size-4 text-primary"/> CƠ SỞ NỔI BẬT</span>
            {featured.map((venue) => (
              <img key={venue.id} src={venue.imageUrl} alt={venue.name}/>
            ))}
            <ArrowRight className="ml-auto size-4"/>
          </div>
        </div>

        <aside className="standings-panel">
          <div className="standings-title">
            <div>
              <small>BẢNG XẾP HẠNG · GIẢI 2026</small>
              <h2>Đội <span>thi đấu</span></h2>
            </div>
            <div>
              <ArrowLeft className="size-4"/>
              <ArrowRight className="size-4"/>
            </div>
          </div>
          <div className="club-grid">
            {teams.slice(0, 9).map((team) => (
              <div key={team.id} className="club-item">
                <div className="club-avatar">{team.shortName.slice(0, 2)}</div>
                <span>{team.name}</span>
              </div>
            ))}
          </div>
          <Link to="/admin/teams" className="view-all">
            Xem bảng xếp hạng <ArrowRight className="size-4"/>
          </Link>
        </aside>
      </section>

      <section className="mini-stats motion-reveal motion-delay-3">
        <div><strong>{bookings.length + 40}</strong><span>lượt đặt hôm nay</span></div>
        <div><strong>{courts.filter((court) => court.status === 'available').length}</strong><span>sân trống</span></div>
        <div><strong>{bookingsBySport[0]?.value ?? 0}</strong><span>đặt bóng đá</span></div>
        <div><strong>{venues.length}</strong><span>cơ sở thể thao</span></div>
      </section>
    </main>);
}

function LiveMatchCard({ home, away, homeScore = 0, awayScore = 0, live = false, image, time = '38:13' }) {
    return (
      <article className="match-card">
        {image ? (
          <img src={image} alt="" className="match-image"/>
        ) : (
          <div className="match-scoreline">
            <span className={live ? 'score-live' : ''}>{time}</span>
            <span className="team-badges">◉ ◉</span>
          </div>
        )}
        <div className="match-meta">
          {live ? <span className="live-label">LIVE</span> : <span>CƠ SỞ</span>}
          <MoreHorizontal className="size-4"/>
        </div>
        <div className="match-teams">
          <span>{home}</span>
          <b>{homeScore}</b>
          <span>{away}</span>
          <b>{awayScore}</b>
        </div>
      </article>
    );
}

function BookingRow({ row, pending }) {
    return (
      <div className="game-row motion-reveal-row">
        <div className="game-time">
          <strong>{row.time}</strong>
          <small>{row.date}</small>
          {pending && <i>P</i>}
        </div>
        <div className="game-teams">
          <small>{row.venue}</small>
          <strong>{row.court}</strong>
          <span>{row.customer}</span>
        </div>
        <div className="game-score">
          <strong className={pending ? 'live-text' : ''}>{row.sport}</strong>
          <span>{row.players} người</span>
        </div>
        <span className={cn('odd-pill', row.status === 'confirmed' && 'odd-active')}>
          {row.status === 'confirmed' ? 'Xác nhận' : 'Chờ duyệt'}
        </span>
        <BarChart3 className="size-4 text-primary"/>
      </div>
    );
}
