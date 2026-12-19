import { Select2 } from '@/components/ui/select2';
import { useState } from 'react';
import { Link, useParams, useSearchParams } from 'react-router-dom';
import { MapPin, ArrowRight, Clock } from 'lucide-react';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { Field, RemoteState, selectClass, useRemote } from '@/components/shared/venue-api';
import SearchableSelect from '@/components/shared/SearchableSelect';
import {
  getAvailability,
  getCourt,
  getCourts,
  getDefaultCourtImage,
  getDefaultVenueImage,
  getSports,
  getVenue,
  getVenues,
  localDate,
  money,
  timeText,
} from '@/services/venueService';
import { apiError, reserveCourt } from '@/services/venueService';
import { isAuthenticated } from '@/services/authz';
import { VenueAreaMap } from './venue-area-map';
import AddressFilters from '@/components/shared/AddressFilters';

const emptyFilters = {
  keyword: "",
  sportId: "",
  city: "all",
  district: "all",
  ward: "all",
  courtType: "",
  minCapacity: "",
  minPrice: "",
  maxPrice: "",
  date: "",
  startTime: "",
  endTime: "",
  onlyAvailable: false,
  sortBy: "name",
};
const pageSize = 12;
const days = ["Chủ nhật", "Thứ hai", "Thứ ba", "Thứ tư", "Thứ năm", "Thứ sáu", "Thứ bảy"];
const address = (venue) =>
  [venue.address || venue.venueAddress, venue.ward, venue.district, venue.city].filter(Boolean).join(", ");

function Photo({ src, name }) {
  return src ? (
    <img src={src} alt={name} className="aspect-[16/9] w-full object-cover rounded-t-xl" loading="lazy" />
  ) : (
    <div className="aspect-[16/9] rounded-t-xl bg-gradient-to-br from-emerald-950 to-emerald-700 flex items-end p-6 text-white">
      <span className="text-xl font-semibold">{name}</span>
    </div>
  );
}

