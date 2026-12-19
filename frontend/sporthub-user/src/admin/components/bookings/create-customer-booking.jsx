import { Select2 } from '@/components/ui/select2';
import { useCallback, useEffect, useState } from 'react';
import { Plus } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import UserCombobox from '@/components/shared/UserCombobox';
import {
  customerBookingOptions,
  lookupAdminUsers,
  quoteCustomerBooking,
  createCustomerBooking,
} from '@/services/adminBookingsService';
import { getAvailability } from '@/services/venueService';
import { venueDate, slotTime } from '@/services/court-contract.mjs';
import { formatBookingDate, formatBookingMoney } from './bookings-table';

function bookingError(error) {
  if (error.response?.status === 403) return "Bạn không có quyền lập phiếu cho khách.";
  if (error.response?.status === 409)
    return (
      error.response?.data?.message ||
      "Lịch trống hoặc giá vừa thay đổi. Đã tải lại lịch, hãy chọn lại khung giờ."
    );
  return error.response?.data?.message || "Không kết nối được máy chủ. Vui lòng thử lại.";
}

export function CreateCustomerBooking({ onOpenBooking }) {
  const [open, setOpen] = useState(false);
  return (
    <>
      <Button onClick={() => setOpen(true)}>
        <Plus /> Tạo phiếu cho khách
      </Button>
      <CustomerBookingDialog open={open} onOpenChange={setOpen} onOpenBooking={onOpenBooking} />
    </>
  );
}

export function CustomerBookingDialog({ open, onOpenChange, initialSelection, onCreated, onOpenBooking }) {
  const [saving, setSaving] = useState(false);
  return (
    <Dialog
      open={open}
      onOpenChange={(value) => {
        if (!saving) onOpenChange(value);
      }}
    >
      <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-xl">
        <DialogHeader>
          <DialogTitle>Tạo phiếu đặt sân cho khách</DialogTitle>
          <DialogDescription>
            Hỗ trợ khách có tài khoản hoặc khách vãng lai (Guest · Private Booking). Phiếu tạo mới ở trạng
            thái chờ thanh toán.
          </DialogDescription>
        </DialogHeader>
        {open && (
          <CustomerBookingForm
            initialSelection={initialSelection}
            onCreated={onCreated}
            onSavingChange={setSaving}
            onOpenBooking={(receipt, date) => {
              onOpenChange(false);
              onOpenBooking(receipt, date);
            }}
          />
        )}
      </DialogContent>
    </Dialog>
  );
}

