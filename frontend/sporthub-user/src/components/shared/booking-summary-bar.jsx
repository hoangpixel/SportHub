import { Link } from 'react-router-dom';
import { ArrowRight } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { groupPaymentSlots } from '@/services/payment-slots.mjs';
import './booking-summary-bar.css';

export function BookingSummaryBar({
  recovery,
  courtName,
  dateText,
  timeText,
  total = 0,
  icon = "🏸",
  canContinue,
  onContinue,
  onClear,
  selectionLabel,
}) {
  const { pending, receipt, details, remaining, loading, error } = recovery;
  const slots = pending ? groupPaymentSlots(details?.slots) : [];
  const first = slots[0];
  const name = pending
    ? first?.courtName || "Đơn đang chờ thanh toán"
    : courtName || "Vui lòng chọn khung giờ trên bảng";
  const date =
    pending && first?.date
      ? new Date(first.date.slice(0, 10) + "T00:00:00").toLocaleDateString("vi-VN")
      : dateText;
  const range = pending
    ? slots
        .slice(0, 2)
        .map((slot) => `${slot.startTime?.slice(0, 5)}–${slot.endTime?.slice(0, 5)}`)
        .join(", ") + (slots.length > 2 ? ` (+${slots.length - 2})` : "")
    : timeText;
  return (
    <section aria-label="Thanh đặt sân" className="booking-summary-bar">
      <div className="booking-summary-bar__info">
        <span aria-hidden="true" className="booking-summary-bar__icon">
          {icon}
        </span>
        <div className="min-w-0">
          <div className="flex flex-wrap items-center gap-x-2 gap-y-0.5">
            <strong className="text-sm">{name}</strong>
            {pending ? (
              <span className="booking-summary-bar__badge">Chờ thanh toán</span>
            ) : (
              selectionLabel && <span className="text-[11px] text-muted-foreground">{selectionLabel}</span>
            )}
          </div>
          <p className="text-xs text-muted-foreground leading-5">
            {error ||
              (loading ? (
                "Đang kiểm tra đơn chờ…"
              ) : (
                <>
                  {date} · {range || "Chưa chọn khung giờ"}
                  {pending && (
                    <>
                      {" · giữ chỗ còn "}
                      <span className="font-semibold tabular-nums text-foreground">
                        {String(Math.floor(remaining / 60)).padStart(2, "0")}:
                        {String(remaining % 60).padStart(2, "0")}
                      </span>
                    </>
                  )}
                </>
              ))}
          </p>
        </div>
      </div>
      <div className="booking-summary-bar__actions">
        <div className="shrink-0 text-right">
          <span className="hidden text-[10px] font-bold uppercase text-muted-foreground sm:block">
            Tổng thanh toán
          </span>
          <strong className="text-lg font-extrabold tabular-nums">
            {Number(pending ? receipt.totalAmount : total).toLocaleString("vi-VN")}đ
          </strong>
        </div>
        {!pending && onClear && (
          <Button variant="ghost" size="sm" onClick={onClear}>
            Bỏ chọn
          </Button>
        )}
        {pending ? (
          <Link className="booking-summary-bar__continue" to={"/payment?bookingId=" + receipt.bookingId}>
            Tiếp tục thanh toán <ArrowRight aria-hidden="true" className="size-4" />
          </Link>
        ) : (
          <Button
            className="booking-summary-bar__continue"
            disabled={!canContinue || loading || Boolean(error)}
            onClick={onContinue}
          >
            Tiếp tục đặt sân <ArrowRight aria-hidden="true" className="size-4" />
          </Button>
        )}
      </div>
    </section>
  );
}
