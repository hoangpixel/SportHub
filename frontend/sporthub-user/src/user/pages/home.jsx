import { Link, useNavigate } from 'react-router-dom';
import { useState, useEffect } from 'react';
import {
  Search,
  MapPin,
  Calendar,
  ArrowRight,
  Star,
  Users,
  Trophy,
  ShieldCheck,
  Clock,
  CheckCircle2,
  Zap,
  HelpCircle,
  PhoneCall,
  Activity,
  Award,
  ChevronDown,
  Layers,
  ArrowUpRight,
  Sparkles,
  QrCode,
  CreditCard,
  TrendingUp
} from 'lucide-react';
import { Card, CardContent } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { sports, tournaments } from '@/services/mock-data';
import { apiError, getVenues, getDefaultVenueImage, getVenueActiveFacilityNames } from '@/services/venueService';
import { cn } from '@/services/utils';
import { venueReferencePrices } from '@/services/venue-reference-price.mjs';
import { getLatestPublicReviews } from '@/services/reviewService';
import AddressFilters from '@/components/shared/AddressFilters';
import {
  ScrollReveal,
  AnimatedCounter,
  TypewriterText,
  ScrollProgressBar,
  ScrollToTopButton
} from '@/components/shared/ScrollReveal';
import { OpenPlayMarquee } from '../components/OpenPlayMarquee';
import { ReviewMarquee } from '../components/ReviewMarquee';
import { VenueAreaMap } from '../components/venue-area-map';

const heroBanners = [
  '/images/hero-banners/banner-1.jpg',
  '/images/hero-banners/banner-2.jpg',
  '/images/hero-banners/banner-3.jpg',
  '/images/hero-banners/banner-4.jpg',
  '/images/hero-banners/banner-5.jpg',
];

