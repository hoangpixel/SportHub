export function VenueRating({ averageRating, publicReviewCount }) {
  return <p className="flex flex-wrap items-center gap-1.5 text-sm text-foreground" aria-label="Đánh giá công khai của cơ sở">
    {publicReviewCount > 0 && Number.isFinite(averageRating) ? <>
      <span aria-hidden="true" className="text-base leading-none text-warning">★</span>
      <strong className="font-mono">{averageRating.toLocaleString('vi-VN', { maximumFractionDigits: 2 })}</strong>
      <span>· {publicReviewCount} đánh giá</span>
    </> : 'Chưa có đánh giá'}
  </p>;
}
