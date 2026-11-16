import { useEffect, useState } from 'react';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { PageHeader } from '@/components/shared';
import { getManagedReviews, setReviewVisibility, reviewError } from '@/services/reviewService';

export default function ReviewsPage() {
  const [page, setPage] = useState({ items: [], total: 0 });
  const [skip, setSkip] = useState(0);
  const [reasons, setReasons] = useState({});
  const [busy, setBusy] = useState(null);
  const [error, setError] = useState('');
  const load = () => getManagedReviews(skip).then(setPage);
  useEffect(() => { let active = true; setError(''); getManagedReviews(skip).then(data => { if (active) setPage(data); }).catch(failure => { if (active) setError(reviewError(failure)); }); return () => { active = false; }; }, [skip]);
  const moderate = async review => {
    if (busy != null) return;
    setBusy(review.id); setError('');
    try { await setReviewVisibility(review.id, !review.isHidden, reasons[review.id]); await load(); }
    catch (failure) { setError(reviewError(failure)); }
    finally { setBusy(null); }
  };
  return <>
    <PageHeader title="Kiểm duyệt đánh giá" description="Dữ liệu thật · quyền MODERATE_REVIEWS · ẩn/hiện không xóa đánh giá hoặc cho khách gửi lần hai" />
    {error && <p role="alert" className="text-destructive mb-4">{error}</p>}
    <p className="mb-4 text-sm">{page.total} đánh giá. Điểm công khai chỉ tính các đánh giá đang hiển thị; thống kê lấy lại từ server.</p>
    <div className="space-y-4">{page.items.map(review => <Card key={review.id}><CardContent className="p-5 space-y-3 text-sm">
      <div className="flex justify-between gap-3"><h2 className="font-bold">{review.venueName} · {review.courtName}</h2><span>{review.rating}/5 · {review.isHidden ? 'Đã ẩn' : 'Công khai'}</span></div>
      <p className="font-mono text-xs">Review #{review.id} · Booking #{review.bookingId}</p>
      <p className="whitespace-pre-wrap break-words">{review.comment || 'Không có nhận xét'}</p>
      {review.moderationReason && <p className="text-muted-foreground">Lý do gần nhất: {review.moderationReason}</p>}
      <label className="block">Lý do kiểm duyệt (1–500 ký tự)<Input maxLength={500} value={reasons[review.id] || ''} onChange={event => setReasons({ ...reasons, [review.id]: event.target.value })} /></label>
      <Button variant="outline" disabled={busy != null || !reasons[review.id]?.trim()} onClick={() => moderate(review)}>{review.isHidden ? 'Hiện lại đánh giá' : 'Ẩn đánh giá'}</Button>
    </CardContent></Card>)}</div>
    {!page.items.length && <p>Chưa có đánh giá trong trang dữ liệu này.</p>}
    <div className="flex gap-3 my-4"><Button variant="outline" disabled={!skip || busy != null} onClick={() => setSkip(skip - 20)}>Trước</Button><Button variant="outline" disabled={skip + 20 >= page.total || busy != null} onClick={() => setSkip(skip + 20)}>Sau</Button></div>
  </>;
}
