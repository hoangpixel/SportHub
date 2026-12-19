import { Select2 } from '@/components/ui/select2';
import { CalendarDays, Clock } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { venueDate } from '@/services/court-contract.mjs';
import {
  recurringWeekdays,
  toggleRecurringSlot,
  recurringMoney,
  recurringDate,
} from '@/services/recurring-selection.mjs';

export function RecurringSelection({
  selection,
  onChange,
  slots,
  disabled,
  policy,
  minimumDate = venueDate(),
  fixedMonths = false,
}) {
  const change = (key, value) => onChange({ ...selection, [key]: value });
  const selected = slots.filter((slot) => selection.timeSlotIds.includes(slot.id));
  const discounts = policy ? [policy.discountOne, policy.discountTwo, policy.discountThree] : [];
  return (
    <fieldset disabled={disabled} className="min-w-0 space-y-5">
      <div className="grid gap-4 sm:grid-cols-2">
        <label className="grid gap-1.5 text-sm font-medium" htmlFor="recurring-start">
          Ngày bắt đầu
          <Input
            id="recurring-start"
            type="date"
            min={minimumDate}
            value={selection.startDate}
            className="h-9 bg-background"
            onChange={(event) => change("startDate", event.target.value)}
          />
        </label>
        <div className="grid gap-1.5 text-sm font-medium">
          <label htmlFor="recurring-months">Thời hạn</label>
          <Select2
            id="recurring-months"
            className="h-9 w-full rounded-lg border border-input bg-background px-2.5 text-sm"
            value={selection.months}
            disabled={disabled || fixedMonths}
            onChange={(event) => change("months", Number(event.target.value))}
          >
            {[1, 2, 3].map((month) => (
              <option key={month} value={month}>
                {month} tháng
                {Number.isFinite(discounts[month - 1]) ? ` · gợi ý giảm ${discounts[month - 1]}%` : ""}
              </option>
            ))}
          </Select2>
        </div>
      </div>
      <fieldset className="space-y-2">
        <legend className="mb-2 text-sm font-medium">Ngày chơi hằng tuần</legend>
        <div className="flex flex-wrap gap-2">
          {recurringWeekdays.map((day, index) => {
            const value = index + 1,
              active = selection.weekdays.includes(value);
            return (
              <Button
                key={day}
                type="button"
                size="sm"
                disabled={disabled}
                variant={active ? "default" : "outline"}
                aria-pressed={active}
                onClick={() =>
                  change(
                    "weekdays",
                    active
                      ? selection.weekdays.filter((item) => item !== value)
                      : [...selection.weekdays, value].sort((a, b) => a - b)
                  )
                }
              >
                {day}
              </Button>
            );
          })}
        </div>
      </fieldset>
      <fieldset className="space-y-2">
        <legend className="mb-1 text-sm font-medium">Khung giờ mong muốn</legend>
        <p id="recurring-slot-hint" className="text-xs text-muted-foreground">
          Chọn một hoặc nhiều khung giờ liền nhau. Lịch trống từng buổi sẽ được kiểm tra ở bước tiếp theo.
        </p>
        <div
          className="grid max-h-56 grid-cols-2 gap-2 overflow-y-auto p-1 sm:grid-cols-3"
          aria-describedby="recurring-slot-hint"
        >
          {slots.map((slot) => (
            <Button
              key={slot.id}
              type="button"
              size="sm"
              className="h-9 tabular-nums"
              disabled={disabled}
              aria-pressed={selection.timeSlotIds.includes(slot.id)}
              variant={selection.timeSlotIds.includes(slot.id) ? "default" : "outline"}
              onClick={() =>
                change("timeSlotIds", toggleRecurringSlot(slots, selection.timeSlotIds, slot.id))
              }
            >
              {slot.startTime} – {slot.endTime}
            </Button>
          ))}
        </div>
        {selected.length > 0 && (
          <p className="flex items-center gap-1.5 text-xs font-medium">
            <Clock className="size-3.5" aria-hidden="true" />
            Đã chọn {selected[0].startTime} – {selected.at(-1).endTime}
          </p>
        )}
      </fieldset>
    </fieldset>
  );
}

