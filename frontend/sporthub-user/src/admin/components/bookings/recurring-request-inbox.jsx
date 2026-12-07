import { Select2 } from '@/components/ui/select2';
import { useEffect, useRef, useState } from 'react';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { recurringApi } from '@/services/recurringBookingService';
import { GroupSessions } from '@/components/shared/recurring-group-sessions';
import {
  recurringDate,
  recurringDateTime,
  recurringSlots,
  recurringWeekdays,
} from '@/services/recurring-selection.mjs';
import { getCourt } from '@/services/venueService';
import { RecurringOfferEditor } from './recurring-offer-editor';

const statusLabels = {
  REQUESTED: 'Mới gửi',
  OFFERED: 'Đã gửi đề nghị',
  ACCEPTED: 'Đã đồng ý',
  REJECTED: 'Đã từ chối',
  EXPIRED: 'Đã hết hạn',
};
const money = (value) => Number(value ?? 0).toLocaleString('vi-VN') + '₫';

export function RecurringRequestInbox({ scope = 'owner' }) {
  const listRequests = scope === 'admin' ? recurringApi.admin : recurringApi.owner;
  const [revision, setRevision] = useState(0);
  const [slots, setSlots] = useState([]);
  const lock = useRef(false),
    generation = useRef(0);
  const [status, setStatus] = useState('REQUESTED');
  const [skip, setSkip] = useState(0);
  const [page, setPage] = useState(null);
  const [selected, setSelected] = useState(null);
  const [reason, setReason] = useState('');
  const [showGroup, setShowGroup] = useState(false);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const [editing, setEditing] = useState(false);

  const [notice, setNotice] = useState('');
  useEffect(() => {
    let active = true;
    generation.current += 1;
    setPage(null);
    setSelected(null);
    setReason('');
    setEditing(false);
    setShowGroup(false);
    setError('');
    setNotice('');
    listRequests(skip, 10, status || undefined)
      .then((value) => {
        if (active) setPage(value);
      })
      .catch((failure) => {
        if (active) setError(failure.response?.data?.message || 'Không tải được yêu cầu đặt sân cố định.');
      });
    return () => {
      active = false;
      generation.current += 1;
    };
  }, [skip, status, scope, revision]);
  useEffect(() => {
    let active = true;
    setSlots([]);
    if (selected?.courtId)
      getCourt(selected.courtId)
        .then((court) => {
          if (active) setSlots(recurringSlots(court) || []);
        })
        .catch(() => {});
    return () => {
      active = false;
    };
  }, [selected?.courtId]);

  async function open(item) {
    if (lock.current || editing) return;
    const current = generation.current;
    lock.current = true;
    setBusy(true);
    setSelected(null);
    setReason('');
    setShowGroup(false);
    setError('');
    setNotice('');
    try {
      const view = await recurringApi.request(item.id);
      if (current === generation.current) setSelected(view);
    } catch (failure) {
      if (current === generation.current)
        setError(failure.response?.data?.message || 'Không tải được chi tiết yêu cầu.');
    } finally {
      lock.current = false;
      if (current === generation.current) setBusy(false);
    }
  }

  async function decide(approve) {
    if (
      !selected ||
      editing ||
      lock.current ||
      (approve ? selected.status !== 'REQUESTED' : !['REQUESTED', 'OFFERED'].includes(selected.status))
    )
      return;
    if (!approve && !reason.trim()) {
      setError('Nhập lý do từ chối trước khi gửi.');
      return;
    }
    const current = generation.current;
    lock.current = true;
    setBusy(true);
    setError('');
    setNotice('');
    try {
      const next = approve
        ? await recurringApi.approve(selected.id, selected.offerVersion)
        : await recurringApi.managerReject(selected.id, selected.offerVersion, reason.trim());
      if (current !== generation.current) return;
      setSelected(next);
      setReason('');
      setShowGroup(Boolean(next.bookingGroupId));
      setNotice(
        approve
          ? 'Đã đồng ý yêu cầu. Khách có tối đa 24 giờ để thanh toán, chậm nhất trước buổi đầu 48 giờ. Xem hạn cụ thể trong nhóm đặt sân.'
          : 'Đã từ chối yêu cầu.'
      );
      try {
        const updated = await listRequests(skip, 10, status || undefined);
        if (current === generation.current) setPage(updated);
      } catch {
        if (current === generation.current)
          setNotice((value) => value + ' Chưa tải lại được danh sách, hãy bấm Làm mới yêu cầu.');
      }
    } catch (failure) {
      if (current === generation.current)
        setError(
          failure.response?.data?.message ||
            'Chưa xác nhận được kết quả. Hãy làm mới yêu cầu để kiểm tra trước khi thao tác lại.'
        );
    } finally {
      lock.current = false;
      if (current === generation.current) setBusy(false);
    }
  }

  return (
    <Card>
      <CardHeader>
        <div className="flex flex-wrap items-center justify-between gap-3">
          <CardTitle>Yêu cầu đặt sân cố định</CardTitle>
          <Select2
            className="h-9 rounded-md border bg-background px-3 text-sm"
            aria-label="Trạng thái yêu cầu"
            value={status}
            disabled={busy || editing}
            onChange={(event) => {
              setSkip(0);
              setStatus(event.target.value);
            }}
          >
            <option value="REQUESTED">Mới gửi</option>
            <option value="OFFERED">Đã gửi đề nghị</option>
            <option value="ACCEPTED">Đã đồng ý</option>
            <option value="REJECTED">Đã từ chối</option>
            <option value="EXPIRED">Đã hết hạn</option>
            <option value="">Tất cả</option>
          </Select2>
        </div>
      </CardHeader>
      <CardContent className="space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <p className="text-sm text-muted-foreground">
            {scope === 'admin' ? 'Yêu cầu từ tất cả cơ sở.' : 'Yêu cầu tại cơ sở của bạn.'} Đồng ý giữ nguyên
            lịch và giá khách đã gửi; sau đó khách thanh toán để xác nhận từng buổi.
          </p>
          <Button
            variant="outline"
            size="sm"
            disabled={busy || editing}
            onClick={() => setRevision((value) => value + 1)}
          >
            Làm mới yêu cầu
          </Button>
        </div>
        {page && (
          <p className="text-xs text-muted-foreground">
            {page.total} yêu cầu phù hợp · {page.items.length} yêu cầu trên trang
          </p>
        )}
        {error && (
          <p role="alert" className="text-sm text-destructive">
            {error}
          </p>
        )}
        {notice && (
          <p role="status" className="rounded-lg border bg-muted/40 p-3 text-sm">
            {notice}
          </p>
        )}
        {!page && !error && <p role="status">Đang tải yêu cầu…</p>}
        {page && !page.items.length && (
          <p className="text-sm text-muted-foreground">Không có yêu cầu phù hợp.</p>
        )}
        <div className="grid gap-3 lg:grid-cols-[minmax(0,0.9fr)_minmax(0,1.1fr)]">
          <div className="space-y-2">
            {page?.items.map((item) => (
              <button
                key={item.id}
                type="button"
                disabled={busy || editing}
                onClick={() => open(item)}
                className={
                  'w-full rounded-xl border p-3 text-left ' +
                  (selected?.id === item.id ? 'border-primary bg-primary/5' : 'hover:bg-muted/50')
                }
              >
                <div className="flex justify-between gap-2">
                  <strong>
                    #{item.id} · {item.courtName}
                  </strong>
                  <span className="text-xs font-semibold">{statusLabels[item.status] || item.status}</span>
                </div>
                <p className="mt-1 text-xs text-muted-foreground">
                  {item.venueName} · {item.customer}
                </p>
                <p className="mt-1 text-sm">
                  {money(item.offeredTotalAmount ?? item.requestedTotalAmount)} · {item.sessionCount} buổi
                </p>
                {['REQUESTED', 'OFFERED'].includes(item.status) && (
                  <p className="mt-1 text-xs text-muted-foreground">
                    {item.status === 'REQUESTED' ? 'Hạn nhận phản hồi' : 'Hạn phản hồi đề nghị'}
                    {": "}
                    {recurringDateTime(item.expiresAt)}
                  </p>
                )}
              </button>
            ))}
          </div>
          {selected && (
            <div className="space-y-3 rounded-xl border p-4">
              <div>
                <h3 className="font-bold">{selected.courtName}</h3>
                <p className="text-sm text-muted-foreground">
                  Khách hàng {selected.customer} · {selected.contact}
                </p>
                <p className="break-words text-sm">{selected.note || 'Không có ghi chú.'}</p>
              </div>
              {!editing && <RequestSchedule selected={selected} slots={slots} />}
              {!editing && ['REQUESTED', 'OFFERED'].includes(selected.status) && (
                <div className="space-y-3 border-t pt-3">
                  <p className="text-xs text-muted-foreground">
                    {selected.status === 'REQUESTED'
                      ? 'Phản hồi tối đa 48 giờ. Đồng ý duyệt nguyên lịch và giá; khách thanh toán tối đa 24 giờ, chậm nhất trước buổi đầu 48 giờ.'
                      : 'Đang chờ khách xác nhận lịch điều chỉnh, tối đa 24 giờ. Lịch này chưa giữ chỗ.'}
                    {" Hạn phản hồi: "}
                    {recurringDateTime(selected.expiresAt)}.
                  </p>
                  <label className="grid gap-1 text-sm" htmlFor="recurring-rejection-reason">
                    Lý do từ chối
                    <Input
                      id="recurring-rejection-reason"
                      value={reason}
                      maxLength={1000}
                      disabled={busy || editing}
                      placeholder="Nhập lý do nếu từ chối yêu cầu"
                      onChange={(event) => setReason(event.target.value)}
                    />
                  </label>
                  <div className="flex flex-wrap gap-2">
                    {selected.status === 'REQUESTED' && (
                      <Button disabled={busy || editing} onClick={() => decide(true)}>
                        Đồng ý
                      </Button>
                    )}
                    <Button disabled={busy || editing} variant="outline" onClick={() => setEditing(true)}>
                      {selected.status === 'OFFERED' ? 'Cập nhật lịch điều chỉnh' : 'Điều chỉnh lịch'}
                    </Button>
                    <Button disabled={busy || editing} variant="outline" onClick={() => decide(false)}>
                      Từ chối
                    </Button>
                  </div>
                </div>
              )}
              {editing && (
                <RecurringOfferEditor
                  key={selected.id + ':' + selected.offerVersion}
                  request={selected}
                  onClose={() => setEditing(false)}
                  onSaved={(next) => {
                    setSelected(next);
                    setEditing(false);
                    setNotice(
                      'Đã gửi lịch điều chỉnh. Khách cần xác nhận trước ' +
                        recurringDateTime(next.expiresAt) +
                        '; chưa giữ chỗ cho đến khi khách đồng ý.'
                    );
                    const current = generation.current;
                    listRequests(skip, 10, status || undefined)
                      .then((value) => {
                        if (current === generation.current) setPage(value);
                      })
                      .catch(() => {});
                  }}
                />
              )}
              {selected.bookingGroupId && (
                <Button variant="outline" onClick={() => setShowGroup((value) => !value)}>
                  {showGroup ? 'Ẩn các buổi' : 'Xem các buổi'}
                </Button>
              )}
              {showGroup && <GroupSessions key={selected.bookingGroupId} groupId={selected.bookingGroupId} />}
            </div>
          )}
        </div>
        {page && (skip > 0 || page.total > page.take) && (
          <div className="flex gap-2">
            <Button
              variant="outline"
              disabled={skip === 0 || busy}
              onClick={() => setSkip(Math.max(0, skip - page.take))}
            >
              Trước
            </Button>
            <span className="self-center text-sm text-muted-foreground">
              Trang {Math.floor(skip / page.take) + 1}
            </span>
            <Button
              variant="outline"
              disabled={skip + page.take >= page.total || busy}
              onClick={() => setSkip(skip + page.take)}
            >
              Sau
            </Button>
          </div>
        )}
      </CardContent>
    </Card>
  );
}

