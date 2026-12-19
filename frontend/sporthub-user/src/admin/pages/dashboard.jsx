import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import {
  ArrowRight,
  BarChart3,
  CalendarDays,
  CheckCircle2,
  Clock,
  CreditCard,
  Flame,
  Goal,
  MapPin,
  MessageSquare,
  Play,
  Trophy,
  XCircle,
} from 'lucide-react';
import { VenueLocationsMap } from '@/components/shared/venue-map';
import { RemoteState, useRemote } from '@/components/shared/venue-api';
import UserAvatar from '@/components/ui/user-avatar';
import { getOwnerVenues, getAssignedVenues, timeText } from '@/services/venueService';
import { hasPermission, hasRole } from '@/services/authz';
import { listAdminBookings } from '@/services/adminBookingsService';
import { getDashboardCompetition } from '@/services/dashboardService';
import { tournamentStates } from '@/services/tournament-workflow';
import { venueDate } from '@/services/court-contract.mjs';
import staffChatService from '@/services/support-chat/staffChatService';
import { subscribeSupportRealtime } from '@/services/support-chat/support-realtime';
import { AnalyticsView } from '@/admin/components/dashboard/analytics-view';
import { cn } from '@/services/utils';

const statusDetails = {
  PENDING: ["Chờ thanh toán", Clock, "pending"],
  CONFIRMED: ["Đã xác nhận", CheckCircle2, "confirmed"],
  PAID: ["Đã thanh toán", CreditCard, "paid"],
  COMPLETED: ["Hoàn tất", CheckCircle2, "completed"],
  CANCELLED: ["Đã hủy", XCircle, "cancelled"],
  EXPIRED: ["Hết hiệu lực", Clock, "expired"],
  REJECTED: ["Từ chối", XCircle, "cancelled"],
  UNVERIFIED: ["Chưa xác minh thanh toán", Clock, "pending"],
};
const confirmedStates = new Set(["CONFIRMED", "PAID", "COMPLETED"]);
const filters = [
  ["all", "Tất cả"],
  ["confirmed", "Đã xác nhận"],
  ["pending", "Chờ thanh toán"],
];
const localTime = new Intl.DateTimeFormat("vi-VN", {
  timeZone: "Asia/Ho_Chi_Minh",
  hour: "2-digit",
  minute: "2-digit",
});
const localDateTime = new Intl.DateTimeFormat("vi-VN", {
  timeZone: "Asia/Ho_Chi_Minh",
  dateStyle: "short",
  timeStyle: "short",
});
const displayDate = (value) => (value ? value.slice(0, 10).split("-").reverse().join("/") : "—");
function timestamp(value, offset) {
  if (!value) return null;
  const date = new Date(/(?:Z|[+-]\d\d:\d\d)$/i.test(value) ? value : value + offset);
  return Number.isNaN(date.getTime()) ? null : date;
}
const matchTime = (match) => {
  const date = timestamp(match.actualStartAt, "Z") ?? timestamp(match.scheduledStartAt, "+07:00");
  return date ? localTime.format(date) : "—";
};
const venueLink = (venue) => "/admin/venues/" + venue.id;
const matchLink = (match) => "/admin/matches?tournamentId=" + match.tournamentId;
const venueAddress = (venue) =>
  [venue.address, venue.ward, venue.district, venue.city].filter(Boolean).join(", ");
const venueHours = (venue) =>
  venue.openTime && venue.closeTime ? `${timeText(venue.openTime)} – ${timeText(venue.closeTime)}` : null;

function requireList(value, message) {
  if (!Array.isArray(value)) throw new Error(message);
  return value;
}

function VenueImage({ venue, className, compact = false }) {
  const [failed, setFailed] = useState(null);
  return venue.imageUrl && venue.imageUrl !== failed ? (
    <img
      className={cn("h-full w-full object-cover", className)}
      src={venue.imageUrl}
      alt={venue.name}
      loading="lazy"
      onError={() => setFailed(venue.imageUrl)}
    />
  ) : (
    <span
      className={cn(
        "grid h-full w-full place-content-center bg-accent px-2 text-center text-xs font-medium text-[var(--primary-text)]",
        className
      )}
    >
      {compact ? venue.name : <Goal className="size-8" aria-hidden="true" />}
    </span>
  );
}

