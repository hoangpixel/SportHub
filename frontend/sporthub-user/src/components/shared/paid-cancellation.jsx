import { useRef, useState } from 'react';
import { Button } from '@/components/ui/button';
import { quotePaidCancellation, confirmPaidCancellation } from '@/services/cancellationService';

const money = value => Number(value).toLocaleString('vi-VN') + 'đ';

export function PaidCancellation({ receipt, onChanged }) {
  const [quote, setQuote] = useState(null);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const inFlight = useRef(false);
  const act = async confirm => {
    if (inFlight.current) return;
    inFlight.current = true; setBusy(true); setError('');
    try {
      if (!confirm) setQuote(await quotePaidCancellation(receipt.bookingId));
      else {
        const storageKey = 'sporthub.mockRefund.' + receipt.bookingId;
        let requestId;
        try { requestId = sessionStorage.getItem(storageKey); } catch {}
        requestId ||= crypto.randomUUID();
        try { sessionStorage.setItem(storageKey, requestId); } catch {}
        await confirmPaidCancellation(receipt.bookingId, requestId, quote);
        setQuote(null);
        await onChanged();
      }
    } catch (failure) {
      setError(failure.response?.data?.message || 'Chưa nhận được kết quả. Thử lại hoặc tải lại để đối chiếu đơn; không tạo yêu cầu hoàn khác.');
      if (confirm && failure.response?.status === 409) {
        setQuote(null);
        try { setQuote(await quotePaidCancellation(receipt.bookingId)); } catch {}
        await onChanged();
      }
    } finally { inFlight.current = false; setBusy(false); }
  };
  if (receipt.refund) return <section aria-label="Hoàn tiền mô phỏng" className="border-t pt-4 space-y-2 text-sm">
    <h2 className="font-bold">Đã hủy · hoàn tiền mô phỏng</h2>
    <p>Hoàn {money(receipt.refund.amount)} ({receipt.refund.percentage}%) / thực trả {money(receipt.refund.paidAmount)}</p>
    <p className="font-mono break-all">{receipt.refund.reference}</p>
    <p>Giao dịch SUCCESS gốc được giữ nguyên. Lượt voucher đã dùng không được trả lại. Không chuyển tiền thật.</p>
  </section>;
  if (receipt.bookingStatus !== 'CONFIRMED') return null;
  return <section aria-label="Hủy và hoàn tiền mô phỏng" className="border-t pt-4 space-y-3 text-sm">
    <h2 className="font-bold">Hủy đơn đã thanh toán · mô phỏng</h2>
    <p>Chỉ trước giờ chơi và chưa check-in. Server tính lại tiền hoàn khi xác nhận; lượt voucher không được trả lại.</p>
    {error && <p role="alert" className="text-destructive">{error}</p>}
    <Button variant="outline" disabled={busy} onClick={() => act(false)}>Xem trước tiền hoàn</Button>
    {quote && <div className="rounded-xl bg-muted p-4 space-y-2">
      <p>Thực trả {money(quote.paidAmount)} · hoàn <strong>{money(quote.refundAmount)} ({quote.percentage}%)</strong> · giữ lại {money(quote.retainedAmount)}</p>
      <p>{quote.reason}</p><p className="font-mono text-xs">{quote.policyVersion} · Báo giá: {new Date(quote.quotedAtUtc).toLocaleString('vi-VN')}</p>
      <Button variant="destructive" disabled={busy || !quote.mockEnabled} onClick={() => act(true)}>Xác nhận hủy và hoàn mô phỏng {money(quote.refundAmount)}</Button>
      {!quote.mockEnabled && <p>Chế độ mock đã tắt hoặc giao dịch gốc không phải mock; không thể tự hoàn tiền.</p>}
    </div>}
  </section>;
}
