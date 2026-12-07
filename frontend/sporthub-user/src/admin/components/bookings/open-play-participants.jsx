import OpenPlayUserCombobox from '@/components/shared/OpenPlayUserCombobox';
import { useEffect, useState } from 'react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { hasPermission } from '@/services/authz';
import {
  addOpenPlayGuest,
  addOpenPlayRegisteredUser,
  getOpenPlayParticipants,
  removeOpenPlayParticipant,
} from '@/services/openPlayService';

const errorMessage = (error) =>
  error.response?.data?.message || error.message || 'Không thể cập nhật participant.';

export function OpenPlayParticipants({ bookingId, hostId, onChanged, canAdd = true, canRemove = true }) {
  const allowed = hasPermission(['MANAGE_OPEN_PLAY_PARTICIPANTS']);
  const [participants, setParticipants] = useState([]);
  const [name, setName] = useState('');
  const [phone, setPhone] = useState('');
  const [user, setUser] = useState(null);
  const [removing, setRemoving] = useState(null);
  const [reason, setReason] = useState('');
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');
  const [revision, setRevision] = useState(0);

  useEffect(() => {
    if (!allowed) return;
    const controller = new AbortController();
    setLoading(true);
    getOpenPlayParticipants(bookingId, controller.signal)
      .then(setParticipants)
      .catch((failure) => {
        if (!controller.signal.aborted) setError(errorMessage(failure));
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });
    return () => controller.abort();
  }, [allowed, bookingId, revision]);

  if (!allowed) return null;
  const activeCount = participants.filter((participant) => participant.status === 'JOINED').length;

  async function submitGuest(event) {
    event.preventDefault();
    if (busy) return;
    setBusy(true);
    setError('');
    setNotice('');
    try {
      await addOpenPlayGuest(bookingId, { guestName: name.trim(), guestPhone: phone.trim() });
      setName('');
      setPhone('');
      setNotice('Đã thêm participant.');
      setRevision((value) => value + 1);
      onChanged?.();
    } catch (failure) {
      setError(errorMessage(failure));
    } finally {
      setBusy(false);
    }
  }

  async function remove(event) {
    event.preventDefault();
    if (busy || removing == null || !reason.trim()) return;
    setBusy(true);
    setError('');
    setNotice('');
    try {
      await removeOpenPlayParticipant(bookingId, removing, reason.trim());
      setRemoving(null);
      setReason('');
      setNotice('Đã hủy participant.');
      setRevision((value) => value + 1);
      onChanged?.();
    } catch (failure) {
      setError(errorMessage(failure));
    } finally {
      setBusy(false);
    }
  }

  async function submitRegisteredUser(event) {
    event.preventDefault();
    if (busy) return;
    const parsedUserId = Number(user?.id);
    if (!Number.isSafeInteger(parsedUserId) || parsedUserId <= 0) return;
    setBusy(true);
    setError('');
    setNotice('');
    try {
      await addOpenPlayRegisteredUser(bookingId, { userId: parsedUserId });
      setUser(null);
      setNotice('Đã thêm participant.');
      setRevision((value) => value + 1);
      onChanged?.();
    } catch (failure) {
      setError(errorMessage(failure));
    } finally {
      setBusy(false);
    }
  }

  return (
    <section className="grid gap-3 rounded-lg border p-3" aria-label="Quản lý participant Open Play">
      <div>
        <h3 className="font-semibold">Open Play · {activeCount} participant</h3>
        <p className="text-sm text-muted-foreground">
          Số điện thoại Guest chỉ hiển thị trong khu vực quản lý này.
        </p>
      </div>
      {loading && (
        <p role="status" className="text-sm">
          Đang tải participant…
        </p>
      )}
      {!loading && participants.length === 0 && (
        <p className="text-sm text-muted-foreground">Chưa có participant.</p>
      )}
      <ul className="grid gap-2">
        {participants.map((participant) => (
          <li
            key={participant.id}
            className="flex items-center justify-between gap-3 rounded-md bg-muted/40 p-2 text-sm"
          >
            <div className="min-w-0">
              <p className="truncate font-medium">
                {participant.name}{' '}
                <span className="text-xs text-muted-foreground">
                  {participant.type === 'GUEST' ? 'Guest' : 'Tài khoản'}
                </span>
              </p>
              {participant.type === 'GUEST' && participant.phone && (
                <p className="text-xs text-muted-foreground">{participant.phone}</p>
              )}
              {participant.removalReason && (
                <p className="break-words text-xs">Lý do gỡ: {participant.removalReason}</p>
              )}
              <p className="text-xs text-muted-foreground">
                {participant.status === 'JOINED' ? 'Đang tham gia' : 'Đã rời/hủy'}
              </p>
            </div>
            {canRemove && participant.status === 'JOINED' && (!hostId || participant.userId !== hostId) && (
              <Button
                type="button"
                size="sm"
                variant="outline"
                disabled={busy}
                onClick={() => {
                  setRemoving(participant.id);
                  setReason('');
                }}
              >
                Hủy
              </Button>
            )}
          </li>
        ))}
      </ul>
      {removing != null && canRemove && (
        <form className="grid gap-2" onSubmit={remove}>
          <Input
            aria-label="Lý do gỡ người"
            required
            maxLength={500}
            value={reason}
            onChange={(event) => setReason(event.target.value)}
          />
          <div className="flex gap-2">
            <Button type="button" variant="outline" disabled={busy} onClick={() => setRemoving(null)}>
              Quay lại
            </Button>
            <Button type="submit" disabled={busy || !reason.trim()}>
              Xác nhận gỡ
            </Button>
          </div>
        </form>
      )}
      {canAdd && (
        <>
          <form className="grid gap-2 sm:grid-cols-[1fr_1fr_auto]" onSubmit={submitGuest}>
            <Input
              aria-label="Tên Guest"
              placeholder="Họ tên Guest"
              value={name}
              onChange={(event) => setName(event.target.value)}
              required
              minLength={2}
              maxLength={150}
              disabled={busy}
            />
            <Input
              aria-label="Số điện thoại Guest"
              placeholder="Số điện thoại"
              value={phone}
              onChange={(event) => setPhone(event.target.value)}
              required
              minLength={8}
              maxLength={20}
              disabled={busy}
            />
            <Button type="submit" disabled={busy || !name.trim() || !phone.trim()}>
              Thêm Guest
            </Button>
          </form>
          <form className="grid gap-2 sm:grid-cols-[1fr_auto]" onSubmit={submitRegisteredUser}>
            <OpenPlayUserCombobox
              bookingId={bookingId}
              value={user}
              onChange={setUser}
              disabled={busy}
              excludeUserIds={participants
                .filter((row) => row.status === 'JOINED' && row.userId != null)
                .map((row) => row.userId)}
            />
            <Button type="submit" disabled={busy || !user?.id}>
              Thêm tài khoản
            </Button>
          </form>
        </>
      )}
      {error && (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}
      {notice && (
        <p role="status" className="text-sm text-emerald-700">
          {notice}
        </p>
      )}
    </section>
  );
}