export default function UserHomePage() {
  const navigate = useNavigate();
  const [currentBannerIndex, setCurrentBannerIndex] = useState(0);

  useEffect(() => {
    const timer = setInterval(() => {
      setCurrentBannerIndex((prevIndex) => (prevIndex + 1) % heroBanners.length);
    }, 4000);
    return () => clearInterval(timer);
  }, []);

  const [selectedSport, setSelectedSport] = useState('all');
  const [selectedCity, setSelectedCity] = useState('TP. Hồ Chí Minh');
  const [selectedDistrict, setSelectedDistrict] = useState('all');
  const [selectedWard, setSelectedWard] = useState('all');
  const [selectedDate, setSelectedDate] = useState('');
  const [activeCategory, setActiveCategory] = useState('all');
  const [openFaqIndex, setOpenFaqIndex] = useState(-1);

  const [realVenues, setRealVenues] = useState([]);
  const [venueLoading, setVenueLoading] = useState(true);
  const [venueError, setVenueError] = useState('');
  const [reviewState, setReviewState] = useState({ status: 'loading', items: [] });

  useEffect(() => {
    let active = true;
    getLatestPublicReviews(10).then(items => { if (active) setReviewState({ status: 'success', items }); })
      .catch(() => { if (active) setReviewState({ status: 'error', items: [] }); });
    return () => { active = false; };
  }, []);

  useEffect(() => {
    let active = true;
    getVenues()
      .then((data) => {
        if (!active) return;
        if (!Array.isArray(data)) throw new Error('Dữ liệu cơ sở không hợp lệ.');
        setRealVenues(
          data.map((v) => ({
            ...v,
            id: v.id,
            name: v.name,
            image: v.imageUrl || v.image || getDefaultVenueImage(),
            address: [v.address, v.ward, v.district, v.city].filter(Boolean).join(', ') || 'Chưa cập nhật địa chỉ',
            facilityList: getVenueActiveFacilityNames(v.id, v.description),
            rating: v.averageRating,
            reviewCount: v.publicReviewCount || 0,
          }))
        );
      })
      .catch(error => { if (active) setVenueError(apiError(error)); })
      .finally(() => { if (active) setVenueLoading(false); });

    return () => {
      active = false;
    };
  }, []);

  const featuredVenues = realVenues.slice(0, 3);
  const featuredTournament = tournaments[0] || null;

  const handleSearch = (overrideSport = null, overrideDistrict = null) => {
    const sportToUse = overrideSport || selectedSport;
    const districtToUse = overrideDistrict || selectedDistrict;
    const params = new URLSearchParams({ sport: sportToUse });
    if (selectedCity !== 'all') params.set('city', selectedCity);
    if (districtToUse !== 'all') params.set('district', districtToUse);
    if (selectedWard !== 'all') params.set('ward', selectedWard);
    if (selectedDate) params.set('date', selectedDate);
    navigate('/venues?' + params.toString());
  };

  const handleSportCategoryClick = (sportCode) => {
    setActiveCategory(sportCode);
    setSelectedSport(sportCode);
  };

  // Danh sách môn thể thao nổi bật với 5 ảnh thật từ folder logo_sport
  const sportHighlights = [
    {
      code: 'badminton',
      name: 'Cầu lông',
      icon: '🏸',
      count: 'Khám phá sân',
      image: '/images/logo_sport/badminton.jpg',
      desc: 'Mặt thảm PVC tiêu chuẩn BWF, đèn chống lóa, trần cao thoáng mát.',
    },
    {
      code: 'football',
      name: 'Bóng đá',
      icon: '⚽',
      count: 'Khám phá sân',
      image: '/images/logo_sport/football.jpg',
      desc: 'Sân cỏ nhân tạo 5 - 7 người, hệ thống thoát nước chuẩn, có áo pitch.',
    },
    {
      code: 'pickleball',
      name: 'Pickleball',
      icon: '🏓',
      count: 'Khám phá sân',
      image: '/images/logo_sport/pickleball.jpg',
      desc: 'Bộ môn thể thao bùng nổ, mặt sân Acrylic cao cấp, có vợt & bóng sẵn.',
    },
    {
      code: 'tennis',
      name: 'Tennis',
      icon: '🎾',
      count: 'Khám phá sân',
      image: '/images/logo_sport/tennis.jpg',
      desc: 'Sân cứng Hard Court tiêu chuẩn, dàn đèn đêm thi đấu, có nhặt bóng.',
    },
    {
      code: 'basketball',
      name: 'Bóng rổ',
      icon: '🏀',
      count: 'Khám phá sân',
      image: '/images/logo_sport/basketball.jpg',
      desc: 'Sân trong nhà sàn gỗ & ngoài trời, bảng rổ kính lực tiêu chuẩn FIBA.',
    },
  ];

  // Thống kê nền tảng ấn tượng
  const platformStats = [
    {
      to: 350,
      suffix: '+',
      label: 'Cụm sân đối tác',
      desc: 'Cầu lông, Pickleball, Đá bóng & Tennis',
      icon: MapPin,
    },
    {
      to: 25000,
      suffix: '+',
      label: 'Lượt đặt thành công',
      desc: 'Người chơi đặt sân hàng tháng',
      icon: Activity,
    },
    {
      to: 98.5,
      decimals: 1,
      suffix: '%',
      label: 'Đánh giá hài lòng',
      desc: 'Từ hơn 12.000 hội viên hoạt động',
      icon: Star,
    },
    {
      to: 100,
      suffix: '%',
      label: 'Giữ chỗ tức thì',
      desc: 'Không trùng lịch, cập nhật theo thời gian thực',
      icon: ShieldCheck,
    },
  ];

  // Quy trình 3 bước đặt sân & thi đấu
  const bookingSteps = [
    {
      step: '01',
      title: 'Tìm sân & xem slot trống',
      desc: 'Lọc nhanh theo vị trí quận, môn thể thao yêu thích và khung giờ rảnh theo thời gian thực.',
      icon: Search,
    },
    {
      step: '02',
      title: 'Giữ chỗ & thanh toán nhanh',
      desc: 'Thanh toán bảo mật tiện lợi qua VietQR, nhận xác nhận giữ sân tức thì trong 30 giây.',
      icon: CreditCard,
    },
    {
      step: '03',
      title: 'Quét mã QR nhận sân thi đấu',
      desc: 'Đến quầy lễ tân đưa mã QR check-in trên ứng dụng để nhận sân đúng giờ mà không cần chờ đợi.',
      icon: QrCode,
    },
  ];

  // Lợi ích thiết thực khi đặt qua SportHub
  const coreBenefits = [
    {
      icon: Clock,
      title: 'Lịch trống chuẩn xác 100%',
      desc: 'Xem trực tiếp khung giờ trống theo thời gian thực từ phần mềm quản lý của chủ sân. Đặt là có sân, không bao giờ bị trùng giờ hay quên lịch.',
    },
    {
      icon: Users,
      title: 'Ghép kèo Open Play tức thì',
      desc: 'Không lo thiếu người thi đấu. Dễ dàng tìm bạn cùng trình độ hoặc gia nhập các trận giao lưu đang mở ngay tại quận của bạn.',
    },
    {
      icon: ShieldCheck,
      title: 'Hủy & Dời lịch linh hoạt',
      desc: 'Kế hoạch thay đổi đột xuất? Bạn có thể dời lịch hoặc hủy trước 4-6 tiếng hoàn toàn miễn phí, nhận lại tiền cọc ngay trong ứng dụng.',
    },
    {
      icon: Trophy,
      title: 'Quản lý đội & Quỹ sân',
      desc: 'Công cụ lập CLB, theo dõi điểm số trận đấu và tự động chia đều tiền thuê sân, tiền nước cho từng thành viên một cách minh bạch.',
    },
  ];

  // Đánh giá chân thực từ cộng đồng người chơi
  const userTestimonials = [
    {
      name: 'Trần Minh Quân',
      role: 'Chơi cầu lông 3 buổi/tuần tại Tân Bình',
      avatar: 'https://images.unsplash.com/photo-1534528741775-53994a69daeb?w=150&auto=format&fit=crop&q=80',
      sport: 'Cầu lông',
      rating: 5,
      content:
        'Nhóm mình cố định thứ 3 - 5 - 7. Từ ngày book qua SportHub không còn cảnh nhắn tin gọi điện hỏi chủ sân lúc 5h chiều nữa. Xem slot trống bấm 1 cái là có mã check-in.',
    },
    {
      name: 'Lê Hoàng Yến',
      role: 'Người chơi Pickleball Quận 7',
      avatar: 'https://images.unsplash.com/photo-1517841905240-472988babdf9?w=150&auto=format&fit=crop&q=80',
      sport: 'Pickleball',
      rating: 5,
      content:
        'Sân mới, hình ảnh thực tế và giá tiền hiển thị rõ ràng từng giờ. Thích nhất là tính năng Open Play, cuối tuần rảnh lên tìm kèo đánh đôi là có bạn chơi ngay trong 10 phút.',
    },
    {
      name: 'Nguyễn Thành Nam',
      role: 'Đội trưởng FC Sài Gòn Night',
      avatar: 'https://images.unsplash.com/photo-1507003211169-0a1dd7228f2d?w=150&auto=format&fit=crop&q=80',
      sport: 'Bóng đá',
      rating: 5,
      content:
        'Đá bóng khuya sau giờ làm ở công ty rất tiện. Quét mã VietQR chuyển khoản là xong, chủ sân tự nhận thông báo trên máy tính quầy lễ tân không cần đối soát phức tạp.',
    },
  ];

  const displayedReviews = reviewState.status !== 'success' ? [] : reviewState.items.length
    ? reviewState.items.map(review => ({ id: review.id, name: review.author || 'Người chơi SportHub',
      avatar: review.avatarUrl || '/placeholder-user.jpg', rating: review.rating,
      content: review.comment?.trim() || 'Người chơi chưa để lại nhận xét.',
      role: [review.courtName, review.venueName].filter(Boolean).join(' · ') }))
    : userTestimonials.map(review => ({ ...review, illustrative: true }));

  // Các câu hỏi người chơi thực tế quan tâm
  const faqs = [
    {
      q: 'Nếu trời mưa đối với sân ngoài trời thì được xử lý ra sao?',
      a: 'Đối với các sân ngoài trời (bóng đá, tennis, pickleball ngoài trời), nếu thời tiết mưa to không thể thi đấu, bạn sẽ được chủ sân xác nhận dời lịch sang buổi khác hoặc hoàn trả 100% tiền cọc về tài khoản.',
    },
    {
      q: 'Tôi muốn đặt lịch cố định hàng tuần (lịch cứng) được không?',
      a: 'Hiện màn đặt sân hỗ trợ xem trước lịch trống và giá của 4 buổi hàng tuần, chưa hỗ trợ lưu hoặc thanh toán cả chuỗi. Đặt từng ngày vẫn dùng luồng đặt sân hiện có; điều kiện hợp đồng thuê cố định cần trao đổi với chủ sân.',
    },
    {
      q: 'Đến sân thi đấu thì check-in nhận sân như thế nào?',
      a: 'Sau khi thanh toán thành công, bạn sẽ nhận được một mã đặt sân kèm mã QR trong mục "Lịch đặt của tôi". Bạn chỉ cần mở điện thoại đưa mã này cho nhân viên quầy là được nhận sân ngay.',
    },
    {
      q: 'Tôi không có đủ người, làm sao để tham gia chơi thể thao?',
      a: 'Bạn chỉ cần bấm vào mục "Tìm kèo" (Open Play). Tại đây có rất nhiều hội nhóm đang cần ghép thêm 1-2 người chơi cùng môn và trình độ quanh khu vực bạn ở.',
    },
  ];

  return (
    <div className="space-y-14 lg:space-y-20 pb-16 bg-background relative">
      {/* 0. Thanh tiến trình cuộn trang siêu mượt & Nút cuộn lên đầu trang */}
      <ScrollProgressBar />
      <ScrollToTopButton />

      {/* 1. HERO SECTION: Trực diện, rõ ràng, hoạt ảnh hiển thị dần */}
      <section className="relative overflow-hidden bg-card border-b border-border py-12 lg:py-16">
        {/* Background Image Carousel Container */}
        <div className="absolute right-0 top-0 bottom-0 w-full lg:w-[60%] overflow-hidden pointer-events-none">
          {heroBanners.map((banner, index) => (
            <img
              key={banner}
              src={banner}
              alt={`Banner thể thao ${index + 1}`}
              className={cn(
                "absolute inset-0 size-full object-cover object-center transition-all duration-1000 ease-in-out",
                index === currentBannerIndex
                  ? "opacity-100 scale-100"
                  : "opacity-0 scale-105 pointer-events-none"
              )}
            />
          ))}

          {/* Lớp phủ mờ nhẹ cho mobile */}
          <div className="absolute inset-0 bg-card/90 lg:hidden z-10" />

          {/* Vùng gradient mép trái */}
          <div className="hidden lg:block absolute inset-y-0 left-0 w-[24%] bg-gradient-to-r from-card to-transparent z-10" />

          {/* Chấm chỉ số chuyển ảnh */}
          <div className="absolute bottom-4 right-8 z-20 hidden sm:flex items-center gap-1.5 bg-black/40 backdrop-blur-xs px-2.5 py-1.5 rounded-full border border-white/15 pointer-events-auto shadow-sm">
            {heroBanners.map((_, i) => (
              <button
                key={i}
                type="button"
                onClick={() => setCurrentBannerIndex(i)}
                aria-label={`Chuyển đến ảnh ${i + 1}`}
                className={cn(
                  "h-1.5 rounded-full transition-all duration-300 cursor-pointer",
                  i === currentBannerIndex
                    ? "w-6 bg-white shadow-xs"
                    : "w-1.5 bg-white/50 hover:bg-white/80"
                )}
              />
            ))}
          </div>
        </div>

        {/* Content Container with Entrance Animations */}
        <div className="relative mx-auto max-w-7xl px-4 sm:px-6 lg:px-8 z-10">
          <div className="max-w-3xl space-y-4">
            <ScrollReveal animation="fade-down" delay={60} duration={600}>
              <div className="inline-flex items-center gap-2 rounded-full bg-muted/80 border border-border px-3 py-1 text-muted-foreground text-xs font-semibold shadow-2xs">
                <span className="size-2 rounded-full bg-emerald-500 animate-pulse" />
                TP. Hồ Chí Minh & Hà Nội · Hơn 350+ sân hoạt động
              </div>
            </ScrollReveal>

            <ScrollReveal animation="fade-up" delay={140} duration={650}>
              <h1 className="text-3xl sm:text-5xl lg:text-6xl font-black tracking-tight text-foreground leading-[1.12]">
                Tìm sân gần bạn.<br />
                <span className="text-muted-foreground font-bold">Giữ chỗ ngay trong 30 giây.</span>
              </h1>
            </ScrollReveal>

            <ScrollReveal animation="fade-up" delay={220} duration={650}>
              <p className="text-xs sm:text-base text-muted-foreground max-w-xl leading-relaxed">
                Xem trực tiếp lịch trống theo thời gian thực tại hơn 350 cụm sân cầu lông, bóng đá, pickleball, tennis. Đặt trực tuyến, không lo bị trùng giờ hay chủ sân quên ghi sổ.
              </p>
            </ScrollReveal>

            {/* Form Tìm kiếm sân */}
            <ScrollReveal animation="fade-up" delay={300} duration={700}>
              <div className="mt-8 bg-card border border-border rounded-2xl p-4 sm:p-5 shadow-xs grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-3.5 items-start hover:border-foreground/30 transition-all">
                <div className="space-y-1.5 min-w-0">
                  <label id="home-sport-label" className="text-[11px] leading-4 font-bold text-foreground uppercase tracking-wider block">
                    Môn thể thao
                  </label>
                  <Select value={selectedSport} onValueChange={setSelectedSport}>
                    <SelectTrigger aria-labelledby="home-sport-label" className="bg-background text-xs font-medium h-10 rounded-xl border-border">
                      <SelectValue>
                        {selectedSport === 'all'
                          ? 'Tất cả môn'
                          : `${sports.find((s) => s.code === selectedSport)?.icon || ''} ${
                              sports.find((s) => s.code === selectedSport)?.name
                            }`}
                      </SelectValue>
                    </SelectTrigger>
                    <SelectContent className="rounded-xl border-border">
                      <SelectItem value="all">Tất cả môn</SelectItem>
                      {sports.map((sport) => (
                        <SelectItem key={sport.id} value={sport.code}>
                          {sport.icon} {sport.name}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                </div>

                <AddressFilters
                  controlClassName="bg-background text-xs font-medium h-10 rounded-xl border-border"
                  labelClassName="text-[11px] leading-4 font-bold text-foreground uppercase tracking-wider block"
                  city={selectedCity}
                  district={selectedDistrict}
                  ward={selectedWard}
                  onCityChange={setSelectedCity}
                  onDistrictChange={setSelectedDistrict}
                  onWardChange={setSelectedWard}
                />

                <div className="space-y-1.5 min-w-0">
                  <label htmlFor="home-play-date" className="text-[11px] leading-4 font-bold text-foreground uppercase tracking-wider block">
                    Ngày chơi
                  </label>
                  <input
                    id="home-play-date"
                    type="date"
                    className="h-10 w-full min-w-0 rounded-xl border border-border bg-background px-3 text-xs font-medium text-foreground focus:outline-none focus:ring-1 focus:ring-foreground"
                    value={selectedDate}
                    onChange={(e) => setSelectedDate(e.target.value)}
                  />
                </div>

                <Button
                  onClick={() => handleSearch()}
                  className="w-full sm:mt-[22px] bg-foreground hover:bg-foreground/90 text-background font-bold rounded-xl h-10 shadow-xs cursor-pointer text-xs transition-all hover:scale-[1.01] active:scale-[0.99]"
                >
                  <Search className="size-4 mr-1.5" /> Tìm sân ngay
                </Button>

                <div className="sm:col-span-2 lg:col-span-3 flex flex-wrap items-center justify-between gap-2 text-[11px] text-muted-foreground pt-2 border-t border-border">
                  <span className="flex items-center gap-1.5">
                    <CheckCircle2 className="size-3.5 text-primary shrink-0" /> Giữ chỗ tức thì 100%
                  </span>
                  <span className="flex items-center gap-1.5">
                    <ShieldCheck className="size-3.5 text-foreground shrink-0" /> Bảng giá niêm yết minh bạch
                  </span>
                  <span className="flex items-center gap-1.5">
                    <Clock className="size-3.5 text-muted-foreground shrink-0" /> Hỗ trợ dời lịch linh hoạt
                  </span>
                </div>
              </div>
            </ScrollReveal>

            {/* Sport Pills Category Bar */}
            <ScrollReveal animation="fade-up" delay={380} duration={600}>
              <div className="pt-3 flex flex-wrap items-center gap-2">
                <button
                  type="button"
                  onClick={() => handleSportCategoryClick('all')}
                  className={cn(
                    'flex items-center gap-1.5 px-3.5 py-1.5 rounded-full text-xs font-semibold transition-all cursor-pointer hover:scale-105 active:scale-95',
                    activeCategory === 'all'
                      ? 'bg-foreground text-background shadow-xs'
                      : 'bg-card hover:bg-muted text-foreground border border-border'
                  )}
                >
                  Tất cả môn
                </button>
                {sports.map((sport) => (
                  <button
                    key={sport.id}
                    type="button"
                    onClick={() => handleSportCategoryClick(sport.code)}
                    className={cn(
                      'flex items-center gap-1.5 px-3.5 py-1.5 rounded-full text-xs font-semibold transition-all cursor-pointer hover:scale-105 active:scale-95',
                      activeCategory === sport.code
                        ? 'bg-foreground text-background shadow-xs'
                        : 'bg-card hover:bg-muted text-foreground border border-border'
                    )}
                  >
                    <span>{sport.icon}</span> {sport.name}
                  </button>
                ))}
              </div>
            </ScrollReveal>
          </div>
        </div>
      </section>

      {/* 2. THỐNG KÊ ẤN TƯỢNG (Live Platform Stats with Animated Counter & ScrollReveal) */}
      <section className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8">
        <ScrollReveal animation="fade-up" duration={700}>
          <div className="grid grid-cols-2 lg:grid-cols-4 gap-4 p-5 sm:p-7 rounded-3xl bg-card border border-border shadow-xs">
            {platformStats.map((stat, idx) => {
              const Icon = stat.icon;
              return (
                <ScrollReveal
                  key={stat.label}
                  animation="fade-up"
                  delay={idx * 100}
                  duration={600}
                  className="space-y-1.5 border-border lg:border-r last:border-r-0 pr-2"
                >
                  <div className="flex items-center gap-2">
                    <div className="size-8 rounded-xl bg-muted text-foreground flex items-center justify-center shrink-0 border border-border">
                      <Icon className="size-4 text-foreground" />
                    </div>
                    <span className="text-2xl sm:text-3xl font-black font-mono tracking-tight text-foreground">
                      <AnimatedCounter
                        to={stat.to}
                        suffix={stat.suffix}
                        decimals={stat.decimals || 0}
                        duration={1600}
                        delay={idx * 120}
                      />
                    </span>
                  </div>
                  <h4 className="text-xs sm:text-sm font-bold text-foreground">
                    {stat.label}
                  </h4>
                  <p className="text-[11px] text-muted-foreground leading-snug">
                    {stat.desc}
                  </p>
                </ScrollReveal>
              );
            })}
          </div>
        </ScrollReveal>
      </section>

      {/* 3. KHU VỰC SÂN SÔI ĐỘNG NHẤT (Quick District Discovery with Staggered Fade Up) */}
      <section className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8">
        <VenueAreaMap venues={realVenues} loading={venueLoading} error={venueError} />
      </section>

      {/* 4. KÈO ĐẤU OPEN PLAY ĐANG CẦN NGƯỜI (Cộng đồng thật, sôi động) */}
      <OpenPlayMarquee />

      {/* Featured venues follow the catalogue order, not a booking-count ranking. */}
      <section id="featured-venues" className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8">
        <ScrollReveal animation="fade-up" duration={650}>
          <div className="flex flex-col sm:flex-row sm:items-end justify-between gap-4 mb-6">
            <div>
              <h2 className="text-2xl sm:text-3xl font-extrabold tracking-tight text-foreground">
                Cụm sân nổi bật
              </h2>
              <p className="text-xs sm:text-sm text-muted-foreground mt-1">
                Mặt sân đạt chuẩn, đèn chiếu sáng tốt và tiện nghi đầy đủ được cộng đồng đánh giá cao
              </p>
            </div>
            <Link
              to="/venues"
              className="inline-flex items-center gap-1 text-xs font-bold text-foreground hover:underline self-start sm:self-auto whitespace-nowrap"
            >
              Xem tất cả cụm sân <ArrowRight className="size-4 shrink-0" />
            </Link>
          </div>
        </ScrollReveal>

        <div className="grid grid-cols-1 md:grid-cols-3 gap-x-6">
          {venueLoading && <p role="status">Đang tải cơ sở...</p>}
          {venueError && <p role="alert">{venueError}</p>}
          {!venueLoading && !venueError && featuredVenues.length === 0 && <p>Chưa có cơ sở.</p>}
          {featuredVenues.map((venue, idx) => (
            <ScrollReveal
              key={venue.id}
              animation="fade-up-lg"
              delay={idx * 140}
              duration={700}
              className="grid row-span-3 grid-rows-subgrid min-w-0 mb-6"
            >
              <Card className="group overflow-hidden rounded-2xl border-border bg-card shadow-xs hover:border-foreground/30 hover:shadow-md transition-all duration-300 grid row-span-3 grid-rows-subgrid gap-0 py-0 min-w-0 hover:-translate-y-1">
                <div className="min-w-0">
                  <Link to={'/venues/' + venue.id} className="relative block aspect-[16/10] overflow-hidden bg-muted">
                    <img
                      src={venue.image}
                      alt={venue.name}
                      onError={event => {
                        const fallback = new URL(getDefaultVenueImage(), window.location.origin).href;
                        if (event.currentTarget.src !== fallback) event.currentTarget.src = fallback;
                      }}
                      className="size-full object-cover transition-transform duration-500 group-hover:scale-108"
                    />
                    <div className="absolute top-3 left-3 bg-black/70 backdrop-blur-md rounded-full px-2.5 py-0.5 text-[10px] font-bold text-white border border-white/20">
                      PLAY MOVE BELONG
                    </div>
                    <div className="absolute top-3 right-3 bg-black/70 backdrop-blur-md rounded-full px-2.5 py-0.5 text-[11px] font-bold text-white flex items-center gap-1 border border-white/20">
                      <Star className="size-3 fill-warning text-warning-text" />
                      <span>{venue.reviewCount > 0 && Number.isFinite(venue.rating) ? `${venue.rating.toLocaleString('vi-VN')} (${venue.reviewCount})` : 'Chưa có đánh giá'}</span>
                    </div>
                  </Link>

                  <CardContent className="p-5 space-y-3">
                    <Link
                      to={'/venues/' + venue.id}
                      className="font-extrabold text-base hover:underline block truncate text-foreground"
                    >
                      {venue.name}
                    </Link>

                    <p className="text-xs text-muted-foreground flex items-center gap-1.5 truncate">
                      <MapPin className="size-3.5 shrink-0 text-muted-foreground" />
                      <span>{venue.address}</span>
                    </p>

                    <div className="flex flex-wrap gap-1.5 pt-1">
                      {Array.isArray(venue.facilityList) && venue.facilityList.length > 0 ? (
                        venue.facilityList.slice(0, 4).map((fname, fIdx) => (
                          <span key={fIdx} className="text-[10px] font-semibold bg-muted px-2.5 py-0.5 rounded-full text-foreground/80 border border-border">
                            ✓ {fname}
                          </span>
                        ))
                      ) : (
                        <span className="text-[10px] text-muted-foreground italic">
                          Chưa bật tiện ích
                        </span>
                      )}
                    </div>
                  </CardContent>
                </div>

                <div className="p-5 pt-0">
                  <div className="min-w-0 pt-3 border-t border-border text-xs">
                    <span className="text-muted-foreground text-[10px] uppercase font-semibold">Giá tham khảo</span>
                    {venueReferencePrices(venue.priceRanges).map(price => <p key={price} className="text-foreground font-semibold text-sm leading-6 break-words">{price}</p>)}
                  </div>
                </div>
                <div className="px-5 pb-5">
                  <Link
                    to={'/venues/' + venue.id}
                    className="inline-flex w-full items-center justify-center h-10 px-3 rounded-full font-bold bg-foreground hover:bg-foreground/90 text-background text-xs transition-all whitespace-nowrap shadow-xs cursor-pointer"
                  >
                    Xem lịch trống
                  </Link>
                </div>
              </Card>
            </ScrollReveal>
          ))}
        </div>
      </section>

      {/* 6. KHÁM PHÁ CÁC BỘ MÔN THỂ THAO (5 Ảnh thẻ thể thao với ScrollReveal mượt mà) */}
      <section className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8">
        <ScrollReveal animation="fade-up" duration={650}>
          <div className="flex flex-col sm:flex-row sm:items-end justify-between gap-4 mb-6">
            <div>
              <h2 className="text-2xl sm:text-3xl font-extrabold tracking-tight text-foreground">
                Chọn môn thể thao bạn đam mê
              </h2>
              <p className="text-xs sm:text-sm text-muted-foreground mt-1">
                Lọc nhanh sân theo từng bộ môn với mặt sân và tiện nghi đạt chuẩn thi đấu
              </p>
            </div>
          </div>
        </ScrollReveal>

        <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-5 gap-4">
          {sportHighlights.map((item, idx) => (
            <ScrollReveal
              key={item.code}
              animation="fade-up"
              delay={idx * 90}
              duration={650}
            >
              <div
                onClick={() => handleSearch(item.code)}
                className="group relative rounded-2xl overflow-hidden cursor-pointer border border-border shadow-xs hover:border-foreground/40 hover:shadow-md transition-all duration-300 bg-card hover:-translate-y-1.5"
              >
                <div className="aspect-[4/5] w-full overflow-hidden relative bg-muted">
                  <img
                    src={item.image}
                    alt={item.name}
                    className="size-full object-cover transition-transform duration-500 group-hover:scale-110"
                  />
                  <div className="absolute inset-0 bg-gradient-to-t from-black/90 via-black/40 to-transparent" />
                  
                  <div className="absolute top-3 left-3 size-8 rounded-full bg-black/60 backdrop-blur-md border border-white/20 flex items-center justify-center text-sm shadow-xs transition-transform duration-300 group-hover:scale-110">
                    {item.icon}
                  </div>

                  <div className="absolute bottom-4 left-4 right-4 text-white space-y-1">
                    <span className="text-[10px] font-mono font-bold tracking-wider text-amber-300 bg-black/60 border border-white/20 px-2 py-0.5 rounded-full inline-block backdrop-blur-xs">
                      {item.count}
                    </span>
                    <h3 className="text-base font-extrabold tracking-tight">{item.name}</h3>
                    <p className="text-[11px] text-white/80 line-clamp-2 leading-relaxed">
                      {item.desc}
                    </p>
                    <div className="pt-1.5 flex items-center gap-1 text-xs font-bold text-white group-hover:underline">
                      Xem danh sách sân <ArrowUpRight className="size-3.5 transition-transform group-hover:translate-x-0.5 group-hover:-translate-y-0.5" />
                    </div>
                  </div>
                </div>
              </div>
            </ScrollReveal>
          ))}
        </div>
      </section>

      {/* 7. BANNER GIẢI ĐẤU NỔI BẬT (Split Animation: Trái vào từ trái, Phải vào từ phải) */}
      <section className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8">
        <ScrollReveal animation="zoom-in" duration={750}>
          <div className="relative rounded-3xl overflow-hidden bg-slate-950 text-white p-8 sm:p-12 shadow-md border border-white/10">
            <div className="grid md:grid-cols-2 gap-8 items-center relative z-10">
              <ScrollReveal animation="fade-right" delay={120} duration={650} className="space-y-4">
                <div className="flex flex-wrap items-center gap-2.5">
                  <span className="bg-white text-slate-950 px-3 py-1 rounded-full text-[11px] font-black uppercase tracking-wider shadow-xs">
                    GIẢI ĐẤU PHONG TRÀO
                  </span>
                  <span className="inline-flex items-center gap-1.5 bg-emerald-500/25 border border-emerald-400/60 text-emerald-300 font-bold px-3 py-1 rounded-full text-xs shadow-[0_0_12px_rgba(16,185,129,0.35)] backdrop-blur-md">
                    <span className="size-2 rounded-full bg-emerald-400 animate-pulse" />
                    Đang mở đăng ký
                  </span>
                </div>

                <h2 className="text-3xl sm:text-4xl font-extrabold tracking-tight leading-tight">
                  {featuredTournament ? featuredTournament.name : 'SportHub Open 2026'}
                </h2>

                <p className="text-xs sm:text-sm text-white/80 leading-relaxed max-w-md">
                  {featuredTournament
                    ? featuredTournament.description
                    : 'Giải đấu phong trào quy tụ những tay vợt và đội bóng hàng đầu khu vực cùng cơ hội giao lưu cọ xát hấp dẫn.'}
                </p>

                <div className="flex flex-wrap gap-2 pt-2 text-xs font-mono text-white/90">
                  <span className="flex items-center gap-1.5 bg-white/10 px-3 py-1.5 rounded-full border border-white/10">
                    <Calendar className="size-3.5" /> {featuredTournament ? featuredTournament.dateRangeText : '15 – 17 Tháng 11, 2026'}
                  </span>
                  <span className="flex items-center gap-1.5 bg-white/10 px-3 py-1.5 rounded-full border border-white/10">
                    <MapPin className="size-3.5" /> {featuredTournament ? featuredTournament.venueName : 'Phú Thọ Sports Center'}
                  </span>
                </div>

                <div className="pt-2">
                  <Link
                    to={'/tournaments/' + (featuredTournament?.id || 1)}
                    className="inline-flex items-center justify-center gap-2 h-11 px-6 rounded-full bg-white text-slate-950 font-bold hover:bg-slate-100 transition-all text-xs cursor-pointer shadow-xs hover:scale-105 active:scale-95"
                  >
                    <span>Xem chi tiết & Đăng ký đội</span>
                    <ArrowRight className="size-4 shrink-0" />
                  </Link>
                </div>
              </ScrollReveal>

              <ScrollReveal animation="fade-left" delay={220} duration={650} className="flex justify-center md:justify-end">
                <div className="relative group overflow-hidden rounded-2xl border border-white/20 shadow-md">
                  <img
                    src={featuredTournament?.banner || '/images/venue-pickleball.png'}
                    alt="SportHub Tournament"
                    className="max-h-56 sm:max-h-64 object-cover transition-transform duration-500 group-hover:scale-108"
                  />
                  {/* Badge giải thưởng nổi bật với tông vàng kim hoàng gia */}
                  <div className="absolute bottom-3.5 left-3.5 bg-gradient-to-r from-amber-400 via-amber-300 to-yellow-400 text-slate-950 px-3.5 py-1.5 rounded-full text-xs font-black shadow-[0_4px_18px_rgba(245,158,11,0.5)] border border-amber-200/90 flex items-center gap-2">
                    <div className="size-5 rounded-full bg-slate-950/15 flex items-center justify-center">
                      <Trophy className="size-3.5 text-slate-950 fill-warning" />
                    </div>
                    <span>
                      Giải thưởng <strong className="font-mono text-sm font-black text-slate-950">20.000.000đ</strong>
                    </span>
                  </div>
                </div>
              </ScrollReveal>
            </div>
          </div>
        </ScrollReveal>
      </section>

      {/* 8. QUY TRÌNH 3 BƯỚC ĐẶT SÂN & THI ĐẤU (How it works with Staggered Scroll Reveal) */}
      <section className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8">
        <ScrollReveal animation="fade-up" duration={600}>
          <div className="text-center max-w-2xl mx-auto mb-10 space-y-2">
            <div className="inline-flex items-center gap-1.5 px-3 py-1 rounded-full bg-muted border border-border text-xs font-bold uppercase tracking-wider text-muted-foreground">
              <Sparkles className="size-3.5 text-warning-text" />
              QUY TRÌNH ĐƠN GIẢN
            </div>
            <h2 className="text-2xl sm:text-3xl font-extrabold tracking-tight text-foreground">
              Đặt sân & Ra sân chỉ trong 3 bước
            </h2>
            <p className="text-xs sm:text-sm text-muted-foreground">
              Loại bỏ hoàn toàn quy trình nhắn tin chờ xác nhận phức tạp hay ghi nhầm lịch
            </p>
          </div>
        </ScrollReveal>

        <div className="grid grid-cols-1 md:grid-cols-3 gap-6 relative">
          {bookingSteps.map((step, idx) => {
            const Icon = step.icon;
            return (
              <ScrollReveal
                key={step.step}
                animation="fade-up"
                delay={idx * 140}
                duration={650}
              >
                <div className="rounded-2xl border border-border bg-card p-6 h-full flex flex-col justify-between hover:border-foreground/30 hover:shadow-xs transition-all space-y-4 relative group hover:-translate-y-1">
                  <div className="flex items-center justify-between">
                    <div className="size-11 rounded-2xl bg-muted border border-border flex items-center justify-center text-foreground group-hover:scale-110 transition-transform">
                      <Icon className="size-5" />
                    </div>
                    <span className="text-3xl font-black font-mono text-muted-foreground/30 group-hover:text-foreground/40 transition-colors">
                      {step.step}
                    </span>
                  </div>

                  <div className="space-y-1.5">
                    <h3 className="font-extrabold text-base text-foreground">
                      {step.title}
                    </h3>
                    <p className="text-xs text-muted-foreground leading-relaxed">
                      {step.desc}
                    </p>
                  </div>

                  <div className="pt-2 flex items-center gap-1 text-[11px] font-bold text-foreground group-hover:underline">
                    <span>Khám phá ngay</span>
                    <ArrowRight className="size-3" />
                  </div>
                </div>
              </ScrollReveal>
            );
          })}
        </div>
      </section>

      {/* 9. VÌ SAO NÊN ĐẶT SÂN QUA SPORTHUB (Lợi ích thực tế với ScrollReveal) */}
      <section className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8">
        <ScrollReveal animation="fade-up" duration={600}>
          <div className="max-w-2xl mb-10">
            <h2 className="text-2xl sm:text-3xl font-extrabold tracking-tight text-foreground">
              Trải nghiệm đặt sân thông suốt từ lúc tìm sân đến khi ra sân
            </h2>
            <p className="text-xs sm:text-sm text-muted-foreground mt-1">
              Giải quyết triệt để nỗi phiền toái gọi điện thoại, dời lịch phức tạp hay thiếu đồng đội thi đấu
            </p>
          </div>
        </ScrollReveal>

        <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-6">
          {coreBenefits.map((item, idx) => {
            const Icon = item.icon;
            return (
              <ScrollReveal
                key={item.title}
                animation="fade-up"
                delay={idx * 110}
                duration={600}
              >
                <div className="rounded-2xl border border-border bg-card p-6 h-full flex flex-col justify-between hover:border-foreground/30 hover:shadow-xs transition-all space-y-3 hover:-translate-y-1">
                  <div className="size-10 rounded-xl bg-muted border border-border text-foreground flex items-center justify-center">
                    <Icon className="size-5" />
                  </div>
                  <div>
                    <h3 className="font-bold text-base text-foreground mb-1.5">{item.title}</h3>
                    <p className="text-xs text-muted-foreground leading-relaxed">{item.desc}</p>
                  </div>
                </div>
              </ScrollReveal>
            );
          })}
        </div>
      </section>

      {/* 10. ĐÁNH GIÁ TỪ NGƯỜI CHƠI THẬT (Testimonials with Staggered Fade Up) */}
      <section id="community-reviews" className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8">
        <ScrollReveal animation="fade-up" duration={600}>
          <div className="max-w-2xl mb-8">
            <h2 className="text-2xl sm:text-3xl font-extrabold tracking-tight text-foreground">
              Chia sẻ từ người chơi thể thao
            </h2>
            <p className="text-xs sm:text-sm text-muted-foreground mt-1">
              Những chia sẻ gần đây từ người chơi đã sử dụng sân.
            </p>
          </div>
        </ScrollReveal>

        {reviewState.status === 'loading' && <p role="status">Đang tải đánh giá…</p>}
        {reviewState.status === 'error' && <p role="alert">Chưa tải được đánh giá. Vui lòng thử lại sau.</p>}
        <ScrollReveal animation="fade-up" duration={600}>
        <ReviewMarquee>
          {displayedReviews.map(review => (
            <div
              key={review.id || review.name}
              className="w-[calc(100vw-72px)] sm:w-[380px] lg:w-[390px] shrink-0"
            >
              <Card className="rounded-2xl border-border bg-card p-6 shadow-xs hover:border-foreground/30 hover:shadow-sm transition-all h-full flex flex-col justify-between hover:-translate-y-1">
                <div className="space-y-3">
                  {review.illustrative && <span className="text-[11px] font-semibold text-muted-foreground">Đánh giá minh họa</span>}
                  <div className="flex items-center gap-1 text-warning-text">
                    {[...Array(review.rating)].map((_, i) => (
                      <Star key={i} className="size-4 fill-warning text-warning-text" />
                    ))}
                  </div>
                  <p className="text-xs text-muted-foreground leading-relaxed italic">
                    "{review.content}"
                  </p>
                </div>

                <div className="flex items-center gap-3 pt-4 border-t border-border mt-4">
                  <img
                    src={review.avatar}
                    alt={review.name}
                    onError={event => { event.currentTarget.onerror = null; event.currentTarget.src = '/placeholder-user.jpg'; }}
                    className="size-10 rounded-full object-cover border border-border"
                  />
                  <div className="text-xs">
                    <h4 className="font-bold text-foreground">{review.name}</h4>
                    <p className="text-[11px] text-muted-foreground">{review.role}</p>
                  </div>
                </div>
              </Card>
            </div>
          ))}
        </ReviewMarquee>
        </ScrollReveal>
      </section>

      {/* 11. CÂU HỎI THƯỜNG GẶP (FAQ with Typewriter Text for each question) */}
      <section className="mx-auto max-w-3xl px-4 sm:px-6 lg:px-8">
        <ScrollReveal animation="fade-up" duration={600}>
          <div className="text-center space-y-2 mb-8">
            <div className="inline-flex items-center gap-1.5 px-3 py-1 rounded-full bg-muted border border-border text-xs font-bold uppercase tracking-wider text-muted-foreground">
              <HelpCircle className="size-3.5 text-foreground" />
              GIẢI ĐÁP THẮC MẮC
            </div>
            <h2 className="text-2xl sm:text-3xl font-extrabold tracking-tight text-foreground">
              Câu hỏi thường gặp
            </h2>
            <p className="text-xs sm:text-sm text-muted-foreground">
              Những thắc mắc phổ biến về quy định đặt sân, dời lịch và chính sách hoàn tiền
            </p>
          </div>
        </ScrollReveal>

        <div className="space-y-3">
          {faqs.map((faq, idx) => {
            const isOpen = openFaqIndex === idx;
            return (
              <ScrollReveal
                key={faq.q}
                animation="fade-up"
                delay={idx * 80}
                duration={550}
              >
                <div
                  className={cn(
                    "rounded-2xl border bg-card overflow-hidden transition-all shadow-2xs hover:-translate-y-0.5",
                    isOpen ? "border-foreground/40 shadow-sm" : "border-border hover:border-foreground/30"
                  )}
                >
                  <button
                    type="button"
                    onClick={() => setOpenFaqIndex(isOpen ? -1 : idx)}
                    className="w-full p-4.5 text-left flex items-center justify-between gap-4 font-bold text-sm text-foreground cursor-pointer min-h-[58px]"
                  >
                    <span className="flex items-center gap-2.5 min-w-0 flex-1">
                      <span className="flex size-6 items-center justify-center rounded-lg bg-muted text-[11px] font-mono font-bold text-muted-foreground shrink-0 border border-border/80">
                        0{idx + 1}
                      </span>
                      <span className="flex-1 text-sm font-bold text-foreground leading-snug">
                        <TypewriterText
                          text={faq.q}
                          speed={36}
                          delay={idx * 220 + 120}
                          cursor={true}
                          hideCursorOnComplete={true}
                        />
                      </span>
                    </span>
                    <ChevronDown
                      className={cn(
                        'size-4 shrink-0 transition-transform duration-200 text-muted-foreground',
                        isOpen && 'rotate-180 text-foreground'
                      )}
                    />
                  </button>
                  {isOpen && (
                    <div className="px-5 pb-5 text-xs text-muted-foreground leading-relaxed border-t border-border/60 pt-3 animate-in fade-in slide-in-from-top-1 duration-200">
                      <TypewriterText
                        text={faq.a}
                        speed={14}
                        delay={60}
                        cursor={true}
                        cursorClassName="bg-emerald-500 dark:bg-emerald-400"
                        hideCursorOnComplete={true}
                        autoStart={true}
                        allowSkipOnClick={true}
                        className="text-xs text-muted-foreground leading-relaxed"
                      />
                    </div>
                  )}
                </div>
              </ScrollReveal>
            );
          })}
        </div>
      </section>

      {/* 12. CALL TO ACTION CUỐI TRANG: Tự nhiên, ngắn gọn với Hiệu ứng Zoom & Fade */}
      <section className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8">
        <ScrollReveal animation="zoom-in" duration={750}>
          <div className="rounded-3xl bg-card border border-border p-8 sm:p-12 text-center shadow-xs">
            <ScrollReveal animation="fade-up" delay={150} duration={600} className="max-w-2xl mx-auto space-y-3">
              <h2 className="text-2xl sm:text-3xl font-extrabold tracking-tight text-foreground">
                Sẵn sàng cho trận đấu tiếp theo của bạn?
              </h2>
              <p className="text-xs sm:text-sm text-muted-foreground leading-relaxed">
                Khám phá ngay cụm sân thể thao gần bạn nhất hoặc tham gia các kèo Open Play tối nay.
              </p>
              <div className="pt-4 flex flex-wrap items-center justify-center gap-3">
                <Link
                  to="/venues"
                  className="inline-flex items-center justify-center gap-2 h-10 px-6 rounded-full font-bold bg-foreground text-background hover:bg-foreground/90 transition-all text-xs cursor-pointer shadow-xs hover:scale-105 active:scale-95"
                >
                  <Search className="size-4 shrink-0" />
                  <span>Xem danh sách sân</span>
                </Link>
                <Link
                  to="/open-play"
                  className="inline-flex items-center justify-center gap-2 h-10 px-6 rounded-full font-bold bg-muted text-foreground hover:bg-muted/80 border border-border transition-all text-xs cursor-pointer hover:scale-105 active:scale-95"
                >
                  <Users className="size-4 shrink-0" />
                  <span>Ghép kèo Open Play</span>
                </Link>
              </div>
            </ScrollReveal>
          </div>
        </ScrollReveal>
      </section>
    </div>
  );
}
