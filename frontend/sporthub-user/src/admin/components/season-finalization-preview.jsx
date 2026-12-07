import { AdminReadState } from '@/admin/components/admin-read-state';
import { versionText, runtimeModeText } from '@/services/season-admin-copy';
import { useRef, useState } from 'react';
import { Dialog, DialogContent, DialogTitle, DialogDescription, DialogFooter } from '@/components/ui/dialog';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { seasonError } from '@/services/season-contract';
import { Card, CardContent } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { RankTierBadge, EloValue } from '@/components/shared/rank-tier';
import { SeasonPager, SeasonStatus, localDate, useSeasonRead } from '@/components/shared/season-ui';
import { seasonService } from '@/services/seasonService';
import {
  Flag,
  ShieldCheck,
  CircleHelp,
  LoaderCircle,
  Users,
  CircleCheck,
  Clock3,
  Files,
  Trophy,
  ArrowDownRight,
} from 'lucide-react';

export const previewBlockers = {
  NOT_CLOSING: 'Mùa chưa ở giai đoạn đối soát cuối mùa.',
  END_NOT_REACHED: 'Mùa chưa đến thời điểm kết thúc.',
  MISSING_ACTIVATION_PROOF: 'Thiếu bằng chứng ghi nhận dữ liệu đầu mùa.',
  PENDING_MATCH: 'Còn trận chưa hoàn tất.',
  EMPTY_SEASON_REQUIRES_VOID: 'Mùa không có hoạt động xếp hạng hợp lệ; cần xem xét quy trình hủy mùa rỗng.',
  ENROLLMENT_UNVERIFIED: 'Dữ liệu người chơi và thông số đầu mùa chưa khớp.',
  CANDIDATE_EVIDENCE_REJECTED:
    'Chứng cứ trận đấu, biên nhận hoặc dữ liệu đầu mùa chưa được xác minh đầy đủ. Hãy xem phần kiểm tra điều kiện.',
  SNAPSHOT_PLAN_INVALID: 'Chưa thể lập bản ghi thành tích cuối mùa từ dữ liệu hiện tại.',
};
export function finalizationIntent(p) {
  if (
    !p.canFinalize ||
    !['ACTIVE', 'CLOSING'].includes(p.status) ||
    !Number.isSafeInteger(p.version) ||
    p.version <= 0 ||
    !/^[0-9a-f]{64}$/i.test(p.evidenceFingerprint)
  )
    throw new Error('Cần bản xem trước hợp lệ và quyền chốt mùa hiện tại.');
  return Object.freeze({
    operation: p.status === 'ACTIVE' ? 'complete' : 'finalize',
    expectedVersion: p.version,
    expectedEvidenceFingerprint: p.evidenceFingerprint,
    confirmation: 'FINALIZE_SEASON_V1',
  });
}
export function sendFinalizationIntent(id, original, api = seasonService) {
  const { operation, ...body } = original;
  return operation === 'complete' ? api.complete(id, body) : api.finalize(id, body);
}
export function completionActionState(
  p,
  { loading = false, error = null, busy = false, intent = null } = {}
) {
  if (busy)
    return {
      disabled: true,
      title: 'Đang hoàn tất mùa giải',
      reason: 'Vui lòng chờ máy chủ xác nhận kết quả.',
    };
  if (intent)
    return {
      disabled: true,
      title: 'Cần xác minh kết quả yêu cầu trước',
      reason: 'Đọc lại trạng thái hoặc gửi lại đúng yêu cầu đã xác nhận ở bên dưới.',
    };
  if (loading || error)
    return {
      disabled: true,
      title: 'Chưa xác nhận điều kiện hiện tại',
      reason: loading
        ? 'Đang tải bản xem trước mới nhất.'
        : 'Không thể xác nhận điều kiện. Hãy tải lại bản xem trước.',
    };
  if (p.status === 'CLOSED')
    return {
      disabled: true,
      title: 'Mùa giải đã hoàn tất',
      reason: 'Thành tích cuối mùa đã được lưu. Không thực hiện reset lần nữa.',
    };
  if (p.status === 'VOIDED')
    return { disabled: true, title: 'Mùa giải đã hủy', reason: 'Mùa đã hủy không thực hiện reset Elo.' };
  if (!['ACTIVE', 'CLOSING'].includes(p.status))
    return {
      disabled: true,
      title: 'Mùa chưa ở giai đoạn hoàn tất',
      reason: 'Kiểm tra trạng thái và dữ liệu mùa giải trước khi tiếp tục.',
    };
  if (p.canFinalize === true) return { disabled: false, title: 'Đủ điều kiện hoàn tất', reason: null };
  if (p.blockers?.includes('END_NOT_REACHED'))
    return { disabled: true, title: 'Chưa đến thời điểm kết thúc', reason: previewBlockers.END_NOT_REACHED };
  if (!p.hasFinalizePermission)
    return {
      disabled: true,
      title: 'Chưa có quyền hoàn tất mùa',
      reason: 'Cần quyền FINALIZE_RANK_SEASONS riêng để xác nhận thao tác.',
    };
  if (!p.controlledFinalizeEnabled && !p.productionFinalizeEnabled)
    return {
      disabled: true,
      title: 'Chưa được phép hoàn tất trên runtime này',
      reason: 'Cấu hình vận hành chưa cho phép hoàn tất mùa này. Liên hệ quản trị vận hành.',
    };
  return {
    disabled: true,
    title: 'Chưa đủ điều kiện hoàn tất',
    reason:
      p.blockers?.map((code) => previewBlockers[code] || 'Cần đối soát dữ liệu từ máy chủ.').join(' ') ||
      'Máy chủ chưa xác nhận đủ điều kiện. Hãy tải lại bản xem trước.',
  };
}
export function CompletionActions({ data: p, sportName, loading, error, busy, intent, onConfirm }) {
  const state = completionActionState(p, { loading, error, busy, intent });
  const terminal = ['CLOSED', 'VOIDED'].includes(p.status);
  const Icon = busy ? LoaderCircle : state.disabled ? CircleHelp : ShieldCheck;
  return (
    <section
      aria-label="Hoàn tất mùa giải"
      aria-busy={busy || loading}
      className={`min-w-0 rounded-2xl border p-5 sm:p-6 ${state.disabled ? 'bg-muted/20' : 'border-primary/30 bg-primary/5'}`}
    >
      <div className="flex items-start gap-3">
        <span className="rounded-xl border bg-background p-2.5">
          <Flag className="size-5 text-foreground" aria-hidden="true" />
        </span>
        <div className="min-w-0 flex-1">
          <h2 className="text-xl font-bold tracking-tight sm:text-2xl">Hoàn tất mùa giải</h2>
          <p className="mt-1 break-words font-medium [overflow-wrap:anywhere]">{p.name}</p>
          <div className="mt-2 flex flex-wrap items-center gap-2 text-sm text-muted-foreground">
            <span>{sportName || `Môn #${p.sportId}`}</span>
            <SeasonStatus status={p.status} />
          </div>
        </div>
      </div>
      <dl className="my-5 grid grid-cols-1 gap-3 min-[380px]:grid-cols-3">
        {[
          ['Người đã tham gia trận', p.matchParticipantCount],
          ['Trận hoàn tất', p.completedMatchCount],
          ['Snapshot dự kiến', p.expectedSnapshotCount],
        ].map(([label, value]) => (
          <div key={label} className="rounded-xl border bg-background/80 p-3">
            <dt className="text-xs font-medium text-muted-foreground sm:text-sm">{label}</dt>
            <dd className="mt-1 text-2xl font-bold tabular-nums">{value ?? 'Chưa xác định'}</dd>
          </div>
        ))}
      </dl>
      <div className="flex flex-col gap-4 border-t pt-4 xl:flex-row xl:items-center xl:justify-between">
        <div className="min-w-0 space-y-1">
          <p id="completion-action-status" role="status" className="flex items-center gap-2 font-semibold">
            <Icon
              className={`size-4 shrink-0 ${busy ? 'animate-spin motion-reduce:animate-none' : ''}`}
              aria-hidden="true"
            />
            {state.title}
          </p>
          {state.reason && (
            <p
              id="completion-action-reason"
              className="max-w-2xl text-sm leading-relaxed text-muted-foreground"
            >
              {state.reason}
            </p>
          )}
        </div>
        {!terminal && (
          <Button
            size="lg"
            variant={state.disabled ? 'outline' : 'default'}
            className="h-auto min-h-12 w-full gap-2 whitespace-normal px-5 py-3 text-left text-base font-semibold motion-reduce:transition-none xl:w-auto"
            disabled={state.disabled}
            aria-describedby={`completion-action-status${state.reason ? ' completion-action-reason' : ''}`}
            onClick={onConfirm}
          >
            <Flag className="size-5" aria-hidden="true" />
            Kết thúc mùa giải &amp; Reset Elo 50%
          </Button>
        )}
      </div>
    </section>
  );
}
export const canConfirmSeason = (name, typed, busy = false) =>
  !busy && typeof name === 'string' && name.length > 0 && typed === name;
