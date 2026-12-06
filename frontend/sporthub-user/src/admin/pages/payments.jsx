import { useEffect, useState } from 'react';
import axiosClient from '@/config/axiosClient';
import { PageHeader } from '@/components/shared';
import { hasRole } from '@/services/authz';
import { Button } from '@/components/ui/button';
const money = value => Number(value ?? 0).toLocaleString('vi-VN') + 'đ';
export default function PaymentsPage() {
  const [data, setData] = useState(null), [error, setError] = useState(''), [page, setPage] = useState(1);
  const [notes, setNotes] = useState({}), [saving, setSaving] = useState(false);
  const admin = hasRole(['ADMIN']);
  useEffect(() => {
    let active = true; setError(''); setData(null);
    axiosClient.get('/payments', { params: { page } }).then(result => { if (active) setData(result.data); })
      .catch(() => { if (active) setError('Không tải được giao dịch trong phạm vi quyền của bạn.'); });
    return () => { active = false; };
  }, [page]);
  async function review(id) {
    setSaving(true); setError('');
    try {
      await axiosClient.post(`/payments/${id}/review`, { note: notes[id] });
      const result = await axiosClient.get('/payments', { params: { page } });
      setData(result.data); setNotes(current => ({ ...current, [id]: '' }));
    } catch { setError('Chưa lưu được ghi chú đối soát.'); }
    finally { setSaving(false); }
  }
  return <main className="space-y-4">
    <PageHeader title="Thanh toán" description="Giao dịch payOS và doanh thu theo phạm vi được cấp quyền." />
    {error && <p role="alert">{error}</p>}
    {!data && !error && <p role="status">Đang tải giao dịch…</p>}
    {data && <>
      <section className="rounded-xl border bg-card p-4 space-y-2">
        <h2 className="font-bold">Doanh thu ghi nhận: {money(data.revenue)}</h2>
        <p className="text-sm text-muted-foreground">{data.note}</p>
        {admin && <p>payOS lịch sử chưa có phân bổ chủ sân: {money(data.legacyUnattributedRevenue)}</p>}
      </section>
      <div className="overflow-x-auto rounded-xl border"><table className="w-full text-sm text-left">
        <thead><tr><th className="p-3">Booking / payOS</th><th>Số tiền</th><th>Trạng thái</th><th>Phân bổ sân</th>{admin && <th>Đối soát</th>}</tr></thead>
        <tbody>{data.records.map(payment => <tr key={payment.id} className="border-t align-top">
          <td className="p-3">{payment.bookingCode || '#' + payment.bookingId}<br />{payment.orderCode}</td>
          <td>{money(payment.amount)}<br />Đã nhận: {money(payment.receivedAmount)}</td>
          <td>{payment.status}{payment.isDemo && ' · Demo'}<br />{payment.reconciliationReason}</td>
          <td>{data.allocations.filter(x => x.paymentId === payment.id).map(x => <p key={x.courtId}>Owner #{x.ownerId} · Venue #{x.venueId} · Court #{x.courtId}: {money(x.amount)}</p>)}</td>
          {admin && <td className="p-3 space-y-2">
            {(data.reviewNotes || []).filter(x => x.paymentId === payment.id).map(x => <p key={x.id}>{x.note}</p>)}
            <textarea aria-label={`Ghi chú giao dịch ${payment.id}`} maxLength={1000} className="w-full rounded border p-2" value={notes[payment.id] || ''} onChange={event => setNotes({ ...notes, [payment.id]: event.target.value })} />
            <Button disabled={saving || !notes[payment.id]?.trim()} onClick={() => review(payment.id)}>Lưu ghi chú</Button>
          </td>}
        </tr>)}</tbody>
      </table>{!data.records.length && <p className="p-4">Chưa có giao dịch.</p>}</div>
      <div className="flex gap-3 items-center"><Button disabled={page === 1} onClick={() => setPage(page - 1)}>Trước</Button><span>Trang {page}</span><Button disabled={data.records.length < 50} onClick={() => setPage(page + 1)}>Tiếp</Button></div>
    </>}
  </main>;
}
