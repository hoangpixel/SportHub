import { AdminReadState } from '@/admin/components/admin-read-state';
import { finalizeNotice, technicalView, runtimeModeText } from '@/services/season-admin-copy';
import { previewBlockers } from '@/admin/components/season-finalization-preview';
import './season-admin.css';
import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';

import {
  ArrowLeft,
  ArrowUpRight,
  CalendarClock,
  CircleHelp,
  Clock3,
  ListChecks,
  RefreshCw,
  Server,
  ShieldCheck,
  Timer,
  Trophy,
} from 'lucide-react';

import { Card, CardContent } from '@/components/ui/card';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { localDate, SeasonPager, useSeasonRead } from '@/components/shared/season-ui';
import { seasonService as api } from '@/services/seasonService';
import { getPublicSports } from '@/services/sportService';
import { seasonLabels } from '@/services/season-contract';

import {
  actionText,
  activityText,
  diagnosticText,
  installationText,
  lifecycleText,
  needsReview,
  outcomeText,
  readinessText,
} from '@/services/season-monitoring-copy';

const linkClass =
  'inline-flex items-center gap-2 rounded-md text-primary underline underline-offset-4 focus-visible:outline-2 focus-visible:outline-ring';
const finalNotice = finalizeNotice;
const sportsRead = () => getPublicSports().then((r) => r.data);

function IconTile({ icon: Icon }) {
  return (
    <span className="inline-flex size-10 shrink-0 items-center justify-center rounded-xl bg-primary/10 text-primary">
      <Icon size={20} aria-hidden="true" />
    </span>
  );
}

function StatusBadge({ children }) {
  return (
    <Badge
      variant="outline"
      className="h-auto max-w-full shrink whitespace-normal py-1 text-left leading-relaxed"
    >
      {children}
    </Badge>
  );
}

function Metric({ icon, label, value, hint }) {
  return (
    <Card>
      <CardContent className="flex items-start gap-3">
        <IconTile icon={icon} />
        <div className="min-w-0">
          <dl>
            <dt className="text-sm text-muted-foreground">{label}</dt>
            <dd className="mt-1 text-xl font-bold leading-snug [overflow-wrap:anywhere]">{value}</dd>
          </dl>
          {hint && <p className="mt-1 text-xs leading-relaxed text-muted-foreground">{hint}</p>}
        </div>
      </CardContent>
    </Card>
  );
}

function Technical({ value }) {
  return (
    <details className="rounded-lg border p-3 text-xs">
      <summary className="cursor-pointer rounded-sm font-medium text-muted-foreground focus-visible:outline-2 focus-visible:outline-ring">
        Thông tin kỹ thuật
      </summary>
      <pre className="mt-3 whitespace-pre-wrap break-words font-mono [overflow-wrap:anywhere]">
        {JSON.stringify(technicalView(value), null, 2)}
      </pre>
    </details>
  );
}

function Notice({ children, title = 'Hoàn tất mùa giải' }) {
  return (
    <div className="flex items-start gap-3 rounded-xl border bg-muted/40 p-4 text-sm leading-relaxed">
      <CircleHelp className="mt-0.5 shrink-0 text-muted-foreground" size={18} aria-hidden="true" />
      <div>
        <h3 className="font-semibold">{title}</h3>
        <p className="mt-1 text-muted-foreground">{children}</p>
      </div>
    </div>
  );
}

export function RuntimeNotice({ mode }) {
  return (
    <Notice>
      {finalNotice}
      {typeof mode === 'string' && mode.length > 0 && (
        <span className="mt-2 block">
          Chế độ từ máy chủ: {runtimeModeText(mode)} ({mode}).
        </span>
      )}
      <span className="mt-2 block">Thông tin giám sát không xác nhận quyền hoàn tất của từng mùa.</span>
    </Notice>
  );
}

