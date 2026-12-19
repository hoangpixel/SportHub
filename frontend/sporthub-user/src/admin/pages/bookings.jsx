import { Select2 } from '@/components/ui/select2';
import { useEffect, useState } from 'react';
import { Link, useLocation, useSearchParams } from 'react-router-dom';
import {
  CalendarClock,
  CheckCircle2,
  ChevronLeft,
  ChevronRight,
  Hourglass,
  Info,
  RotateCw,
  XCircle,
} from 'lucide-react';
import { PageHeader, StatCard } from '@/components/shared';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import {
  BookingsTable,
  formatBookingDate,
  formatBookingMoney,
} from '@/admin/components/bookings/bookings-table';
import { listAdminBookings } from '@/services/adminBookingsService';
import { venueDate } from '@/services/court-contract.mjs';
import { CreateCustomerBooking } from '@/admin/components/bookings/create-customer-booking';
import { RecurringRequestInbox } from '@/admin/components/bookings/recurring-request-inbox';
import { hasRole } from '@/services/authz';
import { Tooltip, TooltipTrigger, TooltipContent, TooltipProvider } from '@/components/ui/tooltip';

const PAGE_SIZE = 20;

function monthBounds(year, month) {
  const mm = String(month).padStart(2, "0");
  const lastDay = new Date(Date.UTC(year, month, 0)).getUTCDate();
  return {
    dateFrom: `${year}-${mm}-01`,
    dateTo: `${year}-${mm}-${String(lastDay).padStart(2, "0")}`,
  };
}

function currentMonthBounds() {
  const [y, m] = venueDate().split("-").map(Number);
  return monthBounds(y, m);
}

function shiftMonth(dateFrom, delta) {
  const [y, m] = dateFrom.split("-").map(Number);
  const d = new Date(Date.UTC(y, m - 1 + delta, 1));
  return monthBounds(d.getUTCFullYear(), d.getUTCMonth() + 1);
}

function defaultFilters(initialType = "ALL") {
  const { dateFrom, dateTo } = currentMonthBounds();
  const normalizedType = ["PRIVATE", "OPEN_PLAY"].includes(String(initialType || "").toUpperCase())
    ? String(initialType).toUpperCase()
    : "ALL";
  return {
    page: 1,
    pageSize: PAGE_SIZE,
    dateFrom,
    dateTo,
    venueId: "",
    courtId: "",
    code: "",
    customer: "",
    status: "ALL",
    type: normalizedType,
  };
}

function loadFailure(error) {
  const status = error.response?.status;
  if (status === 401) return { message: "Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.", login: true };
  if (status === 403) return { message: "Bạn không có quyền xem danh sách đặt sân." };
  if (status === 404 && error.response.data?.code === "VENUE_OUT_OF_SCOPE")
    return { message: "Cơ sở đã chọn không còn trong phạm vi truy cập.", invalidVenue: true };
  if (status === 404)
    return { message: "API quản lý đặt sân chưa khả dụng. Vui lòng kiểm tra phiên bản API đang chạy." };
  if (status === 400)
    return { message: error.response?.data?.message || "Bộ lọc ngày chơi không hợp lệ (tối đa 366 ngày)." };
  return { message: "Không tải được danh sách đặt sân. Vui lòng thử lại." };
}