function HeroVenueCard({ venue }) {
  const hours = venueHours(venue);
  return (
    <Link to={venueLink(venue)} className="overview-hero-card group">
      <div className="relative h-29 overflow-hidden rounded-lg sm:h-31">
        <VenueImage venue={venue} />
        <span className="absolute top-2 left-2 rounded-full bg-card px-2.5 py-1 text-xs font-semibold text-success">
          Hoạt động
        </span>
      </div>
      <div className="space-y-2 p-1">
        <h2 className="break-words text-base font-semibold">{venue.name}</h2>
        <p className="flex items-start gap-1.5 text-xs text-muted-foreground">
          <MapPin className="mt-0.5 size-3.5 shrink-0" aria-hidden="true" />
          <span className="min-w-0 break-words">{venueAddress(venue) || "Chưa cập nhật địa chỉ"}</span>
        </p>
        <div className="flex flex-wrap items-center justify-between gap-2 text-xs">
          {hours && (
            <span className="flex items-center gap-1 text-muted-foreground">
              <Clock className="size-3" aria-hidden="true" />
              {hours}
            </span>
          )}
          <span className="ml-auto font-semibold text-[var(--primary-text)] group-hover:underline">
            Xem chi tiết
          </span>
        </div>
      </div>
    </Link>
  );
}

function LiveMatchCard({ match }) {
  const teams = [
    [match.team1Name, match.team1LogoUrl, match.team1Score],
    [match.team2Name, match.team2LogoUrl, match.team2Score],
  ];
  return (
    <Link to={matchLink(match)} className="overview-hero-card justify-center gap-3 p-3">
      <div className="flex flex-wrap items-center gap-2 text-xs">
        <strong className="overview-live-badge">LIVE</strong>
        <time className="font-mono">{matchTime(match)}</time>
        <span className="break-words text-muted-foreground">{match.tournamentName}</span>
      </div>
      {teams.map(([name, logo, score], index) => (
        <div key={index} className="flex min-w-0 items-center gap-2 text-sm">
          <UserAvatar
            src={logo}
            name={name || "Đội"}
            className="size-8 shrink-0 rounded-full object-contain text-xs"
          />
          <span className="min-w-0 flex-1 break-words font-medium">{name || "Chờ xác định đội"}</span>
          <strong className="font-mono">{score ?? "—"}</strong>
        </div>
      ))}
    </Link>
  );
}

function BookingRow({ booking }) {
  const slots = booking.slots ?? [];
  const first = slots[0];
  const names = (key) => [...new Set(slots.map((slot) => slot[key]).filter(Boolean))].join(", ");
  const times = [
    ...new Set(
      slots
        .filter((slot) => slot.startsAt && slot.endsAt)
        .map((slot) => {
          const start = timestamp(slot.startsAt, "+07:00");
          const end = timestamp(slot.endsAt, "+07:00");
          return start && end ? localTime.format(start) + "–" + localTime.format(end) : null;
        })
        .filter(Boolean)
    ),
  ].join(", ");
  const [label, Icon, tone] = statusDetails[booking.status] ?? [
    booking.status ?? "Chưa xác định",
    Clock,
    "expired",
  ];
  const params = new URLSearchParams({ bookingId: String(booking.id) });
  if (booking.date) params.set("date", booking.date);
  if (first?.venueId) params.set("venueId", String(first.venueId));
  return (
    <li>
      <Link to={"/admin/bookings?" + params} className="overview-booking-row">
        <div className="overview-booking-time">
          <strong>{times || "—"}</strong>
        </div>
        <div className="overview-booking-court">
          <p className="text-xs text-muted-foreground">{names("venueName")}</p>
          <strong>{names("courtName") || "Chưa xác định sân"}</strong>
          <p className="text-xs text-muted-foreground">
            {[booking.customer?.name, booking.bookingCode].filter(Boolean).join(" · ")}
          </p>
        </div>
        <div className="overview-booking-sport">
          <strong>{names("sportName") || "—"}</strong>
          <p className="text-xs text-muted-foreground">{slots.length} khung giờ</p>
        </div>
        <span className={cn("overview-status", "overview-status-" + tone)}>
          <Icon className="size-3.5 shrink-0" aria-hidden="true" />
          {label}
        </span>
      </Link>
    </li>
  );
}

