import { useEffect, useRef, useState } from 'react';
import axiosClient from '@/config/axiosClient';
import {
  AlertTriangle,
  ArrowRight,
  Banknote,
  ChevronLeft,
  ChevronRight,
  RotateCcw,
  Wallet,
} from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Card } from '@/components/ui/card';
import { Sheet, SheetContent, SheetDescription, SheetHeader, SheetTitle } from '@/components/ui/sheet';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { PageHeader, StatCard, StatusBadge, paymentStatusMeta } from '@/components/shared';
import { RemoteState, useRemote } from '@/components/shared/venue-api';
import { hasRole } from '@/services/authz';
import { listAdminPayments } from '@/services/adminPaymentsService';
import { formatVND } from '@/services/venueService';

const PAGE_SIZE = 20;
const RECONCILIATION_PAGE_SIZE = 50;
const methodNames = {
  Cash: "Tiền mặt",
  BankTransfer: "Chuyển khoản",
  MoMo: "MoMo",
  CreditCard: "Thẻ tín dụng",
};
const reasonNames = {
  LATE_PAYMENT: "Thanh toán quá hạn",
  AMOUNT_MISMATCH: "Sai số tiền",
  ATTEMPT_INVALIDATED: "Mã thanh toán đã vô hiệu",
  BOOKING_NOT_PAYABLE: "Đơn đã đóng thanh toán",
  EXTRA_TRANSFER: "Chuyển khoản thêm",
  PAID_AFTER_CASH: "Chuyển khoản sau khi thu tiền mặt",
  ADMIN_CANCELLED_REFUND_REQUIRED: "Đã hủy · cần hoàn tiền",
  OWNER_CANCELLED_REFUND_REQUIRED: "Đã hủy · cần hoàn tiền",
  OPEN_PLAY_MIN_NOT_MET_REFUND_REQUIRED: "Open Play chưa đủ người · cần hoàn tiền",
};
const refundRequiredReasons = new Set([
  "ADMIN_CANCELLED_REFUND_REQUIRED",
  "OWNER_CANCELLED_REFUND_REQUIRED",
  "OPEN_PLAY_MIN_NOT_MET_REFUND_REQUIRED",
]);
const paidDate = new Intl.DateTimeFormat("vi-VN", {
  dateStyle: "short",
  timeStyle: "short",
  timeZone: "Asia/Ho_Chi_Minh",
});
const count = new Intl.NumberFormat("vi-VN");

function bookingLabel(payment) {
  if (payment.bookingCode) return payment.bookingCode;
  if (payment.bookingId != null) return "Đơn #" + payment.bookingId;
  if (payment.bookingGroupId != null) return "Nhóm đặt sân #" + payment.bookingGroupId;
  return null;
}

function paymentCode(payment) {
  return payment.orderCode ?? "#" + payment.id;
}

function paymentAllocations(allocations) {
  const byPayment = new Map();
  for (const row of allocations) {
    if (!byPayment.has(row.paymentId)) byPayment.set(row.paymentId, new Map());
    const groups = byPayment.get(row.paymentId);
    const key = [row.ownerId, row.venueId, row.courtId].join("/");
    if (!groups.has(key))
      groups.set(key, {
        key,
        ownerId: row.ownerId,
        venueId: row.venueId,
        courtId: row.courtId,
        total: 0,
        amounts: new Map(),
      });
    const group = groups.get(key);
    const amount = Number(row.amount);
    group.total += amount;
    group.amounts.set(amount, (group.amounts.get(amount) ?? 0) + 1);
  }
  return byPayment;
}

function PaymentStatus({ payment }) {
  const meta = paymentStatusMeta[payment.status?.toLowerCase()];
  const reason = payment.reconciliationReason;
  const refunded = payment.bookingRefundStatus === "REFUNDED";
  return (
    <div className="flex flex-col items-start gap-1 whitespace-normal">
      <div className="flex flex-wrap items-center gap-1.5">
        <StatusBadge tone={meta?.tone || "neutral"}>{meta?.label || payment.status || "Chưa rõ"}</StatusBadge>
        {(payment.isMock || payment.isDemo) && (
          <span className="text-xs text-muted-foreground">Thử nghiệm</span>
        )}
      </div>
      {reason && !(refunded && refundRequiredReasons.has(reason)) && (
        <span className="text-xs text-warning-text [overflow-wrap:anywhere]" title={reason}>
          {reasonNames[reason] || reason}
        </span>
      )}
      {payment.bookingRefundStatus === "REFUND_PENDING" && (
        <StatusBadge tone="warning">Chờ hoàn tiền</StatusBadge>
      )}
      {refunded && <StatusBadge tone="success">Đã hoàn tiền</StatusBadge>}
    </div>
  );
}