function RequestSchedule({ selected, slots }) {
  const selection = selected.offeredSelection || selected.requestedSelection;
  const quote = selected.offeredQuote || selected.requestedQuote;
  return (
    <div className="space-y-3 border-t pt-3 text-sm">
      <p className="font-semibold">
        {selected.offeredQuote ? 'Lịch và giá đã đề nghị' : 'Lịch và giá khách gửi'}
      </p>
      <p>
        {recurringDate(selection.startDate)} · {selection.months} tháng · {quote.sessions.length} buổi
      </p>
      <p>{selection.weekdays.map((day) => recurringWeekdays[day - 1]).join(', ')}</p>
      <p>
        Tổng {selected.offeredQuote ? 'đề nghị' : 'tham khảo'}: <strong>{money(quote.totalAmount)}</strong>
      </p>
      {selected.offerNote && <p className="break-words">Phản hồi chủ sân: {selected.offerNote}</p>}
      {selected.rejectionReason && <p className="break-words">Lý do từ chối: {selected.rejectionReason}</p>}
      <ul
        aria-label="Lịch từng buổi đã gửi"
        className="max-h-64 divide-y overflow-y-auto rounded-lg border px-3"
      >
        {quote.sessions.map((session) => {
          const chosen = slots.filter((slot) => session.timeSlotIds.includes(slot.id));
          return (
            <li key={session.date} className="flex flex-wrap justify-between gap-2 py-2 text-xs">
              <span>
                {recurringDate(session.date)}
                {chosen.length > 0 && ' · ' + chosen[0].startTime + ' – ' + chosen.at(-1).endTime}
              </span>
              <span>{session.conflict ? 'Cần xem lại giờ' : money(session.total)}</span>
            </li>
          );
        })}
      </ul>
    </div>
  );
}