function MonitoringHeader({ scheduler = false, children }) {
  return (
    <header className="space-y-4">
      <Link to="/admin/rank-seasons" className={`${linkClass} text-sm`}>
        <ArrowLeft size={16} aria-hidden="true" />
        Quản lý mùa giải
      </Link>
      <div className="flex flex-wrap items-start justify-between gap-4">
        <div className="subpage-heading-accent max-w-2xl space-y-2">
          <p className="text-sm font-semibold text-primary">CÔNG CỤ QUẢN TRỊ NÂNG CAO</p>
          <h1 className="text-2xl font-bold tracking-tight sm:text-3xl">
            {scheduler ? 'Theo dõi lịch tự động' : 'Kiểm tra điều kiện mùa giải'}
          </h1>
          <p className="text-sm leading-relaxed text-muted-foreground sm:text-base">
            {scheduler
              ? 'Theo dõi quá trình tự động chuyển trạng thái mùa giải theo thời gian đã thiết lập.'
              : 'Xem tình trạng dữ liệu và các điều kiện cần đáp ứng trước khi hoàn tất mùa giải.'}
          </p>
        </div>
        {children}
      </div>
    </header>
  );
}

export function Findings({ findings = [] }) {
  return (
    <ul className="space-y-3">
      {findings.map((f, i) => {
        const [title, description] = diagnosticText(f.code);
        return (
          <li key={i} className="rounded-xl border bg-muted/20 p-4 text-sm leading-relaxed">
            <div className="flex flex-wrap items-center gap-2">
              <strong>{title}</strong>
              <StatusBadge>{f.blocksEvidence ? 'Cần xử lý' : 'Thông tin'}</StatusBadge>
            </div>
            <p className="mt-1 text-muted-foreground">{description}</p>
            <div className="mt-3">
              <Technical value={f} />
            </div>
          </li>
        );
      })}
    </ul>
  );
}

function ReadinessOverview({ data }) {
  const items = data.items || [];

  return (
    <>
      <div className="grid gap-4 sm:grid-cols-3">
        <Metric
          icon={Trophy}
          label="Tổng số môn được đánh giá"
          value={data.total ?? '—'}
          hint="Toàn bộ kết quả theo bộ lọc hiện tại"
        />
        <Metric
          icon={ListChecks}
          label="Môn cần xử lý hoặc xác minh"
          value={items.filter((s) => needsReview(s.dataReadiness)).length}
          hint="Chỉ tính các môn trên trang này"
        />
        <Metric
          icon={ShieldCheck}
          label="Môn có dữ liệu nhất quán"
          value={items.filter((s) => s.dataReadiness === 'EVIDENCE_CONSISTENT').length}
          hint="Chỉ tính các môn trên trang này"
        />
      </div>
      <p className="text-xs leading-relaxed text-muted-foreground">
        Kết quả tổng hợp theo môn thể thao. Các vấn đề riêng của từng mùa cần được xem trong chi tiết mùa; số
        liệu trên trang không đại diện toàn bộ các mùa.
      </p>
    </>
  );
}

function SportResult({ sport, sports }) {
  const [title, description] = readinessText(sport.dataReadiness);
  const name = sports.find((s) => s.id === sport.id)?.name || `Môn thể thao #${sport.id}`;

  return (
    <Card>
      <CardContent className="space-y-4">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div className="flex min-w-0 items-start gap-3">
            <IconTile icon={Trophy} />
            <div className="min-w-0">
              <h3 className="text-lg font-semibold [overflow-wrap:anywhere]">{name}</h3>
              <p className="mt-1 text-sm text-muted-foreground">
                {sport.seasonCount ?? 'Chưa rõ số'} mùa giải · {sport.matchCount ?? 'Chưa rõ số'} trận đấu
              </p>
            </div>
          </div>
          <StatusBadge>{title}</StatusBadge>
        </div>
        <p className="text-sm leading-relaxed text-muted-foreground">{description}</p>
        <div className="flex flex-wrap items-center justify-between gap-3 border-t pt-4">
          <p className="text-sm font-medium">
            {sport.findingCount ?? sport.findings?.length ?? 'Chưa rõ số'} ghi nhận kiểm tra
          </p>
          <span className="text-xs text-muted-foreground">{installationText(sport.installationProfile)}</span>
        </div>
        <details className="group rounded-xl border p-4 text-sm">
          <summary className="cursor-pointer rounded-sm font-semibold focus-visible:outline-2 focus-visible:outline-ring">
            Xem chi tiết kiểm tra môn
          </summary>
          <div className="mt-4 space-y-4">
            <Findings findings={sport.findings} />
            {!sport.findings?.length && (
              <p className="text-muted-foreground">
                Chưa có mô tả vấn đề chi tiết ở cấp môn. Xem từng mùa trong danh sách quản lý để kiểm tra
                thêm.
              </p>
            )}
            {sport.findingCount > sport.findings?.length && (
              <p className="text-muted-foreground">
                Đang hiển thị {sport.findings.length} / {sport.findingCount} ghi nhận do giới hạn dữ liệu trả
                về.
              </p>
            )}
            <Link className={linkClass} to="/admin/rank-seasons">
              Xem danh sách mùa giải
              <ArrowUpRight size={16} aria-hidden="true" />
            </Link>
            <Technical
              value={{
                id: sport.id,
                dataReadiness: sport.dataReadiness,
                installationProfile: sport.installationProfile,
              }}
            />
          </div>
        </details>
      </CardContent>
    </Card>
  );
}