function Pagination({ label, page, hasNext, onPage }) {
  if (page === 1 && !hasNext) return null;
  return (
    <nav aria-label={label} className="flex items-center justify-between gap-3 border-t px-3 py-3 sm:px-5">
      <span className="text-sm text-muted-foreground">Trang {page}</span>
      <div className="flex gap-2">
        <Button size="sm" variant="outline" disabled={page === 1} onClick={() => onPage(page - 1)}>
          <ChevronLeft /> Trước
        </Button>
        <Button size="sm" variant="outline" disabled={!hasNext} onClick={() => onPage(page + 1)}>
          Sau <ChevronRight />
        </Button>
      </div>
    </nav>
  );
}

function PaymentRows({ items, allocations, onDetails }) {
  return (
    <Table className="block table-fixed md:table" role="table">
      <colgroup className="hidden md:table-column-group">
        <col className="w-[34%]" />
        <col className="w-[19%]" />
        <col className="w-[26%]" />
        <col />
      </colgroup>
      <TableHeader className="hidden bg-muted/40 md:table-header-group">
        <TableRow>
          <TableHead className="px-5">Giao dịch / Đặt sân</TableHead>
          <TableHead className="px-3 text-right">Số tiền</TableHead>
          <TableHead className="px-3">Trạng thái</TableHead>
          <TableHead className="px-5 text-right">{onDetails ? "Phân bổ" : "Thời điểm thanh toán"}</TableHead>
        </TableRow>
      </TableHeader>
      <TableBody className="block md:table-row-group" role="rowgroup">
        {items.map((payment) => {
          const booking = bookingLabel(payment);
          const received = payment.receivedAmount ?? 0;
          const groups = allocations?.get(payment.id);
          return (
            <TableRow
              key={payment.id}
              role="row"
              className="grid grid-cols-[minmax(0,1fr)_auto] items-start gap-2 p-3 sm:px-5 md:table-row"
            >
              <TableCell role="cell" className="min-w-0 whitespace-normal p-0 md:px-5 md:py-3">
                <p className="break-all font-mono text-xs font-semibold sm:text-sm">{paymentCode(payment)}</p>
                {booking && (
                  <p title={booking} className="mt-0.5 truncate text-xs text-muted-foreground">
                    {booking}
                  </p>
                )}
                {(payment.customerName || payment.method) && (
                  <p className="mt-0.5 break-words text-xs text-muted-foreground">
                    {[payment.customerName, methodNames[payment.method] || payment.method]
                      .filter(Boolean)
                      .join(" · ")}
                  </p>
                )}
              </TableCell>
              <TableCell role="cell" className="p-0 text-right tabular-nums md:px-3 md:py-3">
                <p className="font-semibold">{formatVND(payment.amount)}</p>
                {(onDetails || (received > 0 && received !== payment.amount)) && (
                  <p className="mt-0.5 text-xs text-muted-foreground">Đã nhận {formatVND(received)}</p>
                )}
              </TableCell>
              <TableCell role="cell" className="p-0 md:px-3 md:py-3">
                <PaymentStatus payment={payment} />
              </TableCell>
              <TableCell role="cell" className="p-0 text-right md:px-5 md:py-3">
                {onDetails ? (
                  <div className="flex flex-wrap items-center justify-end gap-1.5 sm:gap-2">
                    {groups?.size > 0 && (
                      <span className="text-xs text-muted-foreground">
                        {count.format(groups.size)} phân bổ
                      </span>
                    )}
                    <Button
                      variant="ghost"
                      size="sm"
                      aria-label={"Chi tiết giao dịch " + paymentCode(payment)}
                      onClick={(event) => onDetails(payment.id, event.currentTarget)}
                    >
                      Chi tiết <ArrowRight />
                    </Button>
                  </div>
                ) : payment.paidAt ? (
                  <time className="text-xs text-muted-foreground" dateTime={payment.paidAt}>
                    {paidDate.format(new Date(payment.paidAt))}
                  </time>
                ) : (
                  <span className="text-muted-foreground">—</span>
                )}
              </TableCell>
            </TableRow>
          );
        })}
      </TableBody>
    </Table>
  );
}

