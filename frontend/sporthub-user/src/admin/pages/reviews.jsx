import { useEffect, useRef, useState } from 'react';
import { Eye, EyeOff, RefreshCw, Search } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { Label } from '@/components/ui/label';
import { Input } from '@/components/ui/input';
import { Textarea } from '@/components/ui/textarea';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { PageHeader, Stars, StatusBadge } from '@/components/shared';
import {
  getCourtReviews,
  getManagedReviews,
  getManagedReviewFilters,
  setReviewVisibility,
  reviewError,
} from '@/services/reviewService';

const PAGE_SIZE = 20;
const reviewDate = new Intl.DateTimeFormat("vi-VN", {
  dateStyle: "short",
  timeStyle: "short",
  timeZone: "Asia/Ho_Chi_Minh",
});
const formatDate = (value) =>
  value && !Number.isNaN(new Date(value).getTime())
    ? reviewDate.format(new Date(value))
    : "Chưa có thời gian";
const authorName = (review) => review.author?.trim() || "Người chơi SportHub";
const initials = (name) =>
  name
    .split(/\s+/)
    .slice(-2)
    .map((word) => Array.from(word)[0])
    .join("")
    .toLocaleUpperCase("vi-VN");

function CourtPublicSummary({ courtId, revision }) {
  const [summary, setSummary] = useState({ loading: true, data: null, error: "" });
  useEffect(() => {
    let active = true;
    setSummary({ loading: true, data: null, error: "" });
    // The public endpoint computes total/average before paging. One item is sufficient.
    getCourtReviews(Number(courtId), 0, 1)
      .then((data) => {
        if (active) setSummary({ loading: false, data, error: "" });
      })
      .catch((failure) => {
        if (active) setSummary({ loading: false, data: null, error: reviewError(failure) });
      });
    return () => {
      active = false;
    };
  }, [courtId, revision]);

  return (
    <div
      aria-label="Thống kê đánh giá công khai của sân"
      className="min-w-0 text-sm text-foreground sm:ml-auto"
      aria-live="polite"
      aria-busy={summary.loading}
    >
      {summary.loading ? (
        <p className="text-sm text-muted-foreground">Đang tải điểm đánh giá…</p>
      ) : summary.error ? (
        <p role="alert" className="text-sm text-destructive">
          Chưa tải được thống kê công khai. {summary.error}
        </p>
      ) : summary.data.total > 0 ? (
        <div className="flex flex-wrap items-center gap-1.5">
          <span aria-hidden="true" className="text-base leading-none text-warning">
            ★
          </span>
          <strong className="font-mono font-bold">
            {Number(summary.data.averageRating).toLocaleString("vi-VN", { maximumFractionDigits: 2 })}/5
          </strong>
          <span className="text-foreground">· {summary.data.total} đánh giá công khai</span>
        </div>
      ) : (
        <p className="text-sm text-foreground">Chưa có điểm đánh giá</p>
      )}
    </div>
  );
}

