import { Select2 } from '@/components/ui/select2';
import { useEffect, useMemo, useRef, useState } from 'react';
import { Link, useLocation, useParams } from 'react-router-dom';
import Swal from 'sweetalert2';
import {
  ArrowDown,
  ArrowLeft,
  CalendarDays,
  Clock,
  Copy,
  ExternalLink,
  MapPin,
  Navigation,
  Pencil,
  Plus,
  RotateCcw,
  Search,
  Users,
} from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Card, CardContent } from '@/components/ui/card';
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import UserAvatar from '@/components/ui/user-avatar';
import AddressFilters from '@/components/shared/AddressFilters';
import { AssistantPanel } from '@/user/components/assistant-panel';
import SearchableSelect from '@/components/shared/SearchableSelect';
import { PublicListPagination, usePublicListPage } from '@/components/shared/public-list-pagination';
import { apiError, formatVND, getDefaultSportImage, getSports, getVenues } from '@/services/venueService';
import { getAuthClaims } from '@/services/authz';
import {
  getOpenPlaySession,
  joinOpenPlaySession,
  leaveOpenPlaySession,
  listOpenPlaySessions,
} from '@/services/openPlayService';
import { openPlayDate, openPlayLevels } from '@/services/open-play';
import { getDistrict, getWard, sameLocation } from '@/services/venue-location';
import { distanceInKm, venuePosition } from '@/services/venue-map.mjs';
import { cn } from '@/services/utils';
import OpenPlayEditDialog from '@/user/components/open-play-edit-dialog';
import { VenueLocationRow } from '../components/venue-location-row';

const dateText = (value) =>
  String(value || "")
    .slice(0, 10)
    .split("-")
    .reverse()
    .join("/");
const timeText = (value) => String(value || "").slice(11, 16);
const venueAddress = (venue) =>
  [
    ...new Set(
      [...(venue.address?.split(",") ?? []), getWard(venue), getDistrict(venue), venue.city]
        .map((part) => part?.trim())
        .filter(Boolean)
    ),
  ].join(", ");
const toVnDate = (value) => {
  if (!value) return new Date(NaN);
  return /([zZ]|[+-]\d{2}:\d{2})$/.test(value) ? new Date(value) : new Date(`${value}+07:00`);
};
const expired = (session) => toVnDate(session.startsAt).getTime() <= Date.now();
const describeApiError = (error) => apiError(error);
const sessionLabels = {
  OPEN: "Đang nhận người",
  FULL: "Đã đầy",
  EXPIRED: "Hết hạn đăng ký",
  ENDED: "Đã kết thúc",
  CLOSED: "Quản lý đã đóng",
  CANCELLED: "Booking đã hủy",
  UNAVAILABLE: "Booking mất hiệu lực",
};
const feeLabel = (session) =>
  session.feePerPersonVnd == null
    ? `${formatVND(session.estimatedAmountPerPlayer)} / người (ước tính)`
    : session.feePerPersonVnd === 0
      ? "Miễn phí tham gia"
      : `${formatVND(session.feePerPersonVnd)} / người · Thu tại sân`;
const isOpen = (session) =>
  session.registrationStatus === "OPEN" &&
  !expired(session) &&
  toVnDate(session.joinDeadline).getTime() > Date.now();
const formatKilometers = new Intl.NumberFormat("vi-VN", {
  style: "unit",
  unit: "kilometer",
  maximumFractionDigits: 2,
});
export default function UserOpenPlayPage() {
  const { id } = useParams();
  return id ? <OpenPlayDetail key={id} id={id} /> : <OpenPlayList />;
}

