import { useEffect, useState } from 'react';
import { Plus, TicketPercent } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { PageHeader } from '@/components/shared';
import { listAdminVouchers, saveAdminVoucher, setVoucherActive, listVoucherUsages } from '@/services/voucherAdminService';
import { reviewError } from '@/services/reviewService';
import { hasPermission } from '@/services/authz';

const money = value => Number(value).toLocaleString('vi-VN') + 'đ';
const fresh = () => ({ code: '', discountType: 'PERCENT', discountValue: '20', minAmount: '0', expiryDate: '', usageLimit: '10', isActive: true });

export default function VouchersPage() {
  const [page, setPage] = useState({ items: [], total: 0 });
  const [skip, setSkip] = useState(0);
  const [form, setForm] = useState(null);
  const [editingId, setEditingId] = useState(null);
  const [usage, setUsage] = useState(null);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const canWrite = hasPermission(['MANAGE_VOUCHERS']);
  const load = () => listAdminVouchers(skip).then(setPage);
  useEffect(() => { let active = true; setError(''); listAdminVouchers(skip).then(data => { if (active) setPage(data); }).catch(failure => { if (active) setError(reviewError(failure)); }); return () => { active = false; }; }, [skip]);
  const act = async operation => { if (busy) return; setBusy(true); setError(''); try { await operation(); } catch (failure) { setError(reviewError(failure)); } finally { setBusy(false); } };
  const edit = voucher => { setEditingId(voucher?.id || null); setForm(voucher ? { ...voucher, expiryDate: voucher.expiryDate.slice(0, 16) } : fresh()); };
  const save = event => { event.preventDefault(); act(async () => { await saveAdminVoucher(editingId, { ...form, discountValue: Number(form.discountValue), minAmount: Number(form.minAmount), usageLimit: Number(form.usageLimit) }); setForm(null); await load(); }); };
  return <>
    <PageHeader title="Mã giảm giá" description="Dữ liệu thật · chỉ ghi lượt khi thanh toán SUCCESS · ngừng mã không xóa lịch sử">
      {canWrite && <Button onClick={() => edit(null)}><Plus className="size-4" /> Tạo voucher</Button>}
    </PageHeader>
    {error && <p role="alert" className="text-destructive mb-4">{error}</p>}
    {form && <Card className="mb-6"><CardHeader><CardTitle>{editingId ? 'Sửa voucher #' + editingId : 'Tạo voucher'}</CardTitle></CardHeader><CardContent>
      <form onSubmit={save} className="grid gap-4 sm:grid-cols-2">
        <label className="text-sm">Mã (3–50 ký tự)<Input required maxLength={50} value={form.code} onChange={event => setForm({ ...form, code: event.target.value })} /></label>
        <label className="text-sm">Loại giảm<select aria-label="Loại giảm" className="block w-full rounded-md border p-2 bg-background" value={form.discountType} onChange={event => setForm({ ...form, discountType: event.target.value })}><option value="PERCENT">Phần trăm</option><option value="FIXED_AMOUNT">Số tiền cố định</option></select></label>
        {[['discountValue', 'Giá trị giảm', '0.01', '0.01'], ['minAmount', 'Giá trị đơn tối thiểu', '0', '0.01'], ['usageLimit', 'Giới hạn lượt (0 = hết lượt)', '0', '1']].map(([key, label, min, step]) => <label className="text-sm" key={key}>{label}<Input type="number" required min={min} step={step} value={form[key]} onChange={event => setForm({ ...form, [key]: event.target.value })} /></label>)}
        <label className="text-sm">Hạn dùng (giờ Việt Nam)<Input type="datetime-local" required value={form.expiryDate} onChange={event => setForm({ ...form, expiryDate: event.target.value })} /></label>
        <p className="sm:col-span-2 text-sm text-muted-foreground">Sửa mã không đổi giá/voucher đã chốt trên booking. Quota không được thấp hơn lượt đã dùng. Không xóa voucher đã liên kết đơn.</p>
        <div className="flex gap-2"><Button disabled={busy}>Lưu voucher</Button><Button type="button" variant="outline" onClick={() => setForm(null)}>Đóng</Button></div>
      </form>
    </CardContent></Card>}
    <section className="grid gap-4 md:grid-cols-2 xl:grid-cols-3" aria-label="Danh sách voucher">
      {page.items.map(voucher => <Card key={voucher.id}><CardHeader><CardTitle className="font-mono flex gap-2"><TicketPercent className="size-5" />{voucher.code}</CardTitle></CardHeader><CardContent className="space-y-3 text-sm">
        <p>Giảm {voucher.discountType === 'PERCENT' ? voucher.discountValue + '%' : money(voucher.discountValue)} · tối thiểu {money(voucher.minAmount)}</p>
        <p>Đã dùng {voucher.used}/{voucher.usageLimit} · {voucher.isActive ? 'Đang áp dụng' : 'Đã ngừng'}</p>
        <p>Hạn: {voucher.expiryDate.replace('T', ' ')}</p>
        <div className="flex gap-2 flex-wrap">{canWrite && <><Button size="sm" variant="outline" onClick={() => edit(voucher)}>Sửa</Button><Button size="sm" variant="outline" disabled={busy} onClick={() => act(async () => { await setVoucherActive(voucher.id, !voucher.isActive); await load(); })}>{voucher.isActive ? 'Ngừng áp dụng' : 'Bật lại'}</Button></>}
        <Button size="sm" variant="ghost" onClick={() => act(async () => setUsage({ code: voucher.code, id: voucher.id, ...(await listVoucherUsages(voucher.id)) }))}>Lịch sử dùng</Button></div>
      </CardContent></Card>)}
    </section>
    {!page.items.length && <p className="py-4">Chưa có voucher trong trang dữ liệu này.</p>}
    <div className="flex items-center gap-3 my-4"><Button variant="outline" disabled={!skip || busy} onClick={() => setSkip(skip - 20)}>Trước</Button><span>{page.total} mã</span><Button variant="outline" disabled={skip + 20 >= page.total || busy} onClick={() => setSkip(skip + 20)}>Sau</Button></div>
    {usage && <Card><CardHeader><CardTitle>Lịch sử {usage.code} ({usage.total})</CardTitle></CardHeader><CardContent className="space-y-2 text-sm">
      {usage.items.map(item => <p key={item.id}>Booking #{item.bookingId} · khách #{item.userId} · giảm {money(item.discount)} · {item.usedAt.replace('T', ' ')}</p>)}
      {!usage.total && <p>Chưa ghi nhận lượt sử dụng.</p>}
      <div className="flex gap-2"><Button variant="outline" disabled={!usage.skip || busy} onClick={() => act(async () => setUsage({ ...usage, ...(await listVoucherUsages(usage.id, usage.skip - 20)) }))}>Trước</Button><Button variant="outline" disabled={usage.skip + 20 >= usage.total || busy} onClick={() => act(async () => setUsage({ ...usage, ...(await listVoucherUsages(usage.id, usage.skip + 20)) }))}>Sau</Button><Button variant="ghost" onClick={() => setUsage(null)}>Đóng lịch sử</Button></div>
    </CardContent></Card>}
  </>;
}
