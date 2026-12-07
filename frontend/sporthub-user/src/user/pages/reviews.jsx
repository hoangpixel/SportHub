import { useEffect, useRef, useState } from 'react';
import { Link, useLocation } from 'react-router-dom';
import { Star, Send } from 'lucide-react';
import { Card, CardContent } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { Textarea } from '@/components/ui/textarea';
import {
  getMyBooking,
  getMyReviews,
  createBookingReview,
  updateBookingReview,
  reviewError,
} from '@/services/reviewService';

export default function UserReviewPage() {
  const location = useLocation();
  const rawId = new URLSearchParams(location.search).get("bookingId");
  const bookingId = Number(rawId);
  const validId = Number.isSafeInteger(bookingId) && bookingId > 0;
  const editRequested = new URLSearchParams(location.search).get("edit") === "1";
  const [booking, setBooking] = useState(null);
  const [reviews, setReviews] = useState([]);
  const [rating, setRating] = useState(5);
  const [comment, setComment] = useState("");
  const [error, setError] = useState("");
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [hasMore, setHasMore] = useState(false);
  const [editing, setEditing] = useState(false);
  const inFlight = useRef(false);

  useEffect(() => {
    let active = true;
    setBooking(null);
    setError("");
    setComment("");
    setRating(5);
    setEditing(false);
    setLoading(true);
    Promise.all([getMyReviews(), validId ? getMyBooking(bookingId) : Promise.resolve(null)])
      .then(([saved, detail]) => {
        if (active) {
          setReviews(saved);
          setHasMore(saved.length === 50);
          setBooking(detail);
          if (detail?.review) {
            setRating(detail.review.rating);
            setComment(detail.review.comment || "");
            setEditing(editRequested);
          }
        }
      })
      .catch((failure) => {
        if (active) setError(reviewError(failure));
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
    };
  }, [bookingId, validId, editRequested]);

  const submit = async (event) => {
    event.preventDefault();
    if (inFlight.current || (!booking?.canReview && !(booking?.review && editing))) return;
    if (!Number.isInteger(rating) || rating < 1 || rating > 5 || comment.length > 2000) {
      setError("Chọn 1–5 sao, nhận xét tối đa 2000 ký tự.");
      return;
    }
    inFlight.current = true;
    setBusy(true);
    setError("");
    try {
      if (booking.review && editing) await updateBookingReview(bookingId, rating, comment);
      else await createBookingReview(bookingId, rating, comment);
      const [saved, detail] = await Promise.all([getMyReviews(), getMyBooking(bookingId)]);
      setReviews(saved);
      setHasMore(saved.length === 50);
      setBooking(detail);
      setEditing(false);
    } catch (failure) {
      setError(reviewError(failure));
      try {
        const detail = await getMyBooking(bookingId);
        setBooking(detail);
        if (detail.review) {
          const saved = await getMyReviews();
          setReviews(saved);
          setHasMore(saved.length === 50);
        }
      } catch {}
    } finally {
      inFlight.current = false;
      setBusy(false);
    }
  };
  const more = async () => {
    setBusy(true);
    setError("");
    try {
      const data = await getMyReviews(reviews.length);
      setReviews((previous) => [...previous, ...data]);
      setHasMore(data.length === 50);
    } catch (failure) {
      setError(reviewError(failure));
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="py-8">
      <div className="mx-auto max-w-6xl px-4 sm:px-6 lg:px-8 space-y-6">
        <div>
          <span className="text-[11px] font-bold text-muted-foreground uppercase tracking-widest">
            15. ĐÁNH GIÁ SÂN
          </span>
          <h1 className="text-2xl font-black">Trải nghiệm của bạn có ý nghĩa</h1>
          <p className="text-xs text-muted-foreground mt-1">
            Chỉ đánh giá đơn của bạn sau khi nhân viên hoàn tất buổi chơi và mọi slot đã kết thúc.
          </p>
        </div>
        {loading && <p role="status">Đang tải đánh giá…</p>}
        {error && (
          <p role="alert" className="text-destructive">
            {error}
          </p>
        )}
        {rawId != null && !validId && <p role="alert">Mã booking không hợp lệ.</p>}
        <div className="grid grid-cols-1 lg:grid-cols-12 gap-8">
          <div className="lg:col-span-6 space-y-4">
            <Card className="rounded-2xl border-border shadow-sm">
              <CardContent className="p-6 space-y-4">
                <h2 className="font-bold">{editing ? "Sửa đánh giá" : "Đánh giá đơn đặt sân"}</h2>
                {booking ? (
                  <>
                    <div className="p-3 rounded-xl bg-muted text-sm space-y-1">
                      <p className="font-mono">
                        #{booking.id} · {booking.bookingCode}
                      </p>
                      <p>
                        {booking.slots[0]?.courtName} · {booking.status}
                      </p>
                      <p>{booking.bookingDate?.slice(0, 10)}</p>
                    </div>
                    {booking.review?.isHidden && (
                      <p role="status" className="text-sm text-muted-foreground">
                        Đánh giá đang bị ẩn. Chỉnh sửa không tự công khai lại bài.
                      </p>
                    )}
                    {booking.review && !editing ? (
                      <div role="status" className="space-y-2">
                        <p className="font-bold">Đánh giá đã lưu: {booking.review.rating}/5 sao</p>
                        <p className="text-sm whitespace-pre-wrap">
                          {booking.review.comment || "Không có nhận xét"}
                        </p>
                        {booking.review.updatedAtUtc && (
                          <p className="text-xs text-muted-foreground">
                            Đã chỉnh sửa · {new Date(booking.review.updatedAtUtc).toLocaleString("vi-VN")}
                          </p>
                        )}
                        <Button
                          variant="outline"
                          disabled={busy}
                          onClick={() => {
                            setRating(booking.review.rating);
                            setComment(booking.review.comment || "");
                            setEditing(true);
                          }}
                        >
                          Sửa đánh giá
                        </Button>
                      </div>
                    ) : booking.canReview || (booking.review && editing) ? (
                      <form onSubmit={submit} className="space-y-4">
                        <div className="flex gap-2" aria-label="Chọn số sao">
                          {[1, 2, 3, 4, 5].map((value) => (
                            <button
                              type="button"
                              key={value}
                              aria-label={value + " sao"}
                              aria-pressed={rating === value}
                              disabled={busy}
                              onClick={() => setRating(value)}
                              className="cursor-pointer p-1"
                            >
                              <Star
                                className={
                                  "size-7 " +
                                  (value <= rating
                                    ? "fill-amber-400 text-amber-400"
                                    : "text-muted-foreground")
                                }
                              />
                            </button>
                          ))}
                        </div>
                        <label className="block text-sm space-y-2">
                          <span>Nhận xét (không bắt buộc, tối đa 2000 ký tự)</span>
                          <Textarea
                            value={comment}
                            maxLength={2000}
                            disabled={busy}
                            onChange={(event) => setComment(event.target.value)}
                            placeholder="Chia sẻ trải nghiệm buổi chơi"
                          />
                        </label>
                        <Button type="submit" disabled={busy} className="w-full font-bold">
                          <Send className="size-4 mr-2" />
                          {busy ? "Đang lưu…" : editing ? "Lưu chỉnh sửa" : "Gửi đánh giá"}
                        </Button>
                        {editing && (
                          <Button
                            type="button"
                            variant="outline"
                            disabled={busy}
                            onClick={() => setEditing(false)}
                          >
                            Hủy chỉnh sửa
                          </Button>
                        )}
                      </form>
                    ) : (
                      <p role="status" className="text-sm text-muted-foreground">
                        {booking.reviewBlockReason}
                      </p>
                    )}
                  </>
                ) : (
                  !loading && (
                    <p className="text-sm text-muted-foreground">
                      Chọn đơn đã hoàn tất trong lịch đặt để viết đánh giá.
                    </p>
                  )
                )}
                <Button asChild variant="outline">
                  <Link to="/my-bookings">Xem lịch đặt của tôi</Link>
                </Button>
              </CardContent>
            </Card>
          </div>
          <div className="lg:col-span-6 space-y-4">
            <h2 className="font-bold">Đánh giá của tôi</h2>
            {!loading && !reviews.length && (
              <p className="text-sm text-muted-foreground">Bạn chưa có đánh giá nào.</p>
            )}
            {reviews.map((review) => (
              <Card key={review.id} className="rounded-2xl border-border shadow-sm">
                <CardContent className="p-5 space-y-2">
                  <p className="font-bold">
                    {review.courtName} · {review.rating}/5 sao
                  </p>
                  <Link
                    className="text-xs font-mono hover:underline"
                    to={"/review-court?bookingId=" + review.bookingId}
                  >
                    Đơn #{review.bookingId} · {review.bookingCode}
                  </Link>
                  <p className="text-xs text-muted-foreground">
                    {new Date(review.createdAt).toLocaleString("vi-VN")}
                  </p>
                  {review.updatedAtUtc && <p className="text-xs text-muted-foreground">Đã chỉnh sửa</p>}
                  <p className="text-sm whitespace-pre-wrap">{review.comment || "Không có nhận xét"}</p>
                </CardContent>
              </Card>
            ))}
            {hasMore && (
              <Button variant="outline" disabled={busy} onClick={more}>
                Tải thêm đánh giá
              </Button>
            )}
          </div>
        </div>
      </div>
    </div>
  );
}