function Allocations({ groups }) {
  if (!groups?.size) return <p className="text-sm text-muted-foreground">Chưa có thông tin phân bổ.</p>;
  return (
    <ul className="divide-y rounded-xl border">
      {Array.from(groups.values(), (group) => (
        <li key={group.key} className="px-3 py-2.5">
          <div className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-1">
            <p className="font-medium">Sân #{group.courtId}</p>
            <strong className="tabular-nums">{formatVND(group.total)}</strong>
          </div>
          <p className="text-xs text-muted-foreground">
            Cơ sở #{group.venueId} · Chủ sân #{group.ownerId}
          </p>
          <ul className="mt-1.5 flex flex-wrap gap-x-3 gap-y-1 text-xs text-muted-foreground">
            {Array.from(group.amounts, ([amount, quantity]) => (
              <li key={amount}>
                {count.format(quantity)} × {formatVND(amount)}
              </li>
            ))}
          </ul>
        </li>
      ))}
    </ul>
  );
}

export function PaymentReconciliation({ refresh = 0 }) {
  const [report, setReport] = useState(null);
  const [error, setError] = useState("");
  const [page, setPage] = useState(1);
  const [notes, setNotes] = useState({});
  const [saving, setSaving] = useState(false);
  const [feedback, setFeedback] = useState(null);
  const [revision, setRevision] = useState(0);
  const [selectedId, setSelectedId] = useState(null);
  const [open, setOpen] = useState(false);
  const trigger = useRef(null);

  useEffect(() => {
    const controller = new AbortController();
    setError("");
    axiosClient
      .get("/payments", { params: { page }, signal: controller.signal })
      .then(({ data }) => {
        if (!controller.signal.aborted)
          setReport({ data, allocations: paymentAllocations(data.allocations ?? []) });
      })
      .catch(() => {
        if (!controller.signal.aborted) setError("Không tải được dữ liệu đối soát.");
      });
    return () => controller.abort();
  }, [page, refresh, revision]);

  const { data, allocations } = report ?? {};
  const selected = data?.records.find((item) => item.id === selectedId);

  function changePage(next) {
    setOpen(false);
    setSelectedId(null);
    setReport(null);
    setPage(next);
  }

  function showDetails(id, button) {
    trigger.current = button;
    setSelectedId(id);
    setOpen(true);
  }

  async function review(event) {
    event.preventDefault();
    const id = selected?.id;
    const note = notes[id]?.trim();
    if (id == null || saving || !note) return;
    setSaving(true);
    setFeedback(null);
    try {
      await axiosClient.post("/payments/" + id + "/review", { note });
      setNotes((current) => ({ ...current, [id]: "" }));
      setFeedback({ id, message: "Đã lưu ghi chú." });
      setRevision((value) => value + 1);
    } catch {
      setFeedback({ id, message: "Chưa lưu được ghi chú đối soát.", error: true });
    } finally {
      setSaving(false);
    }
  }

  return (
    <div className="min-w-0 space-y-4">
      {error && (
        <div
          role="alert"
          className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-destructive/25 bg-card p-4"
        >
          <span>{error}</span>
          <Button size="sm" variant="outline" onClick={() => setRevision((value) => value + 1)}>
            Thử lại
          </Button>
        </div>
      )}
      {!data && !error && (
        <p role="status" className="p-4 text-muted-foreground">
          Đang tải dữ liệu đối soát…
        </p>
      )}
      {data && (
        <>
          <Card className="p-4 sm:px-5">
            <dl className="grid gap-3 sm:grid-cols-2">
              <div>
                <dt className="text-muted-foreground">Doanh thu ghi nhận qua PayOS</dt>
                <dd className="mt-1 text-xl font-semibold tracking-tight tabular-nums">
                  {formatVND(data.revenue)}
                </dd>
              </div>
              <div>
                <dt className="text-muted-foreground">Doanh thu chưa phân bổ chủ sân</dt>
                <dd className="mt-1 text-xl font-semibold tracking-tight tabular-nums">
                  {formatVND(data.legacyUnattributedRevenue)}
                </dd>
              </div>
            </dl>
          </Card>
          <Card className="min-w-0 gap-0 py-0">
            <h3 className="px-4 py-3.5 text-base font-semibold sm:px-5">Giao dịch PayOS</h3>
            {data.records.length ? (
              <PaymentRows items={data.records} allocations={allocations} onDetails={showDetails} />
            ) : (
              <p className="border-t p-5 text-muted-foreground">Chưa có giao dịch để đối soát.</p>
            )}
            <Pagination
              label="Phân trang đối soát PayOS"
              page={page}
              hasNext={data.records.length === RECONCILIATION_PAGE_SIZE}
              onPage={changePage}
            />
          </Card>
        </>
      )}
      <Sheet open={open && Boolean(selected)} onOpenChange={setOpen}>
        {selected && (
          <SheetContent
            finalFocus={trigger}
            className="w-full gap-0 bg-card data-[side=right]:w-full data-[side=right]:sm:max-w-lg"
          >
            <SheetHeader className="border-b px-5 py-4 pr-14">
              <SheetTitle className="text-lg font-semibold">Chi tiết đối soát</SheetTitle>
              <SheetDescription className="break-all">Giao dịch {paymentCode(selected)}</SheetDescription>
            </SheetHeader>
            <div className="min-h-0 flex-1 space-y-5 overflow-y-auto px-5 py-4">
              <div className="space-y-2">
                {bookingLabel(selected) && (
                  <p className="break-all text-sm font-medium">{bookingLabel(selected)}</p>
                )}
                <PaymentStatus payment={selected} />
              </div>
              <dl className="grid grid-cols-2 gap-3 rounded-xl bg-muted/50 p-3">
                <div>
                  <dt className="text-xs text-muted-foreground">Số tiền giao dịch</dt>
                  <dd className="mt-1 font-semibold tabular-nums">{formatVND(selected.amount)}</dd>
                </div>
                <div>
                  <dt className="text-xs text-muted-foreground">Đã nhận</dt>
                  <dd className="mt-1 font-semibold tabular-nums">{formatVND(selected.receivedAmount)}</dd>
                </div>
              </dl>
              <section aria-label="Phân bổ theo sân" className="space-y-2">
                <h3 className="font-semibold">Phân bổ theo sân</h3>
                <Allocations groups={allocations?.get(selected.id)} />
              </section>
              <form onSubmit={review} className="space-y-2">
                <label htmlFor="payment-review-note" className="font-semibold">
                  Ghi chú đối soát
                </label>
                <textarea
                  id="payment-review-note"
                  maxLength={1000}
                  rows={3}
                  disabled={saving}
                  className="block w-full resize-y rounded-lg border bg-background px-3 py-2 outline-none focus-visible:ring-2 focus-visible:ring-ring"
                  value={notes[selected.id] ?? ""}
                  onChange={(event) =>
                    setNotes((current) => ({ ...current, [selected.id]: event.target.value }))
                  }
                />
                <div className="flex items-center justify-between gap-3">
                  <div aria-live="polite">
                    {feedback?.id === selected.id && (
                      <p className={feedback.error ? "text-destructive" : "text-success"}>
                        {feedback.message}
                      </p>
                    )}
                  </div>
                  <Button size="sm" type="submit" disabled={saving || !notes[selected.id]?.trim()}>
                    {saving ? "Đang lưu…" : "Lưu ghi chú"}
                  </Button>
                </div>
              </form>
              {data.reviewNotes?.some((item) => item.paymentId === selected.id) && (
                <section className="space-y-2" aria-label="Ghi chú đã lưu">
                  <h3 className="font-semibold">Ghi chú đã lưu</h3>
                  <ul className="divide-y rounded-xl border">
                    {data.reviewNotes
                      .filter((item) => item.paymentId === selected.id)
                      .map((item) => (
                        <li key={item.id} className="space-y-1 px-3 py-2.5">
                          <p className="whitespace-pre-wrap [overflow-wrap:anywhere]">{item.note}</p>
                          {item.createdAtUtc && (
                            <time className="text-xs text-muted-foreground" dateTime={item.createdAtUtc}>
                              {paidDate.format(new Date(item.createdAtUtc))}
                            </time>
                          )}
                        </li>
                      ))}
                  </ul>
                </section>
              )}
            </div>
          </SheetContent>
        )}
      </Sheet>
    </div>
  );
}

