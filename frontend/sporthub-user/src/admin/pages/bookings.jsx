import { useEffect, useState } from 'react';
import { Link, useLocation } from 'react-router-dom';
import { CalendarClock, CheckCircle2, Hourglass, Info, RotateCw, XCircle } from 'lucide-react';
import { PageHeader, StatCard } from '@/components/shared';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { BookingsTable, formatBookingDate, formatBookingMoney } from '@/admin/components/bookings/bookings-table';
import { listAdminBookings } from '@/services/adminBookingsService';
import { venueDate } from '@/services/court-contract.mjs';
import { CreateCustomerBooking } from '@/admin/components/bookings/create-customer-booking';
import { RecurringRequestInbox } from '@/admin/components/bookings/recurring-request-inbox';
import { hasRole } from '@/services/authz';
import { Tooltip, TooltipTrigger, TooltipContent, TooltipProvider } from '@/components/ui/tooltip';

function defaultFilters() {
  const today = venueDate();
  return { from: today, to: today, today: true };
}

function dashboardSelection(search) {
  const params = new URLSearchParams(search);
  const id = params.get('bookingId');
  const venueId = params.get('venueId');
  const date = params.get('date');
  const validId = value => /^\d{1,10}$/.test(value ?? '') && Number(value) > 0 && Number(value) <= 2147483647;
  const parsedDate = Date.parse(date);
  const validDate = /^\d{4}-\d{2}-\d{2}$/.test(date ?? '') &&
    !Number.isNaN(parsedDate) && new Date(parsedDate).toISOString().slice(0, 10) === date;
  const filters = validDate ? { from: date, to: date, today: false } : defaultFilters();
  if (validId(venueId)) filters.venueId = venueId;
  return { filters, bookingId: validId(id) ? Number(id) : null };
}

function loadFailure(error) {
  const status = error.response?.status;
  if (status === 401) return { message: 'Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.', login: true };
  if (status === 403) return { message: 'Bạn không có quyền xem danh sách đặt sân.' };
  if (status === 404 && error.response.data?.code === 'VENUE_OUT_OF_SCOPE')
    return { message: 'Cơ sở đã chọn không còn trong phạm vi truy cập.', invalidVenue: true };
  if (status === 404) return { message: 'API quản lý đặt sân chưa khả dụng. Vui lòng kiểm tra phiên bản API đang chạy.' };
  if (status === 400) return { message: 'Khoảng ngày chơi không hợp lệ. Vui lòng chọn lại, tối đa 31 ngày.' };
  return { message: 'Không tải được danh sách đặt sân. Vui lòng thử lại.' };
}