function OpenPlayList() {
  const location = useLocation();
  const assistantQuestion = typeof location.state?.assistantQuestion === 'string' ? location.state.assistantQuestion : '';
  useEffect(() => {
    if (location.hash === '#tim-bang-ai') document.getElementById('tim-bang-ai')?.scrollIntoView();
  }, [location.hash]);

  const auth = getAuthClaims();
  const [sessions, setSessions] = useState([]);
  const [sports, setSports] = useState([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const [sport, setSport] = useState("all");
  const [city, setCity] = useState("all");
  const [district, setDistrict] = useState("all");
  const [ward, setWard] = useState("all");
  const [date, setDate] = useState("");
  const [level, setLevel] = useState("all");
  const [onlyAvailable, setOnlyAvailable] = useState(true);
  const [ownedOnly, setOwnedOnly] = useState(false);
  const [nearby, setNearby] = useState({ status: "idle" });
  const locationRequest = useRef(0);
  const byDistance = Boolean(nearby.position);
  const [tab, setTab] = useState("all");
  const [sort, setSort] = useState("date");
  const [search, setSearch] = useState("");
  const [debouncedSearch, setDebouncedSearch] = useState("");
  const [revision, setRevision] = useState(0);

  useEffect(() => {
    const timer = setTimeout(() => setDebouncedSearch(search.trim()), 300);
    return () => clearTimeout(timer);
  }, [search]);

  const query = useMemo(
    () => ({
      page: 1,
      pageSize: 50,
      ...(sport !== "all" ? { sportId: Number(sport) } : {}),
      ...(date ? { dateFrom: date, dateTo: date } : {}),
      ...(level !== "all" ? { level } : {}),
      ...(city !== "all" ? { city } : {}),
      ...(district !== "all" ? { district } : {}),
      ...(ward !== "all" ? { ward } : {}),
      ...(debouncedSearch ? { keyword: debouncedSearch } : {}),
      ...(onlyAvailable ? { onlyAvailable: true } : { includeClosed: true }),
      ...(ownedOnly ? { ownedOnly: true } : {}),
      ...(tab === "joined" ? { joinedOnly: true } : {}),
    }),
    [sport, date, level, city, district, ward, debouncedSearch, onlyAvailable, ownedOnly, tab]
  );

  useEffect(() => {
    let active = true;
    const controller = new AbortController();
    setLoading(true);
    setError("");
    async function fetchSessions() {
      const first = await listOpenPlaySessions(query, controller.signal);
      let lastPage = first.totalPages;
      if (!Number.isSafeInteger(lastPage) || lastPage < 0 || first.page !== query.page) {
        throw new Error("Dữ liệu phân trang Open Play không hợp lệ.");
      }

      // Price, distance and the final visibility checks need the whole filtered result.
      const sessionsById = new Map(first.items.map((session) => [session.id, session]));
      for (let page = query.page + 1; active && page <= lastPage; page++) {
        const result = await listOpenPlaySessions({ ...query, page }, controller.signal);
        if (!active) return;
        if (!Number.isSafeInteger(result.totalPages) || result.totalPages < 0 || result.page !== page) {
          throw new Error("Dữ liệu phân trang Open Play không hợp lệ.");
        }
        for (const session of result.items) {
          sessionsById.set(session.id, session);
        }
        lastPage = Math.min(lastPage, result.totalPages);
      }

      if (!active) return;
      const items = [...sessionsById.values()];
      let resolved = items;
      if (byDistance && items.some(({ venue }) => venue?.id && !venuePosition(venue))) {
        const venues = await getVenues({}, controller.signal).catch(() => []);
        if (!active) return;
        const positions = new Map(venues.map((venue) => [String(venue.id), venuePosition(venue)]));
        resolved = items.map((session) => {
          const venue = session.venue;
          const position = venue && !venuePosition(venue) ? positions.get(String(venue.id)) : null;
          if (!position) return session;
          const [latitude, longitude] = position;
          return { ...session, venue: { ...venue, latitude, longitude } };
        });
      }
      setSessions(resolved);
    }
    fetchSessions()
      .catch((failure) => {
        if (active && !controller.signal.aborted) {
          setSessions([]);
          setError(describeApiError(failure));
        }
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
      controller.abort();
    };
  }, [query, revision, byDistance]);

  useEffect(() => {
    let active = true;
    getSports(true)
      .then((items) => {
        if (active) setSports(Array.isArray(items) ? items : []);
      })
      .catch((failure) => {
        if (active) setError((current) => current || describeApiError(failure));
      });
    return () => {
      active = false;
    };
  }, []);

  const resetFilters = () => {
    setPage(1);
    setSearch("");
    setSport("all");
    setCity("all");
    setDistrict("all");
    setWard("all");
    setDate("");
    setLevel("all");
    setOnlyAvailable(true);
    setTab("all");
    setSort("date");
    setOwnedOnly(false);
    changeNearby(false);
  };

  function changeNearby(checked) {
    const request = ++locationRequest.current;
    if (!checked) {
      setNearby({ status: "idle" });
      return;
    }
    if (!navigator.geolocation) {
      setNearby({ status: "error" });
      return;
    }
    setNearby({ status: "loading" });
    navigator.geolocation.getCurrentPosition(
      ({ coords }) => {
        if (locationRequest.current === request)
          setNearby({ status: "ready", position: [coords.latitude, coords.longitude] });
      },
      () => {
        if (locationRequest.current === request) setNearby({ status: "error" });
      },
      { timeout: 10000, maximumAge: 300000 }
    );
  }

  const isJoined = (session) => session.currentUserParticipationStatus === "JOINED";
  const filtered = sessions
    .filter((session) => {
      const venue = session.venue;
      if (!venue || expired(session)) return false;
      if (city !== "all" && !sameLocation(venue.city, city)) return false;
      if (district !== "all" && !sameLocation(getDistrict(venue), district)) return false;
      if (ward !== "all" && !sameLocation(getWard(venue), ward)) return false;
      if (level !== "all" && session.level !== level) return false;
      if (onlyAvailable && !isOpen(session)) return false;
      if (tab === "joined" && !isJoined(session)) return false;
      return true;
    })
    .map((session) => ({
      session,
      distance: nearby.position ? distanceInKm(nearby.position, venuePosition(session.venue)) : null,
    }))
    .sort(({ session: first, distance: firstDistance }, { session: second, distance: secondDistance }) => {
      if (nearby.position && firstDistance !== secondDistance)
        return firstDistance == null ? 1 : secondDistance == null ? -1 : firstDistance - secondDistance;
      if (!nearby.position && sort === "price")
        return (
          (first.feePerPersonVnd ?? first.estimatedAmountPerPlayer) -
          (second.feePerPersonVnd ?? second.estimatedAmountPerPlayer)
        );
      return first.startsAt.localeCompare(second.startsAt);
    });

  const { items, currentPage, totalPages, setPage } = usePublicListPage(filtered);

  useEffect(() => {
    setPage(1);
  }, [query, sort, byDistance, setPage]);

  const joinedCount = sessions.filter(isJoined).length;
  const availableCount = sessions.filter((session) => isOpen(session)).length;

  const featured =
    sessions.find((session) => isOpen(session) && session.venue?.imageUrl) ??
    sessions.find((session) => session.venue?.imageUrl);
  const heroImage = featured?.venue.imageUrl || "/images/court_default.jpg";
  const sportCount = new Set(sessions.map((session) => session.sport?.id).filter(Boolean)).size;

  return (
    <div className="mx-auto max-w-[1440px] space-y-8 bg-background px-4 py-6 sm:px-6 lg:px-8 lg:py-9">
      <section
        aria-labelledby="open-play-heading"
        className="grid overflow-hidden rounded-[1.75rem] bg-[#17241d] text-white md:grid-cols-[1.2fr_1fr]"
      >
        <div className="flex flex-col justify-center px-6 py-8 sm:px-10 lg:px-12 lg:py-12">
          <p className="flex items-center gap-2 text-xs font-bold tracking-widest text-[#daf96c]">
            <span className="size-2 rounded-full bg-current" aria-hidden="true" />
            SPORTHUB / OPEN PLAY
          </p>
          <h1
            id="open-play-heading"
            className="mt-5 text-4xl leading-[.98] font-extrabold tracking-tight sm:text-5xl xl:text-7xl"
          >
            Đủ đam mê.
            <br />
            <span className="text-[#daf96c]">Thêm đồng đội.</span>
          </h1>
          <p className="mt-5 max-w-md text-sm leading-relaxed text-white/75">
            Tìm buổi chơi hợp trình độ và rủ thêm người từ lịch đặt sân của bạn.
          </p>
          <div className="mt-6 flex flex-wrap gap-2">
            <a
              href="#open-play-results"
              className="inline-flex min-h-10 items-center gap-2 rounded-lg bg-[#daf96c] px-4 text-sm font-bold text-[#17241d] hover:bg-[#e6ff9a]"
            >
              Khám phá kèo <ArrowDown className="size-4" aria-hidden="true" />
            </a>
            <Link
              to={auth.isAuthenticated ? "/my-bookings" : "/login"}
              className="inline-flex min-h-10 items-center gap-2 rounded-lg border border-white/30 px-4 text-sm font-medium hover:bg-white/10"
            >
              <Plus className="size-4" aria-hidden="true" />
              {auth.isAuthenticated ? "Mở kèo từ lượt đặt sân" : "Đăng nhập để mở kèo"}
            </Link>
          </div>
          <dl className="mt-7 flex flex-wrap gap-5 border-t border-white/20 pt-4">
            <div className="flex items-center gap-2">
              <dt className="order-2 max-w-[5rem] text-xs leading-tight text-white/75">Kèo đang tìm người</dt>
              <dd className="text-2xl font-bold tabular-nums">{loading ? "—" : availableCount}</dd>
            </div>
            <div className="flex items-center gap-2">
              <dt className="order-2 text-xs text-white/75">Môn thể thao</dt>
              <dd className="text-2xl font-bold tabular-nums">{loading ? "—" : sportCount}</dd>
            </div>
          </dl>
        </div>
        <div className="relative min-h-48 overflow-hidden md:min-h-full">
          <img
            src={heroImage}
            alt={featured?.venue.name ?? ""}
            className="absolute inset-0 h-full w-full object-cover"
            onError={(event) => {
              if (event.currentTarget.getAttribute("src") !== "/images/court_default.jpg")
                event.currentTarget.src = "/images/court_default.jpg";
            }}
          />
          <div className="pointer-events-none absolute inset-0 bg-linear-to-t from-black/80 via-black/15 to-transparent" />
          {featured && (
            <div className="absolute inset-x-0 bottom-0 p-6 sm:px-8">
              <p className="text-[10px] font-bold tracking-widest text-[#daf96c]">CƠ SỞ CÓ KÈO OPEN PLAY</p>
              <Link
                to={`/venues/${featured.venue.id}`}
                className="mt-1 inline-block text-xl font-bold hover:underline"
              >
                {featured.venue.name}
              </Link>
            </div>
          )}
        </div>
      </section>

      <div id="open-play-results" className="scroll-mt-20">
        <p className="text-[10px] font-bold tracking-widest text-muted-foreground">TÌM HỘI, VÀO TRẬN</p>
        <h2 className="mt-1 text-2xl font-extrabold tracking-tight sm:text-3xl">Kèo hay đang chờ bạn.</h2>
      </div>

      <AssistantPanel scope="openPlay" initialQuestion={assistantQuestion} />

      <div className="grid items-start gap-5 lg:grid-cols-[240px_minmax(0,1fr)] xl:grid-cols-[260px_minmax(0,1fr)]">
        <aside aria-label="Bộ lọc tìm kèo">
          <Card className="rounded-2xl border-border bg-card shadow-xs">
            <CardContent className="space-y-5 p-5">
              <div className="flex items-center justify-between">
                <h2 className="text-sm font-bold text-foreground">Bộ lọc tìm kèo</h2>
                <button
                  type="button"
                  onClick={resetFilters}
                  className="flex cursor-pointer items-center gap-1 text-xs text-muted-foreground hover:text-foreground"
                >
                  <RotateCcw className="size-3" /> Xóa lọc
                </button>
              </div>
              <label className="grid gap-1.5 text-xs font-semibold text-foreground">
                Tìm kèo
                <span className="relative">
                  <Search
                    className="pointer-events-none absolute top-2.5 left-2.5 size-4 text-muted-foreground"
                    aria-hidden="true"
                  />
                  <Input
                    placeholder="Tên kèo, cơ sở, khu vực…"
                    maxLength={100}
                    value={search}
                    onChange={(event) => setSearch(event.target.value)}
                    className="h-9 rounded-xl pl-8 text-xs"
                  />
                </span>
              </label>
              <div className="space-y-1.5">
                <label className="grid gap-1.5 text-xs font-semibold text-foreground">
                  Môn thể thao
                  <SearchableSelect
                    ariaLabel="Môn thể thao"
                    searchLabel="Tìm môn thể thao"
                    value={sport}
                    options={[
                      { value: "all", label: "Tất cả môn" },
                      ...sports.map((item) => ({ value: String(item.id), label: item.name })),
                    ]}
                    onChange={setSport}
                    selectedLabel="Tất cả môn"
                    placeholder="Tất cả môn"
                    className="h-9 rounded-xl border-border bg-background px-2 text-xs"
                  />
                </label>
              </div>
              <AddressFilters
                city={city}
                district={district}
                ward={ward}
                onCityChange={setCity}
                onDistrictChange={setDistrict}
                onWardChange={setWard}
              />
              <div className="space-y-1.5">
                <label htmlFor="open-play-date" className="text-xs font-semibold text-foreground">
                  Ngày chơi
                </label>
                <Input
                  id="open-play-date"
                  type="date"
                  min={openPlayDate()}
                  value={date}
                  onChange={(event) => setDate(event.target.value)}
                  className="rounded-xl border-border text-xs"
                />
              </div>
              <div className="space-y-1.5">
                <label htmlFor="open-play-level" className="text-xs font-semibold text-foreground">
                  Trình độ
                </label>
                <Select2
                  id="open-play-level"
                  value={level}
                  onChange={(event) => setLevel(event.target.value)}
                  className="h-9 w-full rounded-xl border border-border bg-background px-2 text-xs"
                >
                  <option value="all">Tất cả trình độ</option>
                  {openPlayLevels.map((item) => (
                    <option key={item}>{item}</option>
                  ))}
                </Select2>
              </div>
              <div className="space-y-2.5 border-t border-border pt-3">
                <label className="flex cursor-pointer items-center gap-2 text-xs font-medium">
                  <input
                    type="checkbox"
                    className="accent-foreground"
                    checked={nearby.status === "loading" || nearby.status === "ready"}
                    onChange={(event) => changeNearby(event.target.checked)}
                  />
                  Gần bạn
                </label>
                {nearby.status === "loading" && (
                  <p role="status" className="text-xs text-muted-foreground">
                    Đang lấy vị trí…
                  </p>
                )}
                {nearby.status === "error" && (
                  <p role="status" className="text-xs text-muted-foreground">
                    Không lấy được vị trí. Hãy kiểm tra quyền vị trí hoặc chọn khu vực bằng bộ lọc.
                  </p>
                )}
                <label className="flex cursor-pointer items-center gap-2 text-xs font-medium">
                  <input
                    type="checkbox"
                    className="accent-foreground"
                    checked={onlyAvailable}
                    onChange={(event) => setOnlyAvailable(event.target.checked)}
                  />
                  Chỉ hiện kèo còn chỗ
                </label>
                {auth.isAuthenticated ? (
                  <label className="flex cursor-pointer items-center gap-2 text-xs font-medium">
                    <input
                      type="checkbox"
                      className="accent-foreground"
                      checked={ownedOnly}
                      onChange={(event) => setOwnedOnly(event.target.checked)}
                    />
                    Kèo của tôi
                  </label>
                ) : (
                  <Link to="/login" className="block text-xs font-medium underline">
                    Đăng nhập để xem kèo của tôi
                  </Link>
                )}
              </div>
            </CardContent>
          </Card>
        </aside>

        <section className="min-w-0 space-y-5" aria-label="Danh sách kèo">
          <div className="flex flex-wrap items-center justify-between gap-3">
            <div className="flex rounded-full border border-border bg-muted p-1">
              {[
                ["all", "Tất cả kèo"],
                ["joined", `Đã tham gia (${joinedCount})`],
              ].map(([value, label]) => (
                <button
                  key={value}
                  type="button"
                  aria-pressed={tab === value}
                  onClick={() => setTab(value)}
                  className={cn(
                    "cursor-pointer rounded-full px-3.5 py-1.5 text-xs font-bold transition-all",
                    tab === value
                      ? "bg-foreground text-background shadow-xs"
                      : "text-muted-foreground hover:text-foreground"
                  )}
                >
                  {label}
                </button>
              ))}
            </div>
            <Select2
              aria-label="Sắp xếp kèo"
              value={nearby.position ? "distance" : sort}
              disabled={Boolean(nearby.position)}
              onChange={(event) => setSort(event.target.value)}
              className="h-9 rounded-full border border-border bg-card px-3 text-xs"
            >
              {nearby.position && <option value="distance">Khoảng cách gần nhất</option>}
              <option value="date">Ngày chơi gần nhất</option>
              <option value="price">Phí mỗi người thấp nhất</option>
            </Select2>
          </div>
          {loading && (
            <p role="status" className="rounded-2xl border bg-card p-5 text-sm">
              Đang tải các buổi Open Play…
            </p>
          )}
          {error && (
            <div
              role="alert"
              className="flex flex-wrap items-center justify-between gap-3 rounded-2xl border border-destructive/40 bg-card p-4 text-sm text-destructive"
            >
              <span>{error}</span>
              <Button variant="outline" onClick={() => setRevision((value) => value + 1)}>
                Thử lại
              </Button>
            </div>
          )}
          {!loading && !error && (
            <>
              <p className="text-xs text-muted-foreground" aria-live="polite">
                {filtered.length} kèo phù hợp
              </p>
              {filtered.length === 0 ? (
                <div className="space-y-3 rounded-2xl border border-dashed border-border bg-card p-10 text-center">
                  <Users className="mx-auto size-10 text-muted-foreground" />
                  <h2 className="font-bold text-foreground">Chưa có kèo phù hợp</h2>
                  <p className="text-xs text-muted-foreground">Thử đổi bộ lọc hoặc tạo một buổi chơi mới.</p>
                  <Button variant="outline" className="rounded-full text-xs font-bold" onClick={resetFilters}>
                    Xóa bộ lọc
                  </Button>
                </div>
              ) : (
                <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
                  {items.map(({ session, distance }) => {
                    const hasJoined = isJoined(session);
                    const full = session.availableSlots <= 0;
                    const available = !full && isOpen(session);
                    const image =
                      session.venue.imageUrl || getDefaultSportImage(session.sport.name, session.sport.id);
                    const address = venueAddress(session.venue);
                    const fee = session.feePerPersonVnd ?? session.estimatedAmountPerPlayer;
                    return (
                      <Card
                        key={session.id}
                        className="relative gap-0 overflow-hidden rounded-2xl border border-border bg-card py-0 ring-0 transition-colors hover:border-foreground/30"
                      >
                        <div className="relative aspect-[16/9] overflow-hidden bg-muted">
                          <img
                            src={image}
                            alt={session.venue.name}
                            loading="lazy"
                            className="h-full w-full object-cover"
                            onError={(event) => {
                              if (event.currentTarget.getAttribute("src") !== "/images/court_default.jpg")
                                event.currentTarget.src = "/images/court_default.jpg";
                            }}
                          />
                          <div className="absolute inset-x-3 top-3 flex items-start justify-between gap-2">
                            <span className="min-w-0 break-words rounded-md bg-card px-2 py-1 text-[11px] font-bold text-foreground shadow-sm">
                              {session.sport.name}
                            </span>
                            <span
                              className={cn(
                                "max-w-1/2 shrink-0 rounded-md px-2 py-1 text-right text-[11px] font-bold shadow-sm",
                                !hasJoined && available
                                  ? "bg-[#daf96c] text-[#17241d]"
                                  : "bg-card text-foreground"
                              )}
                            >
                              {hasJoined
                                ? "Đã tham gia"
                                : available
                                  ? "Còn chỗ"
                                  : (sessionLabels[session.effectiveStatus] ??
                                    (full ? "Đã đủ người" : "Đã đóng đăng ký"))}
                            </span>
                          </div>
                        </div>
                        <CardContent className="flex flex-1 flex-col gap-3 p-4">
                          <div className="space-y-2">
                            <p className="flex items-center gap-1.5 text-[11px] text-muted-foreground">
                              <span
                                className="size-1.5 shrink-0 rounded-full bg-[#829d73]"
                                aria-hidden="true"
                              />
                              {session.level}
                            </p>
                            <h2 className="line-clamp-2 break-words text-base font-bold leading-snug text-foreground">
                              {session.title}
                            </h2>
                            <div className="space-y-1.5 text-xs text-muted-foreground">
                              <VenueLocationRow
                                location={session.venue.name}
                                distanceLabel={
                                  Number.isFinite(distance) ? formatKilometers.format(distance) : ""
                                }
                              />
                              {address && <p className="pl-5 leading-relaxed break-words">{address}</p>}
                              {byDistance && !Number.isFinite(distance) && (
                                <p className="pl-5">Chưa có khoảng cách</p>
                              )}
                              <p className="flex items-center gap-2">
                                <Clock className="size-3.5 shrink-0" aria-hidden="true" />
                                <span>
                                  {dateText(session.startsAt)} · {timeText(session.startsAt)}–
                                  {timeText(session.endsAt)}
                                </span>
                              </p>
                            </div>
                          </div>
                          <div className="mt-auto flex flex-wrap items-center justify-between gap-2 border-t border-border pt-3">
                            <p className="text-xs font-bold text-foreground">
                              {session.feePerPersonVnd === 0 ? (
                                "Miễn phí"
                              ) : (
                                <>
                                  {formatVND(fee)}{" "}
                                  <span className="text-[11px] font-normal text-muted-foreground">
                                    /người{session.feePerPersonVnd == null && " (ước tính)"}
                                  </span>
                                </>
                              )}
                            </p>
                            <Link
                              to={`/open-play/${session.id}`}
                              aria-label={`Xem chi tiết ${session.title}`}
                              className="inline-flex min-h-8 shrink-0 items-center rounded-lg border border-border bg-muted/60 px-3 text-xs font-semibold hover:bg-muted focus-visible:outline-2 focus-visible:outline-ring after:absolute after:inset-0 after:cursor-pointer after:content-['']"
                            >
                              Xem chi tiết
                            </Link>
                          </div>
                        </CardContent>
                      </Card>
                    );
                  })}
                </div>
              )}
              <PublicListPagination
                label="Phân trang danh sách Open Play"
                currentPage={currentPage}
                totalPages={totalPages}
                setPage={setPage}
              />
            </>
          )}
        </section>
      </div>
    </div>
  );
}

function OpenPlayDetail({ id }) {
  const auth = getAuthClaims();
  const [session, setSession] = useState(null);
  const [revision, setRevision] = useState(0);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const [busy, setBusy] = useState(false);
  const [editing, setEditing] = useState(false);
  const [joinDialogOpen, setJoinDialogOpen] = useState(false);
  const [joinQuantity, setJoinQuantity] = useState("1");
  const participationLock = useRef(false);

  useEffect(() => {
    const controller = new AbortController();
    setLoading(true);
    getOpenPlaySession(id, controller.signal)
      .then((result) => {
        if (!controller.signal.aborted) setSession(result);
      })
      .catch((failure) => {
        if (!controller.signal.aborted) setError(describeApiError(failure));
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });
    return () => controller.abort();
  }, [id, revision]);

  function reload() {
    setError("");
    setLoading(true);
    setRevision((value) => value + 1);
  }

  async function copyLink() {
    const url = new URL(`/open-play/${id}`, window.location.origin).href;
    try {
      await navigator.clipboard.writeText(url);
      setNotice("Đã sao chép liên kết kèo.");
    } catch {
      setError(`Liên kết kèo: ${url}`);
    }
  }

  const joined = session?.currentUserParticipationStatus === "JOINED";
  const host = auth.isAuthenticated && session?.host.id === Number(auth.userId);
  const canEdit = host && session.editOptions && !expired(session);
  const groupSize = session?.currentUserGroupSize || 1;
  const open = session && isOpen(session);
  const canJoin = open && session.availableSlots >= 1;
  const canLeave = Boolean(session && !host && session.currentUserCanLeave);
  const leaveBlockedReason = session?.leaveBlockedReason || null;

  async function executeParticipation(quantity = 1) {
    if (participationLock.current || loading || !auth.isAuthenticated || !(joined ? canLeave : canJoin))
      return;
    if (!joined) {
      if (!Number.isInteger(quantity) || quantity < 1 || quantity > session.availableSlots) {
        setError(`Số người tham gia phải từ 1 đến ${session.availableSlots}.`);
        return;
      }
    }
    participationLock.current = true;
    setBusy(true);
    try {
      if (joined) {
        const confirmation = await Swal.fire({
          icon: 'warning',
          title: 'Rời buổi chơi?',
          text: groupSize > 1
            ? `Bạn đang giữ chỗ cho cả nhóm ${groupSize} người. Rời buổi chơi sẽ trả lại toàn bộ ${groupSize} chỗ cho kèo.`
            : 'Chỗ của bạn sẽ được mở lại cho người khác tham gia.',
          showCancelButton: true,
          confirmButtonText: 'Rời buổi chơi',
          cancelButtonText: 'Ở lại',
          focusCancel: true,
          heightAuto: false,
        });
        if (!confirmation.isConfirmed) return;
      }
      setError("");
      setNotice("");
      if (joined) await leaveOpenPlaySession(session.id);
      else await joinOpenPlaySession(session.id, quantity);
      setJoinDialogOpen(false);
      setJoinQuantity("1");
      reload();
      if (joined) {
        await Swal.fire({
          icon: 'success',
          title: 'Đã rời buổi chơi',
          text: groupSize > 1 ? `Toàn bộ ${groupSize} chỗ của nhóm đã được trả lại cho kèo.` : undefined,
          confirmButtonText: 'Đã hiểu',
          heightAuto: false,
        });
      } else {
        setNotice(`Bạn đã tham gia buổi chơi${quantity > 1 ? ` (${quantity} người)` : ""}.`);
      }
    } catch (failure) {
      const message = describeApiError(failure);
      if (failure.response?.status === 409) {
        setJoinDialogOpen(false);
        setLoading(true);
        setRevision((value) => value + 1);
      }
      if (joined) {
        await Swal.fire({
          icon: 'error',
          title: 'Không thể rời buổi chơi',
          text: message,
          confirmButtonText: 'Đã hiểu',
          heightAuto: false,
        });
      } else {
        setError(message);
      }
    } finally {
      participationLock.current = false;
      setBusy(false);
    }
  }

  function handleParticipationClick() {
    if (joined) {
      executeParticipation(1);
    } else if (canJoin) {
      setJoinQuantity("1");
      setError("");
      setJoinDialogOpen(true);
    }
  }

  const venue = session?.venue;
  const address = venue && venueAddress(venue);
  const mapTarget = venue && [venue.name, address].filter(Boolean).join(", ");
  const directions = `https://www.google.com/maps/dir/?api=1&destination=${encodeURIComponent(mapTarget ?? "")}`;
  const mapSearch = `https://www.google.com/maps/search/?api=1&query=${encodeURIComponent(mapTarget ?? "")}`;
  const state = session?.effectiveStatus ?? session?.registrationStatus;
  const status =
    session &&
    (open
      ? `Còn ${session.availableSlots} chỗ`
      : state === "OPEN"
        ? toVnDate(session.endsAt).getTime() <= Date.now()
          ? sessionLabels.ENDED
          : sessionLabels.EXPIRED
        : (sessionLabels[state] ?? sessionLabels.EXPIRED));
  const infoLabel = "block text-[10px] font-bold uppercase tracking-wide text-muted-foreground";
  const infoIcon =
    "grid size-9 shrink-0 place-items-center rounded-lg border border-border bg-card text-[var(--primary-text)]";
  const extraPlayers = session?.participants.filter((participant) => !participant.isHost) ?? [];

  function editSaved(updated) {
    setSession(updated);
    setEditing(false);
    setError("");
    setNotice("Đã cập nhật kèo.");
  }

  return (
    <div className="mx-auto w-full max-w-[1160px] space-y-4 px-4 py-6 sm:px-6 lg:py-8">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <Link
          to="/open-play"
          className="inline-flex items-center gap-2 rounded-full border border-border bg-card py-1 pr-4 pl-1 text-sm font-semibold shadow-xs hover:bg-muted"
        >
          <span className="grid size-8 place-items-center rounded-full bg-muted">
            <ArrowLeft className="size-4" aria-hidden="true" />
          </span>
          Tất cả kèo
        </Link>
        <Button variant="outline" size="sm" onClick={reload} disabled={loading || busy}>
          <RotateCcw className="size-3.5" aria-hidden="true" />
          Tải lại
        </Button>
      </div>
      {loading && !session && (
        <p role="status" className="rounded-2xl border border-border bg-card p-5">
          Đang tải chi tiết kèo…
        </p>
      )}
      {error && (
        <p
          role="alert"
          className="break-words rounded-xl border border-destructive/30 bg-card p-3 text-sm text-destructive"
        >
          {error}
        </p>
      )}
      {notice && (
        <p role="status" className="rounded-xl border border-border bg-card p-3 text-sm">
          {notice}
        </p>
      )}
      {session && (
        <article
          aria-labelledby="open-play-detail-title"
          className="grid overflow-hidden rounded-[1.4rem] border border-border bg-card shadow-sm md:grid-cols-[minmax(0,0.86fr)_minmax(0,1.14fr)]"
        >
          <div className="relative min-h-64 overflow-hidden bg-muted sm:min-h-80 md:min-h-full">
            <img
              src={
                venue.imageUrl ||
                getDefaultSportImage(session.sport.name, session.sport.id) ||
                "/images/court_default.jpg"
              }
              alt={venue.name}
              className="absolute inset-0 h-full w-full object-cover"
              onError={(event) => {
                if (event.currentTarget.getAttribute("src") !== "/images/court_default.jpg")
                  event.currentTarget.src = "/images/court_default.jpg";
              }}
            />
            <div className="pointer-events-none absolute inset-0 bg-linear-to-t from-black/80 via-black/5 to-black/25" />
            <div className="absolute inset-x-0 top-0 flex flex-wrap justify-between gap-2 p-4 sm:p-5">
              <span className="max-w-full break-words rounded-md bg-card px-2.5 py-1.5 text-xs font-bold">
                {session.sport.name}
              </span>
              <span
                className={`inline-flex items-center gap-1.5 rounded-md px-2.5 py-1.5 text-xs font-bold ${open ? "bg-primary text-primary-foreground" : "bg-card text-foreground"}`}
              >
                <span className="size-1.5 rounded-full bg-current" aria-hidden="true" />
                {status}
              </span>
            </div>
            <div className="absolute inset-x-0 bottom-0 flex items-end gap-3 p-4 text-white sm:p-5">
              <time
                dateTime={session.startsAt}
                className="rounded-xl bg-white px-3 py-2 text-center text-[#17241d]"
              >
                <span className="block text-2xl leading-none font-extrabold">
                  {session.startsAt.slice(8, 10)}
                </span>
                <span className="text-[9px] font-bold uppercase">
                  Tháng {Number(session.startsAt.slice(5, 7))}
                </span>
              </time>
              <span className="flex min-w-0 items-center gap-1 pb-1 text-sm font-semibold">
                <MapPin className="size-4 shrink-0" aria-hidden="true" />
                {venue.name}
              </span>
            </div>
          </div>
          <div className="min-w-0 space-y-4 p-4 sm:p-6">
            <header>
              <p className="flex items-center gap-1.5 text-xs text-muted-foreground">
                <span className="size-1.5 rounded-full bg-success" aria-hidden="true" />
                {session.level}
              </p>
              <h1
                id="open-play-detail-title"
                className="mt-1.5 break-words text-2xl leading-tight font-extrabold tracking-tight lg:text-3xl"
              >
                {session.title}
              </h1>
            </header>
            <div className="grid gap-2.5 sm:grid-cols-[minmax(0,.8fr)_minmax(0,1.2fr)]">
              <div className="min-w-0 rounded-xl border border-border bg-primary/5 p-3">
                <span className={infoLabel}>Môn thể thao</span>
                <strong className="mt-1 block break-words text-base">{session.sport.name}</strong>
                <span className="text-xs text-muted-foreground">{session.level}</span>
              </div>
              <div className="flex min-w-0 gap-2.5 rounded-xl border border-border bg-muted/45 p-3">
                <span className={infoIcon}>
                  <Clock className="size-4.5" aria-hidden="true" />
                </span>
                <div className="min-w-0">
                  <span className={infoLabel}>Khung giờ đã đặt</span>
                  <strong className="mt-1 block text-sm tabular-nums">
                    {dateText(session.startsAt)} · {timeText(session.startsAt)}–{timeText(session.endsAt)}
                  </strong>
                  <span className="text-xs text-muted-foreground">Giờ Việt Nam (UTC+7)</span>
                </div>
              </div>
              <div className="flex min-w-0 gap-2.5 rounded-xl border border-border bg-muted/30 p-3 sm:col-span-2">
                <span className={infoIcon}>
                  <MapPin className="size-4.5" aria-hidden="true" />
                </span>
                <div className="min-w-0 flex-1">
                  <span className={infoLabel}>Địa điểm chơi</span>
                  <Link
                    to={`/venues/${venue.id}`}
                    className="mt-1 block break-words text-sm font-bold hover:underline"
                  >
                    {venue.name} · {session.court.name}
                  </Link>
                  {address && (
                    <a
                      href={mapSearch}
                      target="_blank"
                      rel="noreferrer"
                      className="mt-2 inline-flex max-w-full items-baseline gap-1 break-words text-xs text-muted-foreground underline underline-offset-2"
                    >
                      <span className="min-w-0">{address}</span>
                      <ExternalLink className="size-3 shrink-0" aria-hidden="true" />
                    </a>
                  )}
                </div>
                {mapTarget && (
                  <a
                    href={directions}
                    target="_blank"
                    rel="noreferrer"
                    aria-label="Chỉ đường đến sân"
                    className="grid size-9 shrink-0 self-start place-items-center rounded-lg bg-foreground text-background hover:opacity-85 sm:self-end"
                  >
                    <Navigation className="size-4" aria-hidden="true" />
                  </a>
                )}
              </div>
            </div>
            {session.description && (
              <p className="text-sm leading-relaxed break-words whitespace-pre-wrap text-muted-foreground">
                {session.description}
              </p>
            )}
            {session.closedReason && (
              <p className="break-words text-sm text-muted-foreground">{session.closedReason}</p>
            )}
            <div>
              <div className="mb-2 flex flex-wrap items-center justify-between gap-2 text-xs">
                <strong className="inline-flex items-center gap-1.5">
                  <Users className="size-4" aria-hidden="true" />
                  {session.participantCount}/{session.maxPlayers} người
                </strong>
                {session.existingGroupSize != null && (
                  <span className="text-muted-foreground">
                    Nhóm có sẵn {session.existingGroupSize} (gồm chủ kèo)
                  </span>
                )}
              </div>
              <div
                role="progressbar"
                aria-label="Số chỗ đã dùng"
                aria-valuemin={0}
                aria-valuemax={session.maxPlayers}
                aria-valuenow={Math.min(session.participantCount, session.maxPlayers)}
                className="h-1 overflow-hidden rounded-full bg-muted"
              >
                <div
                  className="h-full rounded-full bg-[#91b956]"
                  style={{
                    width: `${Math.min(100, (session.participantCount / session.maxPlayers) * 100)}%`,
                  }}
                />
              </div>
            </div>
            <div className="flex items-center gap-2.5">
              <UserAvatar
                src={session.host.avatarUrl}
                name={session.host.name}
                className="size-9 rounded-full object-cover text-xs"
              />
              <div className="min-w-0">
                <span className="block text-xs text-muted-foreground">Chủ kèo</span>
                <strong className="break-words text-sm">{session.host.name}</strong>
              </div>
            </div>
            <div className="space-y-3 border-t border-dashed border-border pt-3">
              <div className="flex flex-wrap items-start justify-between gap-3">
                <div>
                  <span className="block text-xs text-muted-foreground">
                    {session.feePerPersonVnd == null ? "Chi phí ước tính" : "Phí tham gia"}
                  </span>
                  <strong className="mt-1 block text-sm">{feeLabel(session)}</strong>
                </div>
                <div className="flex flex-wrap items-end gap-2">
                  <Button
                    type="button"
                    variant="outline"
                    size="icon"
                    aria-label="Sao chép liên kết kèo"
                    onClick={copyLink}
                  >
                    <Copy className="size-4" aria-hidden="true" />
                  </Button>
                  {canEdit && (
                    <Button type="button" disabled={busy || loading} onClick={() => setEditing(true)}>
                      <Pencil className="size-4" aria-hidden="true" /> Chỉnh sửa kèo
                    </Button>
                  )}
                  {auth.isAuthenticated && !host && (
                    <Button
                      type="button"
                      variant={joined ? "outline" : "default"}
                      disabled={busy || loading || !(joined ? canLeave : canJoin)}
                      onClick={handleParticipationClick}
                    >
                      {busy ? "Đang xử lý…" : joined ? "Rời buổi chơi" : open ? "Tham gia" : status}
                    </Button>
                  )}
                  {!auth.isAuthenticated && open && (
                    <Button asChild>
                      <Link to="/login">Đăng nhập để tham gia</Link>
                    </Button>
                  )}
                </div>
              </div>
              <p className="flex items-center gap-1.5 text-xs text-muted-foreground">
                <CalendarDays className="size-3.5" aria-hidden="true" />
                Hạn tham gia: {dateText(session.joinDeadline)} {timeText(session.joinDeadline)} (giờ Việt Nam)
              </p>
              {joined && (
                <p className="text-xs text-muted-foreground">
                  {host
                    ? `Bạn là chủ kèo và đang giữ chỗ cho ${groupSize} người. Chủ kèo không thể rời kèo; hãy liên hệ quản trị viên nếu cần hủy.`
                    : `Bạn đã tham gia (${groupSize} người).`}
                </p>
              )}
              {joined && !host && !canLeave && leaveBlockedReason && (
                <p role="status" className="text-xs font-medium text-amber-700 dark:text-amber-300">
                  {leaveBlockedReason}
                </p>
              )}
            </div>
          </div>
        </article>
      )}
      {extraPlayers.length > 0 && (
        <section
          className="space-y-3 rounded-2xl border border-border bg-card p-4"
          aria-label="Người tham gia"
        >
          <details>
            <summary className="cursor-pointer text-sm font-semibold">
              Người tham gia ({extraPlayers.length})
            </summary>
            <ul className="mt-3 grid gap-2 sm:grid-cols-2">
              {extraPlayers.map((participant) => (
                <li
                  key={participant.id}
                  className="flex items-center gap-2 rounded-lg bg-muted/45 p-2 text-sm"
                >
                  <UserAvatar
                    src={participant.avatarUrl}
                    name={participant.name}
                    className="size-7 rounded-full object-cover text-xs"
                  />
                  <span className="min-w-0 break-words">{participant.name}</span>
                </li>
              ))}
            </ul>
          </details>
        </section>
      )}
      {editing && canEdit && (
        <OpenPlayEditDialog
          session={session}
          onClose={() => setEditing(false)}
          onSaved={editSaved}
          onConflict={reload}
        />
      )}
      {session && (
        <Dialog
          open={joinDialogOpen}
          onOpenChange={(next) => {
            if (!busy) setJoinDialogOpen(next);
          }}
        >
          <DialogContent className="sm:max-w-md">
            <DialogHeader>
              <DialogTitle>Xác nhận tham gia Open Play</DialogTitle>
              <DialogDescription>
                {session.title} · Còn {session.availableSlots} chỗ trống
              </DialogDescription>
            </DialogHeader>
            <form
              className="space-y-4"
              onSubmit={(event) => {
                event.preventDefault();
                executeParticipation(Number(joinQuantity));
              }}
            >
              <label className="grid gap-1.5 text-sm font-medium">
                Số người tham gia (từ 1 đến {session.availableSlots})
                <Input
                  type="number"
                  min={1}
                  max={session.availableSlots}
                  required
                  disabled={busy}
                  value={joinQuantity}
                  onChange={(event) => setJoinQuantity(event.target.value)}
                />
                <span className="text-xs font-normal text-muted-foreground">
                  Người đi cùng sẽ được giữ chỗ theo tài khoản của bạn. Nếu bạn rời kèo trước hạn chốt, toàn
                  bộ nhóm sẽ được trả chỗ.
                </span>
              </label>
              {(() => {
                const qty = Number(joinQuantity);
                const unitPrice = session.feePerPersonVnd ?? session.estimatedAmountPerPlayer ?? 0;
                const validQty = Number.isInteger(qty) && qty >= 1 && qty <= session.availableSlots;
                return (
                  <div className="rounded-lg bg-muted/60 p-3 text-sm">
                    <div className="flex items-center justify-between">
                      <span className="text-muted-foreground">Phí dự kiến / người</span>
                      <span className="font-mono font-semibold">{formatVND(unitPrice)}</span>
                    </div>
                    <div className="mt-1 flex items-center justify-between border-t border-border pt-2">
                      <span className="font-semibold">Tạm tính thu tại sân ({validQty ? qty : 0} người)</span>
                      <span className="font-mono text-base font-bold">
                        {formatVND(validQty ? unitPrice * qty : 0)}
                      </span>
                    </div>
                  </div>
                );
              })()}
              {error && (
                <p role="alert" className="text-xs text-destructive">
                  {error}
                </p>
              )}
              <div className="flex justify-end gap-2">
                <Button
                  type="button"
                  variant="outline"
                  disabled={busy}
                  onClick={() => setJoinDialogOpen(false)}
                >
                  Hủy
                </Button>
                <Button
                  type="submit"
                  disabled={
                    busy ||
                    !Number.isInteger(Number(joinQuantity)) ||
                    Number(joinQuantity) < 1 ||
                    Number(joinQuantity) > session.availableSlots
                  }
                >
                  {busy ? "Đang xử lý…" : "Xác nhận tham gia"}
                </Button>
              </div>
            </form>
          </DialogContent>
        </Dialog>
      )}
    </div>
  );
}
