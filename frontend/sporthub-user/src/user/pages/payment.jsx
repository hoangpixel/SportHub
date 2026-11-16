import { useEffect, useRef, useState } from 'react';
import { Link, useLocation } from 'react-router-dom';
import { ShieldCheck, AlertCircle } from 'lucide-react';
import { Card, CardContent } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { loadBookingPayment, startMockPayment, completeMockPayment } from '@/services/paymentService';
import { cancelPendingBooking, quotePendingVoucher, updatePendingVoucher } from '@/services/pendingBookingService';
import { BookingHold } from '@/components/shared/booking-hold';
import { Input } from '@/components/ui/input';
import { PaidCancellation } from '@/components/shared/paid-cancellation';

export default function UserPaymentPage() {
  const location = useLocation();
  const queryId = new URLSearchParams(location.search).get('bookingId');
  const bookingId = Number(queryId ?? location.state?.bookingId);
  const validId = Number.isSafeInteger(bookingId) && bookingId > 0;
  const [receipt, setReceipt] = useState(null);
  const [error, setError] = useState('');
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [voucherInput, setVoucherInput] = useState('');
  const [voucherQuote, setVoucherQuote] = useState(null);
  const [notice, setNotice] = useState('');
  const inFlight = useRef(false);
  const attemptKey = useRef(null);

  useEffect(() => {
    let active = true;
    setReceipt(null);
    setError('');
    setLoading(validId);
    attemptKey.current = null;
    if (validId) loadBookingPayment(bookingId)
      .then(data => { if (active) { setReceipt(data); setVoucherInput(data.voucherCode || ''); } })
      .catch(exception => { if (active) setError(exception.response?.data?.message || exception.message); })
      .finally(() => { if (active) setLoading(false); });
    const refresh = typeof window === 'undefined' || !validId ? null : setInterval(() => {
      loadBookingPayment(bookingId).then(data => { if (active && !inFlight.current) setReceipt(data); }).catch(() => {});
    }, 15000);
    return () => { active = false; if (refresh) clearInterval(refresh); };
  }, [bookingId, validId]);

  const act = async (result) => {
    if (inFlight.current || !receipt) return;
    inFlight.current = true;
    setBusy(true);
    setError('');
    try {
      let data;
      if (result) {
        data = await completeMockPayment(bookingId, receipt.payment.id, result);
      } else {
        const storageKey = 'sporthub.mockPayment.' + bookingId;
        if (!attemptKey.current) {
          let saved;
          try { saved = sessionStorage.getItem(storageKey); } catch { }
          attemptKey.current = receipt.payment?.status === 'FAILED' ? crypto.randomUUID() : (saved || crypto.randomUUID());
          try { sessionStorage.setItem(storageKey, attemptKey.current); } catch { }
        }
        data = await startMockPayment(bookingId, attemptKey.current, receipt.priceRevision, receipt.totalAmount);
      }
      setReceipt(data);
      if (data.payment?.status !== 'PENDING') {
        attemptKey.current = null;
        try { sessionStorage.removeItem('sporthub.mockPayment.' + bookingId); } catch { }
      }
    } catch (exception) {
      setError(exception.response?.data?.message || 'Chưa nhận được kết quả. Thử lại giữ nguyên giao dịch hoặc tải lại trang để đối chiếu server.');
      if (exception.response?.status === 409) { try { setReceipt(await loadBookingPayment(bookingId)); } catch {} }
    } finally {
      inFlight.current = false;
      setBusy(false);
    }
  };

  const reload = async () => {
    try { setReceipt(await loadBookingPayment(bookingId)); }
    catch (failure) { setError(failure.response?.data?.message || 'Không tải được trạng thái đơn.'); }
  };
  const pendingAction = async action => {
    if (inFlight.current) return;
    inFlight.current = true; setBusy(true); setError(''); setNotice('');
    try { await action(); }
    catch (failure) { setError(failure.response?.data?.message || failure.message); await reload(); }
    finally { inFlight.current = false; setBusy(false); }
  };
  const previewVoucher = () => pendingAction(async () => { setVoucherQuote(null); setVoucherQuote(await quotePendingVoucher(bookingId, voucherInput)); });
  const applyVoucher = () => pendingAction(async () => {
    await updatePendingVoucher(bookingId, voucherQuote);
    attemptKey.current = null;
    try { sessionStorage.removeItem('sporthub.mockPayment.' + bookingId); } catch {}
    const data = await loadBookingPayment(bookingId); setReceipt(data); setVoucherInput(data.voucherCode || ''); setVoucherQuote(null);
    setNotice('Đã cập nhật tổng tiền từ server. Xác nhận số tiền mới trước khi tạo lần thanh toán mới.');
  });
  const cancel = () => pendingAction(async () => { await cancelPendingBooking(bookingId); setVoucherQuote(null); await reload(); });

  if (!validId) return (
    <div className="py-24 max-w-md mx-auto text-center space-y-4 px-4">
      <AlertCircle className="size-10 mx-auto text-muted-foreground" />
      <h1 className="text-xl font-bold">Chưa có mã đơn đặt sân</h1>
      <Button asChild><Link to="/venues">Chọn sân</Link></Button>
    </div>
  );

  const money = amount => amount.toLocaleString('vi-VN') + 'đ';
  const canPay = receipt?.mockEnabled && receipt.bookingStatus === 'PENDING' && receipt.payment?.status !== 'SUCCESS';
  return (
    <div className="py-8 mx-auto max-w-3xl px-4 space-y-6">
      <h1 className="text-2xl font-extrabold">Thanh toán đơn đặt sân</h1>
      {loading && <p role="status">Đang tải đơn từ server…</p>}
      {error && <p role="alert" className="text-destructive">{error}</p>}
      {notice && <p role="status" className="text-sm">{notice}</p>}
      {receipt && <Card className="rounded-2xl border-border bg-card">
        <CardContent className="p-6 space-y-4">
          <div className="flex items-center gap-2"><ShieldCheck className="size-5" />Thông tin do server xác nhận</div>
          <dl className="grid grid-cols-2 gap-3 text-sm">
            <dt>Mã đơn</dt><dd className="font-mono font-bold">#{receipt.bookingId}</dd>
            <dt>Mã đặt sân</dt><dd className="font-mono break-all">{receipt.bookingCode}</dd>
            <dt>Ngày</dt><dd>{receipt.bookingDate?.slice(0, 10)}</dd>
            <dt>Trạng thái đơn</dt><dd className="font-bold">{receipt.bookingStatus}</dd>
            <dt>Voucher</dt><dd>{receipt.voucherCode || 'Không áp dụng'}</dd>
            <dt>Tạm tính từ server</dt><dd>{money(receipt.subtotal)}</dd>
            <dt>Giảm giá từ server</dt><dd>{money(receipt.discount)}</dd>
            <dt>Tổng phải trả</dt><dd className="font-mono font-bold">{money(receipt.totalAmount)}</dd>
            <dt>Thanh toán</dt><dd>{receipt.payment ? '#' + receipt.payment.id + ' · ' + receipt.payment.status : 'Chưa tạo giao dịch'}</dd>
          </dl>
          {receipt.bookingStatus === 'PENDING' && <>
            <BookingHold deadline={receipt.holdExpiresAtUtc} serverNow={receipt.serverNowUtc} onExpired={reload} />
            <div className="border-t border-border pt-4 space-y-3">
              <p className="font-bold text-sm">Đổi hoặc bỏ voucher trên đơn chờ</p>
              <Input aria-label="Voucher của đơn chờ" value={voucherInput} maxLength={50} disabled={busy} onChange={event => { setVoucherInput(event.target.value); setVoucherQuote(null); }} placeholder="Để trống để bỏ mã" />
              <Button variant="outline" disabled={busy} onClick={previewVoucher}>Báo giá lại voucher</Button>
              {voucherQuote && <div className="rounded-xl bg-muted p-3 space-y-2 text-sm">
                <p>Mã mới: {voucherQuote.voucherCode || 'Không áp dụng'}</p>
                <p>Tạm tính {money(voucherQuote.subtotal)} − giảm {money(voucherQuote.discount)} = <strong>{money(voucherQuote.totalAmount)}</strong></p>
                <p>Thay đổi sẽ vô hiệu các attempt đang chờ; không gia hạn giữ chỗ.</p>
                <Button disabled={busy} onClick={applyVoucher}>Xác nhận tổng mới và cập nhật mã</Button>
              </div>}
              <Button variant="destructive" disabled={busy} onClick={cancel}>Hủy đơn chờ</Button>
            </div>
          </>}
          {['EXPIRED', 'CANCELLED', 'REJECTED'].includes(receipt.bookingStatus) && <p role="status">Đơn đã hết hạn/hủy hoặc bị từ chối, không thể thanh toán. <Link className="underline" to="/venues">Quay lại chọn sân và slot</Link></p>}
          <p className="text-sm text-muted-foreground border-t border-border pt-4">
            Thanh toán mô phỏng (mock), không thu tiền thật. FAILED hoặc đổi voucher không gia hạn giữ chỗ; đơn chưa thanh toán tự hết hạn theo deadline server.
          </p>
          {!receipt.mockEnabled && <p>Chế độ mô phỏng đã tắt; không thể tự xác nhận thanh toán.</p>}
          {canPay && (!receipt.payment || receipt.payment.status === 'FAILED') &&
            <Button disabled={busy} onClick={() => act(null)}>{receipt.payment ? 'Thử lại bằng lần thanh toán mới' : 'Tạo lần thanh toán mô phỏng'}</Button>}
          {canPay && receipt.payment?.status === 'PENDING' && receipt.payment.isMock && <div className="flex flex-wrap gap-3">
            <Button disabled={busy} onClick={() => act('SUCCESS')}>Mô phỏng SUCCESS</Button>
            <Button variant="outline" disabled={busy} onClick={() => act('FAILED')}>Mô phỏng FAILED</Button>
          </div>}
          <PaidCancellation key={bookingId} receipt={receipt} onChanged={reload} />
          <Button asChild variant="outline"><Link to="/my-bookings">Lịch sử đặt sân</Link></Button>
          <Button asChild variant="outline"><Link to="/venues">Về danh sách sân</Link></Button>
        </CardContent>
      </Card>}
    </div>
  );
}
