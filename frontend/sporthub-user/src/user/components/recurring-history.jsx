import { useEffect, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { recurringApi } from '@/services/recurringBookingService';
import { GroupSessions } from '@/components/shared/recurring-group-sessions';

const labels = { REQUESTED: 'Đã gửi nhu cầu', OFFERED: 'Có đề nghị mới', ACCEPTED: 'Đã đồng ý', REJECTED: 'Đã từ chối', EXPIRED: 'Đã hết hạn' };
const money = value => Number(value ?? 0).toLocaleString('vi-VN') + '₫';
const dateTime = value => value ? new Date(value).toLocaleString('vi-VN') : '—';

function Status({ value }) {
  return <span className="rounded-full bg-muted px-3 py-1 text-xs font-semibold">{labels[value] || value}</span>;
}

export function RecurringHistory() {
  const [params] = useSearchParams();
  const requestId = params.get('recurringRequest');
  const [page, setPage] = useState(null);
  const [skip, setSkip] = useState(0);
  const [revision, setRevision] = useState(0);
  const [request, setRequest] = useState(null);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const [rejectReason, setRejectReason] = useState('');

  useEffect(() => {
    let active = true;
    setError('');
    setRequest(null);
    setRejectReason('');
    if (requestId) recurringApi.request(requestId).then(value => { if (active) setRequest(value); })
      .catch(failure => { if (active) setError(failure.response?.data?.message || 'Không tải được yêu cầu đặt sân cố định.'); });
    else {
      setPage(null);
      recurringApi.mine(skip).then(value => { if (active) setPage(value); })
        .catch(failure => { if (active) setError(failure.response?.data?.message || 'Không tải được lịch đặt cố định.'); });
    }
    return () => { active = false; };
  }, [requestId, skip, revision]);

  async function accept() {
    if (!request?.offeredQuote || busy) return;
    setBusy(true); setError('');
    try { setRequest(await recurringApi.accept(request.id, request.offerVersion)); }
    catch (failure) { setError(failure.response?.data?.message || 'Không thể đồng ý đề nghị.'); }
    finally { setBusy(false); }
  }

  async function reject() {
    if (!request || busy) return;
    setBusy(true); setError('');
    try { setRequest(await recurringApi.reject(request.id, request.offerVersion, rejectReason || null)); }
    catch (failure) { setError(failure.response?.data?.message || 'Không thể từ chối đề nghị.'); }
    finally { setBusy(false); }
  }

  if (error && !request) return <Card><CardContent className="space-y-3 p-5">
    <p role="alert" className="text-sm text-destructive">{error}</p>
    <Button variant="outline" onClick={() => setRevision(value => value + 1)}>Thử lại</Button>
  </CardContent></Card>;
  if (requestId) {
    if (!request) return <Card><CardContent className="p-5"><p role="status">Đang tải yêu cầu đặt sân cố định…</p></CardContent></Card>;
    return <Card><CardContent className="space-y-4 p-5">
      <div className="flex flex-wrap items-center justify-between gap-3"><h2 className="font-bold">Yêu cầu đặt sân cố định #{request.id}</h2><Status value={request.status} /></div>
      {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
      <p className="text-sm">{request.courtName} · {request.requestedSelection.months} tháng · hết hạn {dateTime(request.expiresAt)}</p>
      <p className="text-sm">Tổng báo giá ban đầu <strong>{money(request.requestedQuote.totalAmount)}</strong></p>
      {request.offeredQuote && <div className="rounded-lg border bg-muted/30 p-3 text-sm">Đề nghị của Owner <strong>{money(request.offeredQuote.totalAmount)}</strong> · giảm {request.offeredQuote.discountPercent}%</div>}
      {request.status === 'OFFERED' && <div className="space-y-2"><Input placeholder="Lý do từ chối nếu cần" value={rejectReason} onChange={event => setRejectReason(event.target.value)} /><div className="flex flex-wrap gap-2"><Button disabled={busy} onClick={accept}>Đồng ý đề nghị</Button><Button disabled={busy} variant="outline" onClick={reject}>Từ chối</Button></div></div>}
      {request.bookingGroupId && <GroupSessions key={request.bookingGroupId} groupId={request.bookingGroupId} customer />}
      <Link className="text-sm font-semibold text-primary" to="/my-bookings?tab=recurring">Quay lại lịch đặt sân cố định</Link>
    </CardContent></Card>;
  }

  if (!page) return <Card><CardContent className="p-5"><p role="status">Đang tải lịch đặt cố định…</p></CardContent></Card>;
  return <Card><CardContent className="space-y-4 p-5">
    <div className="flex items-center justify-between gap-3"><h2 className="font-bold">Lịch đặt sân cố định</h2><span className="text-xs text-muted-foreground">{page.total} yêu cầu</span></div>
    {!page.items.length && <p className="text-sm text-muted-foreground">Chưa có yêu cầu đặt sân cố định.</p>}
    <div className="space-y-3">{page.items.map(item => <div key={item.id} className="rounded-xl border p-4">
      <div className="flex flex-wrap items-center justify-between gap-3"><div><p className="font-semibold">{item.courtName}</p><p className="text-xs text-muted-foreground">{item.venueName} · gửi {dateTime(item.createdAt)}</p></div><Status value={item.status} /></div>
      <p className="mt-2 text-sm">Đề nghị hết hạn {dateTime(item.expiresAt)} · Tổng {money(item.offeredTotalAmount ?? item.requestedTotalAmount)}</p>
      <Link className="mt-3 inline-flex text-sm font-semibold text-primary" to={`/my-bookings?recurringRequest=${item.id}`}>Xem chi tiết</Link>
    </div>)}</div>
    <div className="flex flex-wrap gap-2">
      <Button variant="outline" onClick={() => setRevision(value => value + 1)}>Làm mới</Button>
      {(skip > 0 || page.total > page.take) && <>
        <Button variant="outline" disabled={skip === 0} onClick={() => setSkip(Math.max(0, skip - page.take))}>Trang trước</Button>
        <Button variant="outline" disabled={skip + page.take >= page.total} onClick={() => setSkip(skip + page.take)}>Trang sau</Button>
      </>}
    </div>
  </CardContent></Card>;
}