function CustomerBookingForm({ initialSelection, onCreated, onOpenBooking, onSavingChange }) {
  const [customerType, setCustomerType] = useState("USER");
  const [selectedUser, setSelectedUser] = useState(null);
  const [guestName, setGuestName] = useState("");
  const [guestPhone, setGuestPhone] = useState("");
  const [venues, setVenues] = useState([]);
  const [loadingVenues, setLoadingVenues] = useState(true);
  const [selection, setSelection] = useState(() => ({
    venueId: String(initialSelection?.venueId ?? ""),
    courtId: String(initialSelection?.courtId ?? ""),
    date: initialSelection?.date || venueDate(),
    slotIds: initialSelection?.slotIds ?? [],
    voucherCode: "",
    requestId: crypto.randomUUID(),
  }));
  const [availability, setAvailability] = useState(null);
  const [reloadSlots, setReloadSlots] = useState(0);
  const [quote, setQuote] = useState(null);
  const [error, setError] = useState("");
  const [saving, setSaving] = useState(false);
  const [receipt, setReceipt] = useState(null);

  const searchUsers = useCallback((q, signal) => lookupAdminUsers(q, signal, 20), []);

  useEffect(() => {
    const controller = new AbortController();
    setLoadingVenues(true);
    customerBookingOptions("", controller.signal)
      .then((data) => {
        if (!controller.signal.aborted) setVenues(Array.isArray(data?.venues) ? data.venues : []);
      })
      .catch((err) => {
        if (!controller.signal.aborted) setError(bookingError(err));
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoadingVenues(false);
      });
    return () => controller.abort();
  }, []);

  const slotKey = selection.courtId + "|" + selection.date + "|" + reloadSlots;
  const canLoadSlots = Boolean(selection.courtId && selection.date);
  const slots = availability?.key === slotKey ? availability.items : null;
  const availabilityError = availability?.key === slotKey ? availability.error : "";
  const venue = venues.find((item) => String(item.id) === selection.venueId);
  const court = venue?.courts.find((item) => String(item.id) === selection.courtId);

  const customerReady =
    customerType === "USER"
      ? Boolean(selectedUser?.id)
      : guestName.trim().length >= 2 && guestPhone.trim().length >= 8;

  const requestPayload =
    customerType === "USER"
      ? {
          customerType: "USER",
          customerId: selectedUser?.id || 0,
          courtId: Number(selection.courtId),
          date: selection.date,
          timeSlotIds: selection.slotIds,
          requestId: selection.requestId,
          ...(selection.voucherCode.trim() ? { voucherCode: selection.voucherCode.trim() } : {}),
        }
      : {
          customerType: "GUEST",
          guestName: guestName.trim(),
          guestPhone: guestPhone.trim(),
          courtId: Number(selection.courtId),
          date: selection.date,
          timeSlotIds: selection.slotIds,
          requestId: selection.requestId,
          ...(selection.voucherCode.trim() ? { voucherCode: selection.voucherCode.trim() } : {}),
        };

  const requestKey = JSON.stringify(requestPayload);
  const currentQuote = quote?.key === requestKey ? quote.data : null;

  useEffect(() => {
    if (!selection.courtId || !selection.date) return;
    let active = true;
    getAvailability(Number(selection.courtId), selection.date)
      .then((items) => {
        if (active) setAvailability({ key: slotKey, items, error: "" });
      })
      .catch((err) => {
        if (active) setAvailability({ key: slotKey, items: null, error: bookingError(err) });
      });
    return () => {
      active = false;
    };
  }, [selection.courtId, selection.date, slotKey]);

  useEffect(() => {
    if (!customerReady || !selection.courtId || !selection.date || !selection.slotIds.length) return;
    const controller = new AbortController();
    const timer = setTimeout(() => {
      quoteCustomerBooking(JSON.parse(requestKey), controller.signal)
        .then((data) => {
          if (!controller.signal.aborted) {
            setError("");
            setQuote({ key: requestKey, data });
          }
        })
        .catch((err) => {
          if (controller.signal.aborted) return;
          setQuote(null);
          setError(bookingError(err));
          if (err.response?.status === 409) {
            setSelection((current) => ({ ...current, slotIds: [], requestId: crypto.randomUUID() }));
            setReloadSlots((value) => value + 1);
          }
        });
    }, 200);
    return () => {
      clearTimeout(timer);
      controller.abort();
    };
  }, [requestKey, customerReady, selection.courtId, selection.date, selection.slotIds.length]);

  function switchCustomerType(nextType) {
    if (nextType === customerType) return;
    setCustomerType(nextType);
    setSelectedUser(null);
    setGuestName("");
    setGuestPhone("");
    setError("");
    setQuote(null);
    setSelection((current) => ({ ...current, requestId: crypto.randomUUID() }));
  }

  function updateSelection(values) {
    setError("");
    setQuote(null);
    setSelection((current) => ({ ...current, ...values, requestId: crypto.randomUUID() }));
  }

  async function save(event) {
    event.preventDefault();
    if (!currentQuote || saving || !customerReady) return;
    setSaving(true);
    onSavingChange(true);
    setError("");
    try {
      const created = await createCustomerBooking({
        ...JSON.parse(requestKey),
        expectedTotal: currentQuote.totalAmount,
      });
      setReceipt(created);
      onCreated?.(created, selection.date);
    } catch (err) {
      setError(bookingError(err));
      if (err.response?.status === 409) {
        setQuote(null);
        setSelection((current) => ({ ...current, slotIds: [], requestId: crypto.randomUUID() }));
        setReloadSlots((value) => value + 1);
      }
    } finally {
      setSaving(false);
      onSavingChange(false);
    }
  }

  const customerSummary =
    customerType === "USER"
      ? [selectedUser?.fullName || selectedUser?.username, selectedUser?.phone || selectedUser?.email]
          .filter(Boolean)
          .join(" · ")
      : `${guestName.trim()} (Guest) · ${guestPhone.trim()}`;

  if (receipt)
    return (
      <div className="grid gap-4">
        <p role="status">
          Đã tạo phiếu <strong className="break-all">{receipt.bookingCode}</strong> · Chờ thanh toán
        </p>
        <p className="text-sm">
          {customerSummary} · {venue?.name} · {court?.name} · {formatBookingDate(selection.date)}
        </p>
        <Button onClick={() => onOpenBooking(receipt, selection.date)}>
          Mở chi tiết phiếu để xác nhận tiền mặt
        </Button>
      </div>
    );

  const availableSlots = (slots ?? []).filter(
    (slot) =>
      slot.isAvailable &&
      !slot.isPast &&
      !slot.isOccupied &&
      Date.parse(selection.date + "T" + slotTime(slot.startTime) + "+07:00") > Date.now()
  );

  return (
    <form onSubmit={save} className="grid gap-4">
      <fieldset disabled={saving} className="grid gap-4">
        <div className="grid grid-cols-2 gap-2">
          <Button
            type="button"
            variant={customerType === "USER" ? "default" : "outline"}
            onClick={() => switchCustomerType("USER")}
          >
            Khách có tài khoản
          </Button>
          <Button
            type="button"
            variant={customerType === "GUEST" ? "default" : "outline"}
            onClick={() => switchCustomerType("GUEST")}
          >
            Khách vãng lai (Guest)
          </Button>
        </div>

        {customerType === "USER" ? (
          <div className="grid gap-1 text-sm">
            <span className="font-medium">Chọn tài khoản khách</span>
            <UserCombobox
              searchFn={searchUsers}
              value={selectedUser}
              onChange={(user) => {
                setSelectedUser(user);
                setQuote(null);
                setError("");
                setSelection((current) => ({ ...current, requestId: crypto.randomUUID() }));
              }}
              onClear={() => {
                setSelectedUser(null);
                setQuote(null);
              }}
              resetKey={customerType}
              placeholder="Tìm theo username, họ tên, SĐT, email…"
              inputPlaceholder="Nhập ít nhất 2 ký tự..."
              ariaLabel="Chọn tài khoản khách hàng"
            />
          </div>
        ) : (
          <div className="grid gap-3 sm:grid-cols-2">
            <label className="grid gap-1 text-sm">
              Họ tên khách vãng lai <span className="text-destructive">*</span>
              <Input
                required
                minLength={2}
                maxLength={150}
                placeholder="Nguyễn Văn A"
                value={guestName}
                onChange={(e) => {
                  setGuestName(e.target.value);
                  setQuote(null);
                  setError("");
                }}
              />
            </label>
            <label className="grid gap-1 text-sm">
              Số điện thoại <span className="text-destructive">*</span>
              <Input
                type="tel"
                required
                minLength={8}
                maxLength={20}
                placeholder="0901234567"
                value={guestPhone}
                onChange={(e) => {
                  setGuestPhone(e.target.value);
                  setQuote(null);
                  setError("");
                }}
              />
            </label>
          </div>
        )}

        <div className="grid gap-3 sm:grid-cols-2">
          <label className="grid gap-1 text-sm">
            Cơ sở
            <Select2
              required
              name="createVenueId"
              value={selection.venueId}
              disabled={loadingVenues}
              onChange={(event) => updateSelection({ venueId: event.target.value, courtId: "", slotIds: [] })}
              className="h-10 w-full rounded-md border bg-background px-3"
            >
              <option value="">{loadingVenues ? "Đang tải cơ sở…" : "Chọn cơ sở"}</option>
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
              required
              name="courtId"
              value={selection.courtId}
              disabled={!venue}
              onChange={(event) => updateSelection({ courtId: event.target.value, slotIds: [] })}
              className="h-10 w-full rounded-md border bg-background px-3"
            >
              <option value="">Chọn sân</option>
              {venue?.courts.map((c) => (
                <option key={c.id} value={c.id}>
                  {c.name}
                </option>
              ))}
            </Select2>
          </label>
        </div>

        <label className="grid gap-1 text-sm">
          Ngày chơi
          <Input
            required
            name="playDate"
            type="date"
            value={selection.date}
            min={venueDate()}
            onChange={(event) => updateSelection({ date: event.target.value, slotIds: [] })}
          />
        </label>

        <section className="grid gap-2 rounded-lg border p-3" aria-label="Giờ chơi">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <h3 className="text-sm font-medium">
              Giờ chơi
              {selection.slotIds.length > 0 && (
                <span className="ml-2 text-xs font-normal text-muted-foreground">
                  Đã chọn {selection.slotIds.length} khung giờ
                </span>
              )}
            </h3>
            <Button
              type="button"
              size="sm"
              variant="outline"
              disabled={!canLoadSlots}
              onClick={() => {
                updateSelection({ slotIds: [] });
                setReloadSlots((value) => value + 1);
              }}
            >
              Tải lại lịch sân
            </Button>
          </div>
          {!canLoadSlots && (
            <p className="text-sm text-muted-foreground">
              {selection.courtId
                ? "Chọn ngày chơi để xem lịch sân."
                : "Chọn cơ sở và sân để xem giờ chơi còn trống."}
            </p>
          )}
          {canLoadSlots && (
            <>
              {!slots && !availabilityError && (
                <p role="status" className="text-sm text-muted-foreground">
                  Đang tải lịch sân…
                </p>
              )}
              {availabilityError && (
                <p role="alert" className="text-sm text-destructive">
                  {availabilityError}
                </p>
              )}
              {slots && availableSlots.length === 0 && (
                <p className="text-sm text-muted-foreground">
                  Không còn giờ trống có thể đặt trong ngày này. Hãy chọn ngày khác hoặc sân khác.
                </p>
              )}
              {availableSlots.length > 0 && (
                <p className="text-xs text-muted-foreground">
                  Chọn một hoặc nhiều khung giờ. Thời gian theo giờ Việt Nam (UTC+7).
                </p>
              )}
              <div className="grid max-h-48 grid-cols-2 gap-2 overflow-y-auto pr-1">
                {availableSlots.map((slot) => (
                  <label
                    key={slot.timeSlotId}
                    className="flex items-center gap-2 rounded-md border p-2 text-sm"
                  >
                    <input
                      type="checkbox"
                      value={slot.timeSlotId}
                      checked={selection.slotIds.includes(slot.timeSlotId)}
                      onChange={(event) =>
                        updateSelection({
                          slotIds: event.target.checked
                            ? [...selection.slotIds, slot.timeSlotId]
                            : selection.slotIds.filter((id) => id !== slot.timeSlotId),
                        })
                      }
                    />
                    <span>
                      {slotTime(slot.startTime).slice(0, 5)}–{slotTime(slot.endTime).slice(0, 5)}
                      <span className="block font-mono">{formatBookingMoney(slot.price)}</span>
                    </span>
                  </label>
                ))}
              </div>
            </>
          )}
        </section>

        <label className="grid gap-1 text-sm">
          Mã giảm giá (tùy chọn · áp dụng cho cả Guest)
          <Input
            name="voucherCode"
            maxLength={50}
            value={selection.voucherCode}
            placeholder="Nhập mã giảm giá"
            onChange={(event) => updateSelection({ voucherCode: event.target.value })}
          />
        </label>
      </fieldset>

      {customerReady && selection.slotIds.length > 0 && !currentQuote && !error && (
        <p className="text-sm">Đang kiểm tra lịch và giá…</p>
      )}
      {currentQuote && (
        <section className="grid gap-1 rounded-lg bg-muted p-3 text-sm" aria-label="Tóm tắt phiếu">
          <p className="font-semibold">{customerSummary}</p>
          <p>
            {venue?.name} · {court?.name} · {formatBookingDate(selection.date)}
          </p>
          {availableSlots
            .filter((slot) => selection.slotIds.includes(slot.timeSlotId))
            .map((slot) => (
              <p key={slot.timeSlotId}>
                {slotTime(slot.startTime).slice(0, 5)}–{slotTime(slot.endTime).slice(0, 5)}
                {" · "}
                {formatBookingMoney(slot.price)}
              </p>
            ))}
          {currentQuote.discount > 0 && <p>Giảm giá · −{formatBookingMoney(currentQuote.discount)}</p>}
          <p className="mt-1 font-semibold">Tiền phải trả · {formatBookingMoney(currentQuote.totalAmount)}</p>
          <p className="text-muted-foreground">
            Phiếu sẽ ở trạng thái chờ thanh toán (có thể xác nhận thu tiền mặt sau khi tạo).
          </p>
        </section>
      )}
      {error && (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}
      <Button type="submit" disabled={saving || !currentQuote || !customerReady}>
        {saving ? "Đang tạo phiếu…" : "Tạo phiếu"}
      </Button>
    </form>
  );
}
