import { Link, useSearchParams } from 'react-router-dom';
import { useState, useEffect, useMemo } from 'react';
import { Search, Filter, RotateCcw, Clock } from 'lucide-react';
import { Card, CardContent } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Button } from '@/components/ui/button';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import {
  apiError,
  getVenues,
  getCourts,
  getSports,
  formatVND,
  formatVenueTime,
  formatCourtType,
  getDefaultVenueImage,
  getDefaultCourtImage,
  getVenueActiveFacilityNames,
  cleanVenueDescription,
} from '@/services/venueService';
import { cn } from '@/services/utils';
import AddressFilters from '@/components/shared/AddressFilters';
import { AssistantPanel } from '@/user/components/assistant-panel';
import { getDistrict, getWard, sameLocation } from '@/services/venue-location';
import { distanceInKm, formatDistance, venuePosition } from '@/services/venue-map.mjs';
import { ScrollReveal } from '@/components/shared/ScrollReveal';
import { VenueAreaMap } from '../components/venue-area-map';
import { VenueLocationRow } from '../components/venue-location-row';
import { VenueRating } from '@/components/shared/venue-rating';

const normalizeSearch = (value = '') =>
  value
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .replace(/đ/g, 'd')
    .replace(/Đ/g, 'D')
    .toLowerCase()
    .trim();