export default function DashboardPage() {
  const [filter, setFilter] = useState("all");
  const [selectedTab, setSelectedTab] = useState("bookings");
  const [supportRevision, setSupportRevision] = useState(0);
  const canBook = hasPermission(["MANAGE_BOOKINGS", "VIEW_OWNER_BOOKINGS"]);
  const canMatches = hasPermission(["VIEW_MATCHES", "MANAGE_MATCHES"]);
  const canSupport =
    hasRole(["ADMIN"]) ||
    hasPermission(["VIEW_SUPPORT", "MANAGE_SUPPORT"]) ||
    (hasRole(["STAFF"]) && hasPermission(["VIEW_GENERAL_SUPPORT", "MANAGE_GENERAL_SUPPORT"]));
  const supportSession = canSupport ? globalThis.localStorage?.getItem("accessToken") : null;
  useEffect(
    () => subscribeSupportRealtime(supportSession, () => setSupportRevision((value) => value + 1)),
    [supportSession]
  );
  const canTournament = hasPermission(["VIEW_TOURNAMENTS"]);
  const canVenues = hasPermission(["VIEW_VENUES"]);
  const canCourts = hasPermission(["VIEW_COURTS"]);
  const canTeams = hasPermission(["VIEW_TEAMS"]);
  const canCompetition = canMatches || canTournament || canTeams;
  const today = venueDate();
  const venueResource = useRemote(
    async () =>
      canVenues
        ? requireList(
            hasRole(["ADMIN", "OWNER"]) ? await getOwnerVenues() : await getAssignedVenues(),
            "Dữ liệu cơ sở không hợp lệ."
          )
        : null,
    [canVenues]
  );
  const bookings = useRemote(
    async () =>
      canBook
        ? requireList(
            (await listAdminBookings({ from: today, to: today }))?.items,
            "Dữ liệu lịch đặt không hợp lệ."
          )
        : null,
    [canBook, today]
  );
  const competition = useRemote(async () => {
    if (!canCompetition) return null;
    const data = await getDashboardCompetition();
    for (const key of ["matches", "tournaments", "teams"])
      requireList(data?.[key], "Dữ liệu giải đấu không hợp lệ.");
    return data;
  }, [canCompetition, today]);
  const openSupport = useRemote(
    async () =>
      canSupport
        ? (await staffChatService.getConversations({ page: 0, size: 1, status: "OPEN" })).totalElements
        : null,
    [canSupport, supportSession, supportRevision]
  );
  const activeVenues = (venueResource.data ?? []).filter((venue) => venue.isActive === true);
  const featured = activeVenues.slice(0, 3);
  const matches = competition.data?.matches ?? [];
  const tabs = [
    ["bookings", "Đặt sân", CalendarDays, canBook],
    ["live", "Trực tiếp", Play, canMatches],
    ["messages", "Tin nhắn", MessageSquare, canSupport],
    ["analytics", "Thống kê", BarChart3, canBook],
    ["tournaments", "Giải đấu", Trophy, canTournament],
    ["venues", "Cơ sở", Goal, canVenues],
  ].filter((tab) => tab[3]);
  const tab = tabs.some((item) => item[0] === selectedTab) ? selectedTab : tabs[0]?.[0];
  const displayedBookings = (bookings.data ?? []).filter(
    (booking) =>
      filter === "all" ||
      (filter === "confirmed" ? confirmedStates.has(booking.status) : booking.status === "PENDING")
  );
  const courtCount = venueResource.data?.every((venue) => Number.isFinite(venue.totalCourts))
    ? venueResource.data.reduce((total, venue) => total + venue.totalCourts, 0)
    : null;
  const metrics = [
    ["lượt đặt hôm nay", bookings.data?.length, canBook],
    ["cơ sở hoạt động", venueResource.data ? activeVenues.length : null, canVenues],
    ["sân trong phạm vi quản lý", courtCount, canVenues && canCourts],
    ["cơ sở thể thao", venueResource.data?.length, canVenues],
  ].filter((metric) => metric[2]);

  return (
    <main className="sports-page dashboard-overview">
      <section className="overview-hero">
        <div className="flex items-center gap-4 lg:flex-col lg:items-start">
          <div className="grid size-15 shrink-0 place-items-center rounded-2xl border bg-card text-[var(--primary-text)]">
            <Trophy className="size-8" aria-hidden="true" />
          </div>
          <div>
            <p className="text-xs font-bold tracking-wide text-[var(--primary-text)]">SPORTHUB ADMIN</p>
            <h1 className="mt-1 text-xl font-bold tracking-tight lg:text-2xl">Quản lý Sân &amp; Giải đấu</h1>
          </div>
        </div>
        {(canMatches || canVenues) && (
          <div className="overview-hero-grid">
            {canMatches &&
              (competition.loading || competition.error ? (
                <div className="overview-hero-card">
                  <RemoteState resource={competition} />
                </div>
              ) : matches.length ? (
                matches.slice(0, 2).map((match) => <LiveMatchCard key={match.id} match={match} />)
              ) : (
                <div className="overview-hero-card justify-center p-4">
                  <p className="text-sm text-muted-foreground">Hiện chưa có trận đang thi đấu.</p>
                </div>
              ))}
            {canVenues &&
              (venueResource.loading || venueResource.error ? (
                <div className="overview-hero-card">
                  <RemoteState resource={venueResource} />
                </div>
              ) : activeVenues.length ? (
                activeVenues.slice(0, 2).map((venue) => <HeroVenueCard key={venue.id} venue={venue} />)
              ) : (
                <div className="overview-hero-card justify-center p-4">
                  <p role="status" className="text-sm text-muted-foreground">
                    Chưa có cơ sở đang hoạt động.
                  </p>
                </div>
              ))}
          </div>
        )}
      </section>

      {(tab || canTeams) && (
        <section className={cn("overview-workspace", canTeams && "overview-workspace-with-teams")}>
          <div className="min-w-0">
            {tabs.length > 0 && (
              <nav className="overview-tabs" aria-label="Tổng quan quản trị">
                {tabs.map(([key, label, Icon]) => (
                  <button
                    key={key}
                    type="button"
                    aria-pressed={tab === key}
                    onClick={() => setSelectedTab(key)}
                  >
                    <span
                      className={cn(
                        "relative grid place-items-center",
                        key === "live" && "overview-live-icon"
                      )}
                    >
                      <Icon className="size-4" aria-hidden="true" />
                      {key === "messages" && openSupport.data > 0 && (
                        <span
                          className="overview-unread"
                          aria-label={`${openSupport.data} hội thoại đang mở`}
                        >
                          {openSupport.data > 99 ? "99+" : openSupport.data}
                        </span>
                      )}
                    </span>
                    {label}
                  </button>
                ))}
              </nav>
            )}

            {tab === "bookings" && (
              <section className="overview-content">
                <div className="flex flex-wrap items-start justify-between gap-3">
                  <div>
                    <h2 className="text-xl font-bold">Lịch đặt sân hôm nay</h2>
                    <time dateTime={today} className="text-sm text-muted-foreground">
                      {displayDate(today)}
                    </time>
                  </div>
                  <Link className="overview-link" to="/admin/bookings">
                    Quản lý đặt sân <ArrowRight className="size-4" aria-hidden="true" />
                  </Link>
                </div>
                <div className="flex flex-wrap gap-2" role="group" aria-label="Lọc lịch đặt sân">
                  {filters.map(([key, label]) => (
                    <button
                      className="overview-filter"
                      key={key}
                      type="button"
                      aria-pressed={key === filter}
                      onClick={() => setFilter(key)}
                    >
                      {label}
                    </button>
                  ))}
                </div>
                <RemoteState resource={bookings} />
                {bookings.data &&
                  (displayedBookings.length ? (
                    <>
                      <div className="overview-booking-head" aria-hidden="true">
                        <span>Giờ chơi</span>
                        <span>Sân và khách đặt</span>
                        <span>Môn và số khung giờ</span>
                        <span>Trạng thái</span>
                      </div>
                      <ul className="grid gap-2">
                        {displayedBookings.map((booking) => (
                          <BookingRow key={booking.id} booking={booking} />
                        ))}
                      </ul>
                    </>
                  ) : (
                    <p role="status" className="text-sm text-muted-foreground">
                      Không có lượt đặt phù hợp hôm nay.
                    </p>
                  ))}
              </section>
            )}
            {tab === "live" && (
              <section className="overview-content">
                <h2 className="text-xl font-bold">Trận đang thi đấu</h2>
                <RemoteState resource={competition} />
                {competition.data && !matches.length && (
                  <p role="status" className="text-sm text-muted-foreground">
                    Hiện chưa có trận đang thi đấu.
                  </p>
                )}
                <ul className="grid gap-2">
                  {matches.map((match) => (
                    <li key={match.id}>
                      <Link to={matchLink(match)} className="overview-list-link">
                        <div className="min-w-0 space-y-1 break-words">
                          <p className="text-xs text-muted-foreground">{match.tournamentName}</p>
                          <strong>
                            {match.team1Name || "Chờ xác định đội"} – {match.team2Name || "Chờ xác định đội"}
                          </strong>
                          <p className="text-xs text-muted-foreground">
                            {matchTime(match)} · {match.courtName || "Chưa xếp sân"}
                          </p>
                        </div>
                        <span className="overview-live-badge shrink-0">Đang thi đấu</span>
                      </Link>
                    </li>
                  ))}
                </ul>
              </section>
            )}
            {tab === "messages" && <DashboardMessages revision={supportRevision} />}
            {tab === "analytics" && (
              <div className="overview-content">
                <AnalyticsView />
              </div>
            )}
            {tab === "tournaments" && (
              <section className="overview-content">
                <div className="flex flex-wrap justify-between gap-3">
                  <h2 className="text-xl font-bold">Giải đấu đang và sắp diễn ra</h2>
                  <Link className="overview-link" to="/admin/tournaments">
                    Quản lý giải đấu <ArrowRight className="size-4" aria-hidden="true" />
                  </Link>
                </div>
                <RemoteState resource={competition} />
                {competition.data && !competition.data.tournaments.length && (
                  <p role="status" className="text-sm text-muted-foreground">
                    Chưa có giải đấu phù hợp.
                  </p>
                )}
                <ul className="grid gap-2">
                  {competition.data?.tournaments.map((item) => (
                    <li key={item.id}>
                      <Link className="overview-list-link" to={"/admin/tournaments/" + item.id}>
                        <div className="min-w-0 break-words">
                          <strong>{item.name}</strong>
                          <p className="text-xs text-muted-foreground">
                            {displayDate(item.startDate)} – {displayDate(item.endDate)}
                          </p>
                        </div>
                        <div className="text-xs text-muted-foreground">
                          <p>{tournamentStates[item.status] ?? item.status}</p>
                          <p>
                            {item.approvedTeams}/{item.maxTeams || "—"} đội đã duyệt
                          </p>
                        </div>
                      </Link>
                    </li>
                  ))}
                </ul>
              </section>
            )}
            {tab === "venues" && (
              <section className="overview-content">
                <div className="flex flex-wrap justify-between gap-3">
                  <h2 className="text-xl font-bold">Danh sách cơ sở thể thao</h2>
                  <Link className="overview-link" to="/admin/venues">
                    Quản lý cơ sở <ArrowRight className="size-4" aria-hidden="true" />
                  </Link>
                </div>
                <RemoteState resource={venueResource} />
                {venueResource.data && !!activeVenues.length && (
                  <VenueLocationsMap
                    venues={activeVenues}
                    renderAction={(venue) => <Link to={venueLink(venue)}>Xem chi tiết</Link>}
                  />
                )}
                {venueResource.data && !activeVenues.length && (
                  <p role="status" className="text-sm text-muted-foreground">
                    Chưa có cơ sở đang hoạt động.
                  </p>
                )}
                <ul className="grid gap-3 sm:grid-cols-2">
                  {activeVenues.map((venue) => (
                    <li key={venue.id}>
                      <Link to={venueLink(venue)} className="overview-list-link justify-start">
                        <span className="block size-13 shrink-0 overflow-hidden rounded-lg">
                          <VenueImage venue={venue} />
                        </span>
                        <div className="min-w-0 break-words">
                          <strong>{venue.name}</strong>
                          <p className="text-xs text-muted-foreground">{venueAddress(venue)}</p>
                          <p className="text-xs text-muted-foreground">
                            {venue.totalCourts ?? "—"} sân{venueHours(venue) ? " · " + venueHours(venue) : ""}
                          </p>
                        </div>
                      </Link>
                    </li>
                  ))}
                </ul>
              </section>
            )}
            {canVenues && featured.length > 0 && (
              <section className="overview-featured">
                <h2 className="flex items-center gap-2 text-xs font-semibold uppercase text-muted-foreground">
                  <Flame className="size-4" aria-hidden="true" /> Cơ sở nổi bật
                </h2>
                <ul className="flex flex-wrap gap-2">
                  {featured.map((venue) => (
                    <li key={venue.id}>
                      <Link
                        to={venueLink(venue)}
                        aria-label={"Xem cơ sở " + venue.name}
                        className="block h-11 w-22 overflow-hidden rounded-lg border"
                      >
                        <VenueImage venue={venue} compact />
                      </Link>
                    </li>
                  ))}
                </ul>
                <Link to="/admin/venues" aria-label="Quản lý cơ sở" className="overview-link">
                  <ArrowRight className="size-4" aria-hidden="true" />
                </Link>
              </section>
            )}
          </div>
          {canTeams && (
            <aside className="overview-teams">
              <h2 className="text-lg font-bold">Đội thi đấu</h2>
              <RemoteState resource={competition} />
              {competition.data && !competition.data.teams.length && (
                <p role="status" className="mt-3 text-sm text-muted-foreground">
                  Chưa có đội được duyệt.
                </p>
              )}
              <ul className="mt-4 grid grid-cols-3 gap-3">
                {competition.data?.teams.map((team) => (
                  <li key={team.id} className="flex min-w-0 flex-col items-center gap-1.5 text-center">
                    <UserAvatar
                      src={team.logoUrl}
                      name={team.name}
                      className="size-10 rounded-full object-contain text-xs"
                    />
                    <span className="w-full break-words text-xs font-medium">{team.name}</span>
                  </li>
                ))}
              </ul>
              <Link to="/admin/teams" className="overview-link mt-5">
                Xem danh sách đội <ArrowRight className="size-4" aria-hidden="true" />
              </Link>
            </aside>
          )}
        </section>
      )}

      {metrics.length > 0 && (
        <dl className="overview-metrics">
          {metrics.map(([label, value]) => (
            <div key={label}>
              <dt className="text-xs text-muted-foreground">{label}</dt>
              <dd className="text-2xl font-bold tabular-nums text-[var(--primary-text)]">{value ?? "—"}</dd>
            </div>
          ))}
        </dl>
      )}
    </main>
  );
}

