import { useEffect, useState } from 'react';
import { Card, CardContent } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { getCourtReviews, reviewError } from '@/services/reviewService';
import { RatingSummary } from './venue-rating';

export function CourtReviews({ courtId }) {
  const [page, setPage] = useState(null);
  const [skip, setSkip] = useState(0);
  const [error, setError] = useState("");
  useEffect(() => {
    setSkip(0);
    setPage(null);
  }, [courtId]);
  useEffect(() => {
    let active = true;
    setError("");
    if (courtId)
      getCourtReviews(courtId, skip, 5)
        .then((data) => {
          if (active) setPage(data);
        })
        .catch((failure) => {
          if (active) setError(reviewError(failure));
        });
    return () => {
      active = false;
    };
  }, [courtId, skip]);
  if (!courtId) return null;
  return (
    <section id="court-reviews" aria-label="Đánh giá sân" className="space-y-3">
      {error && (
        <p role="alert" className="text-destructive">
          {error}
        </p>
      )}
      {!page && !error && <p role="status">Đang tải đánh giá…</p>}
      {page && (
        <>
          <div className="flex flex-wrap items-center gap-2 rounded-2xl bg-muted/70 px-4 py-3 text-sm font-semibold">
            {!page.total && <span>Chưa có điểm</span>}
            <RatingSummary averageRating={page.averageRating} reviewCount={page.total} />
          </div>
          {page.items.map((review) => (
            <Card key={review.id} className="rounded-2xl border-border">
              <CardContent className="p-4 space-y-2">
                <div className="flex items-center justify-between gap-3">
                  <p className="font-bold">{review.author}</p>
                  <span className="rounded-full bg-amber-50 px-2 py-1 text-xs font-bold text-amber-700">
                    {review.rating}/5
                  </span>
                </div>
                <p className="text-xs text-muted-foreground">
                  {review.createdAt.slice(0, 10)}
                  {review.updatedAtUtc && " · Đã chỉnh sửa"}
                </p>
                <p className="text-sm whitespace-pre-wrap break-words">
                  {review.comment || "Không có nhận xét"}
                </p>
              </CardContent>
            </Card>
          ))}
          <div className="flex gap-2">
            <Button variant="outline" disabled={!skip} onClick={() => setSkip(skip - 5)}>
              Trước
            </Button>
            <Button variant="outline" disabled={skip + 5 >= page.total} onClick={() => setSkip(skip + 5)}>
              Sau
            </Button>
          </div>
        </>
      )}
    </section>
  );
}
