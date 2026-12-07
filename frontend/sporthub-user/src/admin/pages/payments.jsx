import { useEffect, useState } from 'react';
import axiosClient from '@/config/axiosClient';
import { AlertTriangle, Banknote, RotateCcw, Wallet } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import { PageHeader, StatCard, StatusBadge, paymentStatusMeta } from '@/components/shared';
import { RemoteState, useRemote } from '@/components/shared/venue-api';
import { hasRole } from '@/services/authz';
import { listAdminPayments } from '@/services/adminPaymentsService';
import { formatVND } from '@/services/venueService';

const PAGE_SIZE = 20;
const methodNames = {
  Cash: "Tiền mặt",
  BankTransfer: "Chuyển khoản",
  MoMo: "MoMo",
  CreditCard: "Thẻ tín dụng",
};
const paidDate = new Intl.DateTimeFormat("vi-VN", {
  dateStyle: "short",
  timeStyle: "short",
  timeZone: "Asia/Ho_Chi_Minh",
});
const money = (value) => Number(value ?? 0).toLocaleString("vi-VN") + "đ";

export function PaymentReconciliation() {
  const [data, setData] = useState(null);
  const [error, setError] = useState("");
  const [page, setPage] = useState(1);
  const [notes, setNotes] = useState({});
  const [saving, setSaving] = useState(false);
  const [revision, setRevision] = useState(0);

  useEffect(() => {
    let active = true;
    setError("");
    setData(null);
    axiosClient
      .get("/payments", { params: { page } })
      .then((result) => {
        if (active) setData(result.data);
      })
      .catch(() => {
        if (active) setError("Không tải được dữ liệu đối soát thanh toán.");
      });
    return () => {
      active = false;
    };
  }, [page, revision]);

  async function review(id) {
    setSaving(true);
    setError("");
    try {
      await axiosClient.post(`/payments/${id}/review`, { note: notes[id] });
      setNotes((current) => ({ ...current, [id]: "" }));
      setRevision((value) => value + 1);
    } catch {
      setError("Chưa lưu được ghi chú đối soát.");
    } finally {
      setSaving(false);
    }
  }

  return (
    <section className="space-y-4">
      <div>
        <h2 className="text-lg font-bold">Đối soát PayOS</h2>
        <p className="text-sm text-muted-foreground">Doanh thu, phân bổ giao dịch và ghi chú đối soát.</p>
      </div>
      {error && (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}
      {!data && !error && (
        <p role="status" className="text-sm">
          Đang tải dữ liệu đối soát…
        </p>
      )}
      {data && (
        <>
          <Card>
            <CardContent className="space-y-2 p-4">
              <h3 className="font-bold">Doanh thu ghi nhận: {money(data.revenue)}</h3>
              <p className="text-sm text-muted-foreground">{data.note}</p>
              <p className="text-sm">
                PayOS lịch sử chưa có phân bổ chủ sân: {money(data.legacyUnattributedRevenue)}
              </p>
            </CardContent>
          </Card>
          <div className="overflow-x-auto rounded-xl border">
            <table className="w-full text-left text-sm">
              <thead>
                <tr>
                  <th className="p-3">Booking / PayOS</th>
                  <th>Số tiền</th>
                  <th>Trạng thái</th>
                  <th>Phân bổ sân</th>
                  <th>Đối soát</th>
                </tr>
              </thead>
              <tbody>
                {data.records.map((payment) => (
                  <tr key={payment.id} className="align-top border-t">
                    <td className="p-3">
                      {payment.bookingCode || "#" + payment.bookingId}
                      <br />
                      {payment.orderCode}
                    </td>
                    <td>
                      {money(payment.amount)}
                      <br />
                      Đã nhận: {money(payment.receivedAmount)}
                    </td>
                    <td>
                      {payment.status}
                      {payment.isDemo && " · Demo"}
                      <br />
                      {payment.reconciliationReason}
                    </td>
                    <td>
                      {data.allocations
                        .filter((item) => item.paymentId === payment.id)
                        .map((item) => (
                          <p key={item.courtId}>
                            Owner #{item.ownerId} · Venue #{item.venueId} · Court #{item.courtId}
                            {": "}
                            {money(item.amount)}
                          </p>
                        ))}
                    </td>
                    <td className="space-y-2 p-3">
                      {(data.reviewNotes || [])
                        .filter((item) => item.paymentId === payment.id)
                        .map((item) => (
                          <p key={item.id}>{item.note}</p>
                        ))}
                      <textarea
                        aria-label={`Ghi chú giao dịch ${payment.id}`}
                        maxLength={1000}
                        className="w-full rounded border p-2"
                        value={notes[payment.id] || ""}
                        onChange={(event) =>
                          setNotes((current) => ({ ...current, [payment.id]: event.target.value }))
                        }
                      />
                      <Button
                        disabled={saving || !notes[payment.id]?.trim()}
                        onClick={() => review(payment.id)}
                      >
                        Lưu ghi chú
                      </Button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
            {!data.records.length && <p className="p-4">Chưa có giao dịch.</p>}
          </div>
          <div className="flex items-center gap-3">
            <Button variant="outline" disabled={page === 1} onClick={() => setPage(page - 1)}>
              Trước
            </Button>
            <span>Trang {page}</span>
            <Button variant="outline" disabled={data.records.length < 50} onClick={() => setPage(page + 1)}>
              Tiếp
            </Button>
          </div>
        </>
      )}
    </section>
  );
}

export default function PaymentsPage() {
  const [page, setPage] = useState(1);
  const resource = useRemote(() => listAdminPayments(page, PAGE_SIZE), [page]);
  const { data } = resource;
  const isAdmin = hasRole(["ADMIN"]);

  return (
    <main className="space-y-6">
      <PageHeader title="Thanh toán" description="Đối soát giao dịch đặt sân trong phạm vi quản lý">
        <Button variant="outline" onClick={resource.reload} disabled={resource.loading}>
          Cập nhật
        </Button>
      </PageHeader>
      <RemoteState resource={resource} />
      {data && (
        <>
          <section className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4" aria-label="Tổng hợp giao dịch thực">
            <StatCard label="Đã thu" value={formatVND(data.totalReceived)} icon={Wallet} />
            <StatCard label="Giao dịch thành công" value={String(data.successfulCount)} icon={Banknote} />
            <StatCard label="Đã hoàn tiền" value={formatVND(data.refundTotal)} icon={RotateCcw} />
            <StatCard label="Giao dịch thất bại" value={String(data.failedCount)} icon={AlertTriangle} />
          </section>
          <p className="text-sm text-muted-foreground">
            Số liệu tổng hợp dựa trên giao dịch thực. Giao dịch thử nghiệm được đánh dấu trong bảng.
          </p>
          <section className="grid min-w-0 gap-4 lg:grid-cols-3">
            <Card className="min-w-0 lg:col-span-2">
              <CardHeader>
                <CardTitle>Giao dịch gần đây</CardTitle>
                <CardDescription>{data.totalItems} giao dịch trong phạm vi quản lý</CardDescription>
              </CardHeader>
              <CardContent>
                {data.items.length ? (
                  <Table>
                    <TableHeader>
                      <TableRow>
                        <TableHead>Mã giao dịch</TableHead>
                        <TableHead>Mã đặt sân</TableHead>
                        <TableHead>Khách</TableHead>
                        <TableHead>Phương thức</TableHead>
                        <TableHead className="text-right">Số tiền</TableHead>
                        <TableHead>Trạng thái</TableHead>
                        <TableHead>Đối soát / Hoàn tiền</TableHead>
                        <TableHead>Thời điểm thanh toán</TableHead>
                      </TableRow>
                    </TableHeader>
                    <TableBody>
                      {data.items.map((payment) => {
                        const meta = paymentStatusMeta[payment.status.toLowerCase()];
                        return (
                          <TableRow key={payment.id}>
                            <TableCell className="font-mono">
                              {payment.orderCode || "#" + payment.id}
                            </TableCell>
                            <TableCell className="font-mono">
                              {payment.bookingCode || "#" + payment.bookingId}
                            </TableCell>
                            <TableCell>{payment.customerName || "—"}</TableCell>
                            <TableCell>{methodNames[payment.method] || payment.method}</TableCell>
                            <TableCell className="text-right font-mono">
                              {formatVND(
                                payment.receivedAmount > 0 ? payment.receivedAmount : payment.amount
                              )}
                            </TableCell>
                            <TableCell>
                              <StatusBadge tone={meta?.tone || "neutral"}>
                                {meta?.label || payment.status}
                              </StatusBadge>
                              {(payment.isMock || payment.isDemo) && (
                                <span className="block text-xs text-muted-foreground">Thử nghiệm</span>
                              )}
                            </TableCell>
                            <TableCell>
                              {payment.reconciliationReason && (
                                <span className="block font-mono text-xs text-amber-700 dark:text-amber-300">
                                  {payment.reconciliationReason}
                                </span>
                              )}
                              {payment.bookingRefundStatus === "REFUND_PENDING" && (
                                <StatusBadge tone="warning">Chờ hoàn tiền</StatusBadge>
                              )}
                              {payment.bookingRefundStatus === "REFUNDED" && (
                                <StatusBadge tone="success">Đã hoàn tiền</StatusBadge>
                              )}
                              {!payment.reconciliationReason &&
                                !["REFUND_PENDING", "REFUNDED"].includes(payment.bookingRefundStatus) &&
                                "—"}
                            </TableCell>
                            <TableCell>
                              {payment.paidAt ? paidDate.format(new Date(payment.paidAt)) : "—"}
                            </TableCell>
                          </TableRow>
                        );
                      })}
                    </TableBody>
                  </Table>
                ) : (
                  <p role="status" className="text-sm text-muted-foreground">
                    Chưa có giao dịch trên trang này.
                  </p>
                )}
                {data.totalItems > PAGE_SIZE || page > 1 ? (
                  <nav className="mt-4 flex flex-wrap items-center gap-3" aria-label="Phân trang giao dịch">
                    <Button variant="outline" disabled={page === 1} onClick={() => setPage(page - 1)}>
                      Trang trước
                    </Button>
                    <span className="text-sm">Trang {page}</span>
                    <Button
                      variant="outline"
                      disabled={page * PAGE_SIZE >= data.totalItems}
                      onClick={() => setPage(page + 1)}
                    >
                      Trang sau
                    </Button>
                  </nav>
                ) : null}
              </CardContent>
            </Card>
            <Card>
              <CardHeader>
                <CardTitle>Phương thức thanh toán</CardTitle>
                <CardDescription>Số giao dịch thực theo phương thức</CardDescription>
              </CardHeader>
              <CardContent>
                {data.methods.length ? (
                  <ul className="divide-y">
                    {data.methods.map((method) => (
                      <li key={method.method} className="flex justify-between gap-3 py-2">
                        <span>{methodNames[method.method] || method.method}</span>
                        <strong>{method.count}</strong>
                      </li>
                    ))}
                  </ul>
                ) : (
                  <p className="text-sm text-muted-foreground">Chưa có giao dịch thực.</p>
                )}
              </CardContent>
            </Card>
          </section>
        </>
      )}
      {isAdmin && <PaymentReconciliation />}
    </main>
  );
}