export function CompletionConfirmation({
  id,
  confirm,
  typed,
  busy,
  onTyped,
  onCancel,
  onSubmit,
  onOpenChange,
}) {
  return (
    <Dialog open={!!confirm} onOpenChange={onOpenChange}>
      <DialogContent showCloseButton={!busy}>
        <DialogTitle>Xác nhận chốt mùa #{id}</DialogTitle>
        <DialogDescription>
          Thành tích cuối mùa sẽ được lưu bất biến. Elo hiện tại của tất cả người chơi trong môn sẽ giảm 50%
          theo cách làm tròn của máy chủ; các bộ đếm tích lũy giữ nguyên.
        </DialogDescription>
        <Label htmlFor="finalize-season-name">Nhập chính xác tên mùa: {confirm?.name}</Label>
        <Input
          id="finalize-season-name"
          value={typed}
          disabled={busy}
          onChange={(e) => onTyped(e.target.value)}
        />
        <DialogFooter>
          <Button variant="outline" disabled={busy} onClick={onCancel}>
            Hủy
          </Button>
          <Button
            disabled={!canConfirmSeason(confirm?.name, typed, busy)}
            onClick={() => onSubmit(confirm.body)}
          >
            {busy ? 'Đang chốt…' : 'Xác nhận chốt mùa'}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
export function previewState(p) {
  if (p.status === 'CLOSED') return 'Mùa đã chốt. Bản xem trước không thay thế thành tích cuối mùa đã lưu.';
  if (p.status === 'VOIDED') return 'Mùa đã hủy, không tạo thành tích cuối mùa hoặc giảm Elo.';
  if (p.pendingMatchCount > 0) return 'Mùa còn trận chưa hoàn tất.';
  if (p.blockers?.includes('EMPTY_SEASON_REQUIRES_VOID')) return 'Mùa rỗng cần xem xét quy trình hủy mùa.';
  return p.candidateGatePassed
    ? p.canFinalize
      ? 'Máy chủ xác nhận đủ điều kiện hoàn tất mùa.'
      : 'Dữ liệu đã được kiểm chứng. Quyền hoàn tất và cấu hình vận hành được xác minh riêng.'
    : 'Dữ liệu chưa đủ điều kiện chốt mùa.';
}
export function PreviewKpiSummary({ data = {}, loading = false, error = null }) {
  const metrics = [
    { key: 'matchParticipantCount', label: 'Người đã tham gia trận', Icon: Users },
    { key: 'completedMatchCount', label: 'Trận hoàn tất', Icon: CircleCheck },
    { key: 'pendingMatchCount', label: 'Trận chưa hoàn tất', Icon: Clock3 },
    { key: 'expectedSnapshotCount', label: 'Số bản ghi thành tích cuối mùa dự kiến', Icon: Files },
    { key: 'totalEloBefore', label: 'Tổng Elo cuối mùa', Icon: Trophy },
    { key: 'totalEloAfter', label: 'Tổng Elo dự kiến sau giảm 50%', Icon: ArrowDownRight },
  ];
  return (
    <section aria-label="Tổng quan kết quả cuối mùa" aria-busy={loading} className="space-y-4">
      <h4 className="text-base font-semibold tracking-tight sm:text-lg">Tổng quan kết quả cuối mùa</h4>
      {loading && (
        <p role="status" className="text-sm text-muted-foreground">
          Đang tải thống kê mới nhất…
        </p>
      )}
      {!loading && error && (
        <p className="text-sm text-muted-foreground">Chưa thể tải thống kê. Hãy thử tải lại bản xem trước.</p>
      )}
      <dl className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-3 sm:gap-4">
        {metrics.map(({ key, label, Icon }) => {
          const value = loading || error ? null : data[key];
          const verified =
            !loading &&
            !error &&
            key === 'pendingMatchCount' &&
            value === 0 &&
            data.candidateGatePassed === true;
          return (
            <Card
              key={key}
              className={`min-w-0 gap-0 p-4 sm:p-5 ${verified ? 'bg-primary/5 ring-primary/25' : 'bg-card'}`}
            >
              <dt className="flex items-start gap-3 text-sm font-medium leading-relaxed text-muted-foreground">
                <span
                  className={`shrink-0 rounded-lg border p-2 ${verified ? 'border-primary/20 bg-primary/10 text-primary' : 'border-border bg-muted/50 text-foreground'}`}
                >
                  <Icon className="size-4" aria-hidden="true" />
                </span>
                <span className="min-w-0 pt-1 break-words">{label}</span>
              </dt>
              <dd className="mt-4 min-w-0 break-words font-bold tracking-tight tabular-nums">
                <span
                  className={
                    value == null ? 'text-base text-muted-foreground' : 'text-3xl text-foreground sm:text-4xl'
                  }
                >
                  {value ?? 'Chưa xác định'}
                </span>
                {verified && (
                  <span className="mt-2 flex items-center gap-1.5 text-xs font-medium tracking-normal text-primary">
                    <ShieldCheck className="size-3.5" aria-hidden="true" />
                    Dữ liệu đã được xác minh
                  </span>
                )}
              </dd>
            </Card>
          );
        })}
      </dl>
    </section>
  );
}
export function PreviewProjection({ data: p, sportName, onPage, refresh, loading, error }) {
  const terminal = ['CLOSED', 'VOIDED'].includes(p.status);
  return (
    <div className="space-y-5 min-w-0">
      <p className="break-words font-semibold">
        {p.name} · {sportName || `Môn #${p.sportId}`}
      </p>
      <div className="flex flex-wrap items-center gap-3 text-sm">
        <SeasonStatus status={p.status} />
        <span>Phiên bản dữ liệu: {versionText(p.version)}</span>
      </div>
      <p role="status" className="rounded-xl border bg-muted/40 p-4 font-medium">
        {previewState(p)}
      </p>
      {typeof p.runtimeMode === 'string' && (
        <p className="text-sm text-muted-foreground">
          Chế độ từ máy chủ: {runtimeModeText(p.runtimeMode)} ({p.runtimeMode}).
        </p>
      )}
      <p className="text-sm text-muted-foreground">
        Đây là bản xem trước. Điều kiện chốt mùa sẽ được kiểm tra lại khi thực hiện. Kiểm tra dữ liệu thành
        công không phải là quyền hoặc phê duyệt chốt mùa.
      </p>
      <PreviewKpiSummary data={p} loading={loading} error={error} />
      {!terminal && p.blockers?.length > 0 && (
        <section aria-label="Vấn đề cần xử lý">
          <h4 className="font-semibold">Vấn đề cần xử lý</h4>
          <ul className="list-disc pl-5 space-y-2 text-sm">
            {p.blockers.map((code) => (
              <li key={code}>
                {previewBlockers[code] || 'Có vấn đề dữ liệu chưa xác định. Cần quản trị viên đối soát.'}
              </li>
            ))}
          </ul>
        </section>
      )}
      {!terminal && p.candidateGatePassed && (
        <>
          <p className="text-sm text-muted-foreground">
            Thống kê dưới đây chỉ tính trong mùa này. Điểm dự kiến do máy chủ cung cấp; dữ liệu hiện tại chưa
            bị thay đổi.
          </p>
          <p className="text-xs text-muted-foreground sm:hidden">
            Cuộn ngang để xem điểm Elo và đầy đủ thống kê.
          </p>
          <div
            tabIndex={0}
            role="region"
            aria-label="Xếp hạng dự kiến, có thể cuộn ngang"
            className="overflow-x-auto rounded-lg focus-visible:outline-2 focus-visible:outline-ring"
          >
            <table className="w-full min-w-[850px] text-left text-sm">
              <caption className="sr-only">Bảng xếp hạng dự kiến cuối mùa</caption>
              <thead>
                <tr className="border-b">
                  {[
                    'Hạng',
                    'Người chơi',
                    'Bậc cuối mùa',
                    'Elo cuối mùa',
                    'Elo sau giảm 50%',
                    'Trận',
                    'Thắng',
                    'Thua',
                    'Hòa',
                  ].map((label) => (
                    <th scope="col" key={label} className="p-3 whitespace-nowrap">
                      {label}
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody>
                {p.items.map((r) => (
                  <tr key={r.userId} className="border-b hover:bg-muted/40">
                    <td className="p-3 tabular-nums font-semibold">#{r.finalPosition}</td>
                    <td className="p-3 whitespace-nowrap">Người chơi #{r.userId}</td>
                    <td className="p-3">
                      <RankTierBadge tier={r.finalTier} />
                    </td>
                    <td className="p-3">
                      <EloValue value={r.finalRating} tier={r.finalTier} />
                    </td>
                    <td className="p-3 font-semibold tabular-nums">{r.nextSeasonInitialRating}</td>
                    {['rankedMatches', 'wins', 'losses', 'draws'].map((k) => (
                      <td key={k} className="p-3 tabular-nums">
                        {r[k]}
                      </td>
                    ))}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          {!p.items.length && <p>Chưa có người chơi trong trang này.</p>}
          <SeasonPager
            total={p.total}
            page={p.page}
            size={p.size}
            label="Phân trang kết quả xem trước"
            noun="người chơi"
            onPage={onPage}
          />
        </>
      )}
      <div className="flex flex-wrap items-center gap-3">
        <Button variant="outline" onClick={refresh}>
          Tải lại bản xem trước
        </Button>
        <p className="text-sm text-muted-foreground">Thời điểm xem trước: {localDate(p.capturedAtUtc)}</p>
      </div>
      <details className="rounded-lg border p-3 text-sm">
        <summary className="cursor-pointer rounded focus-visible:outline-2 focus-visible:outline-ring">
          Thông tin kỹ thuật
        </summary>
        <dl className="mt-3 space-y-2 [overflow-wrap:anywhere]">
          <dt>Mã xác minh dữ liệu</dt>
          <dd className="font-mono">{p.evidenceFingerprint}</dd>
          <dt>Chính sách</dt>
          <dd>{p.policyId}</dd>
        </dl>
      </details>
    </div>
  );
}
export function SeasonFinalizationPreview({ id, sportName, revision = 0, onFinalized, onError }) {
  const [page, setPage] = useState(1),
    [reload, setReload] = useState(0);
  const [confirm, setConfirm] = useState(null),
    [typed, setTyped] = useState(''),
    [intent, setIntent] = useState(null),
    [busy, setBusy] = useState(false),
    [message, setMessage] = useState(null);
  const locked = useRef(false);
  const read = useSeasonRead(
    () => seasonService.completionPreview(id, { page, size: 20 }),
    [id, page, revision, reload]
  );
  const refresh = () => {
    setPage(1);
    setReload((n) => n + 1);
  };
  async function submit(original) {
    if (locked.current) return;
    locked.current = true;
    setBusy(true);
    setMessage(null);
    setIntent(original);
    try {
      const result = await sendFinalizationIntent(id, original);
      if (!['Finalized', 'AlreadyFinalized'].includes(result.code))
        throw new Error('Chưa xác nhận được kết quả. Hãy đọc lại trạng thái trước khi tiếp tục.');
      setIntent(null);
      setConfirm(null);
      setMessage('Đã chốt mùa. Thành tích và nhật ký chốt mùa đã được lưu tại máy chủ.');
      await onFinalized?.();
      refresh();
    } catch (error) {
      const status = error.response?.status;
      setConfirm(null);
      if ([400, 401, 403, 409, 503].includes(status)) {
        setIntent(null);
        setConfirm(null);
      }
      setMessage(
        status === 503
          ? 'Chức năng chốt mùa chưa khả dụng trên runtime hiện tại.'
          : error.response || error.isAxiosError
            ? seasonError(error)
            : error.message
      );
      onError?.(error);
      refresh();
    } finally {
      locked.current = false;
      setBusy(false);
    }
  }
  return (
    <Card>
      <CardContent className="space-y-6 min-w-0">
        {read.data && (
          <CompletionActions
            data={read.data}
            sportName={sportName}
            loading={read.loading}
            error={read.error}
            busy={busy}
            intent={intent}
            onConfirm={() => {
              setTyped('');
              setConfirm({ name: read.data.name, body: finalizationIntent(read.data) });
            }}
          />
        )}
        <h3 className="text-lg font-semibold">Xem trước kết quả chốt mùa</h3>
        <AdminReadState loading={read.loading} error={read.error} retry={read.retry} />
        {read.data ? (
          <PreviewProjection
            data={read.data}
            sportName={sportName}
            onPage={setPage}
            refresh={refresh}
            loading={read.loading}
            error={read.error}
          />
        ) : (
          (read.loading || read.error) && <PreviewKpiSummary loading={read.loading} error={read.error} />
        )}
        {message && (
          <p role="status" className="rounded-lg border p-3 text-sm">
            {message}
          </p>
        )}
        {intent && !busy && (
          <div className="space-y-3 rounded-lg border p-3">
            <p role="alert">
              Kết quả ghi chưa được xác nhận. Đọc lại trạng thái hoặc gửi lại đúng yêu cầu đã xác nhận; không
              tạo yêu cầu chốt mới.
            </p>
            <Button
              variant="outline"
              disabled={busy}
              onClick={() => {
                onFinalized?.();
                refresh();
              }}
            >
              Đọc lại trạng thái
            </Button>
            {(read.data?.controlledFinalizeEnabled || read.data?.productionFinalizeEnabled) &&
              read.data?.hasFinalizePermission && (
                <Button disabled={busy} onClick={() => submit(intent)}>
                  Gửi lại yêu cầu đã xác nhận
                </Button>
              )}
          </div>
        )}
        <CompletionConfirmation
          id={id}
          confirm={confirm}
          typed={typed}
          busy={busy}
          onTyped={setTyped}
          onCancel={() => setConfirm(null)}
          onSubmit={submit}
          onOpenChange={(open) => {
            if (!open && !busy) setConfirm(null);
          }}
        />
      </CardContent>
    </Card>
  );
}
