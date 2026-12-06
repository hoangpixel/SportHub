import { useEffect, useState } from 'react';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { recurringApi } from '@/services/recurringBookingService';
import { GroupSessions } from '@/components/shared/recurring-group-sessions';

const statusLabels = { REQUESTED: 'Mới gửi', OFFERED: 'Đã gửi đề nghị', ACCEPTED: 'Đã đồng ý', REJECTED: 'Đã từ chối', EXPIRED: 'Đã hết hạn' };
function localInput(value) {
  const date = new Date(value);
  return new Date(date.getTime() - date.getTimezoneOffset() * 60000).toISOString().slice(0, 16);
}
const parseIds = value => value.split(',').map(item => Number(item.trim())).filter(Number.isInteger).filter(item => item > 0);
const parseWeekdays = value => parseIds(value).filter(item => item <= 7);
const money = value => Number(value ?? 0).toLocaleString('vi-VN') + '₫';

function makeForm(view) {
  const selection = view.offeredSelection || view.requestedSelection;
  const expiry = view.status === 'REQUESTED' ? Math.min(new Date(view.expiresAt).getTime(), Date.now() + 86400000) : view.expiresAt;
  return { ...selection, weekdays: selection.weekdays.join(','), timeSlotIds: selection.timeSlotIds.join(','), discountPercent: view.offeredQuote?.discountPercent ?? view.suggestedDiscount, expiresAt: localInput(expiry), note: view.offerNote || '' };
}