export function RecurringQuote({ quote, months, slots, sessionActions, label = "Tổng tham khảo" }) {
  const conflicts = quote.sessions.filter((session) => session.conflict).length;
  return (
    <div className="flex min-h-0 min-w-0 flex-1 flex-col gap-4">
      <dl className="grid shrink-0 grid-cols-2 gap-3 rounded-xl border bg-muted/40 p-4 text-sm">
        <div>
          <dt className="text-muted-foreground">Tiền sân</dt>
          <dd className="mt-1 font-semibold tabular-nums">{recurringMoney(quote.subtotal)}</dd>
        </div>
        <div>
          <dt className="text-muted-foreground">
            Ưu đãi{quote.discountPercent > 0 ? ` ${quote.discountPercent}%` : ""}
          </dt>
          <dd className="mt-1 font-semibold tabular-nums">
            {quote.discountAmount > 0 ? "−" + recurringMoney(quote.discountAmount) : "Chưa áp dụng"}
          </dd>
        </div>
        <div className="col-span-2 flex flex-wrap items-baseline justify-between gap-2 border-t pt-3">
          <dt className="font-semibold">{label}</dt>
          <dd className="text-xl font-bold tabular-nums">{recurringMoney(quote.totalAmount)}</dd>
        </div>
      </dl>
      {(conflicts > 0 || !quote.meetsMinimum) && (
        <div className="shrink-0 space-y-1 rounded-xl border border-warning/30 bg-warning/10 p-3 text-sm text-warning-text">
          {conflicts > 0 && (
            <p>
              {conflicts} buổi cần xem lại giờ. Hãy chọn lại lịch trống hoặc liên hệ chủ sân trước khi gửi để
              yêu cầu có thể được duyệt.
            </p>
          )}
          {conflicts > 0 && <p>Tổng tham khảo chưa loại trừ các buổi cần xem lại giờ.</p>}
          {!quote.meetsMinimum && <p>Ưu đãi cần ít nhất {quote.minSessions / months} buổi mỗi tháng.</p>}
        </div>
      )}
      <section
        aria-label="Chi tiết từng buổi"
        className="flex min-h-0 min-w-0 flex-1 flex-col overflow-hidden rounded-xl border"
      >
        <div className="flex shrink-0 flex-wrap items-baseline justify-between gap-1 border-b bg-muted/40 px-3 py-2.5">
          <h3 className="flex items-center gap-1.5 text-sm font-semibold">
            <CalendarDays className="size-4" aria-hidden="true" />
            Chi tiết từng buổi
          </h3>
          <span className="text-xs text-muted-foreground">
            {quote.sessions.length} buổi{quote.sessions.length > 5 ? " · Cuộn để xem thêm" : ""}
          </span>
        </div>
        {quote.sessions.length > 0 ? (
          <ul
            aria-label="Danh sách buổi chơi"
            tabIndex={quote.sessions.length > 5 ? 0 : undefined}
            className="max-h-80 min-h-0 min-w-0 flex-1 divide-y overflow-y-auto px-3 focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-ring lg:max-h-none"
          >
            {quote.sessions.map((session) => {
              const chosen = slots.filter((slot) => session.timeSlotIds.includes(slot.id));
              return (
                <li
                  key={session.date}
                  className="flex flex-wrap items-center justify-between gap-2 py-3 text-sm"
                >
                  <div className="min-w-0">
                    <time dateTime={session.date.slice(0, 10)} className="font-medium">
                      {recurringDate(session.date)}
                    </time>
                    {chosen.length > 0 && (
                      <p className="mt-0.5 text-xs text-muted-foreground">
                        {chosen[0].startTime} – {chosen.at(-1).endTime}
                      </p>
                    )}
                  </div>
                  <span
                    className={
                      session.conflict
                        ? "text-xs font-medium text-warning-text"
                        : "font-semibold tabular-nums"
                    }
                  >
                    {session.conflict ? "Cần xem lại giờ" : recurringMoney(session.total)}
                  </span>
                  {sessionActions && (
                    <div className="flex w-full flex-wrap gap-2">{sessionActions(session)}</div>
                  )}
                </li>
              );
            })}
          </ul>
        ) : (
          <p className="p-4 text-sm text-muted-foreground">
            Chưa có buổi chơi trong khoảng thời gian đã chọn.
          </p>
        )}
      </section>
    </div>
  );
}