export function VenueCatalog() {
  const [searchParams] = useSearchParams();
  const initial = {
    ...emptyFilters,
    city: searchParams.get("city") || "all",
    district: searchParams.get("district") || "all",
    ward: searchParams.get("ward") || "all",
    sportId: /^\d+$/.test(searchParams.get("sport") || "") ? searchParams.get("sport") : "",
  };
  const [draft, setDraft] = useState(initial);
  const [filters, setFilters] = useState(initial);
  const [view, setView] = useState("court");
  const [page, setPage] = useState(1);
  const sports = useRemote(getSports);
  const mapVenues = useRemote(getVenues);
  const resource = useRemote(async () => {
    const params = Object.fromEntries(
      Object.entries(filters).filter(([, value]) => value !== "" && value !== false && value !== "all")
    );
    if (view === "court") return getCourts({ ...params, pageNumber: page, pageSize });
    const venues = await getVenues({
      keyword: filters.keyword,
      city: params.city,
      district: params.district,
      ward: filters.ward === "all" ? "" : filters.ward,
    });
    return {
      items: venues.slice((page - 1) * pageSize, page * pageSize),
      totalItems: venues.length,
      totalPages: Math.ceil(venues.length / pageSize),
    };
  }, [filters, view, page]);
  const change = (key, value) => setDraft((current) => ({ ...current, [key]: value }));
  return (
    <main className="mx-auto max-w-7xl px-4 py-8 space-y-6">
      <header className="flex flex-wrap items-end justify-between gap-4 border-b pb-6">
        <div>
          <p className="text-xs uppercase tracking-widest text-muted-foreground">Khám phá SportHub</p>
          <h1 className="text-3xl font-bold mt-2">Tìm sân cho trận đấu tiếp theo</h1>
          <p className="text-muted-foreground mt-2">Tra cứu địa chỉ, lịch hoạt động và giá từ hệ thống.</p>
        </div>
        <div className="flex gap-2">
          {[
            ["court", "Sân thể thao"],
            ["venue", "Cơ sở"],
          ].map(([key, label]) => (
            <Button
              key={key}
              variant={view === key ? "default" : "outline"}
              onClick={() => {
                setView(key);
                setPage(1);
              }}
            >
              {label}
            </Button>
          ))}
        </div>
      </header>
      <VenueAreaMap
        venues={mapVenues.data || []}
        loading={mapVenues.loading}
        error={mapVenues.error}
        area={{ city: filters.city, district: filters.district, ward: filters.ward }}
      />
      <Card>
        <CardContent className="p-5">
          <form
            onSubmit={(event) => {
              event.preventDefault();
              setPage(1);
              setFilters({ ...draft });
            }}
            className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4"
          >
            <Field
              label="Tên hoặc địa chỉ"
              value={draft.keyword}
              onChange={(value) => change("keyword", value)}
            />
            <AddressFilters
              city={draft.city}
              district={draft.district}
              ward={draft.ward}
              onCityChange={(value) => change("city", value)}
              onDistrictChange={(value) => change("district", value)}
              onWardChange={(value) => change("ward", value)}
            />
            {view === "court" && (
              <>
                <label className="grid gap-1.5 text-sm font-medium">
                  Môn thể thao
                  <SearchableSelect
                    ariaLabel="Môn thể thao"
                    searchLabel="Tìm môn thể thao"
                    value={draft.sportId}
                    options={[
                      { value: "", label: "Tất cả môn" },
                      ...(sports.data || []).map((sport) => ({ value: String(sport.id), label: sport.name })),
                    ]}
                    onChange={(value) => change("sportId", value)}
                    selectedLabel="Tất cả môn"
                    placeholder="Tất cả môn"
                    className={selectClass}
                  />
                </label>
                <Field
                  label="Loại sân"
                  value={draft.courtType}
                  onChange={(value) => change("courtType", value)}
                />
                <Field
                  label="Sức chứa tối thiểu"
                  type="number"
                  min="1"
                  max="10000"
                  value={draft.minCapacity}
                  onChange={(value) => change("minCapacity", value)}
                />
                <label className="grid gap-1.5 text-sm font-medium">
                  Sắp xếp
                  <Select2
                    className={selectClass}
                    value={draft.sortBy}
                    onChange={(event) => change("sortBy", event.target.value)}
                  >
                    <option value="name">Tên sân</option>
                    <option value="price_asc">Giá tăng dần</option>
                    <option value="price_desc">Giá giảm dần</option>
                    <option value="newest">Mới nhất</option>
                  </Select2>
                </label>
                <Field
                  label="Giá từ (đ)"
                  type="number"
                  min="0"
                  value={draft.minPrice}
                  onChange={(value) => change("minPrice", value)}
                />
                <Field
                  label="Giá đến (đ)"
                  type="number"
                  min="0"
                  value={draft.maxPrice}
                  onChange={(value) => change("maxPrice", value)}
                />
                <Field
                  label="Ngày chơi"
                  type="date"
                  min={localDate()}
                  value={draft.date}
                  onChange={(value) => change("date", value)}
                  required={draft.onlyAvailable || Boolean(draft.startTime || draft.endTime)}
                />
                <label className="flex items-center gap-2 text-sm">
                  <input
                    type="checkbox"
                    checked={draft.onlyAvailable}
                    onChange={(event) => change("onlyAvailable", event.target.checked)}
                  />
                  Chỉ sân còn khung giờ trống
                </label>
                <Field
                  label="Khung giờ bắt đầu từ"
                  type="time"
                  value={draft.startTime}
                  onChange={(value) => change("startTime", value)}
                  required={Boolean(draft.endTime)}
                />
                <Field
                  label="Khung giờ kết thúc trước"
                  type="time"
                  value={draft.endTime}
                  onChange={(value) => change("endTime", value)}
                  required={Boolean(draft.startTime)}
                />
              </>
            )}
            <div className="flex items-end gap-3">
              <Button type="submit">Tìm kiếm</Button>
              <Button
                type="button"
                variant="outline"
                onClick={() => {
                  setDraft(emptyFilters);
                  setFilters(emptyFilters);
                  setPage(1);
                }}
              >
                Đặt lại
              </Button>
            </div>
          </form>
        </CardContent>
      </Card>
      {sports.error && <RemoteState resource={sports} />}
      <RemoteState resource={resource} />
      {resource.data && (
        <>
          <p className="text-sm text-muted-foreground">
            {resource.data.totalItems} kết quả · Trang {page}/{Math.max(1, resource.data.totalPages)}
          </p>
          <div className="grid gap-5 sm:grid-cols-2 lg:grid-cols-3">
            {resource.data.items.map((item) => (
              <Card key={item.id} className="overflow-hidden">
                <Photo
                  src={item.imageUrl || (view === "court" ? getDefaultCourtImage() : getDefaultVenueImage())}
                  name={item.name}
                />
                <CardHeader>
                  <CardTitle>{item.name}</CardTitle>
                </CardHeader>
                <CardContent className="space-y-3">
                  <p className="flex gap-2 text-sm">
                    <MapPin className="size-4 shrink-0 mt-0.5" />
                    {address(item)}
                  </p>
                  {view === "court" ? (
                    <>
                      <p className="text-sm text-muted-foreground">
                        {item.courtType || "Sân thể thao"} · {item.capacity ?? "—"} người · {item.status}
                      </p>
                      <p className="font-semibold">
                        {money(item.minPrice)}
                        {item.minPrice != null && " / khung giờ (tham khảo)"}
                      </p>
                      <Link
                        className="inline-flex items-center gap-2 text-primary font-medium"
                        to={`/court-booking/${item.id}`}
                      >
                        Xem lịch & giá <ArrowRight className="size-4" />
                      </Link>
                      <Link className="block text-sm underline" to={`/venues/${item.venueId}`}>
                        {item.venueName}
                      </Link>
                    </>
                  ) : (
                    <>
                      <p>{item.totalCourts} sân</p>
                      <Link
                        className="inline-flex items-center gap-2 text-primary font-medium"
                        to={`/venues/${item.id}`}
                      >
                        Xem cơ sở <ArrowRight className="size-4" />
                      </Link>
                    </>
                  )}
                </CardContent>
              </Card>
            ))}
          </div>
          {!resource.data.items.length && <p>Không có kết quả phù hợp. Hãy thử thay đổi bộ lọc.</p>}
          <nav aria-label="Phân trang" className="flex items-center justify-center gap-4">
            <Button variant="outline" disabled={page <= 1} onClick={() => setPage((current) => current - 1)}>
              Trang trước
            </Button>
            <span>{page}</span>
            <Button
              variant="outline"
              disabled={page >= resource.data.totalPages}
              onClick={() => setPage((current) => current + 1)}
            >
              Trang sau
            </Button>
          </nav>
        </>
      )}
    </main>
  );
}