export default function ReviewsPage() {
  const [page, setPage] = useState({ items: [], total: 0 });
  const [skip, setSkip] = useState(0);
  const [venueId, setVenueId] = useState("all");
  const [courtId, setCourtId] = useState("all");
  const [rating, setRating] = useState("all");
  const [visibility, setVisibility] = useState("all");
  const [searchDraft, setSearchDraft] = useState("");
  const [search, setSearch] = useState("");
  const [revision, setRevision] = useState(0);
  const [publicRevision, setPublicRevision] = useState(0);
  const [options, setOptions] = useState({ venues: [], courts: [] });
  const [optionsLoading, setOptionsLoading] = useState(true);
  const [optionsError, setOptionsError] = useState("");
  const [loading, setLoading] = useState(true);
  const [selected, setSelected] = useState(null);
  const [reason, setReason] = useState("");
  const [expanded, setExpanded] = useState({});
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [dialogError, setDialogError] = useState("");
  const [notice, setNotice] = useState("");
  const inFlight = useRef(false);
  const opener = useRef(null);
  const filters = {
    ...(venueId !== "all" ? { venueId: Number(venueId) } : {}),
    ...(courtId !== "all" ? { courtId: Number(courtId) } : {}),
    ...(rating !== "all" ? { rating: Number(rating) } : {}),
    ...(visibility !== "all" ? { isHidden: visibility === "hidden" } : {}),
    ...(search ? { search } : {}),
  };
  const hasFilters =
    venueId !== "all" ||
    courtId !== "all" ||
    rating !== "all" ||
    visibility !== "all" ||
    !!search ||
    !!searchDraft;
  const availableCourts = options.courts.filter(
    (court) => venueId === "all" || String(court.venueId) === venueId
  );

  useEffect(() => {
    let active = true;
    getManagedReviewFilters()
      .then((data) => {
        if (active) setOptions(data);
      })
      .catch((failure) => {
        if (active) setOptionsError("Chưa tải được bộ lọc cơ sở và sân. " + reviewError(failure));
      })
      .finally(() => {
        if (active) setOptionsLoading(false);
      });
    return () => {
      active = false;
    };
  }, []);

  useEffect(() => {
    let active = true;
    setLoading(true);
    setError("");
    setExpanded({});
    getManagedReviews(skip, PAGE_SIZE, filters)
      .then((data) => {
        if (active) setPage(data);
      })
      .catch((failure) => {
        if (active) {
          setPage({ items: [], total: 0 });
          setError(reviewError(failure));
        }
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
    };
  }, [skip, venueId, courtId, rating, visibility, search, revision]);

  const changeFilter = (field, value) => {
    if (inFlight.current) return;
    if (field === "venue") {
      setVenueId(value);
      setCourtId("all");
    }
    if (field === "court") setCourtId(value);
    if (field === "rating") setRating(value);
    if (field === "visibility") setVisibility(value);
    setSkip(0);
    setNotice("");
  };

  const submitSearch = (event) => {
    event.preventDefault();
    if (inFlight.current) return;
    setSearch(searchDraft.trim());
    setSkip(0);
    setNotice("");
  };
  const clearFilters = () => {
    if (inFlight.current) return;
    setVenueId("all");
    setCourtId("all");
    setRating("all");
    setVisibility("all");
    setSearch("");
    setSearchDraft("");
    setSkip(0);
    setNotice("");
  };
  const refresh = () => {
    if (inFlight.current) return;
    setRevision((current) => current + 1);
    setPublicRevision((current) => current + 1);
    setNotice("");
  };

  const openModeration = (review, event) => {
    opener.current = event.currentTarget;
    setSelected(review);
    setReason("");
    setDialogError("");
    setNotice("");
  };
  const closeModeration = () => {
    if (inFlight.current) return;
    setSelected(null);
    setReason("");
    setDialogError("");
  };
  const moderate = async (event) => {
    event.preventDefault();
    const nextReason = reason.trim();
    if (inFlight.current || !selected || !nextReason || nextReason.length > 500) return;
    inFlight.current = true;
    setBusy(true);
    setDialogError("");
    setError("");
    try {
      await setReviewVisibility(selected.id, !selected.isHidden, nextReason);
      setPublicRevision((current) => current + 1);
      setNotice(selected.isHidden ? "Đã hiển thị lại đánh giá." : "Đã ẩn đánh giá khỏi trang công khai.");
      setSelected(null);
      setReason("");
      try {
        const nextPage = await getManagedReviews(skip, PAGE_SIZE, filters);
        setPage(nextPage);
        if (skip > 0 && skip >= nextPage.total)
          setSkip(Math.max(0, Math.floor((nextPage.total - 1) / PAGE_SIZE) * PAGE_SIZE));
      } catch (failure) {
        setPage({ items: [], total: 0 });
        setError("Đã lưu thay đổi nhưng chưa tải lại được danh sách. " + reviewError(failure));
      }
    } catch (failure) {
      setDialogError(reviewError(failure));
    } finally {
      inFlight.current = false;
      setBusy(false);
    }
  };

  return (
    <>
      <PageHeader
        title="Kiểm duyệt đánh giá"
        description="Tra cứu phản hồi theo người đánh giá, sân và trạng thái hiển thị công khai."
      />
      {error && (
        <p role="alert" className="mb-4 text-sm text-destructive">
          {error}
        </p>
      )}
      {notice && (
        <p role="status" className="mb-4 text-sm text-success">
          {notice}
        </p>
      )}
      <Card className="min-w-0">
        <CardHeader className="border-b">
          <div className="flex flex-wrap items-center justify-between gap-3">
            <CardTitle className="flex flex-wrap items-center gap-2 text-base">
              Danh sách đánh giá
              <span
                className="rounded-md bg-muted px-2 py-0.5 font-mono text-xs font-medium text-muted-foreground"
                aria-live="polite"
              >
                {page.total} kết quả
              </span>
            </CardTitle>
            {courtId !== "all" && (
              <CourtPublicSummary key={courtId} courtId={courtId} revision={publicRevision} />
            )}
            <Button variant="outline" size="sm" disabled={busy || loading} onClick={refresh}>
              <RefreshCw className="size-3.5" />
              Làm mới
            </Button>
          </div>
        </CardHeader>
        <CardContent className="min-w-0 p-0">
          <div className="space-y-3 border-b px-4 py-3" aria-label="Bộ lọc đánh giá">
            <div className="flex flex-wrap items-center gap-2">
              <form
                onSubmit={submitSearch}
                className="flex w-full items-center gap-2 sm:max-w-lg"
                role="search"
                aria-label="Tìm đánh giá"
              >
                <div className="relative min-w-0 flex-1">
                  <Label htmlFor="review-search" className="sr-only">
                    Tìm theo người đánh giá, nội dung hoặc mã đặt sân
                  </Label>
                  <Search
                    className="pointer-events-none absolute left-2.5 top-1/2 size-3.5 -translate-y-1/2 text-muted-foreground"
                    aria-hidden="true"
                  />
                  <Input
                    id="review-search"
                    type="search"
                    maxLength={200}
                    value={searchDraft}
                    onChange={(event) => setSearchDraft(event.target.value)}
                    disabled={busy}
                    placeholder="Tên người, nội dung hoặc mã đặt sân…"
                    className="bg-card pl-8"
                  />
                </div>
                <Button type="submit" variant="outline" size="sm" disabled={busy}>
                  Tìm kiếm
                </Button>
              </form>
              {hasFilters && (
                <Button variant="ghost" size="sm" disabled={busy} onClick={clearFilters}>
                  Xóa bộ lọc
                </Button>
              )}
            </div>
            <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
              <div className="min-w-0 space-y-2">
                <Label htmlFor="review-venue-filter">Cơ sở</Label>
                <Select
                  value={venueId}
                  onValueChange={(value) => changeFilter("venue", value)}
                  disabled={busy || optionsLoading || !!optionsError}
                >
                  <SelectTrigger id="review-venue-filter" className="bg-card">
                    <SelectValue>
                      {venueId === "all"
                        ? "Tất cả cơ sở"
                        : options.venues.find((venue) => String(venue.id) === venueId)?.name}
                    </SelectValue>
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="all">Tất cả cơ sở</SelectItem>
                    {options.venues.map((venue) => (
                      <SelectItem key={venue.id} value={String(venue.id)}>
                        {venue.name}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </div>
              <div className="min-w-0 space-y-2">
                <Label htmlFor="review-court-filter">Sân</Label>
                <Select
                  value={courtId}
                  onValueChange={(value) => changeFilter("court", value)}
                  disabled={busy || optionsLoading || !!optionsError}
                >
                  <SelectTrigger id="review-court-filter" className="bg-card">
                    <SelectValue>
                      {courtId === "all"
                        ? "Tất cả sân"
                        : availableCourts.find((court) => String(court.id) === courtId)?.name}
                    </SelectValue>
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="all">Tất cả sân</SelectItem>
                    {availableCourts.map((court) => (
                      <SelectItem key={court.id} value={String(court.id)}>
                        {court.name}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </div>
              <div className="min-w-0 space-y-2">
                <Label htmlFor="review-rating-filter">Số sao</Label>
                <Select
                  value={rating}
                  onValueChange={(value) => changeFilter("rating", value)}
                  disabled={busy}
                >
                  <SelectTrigger id="review-rating-filter" className="bg-card">
                    <SelectValue>{rating === "all" ? "Tất cả số sao" : rating + " sao"}</SelectValue>
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="all">Tất cả số sao</SelectItem>
                    {[1, 2, 3, 4, 5].map((stars) => (
                      <SelectItem key={stars} value={String(stars)}>
                        {stars} sao
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </div>
              <div className="min-w-0 space-y-2">
                <Label htmlFor="review-visibility-filter">Trạng thái</Label>
                <Select
                  value={visibility}
                  onValueChange={(value) => changeFilter("visibility", value)}
                  disabled={busy}
                >
                  <SelectTrigger id="review-visibility-filter" className="bg-card">
                    <SelectValue>
                      {visibility === "all"
                        ? "Tất cả trạng thái"
                        : visibility === "hidden"
                          ? "Đã ẩn"
                          : "Công khai"}
                    </SelectValue>
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="all">Tất cả trạng thái</SelectItem>
                    <SelectItem value="public">Công khai</SelectItem>
                    <SelectItem value="hidden">Đã ẩn</SelectItem>
                  </SelectContent>
                </Select>
              </div>
            </div>
            {optionsError && (
              <p role="alert" className="text-sm text-destructive">
                {optionsError}
              </p>
            )}
          </div>
          <Table
            className="min-w-[1000px] table-fixed"
            aria-label="Danh sách đánh giá"
            aria-busy={loading || busy}
          >
            <TableHeader>
              <TableRow>
                <TableHead className="w-[22%] pl-4">Người đánh giá</TableHead>
                <TableHead className="w-[21%]">Cơ sở / Sân</TableHead>
                <TableHead className="w-[30%]">Đánh giá</TableHead>
                <TableHead className="w-[12%]">Trạng thái</TableHead>
                <TableHead className="w-[15%] pr-4 text-right">Thao tác</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {loading ? (
                <TableRow>
                  <TableCell colSpan={5} className="py-12 text-center text-muted-foreground" role="status">
                    Đang tải đánh giá…
                  </TableCell>
                </TableRow>
              ) : (
                page.items.map((review) => {
                  const isExpanded = !!expanded[review.id];
                  const isLong =
                    review.comment && (review.comment.length > 180 || review.comment.split("\n").length > 3);
                  return (
                    <TableRow key={review.id}>
                      <TableCell className="whitespace-normal py-3 pl-4 align-top">
                        <div className="flex min-w-0 items-start gap-2.5">
                          <span
                            aria-hidden="true"
                            className="flex size-8 shrink-0 items-center justify-center rounded-full bg-muted text-[11px] font-semibold text-muted-foreground"
                          >
                            {initials(authorName(review))}
                          </span>
                          <div className="min-w-0 space-y-1">
                            <p className="break-words font-medium">{authorName(review)}</p>
                            <p className="text-xs text-muted-foreground">
                              <time dateTime={review.createdAt}>{formatDate(review.createdAt)}</time>
                            </p>
                          </div>
                        </div>
                      </TableCell>
                      <TableCell className="whitespace-normal py-3 align-top">
                        <p className="font-medium break-words">{review.venueName}</p>
                        <p className="mt-1 text-xs text-muted-foreground break-words">{review.courtName}</p>
                      </TableCell>
                      <TableCell className="whitespace-normal py-3 align-top">
                        <div className="mb-2 flex items-center gap-2">
                          <Stars value={review.rating} />
                          <span className="font-mono text-xs font-semibold">{review.rating}/5</span>
                        </div>
                        <p
                          id={"review-comment-" + review.id}
                          className={
                            "whitespace-pre-wrap break-words [overflow-wrap:anywhere] leading-relaxed" +
                            (isLong && !isExpanded ? " line-clamp-3" : "")
                          }
                        >
                          {review.comment || "Không có nhận xét"}
                        </p>
                        {review.updatedAtUtc && (
                          <p className="mt-1 text-xs text-muted-foreground">
                            {"Đã chỉnh sửa · "}
                            <time dateTime={review.updatedAtUtc}>{formatDate(review.updatedAtUtc)}</time>
                          </p>
                        )}
                        {isLong && (
                          <Button
                            variant="link"
                            size="sm"
                            className="mt-1 h-auto px-0 py-0 text-xs"
                            aria-expanded={isExpanded}
                            aria-controls={"review-comment-" + review.id}
                            onClick={() =>
                              setExpanded((current) => ({ ...current, [review.id]: !current[review.id] }))
                            }
                          >
                            {isExpanded ? "Thu gọn" : "Xem thêm"}
                          </Button>
                        )}
                      </TableCell>
                      <TableCell className="whitespace-normal py-3 align-top">
                        <StatusBadge tone={review.isHidden ? "neutral" : "success"}>
                          {review.isHidden ? "Đã ẩn" : "Công khai"}
                        </StatusBadge>
                        {review.isHidden && review.moderationReason && (
                          <p
                            className="mt-2 line-clamp-2 break-words text-xs text-muted-foreground"
                            title={review.moderationReason}
                          >
                            Lý do: {review.moderationReason}
                          </p>
                        )}
                      </TableCell>
                      <TableCell className="py-3 pr-4 text-right align-top">
                        <Button
                          variant="outline"
                          size="sm"
                          disabled={busy}
                          aria-label={
                            (review.isHidden ? "Hiện lại đánh giá của " : "Ẩn đánh giá của ") +
                            authorName(review)
                          }
                          onClick={(event) => openModeration(review, event)}
                        >
                          {review.isHidden ? <Eye className="size-3.5" /> : <EyeOff className="size-3.5" />}
                          {review.isHidden ? "Hiện lại" : "Ẩn đánh giá"}
                        </Button>
                      </TableCell>
                    </TableRow>
                  );
                })
              )}
              {!loading && !page.items.length && (
                <TableRow>
                  <TableCell colSpan={5} className="py-12 text-center text-muted-foreground">
                    {error ? "Chưa tải được danh sách đánh giá." : "Không có đánh giá phù hợp"}
                  </TableCell>
                </TableRow>
              )}
            </TableBody>
          </Table>
          <div className="flex flex-wrap items-center justify-between gap-3 border-t px-4 py-3">
            <p className="text-xs text-muted-foreground">
              {page.total
                ? `${skip + 1}–${Math.min(skip + PAGE_SIZE, page.total)} trên ${page.total} đánh giá`
                : "0 đánh giá"}
            </p>
            <nav aria-label="Phân trang đánh giá" className="flex items-center gap-2">
              <Button
                variant="outline"
                size="sm"
                disabled={!skip || busy || loading}
                onClick={() => setSkip(Math.max(0, skip - PAGE_SIZE))}
              >
                Trước
              </Button>
              <span className="px-1 text-xs text-muted-foreground">
                Trang {Math.floor(skip / PAGE_SIZE) + 1}
              </span>
              <Button
                variant="outline"
                size="sm"
                disabled={skip + PAGE_SIZE >= page.total || busy || loading}
                onClick={() => setSkip(skip + PAGE_SIZE)}
              >
                Sau
              </Button>
            </nav>
          </div>
        </CardContent>
      </Card>

      <Dialog
        open={!!selected}
        onOpenChange={(open) => {
          if (!open) closeModeration();
        }}
      >
        <DialogContent finalFocus={opener} showCloseButton={!busy}>
          <DialogHeader>
            <DialogTitle>{selected?.isHidden ? "Hiện lại đánh giá" : "Ẩn đánh giá"}</DialogTitle>
            <DialogDescription>
              {selected?.isHidden
                ? "Đánh giá sẽ được phép hiển thị lại ở các trang công khai."
                : "Đánh giá sẽ được ẩn khỏi trang sân và mục đánh giá trên trang chủ."}
              {" Nhập lý do kiểm duyệt để lưu thay đổi."}
            </DialogDescription>
          </DialogHeader>
          {selected && (
            <form onSubmit={moderate} className="space-y-4">
              <div className="rounded-lg border bg-muted/30 p-3 text-sm">
                <p className="break-words font-medium">
                  {authorName(selected)} · {selected.rating}/5 sao
                </p>
                <p className="mt-1 break-words text-xs text-muted-foreground">
                  {selected.venueName} · {selected.courtName}
                  {" · Đặt sân "}
                  {selected.bookingCode || "#" + selected.bookingId}
                </p>
                <p className="mt-2 max-h-32 overflow-y-auto whitespace-pre-wrap break-words [overflow-wrap:anywhere]">
                  {selected.comment || "Không có nhận xét"}
                </p>
              </div>
              {selected.moderationReason && (
                <div className="space-y-1 text-sm">
                  <p className="font-medium">Lý do trước đó</p>
                  <p className="whitespace-pre-wrap break-words rounded-lg bg-muted p-3 text-muted-foreground">
                    {selected.moderationReason}
                  </p>
                  {selected.moderatedAtUtc && (
                    <p className="text-xs text-muted-foreground">
                      Kiểm duyệt lúc {formatDate(selected.moderatedAtUtc)}
                    </p>
                  )}
                </div>
              )}
              <div className="space-y-2">
                <Label htmlFor="review-moderation-reason">
                  Lý do mới <span className="font-normal text-muted-foreground">(bắt buộc)</span>
                </Label>
                <Textarea
                  id="review-moderation-reason"
                  required
                  maxLength={500}
                  rows={4}
                  disabled={busy}
                  value={reason}
                  placeholder="Nhập lý do kiểm duyệt…"
                  aria-describedby="review-reason-hint"
                  onChange={(event) => setReason(event.target.value)}
                />
                <p id="review-reason-hint" className="text-xs text-muted-foreground">
                  1–500 ký tự · {reason.length}/500
                </p>
              </div>
              {dialogError && (
                <p role="alert" className="text-sm text-destructive">
                  {dialogError}
                </p>
              )}
              <DialogFooter>
                <Button variant="outline" type="button" disabled={busy} onClick={closeModeration}>
                  Hủy
                </Button>
                <Button type="submit" disabled={busy || !reason.trim()}>
                  {busy ? "Đang lưu…" : selected.isHidden ? "Hiện lại" : "Ẩn đánh giá"}
                </Button>
              </DialogFooter>
            </form>
          )}
        </DialogContent>
      </Dialog>
    </>
  );
}
