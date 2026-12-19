import { Star } from 'lucide-react';

export function RatingSummary({ averageRating, reviewCount }) {
  const hasScore = Number.isFinite(averageRating) && reviewCount > 0;
  const score = hasScore ? averageRating : 0;

  return (
    <span className="inline-flex flex-wrap items-center gap-1.5 tabular-nums text-muted-foreground">
      {hasScore && (
        <span>
          {score.toLocaleString("vi-VN", { maximumFractionDigits: 2 })}
          <span className="sr-only"> trên 5 sao</span>
        </span>
      )}
      <span className="inline-flex shrink-0 gap-0.5" aria-hidden="true">
        {[0, 1, 2, 3, 4].map((star) => {
          const fill = Math.max(0, Math.min(1, score - star));
          return (
            <span key={star} className="relative size-[1em]">
              <Star className="size-full text-muted-foreground" />
              {fill > 0 && (
                <Star
                  className="absolute inset-0 size-full fill-warning text-warning"
                  style={{ clipPath: `inset(0 ${(1 - fill) * 100}% 0 0)` }}
                />
              )}
            </span>
          );
        })}
      </span>
      <span>
        ({reviewCount.toLocaleString("vi-VN")})<span className="sr-only"> đánh giá công khai</span>
      </span>
    </span>
  );
}

export function VenueRating({ averageRating, publicReviewCount, className = "text-sm" }) {
  return (
    <p className={className} aria-label="Đánh giá công khai của cơ sở">
      {publicReviewCount > 0 && Number.isFinite(averageRating) ? (
        <RatingSummary averageRating={averageRating} reviewCount={publicReviewCount} />
      ) : (
        <span className="text-muted-foreground">Chưa có đánh giá</span>
      )}
    </p>
  );
}
