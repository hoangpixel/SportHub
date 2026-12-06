import { useEffect, useState } from 'react';
import { Plus } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { customerBookingOptions, quoteCustomerBooking, createCustomerBooking } from '@/services/adminBookingsService';
import { getAvailability } from '@/services/venueService';
import { venueDate, slotTime } from '@/services/court-contract.mjs';
import { formatBookingDate, formatBookingMoney } from './bookings-table';

function bookingError(error) {
  if (error.response?.status === 403) return 'Bạn không có quyền lập phiếu cho khách.';
  if (error.response?.status === 409) return 'Lịch trống hoặc giá vừa thay đổi. Đã tải lại lịch, hãy chọn lại khung giờ.';
  return error.response?.data?.message || 'Không kết nối được máy chủ. Vui lòng thử lại.';
}

export function CreateCustomerBooking({ onOpenBooking }) {
  const [open, setOpen] = useState(false);
  return <>
    <Button onClick={() => setOpen(true)}><Plus /> Tạo phiếu cho khách</Button>
    <CustomerBookingDialog open={open} onOpenChange={setOpen} onOpenBooking={onOpenBooking} />
  </>;
}

export function CustomerBookingDialog({ open, onOpenChange, initialSelection, onCreated, onOpenBooking }) {
  const [saving, setSaving] = useState(false);
  return (
    <Dialog open={open} onOpenChange={value => { if (!saving) onOpenChange(value); }}>
      <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-xl">
        <DialogHeader>
          <DialogTitle>Tạo phiếu cho khách</DialogTitle>
          <DialogDescription>Chọn khách đã có tài khoản. Phiếu mới chờ khách thanh toán.</DialogDescription>
        </DialogHeader>
        {open && <CustomerBookingForm initialSelection={initialSelection} onCreated={onCreated} onSavingChange={setSaving} onOpenBooking={(receipt, date) => {
          onOpenChange(false);
          onOpenBooking(receipt, date);
        }} />}
      </DialogContent>
    </Dialog>
  );
}

