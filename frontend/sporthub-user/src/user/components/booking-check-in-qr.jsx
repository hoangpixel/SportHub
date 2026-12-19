import { useEffect, useState } from 'react';
import { QrCode } from 'lucide-react';
import { QRCodeSVG } from 'qrcode.react';
import { Button } from '@/components/ui/button';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from '@/components/ui/dialog';
import { bookingAttendance } from '@/services/bookingAttendance';
import { apiError } from '@/services/venueService';

const expiryTime = new Intl.DateTimeFormat("vi-VN", {
  hour: "2-digit",
  minute: "2-digit",
  second: "2-digit",
  timeZone: "Asia/Ho_Chi_Minh",
});

export function BookingCheckInQr({ bookingId }) {
  const [open, setOpen] = useState(false);
  return (
    <Dialog open={open} onOpenChange={setOpen}>
      <DialogTrigger render={<Button type="button" size="sm" variant="outline" />}>
        <QrCode className="size-4" aria-hidden="true" /> Hiện mã QR check-in
      </DialogTrigger>
      {open && (
        <DialogContent className="sm:max-w-sm">
          <DialogHeader>
            <DialogTitle>Mã QR check-in</DialogTitle>
            <DialogDescription>Đưa mã cho nhân viên tại cơ sở để xác nhận lượt chơi.</DialogDescription>
          </DialogHeader>
          <CheckInCode key={bookingId} bookingId={bookingId} />
        </DialogContent>
      )}
    </Dialog>
  );
}

function CheckInCode({ bookingId }) {
  const [code, setCode] = useState(null);
  const [error, setError] = useState("");
  const [revision, setRevision] = useState(0);
  useEffect(() => {
    const request = new AbortController();
    let refreshTimer;
    let expiryTimer;
    async function load() {
      try {
        const next = await bookingAttendance.code(bookingId, request.signal);
        if (request.signal.aborted) return;
        const remaining = Date.parse(next.expiresAt) - Date.now();
        if (remaining <= 0) throw new Error("Mã vừa hết hạn. Vui lòng thử lại.");
        clearTimeout(expiryTimer);
        setCode(next);
        expiryTimer = setTimeout(() => setCode(null), remaining);
        refreshTimer = setTimeout(load, Math.max(1000, remaining - 30000));
      } catch (failure) {
        if (request.signal.aborted) return;
        clearTimeout(expiryTimer);
        setCode(null);
        setError(apiError(failure));
      }
    }
    load();
    return () => {
      request.abort();
      clearTimeout(refreshTimer);
      clearTimeout(expiryTimer);
    };
  }, [bookingId, revision]);

  if (error)
    return (
      <div role="alert" className="space-y-2">
        <p className="text-destructive">{error}</p>
        <Button
          type="button"
          variant="outline"
          onClick={() => {
            setError("");
            setRevision((value) => value + 1);
          }}
        >
          Thử lại
        </Button>
      </div>
    );
  if (!code || Date.parse(code.expiresAt) <= Date.now()) return <p role="status">Đang tải mã check-in…</p>;
  return (
    <div className="grid justify-items-center gap-3">
      <div className="w-full max-w-56 rounded-xl border bg-white p-2">
        <QRCodeSVG
          value={code.value}
          marginSize={4}
          className="h-auto w-full"
          title="QR xác nhận lượt chơi"
        />
      </div>
      <p className="text-xs text-muted-foreground">
        Có hiệu lực đến {expiryTime.format(new Date(code.expiresAt))} (giờ Việt Nam).
      </p>
    </div>
  );
}