export default function BookingsPage() {
  const { search, state } = useLocation();
  const createdBooking = state?.createdBooking;
  const isAdmin = hasRole(['ADMIN']);
  const canViewRecurring = isAdmin || hasRole(['OWNER']);
  const recurring = canViewRecurring && new URLSearchParams(search).get('tab') === 'recurring';
  const [initial] = useState(() => createdBooking ? {
    filters: { from: createdBooking.date, to: createdBooking.date, today: false },
    bookingId: createdBooking.id,
  } : dashboardSelection(search));
  const [filters, setFilters] = useState(initial.filters);
  const [draft, setDraft] = useState({
    from: initial.filters.today ? '' : initial.filters.from,
    to: initial.filters.today ? '' : initial.filters.to,
    venueId: initial.filters.venueId ?? '',
  });
  const [detailId, setDetailId] = useState(initial.bookingId);
  const [revision, setRevision] = useState(0);
  const [result, setResult] = useState(null);
  const [venues, setVenues] = useState([]);
  const [allVenues, setAllVenues] = useState(true);
  const [failure, setFailure] = useState(null);
  const [settled, setSettled] = useState(null);
  const data = result?.filters === filters && result.revision === revision ? result.data : null;
  const error = failure?.filters === filters && failure.revision === revision ? failure : null;
  const loading = settled?.filters !== filters || settled.revision !== revision;

  useEffect(() => {
    if (recurring) return;
    const controller = new AbortController();
    listAdminBookings(filters, controller.signal).then(data => {
      if (!controller.signal.aborted) {
        setResult({ filters, revision, data });
        setVenues(data.venues);
        setAllVenues(data.allVenues);
        setFailure(null);
      }
    }).catch(error => {
      if (controller.signal.aborted) return;
      setResult(null);
      const failure = loadFailure(error);
      if (failure.invalidVenue) {
        setVenues(error.response.data.venues);
        setAllVenues(error.response.data.allVenues);
      }
      setFailure({ filters, revision, ...failure });
    }).finally(() => {
      if (!controller.signal.aborted) setSettled({ filters, revision });
    });
    return () => controller.abort();
  }, [filters, revision, recurring]);

  const refresh = () => {
    const today = venueDate();
    if (filters.today) setFilters({ ...filters, from: today, to: today });
    setRevision(value => value + 1);
  };
  const items = data?.items ?? [];
  const pending = items.filter(booking => booking.status === 'PENDING').length;
  const upcoming = items.filter(booking => booking.usage === 'UPCOMING').length;
  const paid = items.reduce((sum, booking) => sum + (booking.payment?.status === 'SUCCESS' ? booking.payment.amount : 0), 0);
  const cancelled = items.filter(booking => booking.status === 'CANCELLED').length;
  const scope = venues.find(venue => venue.id === Number(filters.venueId))?.name
    ?? (allVenues ? 'Tất cả cơ sở' : 'Cơ sở trong phạm vi được giao');
  const period = filters.today ? `Đang xem lịch chơi hôm nay · ${formatBookingDate(filters.from)} · ${scope}`
    : filters.from === filters.to ? `Đang xem lịch chơi ngày · ${formatBookingDate(filters.from)} · ${scope}`
      : `Đang xem lịch chơi · ${formatBookingDate(filters.from)} – ${formatBookingDate(filters.to)} · ${scope}`;
  const unknownVenue = draft.venueId && !venues.some(venue => String(venue.id) === draft.venueId);

  function applyFilters(event) {
    event.preventDefault();
    const from = draft.from || draft.to || venueDate();
    const to = draft.to || draft.from || from;
    if (from > to || Date.parse(to) - Date.parse(from) >= 31 * 86400000) {
      event.currentTarget.elements.to.setCustomValidity('Chọn khoảng ngày chơi tối đa 31 ngày.');
      event.currentTarget.reportValidity();
      return;
    }
    setDetailId(null);
    setFilters({ from, to, today: !draft.from && !draft.to, ...(draft.venueId ? { venueId: draft.venueId } : {}) });
  }

  function viewAllVenues() {
    setDraft({ from: filters.today ? '' : filters.from, to: filters.today ? '' : filters.to, venueId: '' });
    setFilters({ from: filters.from, to: filters.to, today: filters.today });
  }

  function clearFilters(event) {
    event.currentTarget.form.elements.to.setCustomValidity('');
    setDraft({ from: '', to: '', venueId: '' });
    setFilters(defaultFilters());
    setDetailId(null);
  }

  function openCreatedBooking(booking, date) {
    setDraft({ from: date, to: date, venueId: '' });
    setFilters({ from: date, to: date, today: false });
    setDetailId(booking.id);
  }

  return (
    <>
      <PageHeader title="Quản lý đặt sân">
        {!recurring && data?.canCreateForCustomer && <CreateCustomerBooking onOpenBooking={openCreatedBooking} />}
        {!recurring && <Button variant="outline" onClick={refresh} disabled={loading}><RotateCw /> Làm mới</Button>}
      </PageHeader>
      {canViewRecurring && <nav aria-label="Loại đặt sân" className="inline-flex flex-wrap gap-1 rounded-xl border bg-muted/50 p-1">
        <Link to="/admin/bookings" aria-current={!recurring ? 'page' : undefined} className={'rounded-lg px-4 py-2 text-sm font-semibold ' + (!recurring ? 'bg-background shadow-sm' : 'text-muted-foreground hover:text-foreground')}>Đơn đặt sân</Link>
        <Link to="/admin/bookings?tab=recurring" aria-current={recurring ? 'page' : undefined} className={'rounded-lg px-4 py-2 text-sm font-semibold ' + (recurring ? 'bg-background shadow-sm' : 'text-muted-foreground hover:text-foreground')}>Yêu cầu cố định</Link>
      </nav>}
      {recurring ? <RecurringRequestInbox scope={isAdmin ? 'admin' : 'owner'} /> : <>
      <form className="flex flex-wrap items-end gap-3" onSubmit={applyFilters}>
        <label className="grid gap-1 text-sm">
          Cơ sở
          <select name="venueId" value={draft.venueId ?? ''}
            onChange={event => setDraft({ ...draft, venueId: event.target.value })}
            className="h-9 max-w-72 rounded-md border bg-background px-3">
            <option value="">Tất cả cơ sở</option>
            {unknownVenue && <option value={draft.venueId} disabled>Cơ sở đã chọn không còn khả dụng</option>}
            {venues.map(venue => <option key={venue.id} value={venue.id}>{venue.name}</option>)}
          </select>
        </label>
        <label className="grid gap-1 text-sm">
          Từ ngày chơi
          <Input type="date" name="from" value={draft.from}
            onChange={event => {
              event.currentTarget.form.elements.to.setCustomValidity('');
              setDraft({ ...draft, from: event.target.value });
            }} />
        </label>
        <label className="grid gap-1 text-sm">
          Đến ngày chơi
          <Input type="date" name="to" value={draft.to}
            onChange={event => {
              event.currentTarget.setCustomValidity('');
              setDraft({ ...draft, to: event.target.value });
            }} />
        </label>
        <Button type="submit" variant="outline" disabled={loading}>Áp dụng bộ lọc</Button>
        <Button type="button" variant="ghost" onClick={clearFilters} disabled={loading}>Xóa bộ lọc</Button>
      </form>
      <p className="text-sm text-muted-foreground" aria-live="polite" data-applied-filters>{period}</p>
      {loading && <p role="status" className="rounded-lg border p-5">Đang tải danh sách đặt sân…</p>}
      {error && (
        <div role="alert" className="flex flex-wrap items-center gap-3 rounded-lg border p-5">
          {error.message}
          {error.invalidVenue && <Button variant="outline" onClick={viewAllVenues}>Xem tất cả cơ sở được phép</Button>}
          {error.login && <a className="underline" href="/login">Đăng nhập lại</a>}
        </div>
      )}
      {data && (
        <>
          <section aria-label="Thống kê đặt sân" className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
            <StatCard label="Chờ thanh toán" value={String(pending)} icon={Hourglass} />
            <StatCard label="Sắp diễn ra" value={String(upcoming)} icon={CalendarClock} />
            <StatCard label={<span className="inline-flex items-center gap-1">Đã thanh toán
              <TooltipProvider><Tooltip><TooltipTrigger aria-label="Cách tính tiền đã thanh toán">
                <Info className="size-3.5" />
              </TooltipTrigger><TooltipContent>Tổng giao dịch SUCCESS của các đơn trong phạm vi đang xem, gồm giao dịch mô phỏng, trước hoàn tiền.</TooltipContent></Tooltip></TooltipProvider>
            </span>} value={formatBookingMoney(paid)} icon={CheckCircle2} />
            <StatCard label="Tỷ lệ hủy" value={items.length ? `${Math.round(cancelled * 100 / items.length)}%` : '0%'} icon={XCircle} />
          </section>
          <BookingsTable key={detailId ?? 'list'} initialBookingId={detailId} bookings={items} loading={loading} onRefresh={refresh} />
        </>
      )}
      </>}
    </>
  );
}