function SeasonReadiness({ data }) {
  const fields = [
    ['Trạng thái mùa', seasonLabels[data.status] || 'Chưa xác định'],
    ['Bước xử lý', lifecycleText(data.lifecycle)],
    ['Bằng chứng kích hoạt mùa', localDate(data.activationProof)],
    ['Hoạt động thi đấu', activityText(data.activity)],
    ['Dữ liệu xác minh', data.evidenceConsistent === true ? 'Nhất quán' : 'Chưa được xác nhận'],
    ['Điều kiện dữ liệu', data.candidateGateEligible === true ? 'Đã đạt' : 'Chưa đạt'],
    ['Xác nhận hoàn tất mùa', 'Xem tại trang chi tiết mùa'],
    ['Người chơi có dữ liệu đầu mùa', data.enrollmentCount ?? '—'],
    ['Trận đã gắn mùa', data.boundMatchCount ?? '—'],
    ['Trận đã hoàn tất', data.completedMatchCount ?? '—'],
    ['Trận chưa hoàn tất', data.pendingMatchCount ?? '—'],
    ['Lượt đi tiếp không qua thi đấu chưa gắn mùa', data.observedUnboundWalkovers ?? '—'],
  ];

  return (
    <>
      <Card>
        <CardContent>
          <dl className="grid gap-5 sm:grid-cols-2 lg:grid-cols-3">
            {fields.map(([label, value]) => (
              <div key={label}>
                <dt className="text-sm text-muted-foreground">{label}</dt>
                <dd className="mt-1 text-sm font-semibold leading-relaxed">{value}</dd>
              </div>
            ))}
          </dl>
        </CardContent>
      </Card>
      <section className="space-y-3" aria-label="Các vấn đề của mùa giải">
        <h3 className="font-semibold">Kết quả kiểm tra mùa #{data.seasonId}</h3>
        <Findings findings={data.findings} />
      </section>
      {[
        ['Dữ liệu xếp hạng', data.ranks],
        ['Trận đấu', data.matches],
      ].map(([title, group]) => (
        <section key={title} className="space-y-3">
          <h3 className="font-semibold">
            {title} · {group?.total ?? group?.items?.length ?? 0} kết quả
          </h3>
          {group?.items?.map((row) => (
            <details key={row.id} className="rounded-xl border p-4 text-sm">
              <summary className="cursor-pointer rounded-sm focus-visible:outline-2 focus-visible:outline-ring">
                {title} #{row.id}
                {row.userId ? ` · Người chơi #${row.userId}` : ''}
              </summary>
              <div className="mt-3 space-y-3">
                <Findings findings={row.findings} />
                <Technical value={row} />
              </div>
            </details>
          ))}
        </section>
      ))}
      <Technical
        value={{
          status: data.status,
          lifecycle: data.lifecycle,
          activity: data.activity,
          dataReadiness: data.dataReadiness,
          readConsistency: data.readConsistency,
        }}
      />
    </>
  );
}