export default function UserVenuesPage() {
  const [searchParams] = useSearchParams();
  const initialSport = searchParams.get('sport') || 'all';

  const [search, setSearch] = useState('');
  const [selectedSport, setSelectedSport] = useState(initialSport);
  const [selectedCity, setSelectedCity] = useState(() => searchParams.get('city') || 'all');
  const [selectedDistrict, setSelectedDistrict] = useState(() => searchParams.get('district') || 'all');
  const [selectedWard, setSelectedWard] = useState(() => searchParams.get('ward') || 'all');
  const [sortBy, setSortBy] = useState('name');
  const [viewMode, setViewMode] = useState('venue'); // 'venue' | 'court'
  const [nearby, setNearby] = useState(false);
  const [userPosition, setUserPosition] = useState(null);

  // Sử dụng dữ liệu thực từ Backend API
  const [venuesList, setVenuesList] = useState([]);
  const [courtsList, setCourtsList] = useState([]);
  const [sportsList, setSportsList] = useState([]);
  const [isLoading, setIsLoading] = useState(true);
  const [loadError, setLoadError] = useState('');
  const [page, setPage] = useState(1);
  const [revision, setRevision] = useState(0);

  useEffect(() => {
    let active = true;
    setIsLoading(true);
    setLoadError('');

    Promise.allSettled([getVenues(), getCourts(), getSports(true)])
      .then(([vRes, cRes, sRes]) => {
        if (!active) return;
        const failed = [vRes, cRes, sRes].find((result) => result.status === 'rejected');
        if (failed) throw failed.reason;

        // Dữ liệu thực: Cơ sở thể thao
        if (vRes.status === 'fulfilled' && Array.isArray(vRes.value)) {
          const apiVenues = vRes.value.map((v) => ({
            ...v,
            id: v.id,
            name: v.name,
            image: v.imageUrl || v.image || getDefaultVenueImage(),
            district: v.district || '',
            city: v.city || '',
            ward: v.ward || '',
            address:
              [v.address, v.ward, v.district, v.city].filter(Boolean).join(', ') || 'Chưa cập nhật địa chỉ',
            phone: v.phoneNumber || 'Chưa cập nhật',
            openTime: formatVenueTime(v.openTime),
            closeTime: formatVenueTime(v.closeTime),
            courtCount: v.totalCourts ?? 0,
            description: cleanVenueDescription(v.description),
            facilityList: getVenueActiveFacilityNames(v.id, v.description),
            rating: v.averageRating ?? null,
            reviewCount: v.publicReviewCount ?? 0,
          }));
          setVenuesList(apiVenues);
        } else {
          setVenuesList([]);
        }

        // Dữ liệu thực: Danh sách sân
        if (cRes.status === 'fulfilled') {
          const raw = Array.isArray(cRes.value) ? cRes.value : cRes.value?.items || [];
          const apiCourts = raw.map((c) => ({
            ...c,
            id: c.id,
            venueId: c.venueId,
            sportId: c.sportId,
            name: c.name,
            image: c.imageUrl || getDefaultCourtImage(),
            courtType: formatCourtType(c.courtType),
            capacity: c.capacity ? `${c.capacity} người` : 'Chưa cập nhật',
            minPrice: c.minPrice,
            rating: null,
            reviewCount: 0,
          }));
          setCourtsList(apiCourts);
        } else {
          setCourtsList([]);
        }

        // Dữ liệu thực: Danh sách môn thể thao
        if (sRes.status === 'fulfilled' && Array.isArray(sRes.value)) {
          const apiSports = sRes.value.map((s) => ({
            ...s,
            id: s.id,
            name: s.name,
            code: s.name.toLowerCase(),
          }));
          setSportsList(apiSports);
        } else {
          setSportsList([]);
        }
      })
      .catch((error) => {
        if (active) setLoadError(apiError(error));
      })
      .finally(() => {
        if (active) setIsLoading(false);
      });

    return () => {
      active = false;
    };
  }, [revision]);

  const matchesLocation = (venue) =>
    venue &&
    (selectedCity === 'all' || sameLocation(venue.city || venue.province, selectedCity)) &&
    (selectedDistrict === 'all' || sameLocation(getDistrict(venue), selectedDistrict)) &&
    (selectedWard === 'all' || sameLocation(getWard(venue), selectedWard));

  const matchesSearch = (venue, courtName = '') =>
    normalizeSearch(
      [courtName, venue?.name, venue?.address, venue?.district, venue?.city, getWard(venue)]
        .filter(Boolean)
        .join(' ')
    ).includes(normalizeSearch(search));

  // Lọc cơ sở
  const filteredVenues = venuesList.filter((v) => {
    if (!matchesLocation(v) || !matchesSearch(v)) return false;
    if (selectedSport !== 'all') {
      const venueCourts = courtsList.filter((c) => c.venueId === v.id);
      const hasSport = venueCourts.some((c) => {
        const s = sportsList.find((sp) => sp.id === c.sportId);
        return (
          s?.code === selectedSport ||
          s?.id === Number(selectedSport) ||
          s?.name?.toLowerCase() === selectedSport.toLowerCase()
        );
      });
      if (!hasSport) return false;
    }
    return true;
  });

  // Lọc sân
  const filteredCourts = courtsList.filter((c) => {
    const venue = venuesList.find((v) => v.id === c.venueId);
    if (!matchesLocation(venue) || !matchesSearch(venue, c.name)) {
      return false;
    }
    if (selectedSport !== 'all') {
      const s = sportsList.find((sp) => sp.id === c.sportId);
      if (
        s?.code !== selectedSport &&
        s?.id !== Number(selectedSport) &&
        s?.name?.toLowerCase() !== selectedSport.toLowerCase()
      )
        return false;
    }
    return true;
  });

  const byDistance = nearby && Boolean(userPosition);
  const distances = useMemo(
    () =>
      new Map(
        byDistance
          ? venuesList.map((venue) => [venue.id, distanceInKm(userPosition, venuePosition(venue))])
          : []
      ),
    [byDistance, userPosition, venuesList]
  );
  const compareDefault = (left, right) =>
    sortBy === 'price'
      ? (left.minPrice ?? Infinity) - (right.minPrice ?? Infinity)
      : sortBy === 'name_desc'
        ? right.name.localeCompare(left.name, 'vi')
        : left.name.localeCompare(right.name, 'vi');
  const compare = (left, right) => {
    const first = distances.get(left.venueId ?? left.id) ?? Infinity;
    const second = distances.get(right.venueId ?? right.id) ?? Infinity;
    return first === second ? compareDefault(left, right) : first - second;
  };
  filteredVenues.forEach((venue) => {
    const prices = courtsList
      .filter((court) => court.venueId === venue.id && court.minPrice != null)
      .map((court) => court.minPrice);
    venue.minPrice = prices.length ? Math.min(...prices) : null;
  });
  filteredVenues.sort(compare);
  filteredCourts.sort(compare);
  const totalPages = Math.max(
    1,
    Math.ceil((viewMode === 'venue' ? filteredVenues.length : filteredCourts.length) / 12)
  );
  const currentPage = Math.min(page, totalPages);
  useEffect(
    () => setPage(1),
    [
      search,
      selectedSport,
      selectedCity,
      selectedDistrict,
      selectedWard,
      sortBy,
      viewMode,
      nearby,
      userPosition,
    ]
  );

  function changeNearby(enabled) {
    setNearby(enabled);
    if (!enabled) setUserPosition(null);
  }

  const resetFilters = () => {
    setSearch('');
    setSelectedSport('all');
    setSelectedCity('all');
    setSelectedDistrict('all');
    setSelectedWard('all');
    changeNearby(false);
  };

  return (
    <div className="py-8 bg-background">
      {loadError && (
        <p role="alert" className="p-4">
          {loadError} <Button onClick={() => setRevision((value) => value + 1)}>Thử lại</Button>
        </p>
      )}
      <div className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8 space-y-6">
        {/* Title Header with ScrollReveal */}
        <ScrollReveal animation="fade-down" duration={600}>
          <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-4 border-b border-border pb-6">
            <div>
              <div className="inline-flex items-center gap-2 rounded-full border border-border bg-card px-3 py-0.5 text-[11px] font-bold uppercase tracking-wider text-muted-foreground mb-2">
                KHÁM PHÁ CÁC CƠ SỞ THỂ THAO
              </div>
              <h1 className="text-2xl font-extrabold tracking-tight text-foreground sm:text-3xl">
                {viewMode === 'venue' ? 'Tìm nơi cho trận đấu tiếp theo.' : 'Sân phù hợp với bạn.'}
              </h1>
            </div>

            <div className="flex flex-wrap items-center gap-2">
              {/* View Mode Toggle: Danh sách cơ sở / Danh sách sân */}
              <div className="flex rounded-full bg-muted p-1 border border-border">
                <button
                  onClick={() => setViewMode('venue')}
                  className={cn(
                    'px-3.5 py-1.5 rounded-full text-xs font-bold transition-all cursor-pointer',
                    viewMode === 'venue'
                      ? 'bg-foreground text-background shadow-xs'
                      : 'text-muted-foreground hover:text-foreground'
                  )}
                >
                  Cơ sở
                </button>
                <button
                  onClick={() => setViewMode('court')}
                  className={cn(
                    'px-3.5 py-1.5 rounded-full text-xs font-bold transition-all cursor-pointer',
                    viewMode === 'court'
                      ? 'bg-foreground text-background shadow-xs'
                      : 'text-muted-foreground hover:text-foreground'
                  )}
                >
                  Danh sách sân
                </button>
              </div>

              {/* Search Input */}
              <div className="relative w-64">
                <Input
                  placeholder="Tên sân, địa chỉ, quận..."
                  aria-label="Tìm sân theo tên hoặc địa chỉ"
                  value={search}
                  onChange={(e) => setSearch(e.target.value)}
                  className="bg-card text-xs pr-8 rounded-full border-border"
                />
                <Search className="absolute right-3 top-1/2 -translate-y-1/2 size-3.5 text-muted-foreground" />
              </div>
              <Button
                size="sm"
                className="font-bold rounded-full bg-foreground text-background hover:bg-foreground/90"
              >
                Tìm kiếm
              </Button>
            </div>
          </div>
        </ScrollReveal>

        <AssistantPanel scope="venue" />

        {/* Main Grid: Filter Sidebar + Content */}
        <div className="grid grid-cols-1 lg:grid-cols-4 gap-8">
          {/* Left Sidebar Filter */}
          <div className="lg:col-span-1 space-y-6">
            <ScrollReveal animation="fade-right" duration={650}>
              <Card className="rounded-2xl border-border bg-card shadow-xs">
                <CardContent className="p-6 space-y-6">
                  <div className="flex items-center justify-between">
                    <h3 className="font-bold text-sm text-foreground flex items-center gap-2">
                      <Filter className="size-4 text-foreground" /> Bộ lọc
                    </h3>
                    <button
                      onClick={resetFilters}
                      className="text-[11px] text-muted-foreground hover:text-foreground flex items-center gap-1 cursor-pointer"
                    >
                      <RotateCcw className="size-3" /> Xóa lọc
                    </button>
                  </div>

                  <AddressFilters
                    city={selectedCity}
                    district={selectedDistrict}
                    ward={selectedWard}
                    onCityChange={setSelectedCity}
                    onDistrictChange={setSelectedDistrict}
                    onWardChange={setSelectedWard}
                  />

                  {/* Môn thể thao (Radio list) */}
                  <div className="space-y-3 pt-3 border-t border-border">
                    <label className="text-xs font-bold text-foreground uppercase tracking-wider block">
                      Môn thể thao
                    </label>
                    <div className="space-y-2">
                      <label className="flex items-center gap-2 text-xs font-medium cursor-pointer">
                        <input
                          type="radio"
                          name="sportFilter"
                          checked={selectedSport === 'all'}
                          onChange={() => setSelectedSport('all')}
                          className="accent-foreground"
                        />
                        Tất cả môn
                      </label>
                      {sportsList.map((s) => (
                        <label
                          key={s.id}
                          className="flex items-center gap-2 text-xs font-medium cursor-pointer"
                        >
                          <input
                            type="radio"
                            name="sportFilter"
                            checked={selectedSport === s.code || selectedSport === String(s.id)}
                            onChange={() => setSelectedSport(s.code || String(s.id))}
                            className="accent-foreground"
                          />
                          {s.name}
                        </label>
                      ))}
                    </div>
                  </div>

                  <div className="space-y-2 border-t border-border pt-4">
                    <label className="text-xs font-bold text-foreground block">Sắp xếp</label>
                    <Select
                      value={byDistance ? 'distance' : sortBy}
                      disabled={byDistance}
                      onValueChange={setSortBy}
                    >
                      <SelectTrigger className="w-full bg-background text-xs rounded-xl border-border">
                        <SelectValue>{byDistance ? 'Khoảng cách gần nhất' : undefined}</SelectValue>
                      </SelectTrigger>
                      <SelectContent className="rounded-xl border-border">
                        {byDistance && <SelectItem value="distance">Khoảng cách gần nhất</SelectItem>}
                        <SelectItem value="name">Tên A - Z</SelectItem>
                        <SelectItem value="name_desc">Tên Z - A</SelectItem>
                        <SelectItem value="price">Giá tăng dần</SelectItem>
                      </SelectContent>
                    </Select>
                  </div>

                  <div className="border-t border-border pt-4">
                    <label className="flex items-center gap-2 rounded-xl border border-border bg-background px-3 py-3 text-xs font-semibold cursor-pointer hover:border-primary/40">
                      <input
                        type="checkbox"
                        checked={nearby}
                        onChange={(event) => changeNearby(event.target.checked)}
                        className="size-4 accent-primary"
                      />
                      Gần bạn
                    </label>
                  </div>
                </CardContent>
              </Card>
            </ScrollReveal>
          </div>

          {/* Right Content */}
          <div className="lg:col-span-3 space-y-6">
            <VenueAreaMap
              venues={venuesList}
              loading={isLoading}
              error={loadError}
              nearby={nearby}
              onNearbyChange={changeNearby}
              onUserPositionChange={setUserPosition}
              area={{ city: selectedCity, district: selectedDistrict, ward: selectedWard }}
            />
            <ScrollReveal animation="fade-up" duration={500}>
              <div className="flex items-center justify-between text-xs text-muted-foreground">
                <span className="font-semibold text-foreground">
                  {viewMode === 'venue'
                    ? `${filteredVenues.length} cơ sở phù hợp`
                    : `${filteredCourts.length} sân phù hợp`}
                </span>
              </div>
            </ScrollReveal>

            {/* Loading state */}
            {isLoading && (
              <div className="text-center py-16 text-muted-foreground text-sm">
                Đang nạp dữ liệu cơ sở thể thao...
              </div>
            )}

            {/* Empty state */}
            {!isLoading && !loadError && viewMode === 'venue' && filteredVenues.length === 0 && (
              <div className="text-center py-16 text-muted-foreground text-sm">
                Không tìm thấy cơ sở nào phù hợp với bộ lọc hiện tại.
              </div>
            )}

            {!isLoading && !loadError && viewMode === 'court' && filteredCourts.length === 0 && (
              <div className="text-center py-16 text-muted-foreground text-sm">
                Không tìm thấy sân nào phù hợp với bộ lọc hiện tại.
              </div>
            )}

            {/* VIEW MODE: DANH SÁCH CƠ SỞ */}
            {!isLoading && !loadError && viewMode === 'venue' && (
              <div className="grid grid-cols-1 md:grid-cols-3 gap-6">
                {filteredVenues.slice((currentPage - 1) * 12, currentPage * 12).map((venue, idx) => (
                  <ScrollReveal key={venue.id} animation="fade-up" delay={idx * 60} duration={550}>
                    <Card className="group overflow-hidden rounded-2xl border-border bg-card shadow-xs hover:shadow-md hover:border-foreground/30 transition-all duration-300 hover:-translate-y-1">
                      <Link
                        to={`/venues/${venue.id}`}
                        className="relative block aspect-[16/10] overflow-hidden bg-muted"
                      >
                        <img
                          src={venue.image}
                          alt={venue.name}
                          className="size-full object-cover transition-transform duration-500 group-hover:scale-105"
                          onError={(e) => {
                            if (!e.currentTarget.src.endsWith(getDefaultVenueImage()))
                              e.currentTarget.src = getDefaultVenueImage();
                          }}
                        />
                        <div className="absolute top-3 left-3 bg-black/70 backdrop-blur-md rounded-full px-2.5 py-0.5 text-[10px] font-bold text-white border border-white/20">
                          PLAY MOVE BELONG
                        </div>
                      </Link>
                      <CardContent className="p-4 space-y-2">
                        <Link
                          to={`/venues/${venue.id}`}
                          className="font-bold text-base hover:underline block truncate"
                        >
                          {venue.name}
                        </Link>
                        <VenueRating
                          averageRating={venue.averageRating}
                          publicReviewCount={venue.publicReviewCount}
                        />
                        <VenueLocationRow
                          location={venue.district || venue.city || 'Việt Nam'}
                          distanceLabel={formatDistance(distances.get(venue.id))}
                        />
                        <p className="text-xs text-muted-foreground flex items-center gap-1">
                          <Clock className="size-3.5 shrink-0 text-muted-foreground" />
                          {venue.openTime && venue.closeTime
                            ? `${venue.openTime} – ${venue.closeTime}`
                            : 'Chưa cập nhật giờ mở cửa'}
                        </p>
                        <Link
                          to={`/venues/${venue.id}`}
                          className="inline-flex items-center gap-1 text-xs font-bold text-foreground hover:underline pt-2"
                        >
                          Xem cơ sở →
                        </Link>
                      </CardContent>
                    </Card>
                  </ScrollReveal>
                ))}
              </div>
            )}

            {/* VIEW MODE: DANH SÁCH SÂN */}
            {!isLoading && !loadError && viewMode === 'court' && (
              <div className="space-y-4">
                {filteredCourts.slice((currentPage - 1) * 12, currentPage * 12).map((court, idx) => {
                  const venue = venuesList.find((v) => v.id === court.venueId);
                  const sport = sportsList.find((s) => s.id === court.sportId);
                  const distance = distances.get(court.venueId);
                  return (
                    <ScrollReveal key={court.id} animation="fade-up" delay={idx * 60} duration={550}>
                      <Card className="rounded-2xl border-border bg-card shadow-xs hover:shadow-md transition-all overflow-hidden hover:-translate-y-0.5">
                        <CardContent className="p-4 flex flex-col sm:flex-row items-center justify-between gap-4">
                          <div className="flex w-full min-w-0 items-center gap-4 sm:w-auto sm:flex-1">
                            <div className="size-20 rounded-xl overflow-hidden shrink-0 bg-muted border">
                              <img
                                src={court.image}
                                alt={court.name}
                                className="size-full object-cover"
                                onError={(e) => {
                                  if (!e.currentTarget.src.endsWith(getDefaultCourtImage()))
                                    e.currentTarget.src = getDefaultCourtImage();
                                }}
                              />
                            </div>
                            <div className="min-w-0 space-y-1">
                              <h4 className="font-bold text-base text-foreground">{court.name}</h4>
                              <p className="text-xs text-muted-foreground flex items-center gap-2">
                                <span>🏸 {sport?.name || 'Thể thao'}</span>
                                <span>• {court.courtType}</span>
                                <span>• {court.capacity}</span>
                              </p>
                              {venue && (
                                <VenueLocationRow
                                  location={venue.address}
                                  distanceLabel={formatDistance(distance)}
                                />
                              )}
                              {venue && (
                                <p className="text-xs text-muted-foreground flex items-center gap-1">
                                  <Clock className="size-3 text-muted-foreground" />
                                  {venue.openTime && venue.closeTime
                                    ? `${venue.openTime} – ${venue.closeTime}`
                                    : 'Chưa cập nhật giờ mở cửa'}
                                </p>
                              )}
                            </div>
                          </div>
                          <div className="flex items-center justify-between sm:justify-end gap-4 w-full sm:w-auto border-t sm:border-t-0 pt-3 sm:pt-0">
                            <div className="text-left sm:text-right">
                              <span className="text-[10px] text-muted-foreground block uppercase font-bold">
                                Giá thuê
                              </span>
                              <span className="font-mono text-sm font-extrabold text-foreground">
                                {court.minPrice == null
                                  ? 'Chưa có bảng giá'
                                  : `${formatVND(court.minPrice)}/khung giờ`}
                              </span>
                            </div>
                            <Button
                              asChild
                              size="sm"
                              className="font-bold rounded-full bg-foreground text-background hover:bg-foreground/90"
                            >
                              <Link to={`/court-booking/${court.id}`}>Đặt sân ngay →</Link>
                            </Button>
                          </div>
                        </CardContent>
                      </Card>
                    </ScrollReveal>
                  );
                })}
              </div>
            )}
            {!isLoading && !loadError && (
              <nav
                aria-label="Phân trang danh sách sân và cơ sở"
                className="flex items-center justify-center gap-3 pt-4"
              >
                <Button disabled={currentPage <= 1} onClick={() => setPage(currentPage - 1)}>
                  Trước
                </Button>
                <span>
                  Trang {currentPage} / {totalPages}
                </span>
                <Button disabled={currentPage >= totalPages} onClick={() => setPage(currentPage + 1)}>
                  Sau
                </Button>
              </nav>
            )}
          </div>
        </div>
      </div>
    </div>
  );
}