export function RecurringRequestInbox() {
  const [status, setStatus] = useState('REQUESTED');
  const [skip, setSkip] = useState(0);
  const [page, setPage] = useState(null);
  const [selected, setSelected] = useState(null);
  const [form, setForm] = useState(null);
  const [showGroup, setShowGroup] = useState(false);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);

  const load = () => recurringApi.owner(skip, 10, status || undefined).then(setPage).catch(failure => setError(failure.response?.data?.message || 'Không tải được inbox recurring.'));
  useEffect(() => {
    let active = true;
    setPage(null); setSelected(null); setForm(null); setShowGroup(false); setError('');
    recurringApi.owner(skip, 10, status || undefined).then(value => { if (active) setPage(value); })
      .catch(failure => { if (active) setError(failure.response?.data?.message || 'Không tải được yêu cầu đặt sân cố định.'); });
    return () => { active = false; };
  }, [skip, status]);

  async function open(item) {
    setBusy(true); setShowGroup(false); setError('');
    try { const view = await recurringApi.request(item.id); setSelected(view); setForm(makeForm(view)); }
    catch (failure) { setError(failure.response?.data?.message || 'Không tải được chi tiết yêu cầu.'); }
    finally { setBusy(false); }
  }

  async function offer() {
    if (!selected || !form || busy) return;
    setBusy(true); setError('');
    try {
      const selection = { courtId: form.courtId, startDate: form.startDate, months: Number(form.months), weekdays: parseWeekdays(form.weekdays), timeSlotIds: parseIds(form.timeSlotIds), excludedDates: form.excludedDates, replacements: form.replacements };
      const discountPercent = Number(form.discountPercent);
      const quote = await recurringApi.quote(selection, discountPercent);
      const next = await recurringApi.offer(selected.id, { selection, discountPercent, expiresAt: new Date(form.expiresAt).toISOString(), note: form.note || null, version: selected.offerVersion, revision: quote.revision });
      setSelected(next); setForm(makeForm(next)); await load();
    } catch (failure) { setError(failure.response?.data?.message || 'Không thể gửi đề nghị.'); }
    finally { setBusy(false); }
  }

  async function reject() {
    if (!selected || busy) return;
    const reason = form?.note?.trim();
    if (!reason) { setError('Nhập lý do từ chối trước khi gửi.'); return; }
    setBusy(true); setError('');
    try { const next = await recurringApi.ownerReject(selected.id, selected.offerVersion, reason); setSelected(next); setForm(makeForm(next)); await load(); }
    catch (failure) { setError(failure.response?.data?.message || 'Không thể từ chối yêu cầu.'); }
    finally { setBusy(false); }
  }

  return <Card className="mt-6"><CardHeader><div className="flex flex-wrap items-center justify-between gap-3"><CardTitle>Yêu cầu đặt sân cố định</CardTitle><select className="h-9 rounded-md border bg-background px-3 text-sm" aria-label="Trạng thái yêu cầu" value={status} disabled={busy} onChange={event => { setSkip(0); setStatus(event.target.value); }}><option value="REQUESTED">Mới gửi</option><option value="OFFERED">Đã gửi đề nghị</option><option value="ACCEPTED">Đã đồng ý</option><option value="REJECTED">Đã từ chối</option><option value="EXPIRED">Đã hết hạn</option><option value="">Tất cả</option></select></div></CardHeader>
    <CardContent className="space-y-4">
      {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
      {!page && !error && <p role="status">Đang tải yêu cầu…</p>}
      {page && !page.items.length && <p className="text-sm text-muted-foreground">Không có yêu cầu phù hợp.</p>}
      <div className="grid gap-3 lg:grid-cols-[minmax(0,0.9fr)_minmax(0,1.1fr)]">
        <div className="space-y-2">{page?.items.map(item => <button key={item.id} type="button" disabled={busy} onClick={() => open(item)} className={'w-full rounded-xl border p-3 text-left ' + (selected?.id === item.id ? 'border-primary bg-primary/5' : 'hover:bg-muted/50')}><div className="flex justify-between gap-2"><strong>{item.courtName}</strong><span className="text-xs font-semibold">{statusLabels[item.status] || item.status}</span></div><p className="mt-1 text-xs text-muted-foreground">{item.venueName} · {item.customer}</p><p className="mt-1 text-sm">{money(item.offeredTotalAmount ?? item.requestedTotalAmount)} · hết hạn {new Date(item.expiresAt).toLocaleString('vi-VN')}</p></button>)}</div>
        {selected && form && <div className="space-y-3 rounded-xl border p-4"><div><h3 className="font-bold">{selected.courtName}</h3><p className="text-sm text-muted-foreground">Khách hàng {selected.customer} · {selected.contact}</p><p className="text-sm">{selected.note || 'Không có ghi chú.'}</p></div><div className="grid gap-3 sm:grid-cols-2"><label className="grid gap-1 text-sm">Ngày bắt đầu<Input type="date" value={String(form.startDate).slice(0, 10)} disabled={busy} onChange={event => setForm({ ...form, startDate: event.target.value })} /></label><label className="grid gap-1 text-sm">Số tháng<Input type="number" min="1" max="3" value={form.months} disabled={busy} onChange={event => setForm({ ...form, months: event.target.value })} /></label><label className="grid gap-1 text-sm">Ngày trong tuần<Input value={form.weekdays} disabled={busy} onChange={event => setForm({ ...form, weekdays: event.target.value })} /></label><label className="grid gap-1 text-sm">ID khung giờ<Input value={form.timeSlotIds} disabled={busy} onChange={event => setForm({ ...form, timeSlotIds: event.target.value })} /></label><label className="grid gap-1 text-sm">Mức giảm (%)<Input type="number" min="0" max="100" value={form.discountPercent} disabled={busy} onChange={event => setForm({ ...form, discountPercent: event.target.value })} /></label><label className="grid gap-1 text-sm">Hạn đề nghị<Input type="datetime-local" value={form.expiresAt} disabled={busy} onChange={event => setForm({ ...form, expiresAt: event.target.value })} /></label></div><label className="grid gap-1 text-sm">Ghi chú hoặc lý do từ chối<Input value={form.note} disabled={busy} onChange={event => setForm({ ...form, note: event.target.value })} /></label>{selected.status === 'REQUESTED' || selected.status === 'OFFERED' ? <div className="flex flex-wrap gap-2"><Button disabled={busy} onClick={offer}>Gửi đề nghị</Button><Button disabled={busy} variant="outline" onClick={reject}>Từ chối</Button></div> : null}{selected.bookingGroupId && <Button variant="outline" onClick={() => setShowGroup(value => !value)}>{showGroup ? "Ẩn các buổi" : "Xem các buổi"}</Button>}{showGroup && <GroupSessions key={selected.bookingGroupId} groupId={selected.bookingGroupId} />}</div>}
      </div>
      {page && (skip > 0 || page.total > page.take) && <div className="flex gap-2"><Button variant="outline" disabled={skip === 0 || busy} onClick={() => setSkip(Math.max(0, skip - page.take))}>Trước</Button><span className="self-center text-sm text-muted-foreground">Trang {Math.floor(skip / page.take) + 1}</span><Button variant="outline" disabled={skip + page.take >= page.total || busy} onClick={() => setSkip(skip + page.take)}>Sau</Button></div>}
    </CardContent></Card>;
}
