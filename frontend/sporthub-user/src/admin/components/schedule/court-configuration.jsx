import { useState } from 'react';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { RemoteState, selectClass, useRemote } from '@/components/shared/venue-api';
import { apiError, apiTime, timeText, getCourtPrices, getCourtSchedule, getTimeSlots, setCourtPrices, setCourtSchedule } from '@/services/venueService';
import { showToast } from '@/services/toast';

const days = ['Chủ nhật', 'Thứ hai', 'Thứ ba', 'Thứ tư', 'Thứ năm', 'Thứ sáu', 'Thứ bảy'];

export function CourtConfiguration({ courtId }) {
  const resource = useRemote(() => Promise.all([getCourtSchedule(courtId), getCourtPrices(courtId), getTimeSlots()]), [courtId]);
  if (!resource.data) return <RemoteState resource={resource} />;
  return <ConfigurationForm key={courtId} courtId={courtId} data={resource.data} />;
}

function ConfigurationForm({ courtId, data: [savedSchedule, savedPrices, slots] }) {
  const [schedule, setSchedule] = useState(() => [1, 2, 3, 4, 5, 6, 0].map(dayOfWeek => {
    const saved = savedSchedule.find(item => item.dayOfWeek === dayOfWeek);
    return { dayOfWeek, openTime: timeText(saved?.openTime) || '06:00', closeTime: timeText(saved?.closeTime) || '22:00', isClosed: saved?.isClosed ?? true };
  }));
  const [prices, setPrices] = useState(() => savedPrices.map(price => ({ ...price, dayOfWeek: price.dayOfWeek ?? '', effectiveFrom: price.effectiveFrom?.slice(0, 10) || '', effectiveTo: price.effectiveTo?.slice(0, 10) || '' })));
  const [saving, setSaving] = useState(false);
  const [priceFilter, setPriceFilter] = useState({ text: '', day: '', active: '', date: '' });
  const visiblePrices = prices.map((row, index) => ({ row, index })).filter(({ row }) => {
    const slot = slots.find(item => item.id === Number(row.timeSlotId));
    const text = `${timeText(slot?.startTime)} ${timeText(slot?.endTime)} ${row.price}`;
    return text.includes(priceFilter.text) && (!priceFilter.day || String(row.dayOfWeek) === (priceFilter.day === 'general' ? '' : priceFilter.day))
      && (!priceFilter.active || String(row.isActive) === priceFilter.active)
      && (!priceFilter.date || ((!row.effectiveFrom || row.effectiveFrom <= priceFilter.date) && (!row.effectiveTo || row.effectiveTo >= priceFilter.date)));
  });
  const filterPrices = (key, value) => setPriceFilter(current => ({ ...current, [key]: value }));
  const [error, setError] = useState('');
  const changeSchedule = (index, key, value) => setSchedule(rows => rows.map((row, position) => position === index ? { ...row, [key]: value } : row));
  const changePrice = (index, key, value) => setPrices(rows => rows.map((row, position) => position === index ? { ...row, [key]: value } : row));
  const save = async (event, kind) => {
    event.preventDefault(); setSaving(true); setError('');
    try {
      if (kind === 'prices' && prices.some(row => !row.timeSlotId || row.price === '' || !Number.isFinite(Number(row.price)) || Number(row.price) < 0))
        throw { response: { data: { message: 'Mọi dòng giá (kể cả dòng bị bộ lọc ẩn) phải có khung giờ và giá không âm.' } } };
      if (kind === 'schedule') await setCourtSchedule(courtId, schedule.map(row => ({ ...row, openTime: apiTime(row.openTime), closeTime: apiTime(row.closeTime) })));
      else await setCourtPrices(courtId, prices.map(row => ({ timeSlotId: Number(row.timeSlotId), dayOfWeek: row.dayOfWeek === '' ? null : Number(row.dayOfWeek), price: Number(row.price), effectiveFrom: row.effectiveFrom || null, effectiveTo: row.effectiveTo || null, isActive: row.isActive })));
      showToast('Đã lưu dữ liệu vào hệ thống.', 'success');
    } catch (failure) { setError(apiError(failure)); }
    finally { setSaving(false); }
  };
  return <div className="space-y-6">
    {error && <p role="alert" className="text-destructive">{error}</p>}
    <Card><CardHeader><CardTitle>Lịch hoạt động theo tuần</CardTitle></CardHeader><CardContent>
      <form onSubmit={event => save(event, 'schedule')} className="space-y-4"><fieldset disabled={saving} className="space-y-3">
        <p className="text-sm text-muted-foreground">Giờ theo Việt Nam. Dùng HH:mm, có thể nhập 24:00 cho giờ đóng cửa.</p>
        {schedule.map((row, index) => <div key={row.dayOfWeek} className="grid grid-cols-2 sm:grid-cols-4 gap-3 items-center">
          <span>{days[row.dayOfWeek]}</span>
          <label className="flex gap-2 items-center"><input type="checkbox" checked={!row.isClosed} onChange={event => changeSchedule(index, 'isClosed', !event.target.checked)} />Mở cửa</label>
          <Input aria-label={`Giờ mở ${days[row.dayOfWeek]}`} value={row.openTime} pattern="([01][0-9]|2[0-3]):[0-5][0-9]" required onChange={event => changeSchedule(index, 'openTime', event.target.value)} />
          <Input aria-label={`Giờ đóng ${days[row.dayOfWeek]}`} value={row.closeTime} pattern="(([01][0-9]|2[0-3]):[0-5][0-9]|24:00)" required onChange={event => changeSchedule(index, 'closeTime', event.target.value)} />
        </div>)}
        <Button type="submit">Lưu lịch hoạt động</Button>
      </fieldset></form>
    </CardContent></Card>
    <Card><CardHeader><CardTitle>Bảng giá theo khung giờ</CardTitle></CardHeader><CardContent>
      <form onSubmit={event => save(event, 'prices')} className="space-y-4"><fieldset disabled={saving} className="space-y-4">
        <p className="text-sm text-muted-foreground">Giá riêng theo thứ được ưu tiên hơn giá chung. Khung giờ chưa có giá hiệu lực không được mở đặt sân.</p>
        <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
          <label>Tìm giờ / giá<Input value={priceFilter.text} onChange={event => filterPrices('text', event.target.value)} /></label>
          <label>Thứ<select className={selectClass} value={priceFilter.day} onChange={event => filterPrices('day', event.target.value)}><option value="">Tất cả</option><option value="general">Giá chung</option>{days.map((day, index) => <option key={day} value={index}>{day}</option>)}</select></label>
          <label>Trạng thái<select className={selectClass} value={priceFilter.active} onChange={event => filterPrices('active', event.target.value)}><option value="">Tất cả</option><option value="true">Áp dụng</option><option value="false">Tắt</option></select></label>
          <label>Hiệu lực ngày<Input type="date" value={priceFilter.date} onChange={event => filterPrices('date', event.target.value)} /></label>
        </div>
        <p className="text-sm">Hiển thị {visiblePrices.length}/{prices.length} dòng. Lưu sẽ giữ cả những dòng đang ẩn bởi bộ lọc.</p>
        <Button type="button" variant="outline" onClick={() => setPriceFilter({ text: '', day: '', active: '', date: '' })}>Đặt lại bộ lọc giá</Button>
        {visiblePrices.map(({ row, index }) => <div key={index} className="grid gap-3 rounded-lg border p-4 sm:grid-cols-3">
          <label className="grid gap-1 text-sm">Khung giờ<select className={selectClass} value={row.timeSlotId} onChange={event => changePrice(index, 'timeSlotId', event.target.value)} required>
            <option value="">Chọn khung giờ</option>
            {!slots.some(slot => slot.id === Number(row.timeSlotId)) && row.timeSlotId && <option value={row.timeSlotId}>#{row.timeSlotId} (ngừng hoạt động)</option>}
            {slots.map(slot => <option key={slot.id} value={slot.id}>{timeText(slot.startTime)} - {timeText(slot.endTime)}</option>)}
          </select></label>
          <label className="grid gap-1 text-sm">Áp dụng<select className={selectClass} value={row.dayOfWeek} onChange={event => changePrice(index, 'dayOfWeek', event.target.value)}><option value="">Mọi ngày</option>{days.map((day, position) => <option key={day} value={position}>{day}</option>)}</select></label>
          <label className="grid gap-1 text-sm">Giá (đ)<Input type="number" min="0" max="9999999999" step="0.01" required value={row.price} onChange={event => changePrice(index, 'price', event.target.value)} /></label>
          <label className="grid gap-1 text-sm">Từ ngày<Input type="date" value={row.effectiveFrom} onChange={event => changePrice(index, 'effectiveFrom', event.target.value)} /></label>
          <label className="grid gap-1 text-sm">Đến ngày<Input type="date" value={row.effectiveTo} onChange={event => changePrice(index, 'effectiveTo', event.target.value)} /></label>
          <div className="flex items-center justify-between gap-3"><label className="flex gap-2"><input type="checkbox" checked={row.isActive} onChange={event => changePrice(index, 'isActive', event.target.checked)} />Áp dụng</label><Button type="button" variant="outline" onClick={() => setPrices(rows => rows.filter((_, position) => position !== index))}>Bỏ dòng</Button></div>
        </div>)}
        {!prices.length && <p>Chưa có bảng giá.</p>}
        <div className="flex flex-wrap gap-3"><Button type="button" variant="outline" disabled={!slots.length} onClick={() => setPrices(rows => [...rows, { timeSlotId: slots[0]?.id ?? '', dayOfWeek: '', price: '', effectiveFrom: '', effectiveTo: '', isActive: true }])}>Thêm giá</Button><Button type="submit">Lưu toàn bộ bảng giá</Button></div>
      </fieldset></form>
    </CardContent></Card>
  </div>;
}
