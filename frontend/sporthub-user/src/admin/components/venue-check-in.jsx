import { Select2 } from '@/components/ui/select2';
import { useCallback, useEffect, useRef, useState } from 'react';
import { CalendarDays, Clock3, MapPin, ScanLine, Search } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from '@/components/ui/dialog';
import { bookingAttendance } from '@/services/bookingAttendance';
import { venueDate } from '@/services/court-contract.mjs';
import { apiError } from '@/services/venueService';
import { CheckInCamera } from './check-in-camera';

const statuses = {
  UPCOMING: "Chưa đến giờ",
  READY: "Có thể check-in",
  LATE: "Đến muộn",
  IN_USE: "Đang sử dụng",
  CHECKED_OUT: "Đã check-out",
  NOT_CHECKED_IN: "Chưa đến sân",
  NO_SHOW: "Vắng mặt",
  CLOSED: "Đã đóng",
};
const actions = {
  CHECK_IN: "Xác nhận check-in",
  CHECK_OUT: "Xác nhận check-out",
  NO_SHOW: "Ghi nhận vắng mặt",
};
const denied = (failure) => [401, 403].includes(failure.response?.status);
const searchText = (value) =>
  value.normalize("NFD").replace(/\p{M}/gu, "").toLocaleLowerCase("vi").replace(/đ/g, "d");

export function VenueCheckIn({ venueId }) {
  return <AttendanceList key={venueId} venueId={venueId} />;
}

function AttendanceList({ venueId }) {
  const [day, setDay] = useState(venueDate);
  const [sessions, setSessions] = useState(null);
  const [failure, setFailure] = useState("");
  const [actionError, setActionError] = useState("");
  const [lostAccess, setLostAccess] = useState(false);
  const [revision, setRevision] = useState(0);
  const [keyword, setKeyword] = useState("");
  const [courtId, setCourtId] = useState("");
  const [camera, setCamera] = useState(false);
  const [scan, setScan] = useState(null);
  const [busy, setBusy] = useState(false);
  const mutation = useRef(false);
  const scanRequest = useRef(null);

  useEffect(() => () => scanRequest.current?.abort(), []);

  useEffect(() => {
    if (!day) return;
    let request;
    async function load() {
      request?.abort();
      const current = new AbortController();
      request = current;
      try {
        const result = await bookingAttendance.list(venueId, day, current.signal);
        if (current.signal.aborted) return;
        setSessions(result);
        setLostAccess(false);
        setFailure("");
      } catch (error) {
        if (current.signal.aborted) return;
        setSessions(null);
        if (denied(error)) {
          scanRequest.current?.abort();
          setLostAccess(true);
          setScan(null);
          setCamera(false);
        }
        setFailure(denied(error) ? "Bạn không còn quyền check-in tại cơ sở này." : apiError(error));
      }
    }
    load();
    const timer = setInterval(load, 30000);
    return () => {
      request?.abort();
      clearInterval(timer);
    };
  }, [venueId, day, revision]);

  const onCode = useCallback(
    async (value) => {
      setCamera(false);
      setActionError("");
      scanRequest.current?.abort();
      const request = new AbortController();
      scanRequest.current = request;
      setScan({ loading: true });
      try {
        const items = await bookingAttendance.scan(venueId, value, request.signal);
        if (!request.signal.aborted) setScan({ items });
      } catch (error) {
        if (request.signal.aborted) return;
        setScan({ error: apiError(error) });
        if (denied(error)) {
          setLostAccess(true);
          setSessions(null);
          setRevision((value) => value + 1);
        }
      }
    },
    [venueId]
  );

  async function record(session) {
    if (mutation.current || lostAccess || !actions[session.action]) return;
    mutation.current = true;
    setBusy(true);
    setActionError("");
    try {
      const updated = await bookingAttendance.record(venueId, session);
      setSessions((previous) => previous?.map((row) => (row.id === updated.id ? updated : row)) ?? null);
      setScan((previous) =>
        previous?.items
          ? { items: previous.items.map((row) => (row.id === updated.id ? updated : row)) }
          : previous
      );
    } catch (error) {
      setActionError(apiError(error));
      setScan(null);
      if (denied(error)) {
        setLostAccess(true);
        setSessions(null);
      }
    } finally {
      mutation.current = false;
      setBusy(false);
      setRevision((value) => value + 1);
    }
  }

  const courts = [...new Map((sessions ?? []).map((row) => [row.courtId, row.courtName]))];
  const query = searchText(keyword.trim());
  const filtered = sessions?.filter(
    (row) =>
      (!courtId || String(row.courtId) === courtId) &&
      searchText([row.bookingCode, row.customerName].filter(Boolean).join(" ")).includes(query)
  );

  return (
    <section
      className="venue-check-in overflow-hidden rounded-2xl border border-border bg-card"
      aria-label="Check-in đặt sân"
    >
      <header className="flex items-center justify-between gap-3 border-b border-border bg-muted/30 px-5 py-4">
        <div className="flex min-w-0 items-center gap-3">
          <span className="grid size-10 shrink-0 place-items-center rounded-xl border border-primary/20 bg-primary/10 text-primary">
            <ScanLine className="size-5" aria-hidden="true" />
          </span>
          <h2 className="text-base font-semibold">Check-in đặt sân</h2>
        </div>
        <Dialog open={camera} onOpenChange={setCamera}>
          <DialogTrigger
            render={
              <Button
                type="button"
                disabled={lostAccess || busy || scan?.loading}
                className="bg-primary text-primary-foreground hover:bg-primary/90"
              />
            }
          >
            <ScanLine className="size-4" aria-hidden="true" /> Quét QR
          </DialogTrigger>
          {camera && (
            <DialogContent>
              <DialogHeader>
                <DialogTitle>Quét QR check-in</DialogTitle>
                <DialogDescription>Chọn lượt đặt sau khi camera đọc mã.</DialogDescription>
              </DialogHeader>
              <CheckInCamera onCode={onCode} />
            </DialogContent>
          )}
        </Dialog>
      </header>
      <div className="space-y-3 p-4 sm:p-5">
        <div className="grid gap-3 rounded-xl border border-border bg-muted/30 p-3 sm:grid-cols-[minmax(0,1.7fr)_minmax(0,0.55fr)_minmax(0,0.5fr)]">
          <label className="grid min-w-0 gap-1 text-xs font-semibold">
            Tìm booking
            <span className="relative">
              <Search
                className="pointer-events-none absolute left-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground"
                aria-hidden="true"
              />
              <Input
                type="search"
                value={keyword}
                onChange={(event) => setKeyword(event.target.value)}
                placeholder="Tên khách hoặc mã booking"
                className="pl-9"
              />
            </span>
          </label>
          <label className="grid min-w-0 gap-1 text-xs font-semibold">
            Ngày đặt
            <span className="relative">
              <CalendarDays
                className="pointer-events-none absolute right-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground"
                aria-hidden="true"
              />
              <Input
                type="date"
                value={day}
                onChange={(event) => setDay(event.target.value)}
                className="pr-9"
              />
            </span>
          </label>
          <label className="grid min-w-0 gap-1 text-xs font-semibold">
            Sân
            <Select2
              className="h-10 min-w-0 rounded-md border border-input bg-background px-3 text-sm font-normal"
              value={courtId}
              onChange={(event) => setCourtId(event.target.value)}
            >
              <option value="">Tất cả sân</option>
              {courts.map(([id, name]) => (
                <option key={id} value={id}>
                  {name}
                </option>
              ))}
            </Select2>
          </label>
        </div>
        {actionError && (
          <p role="alert" className="text-sm text-destructive">
            {actionError}
          </p>
        )}
        {scan?.loading && <p role="status">Đang tra cứu mã QR…</p>}
        {scan?.error && (
          <p role="alert" className="text-sm text-destructive">
            {scan.error}
          </p>
        )}
        {scan?.items && (
          <section className="space-y-3 rounded-xl border bg-accent/50 p-3" aria-label="Kết quả quét QR">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <h4 className="font-bold">Chọn lượt đặt từ QR</h4>
              <Button type="button" size="sm" variant="ghost" onClick={() => setScan(null)}>
                Đóng kết quả
              </Button>
            </div>
            <Sessions rows={scan.items} disabled={busy || lostAccess} onRecord={record} />
          </section>
        )}
        {!day && <p role="status">Chọn ngày để xem các lượt đặt.</p>}
        {day && !sessions && !failure && !lostAccess && <p role="status">Đang tải lượt đặt…</p>}
        {failure && (
          <p role="alert" className="text-sm text-destructive">
            {failure}
          </p>
        )}
        {filtered &&
          (filtered.length ? (
            <Sessions rows={filtered} disabled={busy || lostAccess} onRecord={record} />
          ) : (
            <p role="status" className="text-sm text-muted-foreground">
              Chưa có lượt đặt phù hợp.
            </p>
          ))}
      </div>
    </section>
  );
}