function CustomerBookingForm({ initialSelection, onCreated, onOpenBooking, onSavingChange }) {
  const [search, setSearch] = useState('');
  const [lookup, setLookup] = useState({ search: '' });
  const [options, setOptions] = useState(null);
  const [selection, setSelection] = useState(() => ({
    customerId: '', venueId: String(initialSelection?.venueId ?? ''), courtId: String(initialSelection?.courtId ?? ''),
    date: initialSelection?.date || venueDate(), slotIds: initialSelection?.slotIds ?? [], voucherCode: '', requestId: crypto.randomUUID(),
  }));
  const [availability, setAvailability] = useState(null);
  const [reloadSlots, setReloadSlots] = useState(0);
  const [quote, setQuote] = useState(null);
  const [error, setError] = useState('');
  const [saving, setSaving] = useState(false);
  const [receipt, setReceipt] = useState(null);
  const slotKey = selection.courtId + '|' + selection.date + '|' + reloadSlots;
  const canLoadSlots = Boolean(selection.courtId && selection.date);
  const slots = availability?.key === slotKey ? availability.items : null;
  const availabilityError = availability?.key === slotKey ? availability.error : '';
  const venue = options?.venues.find(venue => String(venue.id) === selection.venueId);
  const court = venue?.courts.find(court => String(court.id) === selection.courtId);
  const customer = options?.customers.find(customer => String(customer.id) === selection.customerId);
  const requestKey = JSON.stringify({
    customerId: Number(selection.customerId), courtId: Number(selection.courtId),
    date: selection.date, timeSlotIds: selection.slotIds, requestId: selection.requestId,
    ...(selection.voucherCode.trim() ? { voucherCode: selection.voucherCode.trim() } : {}),
  });
  const currentQuote = quote?.key === requestKey ? quote.data : null;

  useEffect(() => {
    const controller = new AbortController();
    setOptions(null);
    customerBookingOptions(lookup.search, controller.signal).then(data => {
      if (!controller.signal.aborted) setOptions(data);
    }).catch(error => { if (!controller.signal.aborted) setError(bookingError(error)); });
    return () => controller.abort();
  }, [lookup]);

  useEffect(() => {
    if (!selection.courtId || !selection.date) return;
    let active = true;
    getAvailability(Number(selection.courtId), selection.date).then(items => {
      if (active) setAvailability({ key: slotKey, items, error: '' });
    }).catch(error => {
      if (active) setAvailability({ key: slotKey, items: null, error: bookingError(error) });
    });
    return () => { active = false; };
  }, [selection.courtId, selection.date, slotKey]);

  useEffect(() => {
    const request = JSON.parse(requestKey);
    if (!request.customerId || !request.courtId || !request.date || !request.timeSlotIds.length) return;
    const controller = new AbortController();
    quoteCustomerBooking(request, controller.signal).then(data => {
      if (!controller.signal.aborted) setQuote({ key: requestKey, data });
    }).catch(error => {
      if (controller.signal.aborted) return;
      setError(bookingError(error));
      if (error.response?.status === 409) {
        setSelection(current => ({ ...current, slotIds: [], requestId: crypto.randomUUID() }));
        setReloadSlots(value => value + 1);
      }
    });
    return () => controller.abort();
  }, [requestKey]);

  function updateSelection(values) {
    setError('');
    setQuote(null);
    setSelection(current => ({ ...current, ...values, requestId: crypto.randomUUID() }));
  }

  async function save(event) {
    event.preventDefault();
    if (!currentQuote || saving) return;
    setSaving(true);
    onSavingChange(true);
    setError('');
    try {
      const receipt = await createCustomerBooking({ ...JSON.parse(requestKey), expectedTotal: currentQuote.totalAmount });
      setReceipt(receipt);
      onCreated?.(receipt, selection.date);
    } catch (error) {
      setError(bookingError(error));
      if (error.response?.status === 409) {
        setQuote(null);
        setSelection(current => ({ ...current, slotIds: [], requestId: crypto.randomUUID() }));
        setReloadSlots(value => value + 1);
      }
    } finally {
      setSaving(false);
      onSavingChange(false);
    }
  }

  if (receipt) return (
    <div className="grid gap-4">
      <p role="status">Đã tạo phiếu <strong className="break-all">{receipt.bookingCode}</strong> · Chờ thanh toán</p>
      <p className="text-sm">{customer?.name} · {venue?.name} · {court?.name} · {formatBookingDate(selection.date)}</p>
      <Button onClick={() => onOpenBooking(receipt, selection.date)}>Mở chi tiết phiếu</Button>
    </div>
  );

  const availableSlots = (slots ?? []).filter(slot => slot.isAvailable && !slot.isPast && !slot.isOccupied
    && Date.parse(selection.date + 'T' + slotTime(slot.startTime) + '+07:00') > Date.now());
  return (
    <form onSubmit={save} className="grid gap-4">
      <fieldset disabled={saving} className="grid gap-4">
        <div className="flex items-end gap-2">
          <label className="grid flex-1 gap-1 text-sm">Tìm tài khoản khách
            <Input value={search} maxLength={100} onChange={event => setSearch(event.target.value)} placeholder="Tên, email, số điện thoại…" />
          </label>
          <Button type="button" variant="outline" onClick={() => {
            setError('');
            updateSelection({ customerId: '' });
            setLookup({ search });
          }}>Tìm khách</Button>
        </div>
        <label className="grid gap-1 text-sm">Khách đặt
          <select required name="customerId" value={selection.customerId}
            onChange={event => updateSelection({ customerId: event.target.value })}
            className="h-10 w-full rounded-md border bg-background px-3">
            <option value="">{options ? 'Chọn tài khoản khách' : 'Đang tải tài khoản…'}</option>
            {options?.customers.map(customer => <option key={customer.id} value={customer.id}>{customer.name} · {customer.email}</option>)}
          </select>
          {options?.customers.length === 0 && <span className="text-muted-foreground">Không tìm thấy tài khoản phù hợp.</span>}
        </label>
        <div className="grid gap-3 sm:grid-cols-2">
          <label className="grid gap-1 text-sm">Cơ sở
            <select required name="createVenueId" value={selection.venueId}
              onChange={event => updateSelection({ venueId: event.target.value, courtId: '', slotIds: [] })}
              className="h-10 w-full rounded-md border bg-background px-3">
              <option value="">Chọn cơ sở</option>
              {options?.venues.map(venue => <option key={venue.id} value={venue.id}>{venue.name}</option>)}
            </select>
          </label>
          <label className="grid gap-1 text-sm">Sân
            <select required name="courtId" value={selection.courtId} disabled={!venue}
              onChange={event => updateSelection({ courtId: event.target.value, slotIds: [] })}
              className="h-10 w-full rounded-md border bg-background px-3">
              <option value="">Chọn sân</option>
              {venue?.courts.map(court => <option key={court.id} value={court.id}>{court.name}</option>)}
            </select>
          </label>
        </div>
        <label className="grid gap-1 text-sm">Ngày chơi
          <Input required name="playDate" type="date" value={selection.date} min={venueDate()}
            onChange={event => updateSelection({ date: event.target.value, slotIds: [] })} />
        </label>
        <section className="grid gap-2 rounded-lg border p-3" aria-label="Giờ chơi">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <h3 className="text-sm font-medium">Giờ chơi{selection.slotIds.length > 0 && <span className="ml-2 text-xs font-normal text-muted-foreground">Đã chọn {selection.slotIds.length} khung giờ</span>}</h3>
            <Button type="button" size="sm" variant="outline" disabled={!canLoadSlots} onClick={() => {
              updateSelection({ slotIds: [] });
              setReloadSlots(value => value + 1);
            }}>Tải lại lịch sân</Button>
          </div>
          {!canLoadSlots && <p className="text-sm text-muted-foreground">{selection.courtId
            ? 'Chọn ngày chơi để xem lịch sân.' : 'Chọn cơ sở và sân để xem giờ chơi còn trống.'}</p>}
          {canLoadSlots && <>
            {!slots && !availabilityError && <p role="status" className="text-sm text-muted-foreground">Đang tải lịch sân…</p>}
            {availabilityError && <p role="alert" className="text-sm text-destructive">{availabilityError}</p>}
            {slots && availableSlots.length === 0 && <p className="text-sm text-muted-foreground">Không còn giờ trống có thể đặt trong ngày này. Hãy chọn ngày khác hoặc sân khác.</p>}
            {availableSlots.length > 0 && <p className="text-xs text-muted-foreground">Chọn một hoặc nhiều khung giờ. Thời gian theo giờ Việt Nam.</p>}
            <div className="grid max-h-48 grid-cols-2 gap-2 overflow-y-auto pr-1">
              {availableSlots.map(slot => (
                <label key={slot.timeSlotId} className="flex items-center gap-2 rounded-md border p-2 text-sm">
                  <input type="checkbox" value={slot.timeSlotId} checked={selection.slotIds.includes(slot.timeSlotId)}
                    onChange={event => updateSelection({ slotIds: event.target.checked
                      ? [...selection.slotIds, slot.timeSlotId] : selection.slotIds.filter(id => id !== slot.timeSlotId) })} />
                  <span>{slotTime(slot.startTime).slice(0, 5)}–{slotTime(slot.endTime).slice(0, 5)}
                    <span className="block font-mono">{formatBookingMoney(slot.price)}</span>
                  </span>
                </label>
              ))}
            </div>
          </>}
        </section>
        <label className="grid gap-1 text-sm">Mã giảm giá (tùy chọn)
          <Input name="voucherCode" maxLength={50} value={selection.voucherCode} placeholder="Nhập mã giảm giá"
            onChange={event => updateSelection({ voucherCode: event.target.value })} />
        </label>
      </fieldset>
      {selection.slotIds.length > 0 && !currentQuote && !error && <p className="text-sm">Đang kiểm tra lịch và giá…</p>}
      {currentQuote && (
        <section className="grid gap-1 rounded-lg bg-muted p-3 text-sm" aria-label="Tóm tắt phiếu">
          <p className="font-semibold">{customer?.name} · {customer?.email}</p>
          <p>{venue?.name} · {court?.name} · {formatBookingDate(selection.date)}</p>
          {availableSlots.filter(slot => selection.slotIds.includes(slot.timeSlotId)).map(slot => (
            <p key={slot.timeSlotId}>{slotTime(slot.startTime).slice(0, 5)}–{slotTime(slot.endTime).slice(0, 5)} · {formatBookingMoney(slot.price)}</p>
          ))}
          {currentQuote.discount > 0 && <p>Giảm giá · −{formatBookingMoney(currentQuote.discount)}</p>}
          <p className="mt-1 font-semibold">Tiền phải trả · {formatBookingMoney(currentQuote.totalAmount)}</p>
          <p className="text-muted-foreground">Phiếu sẽ ở trạng thái chờ thanh toán.</p>
        </section>
      )}
      {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
      <Button type="submit" disabled={saving || !currentQuote}>{saving ? 'Đang tạo phiếu…' : 'Tạo phiếu'}</Button>
    </form>
  );
}