export default function BookingsPage() {
  const { state } = useLocation();
  const [searchParams] = useSearchParams();
  const createdBooking = state?.createdBooking;
  const urlType = searchParams.get("type");

  const isAdmin = hasRole(["ADMIN"]);
  const canViewRecurring = isAdmin || hasRole(["OWNER"]);
  const recurring = canViewRecurring && searchParams.get("tab") === "recurring";

  const [initial] = useState(() => {
    const base = defaultFilters(urlType);

    if (createdBooking) {
      return {
        filters: {
          ...base,
          dateFrom: createdBooking.date,
          dateTo: createdBooking.date,
          page: 1,
        },
        bookingId: createdBooking.id,
      };
    }

    const date = searchParams.get("date");
    const from = searchParams.get("from") || date;
    const to = searchParams.get("to") || date;
    const venueId = searchParams.get("venueId");
    const bookingId = searchParams.get("bookingId");

    if (from || to || venueId || bookingId) {
      return {
        filters: {
          ...base,
          ...(from ? { dateFrom: from } : {}),
          ...(to ? { dateTo: to } : {}),
          ...(venueId ? { venueId: String(venueId) } : {}),
          page: 1,
        },
        bookingId: bookingId ? Number(bookingId) || bookingId : null,
      };
    }

    return { filters: base, bookingId: null };
  });

  const [filters, setFilters] = useState(initial.filters);
  const [draft, setDraft] = useState(initial.filters);
  const [detailId, setDetailId] = useState(initial.bookingId);

  useEffect(() => {
    if (!urlType) return;
    const normalized = ["PRIVATE", "OPEN_PLAY"].includes(urlType.toUpperCase())
      ? urlType.toUpperCase()
      : "ALL";
    setDraft((current) => (current.type === normalized ? current : { ...current, type: normalized }));
    setFilters((current) =>
      current.type === normalized ? current : { ...current, type: normalized, page: 1 }
    );
  }, [urlType]);

  const [revision, setRevision] = useState(0);
  const [result, setResult] = useState(null);
  const [venues, setVenues] = useState([]);
  const [courts, setCourts] = useState([]);
  const [allVenues, setAllVenues] = useState(true);
  const [failure, setFailure] = useState(null);
  const [settled, setSettled] = useState(null);

  const data = result?.filters === filters && result.revision === revision ? result.data : null;
  const error = failure?.filters === filters && failure.revision === revision ? failure : null;
  const loading = settled?.filters !== filters || settled.revision !== revision;

  useEffect(() => {
    if (recurring) return;
    const controller = new AbortController();
    listAdminBookings({ ...filters, newestFirst: true }, controller.signal)
      .then((res) => {
        if (!controller.signal.aborted) {
          setResult({ filters, revision, data: res });
          setVenues(res.venues ?? []);
          setCourts(res.courts ?? []);
          setAllVenues(Boolean(res.allVenues));
          setFailure(null);
        }
      })
      .catch((err) => {
        if (controller.signal.aborted) return;
        setResult(null);
        const parsed = loadFailure(err);
        if (parsed.invalidVenue) {
          setVenues(err.response.data.venues ?? []);
          setAllVenues(Boolean(err.response.data.allVenues));
        }
        setFailure({ filters, revision, ...parsed });
      })
      .finally(() => {
        if (!controller.signal.aborted) setSettled({ filters, revision });
      });
    return () => controller.abort();
  }, [filters, revision, recurring]);

  const refresh = () => setRevision((value) => value + 1);
  const items = data?.items ?? [];
  const statusCounts = data?.statusCounts ?? {};
  const pending = statusCounts.PENDING ?? items.filter((b) => b.status === "PENDING").length;
  const upcoming = items.filter((b) => b.usage === "UPCOMING").length;
  const paid = items.reduce((sum, b) => sum + (b.payment?.status === "SUCCESS" ? b.payment.amount : 0), 0);
  const totalAll = statusCounts.ALL ?? items.length;
  const cancelledTotal = statusCounts.CANCELLED ?? items.filter((b) => b.status === "CANCELLED").length;

  const scope =
    venues.find((v) => String(v.id) === String(filters.venueId))?.name ??
    (allVenues ? "Tất cả cơ sở" : "Cơ sở trong phạm vi được giao");
  const period = `Đang xem lịch chơi · ${formatBookingDate(filters.dateFrom)} – ${formatBookingDate(filters.dateTo)} · ${scope}`;
  const filteredCourts = draft.venueId
    ? courts.filter((c) => String(c.venueId) === String(draft.venueId))
    : courts;

  function applyFilters(event) {
    event.preventDefault();
    const from = draft.dateFrom || draft.dateTo || currentMonthBounds().dateFrom;
    const to = draft.dateTo || draft.dateFrom || from;
    if (from > to || Date.parse(to) - Date.parse(from) > 366 * 86400000) {
      event.currentTarget.elements.dateTo?.setCustomValidity(
        "Chọn khoảng ngày chơi hợp lệ, tối đa 366 ngày."
      );
      event.currentTarget.reportValidity();
      return;
    }
    setDetailId(null);
    setFilters({ ...draft, dateFrom: from, dateTo: to, page: 1 });
  }

  function navigateMonth(delta) {
    const nextRange = shiftMonth(filters.dateFrom, delta);
    setDetailId(null);
    setDraft((current) => ({ ...current, ...nextRange }));
    setFilters((current) => ({ ...current, ...nextRange, page: 1 }));
  }

  function clearFilters(event) {
    event.currentTarget.form?.elements.dateTo?.setCustomValidity("");
    const reset = defaultFilters();
    setDraft(reset);
    setFilters(reset);
    setDetailId(null);
  }

  function viewAllVenues() {
    setDraft((current) => ({ ...current, venueId: "", courtId: "" }));
    setFilters((current) => ({ ...current, venueId: "", courtId: "", page: 1 }));
  }

  function openCreatedBooking(booking, date) {
    const [y, m] = date.split("-").map(Number);
    const bounds = monthBounds(y, m);
    const next = { ...defaultFilters(), ...bounds };
    setDraft(next);
    setFilters(next);
    setDetailId(booking.id);
    setRevision((v) => v + 1);
  }

  return (
    <>
      <PageHeader title="Quản lý đặt sân">
        {!recurring && data?.canCreateForCustomer && (
          <CreateCustomerBooking onOpenBooking={openCreatedBooking} />
        )}
        {!recurring && (
          <Button variant="outline" onClick={refresh} disabled={loading}>
            <RotateCw /> Làm mới
          </Button>
        )}
      </PageHeader>
      {canViewRecurring && (
        <nav
          aria-label="Loại đặt sân"
          className="inline-flex flex-wrap gap-1 rounded-xl border bg-muted/50 p-1"
        >
          <Link
            to="/admin/bookings"
            aria-current={!recurring ? "page" : undefined}
            className={
              "rounded-lg px-4 py-2 text-sm font-semibold " +
              (!recurring ? "bg-background shadow-sm" : "text-muted-foreground hover:text-foreground")
            }
          >
            Đơn đặt sân
          </Link>
          <Link
            to="/admin/bookings?tab=recurring"
            aria-current={recurring ? "page" : undefined}
            className={
              "rounded-lg px-4 py-2 text-sm font-semibold " +
              (recurring ? "bg-background shadow-sm" : "text-muted-foreground hover:text-foreground")
            }
          >
            Yêu cầu cố định
          </Link>
        </nav>
      )}
      {recurring ? (
        <RecurringRequestInbox scope={isAdmin ? "admin" : "owner"} />
      ) : (
        <>
          <div className="flex flex-wrap items-center gap-2">
            <Button
              type="button"
              variant="outline"
              size="sm"
              disabled={loading}
              onClick={() => navigateMonth(-1)}
            >
              <ChevronLeft className="size-4" /> Tháng trước
            </Button>
            <Button
              type="button"
              variant="outline"
              size="sm"
              disabled={loading}
              onClick={() => {
                const bounds = currentMonthBounds();
                setDraft((c) => ({ ...c, ...bounds }));
                setFilters((c) => ({ ...c, ...bounds, page: 1 }));
              }}
            >
              Tháng hiện tại
            </Button>
            <Button
              type="button"
              variant="outline"
              size="sm"
              disabled={loading}
              onClick={() => navigateMonth(1)}
            >
              Tháng sau <ChevronRight className="size-4" />
            </Button>
          </div>

          <form
            className="grid grid-cols-1 gap-3 rounded-lg border bg-card p-4 sm:grid-cols-2 lg:grid-cols-4 [&>label]:min-w-0"
            onSubmit={applyFilters}
          >
            <label className="grid gap-1 text-sm">
              Mã booking
              <Input
                name="code"
                placeholder="VD: SH..."
                value={draft.code}
                onChange={(e) => setDraft({ ...draft, code: e.target.value })}
              />
            </label>
            <label className="grid gap-1 text-sm">
              Khách hàng / Guest
              <Input
                name="customer"
                placeholder="Tên, username, SĐT, email..."
                value={draft.customer}
                onChange={(e) => setDraft({ ...draft, customer: e.target.value })}
              />
            </label>
            <label className="grid gap-1 text-sm">
              Cơ sở
              <Select2
                name="venueId"
                value={draft.venueId}
                onChange={(e) => setDraft({ ...draft, venueId: e.target.value, courtId: "" })}
                className="h-9 w-full min-w-0 truncate rounded-md border bg-background px-3"
              >
                <option value="">Tất cả cơ sở</option>
                {venues.map((v) => (
                  <option key={v.id} value={v.id}>
                    {v.name}
                  </option>
                ))}
              </Select2>
            </label>
            <label className="grid gap-1 text-sm">
              Sân
              <Select2
                name="courtId"
                value={draft.courtId}
                onChange={(e) => setDraft({ ...draft, courtId: e.target.value })}
                className="h-9 w-full min-w-0 truncate rounded-md border bg-background px-3"
              >
                <option value="">Tất cả sân</option>
                {filteredCourts.map((c) => (
                  <option key={c.id} value={c.id}>
                    {draft.venueId ? c.name : `${c.name} · ${c.venueName}`}
                  </option>
                ))}
              </Select2>
            </label>
            <label className="grid gap-1 text-sm">
              Loại đặt sân
              <Select2
                name="type"
                value={draft.type}
                onChange={(e) => setDraft({ ...draft, type: e.target.value })}
                className="h-9 w-full min-w-0 truncate rounded-md border bg-background px-3"
              >
                <option value="ALL">Tất cả loại</option>
                <option value="PRIVATE">Private Booking</option>
                <option value="OPEN_PLAY">Open Play</option>
              </Select2>
            </label>
            <label className="grid gap-1 text-sm">
              Từ ngày chơi
              <Input
                type="date"
                name="dateFrom"
                value={draft.dateFrom}
                onChange={(e) => {
                  e.currentTarget.form?.elements.dateTo?.setCustomValidity("");
                  setDraft({ ...draft, dateFrom: e.target.value });
                }}
              />
            </label>
            <label className="grid gap-1 text-sm">
              Đến ngày chơi
              <Input
                type="date"
                name="dateTo"
                value={draft.dateTo}
                onChange={(e) => {
                  e.currentTarget.setCustomValidity("");
                  setDraft({ ...draft, dateTo: e.target.value });
                }}
              />
            </label>
            <div className="flex flex-wrap items-end gap-2">
              <Button type="submit" variant="default" disabled={loading}>
                Áp dụng bộ lọc
              </Button>
              <Button type="button" variant="ghost" onClick={clearFilters} disabled={loading}>
                Xóa lọc
              </Button>
            </div>
          </form>

          <p className="text-sm text-muted-foreground" aria-live="polite" data-applied-filters>
            {period} {data ? `· Tổng ${data.totalCount} đơn` : ""}
          </p>

          {loading && (
            <p role="status" className="rounded-lg border p-5">
              Đang tải danh sách đặt sân…
            </p>
          )}
          {error && (
            <div role="alert" className="flex flex-wrap items-center gap-3 rounded-lg border p-5">
              {error.message}
              {error.invalidVenue && (
                <Button variant="outline" onClick={viewAllVenues}>
                  Xem tất cả cơ sở được phép
                </Button>
              )}
              {error.login && (
                <a className="underline" href="/login">
                  Đăng nhập lại
                </a>
              )}
            </div>
          )}

          {data && (
            <>
              <section aria-label="Thống kê đặt sân" className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
                <StatCard label="Chờ thanh toán" value={String(pending)} icon={Hourglass} />
                <StatCard label="Sắp diễn ra (trang này)" value={String(upcoming)} icon={CalendarClock} />
                <StatCard
                  label={
                    <span className="inline-flex items-center gap-1">
                      Đã thanh toán (trang này)
                      <TooltipProvider>
                        <Tooltip>
                          <TooltipTrigger aria-label="Cách tính tiền đã thanh toán">
                            <Info className="size-3.5" />
                          </TooltipTrigger>
                          <TooltipContent>
                            Tổng giao dịch SUCCESS của các đơn trên trang hiện tại.
                          </TooltipContent>
                        </Tooltip>
                      </TooltipProvider>
                    </span>
                  }
                  value={formatBookingMoney(paid)}
                  icon={CheckCircle2}
                />
                <StatCard
                  label="Tỷ lệ hủy"
                  value={totalAll ? `${Math.round((cancelledTotal * 100) / totalAll)}%` : "0%"}
                  icon={XCircle}
                />
              </section>

              <BookingsTable
                key={detailId ?? `${filters.page}-${filters.status}`}
                initialBookingId={detailId}
                bookings={items}
                statusFilter={filters.status}
                statusCounts={statusCounts}
                onStatusChange={(nextStatus) => {
                  setDraft((c) => ({ ...c, status: nextStatus }));
                  setFilters((c) => ({ ...c, status: nextStatus, page: 1 }));
                }}
                canManageBookings={Boolean(data.canManageBookings)}
                canRefund={Boolean(data.canRefund)}
                loading={loading}
                onRefresh={refresh}
              />

              <nav
                aria-label="Phân trang danh sách đặt sân"
                className="flex flex-wrap items-center justify-between gap-3 pt-2 text-sm"
              >
                <span className="text-muted-foreground">
                  Trang {data.page} / {Math.max(1, data.totalPages || 1)} · Tổng {data.totalCount} phiếu
                </span>
                <div className="flex items-center gap-2">
                  <Button
                    variant="outline"
                    size="sm"
                    disabled={loading || data.page <= 1}
                    onClick={() => setFilters((c) => ({ ...c, page: c.page - 1 }))}
                  >
                    <ChevronLeft className="size-4" /> Trang trước
                  </Button>
                  <Button
                    variant="outline"
                    size="sm"
                    disabled={loading || data.page >= (data.totalPages || 1)}
                    onClick={() => setFilters((c) => ({ ...c, page: c.page + 1 }))}
                  >
                    Trang sau <ChevronRight className="size-4" />
                  </Button>
                </div>
              </nav>
            </>
          )}
        </>
      )}
    </>
  );
}