export default function PaymentsPage() {
  const [page, setPage] = useState(1);
  const [tab, setTab] = useState("transactions");
  const [refresh, setRefresh] = useState(0);
  const resource = useRemote(() => listAdminPayments(page, PAGE_SIZE), [page]);
  const { data } = resource;
  const isAdmin = hasRole(["ADMIN"]);
  const reconciling = isAdmin && tab === "reconciliation";

  return (
    <main className="min-w-0 space-y-5">
      <PageHeader title="Thanh toán">
        <Button
          variant="outline"
          disabled={!reconciling && resource.loading}
          onClick={() => {
            if (reconciling) setRefresh((value) => value + 1);
            else resource.reload();
          }}
        >
          <RotateCcw /> Làm mới
        </Button>
      </PageHeader>
      {data && (
        <section className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4" aria-label="Tổng hợp giao dịch thực">
          <StatCard label="Đã thu" value={formatVND(data.totalReceived)} icon={Wallet} />
          <StatCard label="Giao dịch thành công" value={count.format(data.successfulCount)} icon={Banknote} />
          <StatCard label="Đã hoàn tiền" value={formatVND(data.refundTotal)} icon={RotateCcw} />
          <StatCard label="Giao dịch thất bại" value={count.format(data.failedCount)} icon={AlertTriangle} />
        </section>
      )}
      <Tabs value={tab} onValueChange={setTab} className="gap-4">
        {isAdmin && (
          <TabsList aria-label="Mục thanh toán" className="h-10 max-w-full border">
            <TabsTrigger value="transactions" className="px-3">
              Giao dịch
            </TabsTrigger>
            <TabsTrigger value="reconciliation" className="px-3">
              Đối soát PayOS
            </TabsTrigger>
          </TabsList>
        )}
        <TabsContent value="transactions" className="min-w-0">
          <RemoteState resource={resource} />
          {data && (
            <Card className="min-w-0 gap-0 py-0">
              <div className="flex flex-wrap items-center justify-between gap-2 px-4 py-3.5 sm:px-5">
                <h3 className="text-base font-semibold">Giao dịch gần đây</h3>
                <span className="text-sm text-muted-foreground">
                  {count.format(data.totalItems)} giao dịch
                </span>
              </div>
              {data.items.length ? (
                <PaymentRows items={data.items} />
              ) : (
                <p className="border-t p-5 text-muted-foreground">Chưa có giao dịch trên trang này.</p>
              )}
              <Pagination
                label="Phân trang giao dịch"
                page={page}
                hasNext={page * PAGE_SIZE < data.totalItems}
                onPage={setPage}
              />
              {data.methods.length > 0 && (
                <div className="flex flex-wrap items-baseline gap-x-4 gap-y-2 border-t px-4 py-3 text-xs sm:px-5">
                  <span className="font-medium">Phương thức giao dịch thực</span>
                  <ul className="flex flex-wrap gap-x-4 gap-y-1 text-muted-foreground">
                    {data.methods.map((item) => (
                      <li key={item.method}>
                        {methodNames[item.method] || item.method}{" "}
                        <strong className="text-foreground">{count.format(item.count)}</strong>
                      </li>
                    ))}
                  </ul>
                </div>
              )}
            </Card>
          )}
        </TabsContent>
        {isAdmin && (
          <TabsContent value="reconciliation" keepMounted className="min-w-0">
            <PaymentReconciliation refresh={refresh} />
          </TabsContent>
        )}
      </Tabs>
    </main>
  );
}
