import { useEffect, useMemo, useRef, useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import {
  ArrowUpRight,
  CalendarDays,
  ClipboardList,
  CreditCard,
  MapPin,
  MessageSquareText,
  Send,
} from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Textarea } from '@/components/ui/textarea';
import { Card, CardContent, CardHeader } from '@/components/ui/card';
import { RecurringSelection, RecurringQuote } from '@/components/shared/recurring-selection';
import { recurringApi } from '@/services/recurringBookingService';
import { getCourt } from '@/services/venueService';
import {
  recurringSlots,
  recurringSelectionIssue,
  recurringMinStartDate,
} from '@/services/recurring-selection.mjs';

const customerError = (failure, fallback) =>
  ({
    401: "Vui lòng đăng nhập để gửi yêu cầu đặt sân cố định.",
    403: "Tài khoản hiện tại chưa có quyền gửi yêu cầu đặt sân.",
    404: "Không tìm thấy sân. Vui lòng quay lại danh sách sân.",
    409: "Lịch hoặc chính sách sân đã thay đổi. Vui lòng kiểm tra lại lịch và giá.",
    503: "Chưa kiểm tra được lịch sân. Vui lòng thử lại sau.",
  })[failure?.response?.status] || fallback;

export function RecurringBookingForm({ court, venue = {}, initialDate }) {
  const navigate = useNavigate();
  const [selection, setSelection] = useState({
    courtId: court.id,
    startDate: initialDate && initialDate >= recurringMinStartDate() ? initialDate : recurringMinStartDate(),
    months: 1,
    weekdays: [],
    timeSlotIds: [],
  });
  const [catalog, setCatalog] = useState(() => (recurringSlots(court, venue) === null ? null : court));
  const [catalogError, setCatalogError] = useState("");
  const [attempt, setAttempt] = useState(0);
  const [policy, setPolicy] = useState(null);
  const [quote, setQuote] = useState(null);
  const [quoteError, setQuoteError] = useState("");
  const [contact, setContact] = useState("");
  const [contactError, setContactError] = useState("");
  const [note, setNote] = useState("");
  const [submitError, setSubmitError] = useState("");
  const [uncertain, setUncertain] = useState(false);
  const [pending, setPending] = useState(null);
  const lock = useRef(null),
    generation = useRef(0),
    alive = useRef(false),
    quoteRef = useRef(null),
    contactInput = useRef(null);
  const busy = pending !== null;
  const slots = useMemo(
    () => recurringSlots(catalog, venue, selection.startDate) || [],
    [catalog, venue, selection.startDate]
  );
  const minimumDate = policy?.earliestStartDate?.slice(0, 10) || recurringMinStartDate();
  const complete = !recurringSelectionIssue(selection, slots, minimumDate);

  useEffect(() => {
    alive.current = true;
    return () => {
      alive.current = false;
      generation.current++;
    };
  }, []);
  useEffect(() => {
    let active = true;
    setCatalogError("");
    if (attempt || recurringSlots(court, venue) === null) {
      setCatalog(null);
      getCourt(court.id)
        .then((value) => {
          if (recurringSlots(value, venue) === null) throw new Error("Invalid court catalog");
          if (active) setCatalog(value);
        })
        .catch(() => {
          if (active) setCatalogError("Chưa tải được khung giờ của sân. Vui lòng thử lại.");
        });
    }
    recurringApi
      .policy(court.id)
      .then((value) => {
        if (active) setPolicy(value);
      })
      .catch(() => {
        if (active) setPolicy(null);
      });
    return () => {
      active = false;
    };
  }, [court.id, attempt]);

  function changeSelection(next) {
    if (lock.current) return;
    generation.current++;
    quoteRef.current = null;
    setSelection(next);
    setQuote(null);
    setQuoteError("");
    setSubmitError("");
  }
  async function preview() {
    if (lock.current || !catalog) return;
    const issue = recurringSelectionIssue(selection, slots, minimumDate);
    if (issue) {
      setQuoteError(issue);
      return;
    }
    const current = ++generation.current;
    lock.current = "quote";
    quoteRef.current = null;
    setPending("quote");
    setQuote(null);
    setQuoteError("");
    setSubmitError("");
    try {
      const result = await recurringApi.quote(selection);
      if (
        !Array.isArray(result?.sessions) ||
        ![result.totalAmount, result.subtotal, result.discountAmount].every(Number.isFinite)
      )
        throw new Error("Invalid recurring quote");
      if (alive.current && current === generation.current) {
        setQuote(result);
        quoteRef.current = result;
      }
    } catch (failure) {
      if (alive.current && current === generation.current)
        setQuoteError(
          customerError(failure, "Chưa tính được giá tham khảo. Vui lòng kiểm tra lịch đã chọn và thử lại.")
        );
    } finally {
      lock.current = null;
      if (alive.current) setPending(null);
    }
  }
  async function submit(event) {
    event.preventDefault();
    if (lock.current || uncertain || !quoteRef.current?.sessions.length || !complete) return;
    const number = contact.trim();
    if (!/^[+0-9() .-]{7,60}$/.test(number) || number.replace(/\D/g, "").length < 7) {
      setContactError(
        number
          ? "Số liên hệ chưa hợp lệ. Vui lòng kiểm tra lại."
          : "Nhập số điện thoại hoặc Zalo để chủ sân liên hệ."
      );
      contactInput.current?.focus();
      return;
    }
    lock.current = "submit";
    setPending("submit");
    setSubmitError("");
    try {
      const request = await recurringApi.submit({ selection, contact: number, note: note.trim() || null });
      if (!Number.isInteger(request?.id) || request.id <= 0) throw new Error("Unconfirmed recurring request");
      if (alive.current) navigate("/my-bookings?tab=recurring&recurringRequest=" + request.id);
    } catch (failure) {
      if (!alive.current) return;
      if (!failure?.response || failure.response.status >= 500) {
        setUncertain(true);
        setSubmitError(
          "Chưa xác định yêu cầu đã được gửi hay chưa. Hãy kiểm tra Lịch đặt cố định trước khi gửi lại."
        );
      } else
        setSubmitError(
          customerError(failure, "Chưa gửi được yêu cầu. Vui lòng kiểm tra thông tin và thử lại.")
        );
    } finally {
      lock.current = null;
      if (alive.current) setPending(null);
    }
  }

  return (
    <section className="grid w-full min-w-0 gap-5" aria-label="Đặt sân cố định">
      <header className="grid min-w-0 gap-5 rounded-2xl border border-border bg-card p-5 text-foreground shadow-xs sm:p-6 lg:grid-cols-[minmax(0,1fr)_auto] lg:items-center">
        <div className="grid min-w-0 gap-2">
          <h1 className="flex items-center gap-2 text-2xl font-bold sm:text-3xl">
            <CalendarDays className="shrink-0 text-muted-foreground" aria-hidden="true" />
            Đặt sân cố định
          </h1>
          <p className="flex items-start gap-2 text-sm text-muted-foreground">
            <MapPin className="mt-0.5 size-4 shrink-0" aria-hidden="true" />
            <span className="min-w-0 break-words">
              {court.name} · {venue.name || court.venueName}
            </span>
          </p>
        </div>
        <div className="grid gap-3 border-t border-border pt-4 lg:border-l lg:border-t-0 lg:pl-5 lg:pt-0">
          <ol
            aria-label="Các bước đặt sân cố định"
            className="grid grid-cols-3 gap-3 text-xs font-medium sm:gap-4 sm:text-sm"
          >
            <li className="flex flex-col gap-1.5">
              <ClipboardList className="size-4 text-muted-foreground" aria-hidden="true" />
              Gửi yêu cầu
            </li>
            <li className="flex flex-col gap-1.5">
              <MessageSquareText className="size-4 text-muted-foreground" aria-hidden="true" />
              Chờ duyệt lịch
            </li>
            <li className="flex flex-col gap-1.5">
              <CreditCard className="size-4 text-muted-foreground" aria-hidden="true" />
              Xác nhận và thanh toán
            </li>
          </ol>
          <Link
            to="/my-bookings?tab=recurring"
            className="inline-flex w-fit items-center gap-1 text-sm font-semibold text-foreground hover:underline"
          >
            Theo dõi lịch đặt cố định
            <ArrowUpRight className="size-3.5" aria-hidden="true" />
          </Link>
        </div>
      </header>
      <form
        onSubmit={submit}
        noValidate
        className="grid min-w-0 items-start gap-5 lg:grid-cols-2 lg:grid-rows-[auto_1fr]"
      >
        <Card className="min-w-0 rounded-2xl lg:col-start-1 lg:row-start-1">
          <CardHeader className="px-4 sm:px-5">
            <h2 className="text-base font-bold">Chọn lịch mong muốn</h2>
          </CardHeader>
          <CardContent className="grid gap-4 px-4 sm:px-5">
            {!catalog && !catalogError && (
              <p role="status" className="text-sm text-muted-foreground">
                Đang tải khung giờ…
              </p>
            )}
            {catalogError && (
              <div className="grid gap-2">
                <p role="alert" className="text-sm text-destructive">
                  {catalogError}
                </p>
                <Button
                  type="button"
                  variant="outline"
                  className="justify-self-start"
                  disabled={busy}
                  onClick={() => {
                    changeSelection({ ...selection, timeSlotIds: [] });
                    setAttempt((value) => value + 1);
                  }}
                >
                  Tải lại khung giờ
                </Button>
              </div>
            )}
            <RecurringSelection
              selection={selection}
              onChange={changeSelection}
              slots={slots}
              disabled={busy}
              policy={policy}
              minimumDate={minimumDate}
            />
            {catalog && !slots.length && (
              <p className="text-sm text-muted-foreground">Sân chưa có khung giờ phù hợp để đặt cố định.</p>
            )}
            <Button
              type="button"
              variant="outline"
              className="h-9 justify-self-start"
              disabled={busy || !catalog || !complete}
              onClick={preview}
            >
              {pending === "quote" ? "Đang kiểm tra…" : "Xem lịch và giá tham khảo"}
            </Button>
          </CardContent>
        </Card>
        <Card className="min-h-0 min-w-0 rounded-2xl lg:col-start-2 lg:row-span-2 lg:row-start-1 lg:self-stretch lg:[contain:size]">
          <CardHeader className="px-4 sm:px-5">
            <h2 className="text-base font-bold">Lịch và giá tham khảo</h2>
          </CardHeader>
          <CardContent
            className="flex min-h-0 flex-1 flex-col gap-4 px-4 sm:px-5"
            aria-busy={pending === "quote"}
          >
            {quoteError && (
              <p role="alert" className="text-sm text-destructive">
                {quoteError}
              </p>
            )}
            {pending === "quote" ? (
              <p role="status" className="text-sm text-muted-foreground">
                Đang kiểm tra lịch và tính giá tham khảo…
              </p>
            ) : quote ? (
              <>
                <RecurringQuote quote={quote} months={selection.months} slots={slots} />
                <p className="mt-auto text-xs leading-relaxed text-muted-foreground">
                  Giá do hệ thống tính theo lịch đã chọn. Chủ sân sẽ gửi lịch và giá chính thức sau khi xem
                  yêu cầu.
                </p>
              </>
            ) : (
              !quoteError && (
                <div className="grid min-h-52 content-center justify-items-center gap-3 rounded-xl border border-dashed px-5 py-8 text-center">
                  <CalendarDays className="size-8 text-muted-foreground/60" aria-hidden="true" />
                  <p className="text-sm font-medium">Lên lịch chơi đều đặn cùng SportHub</p>
                  <p className="max-w-xs text-sm leading-relaxed text-muted-foreground">
                    Chọn ngày, thứ và khung giờ, sau đó bấm “Xem lịch và giá tham khảo” để xem chi tiết từng
                    buổi.
                  </p>
                </div>
              )
            )}
          </CardContent>
        </Card>
        <Card className="min-w-0 rounded-2xl lg:col-start-1 lg:row-start-2">
          <CardHeader className="px-4 sm:px-5">
            <h2 className="text-base font-bold">Thông tin liên hệ</h2>
          </CardHeader>
          <CardContent className="grid gap-4 px-4 sm:px-5">
            <div className="grid gap-1.5">
              <label htmlFor="recurring-contact" className="text-sm font-medium">
                Số điện thoại hoặc Zalo
              </label>
              <Input
                id="recurring-contact"
                ref={contactInput}
                type="tel"
                required
                maxLength={60}
                autoComplete="tel"
                className="h-9"
                value={contact}
                disabled={busy}
                aria-invalid={!!contactError}
                aria-describedby={contactError ? "recurring-contact-error" : "recurring-contact-hint"}
                onChange={(event) => {
                  setContact(event.target.value);
                  setContactError("");
                }}
              />
              {contactError ? (
                <p id="recurring-contact-error" role="alert" className="text-sm text-destructive">
                  {contactError}
                </p>
              ) : (
                <p id="recurring-contact-hint" className="text-xs text-muted-foreground">
                  Chủ sân dùng số này để trao đổi về yêu cầu.
                </p>
              )}
            </div>
            <div className="grid gap-1.5">
              <label htmlFor="recurring-note" className="text-sm font-medium">
                {"Ghi chú cho chủ sân "}
                <span className="font-normal text-muted-foreground">(không bắt buộc)</span>
              </label>
              <Textarea
                id="recurring-note"
                rows={3}
                maxLength={1000}
                value={note}
                disabled={busy}
                onChange={(event) => setNote(event.target.value)}
                placeholder="Ví dụ: Nhóm mình muốn chơi đều vào buổi tối…"
              />
            </div>
            {submitError && (
              <p role="alert" className="text-sm text-destructive">
                {submitError}
              </p>
            )}
            <div className="grid gap-3 border-t pt-4 sm:justify-items-start">
              <p className="text-xs leading-relaxed text-muted-foreground">
                Đặt trước ít nhất 3 ngày, khuyến nghị 5 ngày. Chủ sân phản hồi tối đa 48 giờ. Nếu có lịch điều
                chỉnh, bạn có tối đa 24 giờ để xác nhận. Sau khi thống nhất, thanh toán tối đa 24 giờ và chậm
                nhất trước buổi đầu 48 giờ; lịch chờ phản hồi chưa giữ chỗ.
              </p>
              {uncertain ? (
                <Link
                  to="/my-bookings?tab=recurring"
                  className="text-sm font-semibold text-primary underline"
                >
                  Kiểm tra lịch đặt cố định
                </Link>
              ) : (
                <Button type="submit" className="h-9" disabled={busy || !complete || !quote?.sessions.length}>
                  <Send className="size-4" aria-hidden="true" />
                  {pending === "submit" ? "Đang gửi yêu cầu…" : "Gửi yêu cầu"}
                </Button>
              )}
            </div>
          </CardContent>
        </Card>
      </form>
    </section>
  );
}
