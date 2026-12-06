import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Card, CardContent } from '@/components/ui/card';
import { recurringApi } from '@/services/recurringBookingService';

export function RecurringBookingForm({ court, initialDate }) {
  const navigate = useNavigate();
  const [startDate, setStartDate] = useState(initialDate || new Date().toISOString().slice(0, 10));
  const [months, setMonths] = useState(1);
  const [weekdays, setWeekdays] = useState([]);
  const [timeSlotIds, setTimeSlotIds] = useState([]);
  const [contact, setContact] = useState('');
  const [quote, setQuote] = useState(null);
  const [error, setError] = useState('');
  const selection = { courtId: court.id, startDate, months: Number(months), weekdays, timeSlotIds };
  async function preview() { try { setError(''); setQuote(await recurringApi.quote(selection)); } catch (e) { setError(e.response?.data?.message || 'Không lấy được báo giá recurring.'); } }
  async function submit() { try { const request = await recurringApi.submit({ selection, contact, note: '' }); navigate('/my-bookings?recurringRequest=' + request.id); } catch (e) { setError(e.response?.data?.message || 'Không gửi được yêu cầu.'); } }
  return <Card><CardContent className="grid gap-4 p-5"><h2 className="text-xl font-bold">Đặt sân cố định</h2><p className="text-sm text-muted-foreground">{court.name} · chọn lịch lặp, sau đó gửi nhu cầu để chủ sân gửi đề nghị.</p>
    <label className="grid gap-1 text-sm">Ngày bắt đầu<Input type="date" value={startDate} onChange={e => setStartDate(e.target.value)} /></label>
    <label className="grid gap-1 text-sm">Số tháng<select className="h-10 rounded-md border bg-background px-3" value={months} onChange={e => setMonths(e.target.value)}><option value="1">1 tháng</option><option value="2">2 tháng</option><option value="3">3 tháng</option></select></label>
    <div className="grid gap-2 text-sm"><span>Ngày trong tuần</span><div className="flex flex-wrap gap-2">{['T2','T3','T4','T5','T6','T7','CN'].map((label, index) => <Button key={label} type="button" size="sm" variant={weekdays.includes(index + 1) ? 'default' : 'outline'} onClick={() => setWeekdays(current => current.includes(index + 1) ? current.filter(x => x !== index + 1) : [...current, index + 1])}>{label}</Button>)}</div></div>
    <label className="grid gap-1 text-sm">ID khung giờ <Input inputMode="numeric" placeholder="Ví dụ 1,2" value={timeSlotIds.join(',')} onChange={e => setTimeSlotIds(e.target.value.split(',').map(x => Number(x.trim())).filter(Number.isInteger))} /></label>
    <label className="grid gap-1 text-sm">Số điện thoại/Zalo<Input value={contact} onChange={e => setContact(e.target.value)} /></label>
    {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
    {quote && <div className="rounded-lg border bg-muted/30 p-3 text-sm">{quote.sessions.length} buổi · Tổng {Number(quote.totalAmount).toLocaleString('vi-VN')} ₫ · {quote.canConfirm ? 'Có thể gửi đề nghị' : 'Lịch chưa đủ điều kiện'}</div>}
    <div className="flex flex-wrap gap-2"><Button type="button" variant="outline" onClick={preview}>Kiểm tra lịch và giá</Button><Button type="button" disabled={!quote?.canConfirm || !contact} onClick={submit}>Gửi nhu cầu</Button></div>
  </CardContent></Card>;
}
