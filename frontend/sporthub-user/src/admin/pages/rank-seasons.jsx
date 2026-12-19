import { Select2 } from '@/components/ui/select2';
import { AdminReadState } from '@/admin/components/admin-read-state';
import {
  adminError as seasonError,
  versionText,
  versionHelp,
  sourceText,
  statusText,
  navStyle,
} from '@/services/season-admin-copy';
import '@/admin/components/season-admin.css';
import { useEffect, useRef, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { Trophy, Plus, ArrowLeft, CalendarClock, Eye, Info, ListChecks } from 'lucide-react';
import { Card, CardContent } from '@/components/ui/card';
import { Button, buttonVariants } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Textarea } from '@/components/ui/textarea';
import { Dialog, DialogContent, DialogTitle, DialogDescription, DialogFooter } from '@/components/ui/dialog';
import { seasonService as api } from '@/services/seasonService';
import { getPublicSports } from '@/services/sportService';
import {
  createSeasonPayload,
  runSeasonCommand,
  seasonAction,
  seasonLabels,
  voidReason,
} from '@/services/season-contract';
import {
  localDate,
  SeasonPager,
  SeasonStatus,
  SeasonSummary,
  useSeasonRead,
} from '@/components/shared/season-ui';
import { ReadinessPanel } from '@/admin/components/season-monitoring';
import { SeasonFinalizationPreview } from '@/admin/components/season-finalization-preview';
import { showToast } from '@/services/toast';
import { cn } from '@/services/utils';
import { validateSeasonCreation, validCreationSports } from '@/services/season-create-form';