export function PublicVenueDetail() {
  const { id } = useParams();
  const [page, setPage] = useState(1);
  const venue = useRemote(() => getVenue(id), [id]);
  const courts = useRemote(() => getCourts({ venueId: id, pageNumber: page, pageSize }), [id, page]);
  return (
    <main className="mx-auto max-w-7xl px-4 py-8 space-y-6">
      <Link className="underline" to="/venues">
        Tất cả cơ sở & sân
      </Link>
      <RemoteState resource={venue} />
      {venue.data && (
        <Card>
          <Photo src={venue.data.imageUrl || getDefaultVenueImage()} name={venue.data.name} />
          <CardHeader>
            <CardTitle className="text-3xl">{venue.data.name}</CardTitle>
          </CardHeader>
          <CardContent className="space-y-3">
            <p>{address(venue.data)}</p>
            <p>{venue.data.description}</p>
            <p>Liên hệ: {venue.data.phoneNumber || "Chưa cập nhật"}</p>
            {venue.data.openTime && (
              <p>
                Giờ cơ sở: {timeText(venue.data.openTime)} - {timeText(venue.data.closeTime)}
              </p>
            )}
          </CardContent>
        </Card>
      )}
      <h2 className="text-xl font-semibold">Các sân tại cơ sở</h2>
      <RemoteState resource={courts} />
      <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
        {courts.data?.items.map((court) => (
          <Card key={court.id}>
            <CardHeader>
              <CardTitle>{court.name}</CardTitle>
            </CardHeader>
            <CardContent className="space-y-3">
              <p>
                {court.courtType || "Sân thể thao"} · {court.capacity ?? "—"} người · {court.status}
              </p>
              <p>{money(court.minPrice)}</p>
              <Link className="underline" to={`/court-booking/${court.id}`}>
                Xem lịch hoạt động & giá
              </Link>
            </CardContent>
          </Card>
        ))}
      </div>
      {courts.data && !courts.data.items.length && <p>Chưa có sân đang hoạt động.</p>}
      {courts.data?.totalPages > 1 && (
        <nav className="flex gap-3">
          <Button disabled={page <= 1} onClick={() => setPage((current) => current - 1)}>
            Trước
          </Button>
          <Button disabled={page >= courts.data.totalPages} onClick={() => setPage((current) => current + 1)}>
            Sau
          </Button>
        </nav>
      )}
    </main>
  );
}

