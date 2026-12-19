import { useEffect, useMemo, useRef, useState } from 'react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Textarea } from '@/components/ui/textarea';
import { RecurringSelection, RecurringQuote } from '@/components/shared/recurring-selection';
import { recurringApi } from '@/services/recurringBookingService';
import { getCourt } from '@/services/venueService';
import { venueDate } from '@/services/court-contract.mjs';
import {
  recurringSlots,
  recurringSelectionIssue,
  recurringDate,
  toggleRecurringSlot,
} from '@/services/recurring-selection.mjs';

const dateKey = (value) => value.slice(0, 10);
const initialSelection = (request) => {
  const selection = request.offeredSelection || request.requestedSelection;
  return {
    ...selection,
    startDate: dateKey(selection.startDate),
    excludedDates: (selection.excludedDates || []).map(dateKey),
    replacements: Object.fromEntries(
      Object.entries(selection.replacements || {}).map(([date, ids]) => [dateKey(date), ids])
    ),
  };
};

export function RecurringOfferEditor({ request, onClose, onSaved }) {
  const [selection, setSelection] = useState(() => initialSelection(request));
  const [discount, setDiscount] = useState(
    request.offeredQuote?.discountPercent ?? request.requestedQuote.discountPercent
  );
  const [note, setNote] = useState(request.offerNote || "");
  const [catalog, setCatalog] = useState(null),
    [attempt, setAttempt] = useState(0);
  const [quote, setQuote] = useState(null),
    [error, setError] = useState("");
  const [busy, setBusy] = useState(false),
    [uncertain, setUncertain] = useState(false);
  const [editedSession, setEditedSession] = useState(null);
  const alive = useRef(false),
    lock = useRef(false),
    revision = useRef(0);
  const slots = useMemo(
    () => recurringSlots(catalog, {}, selection.startDate) || [],
    [catalog, selection.startDate]
  );
  const issue = recurringSelectionIssue(selection, slots);
  useEffect(() => {
    alive.current = true;
    return () => {
      alive.current = false;
      revision.current++;
    };
  }, []);
  useEffect(() => {
    let active = true;
    setCatalog(null);
    setError("");
    getCourt(request.courtId)
      .then((value) => {
        if (recurringSlots(value) === null) throw new Error("Missing slots");
        if (active) setCatalog(value);
      })
      .catch(() => {
        if (active) setError("Chưa tải được khung giờ của sân. Hãy thử lại.");
      });
    return () => {
      active = false;
    };
  }, [request.courtId, attempt]);

  function change(next) {
    if (lock.current) return;
    revision.current++;
    setSelection(next);
    setQuote(null);
    setError("");
  }
  async function preview() {
    if (lock.current || !catalog || issue) return;
    const current = revision.current;
    lock.current = true;
    setBusy(true);
    setQuote(null);
    setError("");
    try {
      const next = await recurringApi.offerQuote(request.id, {
        selection,
        discountPercent: Number(discount),
        version: request.offerVersion,
      });
      if (alive.current && current === revision.current) setQuote(next);
    } catch (failure) {
      if (alive.current)
        setError(failure.response?.data?.message || "Chưa tính lại được giá. Hãy kiểm tra lịch và thử lại.");
    } finally {
      lock.current = false;
      if (alive.current) setBusy(false);
    }
  }
  async function send() {
    if (lock.current || uncertain || !quote?.canConfirm) return;
    lock.current = true;
    setBusy(true);
    setError("");
    try {
      const next = await recurringApi.managerOffer(request.id, {
        selection,
        discountPercent: Number(discount),
        note: note.trim() || null,
        version: request.offerVersion,
        revision: quote.revision,
      });
      if (!next?.id || next.status !== "OFFERED") throw new Error("Unknown result");
      if (alive.current) onSaved(next);
    } catch (failure) {
      if (!alive.current) return;
      if (!failure.response || failure.response.status >= 500) {
        setUncertain(true);
        setError(
          "Chưa xác nhận được kết quả gửi. Đóng phần chỉnh lịch rồi làm mới yêu cầu để kiểm tra trước khi gửi lại."
        );
      } else
        setError(failure.response?.data?.message || "Yêu cầu đã thay đổi. Hãy làm mới để xem lịch mới nhất.");
    } finally {
      lock.current = false;
      if (alive.current) setBusy(false);
    }
  }

  return (
    <section className="space-y-4 border-t pt-4" aria-label="Điều chỉnh lịch cố định">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h4 className="font-bold">Điều chỉnh lịch và giá</h4>
        <Button size="sm" variant="ghost" disabled={busy} onClick={onClose}>
          Đóng chỉnh lịch
        </Button>
      </div>
      <p className="text-xs text-muted-foreground">
        Giữ nguyên sân và gói {request.requestedSelection.months} tháng. Khách có tối đa 24 giờ để xác nhận
        lịch mới, trước mốc thanh toán cuối cùng 48 giờ trước buổi đầu. Gửi đề nghị chưa giữ chỗ.
      </p>
      {!catalog && !error && (
        <p role="status" className="text-sm">
          Đang tải khung giờ…
        </p>
      )}
      {error && (
        <div role="alert" className="space-y-2 text-sm text-destructive">
          <p>{error}</p>
          {!catalog && (
            <Button size="sm" variant="outline" onClick={() => setAttempt((value) => value + 1)}>
              Tải lại khung giờ
            </Button>
          )}
        </div>
      )}
      {catalog && (
        <>
          <RecurringSelection
            selection={selection}
            slots={slots}
            fixedMonths
            disabled={busy || uncertain}
            minimumDate={venueDate()}
            onChange={(next) => {
              change({ ...next, excludedDates: [], replacements: {} });
              setEditedSession(null);
            }}
          />
          <label className="grid gap-1 text-sm" htmlFor="recurring-offer-discount">
            Ưu đãi (%)
            <Input
              id="recurring-offer-discount"
              type="number"
              min="0"
              max="100"
              step="1"
              disabled={busy || uncertain}
              value={discount}
              onChange={(event) => {
                setDiscount(event.target.value);
                revision.current++;
                setQuote(null);
              }}
            />
          </label>
          <label className="grid gap-1 text-sm" htmlFor="recurring-offer-note">
            Nội dung phản hồi
            <Textarea
              id="recurring-offer-note"
              maxLength={1000}
              rows={3}
              value={note}
              disabled={busy || uncertain}
              onChange={(event) => setNote(event.target.value)}
              placeholder="Giải thích những buổi hoặc mức giá đã thay đổi…"
            />
          </label>
          {selection.excludedDates.length > 0 && (
            <div className="space-y-2 rounded-lg border p-3 text-xs">
              <p className="font-semibold">Các buổi đã bỏ khỏi lịch</p>
              {selection.excludedDates.map((date) => (
                <div key={date} className="flex items-center justify-between gap-2">
                  <span>{recurringDate(date)}</span>
                  <Button
                    size="sm"
                    variant="outline"
                    disabled={busy || uncertain}
                    onClick={() =>
                      change({
                        ...selection,
                        excludedDates: selection.excludedDates.filter((value) => value !== date),
                      })
                    }
                  >
                    Khôi phục buổi
                  </Button>
                </div>
              ))}
            </div>
          )}
          {editedSession && (
            <fieldset disabled={busy || uncertain} className="space-y-3 rounded-xl border bg-muted/30 p-3">
              <legend className="text-sm font-semibold">
                Đổi giờ buổi {recurringDate(editedSession.date)}
              </legend>
              <div className="grid grid-cols-2 gap-2">
                {slots.map((slot) => (
                  <Button
                    key={slot.id}
                    size="sm"
                    type="button"
                    variant={editedSession.ids.includes(slot.id) ? "default" : "outline"}
                    aria-pressed={editedSession.ids.includes(slot.id)}
                    onClick={() =>
                      setEditedSession({
                        ...editedSession,
                        ids: toggleRecurringSlot(slots, editedSession.ids, slot.id),
                      })
                    }
                  >
                    {slot.startTime} – {slot.endTime}
                  </Button>
                ))}
              </div>
              <div className="flex flex-wrap gap-2">
                <Button
                  size="sm"
                  disabled={!editedSession.ids.length}
                  onClick={() => {
                    change({
                      ...selection,
                      replacements: { ...selection.replacements, [editedSession.date]: editedSession.ids },
                    });
                    setEditedSession(null);
                  }}
                >
                  Áp dụng giờ buổi này
                </Button>
                <Button size="sm" variant="outline" onClick={() => setEditedSession(null)}>
                  Bỏ qua
                </Button>
              </div>
            </fieldset>
          )}
          <Button
            size="sm"
            variant="outline"
            disabled={
              busy ||
              uncertain ||
              Boolean(issue) ||
              !Number.isInteger(Number(discount)) ||
              Number(discount) < 0 ||
              Number(discount) > 100
            }
            onClick={preview}
          >
            {busy ? "Đang xử lý…" : "Xem lại lịch và giá"}
          </Button>
          {quote && (
            <div className="flex h-[32rem] min-h-0 flex-col">
              <RecurringQuote
                quote={quote}
                months={selection.months}
                slots={slots}
                label="Tổng theo điều chỉnh"
                sessionActions={(session) => (
                  <>
                    <Button
                      size="sm"
                      variant="outline"
                      disabled={busy || uncertain}
                      onClick={() =>
                        setEditedSession({ date: dateKey(session.date), ids: session.timeSlotIds })
                      }
                    >
                      Đổi giờ buổi
                    </Button>
                    <Button
                      size="sm"
                      variant="outline"
                      disabled={busy || uncertain}
                      onClick={() => {
                        const date = dateKey(session.date),
                          replacements = { ...selection.replacements };
                        delete replacements[date];
                        change({
                          ...selection,
                          excludedDates: [...selection.excludedDates, date],
                          replacements,
                        });
                      }}
                    >
                      Bỏ buổi
                    </Button>
                  </>
                )}
              />
            </div>
          )}
          <Button disabled={busy || uncertain || !quote?.canConfirm || Boolean(editedSession)} onClick={send}>
            Gửi lịch điều chỉnh cho khách
          </Button>
        </>
      )}
    </section>
  );
}
