import { useState } from 'react';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';
import { Field, RemoteState, useRemote } from '@/components/shared/venue-api';
import { apiError, apiTime, timeText } from '@/services/venueService';
import { showToast } from '@/services/toast';
import { createTimeSlot, deactivateTimeSlot, getManagedTimeSlots, updateTimeSlot } from '@/services/timeSlotService';

const blank = { id: null, startTime: '', endTime: '' };

export function TimeSlotManager() {
  const resource = useRemote(getManagedTimeSlots);
  const [form, setForm] = useState(blank);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');
  const save = async (action) => {
    setSaving(true); setError('');
    try { await action(); setForm(blank); resource.reload(); showToast('Đã cập nhật khung giờ.', 'success'); }
    catch (failure) { setError(apiError(failure)); }
    finally { setSaving(false); }
  };
  const submit = event => {
    event.preventDefault();
    if (form.startTime >= form.endTime) { setError('Giờ bắt đầu phải trước giờ kết thúc.'); return; }
    const payload = { startTime: apiTime(form.startTime), endTime: apiTime(form.endTime), isActive: true };
    save(() => form.id ? updateTimeSlot(form.id, payload) : createTimeSlot(payload));
  };
  return <Card><CardHeader><CardTitle>Danh mục khung giờ dùng chung — Admin</CardTitle></CardHeader><CardContent className="space-y-4">
    <p className="text-sm text-muted-foreground">Khung giờ đã được dùng trong bảng giá hoặc booking được bảo vệ. Không sửa giờ cũ để làm thay đổi lịch đã ghi nhận.</p>
    <form onSubmit={submit}><fieldset disabled={saving} className="flex flex-wrap gap-3 items-end">
      <Field label="Bắt đầu (HH:mm)" required pattern="([01][0-9]|2[0-3]):[0-5][0-9]" value={form.startTime} onChange={value => setForm(current => ({ ...current, startTime: value }))} />
      <Field label="Kết thúc (HH:mm, tối đa 24:00)" required pattern="(([01][0-9]|2[0-3]):[0-5][0-9]|24:00)" value={form.endTime} onChange={value => setForm(current => ({ ...current, endTime: value }))} />
      <Button type="submit">{form.id ? 'Lưu thay đổi' : 'Thêm khung giờ'}</Button>{form.id && <Button type="button" variant="outline" onClick={() => setForm(blank)}>Hủy</Button>}
    </fieldset></form>
    {error && <p role="alert" className="text-destructive">{error}</p>}
    <RemoteState resource={resource} />
    <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">{resource.data?.map(slot => <div key={slot.id} className="rounded-lg border p-3 space-y-3">
      <p className={slot.isActive ? 'font-mono' : 'font-mono text-muted-foreground line-through'}>{timeText(slot.startTime)} - {timeText(slot.endTime)}</p>
      <div className="flex gap-2">{slot.isActive ? <><Button disabled={saving} variant="outline" onClick={() => setForm({ id: slot.id, startTime: timeText(slot.startTime), endTime: timeText(slot.endTime) })}>Sửa</Button><Button disabled={saving} variant="outline" onClick={() => save(() => deactivateTimeSlot(slot.id))}>Ngừng áp dụng</Button></>
        : <Button disabled={saving} variant="outline" onClick={() => save(() => updateTimeSlot(slot.id, { startTime: slot.startTime, endTime: slot.endTime, isActive: true }))}>Kích hoạt lại</Button>}</div>
    </div>)}</div>
    {resource.data && !resource.data.length && <p>Chưa có khung giờ.</p>}
  </CardContent></Card>;
}
