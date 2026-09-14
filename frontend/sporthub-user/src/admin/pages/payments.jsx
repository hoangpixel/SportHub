import { AlertTriangle, Banknote, Download, RotateCcw, Wallet } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import { Switch } from '@/components/ui/switch';
import { PageHeader, StatCard, StatusBadge, paymentStatusMeta } from '@/components/shared';
import { bookings, findUser, formatVND, paymentMethods, payments } from '@/services/mock-data';
export default function PaymentsPage() {
    const success = payments.filter((p) => p.status === 'success');
    const total = success.reduce((s, p) => s + p.amount, 0);
    const refunded = payments.filter((p) => p.status === 'refunded').reduce((s, p) => s + p.amount, 0);
    const failed = payments.filter((p) => p.status === 'failed').length;
    return (<>
      <PageHeader title="Thanh toán" description="Bảng payments · payment_methods">
        <Button variant="outline" className="bg-card">
          <Download className="size-4"/> Xuất đối soát
        </Button>
      </PageHeader>

      <section className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard label="Đã thu (7 ngày)" value={formatVND(total)} delta={9.7} icon={Wallet}/>
        <StatCard label="Giao dịch thành công" value={String(success.length)} hint={`${payments.length} giao dịch tổng`} icon={Banknote}/>
        <StatCard label="Đã hoàn tiền" value={formatVND(refunded)} hint="1 giao dịch" icon={RotateCcw}/>
        <StatCard label="Thất bại" value={String(failed)} hint="Cần liên hệ khách" icon={AlertTriangle}/>
      </section>

      <section className="grid gap-4 lg:grid-cols-3">
        <Card className="lg:col-span-2">
          <CardHeader>
            <CardTitle>Giao dịch gần đây</CardTitle>
            <CardDescription>Đối soát theo mã tham chiếu cổng thanh toán</CardDescription>
          </CardHeader>
          <CardContent className="p-0">
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead className="pl-4">Mã GD</TableHead>
                  <TableHead>Phiếu đặt</TableHead>
                  <TableHead>Khách</TableHead>
                  <TableHead>Phương thức</TableHead>
                  <TableHead className="text-right">Số tiền</TableHead>
                  <TableHead>Trạng thái</TableHead>
                  <TableHead className="pr-4 text-right">Thời gian</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {payments.map((p) => {
            const b = bookings.find((x) => x.id === p.bookingId);
            const u = b ? findUser(b.userId) : undefined;
            const m = paymentMethods.find((x) => x.id === p.methodId);
            const meta = paymentStatusMeta[p.status];
            return (<TableRow key={p.id}>
                      <TableCell className="pl-4">
                        <div className="flex flex-col font-mono leading-tight">
                          <span className="font-semibold">{p.id}</span>
                          <span className="text-[11px] text-muted-foreground">{p.txnRef}</span>
                        </div>
                      </TableCell>
                      <TableCell className="font-mono">{p.bookingId}</TableCell>
                      <TableCell>{u?.fullName}</TableCell>
                      <TableCell>{m?.name}</TableCell>
                      <TableCell className="text-right font-mono font-semibold">{formatVND(p.amount)}</TableCell>
                      <TableCell>
                        <StatusBadge tone={meta.tone}>{meta.label}</StatusBadge>
                      </TableCell>
                      <TableCell className="pr-4 text-right font-mono text-xs text-muted-foreground">{p.paidAt}</TableCell>
                    </TableRow>);
        })}
              </TableBody>
            </Table>
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>Phương thức thanh toán</CardTitle>
            <CardDescription>Tỷ trọng giao dịch 30 ngày</CardDescription>
          </CardHeader>
          <CardContent className="flex flex-col gap-4">
            <div className="flex h-3 w-full overflow-hidden rounded-full bg-muted" aria-hidden="true">
              {paymentMethods
            .filter((m) => m.share > 0)
            .map((m, i) => (<span key={m.id} style={{ width: `${m.share}%`, backgroundColor: `var(--chart-${i + 1})` }}/>))}
            </div>
            <ul className="flex flex-col divide-y">
              {paymentMethods.map((m, i) => (<li key={m.id} className="flex items-center gap-3 py-2.5 first:pt-0 last:pb-0">
                  <span className="size-2.5 rounded-sm" style={{ backgroundColor: m.share > 0 ? `var(--chart-${i + 1})` : 'var(--border)' }}/>
                  <div className="flex flex-1 flex-col leading-tight">
                    <span className="text-sm font-medium">{m.name}</span>
                    <span className="font-mono text-[11px] text-muted-foreground">{m.code}</span>
                  </div>
                  <span className="font-mono text-sm font-semibold">{m.share}%</span>
                  <Switch defaultChecked={m.active} aria-label={`Bật ${m.name}`}/>
                </li>))}
            </ul>
          </CardContent>
        </Card>
      </section>
    </>);
}
