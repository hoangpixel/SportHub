import { useState } from 'react';
import { AlertTriangle, Banknote, RotateCcw, Wallet } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import { PageHeader, StatCard, StatusBadge, paymentStatusMeta } from '@/components/shared';
import { RemoteState, useRemote } from '@/components/shared/venue-api';
import { listAdminPayments } from '@/services/adminPaymentsService';
import { formatVND } from '@/services/venueService';

const PAGE_SIZE = 20;
const methodNames = { Cash: 'Tiền mặt', BankTransfer: 'Chuyển khoản', MoMo: 'MoMo', CreditCard: 'Thẻ tín dụng' };
const paidDate = new Intl.DateTimeFormat('vi-VN', { dateStyle: 'short', timeStyle: 'short', timeZone: 'Asia/Ho_Chi_Minh' });

export default function PaymentsPage() {
  const [page, setPage] = useState(1);
  const resource = useRemote(() => listAdminPayments(page, PAGE_SIZE), [page]);
  const { data } = resource;

  return <>
    <PageHeader title="Thanh toán" description="Đối soát giao dịch đặt sân trong phạm vi quản lý">
      <Button variant="outline" onClick={resource.reload} disabled={resource.loading}>Cập nhật</Button>
    </PageHeader>
    <RemoteState resource={resource} />
    {data && <>
      <section className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4" aria-label="Tổng hợp giao dịch thực">
        <StatCard label="Đã thu" value={formatVND(data.totalReceived)} icon={Wallet} />
        <StatCard label="Giao dịch thành công" value={String(data.successfulCount)} icon={Banknote} />
        <StatCard label="Đã hoàn tiền" value={formatVND(data.refundTotal)} icon={RotateCcw} />
        <StatCard label="Giao dịch thất bại" value={String(data.failedCount)} icon={AlertTriangle} />
      </section>
      <p className="text-sm text-muted-foreground">Số liệu tổng hợp dựa trên giao dịch thực. Giao dịch thử nghiệm được đánh dấu trong bảng.</p>
      <section className="grid min-w-0 gap-4 lg:grid-cols-3">
        <Card className="min-w-0 lg:col-span-2">
          <CardHeader>
            <CardTitle>Giao dịch gần đây</CardTitle>
            <CardDescription>{data.totalItems} giao dịch trong phạm vi quản lý</CardDescription>
          </CardHeader>
          <CardContent>
            {data.items.length ? <Table>
              <TableHeader><TableRow>
                <TableHead>Mã giao dịch</TableHead><TableHead>Mã đặt sân</TableHead><TableHead>Khách</TableHead>
                <TableHead>Phương thức</TableHead><TableHead className="text-right">Số tiền</TableHead>
                <TableHead>Trạng thái</TableHead><TableHead>Thời điểm thanh toán</TableHead>
              </TableRow></TableHeader>
              <TableBody>{data.items.map(payment => {
                const meta = paymentStatusMeta[payment.status.toLowerCase()];
                return <TableRow key={payment.id}>
                  <TableCell className="font-mono">{payment.orderCode || '#' + payment.id}</TableCell>
                  <TableCell className="font-mono">{payment.bookingCode || '#' + payment.bookingId}</TableCell>
                  <TableCell>{payment.customerName || '—'}</TableCell>
                  <TableCell>{methodNames[payment.method] || payment.method}</TableCell>
                  <TableCell className="text-right font-mono">{formatVND(payment.receivedAmount > 0 ? payment.receivedAmount : payment.amount)}</TableCell>
                  <TableCell><StatusBadge tone={meta?.tone || 'neutral'}>{meta?.label || payment.status}</StatusBadge>
                    {(payment.isMock || payment.isDemo) && <span className="block text-xs text-muted-foreground">Thử nghiệm</span>}
                  </TableCell>
                  <TableCell>{payment.paidAt ? paidDate.format(new Date(payment.paidAt)) : '—'}</TableCell>
                </TableRow>;
              })}</TableBody>
            </Table> : <p role="status" className="text-sm text-muted-foreground">Chưa có giao dịch trên trang này.</p>}
            {data.totalItems > PAGE_SIZE || page > 1 ? <nav className="mt-4 flex flex-wrap items-center gap-3" aria-label="Phân trang giao dịch">
              <Button variant="outline" disabled={page === 1} onClick={() => setPage(page - 1)}>Trang trước</Button>
              <span className="text-sm">Trang {page}</span>
              <Button variant="outline" disabled={page * PAGE_SIZE >= data.totalItems} onClick={() => setPage(page + 1)}>Trang sau</Button>
            </nav> : null}
          </CardContent>
        </Card>
        <Card>
          <CardHeader><CardTitle>Phương thức thanh toán</CardTitle><CardDescription>Số giao dịch thực theo phương thức</CardDescription></CardHeader>
          <CardContent>
            {data.methods.length ? <ul className="divide-y">{data.methods.map(method => <li key={method.method} className="flex justify-between gap-3 py-2">
              <span>{methodNames[method.method] || method.method}</span><strong>{method.count}</strong>
            </li>)}</ul> : <p className="text-sm text-muted-foreground">Chưa có giao dịch thực.</p>}
          </CardContent>
        </Card>
      </section>
    </>}
  </>;
}
