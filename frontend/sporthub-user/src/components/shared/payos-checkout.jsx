import { useEffect, useRef, useState } from 'react';
import { QRCodeSVG } from 'qrcode.react';
import { Button } from '@/components/ui/button';
import { remainingHoldSeconds } from './booking-hold';

export function PayOSCheckout({ payment, serverNow, holdDeadline, onRefresh, busy }) {
  const deadline =
    holdDeadline && Date.parse(holdDeadline) < Date.parse(payment.expiresAtUtc)
      ? holdDeadline
      : payment.expiresAtUtc;
  const [observation, setObservation] = useState(() => ({ at: Date.now(), serverNow, deadline }));
  const [tick, setTick] = useState(Date.now());
  const notified = useRef(false);
  useEffect(() => {
    const at = Date.now();
    setObservation({ at, serverNow, deadline });
    setTick(at);
    notified.current = false;
    const timer = setInterval(() => setTick(Date.now()), 1000);
    return () => clearInterval(timer);
  }, [deadline, serverNow]);
  const remaining = remainingHoldSeconds(observation.deadline, observation.serverNow, observation.at, tick);
  useEffect(() => {
    if (remaining === 0 && !notified.current) {
      notified.current = true;
      onRefresh?.();
    }
  }, [remaining, onRefresh]);
  return (
    <div className="space-y-2 text-center">
      {remaining > 0 ? (
        <>
          <h3 className="text-base font-bold">Quét mã để thanh toán</h3>
          <div>
            <p className="text-sm text-muted-foreground">Số tiền cần chuyển</p>
            <p className="mt-1 text-3xl font-extrabold tabular-nums">
              {Number(payment.amount).toLocaleString("vi-VN")}đ
            </p>
          </div>
          {payment.qrCode ? (
            <div className="mx-auto aspect-square w-full max-w-[224px] rounded-2xl border border-slate-200 bg-white p-3 shadow-sm">
              <QRCodeSVG
                value={payment.qrCode}
                size={208}
                marginSize={4}
                bgColor="#ffffff"
                fgColor="#000000"
                className="h-full w-full"
                title="QR chuyển khoản ngân hàng payOS"
              />
            </div>
          ) : (
            <p className="rounded-xl bg-muted p-4 text-sm text-muted-foreground">
              Mở trang payOS bên dưới để xem mã QR của giao dịch này.
            </p>
          )}
          <p className="text-sm text-muted-foreground">Kiểm tra số tiền trong ứng dụng trước khi xác nhận</p>
          <p className="text-xs text-muted-foreground">
            Chưa nhận được xác nhận thanh toán. Trang tự cập nhật khi ngân hàng gửi kết quả.
          </p>
          {payment.checkoutUrl && (
            <a
              className="flex min-h-10 items-center justify-center rounded-lg bg-primary px-4 py-2 text-sm font-bold text-primary-foreground"
              href={payment.checkoutUrl}
              target="_blank"
              rel="noopener noreferrer"
            >
              Mở trang thanh toán PayOS
            </a>
          )}
        </>
      ) : (
        <p role="status" className="rounded-xl bg-muted p-4 text-sm">
          {remaining === 0
            ? "Đã hết thời gian giữ chỗ"
            : "Chưa xác minh được hạn thanh toán. Vui lòng tải lại trạng thái đơn."}
        </p>
      )}
      <Button className="w-full" variant="outline" disabled={busy} onClick={onRefresh}>
        Đọc lại trạng thái
      </Button>
    </div>
  );
}