export function PublicCourtDetail() {
  const { courtId } = useParams();
  const court = useRemote(() => getCourt(courtId), [courtId]);
  return (
    <main className="mx-auto max-w-6xl px-4 py-8 space-y-6">
      <Link className="underline" to="/venues">
        Tìm sân
      </Link>
      <RemoteState resource={court} />
      {court.data && (
        <>
          <Card>
            <Photo src={court.data.imageUrl || getDefaultCourtImage()} name={court.data.name} />
            <CardHeader>
              <CardTitle className="text-3xl">{court.data.name}</CardTitle>
            </CardHeader>
            <CardContent className="space-y-3">
              <Link className="underline" to={`/venues/${court.data.venueId}`}>
                {court.data.venueName}
              </Link>
              <p>{address(court.data)}</p>
              <p>{court.data.description}</p>
              <p>
                {court.data.courtType || "Sân thể thao"} · Sức chứa: {court.data.capacity ?? "chưa cập nhật"}
                {" · "}
                {court.data.status}
              </p>
            </CardContent>
          </Card>
          <Card>
            <CardHeader>
              <CardTitle>Lịch hoạt động</CardTitle>
            </CardHeader>
            <CardContent className="grid gap-3 sm:grid-cols-2">
              {court.data.schedules.map((schedule) => (
                <p key={schedule.dayOfWeek} className="flex items-center gap-2">
                  <Clock className="size-4" />
                  {days[schedule.dayOfWeek]}
                  {": "}
                  {schedule.isClosed
                    ? "Đóng cửa"
                    : `${timeText(schedule.openTime)} - ${timeText(schedule.closeTime)}`}
                </p>
              ))}
              {!court.data.schedules.length && <p>Chưa cấu hình lịch hoạt động.</p>}
            </CardContent>
          </Card>
          <AvailabilityPicker key={courtId} courtId={Number(courtId)} />
        </>
      )}
    </main>
  );
}