function DashboardMessages({ revision }) {
  const resource = useRemote(
    async () =>
      requireList(
        (await staffChatService.getConversations({ page: 0, size: 6 })).content,
        "Dữ liệu hội thoại không hợp lệ."
      ),
    [revision]
  );
  return (
    <section className="overview-content">
      <div className="flex flex-wrap justify-between gap-3">
        <h2 className="text-xl font-bold">Hội thoại hỗ trợ</h2>
        <Link to="/admin/messages" className="overview-link">
          Mở hộp thư <ArrowRight className="size-4" aria-hidden="true" />
        </Link>
      </div>
      <RemoteState resource={resource} />
      {resource.data && !resource.data.length && (
        <p role="status" className="text-sm text-muted-foreground">
          Chưa có hội thoại trong phạm vi quản lý.
        </p>
      )}
      <ul className="grid gap-2">
        {resource.data?.map((item) => {
          const name = item.customer.fullName || item.customer.username || "Khách hàng";
          const sent = timestamp(item.lastMessageAt, "Z");
          return (
            <li className="overview-list-link" key={item.id}>
              <UserAvatar
                src={item.customer.avatarUrl}
                name={name}
                className="size-9 shrink-0 rounded-full object-cover text-xs"
              />
              <div className="min-w-0 flex-1 break-words">
                <strong>{name}</strong>
                <p className="text-xs text-muted-foreground">{item.subject || "Chưa có chủ đề"}</p>
              </div>
              {sent && (
                <time className="text-xs text-muted-foreground" dateTime={sent.toISOString()}>
                  {localDateTime.format(sent)}
                </time>
              )}
            </li>
          );
        })}
      </ul>
    </section>
  );
}
