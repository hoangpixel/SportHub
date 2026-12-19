import { Select2 } from '@/components/ui/select2';
import { useRef, useState } from 'react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { openPlayLevelLabels } from '@/services/open-play';
import { updateOpenPlay } from '@/services/openPlayService';
import { apiError } from '@/services/venueService';

export default function OpenPlayEditDialog({ session, onClose, onSaved, onConflict }) {
  const [form, setForm] = useState(() => ({
    title: session.title,
    description: session.description ?? '',
    level:
      Object.keys(openPlayLevelLabels).find((code) => openPlayLevelLabels[code] === session.level) ?? 'ANY',
    capacity: session.maxPlayers,
    joinDeadline: session.joinDeadline.slice(0, 16),
    feePerPersonVnd: session.feePerPersonVnd ?? '',
  }));
  const [pending, setPending] = useState(false);
  const [error, setError] = useState('');
  const submitting = useRef(false);
  const { maxCapacity, feeLocked } = session.editOptions;
  const minimum = Math.max(2, session.minPlayers, session.participantCount);
  const capacity = Number(form.capacity);
  const originalDeadline = session.joinDeadline.slice(0, 16);
  const start = session.startsAt.slice(0, 16);
  const latestAllowedDeadline = (() => {
    const startMs = Date.parse(`${start}:00+07:00`);
    if (!Number.isFinite(startMs)) return start;
    const latest = new Date(startMs - 3600000);
    const parts = new Intl.DateTimeFormat('en-CA', {
      timeZone: 'Asia/Ho_Chi_Minh',
      year: 'numeric',
      month: '2-digit',
      day: '2-digit',
      hour: '2-digit',
      minute: '2-digit',
      hour12: false,
    }).formatToParts(latest);
    const get = (type) => parts.find((p) => p.type === type)?.value || '00';
    return `${get('year')}-${get('month')}-${get('day')}T${get('hour')}:${get('minute')}`;
  })();
  const date = start.slice(0, 10).split('-').reverse().join('/');
  const currentFee = feeLocked ? (session.feePerPersonVnd ?? '') : form.feePerPersonVnd;

  function change(event) {
    const { name, value } = event.target;
    setForm((current) => ({ ...current, [name]: value }));
  }

  async function submit(event) {
    event.preventDefault();
    if (submitting.current) return;
    const title = form.title.trim();
    const unchangedDeadline = form.joinDeadline === originalDeadline;
    const deadline = unchangedDeadline ? session.joinDeadline : form.joinDeadline;
    if (title.length < 3 || !Number.isInteger(capacity) || capacity < minimum || capacity > maxCapacity) {
      setError('Kiểm tra tên kèo và số người tối đa.');
      return;
    }
    const deadlineMs = Date.parse(`${deadline.slice(0, 16)}:00+07:00`);
    const latestMs = Date.parse(`${latestAllowedDeadline}:00+07:00`);
    if (!Number.isFinite(deadlineMs) || deadlineMs <= Date.now()) {
      setError('Hạn tham gia phải ở thời điểm trong tương lai.');
      return;
    }
    if (Number.isFinite(latestMs) && deadlineMs > latestMs) {
      setError('Hạn tham gia phải trước giờ bắt đầu ít nhất 1 tiếng.');
      return;
    }
    submitting.current = true;
    setPending(true);
    setError('');
    try {
      const fee = !feeLocked && currentFee !== '' ? Number(currentFee) : undefined;
      const updated = await updateOpenPlay(session.id, {
        title,
        description: form.description.trim(),
        level: form.level,
        capacity,
        joinDeadline: deadline,
        feePerPersonVnd: fee,
      });
      onSaved(updated);
    } catch (failure) {
      setError(apiError(failure));
      if (failure.response?.status === 409) onConflict();
    } finally {
      submitting.current = false;
      setPending(false);
    }
  }

  return (
    <Dialog
      open
      onOpenChange={(open) => {
        if (!open && !submitting.current) onClose();
      }}
    >
      <DialogContent className="max-h-[90dvh] overflow-y-auto sm:max-w-lg">
        <DialogHeader>
          <DialogTitle>Chỉnh sửa kèo</DialogTitle>
          <DialogDescription>
            {session.venue.name} · {session.court.name}
            <br />
            {date} · {start.slice(11)}–{session.endsAt.slice(11, 16)} (giờ Việt Nam)
          </DialogDescription>
        </DialogHeader>
        <form onSubmit={submit} className="space-y-4">
          <fieldset disabled={pending} className="grid gap-3 sm:grid-cols-2">
            <label className="grid gap-1 text-sm sm:col-span-2">
              Tên kèo
              <Input
                name="title"
                required
                minLength={3}
                maxLength={100}
                value={form.title}
                onChange={change}
              />
            </label>
            <label className="grid gap-1 text-sm">
              Trình độ
              <Select2
                className="rounded-md border border-input bg-background px-2 py-2"
                name="level"
                value={form.level}
                onChange={change}
              >
                {Object.entries(openPlayLevelLabels).map(([code, label]) => (
                  <option key={code} value={code}>
                    {label}
                  </option>
                ))}
              </Select2>
            </label>
            <label className="grid gap-1 text-sm">
              Số người tối đa
              <Input
                name="capacity"
                type="number"
                required
                min={minimum}
                max={maxCapacity}
                value={form.capacity}
                onChange={change}
              />
              <span className="text-xs text-muted-foreground">Đã giữ {session.participantCount} chỗ</span>
            </label>
            <label className="grid gap-1 text-sm">
              Hạn tham gia (trước giờ chơi ≥ 1 tiếng · UTC+7)
              <Input
                name="joinDeadline"
                type="datetime-local"
                required
                max={latestAllowedDeadline}
                value={form.joinDeadline}
                onChange={change}
              />
            </label>
            <label className="grid gap-1 text-sm">
              Phí mỗi người (VND)
              <Input
                name="feePerPersonVnd"
                type="number"
                min={0}
                max={9999999999}
                disabled={feeLocked}
                required={session.feePerPersonVnd != null}
                value={currentFee}
                onChange={change}
                placeholder="Phí ước tính"
              />
              {feeLocked && <span className="text-xs text-muted-foreground">Đã có người đăng ký.</span>}
            </label>
            <label className="grid gap-1 text-sm sm:col-span-2">
              Mô tả
              <textarea
                className="rounded-md border border-input bg-background p-2"
                name="description"
                rows={3}
                maxLength={500}
                value={form.description}
                onChange={change}
              />
            </label>
          </fieldset>
          {error && (
            <p role="alert" className="text-sm text-destructive">
              {error}
            </p>
          )}
          <div className="flex justify-end gap-2">
            <Button type="button" variant="outline" disabled={pending} onClick={onClose}>
              Hủy
            </Button>
            <Button type="submit" disabled={pending}>
              {pending ? 'Đang lưu…' : 'Lưu thay đổi'}
            </Button>
          </div>
        </form>
      </DialogContent>
    </Dialog>
  );
}