export function ReadinessView({ data, sports = [] }) {
  const isSeason = !!data.seasonId;
  const empty =
    !isSeason &&
    (data.total === 0 ||
      data.dataReadiness === 'NOT_ESTABLISHED_NO_DATA' ||
      (data.items?.length > 0 &&
        data.total === data.items.length &&
        data.items.every((s) => s.seasonCount === 0)));
  return (
    <div className="space-y-5 [overflow-wrap:anywhere]">
      {!isSeason && <ReadinessOverview data={data} />}
      <RuntimeNotice mode={data.runtimeMode} />
      <div className="space-y-2">
        <p className="text-xs text-muted-foreground">Đánh giá lúc {localDate(data.capturedAtUtc)}</p>
        {!empty && (
          <>
            <h2 className="text-lg font-semibold">{readinessText(data.dataReadiness)[0]}</h2>
            <p className="text-sm leading-relaxed text-muted-foreground">
              {needsReview(data.dataReadiness)
                ? 'Dữ liệu có mục cần đối soát. Xem các ghi nhận bên dưới; quyền hoàn tất được xác minh riêng tại trang chi tiết mùa.'
                : readinessText(data.dataReadiness)[1]}
            </p>
          </>
        )}
      </div>
      {empty && (
        <Card>
          <CardContent className="space-y-2 py-5">
            <CircleHelp className="text-muted-foreground" aria-hidden="true" />
            <h2 className="font-semibold">Chưa có dữ liệu mùa giải để kiểm tra.</h2>
            <p className="text-sm text-muted-foreground">
              Chưa thể kết luận điều kiện dữ liệu. Bạn có thể xem danh sách mùa giải để kiểm tra lịch đã tạo.
            </p>
          </CardContent>
        </Card>
      )}
      {isSeason ? (
        <SeasonReadiness data={data} />
      ) : (
        <section aria-label="Kết quả theo môn" className="space-y-4">
          {data.items?.map((s) => (
            <SportResult key={s.id} sport={s} sports={sports} />
          ))}
        </section>
      )}
    </div>
  );
}

export function ReadinessPanel({ id, revision, onData, onForbidden }) {
  const [page, setPage] = useState(1);

  const state = useSeasonRead(
    () =>
      api.readiness(id, {
        page,
        size: 10,
      }),
    [id, page, revision]
  );

  const sports = useSeasonRead(sportsRead);

  useEffect(() => {
    onData?.(state.data);

    if (state.error?.response?.status === 403) onForbidden?.(state.error);
  }, [state.data, state.error, onData, onForbidden]);

  return (
    <section className="space-y-5" aria-label="Kiểm tra điều kiện mùa giải" aria-busy={state.loading}>
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h2 className="flex items-center gap-2 font-semibold">
          <ListChecks size={19} aria-hidden="true" />
          {id ? 'Điều kiện của mùa giải' : 'Tổng quan kiểm tra'}
        </h2>
        <Button variant="outline" onClick={state.retry} disabled={state.loading}>
          <RefreshCw size={16} aria-hidden="true" />
          {state.loading ? 'Đang kiểm tra…' : 'Kiểm tra lại'}
        </Button>
      </div>
      <AdminReadState {...state} />
      {sports.error && (
        <div className="rounded-lg border p-3 text-sm">
          <p>Chưa tải được tên môn. Kết quả vẫn được phân biệt theo mã số môn.</p>
          <Button variant="outline" className="mt-2" disabled={sports.loading} onClick={sports.retry}>
            Tải lại tên môn
          </Button>
        </div>
      )}
      {state.data && (
        <>
          <ReadinessView data={state.data} sports={sports.data || []} />
          <SeasonPager
            total={
              id ? Math.max(state.data.ranks?.total || 0, state.data.matches?.total || 0) : state.data.total
            }
            page={page}
            size={10}
            onPage={setPage}
            disabled={state.loading}
            label={id ? 'Phân trang chi tiết kiểm tra' : 'Phân trang môn được đánh giá'}
          />
        </>
      )}
    </section>
  );
}

export function RankReadinessPage() {
  return (
    <div className="season-admin mx-auto max-w-6xl space-y-7">
      <MonitoringHeader />
      <ReadinessPanel />
    </div>
  );
}

const lifecycleSteps = [
  ['Sắp diễn ra', 'Khi đến thời điểm bắt đầu và dữ liệu hợp lệ, hệ thống kích hoạt mùa.'],
  ['Đang diễn ra', 'Mùa tiếp nhận các trận đấu xếp hạng theo quy tắc hiện hành.'],
  [
    'Đang đối soát',
    'Khi hết hạn mùa, hệ thống ngừng nhận trận xếp hạng mới và chờ xử lý kết quả còn tồn đọng.',
  ],
];