const selectClass = 'h-10 rounded-lg border border-input bg-background px-3 text-sm w-full';
const sportsRead = () => getPublicSports().then((r) => r.data);
export const enrollmentHelp = 'Số người chơi đã được ghi nhận dữ liệu xếp hạng khi bắt đầu mùa giải.';
export const seasonVersionHelp = versionHelp;
export function SeasonAdminTable({ items, sports = [] }) {
  return (
    <div className="space-y-3">
      <p
        id="enrollment-help"
        className="flex items-start gap-2 text-xs leading-relaxed text-muted-foreground"
      >
        <Info size={15} className="mt-0.5 shrink-0" aria-hidden="true" />
        <span>Người chơi đầu mùa: {enrollmentHelp}</span>
      </p>
      <p className="text-xs text-muted-foreground xl:hidden">
        Cuộn ngang trong bảng để xem đầy đủ thông tin.
      </p>
      <div
        tabIndex={0}
        role="region"
        aria-label="Danh sách mùa giải, có thể cuộn ngang"
        className="overflow-x-auto rounded-lg focus-visible:outline-2 focus-visible:outline-ring"
      >
        <table className="w-full min-w-[1080px] table-fixed text-left text-sm">
          <caption className="sr-only">Danh sách mùa giải xếp hạng</caption>
          <colgroup>
            {[230, 85, 130, 170, 150, 165, 150].map((width, i) => (
              <col key={i} style={{ width }} />
            ))}
          </colgroup>
          <thead>
            <tr className="border-b bg-muted/30">
              {[
                'Mùa',
                'Môn',
                'Trạng thái',
                'Thời gian địa phương',
                'Người chơi đầu mùa',
                'Phiên bản dữ liệu',
                'Thao tác',
              ].map((t) => (
                <th
                  scope="col"
                  className="p-3 font-semibold"
                  title={
                    t === 'Người chơi đầu mùa'
                      ? enrollmentHelp
                      : t === 'Phiên bản dữ liệu'
                        ? seasonVersionHelp
                        : undefined
                  }
                  aria-describedby={
                    t === 'Người chơi đầu mùa'
                      ? 'enrollment-help'
                      : t === 'Phiên bản dữ liệu'
                        ? 'season-version-help'
                        : undefined
                  }
                  key={t}
                >
                  {t}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {items.map((s) => (
              <tr key={s.id} className="border-b hover:bg-muted/40">
                <td className="p-3 font-semibold">
                  <span
                    tabIndex={0}
                    title={s.name}
                    className="line-clamp-2 break-all rounded-sm focus:line-clamp-none focus-visible:outline-2 focus-visible:outline-ring"
                  >
                    #{s.seasonNumber} · {s.name}
                  </span>
                </td>
                <td className="p-3 break-words">
                  {sports.find((x) => x.id === s.sportId)?.name || `Môn #${s.sportId}`}
                </td>
                <td className="p-3">
                  <SeasonStatus status={s.status} />
                </td>
                <td className="p-3 text-xs leading-relaxed whitespace-nowrap">
                  {localDate(s.startAt)}
                  <br />
                  {localDate(s.endAt)}
                </td>
                <td className="p-3 tabular-nums">{s.enrollmentCount ?? 'Chưa xác định'}</td>
                <td className="p-3">{versionText(s.version)}</td>
                <td className="p-3">
                  <Link
                    className={cn(buttonVariants({ variant: 'outline', size: 'sm' }))}
                    to={`/admin/rank-seasons/${s.id}`}
                    aria-label={`Xem chi tiết mùa ${s.seasonNumber}: ${s.name}`}
                  >
                    <Eye size={15} aria-hidden="true" />
                    Xem chi tiết
                  </Link>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <p
        id="season-version-help"
        className="flex items-start gap-2 text-xs leading-relaxed text-muted-foreground"
      >
        <Info size={15} className="mt-0.5 shrink-0" aria-hidden="true" />
        <span>Phiên bản dữ liệu: {seasonVersionHelp}</span>
      </p>
    </div>
  );
}
export function SeasonFilters({ sports, sportId, onSport }) {
  return (
    <label className="space-y-1 text-sm font-medium">
      Môn thể thao
      <Select2
        className={selectClass}
        aria-label="Môn thể thao"
        value={sportId}
        onChange={(e) => onSport(e.target.value)}
      >
        <option value="">Tất cả môn</option>
        {sports.map((s) => (
          <option key={s.id} value={s.id}>
            {s.name}
          </option>
        ))}
      </Select2>
    </label>
  );
}
export function CreateSeasonDialog({ open, close, sports, onCreated, onError, openerRef }) {
  const [form, setForm] = useState({ sportId: '', seasonNumber: '', name: '', startAt: '', endAt: '' });
  const [busy, setBusy] = useState(false),
    [error, setError] = useState('');
  const lock = useRef(false);
  const [touched, setTouched] = useState({});
  const available = validCreationSports(sports);
  const fields = validateSeasonCreation(form, sports);
  const zone = Intl.DateTimeFormat().resolvedOptions().timeZone;
  const invalid = Object.keys(fields).length > 0;
  function change(key, value) {
    setForm((previous) => ({ ...previous, [key]: value }));
    setTouched((previous) => ({ ...previous, [key]: true }));
    setError('');
  }
  const fieldError = (key) => touched[key] && fields[key];
  function input(key, label, type, helper) {
    return (
      <div className="min-w-0 space-y-2">
        <Label htmlFor={`create-${key}`}>{label}</Label>
        <Input
          id={`create-${key}`}
          className="h-11 w-full min-w-0 bg-background"
          type={type}
          required
          min={type === 'number' ? 1 : undefined}
          max={type === 'number' ? 2147483647 : undefined}
          step={type === 'number' ? 1 : undefined}
          maxLength={key === 'name' ? 150 : undefined}
          disabled={busy}
          value={form[key]}
          onChange={(e) => change(key, e.target.value)}
          onBlur={() => setTouched((p) => ({ ...p, [key]: true }))}
          aria-invalid={!!fieldError(key)}
          aria-describedby={`create-${key}-help${fieldError(key) ? ` create-${key}-error` : ''}`}
        />
        <p id={`create-${key}-help`} className="text-xs leading-relaxed text-muted-foreground">
          {helper}
        </p>
        {fieldError(key) && (
          <p id={`create-${key}-error`} role="alert" className="text-xs text-destructive">
            {fieldError(key)}
          </p>
        )}
      </div>
    );
  }
  async function submit(e) {
    e.preventDefault();
    if (lock.current) return;
    setTouched({ sportId: true, seasonNumber: true, name: true, startAt: true, endAt: true });
    if (invalid) return;
    let payload;
    try {
      payload = createSeasonPayload(form);
    } catch (err) {
      setError(err.message);
      return;
    }
    lock.current = true;
    setBusy(true);
    setError('');
    try {
      const result = await api.create(payload);
      if (!['Created', 'AlreadyExists'].includes(result.code))
        throw new Error('Chưa nhận diện được kết quả. Vui lòng tải lại trạng thái.');
      showToast(result.httpStatus === 201 ? 'Đã tạo mùa.' : 'Mùa đã tồn tại, đã tải lại.', 'success');
      onCreated();
      close();
    } catch (err) {
      setError(seasonError(err));
      onError(err);
    } finally {
      lock.current = false;
      setBusy(false);
    }
  }
  return (
    <Dialog
      open={open}
      onOpenChange={(value) => {
        if (!value && !busy) close();
      }}
    >
      <DialogContent
        finalFocus={openerRef}
        className="flex max-h-[90dvh] flex-col gap-0 overflow-hidden p-0 sm:max-w-2xl"
        showCloseButton={!busy}
      >
        <header className="shrink-0 border-b p-5 pr-14 sm:p-6 sm:pr-14">
          <div className="flex items-start gap-3">
            <span className="rounded-xl bg-primary/10 p-2.5 text-primary">
              <CalendarClock className="size-5" aria-hidden="true" />
            </span>
            <div className="space-y-2">
              <DialogTitle className="text-xl">Tạo mùa xếp hạng</DialogTitle>
              <DialogDescription className="text-sm leading-relaxed">
                Thiết lập mùa cho một môn thể thao. Tạo mùa không thay đổi Elo hoặc tự kích hoạt mùa.
              </DialogDescription>
            </div>
          </div>
        </header>
        <form onSubmit={submit} noValidate className="flex min-h-0 flex-1 flex-col" aria-busy={busy}>
          <div className="min-h-0 space-y-6 overflow-y-auto p-5 sm:p-6">
            <fieldset disabled={busy} className="space-y-4">
              <legend className="mb-3 text-sm font-semibold">Thông tin mùa giải</legend>
              <div className="grid items-start gap-4 sm:grid-cols-2">
                <div className="space-y-2">
                  <Label htmlFor="create-sportId">Môn thể thao</Label>
                  <Select2
                    id="create-sportId"
                    required
                    className="h-11 w-full rounded-lg border border-input bg-background px-3 text-sm focus-visible:outline-2 focus-visible:outline-ring"
                    value={form.sportId}
                    onChange={(e) => change('sportId', e.target.value)}
                    onBlur={() => setTouched((p) => ({ ...p, sportId: true }))}
                    disabled={busy || !available.length}
                    aria-invalid={!!fieldError('sportId')}
                    aria-describedby={`create-sport-help${fieldError('sportId') ? ' create-sport-error' : ''}`}
                  >
                    <option value="" disabled>
                      Chọn môn thể thao
                    </option>
                    {available.map((s) => (
                      <option key={s.id} value={s.id}>
                        {s.name}
                      </option>
                    ))}
                  </Select2>
                  <p
                    id="create-sport-help"
                    role={!available.length ? 'status' : undefined}
                    className="text-xs text-muted-foreground"
                  >
                    {available.length
                      ? 'Mỗi mùa chỉ thuộc một môn thể thao.'
                      : 'Chưa có môn thể thao hợp lệ. Hãy tải lại danh sách trước khi tạo mùa.'}
                  </p>
                  {fieldError('sportId') && (
                    <p id="create-sport-error" role="alert" className="text-xs text-destructive">
                      {fieldError('sportId')}
                    </p>
                  )}
                </div>
                {input('seasonNumber', 'Số mùa', 'number', 'Số nguyên dương, duy nhất trong môn đã chọn.')}
              </div>
              {input('name', 'Tên mùa giải', 'text', 'Tên hiển thị cho người chơi, tối đa 150 ký tự.')}
            </fieldset>
            <fieldset disabled={busy} className="space-y-4 rounded-xl border bg-muted/20 p-4">
              <legend className="px-1 text-sm font-semibold">Lịch mùa giải</legend>
              <p className="flex items-center gap-2 text-xs text-muted-foreground">
                <CalendarClock className="size-4 shrink-0" aria-hidden="true" />
                Giờ địa phương: {zone}. Hệ thống chuyển sang UTC khi gửi.
              </p>
              <div className="grid items-start gap-4 sm:grid-cols-2">
                {input(
                  'startAt',
                  'Bắt đầu (giờ địa phương)',
                  'datetime-local',
                  'Chọn đầy đủ ngày và giờ bắt đầu.'
                )}
                {input(
                  'endAt',
                  'Kết thúc (giờ địa phương)',
                  'datetime-local',
                  'Phải sau thời điểm bắt đầu; giữ đúng thời lượng dự kiến.'
                )}
              </div>
            </fieldset>
            {error && (
              <p
                role="alert"
                className="rounded-xl border border-destructive/30 bg-destructive/5 p-3 text-sm text-destructive"
              >
                {error}
              </p>
            )}
          </div>
          <footer className="flex shrink-0 items-center justify-end gap-3 border-t bg-muted/20 p-4 sm:px-6">
            <Button type="button" variant="outline" disabled={busy} onClick={close}>
              Hủy
            </Button>
            <Button type="submit" disabled={busy || invalid}>
              <Plus className="size-4" aria-hidden="true" />
              {busy ? 'Đang tạo…' : 'Tạo mùa'}
            </Button>
          </footer>
        </form>
      </DialogContent>
    </Dialog>
  );
}
export default function RankSeasonsPage() {
  const createOpener = useRef(null);
  const [sportId, setSport] = useState(''),
    [status, setStatus] = useState(''),
    [category, setCategory] = useState(''),
    [search, setSearch] = useState(''),
    [page, setPage] = useState(1),
    [create, setCreate] = useState(false),
    [denied, setDenied] = useState(null);
  const sports = useSeasonRead(sportsRead);
  const list = useSeasonRead(
    () =>
      api.list({
        sportId: sportId || undefined,
        status: status || undefined,
        category: category || undefined,
        page,
        size: 20,
      }),
    [sportId, status, category, page]
  );
  const failure = denied || list.error;
  const forbidden = failure?.response?.status === 403;
  const items = (list.data?.items || []).filter((s) =>
    `${s.name} ${s.seasonNumber}`.toLocaleLowerCase().includes(search.toLocaleLowerCase())
  );
  const change = (setter) => (value) => {
    setter(value);
    setPage(1);
  };
  return (
    <div className="season-admin space-y-6">
      <header className="flex flex-wrap items-center justify-between gap-4">
        <div className="subpage-heading-accent">
          <p className="text-sm font-semibold text-primary flex items-center gap-2">
            <Trophy size={18} /> Quản trị xếp hạng
          </p>
          <h1 className="text-3xl font-bold mt-2">Mùa xếp hạng</h1>
          <p className="text-muted-foreground mt-2">Theo dõi vòng đời mùa theo từng môn thể thao.</p>
        </div>
        {!forbidden && (
          <Button ref={createOpener} onClick={() => setCreate(true)}>
            <Plus size={16} /> Tạo mùa
          </Button>
        )}
      </header>
      {forbidden ? (
        <AdminReadState
          error={failure}
          retry={() => {
            setDenied(null);
            list.retry();
          }}
        />
      ) : (
        <>
          <details className="rounded-xl border p-4">
            <summary className="cursor-pointer rounded font-semibold focus-visible:outline-2 focus-visible:outline-ring">
              Công cụ quản trị nâng cao
            </summary>
            <p className="mt-2 text-sm text-muted-foreground">
              Theo dõi dữ liệu và lịch tự động. Xem tình trạng chốt mùa trên trang chi tiết.
            </p>
            <nav aria-label="Công cụ quản lý mùa giải" className="mt-3 flex flex-wrap gap-3">
              <Link className={navStyle} to="/admin/rank-seasons/readiness">
                <ListChecks size={17} aria-hidden="true" />
                Kiểm tra điều kiện
              </Link>
              <Link className={navStyle} to="/admin/rank-seasons/scheduler">
                <CalendarClock size={17} aria-hidden="true" />
                Lịch tự động
              </Link>
            </nav>
          </details>
          <Card>
            <CardContent className="space-y-5">
              <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
                <SeasonFilters sports={sports.data || []} sportId={sportId} onSport={change(setSport)} />
                <label className="text-sm space-y-1">
                  Nhóm
                  <Select2
                    aria-label="Nhóm mùa"
                    className={selectClass}
                    value={category}
                    onChange={(e) => change(setCategory)(e.target.value)}
                  >
                    <option value="">Tất cả</option>
                    <option value="current">Hiện tại</option>
                    <option value="upcoming">Sắp diễn ra</option>
                    <option value="history">Lịch sử</option>
                  </Select2>
                </label>
                <label className="text-sm space-y-1">
                  Trạng thái
                  <Select2
                    aria-label="Trạng thái mùa"
                    className={selectClass}
                    value={status}
                    onChange={(e) => change(setStatus)(e.target.value)}
                  >
                    <option value="">Tất cả</option>
                    {Object.entries(seasonLabels).map(([key, label]) => (
                      <option key={key} value={key}>
                        {label}
                      </option>
                    ))}
                  </Select2>
                </label>
                <label className="text-sm space-y-1">
                  Tìm trong trang hiện tại
                  <Input
                    aria-label="Tìm trong trang hiện tại"
                    value={search}
                    onChange={(e) => setSearch(e.target.value)}
                  />
                </label>
              </div>
              {sports.error && <AdminReadState error={sports.error} retry={sports.retry} />}
              <p className="text-xs text-muted-foreground">
                Bộ lọc môn/nhóm/trạng thái và phân trang do máy chủ xử lý. Tìm tên/số mùa chỉ áp dụng trên
                trang hiện tại. Chi tiết trận và điều kiện mùa được tải khi mở mùa.
              </p>
              <AdminReadState
                loading={list.loading}
                error={list.error}
                retry={list.retry}
                empty={!!list.data && !items.length}
              />
              {list.data && (
                <>
                  <SeasonAdminTable items={items} sports={sports.data || []} />
                  <SeasonPager {...list.data} onPage={setPage} />
                </>
              )}
            </CardContent>
          </Card>
          <CreateSeasonDialog
            openerRef={createOpener}
            open={create}
            close={() => setCreate(false)}
            sports={sports.data || []}
            onCreated={list.retry}
            onError={(err) => {
              if (err.response?.status === 403) {
                setDenied(err);
                setCreate(false);
              }
            }}
          />
        </>
      )}
    </div>
  );
}
export function LifecycleAudit({ audits }) {
  return (
    <div
      tabIndex={0}
      role="region"
      aria-label="Lịch sử chuyển trạng thái, có thể cuộn ngang"
      className="overflow-x-auto rounded-lg focus-visible:outline-2 focus-visible:outline-ring"
    >
      <table className="w-full text-sm text-left">
        <caption className="text-left font-semibold py-3">Lịch sử chuyển trạng thái</caption>
        <thead>
          <tr className="border-b">
            {[
              'Nguồn / Người thực hiện',
              'Chuyển trạng thái',
              'Phiên bản dữ liệu',
              'Thời điểm địa phương',
            ].map((t) => (
              <th key={t} scope="col" className="p-2">
                {t}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {audits.items.map((a) => (
            <tr className="border-b" key={a.id}>
              <td className="p-2">
                {sourceText(a.source)} · {a.actorUserId ? `Người dùng #${a.actorUserId}` : 'Hệ thống'}
              </td>
              <td className="p-2">
                {a.previousStatus ? statusText(a.previousStatus) : 'Tạo mới'} → {statusText(a.newStatus)}
              </td>
              <td className="p-2">
                {versionText(a.previousVersion)} → {versionText(a.newVersion)}
              </td>
              <td className="p-2">{localDate(a.occurredAt)}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {audits.total === 0 && (
        <p className="py-3 text-muted-foreground">Chưa có lịch sử chuyển trạng thái được ghi nhận.</p>
      )}
    </div>
  );
}
export function RankSeasonDetailPage() {
  const { id } = useParams();
  return <SeasonDetail key={id} id={id} />;
}
export function SeasonDetail({ id }) {
  const [auditPage, setAuditPage] = useState(1),
    [action, setAction] = useState(null),
    [reason, setReason] = useState(''),
    [busy, setBusy] = useState(false),
    [commandError, setCommandError] = useState(null),
    [denied, setDenied] = useState(null),
    [readyOpen, setReadyOpen] = useState(false),
    [readyRevision, setReadyRevision] = useState(0),
    [ready, setReady] = useState(null),
    [fresh, setFresh] = useState(null);
  const lock = useRef(false);
  const detail = useSeasonRead(() => api.detail(id, { auditPage, auditSize: 10 }), [id, auditPage]);
  const actionOpener = useRef(null),
    refreshOpener = useRef(null);
  const sports = useSeasonRead(sportsRead);
  // A command refresh is awaited; its version supersedes the pre-command detail response.
  const data = fresh || detail.data,
    s = data?.season;
  async function refresh() {
    const next = await api.detail(id, { auditPage, auditSize: 10 });
    setFresh(next);
    const target = { activate: 'ACTIVE', close: 'CLOSING', void: 'VOIDED' }[action];
    if (next.season.status === target || ['CLOSED', 'VOIDED'].includes(next.season.status)) setAction(null);
    if (readyOpen) setReadyRevision((n) => n + 1);
  }
  async function refreshView() {
    if (lock.current) return;
    lock.current = true;
    setBusy(true);
    setCommandError(null);
    try {
      await refresh();
    } catch (err) {
      setCommandError(err);
      if (err.response?.status === 403) setDenied(err);
    } finally {
      lock.current = false;
      setBusy(false);
    }
  }
  async function submit(e) {
    e.preventDefault();
    if (lock.current || !s) return;
    if (action === 'void') {
      try {
        voidReason(reason);
      } catch (err) {
        setCommandError(err);
        return;
      }
    }
    lock.current = true;
    setBusy(true);
    setCommandError(null);
    try {
      const result = await runSeasonCommand(
        () => (action === 'void' ? api.void(id, reason) : api.transition(id, action, s.version)),
        refresh
      );
      if (
        !['Transitioned', 'AlreadyActive', 'AlreadyClosing', 'Voided', 'AlreadyVoided'].includes(result.code)
      )
        throw new Error('Chưa thể xác nhận thao tác. Vui lòng tải lại trạng thái.');
      showToast(
        {
          Transitioned: 'Đã chuyển trạng thái mùa.',
          AlreadyActive: 'Mùa đã được kích hoạt.',
          AlreadyClosing: 'Mùa đã ngừng nhận trận xếp hạng mới.',
          Voided: 'Đã hủy mùa, điểm Elo được giữ nguyên.',
          AlreadyVoided: 'Mùa đã được hủy trước đó.',
        }[result.code]
      );
      setAction(null);
    } catch (err) {
      setCommandError(err);
      if (err.response?.status === 403) {
        setDenied(err);
        setAction(null);
      }
      if (err.response?.status === 409) {
        setAction(null);
        setReadyOpen(true);
        setReadyRevision((n) => n + 1);
      }
    } finally {
      setBusy(false);
      lock.current = false;
    }
  }
  const possible = seasonAction(s);
  const voidAllowed =
    (s?.status === 'CLOSING' || s?.status === 'UPCOMING') &&
    ready?.version === s.version &&
    ready.emptyVoidReviewEligible === true;
  return (
    <div className="season-admin space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <Link className="text-primary inline-flex gap-2" to="/admin/rank-seasons">
          <ArrowLeft size={18} /> Danh sách mùa
        </Link>
        {!denied && (
          <Button
            variant="outline"
            disabled={busy || detail.loading}
            ref={refreshOpener}
            onClick={refreshView}
          >
            Làm mới trạng thái mùa
          </Button>
        )}
      </div>
      <AdminReadState
        loading={!fresh && detail.loading}
        error={denied || detail.error}
        retry={() => {
          setDenied(null);
          setFresh(null);
          detail.retry();
        }}
      />
      {s && !denied && (
        <>
          <Card>
            <CardContent className="space-y-5">
              <div className="subpage-heading-accent">
                <SeasonSummary
                  season={{ ...s, sportName: sports.data?.find((x) => x.id === s.sportId)?.name }}
                />
              </div>
              <dl className="grid sm:grid-cols-2 gap-3 text-sm">
                {[
                  ['Phiên bản dữ liệu', versionText(s.version)],
                  ['Bằng chứng kích hoạt mùa', localDate(s.enrollmentActivatedAt)],
                  ['Đã chốt lúc', localDate(s.closedAt)],
                  ['Đã hủy lúc', localDate(s.voidedAt)],
                ].map(([k, v]) => (
                  <div key={k}>
                    <dt className="text-muted-foreground">{k}</dt>
                    <dd className="font-medium">{v}</dd>
                  </div>
                ))}
              </dl>
              <p className="rounded-xl bg-muted p-4 text-sm">
                {s.status === 'CLOSED'
                  ? 'Mùa đã chốt. Thành tích cuối mùa được lưu cố định; không thực hiện giảm Elo lại.'
                  : s.status === 'VOIDED'
                    ? 'Mùa đã hủy. Không tạo thành tích cuối mùa và không giảm Elo.'
                    : 'Sau giờ kết thúc, mùa có thể ngừng nhận trận xếp hạng mới để đối soát. Các trận đã bắt đầu hợp lệ vẫn có thể hoàn tất; chưa tạo thành tích cuối mùa hoặc giảm Elo.'}
              </p>
              <div className="flex flex-wrap gap-3">
                {possible && (
                  <Button
                    disabled={busy}
                    onClick={(event) => {
                      actionOpener.current = event?.currentTarget || null;
                      setAction(possible);
                      setCommandError(null);
                    }}
                  >
                    {possible === 'activate' ? 'Kích hoạt mùa' : 'Ngừng nhận trận xếp hạng mới'}
                  </Button>
                )}
                <Button variant="outline" onClick={() => setReadyOpen(true)}>
                  Kiểm tra điều kiện hủy mùa
                </Button>
                {voidAllowed && (
                  <Button
                    variant="destructive"
                    disabled={busy}
                    onClick={(event) => {
                      actionOpener.current = event?.currentTarget || null;
                      setAction('void');
                      setReason('');
                      setCommandError(null);
                    }}
                  >
                    Hủy mùa rỗng
                  </Button>
                )}
              </div>
              {commandError && !action && (
                <p role="alert" className="text-destructive">
                  {commandError.response || commandError.isAxiosError
                    ? seasonError(commandError)
                    : commandError.message}
                </p>
              )}
              <details className="rounded-xl border p-4">
                <summary className="cursor-pointer font-semibold focus-visible:outline-2 focus-visible:outline-ring">
                  Lịch sử thao tác
                </summary>
                <LifecycleAudit audits={data.lifecycleAudits} />
                <SeasonPager
                  total={data.lifecycleAudits.total}
                  page={auditPage}
                  size={10}
                  onPage={(p) => {
                    setFresh(null);
                    setAuditPage(p);
                  }}
                />
              </details>
              {data.voidAudit && (
                <section aria-label="Lịch sử hủy mùa" className="rounded-xl border p-4 space-y-2">
                  <h3 className="font-bold">Lịch sử hủy mùa #{data.voidAudit.id}</h3>
                  <p>
                    Thủ công · Người dùng #{data.voidAudit.actorUserId} · {localDate(data.voidAudit.voidedAt)}
                  </p>
                  <p>Lý do: {data.voidAudit.reason}</p>
                  <details>
                    <summary>Thông tin kỹ thuật</summary>
                    <p>
                      Chính sách: {data.voidAudit.policyId} · {data.voidAudit.emptyClassification}
                    </p>
                  </details>
                  <p>Điểm Elo được giữ nguyên. Không tạo bản ghi kết quả cuối mùa.</p>
                </section>
              )}
            </CardContent>
          </Card>
          {data.finalizationAudit && (
            <Card>
              <CardContent className="space-y-3">
                <h2 className="text-lg font-semibold">Nhật ký chốt mùa</h2>
                <p>
                  Mã nhật ký: {data.finalizationAudit.id}
                  {" · "}
                  {data.finalizationAudit.source === 'SCHEDULER'
                    ? 'Hệ thống tự động'
                    : `Quản trị viên #${data.finalizationAudit.actorUserId}`}
                </p>
                <p>
                  Đã lưu {data.finalizationAudit.snapshotCount}
                  {" bản ghi thành tích lúc "}
                  {localDate(data.finalizationAudit.finalizedAt)}.
                </p>
                <p>
                  Phiên bản dữ liệu: {versionText(data.finalizationAudit.previousVersion)}
                  {" → "}
                  {versionText(data.finalizationAudit.newVersion)}
                </p>
              </CardContent>
            </Card>
          )}
          <SeasonFinalizationPreview
            key={id}
            id={id}
            revision={fresh}
            onFinalized={refreshView}
            onError={(err) => {
              if (err.response?.status === 403) setDenied(err);
            }}
            sportName={sports.data?.find((x) => x.id === s.sportId)?.name}
          />
          {readyOpen && (
            <ReadinessPanel id={id} revision={readyRevision} onData={setReady} onForbidden={setDenied} />
          )}
          <Dialog
            open={!!action}
            onOpenChange={(value) => {
              if (!value && !busy) setAction(null);
            }}
          >
            <DialogContent
              finalFocus={() =>
                actionOpener.current?.isConnected ? actionOpener.current : refreshOpener.current
              }
              showCloseButton={!busy}
            >
              <DialogTitle>
                {action === 'void'
                  ? 'Xác nhận hủy mùa'
                  : action === 'close'
                    ? 'Ngừng nhận trận xếp hạng mới'
                    : 'Xác nhận kích hoạt mùa'}
              </DialogTitle>
              <DialogDescription>
                {s.name} · {sports.data?.find((x) => x.id === s.sportId)?.name || `Môn #${s.sportId}`}
                {" · "}
                {versionText(s.version)}
                {". "}
                {action === 'void'
                  ? 'Không thể hoàn tác. Điểm Elo được giữ nguyên, không tạo bản ghi kết quả cuối mùa.'
                  : action === 'close'
                    ? 'Các trận đã bắt đầu hợp lệ vẫn có thể hoàn tất. Chưa tạo bản ghi kết quả cuối mùa hoặc giảm điểm Elo.'
                    : 'Máy chủ sẽ kiểm tra thời gian, dữ liệu đầu mùa và điều kiện hiện tại.'}
              </DialogDescription>
              <form onSubmit={submit} className="space-y-4">
                {action === 'void' && (
                  <div className="space-y-2">
                    <Label htmlFor="void-reason">Lý do hủy mùa (1–500 ký tự)</Label>
                    <Textarea
                      id="void-reason"
                      required
                      maxLength={500}
                      value={reason}
                      onChange={(e) => setReason(e.target.value)}
                    />
                  </div>
                )}
                {commandError && (
                  <p role="alert">
                    {commandError.response || commandError.isAxiosError
                      ? seasonError(commandError)
                      : commandError.message}
                  </p>
                )}
                <DialogFooter>
                  <Button variant="outline" type="button" disabled={busy} onClick={() => setAction(null)}>
                    Hủy
                  </Button>
                  <Button type="submit" disabled={busy}>
                    {busy ? 'Đang xử lý…' : 'Xác nhận'}
                  </Button>
                </DialogFooter>
              </form>
            </DialogContent>
          </Dialog>
        </>
      )}
    </div>
  );
}
export {
  Findings,
  ReadinessView,
  RankReadinessPage,
  SchedulerView,
  RankSchedulerPage,
} from '@/admin/components/season-monitoring';