function Sessions({ rows, disabled, onRecord }) {
  return (
    <ul className="space-y-2">
      {rows.map((row) => (
        <li
          key={row.id}
          className="grid min-w-0 items-center gap-3 rounded-xl border border-border px-3 py-2.5 sm:grid-cols-[minmax(116px,auto)_minmax(0,1.3fr)_minmax(100px,1fr)_auto]"
        >
          <span className="inline-flex w-fit items-center gap-1.5 rounded-lg bg-muted px-2.5 py-1.5 text-xs font-semibold">
            <Clock3 className="size-3.5 text-muted-foreground" aria-hidden="true" />
            {row.startsAt.slice(11, 16)}–{row.endsAt.slice(11, 16)}
          </span>
          <div className="min-w-0">
            <p className="break-words text-sm font-semibold">{row.customerName}</p>
            <p className="break-all text-xs text-muted-foreground">
              {row.bookingCode ?? "#" + row.bookingId}
            </p>
          </div>
          <p className="flex min-w-0 items-center gap-1.5 text-sm">
            <MapPin className="size-4 shrink-0 text-primary" aria-hidden="true" />
            <span className="break-words">{row.courtName}</span>
          </p>
          <div className="flex flex-wrap items-center justify-start gap-2 sm:justify-end">
            <span className="inline-flex w-fit items-center gap-1.5 rounded-full bg-muted px-2.5 py-1 text-xs font-semibold text-muted-foreground">
              <span aria-hidden="true">●</span>
              {statuses[row.status] ?? row.status}
            </span>
            {actions[row.action] && (
              <Button
                type="button"
                size="sm"
                variant={row.action === "NO_SHOW" ? "outline" : "default"}
                disabled={disabled}
                onClick={() => onRecord(row)}
              >
                {actions[row.action]}
              </Button>
            )}
          </div>
        </li>
      ))}
    </ul>
  );
}