export function SchedulerView({ data }) {
  const tick = data.lastTick;
  const steps = data.automaticFinalizeEnabled
    ? [
        ...lifecycleSteps,
        ['Đã hoàn tất', 'Khi dữ liệu hợp lệ, hệ thống lưu thành tích cuối mùa và áp dụng reset Elo.'],
      ]
    : lifecycleSteps;
  const enabled = data.enabled === true,
    disabled = data.enabled === false;

  return (
    <div className="space-y-6 [overflow-wrap:anywhere]">
      <Card className="border-l-4 border-l-primary">
        <CardContent className="flex items-start gap-4">
          <IconTile icon={CalendarClock} />
          <div className="space-y-2">
            <p className="text-xs font-semibold uppercase tracking-wide text-muted-foreground">
              Trạng thái hiện tại
            </p>
            <h2 className="text-xl font-bold">
              {enabled
                ? 'Lịch tự động đang hoạt động'
                : disabled
                  ? 'Lịch tự động đang tắt'
                  : 'Chưa xác định trạng thái lịch tự động'}
            </h2>
            <p className="max-w-3xl text-sm leading-relaxed text-muted-foreground">
              {enabled
                ? 'Hệ thống đang kiểm tra thời gian mùa giải theo chu kỳ cấu hình.'
                : disabled
                  ? 'Mùa giải sẽ không được tự động chuyển trạng thái bởi bộ xử lý lịch. Quản trị viên vẫn có thể sử dụng các thao tác thủ công được cho phép.'
                  : 'Chưa thể xác nhận lịch tự động có đang hoạt động. Hãy kiểm tra lại dữ liệu máy chủ.'}
            </p>
          </div>
        </CardContent>
      </Card>
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <Metric
          icon={Timer}
          label="Chu kỳ kiểm tra"
          value={
            data.pollIntervalSeconds != null ? `Mỗi ${data.pollIntervalSeconds} giây` : 'Chưa có thông tin'
          }
        />
        <Metric
          icon={ListChecks}
          label="Số mùa tối đa mỗi lượt"
          value={data.batchSize != null ? `${data.batchSize} mùa` : 'Chưa có thông tin'}
        />
        <Metric
          icon={Server}
          label="Máy chủ đang phản hồi"
          value="Máy chủ hiện tại"
          hint="Thông tin chỉ phản ánh máy chủ trả lời yêu cầu này"
        />
        <Metric
          icon={Clock3}
          label="Lần kiểm tra gần nhất"
          value={
            tick
              ? localDate(tick.completedAtUtc || tick.startedAtUtc)
              : 'Chưa có lần kiểm tra nào được ghi nhận'
          }
        />
      </div>
      <Card>
        <CardContent className="space-y-5">
          <div>
            <h2 className="text-lg font-semibold">Lịch tự động làm gì?</h2>
            <p className="mt-1 text-sm text-muted-foreground">
              Sơ đồ mô tả quy trình, không phải trạng thái thực tế của các mùa.
            </p>
          </div>
          <ol className="grid gap-4 md:grid-cols-2 xl:grid-cols-4">
            {steps.map(([title, description], i) => (
              <li key={title} className="relative rounded-xl border bg-muted/20 p-4">
                <span
                  className="mb-3 flex size-8 items-center justify-center rounded-full bg-primary/10 font-bold text-primary"
                  aria-hidden="true"
                >
                  {i + 1}
                </span>
                <h3 className="font-semibold">{title}</h3>
                <p className="mt-2 text-sm leading-relaxed text-muted-foreground">{description}</p>
              </li>
            ))}
          </ol>
          <Notice title="Phạm vi tự động">
            {data.automaticFinalizeEnabled
              ? 'Lịch xử lý mùa giải hợp lệ của tất cả các môn. Hệ thống kiểm tra lại các mùa đang đối soát trong các lượt sau.'
              : 'Tự động chốt mùa đang tắt trên máy chủ này.'}
          </Notice>
        </CardContent>
      </Card>
      <section className="space-y-4" aria-label="Lịch sử hoạt động">
        <div className="space-y-1">
          <h2 className="text-lg font-semibold">Hoạt động trong lần kiểm tra gần nhất</h2>
          <p className="text-sm leading-relaxed text-muted-foreground">
            Chỉ hiển thị lượt gần nhất trên máy chủ đang phản hồi, không phải lịch sử của toàn bộ hệ thống.
          </p>
        </div>
        {!tick ? (
          <Card>
            <CardContent className="py-4 text-sm text-muted-foreground">
              Chưa ghi nhận lần kiểm tra tự động nào.
            </CardContent>
          </Card>
        ) : (
          <>
            <div className="flex flex-wrap gap-2">
              <StatusBadge>
                {tick.cancelled
                  ? 'Lần kiểm tra đã dừng'
                  : tick.completedAtUtc
                    ? 'Đã kết thúc lượt kiểm tra'
                    : 'Chưa ghi nhận thời gian kết thúc'}
              </StatusBadge>
              <StatusBadge>
                {tick.items?.filter((i) => i.changed).length ?? 0} lượt chuyển trạng thái
              </StatusBadge>
            </div>
            {!tick.items?.length && (
              <p className="rounded-xl border p-4 text-sm text-muted-foreground">
                Chưa có thông tin hoạt động để hiển thị.
              </p>
            )}
            <ul className="space-y-3">
              {tick.items?.map((item, i) => {
                const [title, description] = outcomeText(item.outcome);
                return (
                  <li key={i}>
                    <Card>
                      <CardContent className="space-y-3">
                        <div className="flex flex-wrap items-start justify-between gap-2">
                          <div>
                            <Link
                              className={`${linkClass} font-semibold`}
                              to={`/admin/rank-seasons/${item.seasonId}`}
                            >
                              Mùa #{item.seasonId}
                              <ArrowUpRight size={15} aria-hidden="true" />
                            </Link>
                            <p className="mt-1 text-xs text-muted-foreground">
                              {actionText(item.action)}
                              {item.sportId != null ? ` · Môn #${item.sportId}` : ''}
                            </p>
                          </div>
                          <p className="text-xs text-muted-foreground">
                            Lượt kiểm tra: {localDate(tick.startedAtUtc)}
                          </p>
                        </div>
                        <div>
                          <h3 className="text-sm font-semibold">{title}</h3>
                          <p className="mt-1 text-sm leading-relaxed text-muted-foreground">{description}</p>
                          {item.blockers?.length > 0 && (
                            <ul className="mt-2 list-disc space-y-1 pl-5 text-sm">
                              {item.blockers.map((blocker) => (
                                <li key={blocker}>{previewBlockers[blocker] ?? blocker}</li>
                              ))}
                            </ul>
                          )}
                        </div>
                        <Technical value={item} />
                      </CardContent>
                    </Card>
                  </li>
                );
              })}
            </ul>
          </>
        )}
      </section>
      <Card>
        <CardContent className="space-y-4">
          <h2 className="flex items-center gap-2 text-lg font-semibold">
            <CircleHelp size={19} aria-hidden="true" />
            Lưu ý khi sử dụng
          </h2>
          <ul className="list-disc space-y-2 pl-5 text-sm leading-relaxed text-muted-foreground">
            <li>
              Trang chỉ xem trạng thái, không bật hoặc tắt lịch. Muốn kích hoạt lịch tự động, cần cấu hình máy
              chủ theo quy trình vận hành.
            </li>
            <li>
              {"Khi một mùa bị chặn, xem "}
              <Link className={linkClass} to="/admin/rank-seasons/readiness">
                Kiểm tra điều kiện mùa giải
              </Link>
              .
            </li>
            <li>Quản trị viên xem xét thủ công các mùa rỗng hoặc mùa quá hạn chưa từng kích hoạt.</li>
          </ul>
          <RuntimeNotice mode={data.runtimeMode} />
          <Technical
            value={{
              instanceId: data.instanceId,
              lastTickInstanceId: tick?.instanceId,
              enabled: data.enabled,
            }}
          />
        </CardContent>
      </Card>
    </div>
  );
}

export function RankSchedulerPage() {
  const state = useSeasonRead(api.scheduler);
  return (
    <div className="season-admin mx-auto max-w-6xl space-y-7">
      <MonitoringHeader scheduler>
        <Button variant="outline" onClick={state.retry} disabled={state.loading}>
          <RefreshCw size={16} aria-hidden="true" />
          {state.loading ? 'Đang kiểm tra…' : 'Kiểm tra lại'}
        </Button>
      </MonitoringHeader>
      <div aria-busy={state.loading}>
        <AdminReadState {...state} />
        {state.data && <SchedulerView data={state.data} />}
      </div>
    </div>
  );
}
