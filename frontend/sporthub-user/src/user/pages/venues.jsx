import { Link, useSearchParams } from 'react-router-dom';
import { useState } from 'react';
import { Search, MapPin, Star, Filter, ChevronRight, RotateCcw } from 'lucide-react';
import { Card, CardContent } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Button } from '@/components/ui/button';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { venues, courts, sports } from '@/services/mock-data';
import { cn } from '@/services/utils';
import AddressFilters from '@/components/shared/AddressFilters';
import { getDistrict, getWard, sameLocation } from '@/services/venue-location';
import { ScrollReveal } from '@/components/shared/ScrollReveal';

const normalizeSearch = (value = '') => value.normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/đ/g, 'd').replace(/Đ/g, 'D').toLowerCase().trim();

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

  const matchesLocation = (venue) => venue &&
    (selectedCity === 'all' || sameLocation(venue.city || venue.province, selectedCity)) &&
    (selectedDistrict === 'all' || sameLocation(getDistrict(venue), selectedDistrict)) &&
    (selectedWard === 'all' || sameLocation(getWard(venue), selectedWard));
  const matchesSearch = (venue, courtName = '') => normalizeSearch([
    courtName, venue.name, venue.address, venue.district, venue.city, getWard(venue),
  ].filter(Boolean).join(' ')).includes(normalizeSearch(search));

  // Filter venues
  const filteredVenues = venues.filter((v) => {
    if (!matchesLocation(v) || !matchesSearch(v)) return false;
    if (selectedSport !== 'all') {
      const venueCourts = courts.filter((c) => c.venueId === v.id);
      const hasSport = venueCourts.some((c) => {
        const s = sports.find((sp) => sp.id === c.sportId);
        return s?.code === selectedSport;
      });
      if (!hasSport) return false;
    }
    return true;
  });

  // Filter courts
  const filteredCourts = courts.filter((c) => {
    const venue = venues.find((v) => v.id === c.venueId);
    if (!matchesLocation(venue) || !matchesSearch(venue, c.name)) {
      return false;
    }
    if (selectedSport !== 'all') {
      const s = sports.find((sp) => sp.id === c.sportId);
      if (s?.code !== selectedSport) return false;
    }
    return true;
  });

  const resetFilters = () => {
    setSearch('');
    setSelectedSport('all');
    setSelectedCity('all');
    setSelectedDistrict('all');
    setSelectedWard('all');
  };

  return (
    <div className="py-8 bg-background">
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
                    viewMode === 'venue' ? 'bg-foreground text-background shadow-xs' : 'text-muted-foreground hover:text-foreground'
                  )}
                >
                  Cơ sở
                </button>
                <button
                  onClick={() => setViewMode('court')}
                  className={cn(
                    'px-3.5 py-1.5 rounded-full text-xs font-bold transition-all cursor-pointer',
                    viewMode === 'court' ? 'bg-foreground text-background shadow-xs' : 'text-muted-foreground hover:text-foreground'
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
              <Button size="sm" className="font-bold rounded-full bg-foreground text-background hover:bg-foreground/90">
                Tìm kiếm
              </Button>
            </div>
          </div>
        </ScrollReveal>

        {/* Main Grid: Filter Sidebar + Content */}
        <div className="grid grid-cols-1 lg:grid-cols-4 gap-8">
          {/* Left Sidebar Filter with ScrollReveal */}
          <div className="lg:col-span-1 space-y-6">
            <ScrollReveal animation="fade-right" duration={650}>
              <Card className="rounded-2xl border-border bg-card shadow-xs">
                <CardContent className="p-6 space-y-6">
                  <div className="flex items-center justify-between">
                    <h3 className="font-bold text-sm text-foreground flex items-center gap-2">
                      <Filter className="size-4 text-foreground" /> Bộ lọc
                    </h3>
                    <button onClick={resetFilters} className="text-[11px] text-muted-foreground hover:text-foreground flex items-center gap-1 cursor-pointer">
                      <RotateCcw className="size-3" /> Xóa lọc
                    </button>
                  </div>

                  <AddressFilters city={selectedCity} district={selectedDistrict} ward={selectedWard}
                    onCityChange={setSelectedCity} onDistrictChange={setSelectedDistrict} onWardChange={setSelectedWard} />
                  <p className="text-[11px] text-muted-foreground">
                    Địa chỉ toàn quốc · Dữ liệu 3 cấp hành chính.
                  </p>

                  {/* Môn thể thao (Radio list) */}
                  <div className="space-y-3 pt-3 border-t border-border">
                    <label className="text-xs font-bold text-foreground uppercase tracking-wider block">Môn thể thao</label>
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
                      {sports.map((s) => (
                        <label key={s.id} className="flex items-center gap-2 text-xs font-medium cursor-pointer">
                          <input
                            type="radio"
                            name="sportFilter"
                            checked={selectedSport === s.code}
                            onChange={() => setSelectedSport(s.code)}
                            className="accent-foreground"
                          />
                          {s.name}
                        </label>
                      ))}
                    </div>
                  </div>
                </CardContent>
              </Card>
            </ScrollReveal>
          </div>

          {/* Right Content */}
          <div className="lg:col-span-3 space-y-6">
            <ScrollReveal animation="fade-up" duration={500}>
              <div className="flex items-center justify-between text-xs text-muted-foreground">
                <span className="font-semibold text-foreground">
                  {viewMode === 'venue' ? `${filteredVenues.length} cơ sở phù hợp` : `${filteredCourts.length} sân phù hợp`}
                </span>
                <div className="flex items-center gap-2">
                  <span>Sắp xếp:</span>
                  <Select value={sortBy} onValueChange={setSortBy}>
                    <SelectTrigger className="w-36 bg-card text-xs rounded-full border-border">
                      <SelectValue />
                    </SelectTrigger>
                    <SelectContent className="rounded-xl border-border">
                      <SelectItem value="name">Tên A - Z</SelectItem>
                      <SelectItem value="rating">Đánh giá cao</SelectItem>
                      <SelectItem value="price">Giá tăng dần</SelectItem>
                    </SelectContent>
                  </Select>
                </div>
              </div>
            </ScrollReveal>

            {/* VIEW MODE: DANH SÁCH CƠ SỞ (Scroll-down reveal) */}
            {viewMode === 'venue' && (
              <div className="grid grid-cols-1 md:grid-cols-3 gap-6">
                {filteredVenues.map((venue, idx) => (
                  <ScrollReveal
                    key={venue.id}
                    animation="fade-up"
                    delay={idx * 60}
                    duration={550}
                  >
                    <Card className="group overflow-hidden rounded-2xl border-border bg-card shadow-xs hover:shadow-md hover:border-foreground/30 transition-all duration-300 hover:-translate-y-1">
                      <Link to={`/venues/${venue.id}`} className="relative block aspect-[16/10] overflow-hidden bg-muted">
                        <img src={venue.image} alt={venue.name} className="size-full object-cover transition-transform duration-500 group-hover:scale-108" />
                        <div className="absolute top-3 left-3 bg-black/70 backdrop-blur-md rounded-full px-2.5 py-0.5 text-[10px] font-bold text-white border border-white/20">
                          PLAY MOVE BELONG
                        </div>
                      </Link>
                      <CardContent className="p-4 space-y-2">
                        <Link to={`/venues/${venue.id}`} className="font-bold text-base hover:underline block truncate">
                          {venue.name}
                        </Link>
                        <p className="text-xs text-muted-foreground flex items-center gap-1">
                          <MapPin className="size-3.5 shrink-0 text-muted-foreground" /> {venue.district}
                        </p>
                        <Link to={`/venues/${venue.id}`} className="inline-flex items-center gap-1 text-xs font-bold text-foreground hover:underline pt-2">
                          Xem cơ sở →
                        </Link>
                      </CardContent>
                    </Card>
                  </ScrollReveal>
                ))}
              </div>
            )}

            {/* VIEW MODE: DANH SÁCH SÂN (Scroll-down reveal) */}
            {viewMode === 'court' && (
              <div className="space-y-4">
                {filteredCourts.map((court, idx) => {
                  const venue = venues.find((v) => v.id === court.venueId);
                  return (
                    <ScrollReveal
                      key={court.id}
                      animation="fade-up"
                      delay={idx * 60}
                      duration={550}
                    >
                      <Card className="rounded-2xl border-border bg-card shadow-xs hover:shadow-md transition-all overflow-hidden hover:-translate-y-0.5">
                        <CardContent className="p-4 flex flex-col sm:flex-row items-center justify-between gap-4">
                          <div className="flex items-center gap-4 w-full sm:w-auto">
                            <img src={court.image} alt={court.name} className="size-20 rounded-xl object-cover shrink-0 border border-border" />
                            <div className="space-y-1">
                              <h3 className="font-bold text-base text-foreground">{court.name}</h3>
                              <p className="text-xs text-muted-foreground flex items-center gap-1">
                                <MapPin className="size-3.5 text-muted-foreground shrink-0" /> {venue?.name} · {venue?.district}
                              </p>
                              <div className="flex items-center gap-2 text-xs text-foreground font-semibold">
                                ★ 4.8 <span className="text-muted-foreground font-normal">(120 đánh giá)</span>
                              </div>
                            </div>
                          </div>

                          <div className="flex sm:flex-col items-center sm:items-end justify-between w-full sm:w-auto gap-2 border-t sm:border-t-0 pt-3 sm:pt-0 border-border">
                            <span className="text-xs text-muted-foreground">Từ <strong className="text-foreground font-mono text-base block sm:inline">80.000đ/giờ</strong></span>
                            <Button asChild size="sm" className="font-bold px-5 rounded-full bg-foreground text-background hover:bg-foreground/90">
                              <Link to={`/court-booking/${court.id}`}>Xem sân</Link>
                            </Button>
                          </div>
                        </CardContent>
                      </Card>
                    </ScrollReveal>
                  );
                })}
              </div>
            )}

            {/* Pagination Controls */}
            <ScrollReveal animation="fade-up" delay={120} duration={500}>
              <div className="flex items-center justify-center gap-2 pt-6">
                <Button size="sm" variant="outline" className="size-8 p-0 rounded-full" disabled>&lt;</Button>
                <Button size="sm" className="size-8 p-0 font-bold rounded-full bg-foreground text-background hover:bg-foreground/90">1</Button>
                <Button size="sm" variant="outline" className="size-8 p-0 rounded-full">2</Button>
                <Button size="sm" variant="outline" className="size-8 p-0 rounded-full">3</Button>
                <Button size="sm" variant="outline" className="size-8 p-0 rounded-full">&gt;</Button>
              </div>
            </ScrollReveal>
          </div>
        </div>
      </div>
    </div>
  );
}
