import { useRef, useState } from 'react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { apiError, formatVND } from '@/services/venueService';
import { openPlayLevelLabels as levels } from '@/services/open-play';
import { publishOpenPlay } from '@/services/openPlayService';

const startLabel = option => `${option.startsAt.slice(0, 10).split('-').reverse().join('/')} · ${option.startsAt.slice(11, 16)}–${option.endsAt.slice(11, 16)}`;

export default function OpenPlayPublishDialog({ option, onClose, onPublished }) {
  const [form, setForm] = useState({
    title: `Giao lưu ${option.sportName || 'thể thao'}`.slice(0, 100), capacity: Math.min(4, option.openPlayMaxCapacity),
    existingGroupSize: 1, level: 'ANY', joinDeadline: option.defaultJoinDeadline.slice(0, 16), feePerPersonVnd: 0, description: '',
  });
  const [pending, setPending] = useState(false);
  const [error, setError] = useState('');
  const submitting = useRef(false);
  const change = event => {
    const { name, value } = event.target;
    setForm(current => ({ ...current, [name]: value }));
  };
  const capacity = Number(form.capacity);
  const group = Number(form.existingGroupSize);
  const fee = Number(form.feePerPersonVnd);
  const deadline = Date.parse(`${form.joinDeadline}+07:00`);
  const starts = Date.parse(`${option.startsAt.slice(0, 19)}+07:00`);
  const valid = form.title.trim().length >= 3 && Number.isInteger(capacity) && capacity >= 2 &&
    capacity <= option.openPlayMaxCapacity && Number.isInteger(group) && group >= 1 && group <= capacity &&
    form.feePerPersonVnd !== '' && Number.isSafeInteger(fee) && fee >= 0 && fee * capacity <= option.totalAmount &&
    deadline > Date.now() && deadline <= starts;

  async function submit(event) {
    event.preventDefault();
    if (submitting.current) return;
    if (!valid) { setError('Kiểm tra tên kèo, số người, phí và hạn tham gia.'); return; }
    submitting.current = true;
    setPending(true);
    setError('');
    try {
      const session = await publishOpenPlay({
        ...form, title: form.title.trim(), bookingId: option.bookingId, capacity,
        existingGroupSize: group, feePerPersonVnd: fee,
      });
      onPublished(session);
    } catch (failure) {
      setError(apiError(failure));
    } finally {
      submitting.current = false;
      setPending(false);
    }
  }

  return <Dialog open onOpenChange={open => { if (!open && !submitting.current) onClose(); }}>
    <DialogContent className="max-h-[90dvh] overflow-y-auto sm:max-w-lg">
      <DialogHeader>
        <DialogTitle>Tìm thêm người</DialogTitle>
        <DialogDescription>{option.venueName} · {option.courtName} · {option.sportName}<br />
          {startLabel(option)} (giờ Việt Nam) · {formatVND(option.totalAmount)}
        </DialogDescription>
      </DialogHeader>
      <form onSubmit={submit} className="space-y-4">
        <fieldset disabled={pending} className="grid gap-3 sm:grid-cols-2">
          <label className="grid gap-1 text-sm sm:col-span-2">Tên buổi<Input name="title" required minLength={3} maxLength={100} value={form.title} onChange={change} /></label>
          <label className="grid gap-1 text-sm">Tổng số người<Input name="capacity" type="number" required min={2} max={option.openPlayMaxCapacity} value={form.capacity} onChange={change} /></label>
          <label className="grid gap-1 text-sm">Nhóm đã có, gồm chủ kèo<Input name="existingGroupSize" type="number" required min={1} max={capacity} value={form.existingGroupSize} onChange={change} /></label>
          <label className="grid gap-1 text-sm">Trình độ<select className="rounded-md border border-input bg-background px-2 py-2" name="level" value={form.level} onChange={change}>{Object.entries(levels).map(([value, label]) => <option key={value} value={value}>{label}</option>)}</select></label>
          <label className="grid gap-1 text-sm">Hạn tham gia (giờ Việt Nam)<Input name="joinDeadline" type="datetime-local" required max={option.startsAt.slice(0, 16)} value={form.joinDeadline} onChange={change} /></label>
          <label className="grid gap-1 text-sm sm:col-span-2">Phí mỗi người (VND, thu tại sân)
            <Input name="feePerPersonVnd" type="number" required min={0} max={capacity >= 2 ? Math.floor(option.totalAmount / capacity) : 0} value={form.feePerPersonVnd} onChange={change} />
          </label>
          <label className="grid gap-1 text-sm sm:col-span-2">Ghi chú<textarea className="rounded-md border border-input bg-background p-2" name="description" rows={3} maxLength={500} value={form.description} onChange={change} /></label>
        </fieldset>
        {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
        {!valid && capacity >= 2 && fee * capacity > option.totalAmount && <p className="text-sm text-destructive">Tổng phí của nhóm vượt tiền đặt sân.</p>}
        <div className="flex justify-end gap-2"><Button type="button" variant="outline" disabled={pending} onClick={onClose}>Hủy</Button>
          <Button type="submit" disabled={pending || !valid}>{pending ? 'Đang đăng…' : 'Đăng kèo'}</Button></div>
      </form>
    </DialogContent>
  </Dialog>;
}
