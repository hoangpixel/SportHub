import { Select2 } from '@/components/ui/select2';
import { useParams, Link } from 'react-router-dom';
import { useState, useEffect } from 'react';
import { MapPin, Clock, Phone, ChevronRight, AlertCircle, Navigation } from 'lucide-react';
import { Card, CardContent } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { CourtReviews } from '@/components/shared/court-reviews';
import { VenueRating } from '@/components/shared/venue-rating';
import {
  apiError,
  getVenue,
  getCourts,
  getCourt,
  getSports,
  formatVND,
  formatVenueTime,
  formatCourtType,
  formatCourtScheduleSummary,
  getDefaultVenueImage,
  getDefaultCourtImage,
  getVenueActiveFacilityNames,
  cleanVenueDescription,
} from '@/services/venueService';

export default function UserVenueDetailPage() {
  const { id } = useParams();

  const [venue, setVenue] = useState(null);
  const [venueCourts, setVenueCourts] = useState([]);
  const [reviewCourtId, setReviewCourtId] = useState("");
  const [sportsList, setSportsList] = useState([]);
  const [isLoading, setIsLoading] = useState(true);
  const [error, setError] = useState(null);
  const [addressCopied, setAddressCopied] = useState(false);

  useEffect(() => {
    let active = true;
    setIsLoading(true);
    setError(null);
    setVenue(null);
    setVenueCourts([]);
    setReviewCourtId("");

    Promise.allSettled([getVenue(id), getCourts({ venueId: id }), getSports(true)])
      .then(async ([venueRes, courtsRes, sportsRes]) => {
        const failure = [venueRes, courtsRes, sportsRes].find((result) => result.status === "rejected");
        if (failure) throw failure.reason;
        if (!active) return;

        if (venueRes.status === "fulfilled" && venueRes.value) {
          const v = venueRes.value;
          const cleanDesc =
            cleanVenueDescription(v.description) ||
            "Cơ sở thể thao hiện đại, dịch vụ tiêu chuẩn phục vụ cộng đồng người chơi.";
          setVenue({
            ...v,
            id: v.id,
            name: v.name,
            image: v.imageUrl || v.image || getDefaultVenueImage(),
            description: cleanDesc,
            rawDescription: v.description || "",
            address:
              [v.address, v.ward, v.district, v.city].filter(Boolean).join(", ") || "Chưa cập nhật địa chỉ",
            openTime: formatVenueTime(v.openTime),
            closeTime: formatVenueTime(v.closeTime),
            phone: v.phoneNumber || "Chưa cập nhật",
            facilityList: getVenueActiveFacilityNames(v.id, v.description),
          });
        } else {
          setError("Không tìm thấy thông tin cơ sở thể thao này.");
        }

        if (courtsRes.status === "fulfilled") {
          const courtsRaw = Array.isArray(courtsRes.value) ? courtsRes.value : courtsRes.value?.items || [];
          const detailResults = await Promise.allSettled(courtsRaw.map((court) => getCourt(court.id)));
          if (!active) return;
          setVenueCourts(
            courtsRaw.map((c, index) => {
              const detail = detailResults[index]?.status === "fulfilled" ? detailResults[index].value : {};
              return {
                ...c,
                ...detail,
                id: c.id,
                venueId: c.venueId,
                sportId: c.sportId,
                name: c.name,
                image: c.imageUrl || getDefaultCourtImage(),
                courtType: formatCourtType(detail.courtType ?? c.courtType),
                capacity:
                  (detail.capacity ?? c.capacity)
                    ? `${detail.capacity ?? c.capacity} người`
                    : "Chưa cập nhật",
                minPrice: detail.minPrice ?? c.minPrice,
                schedules: detail.schedules || [],
                scheduleSummary: formatCourtScheduleSummary(detail.schedules),
              };
            })
          );
        } else {
          setVenueCourts([]);
        }

        if (sportsRes.status === "fulfilled" && Array.isArray(sportsRes.value)) {
          setSportsList(sportsRes.value);
        } else {
          setSportsList([]);
        }
      })
      .catch((err) => {
        if (active) setError(err.message || "Lỗi khi tải dữ liệu cơ sở.");
      })
      .finally(() => {
        if (active) setIsLoading(false);
      });

    const refreshFacilities = async () => {
      // 1. Cập nhật tức thì từ localStorage nếu cùng trình duyệt
      setVenue((prev) => {
        if (!prev) return prev;
        return {
          ...prev,
          facilityList: getVenueActiveFacilityNames(prev.id, prev.rawDescription),
        };
      });
      // 2. Đồng bộ từ Backend API để cập nhật chuẩn xác kể cả khi mở ở trình duyệt / tab ẩn danh khác
      try {
        const latestVenue = await getVenue(id);
        if (!active || !latestVenue) return;
        const cleanDesc =
          cleanVenueDescription(latestVenue.description) ||
          "Cơ sở thể thao hiện đại, dịch vụ tiêu chuẩn phục vụ cộng đồng người chơi.";
        const latestFacilities = getVenueActiveFacilityNames(latestVenue.id, latestVenue.description);
        setVenue((prev) => {
          if (!prev) return prev;
          return {
            ...prev,
            name: latestVenue.name || prev.name,
            image: latestVenue.imageUrl || latestVenue.image || getDefaultVenueImage(),
            description: cleanDesc,
            rawDescription: latestVenue.description || "",
            address:
              [latestVenue.address, latestVenue.ward, latestVenue.district, latestVenue.city]
                .filter(Boolean)
                .join(", ") || prev.address,
            latitude: latestVenue.latitude ?? prev.latitude,
            longitude: latestVenue.longitude ?? prev.longitude,
            openTime: latestVenue.openTime ? formatVenueTime(latestVenue.openTime) : prev.openTime,
            closeTime: latestVenue.closeTime ? formatVenueTime(latestVenue.closeTime) : prev.closeTime,
            phone: latestVenue.phoneNumber || prev.phone,
            facilityList: latestFacilities,
          };
        });
      } catch (error) {
        if (active) setError(apiError(error));
      }
    };

    const pollTimer = setInterval(refreshFacilities, 2500);
    window.addEventListener("storage", refreshFacilities);
    window.addEventListener("focus", refreshFacilities);
    document.addEventListener("visibilitychange", refreshFacilities);

    return () => {
      active = false;
      clearInterval(pollTimer);
      window.removeEventListener("storage", refreshFacilities);
      window.removeEventListener("focus", refreshFacilities);
      document.removeEventListener("visibilitychange", refreshFacilities);
    };
  }, [id]);

  const reviewCourt = venueCourts.find((court) => String(court.id) === reviewCourtId) || venueCourts[0];

  if (isLoading || (venue && String(venue.id) !== String(id))) {
    return (
      <div className="py-20 text-center">
        <div className="inline-block animate-spin rounded-full h-8 w-8 border-b-2 border-foreground mb-4"></div>
        <p className="text-sm text-muted-foreground">Đang tải dữ liệu cơ sở thể thao...</p>
      </div>
    );
  }

  if (error || !venue) {
    return (
      <div className="py-20 text-center space-y-4">
        <AlertCircle className="mx-auto size-10 text-muted-foreground" />
        <h2 className="text-xl font-bold">{error || "Không tìm thấy cơ sở"}</h2>
        <Button asChild variant="outline">
          <Link to="/venues">Quay lại danh sách cơ sở</Link>
        </Button>
      </div>
    );
  }

  const directionsUrl =
    venue.latitude != null && venue.longitude != null
      ? `https://www.google.com/maps/dir/?api=1&destination=${venue.latitude},${venue.longitude}`
      : `https://www.google.com/maps/search/?api=1&query=${encodeURIComponent(venue.address)}`;
  const copyAddress = async () => {
    try {
      await navigator.clipboard.writeText(venue.address);
      setAddressCopied(true);
      window.setTimeout(() => setAddressCopied(false), 1800);
    } catch {
      setAddressCopied(false);
    }
  };

  return (
    <div className="py-8 bg-background">
      <div className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8 space-y-6">
        {/* Breadcrumb */}
        <div className="flex items-center gap-2 text-xs text-muted-foreground">
          <Link to="/" className="hover:text-foreground">
            Khám phá
          </Link>
          <ChevronRight className="size-3" />
          <Link to="/venues" className="hover:text-foreground">
            Danh sách cơ sở
          </Link>
          <ChevronRight className="size-3" />
          <span className="font-semibold text-foreground">{venue.name}</span>
        </div>

        {/* Venue Title & Info */}
        <div className="space-y-1.5">
          <h1 className="text-3xl font-extrabold tracking-tight text-foreground">{venue.name}</h1>
          <VenueRating averageRating={venue.averageRating} publicReviewCount={venue.publicReviewCount} />
          <p className="text-xs text-muted-foreground max-w-2xl">{venue.description}</p>
        </div>

        {/* Hero Gallery Grid */}
        <div className="grid grid-cols-1 md:grid-cols-12 gap-6">
          <div className="md:col-span-8 aspect-[16/10] rounded-2xl overflow-hidden border border-border shadow-xs relative bg-muted">
            <img
              src={venue.image}
              alt={venue.name}
              className="size-full object-cover"
              onError={(e) => {
                if (!e.currentTarget.src.endsWith(getDefaultVenueImage()))
                  e.currentTarget.src = getDefaultVenueImage();
              }}
            />
            <div className="absolute top-4 left-4 bg-black/70 backdrop-blur-md rounded-full px-3 py-1 text-xs font-bold text-white border border-white/20">
              PLAY MOVE BELONG
            </div>
          </div>

          <div className="md:col-span-4 space-y-4 flex flex-col justify-center">
            <Card className="rounded-2xl border-border bg-card shadow-xs">
              <CardContent className="p-6 space-y-4 text-xs">
                <div className="space-y-1.5">
                  <div className="flex items-center justify-between gap-2">
                    <span className="font-bold text-muted-foreground uppercase tracking-wider block text-[10px]">
                      Hẹn bạn tại đây
                    </span>
                    <span
                      className="size-2 rounded-full bg-emerald-500 shadow-[0_0_0_4px_rgba(16,185,129,0.12)]"
                      aria-hidden="true"
                    />
                  </div>
                  <h2 className="flex items-center gap-2 text-base font-extrabold text-foreground">
                    <MapPin className="size-4 text-primary" /> Vị trí &amp; chỉ đường
                  </h2>
                  <div className="rounded-xl border border-primary/30 bg-primary/5 p-3">
                    <span className="font-bold text-muted-foreground uppercase tracking-wider block text-[9px]">
                      Địa chỉ cơ sở
                    </span>
                    <a
                      className="mt-1 block font-semibold leading-5 text-foreground hover:text-primary hover:underline"
                      href={directionsUrl}
                      target="_blank"
                      rel="noreferrer"
                    >
                      {venue.address}
                    </a>
                  </div>
                  <div className="grid grid-cols-2 gap-2">
                    <a
                      className="inline-flex items-center justify-center gap-1.5 rounded-lg bg-emerald-950 px-3 py-2.5 text-xs font-bold text-white hover:bg-emerald-900"
                      href={directionsUrl}
                      target="_blank"
                      rel="noreferrer"
                    >
                      <Navigation className="size-3.5" /> Chỉ đường
                    </a>
                    <button
                      type="button"
                      className="inline-flex items-center justify-center gap-1.5 rounded-lg border border-border px-3 py-2.5 text-xs font-bold text-foreground hover:bg-muted"
                      onClick={copyAddress}
                    >
                      {addressCopied ? "Đã sao chép" : "Sao chép địa chỉ"}
                    </button>
                  </div>
                  <p className="text-center text-[10px] text-muted-foreground">
                    Chọn phương tiện và lộ trình trên Google Maps.
                  </p>
                </div>

                <div className="space-y-1.5 border-t border-border pt-3">
                  <span className="font-bold text-muted-foreground uppercase tracking-wider block text-[10px]">
                    Giờ mở cửa
                  </span>
                  <p className="font-medium text-foreground flex items-center gap-2">
                    <Clock className="size-4 text-muted-foreground shrink-0" />
                    {venue.openTime && venue.closeTime
                      ? `${venue.openTime} – ${venue.closeTime} (theo giờ cơ sở)`
                      : "Chưa cập nhật giờ mở cửa"}
                  </p>
                </div>

                <div className="space-y-1.5 border-t border-border pt-3">
                  <span className="font-bold text-muted-foreground uppercase tracking-wider block text-[10px]">
                    Điện thoại
                  </span>
                  <p className="font-semibold text-foreground flex items-center gap-2 font-mono">
                    <Phone className="size-4 text-muted-foreground shrink-0" />
                    {venue.phone}
                  </p>
                </div>
              </CardContent>
            </Card>

            <Card className="rounded-2xl border-border bg-card shadow-xs">
              <CardContent className="p-5 text-xs space-y-2">
                <span className="font-bold text-muted-foreground uppercase tracking-wider block text-[10px]">
                  Tiện ích cơ sở
                </span>
                <div className="flex flex-wrap gap-1.5">
                  {Array.isArray(venue.facilityList) && venue.facilityList.length > 0 ? (
                    venue.facilityList.map((name, i) => (
                      <span
                        key={i}
                        className="rounded-full bg-primary/10 border border-primary/30 px-3 py-1 font-semibold text-foreground text-[11px]"
                      >
                        ✓ {name}
                      </span>
                    ))
                  ) : (
                    <span className="text-muted-foreground italic text-[11px]">
                      Chưa có tiện ích nào được bật cho cơ sở này.
                    </span>
                  )}
                </div>
              </CardContent>
            </Card>
          </div>
        </div>

        {/* Section: Các sân tại cơ sở */}
        <div className="space-y-4 pt-6 border-t border-border">
          <div className="flex items-center justify-between">
            <h2 className="text-xl font-bold tracking-tight text-foreground">Các sân tại cơ sở</h2>
            <span className="text-xs text-muted-foreground font-mono">{venueCourts.length} sân có sẵn</span>
          </div>

          {venueCourts.length === 0 ? (
            <div className="rounded-2xl border border-dashed border-border p-8 text-center text-sm text-muted-foreground">
              Cơ sở này hiện chưa có sân nào khả dụng. Vui lòng quay lại sau!
            </div>
          ) : (
            <div className="grid grid-cols-1 md:grid-cols-3 gap-6">
              {venueCourts.map((court) => {
                const sport = sportsList.find((s) => s.id === court.sportId);
                return (
                  <Card
                    key={court.id}
                    className="rounded-2xl border-border bg-card shadow-xs hover:shadow-md hover:border-foreground/30 transition-all duration-200 overflow-hidden group"
                  >
                    <div className="aspect-[16/10] overflow-hidden relative bg-muted">
                      <img
                        src={court.image}
                        alt={court.name}
                        className="size-full object-cover transition-transform duration-300 group-hover:scale-105"
                        onError={(e) => {
                          if (!e.currentTarget.src.endsWith(getDefaultCourtImage()))
                            e.currentTarget.src = getDefaultCourtImage();
                        }}
                      />
                    </div>
                    <CardContent className="p-4 space-y-3">
                      <div>
                        <h3 className="font-bold text-base text-foreground truncate">{court.name}</h3>
                        <div className="flex items-center gap-2 text-xs text-muted-foreground mt-1">
                          <span>🏸 {sport?.name || "Thể thao"}</span>
                          <span>• {court.courtType}</span>
                          <span>• {court.capacity}</span>
                        </div>
                      </div>

                      <div className="border-t border-border pt-3 space-y-2">
                        <p className="text-xs text-muted-foreground flex items-start gap-1.5">
                          <Clock className="size-3.5 shrink-0 mt-0.5" />
                          <span>
                            <strong className="text-foreground">Giờ chơi:</strong> {court.scheduleSummary}
                          </span>
                        </p>
                        <div className="flex items-center justify-between gap-3">
                          <span className="text-xs text-muted-foreground">
                            {"Từ "}
                            <strong className="text-foreground font-mono text-sm">
                              {court.minPrice == null
                                ? "Chưa có bảng giá"
                                : `${formatVND(court.minPrice)}/khung giờ`}
                            </strong>
                          </span>
                          <Button
                            asChild
                            size="sm"
                            className="font-bold px-4 rounded-full bg-foreground text-background hover:bg-foreground/90"
                          >
                            <Link to={`/court-booking/${court.id}`}>Xem lịch trống</Link>
                          </Button>
                        </div>
                      </div>
                    </CardContent>
                  </Card>
                );
              })}
            </div>
          )}
        </div>

        <section
          aria-labelledby="venue-reviews-title"
          className="space-y-4 rounded-2xl border border-border bg-card p-5 sm:p-6"
        >
          <h2 id="venue-reviews-title" className="text-xl font-bold tracking-tight text-foreground">
            Đánh giá theo sân
          </h2>
          {reviewCourt ? (
            <>
              {venueCourts.length > 1 ? (
                <label className="flex flex-col gap-2 text-sm font-semibold sm:max-w-md">
                  <span>Chọn sân để xem đánh giá</span>
                  <Select2
                    value={String(reviewCourt.id)}
                    onChange={(event) => setReviewCourtId(event.target.value)}
                    className="h-10 rounded-lg border border-border bg-card px-3 text-foreground"
                  >
                    {venueCourts.map((court) => (
                      <option key={court.id} value={String(court.id)}>
                        {court.name}
                      </option>
                    ))}
                  </Select2>
                </label>
              ) : (
                <p className="text-sm font-semibold">{reviewCourt.name}</p>
              )}
              <CourtReviews key={`${id}:${reviewCourt.id}`} courtId={reviewCourt.id} />
            </>
          ) : (
            <p className="text-sm text-muted-foreground">Chưa có sân để hiển thị đánh giá.</p>
          )}
        </section>
      </div>
    </div>
  );
}
