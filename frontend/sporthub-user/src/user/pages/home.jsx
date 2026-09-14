import { Link, useNavigate } from 'react-router-dom';
import { useState } from 'react';
import { Search, MapPin, Calendar, ArrowRight, Star } from 'lucide-react';
import { Card, CardContent } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { sports, venues } from '@/services/mock-data';
import { cn } from '@/services/utils';

export default function UserHomePage() {
  const navigate = useNavigate();
  const [selectedSport, setSelectedSport] = useState('all');
  const [selectedCity, setSelectedCity] = useState('hcm');
  const [selectedDate, setSelectedDate] = useState('');
  const [activeCategory, setActiveCategory] = useState('all');

  const featuredVenues = venues.slice(0, 3);

  const handleSearch = () => {
    navigate('/venues?sport=' + selectedSport);
  };

  return (
    <div className="space-y-12 pb-12">
      {/* Hero Section (Matching Image Exact Design) */}
      <section className="relative overflow-hidden bg-card border-b border-border py-12 lg:py-16">
        {/* Background Image Container with Soft Left Gradient Fade */}
        <div className="absolute right-0 top-0 bottom-0 w-full lg:w-[60%] pointer-events-none">
          <img
            src="/images/venue-tennis.png"
            alt="SportHub Tennis Court"
            className="size-full object-cover object-right"
          />
          {/* Gradient mask to smoothly merge white left side into court photo right side */}
          <div className="absolute inset-0 bg-gradient-to-r from-card via-card/75 to-transparent dark:from-[#0f1115] dark:via-[#0f1115]/80" />
          
          {/* Cursive overlay text top-right */}
          <div className="absolute top-8 right-12 hidden sm:block text-right">
            <p className="font-serif italic text-3xl sm:text-4xl text-white drop-shadow-md leading-none font-bold">
              Good Players
            </p>
            <p className="font-serif italic text-2xl sm:text-3xl text-white/90 drop-shadow-md leading-tight">
              Brighter People
            </p>
          </div>

          {/* Tag text bottom-right */}
          <div className="absolute bottom-6 right-8 hidden sm:block text-right">
            <p className="text-[11px] font-extrabold tracking-widest text-white/90 uppercase drop-shadow">
              A HEALTHIER HAPPIER YOU
            </p>
          </div>
        </div>

        {/* Content Container */}
        <div className="relative mx-auto max-w-7xl px-4 sm:px-6 lg:px-8 z-10">
          <div className="max-w-2xl space-y-4">
            <span className="text-[11px] font-extrabold tracking-wider text-muted-foreground uppercase">
              THỂ THAO KẾT NỐI MỌI NGƯỜI
            </span>
            <h1 className="text-4xl sm:text-5xl lg:text-6xl font-black tracking-tight text-foreground leading-[1.1]">
              Chơi hết mình.<br />
              <span className="text-foreground">Mọi lúc. Mọi nơi.</span>
            </h1>
            <p className="text-sm sm:text-base text-muted-foreground max-w-xl leading-relaxed">
              Khám phá hàng trăm sân thể thao chất lượng trên toàn quốc. Đặt sân dễ dàng, nhanh chóng, và sẵn sàng cho những trận đấu tuyệt vời.
            </p>

            {/* Search Floating Box */}
            <div className="mt-8 bg-card/95 dark:bg-card/95 backdrop-blur-md border border-border/80 rounded-2xl p-2.5 shadow-xl grid grid-cols-1 sm:grid-cols-12 gap-2 items-center max-w-2xl">
              {/* 1. Môn thể thao */}
              <div className="sm:col-span-4 flex items-center gap-2.5 px-3 py-2 border-b sm:border-b-0 sm:border-r border-border/60">
                <div className="flex size-8 items-center justify-center rounded-full bg-muted text-foreground text-sm shrink-0">
                  ⚽
                </div>
                <div className="flex-1 min-w-0">
                  <label className="text-[10px] font-semibold text-muted-foreground block uppercase">Môn thể thao</label>
                  <Select value={selectedSport} onValueChange={setSelectedSport}>
                    <SelectTrigger className="border-0 p-0 h-auto text-xs font-bold shadow-none focus:ring-0 text-foreground">
                      <SelectValue placeholder="Tất cả môn" />
                    </SelectTrigger>
                    <SelectContent>
                      <SelectItem value="all">Tất cả môn</SelectItem>
                      {sports.map((s) => (
                        <SelectItem key={s.id} value={s.code}>{s.name}</SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                </div>
              </div>

              {/* 2. Khu vực */}
              <div className="sm:col-span-4 flex items-center gap-2.5 px-3 py-2 border-b sm:border-b-0 sm:border-r border-border/60">
                <div className="flex size-8 items-center justify-center rounded-full bg-muted text-primary text-sm shrink-0">
                  <MapPin className="size-4" />
                </div>
                <div className="flex-1 min-w-0">
                  <label className="text-[10px] font-semibold text-muted-foreground block uppercase">Khu vực</label>
                  <Select value={selectedCity} onValueChange={setSelectedCity}>
                    <SelectTrigger className="border-0 p-0 h-auto text-xs font-bold shadow-none focus:ring-0 text-foreground">
                      <SelectValue placeholder="TP. Hồ Chí Minh" />
                    </SelectTrigger>
                    <SelectContent>
                      <SelectItem value="hcm">TP. Hồ Chí Minh</SelectItem>
                      <SelectItem value="hn">Hà Nội</SelectItem>
                      <SelectItem value="dn">Đà Nẵng</SelectItem>
                    </SelectContent>
                  </Select>
                </div>
              </div>

              {/* 3. Ngày chơi */}
              <div className="sm:col-span-4 flex items-center gap-2 px-2 py-1">
                <div className="flex-1 flex items-center gap-2 px-2 py-1">
                  <div className="flex size-8 items-center justify-center rounded-full bg-muted text-primary text-sm shrink-0">
                    <Calendar className="size-4" />
                  </div>
                  <div className="flex-1 min-w-0">
                    <label className="text-[10px] font-semibold text-muted-foreground block uppercase">Ngày chơi</label>
                    <input
                      type="date"
                      className="w-full border-0 bg-transparent p-0 text-xs font-bold focus:outline-none text-foreground"
                      value={selectedDate}
                      onChange={(e) => setSelectedDate(e.target.value)}
                    />
                  </div>
                </div>

                <Button
                  onClick={handleSearch}
                  className="bg-primary hover:bg-primary/90 text-primary-foreground font-bold rounded-xl px-5 h-10 shadow-md shrink-0 cursor-pointer"
                >
                  Tìm sân
                </Button>
              </div>
            </div>

            {/* Sport Pills Category Bar */}
            <div className="pt-4 flex flex-wrap items-center gap-2">
              <button
                onClick={() => { setActiveCategory('all'); setSelectedSport('all'); }}
                className={cn(
                  'flex items-center gap-2 px-4 py-2 rounded-full text-xs font-bold transition-all cursor-pointer shadow-sm',
                  activeCategory === 'all'
                    ? 'bg-primary text-primary-foreground'
                    : 'bg-card hover:bg-muted text-foreground border border-border'
                )}
              >
                <span>🌐</span> Tất cả
              </button>
              <button
                onClick={() => { setActiveCategory('badminton'); setSelectedSport('badminton'); }}
                className={cn(
                  'flex items-center gap-2 px-4 py-2 rounded-full text-xs font-bold transition-all cursor-pointer shadow-sm',
                  activeCategory === 'badminton'
                    ? 'bg-primary text-primary-foreground'
                    : 'bg-card hover:bg-muted text-foreground border border-border'
                )}
              >
                <span>🏸</span> Cầu lông
              </button>
              <button
                onClick={() => { setActiveCategory('football'); setSelectedSport('football'); }}
                className={cn(
                  'flex items-center gap-2 px-4 py-2 rounded-full text-xs font-bold transition-all cursor-pointer shadow-sm',
                  activeCategory === 'football'
                    ? 'bg-primary text-primary-foreground'
                    : 'bg-card hover:bg-muted text-foreground border border-border'
                )}
              >
                <span>⚽</span> Bóng đá
              </button>
              <button
                onClick={() => { setActiveCategory('tennis'); setSelectedSport('tennis'); }}
                className={cn(
                  'flex items-center gap-2 px-4 py-2 rounded-full text-xs font-bold transition-all cursor-pointer shadow-sm',
                  activeCategory === 'tennis'
                    ? 'bg-primary text-primary-foreground'
                    : 'bg-card hover:bg-muted text-foreground border border-border'
                )}
              >
                <span>🎾</span> Tennis
              </button>
              <button
                onClick={() => { setActiveCategory('pickleball'); setSelectedSport('pickleball'); }}
                className={cn(
                  'flex items-center gap-2 px-4 py-2 rounded-full text-xs font-bold transition-all cursor-pointer shadow-sm',
                  activeCategory === 'pickleball'
                    ? 'bg-primary text-primary-foreground'
                    : 'bg-card hover:bg-muted text-foreground border border-border'
                )}
              >
                <span>🏓</span> Pickleball
              </button>
            </div>

          </div>
        </div>
      </section>

      {/* Cơ sở nổi bật Section */}
      <section className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8">
        <div className="flex items-center justify-between mb-6">
          <div>
            <h2 className="text-xl font-extrabold tracking-tight text-foreground">Cơ sở nổi bật</h2>
          </div>
          <Link to="/venues" className="flex items-center gap-1 text-xs font-bold text-primary hover:underline">
            Xem tất cả <ArrowRight className="size-4" />
          </Link>
        </div>

        <div className="grid grid-cols-1 md:grid-cols-3 gap-6">
          {featuredVenues.map((venue) => (
            <Card key={venue.id} className="group overflow-hidden rounded-2xl border-border shadow-sm hover:shadow-md transition-shadow">
              <Link to={'/venues/' + venue.id} className="relative block aspect-[16/10] overflow-hidden">
                <img src={venue.image} alt={venue.name} className="size-full object-cover transition-transform duration-300 group-hover:scale-105" />
                <div className="absolute top-3 left-3 bg-black/60 backdrop-blur rounded-lg px-2.5 py-1 text-[11px] font-bold text-white">
                  PLAY MOVE BELONG
                </div>
              </Link>
              <CardContent className="p-4 space-y-2">
                <Link to={'/venues/' + venue.id} className="font-bold text-base hover:text-primary transition-colors block">
                  {venue.name}
                </Link>
                <p className="text-xs text-muted-foreground flex items-center gap-1">
                  <MapPin className="size-3.5 shrink-0 text-primary" /> {venue.address}
                </p>
                <div className="flex items-center justify-between pt-2 border-t border-border/60 text-xs">
                  <span className="text-muted-foreground">Từ <strong className="text-primary font-mono text-sm">80.000đ/giờ</strong></span>
                  <span className="flex items-center gap-1 font-bold">
                    <Star className="size-3.5 fill-warning text-warning" /> {venue.rating} ({venue.reviewCount})
                  </span>
                </div>
              </CardContent>
            </Card>
          ))}
        </div>
      </section>

      {/* Banner Quảng cáo Giải đấu (SportHub Open 2024 - Matching Mockup) */}
      <section className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8">
        <div className="relative rounded-3xl overflow-hidden bg-gradient-to-r from-blue-900 to-indigo-800 text-white p-8 sm:p-12 shadow-xl">
          <div className="grid md:grid-cols-2 gap-6 items-center relative z-10">
            <div className="space-y-3">
              <span className="bg-amber-400 text-black px-3 py-1 rounded-full text-[10px] font-extrabold uppercase">
                GIẢI ĐẤU SẮP DIỄN RA
              </span>
              <h2 className="text-3xl font-black tracking-tight">SportHub Open 2024</h2>
              <p className="text-xs text-white/80">
                Giải pickleball phong trào lớn nhất TP. HCM với giải thưởng vô cùng hấp dẫn.
              </p>
              <p className="text-xs font-mono text-amber-300">
                📅 15 – 17 Tháng 11, 2024
              </p>
              <Button asChild size="sm" className="bg-white text-black font-bold hover:bg-white/90 mt-2">
                <Link to="/tournaments/1">Xem chi tiết →</Link>
              </Button>
            </div>
            <div className="flex justify-center md:justify-end">
              <img src="/images/venue-pickleball.png" alt="SportHub Open" className="rounded-2xl max-h-48 object-cover shadow-lg border-2 border-white/20" />
            </div>
          </div>
        </div>
      </section>
    </div>
  );
}