function AvailabilityPicker({ courtId }) {
  const [date, setDate] = useState(localDate);
  const [selected, setSelected] = useState([]);
  const [note, setNote] = useState("");
  const [requestId, setRequestId] = useState(() => crypto.randomUUID());
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [receipt, setReceipt] = useState(null);
  const slots = useRemote(() => getAvailability(courtId, date), [courtId, date]);
  const chosen = slots.data?.filter((slot) => slot.isAvailable && selected.includes(slot.timeSlotId)) || [];
  const reserve = async () => {
    if (busy || !chosen.length) return;
    setBusy(true);
    setError("");
    try {
      const result = await reserveCourt(courtId, {
        date,
        timeSlotIds: chosen.map((slot) => slot.timeSlotId),
        note: note || null,
        requestId,
        expectedTotal: Math.round(chosen.reduce((total, slot) => total + slot.price, 0) * 100) / 100,
      });
      setReceipt(result);
      setSelected([]);
      setNote("");
      setRequestId(crypto.randomUUID());
      slots.reload();
    } catch (failure) {
      setError(apiError(failure));
      if (failure.response?.status === 409) {
        setSelected([]);
        setRequestId(crypto.randomUUID());
        slots.reload();
      }
    } finally {
      setBusy(false);
    }
  };
  return (
    <Card>
      <CardHeader>
        <CardTitle>Khung giờ & giá theo ngày</CardTitle>
      </CardHeader>
      <CardContent className="space-y-4">
        <Field
          label="Ngày chơi (giờ Việt Nam)"
          type="date"
          min={localDate()}
          disabled={busy}
          value={date}
          onChange={(value) => {
            setDate(value);
            setSelected([]);
            setRequestId(crypto.randomUUID());
            setError("");
          }}
        />
        <RemoteState resource={slots} />
        <div className="grid gap-3 sm:grid-cols-3 lg:grid-cols-4">
          {slots.data?.map((slot) => (
            <Button
              key={slot.timeSlotId}
              className="h-auto py-4 flex-col gap-1"
              variant={selected.includes(slot.timeSlotId) ? "default" : "outline"}
              disabled={busy || !slot.isAvailable}
              aria-pressed={selected.includes(slot.timeSlotId)}
              onClick={() => {
                setRequestId(crypto.randomUUID());
                setSelected((current) =>
                  current.includes(slot.timeSlotId)
                    ? current.filter((id) => id !== slot.timeSlotId)
                    : [...current, slot.timeSlotId]
                );
              }}
            >
              <span>
                {timeText(slot.startTime)} - {timeText(slot.endTime)}
              </span>
              <span>{money(slot.price)}</span>
              {!slot.isAvailable && <span>Không khả dụng</span>}
            </Button>
          ))}
        </div>
        {slots.data && !slots.data.length && (
          <p>Không có khung giờ mở cửa với bảng giá hiệu lực trong ngày này.</p>
        )}
        {error && (
          <p role="alert" className="text-destructive">
            {error}
          </p>
        )}
        {receipt && (
          <div role="status" className="rounded-lg border p-4 space-y-2">
            <p>
              Mã đặt sân: <strong className="break-all">{receipt.bookingCode}</strong>
            </p>
            <p>
              {receipt.status} · {money(receipt.totalAmount)}
            </p>
            <p>
              Đã lưu vào hệ thống. Vui lòng giữ mã này để cơ sở xác nhận. Chưa thanh toán; không chuyển sang
              trang thanh toán dữ liệu mẫu.
            </p>
          </div>
        )}
        {chosen.length > 0 && (
          <div className="rounded-lg border p-4 space-y-2">
            <p>
              {chosen.length}
              {" khung giờ · Tạm tính: "}
              <strong>{money(chosen.reduce((total, slot) => total + slot.price, 0))}</strong>
            </p>
            <p className="text-sm text-muted-foreground">
              Hệ thống kiểm tra lại lịch và giá khi xác nhận. Booking mới chờ cơ sở duyệt; chưa bao gồm
              voucher/thanh toán.
            </p>
            <Field
              label="Ghi chú"
              maxLength={500}
              disabled={busy}
              value={note}
              onChange={(value) => {
                setNote(value);
                setRequestId(crypto.randomUUID());
              }}
            />
            {isAuthenticated() ? (
              <Button disabled={busy || chosen.length > 24} onClick={reserve}>
                {busy ? "Đang ghi nhận…" : "Xác nhận đặt sân"}
              </Button>
            ) : (
              <Link className="underline" to="/login">
                Đăng nhập để xác nhận đặt sân
              </Link>
            )}
          </div>
        )}
      </CardContent>
    </Card>
  );
}
