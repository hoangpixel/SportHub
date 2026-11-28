import { useEffect, useState } from 'react';
import { Card, CardContent } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { getCourtReviews, reviewError } from '@/services/reviewService';

export function CourtReviews({ courtId }) {
  const [page, setPage] = useState(null);
  const [skip, setSkip] = useState(0);
  const [error, setError] = useState('');
  useEffect(() => { setSkip(0); setPage(null); }, [courtId]);
  useEffect(() => {
    let active = true; setError('');
    if (courtId) getCourtReviews(courtId, skip, 5).then(data => { if (active) setPage(data); }).catch(failure => { if (active) setError(reviewError(failure)); });
    return () => { active = false; };
  }, [courtId, skip]);
  if (!courtId) return null;
  return <section id="court-reviews" aria-label="Đánh giá sân" className="space-y-3 py-6">
    <h2 className="text-xl font-bold">Đánh giá sân từ khách đã chơi</h2>
    {error && <p role="alert" className="text-destructive">{error}</p>}
    {!page && !error && <p role="status">Đang tải đánh giá…</p>}
    {page && <><p className="font-mono">{page.total ? page.averageRating + '/5' : 'Chưa có điểm'} · {page.total} đánh giá công khai</p>
      {page.items.map(review => <Card key={review.id}><CardContent className="p-4 space-y-2"><p className="font-bold">{review.author} · {review.rating}/5</p><p className="text-xs text-muted-foreground">{review.createdAt.slice(0, 10)}{review.updatedAtUtc && ' · Đã chỉnh sửa'}</p><p className="text-sm whitespace-pre-wrap break-words">{review.comment || 'Không có nhận xét'}</p></CardContent></Card>)}
      <div className="flex gap-2"><Button variant="outline" disabled={!skip} onClick={() => setSkip(skip - 5)}>Trước</Button><Button variant="outline" disabled={skip + 5 >= page.total} onClick={() => setSkip(skip + 5)}>Sau</Button></div>
    </>}
  </section>;
}
