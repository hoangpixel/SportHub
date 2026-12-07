import { useState } from 'react';
import AccountLayout from '@/user/components/account-layout';
import { ProfileSeasonEntry } from '@/user/components/profile-season-history';
import { Card, CardContent } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogHeader, DialogTitle, DialogDescription } from '@/components/ui/dialog';
import { SportPicker } from '@/components/shared/sport-picker';
import { SeasonPicker } from '@/components/shared/season-picker';
import { ReadState, SeasonPager, SeasonStatus, useSeasonRead } from '@/components/shared/season-ui';
import { EloValue } from '@/components/shared/rank-tier';
import { RankBadge } from '@/components/shared/rank-emblem';
import { getPublicSports } from '@/services/sportService';
import { seasonService } from '@/services/seasonService';
import {
  defaultProfileSeason,
  ownSelectedSeason,
  participatingSeasons,
  personalStanding,
  seasonWinRate,
  personalSeasonOptions,
} from '@/services/profile-season';
import PersonalMatchHistory, {
  HistoryText,
  MatchResultFilter,
} from '@/user/components/personal-match-history';
import { Swords, Trophy, CircleX, Minus, Activity, Eye } from 'lucide-react';
const loadPersonalSeasons = (params) => personalSeasonOptions(seasonService, params);

export function SeasonHistoryTable({ entries, page, onPage, onDetail }) {
  const size = 10;
  const visible = entries.slice((page - 1) * size, page * size);
  const position = (s) =>
    Number.isSafeInteger(s?.position) && s.position > 0 ? `#${s.position}` : 'Chưa xếp hạng';
  const elo = (s) => (s ? <EloValue value={s.ratingPoints} tier={s.rankTier} /> : '—');
  const tier = (s) => (s ? <RankBadge tier={s.rankTier} size="md" /> : '—');
  const action = (entry) => (
    <Button
      variant="outline"
      className="h-auto min-h-9 max-w-full whitespace-normal"
      aria-label={`Xem chi tiết ${entry.season.name}`}
      onClick={() => onDetail(entry)}
    >
      <Eye className="size-4" aria-hidden="true" />
      Chi tiết
    </Button>
  );
  return (
    <>
      {!entries.length ? (
        <p role="status" className="rounded-xl border p-5 text-muted-foreground">
          Chưa có thành tích mùa giải phù hợp. Bạn vẫn có thể chọn mùa để kiểm tra chi tiết.
        </p>
      ) : (
        <>
          <div className="grid gap-4 sm:grid-cols-2 xl:hidden">
            {visible.map((entry) => {
              const s = personalStanding(entry),
                season = entry.season;
              return (
                <article
                  key={season.id}
                  className="min-w-0 space-y-4 rounded-2xl border bg-card p-5"
                  aria-label={`Thành tích ${season.name}`}
                >
                  <div className="space-y-2">
                    <p className="text-xs font-medium text-muted-foreground">
                      {season.sportName || `Môn #${season.sportId}`} · Mùa {season.seasonNumber ?? '—'}
                    </p>
                    <h2 className="break-words text-base font-semibold [overflow-wrap:anywhere]">
                      {season.name}
                    </h2>
                    <SeasonStatus status={season.status} />
                    <p className="text-xs text-muted-foreground">
                      {season.status === 'CLOSED' ? 'Thành tích cuối mùa' : 'Tạm thời trong mùa'}
                    </p>
                  </div>
                  <dl className="grid grid-cols-2 gap-3 rounded-xl bg-muted/30 p-4">
                    <div>
                      <dt className="text-xs text-muted-foreground">Xếp hạng cá nhân</dt>
                      <dd className="mt-1 text-3xl font-bold tracking-tight tabular-nums">{position(s)}</dd>
                    </div>
                    <div>
                      <dt className="text-xs text-muted-foreground">Elo mùa</dt>
                      <dd className="mt-1 text-3xl font-bold tracking-tight tabular-nums">{elo(s)}</dd>
                    </div>
                  </dl>
                  {tier(s)}
                  <p className="text-sm tabular-nums">
                    {s?.rankedMatches ?? '—'} trận · {s?.wins ?? '—'} thắng · {s?.losses ?? '—'}
                    {" thua · "}
                    {s?.draws ?? '—'} hòa
                  </p>
                  <p className="text-xs text-muted-foreground">Tỷ lệ thắng: {seasonWinRate(s)}</p>
                  {action(entry)}
                </article>
              );
            })}
          </div>
          <div className="hidden rounded-xl border xl:block">
            <table className="account-history-table w-full table-fixed text-center text-sm">
              <caption className="sr-only">Thành tích cá nhân theo mùa</caption>
              <colgroup>
                {[28, 13, 20, 23, 16].map((width, i) => (
                  <col key={i} style={{ width: `${width}%` }} />
                ))}
              </colgroup>
              <thead className="bg-muted/40">
                <tr>
                  {['Mùa / Môn thể thao', 'Xếp hạng', 'Elo / Tier', 'Trận / Thành tích', 'Thao tác'].map(
                    (label) => (
                      <th scope="col" key={label} className="p-3 font-semibold">
                        {label}
                      </th>
                    )
                  )}
                </tr>
              </thead>
              <tbody>
                {visible.map((entry) => {
                  const s = personalStanding(entry),
                    season = entry.season;
                  return (
                    <tr key={season.id} className="border-t hover:bg-muted/30">
                      <td className="space-y-2 p-3">
                        <HistoryText
                          value={`${season.sportName || `Môn #${season.sportId}`} · Mùa ${season.seasonNumber ?? '—'}`}
                          label="Môn thể thao"
                          centered
                        />
                        <HistoryText value={season.name} label="Tên mùa giải" centered emphasis />
                        <SeasonStatus status={season.status} />
                        <p className="text-xs text-muted-foreground">
                          {season.status === 'CLOSED' ? 'Thành tích cuối mùa' : 'Tạm thời trong mùa'}
                        </p>
                      </td>
                      <td className="p-3 text-2xl font-bold tracking-tight tabular-nums">{position(s)}</td>
                      <td className="space-y-2 p-3">
                        <p className="text-2xl font-bold tracking-tight tabular-nums">{elo(s)}</p>
                        {tier(s)}
                      </td>
                      <td className="space-y-2 p-3 tabular-nums">
                        <p className="text-base font-semibold">{s?.rankedMatches ?? '—'} trận</p>
                        <p className="text-xs leading-relaxed">
                          {s?.wins ?? '—'} thắng · {s?.losses ?? '—'} thua · {s?.draws ?? '—'} hòa
                        </p>
                        <p className="text-xs text-muted-foreground">Thắng {seasonWinRate(s)}</p>
                      </td>
                      <td className="p-3">{action(entry)}</td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        </>
      )}
      <SeasonPager
        total={entries.length}
        page={page}
        size={size}
        onPage={onPage}
        label="Phân trang lịch sử mùa giải"
        noun="mùa có thành tích"
      />
    </>
  );
}

export function MatchHistorySummary({ entry }) {
  const s = personalStanding(entry);
  return (
    <section aria-label="Tổng hợp thành tích mùa" className="space-y-4">
      {s && (
        <>
          <div>
            <h2 className="text-lg font-semibold">Phong độ trong mùa</h2>
            <p className="mt-1 text-sm text-muted-foreground">
              Tổng hợp theo mùa đã chọn, không thay đổi theo bộ lọc kết quả từng trận.
            </p>
          </div>
          <dl className="grid grid-cols-2 gap-3 lg:grid-cols-5">
            {[
              ['Số trận', s.rankedMatches, Swords],
              ['Thắng', s.wins, Trophy],
              ['Thua', s.losses, CircleX],
              ['Hòa', s.draws, Minus],
              ['Elo mùa', s.ratingPoints, Activity],
            ].map(([label, value, Icon]) => (
              <div key={label} className="min-w-0 rounded-xl border bg-card p-4">
                <dt className="flex items-center gap-2 text-sm text-muted-foreground">
                  <Icon
                    className={`size-4 shrink-0 ${label === 'Thắng' ? 'text-primary' : ''}`}
                    aria-hidden="true"
                  />
                  {label}
                </dt>
                <dd
                  className={`mt-3 break-words font-bold tracking-tight tabular-nums ${value == null ? 'text-sm text-muted-foreground' : 'text-3xl text-foreground'}`}
                >
                  {value ?? 'Chưa xác định'}
                </dd>
              </div>
            ))}
          </dl>
          <p className="text-xs text-muted-foreground">
            {entry.season.status === 'CLOSED'
              ? 'Elo cuối mùa lấy từ snapshot bất biến.'
              : 'Thống kê tạm thời chỉ tính trong mùa.'}
          </p>
        </>
      )}
    </section>
  );
}

export function SportAccountHistory({ sportId, sports, onSportChange, mode }) {
  const [chosen, setChosen] = useState(null),
    [page, setPage] = useState(1),
    [detail, setDetail] = useState(null);
  const [result, setResult] = useState('');
  const seasonsMode = mode === 'seasons';
  const initial = useSeasonRead(
    () => (seasonsMode || !sportId ? null : defaultProfileSeason(seasonService, sportId)),
    [sportId, mode]
  );
  const selected = chosen ?? (seasonsMode ? null : initial.data);
  const own = useSeasonRead(
    () => (selected ? ownSelectedSeason(seasonService, sportId, selected.id) : null),
    [sportId, selected?.id]
  );
  const history = useSeasonRead(
    () => (seasonsMode && !selected ? participatingSeasons(seasonService, sportId) : null),
    [sportId, selected?.id, mode]
  );
  const changeSeason = (season) => {
    setChosen(season);
    setPage(1);
    setDetail(null);
    setResult('');
  };
  return (
    <div className="space-y-5">
      <div className={`grid min-w-0 items-start gap-5 ${seasonsMode ? 'lg:grid-cols-2' : 'xl:grid-cols-3'}`}>
        <SportPicker
          sports={sports}
          showHint={false}
          includeAll
          label="Chọn môn thể thao"
          value={sports.find((s) => String(s.id) === String(sportId))}
          onChange={(s) => onSportChange(s ? String(s.id) : '')}
        />
        <SeasonPicker
          sportId={sportId}
          value={selected ?? null}
          onChange={changeSeason}
          loadSeasons={!sportId ? loadPersonalSeasons : undefined}
          includeSportName={!sportId}
          placeholder={!sportId || seasonsMode ? 'Tất cả mùa có thành tích' : 'Chọn mùa giải'}
          resetLabel={!sportId || seasonsMode ? 'Tất cả mùa có thành tích' : 'Chọn mùa mặc định'}
          hint={!sportId ? false : 'Chọn mùa hiện tại hoặc mùa đã kết thúc để xem dữ liệu cá nhân.'}
        />
        {!seasonsMode && <MatchResultFilter value={result} onChange={setResult} />}
      </div>
      {!seasonsMode && !chosen && (
        <ReadState loading={initial.loading} error={initial.error} retry={initial.retry} />
      )}
      {selected ? (
        <>
          <ReadState loading={own.loading} error={own.error} retry={own.retry} />
          {seasonsMode ? (
            !own.loading &&
            !own.error && (
              <>
                <SeasonHistoryTable
                  entries={personalStanding(own.data) ? [own.data] : []}
                  page={1}
                  onPage={() => {}}
                  onDetail={setDetail}
                />
                {!personalStanding(own.data) && <ProfileSeasonEntry entry={own.data} season={selected} />}
              </>
            )
          ) : (
            <>
              {!own.loading && !own.error && <MatchHistorySummary entry={own.data} />}
              <PersonalMatchHistory
                key={`${sportId}:${selected.id}:${result}`}
                sportId={sportId}
                seasonId={selected.id}
                sports={sports}
                result={result}
              />
            </>
          )}
        </>
      ) : seasonsMode ? (
        <>
          <ReadState loading={history.loading} error={history.error} retry={history.retry} />
          {!history.loading && !history.error && (
            <SeasonHistoryTable
              entries={history.data ?? []}
              page={page}
              onPage={(n) => {
                setPage(n);
                setDetail(null);
              }}
              onDetail={setDetail}
            />
          )}
        </>
      ) : !sportId ? (
        <PersonalMatchHistory key={`all:${result}`} sports={sports} result={result} />
      ) : (
        !initial.loading && !initial.error && <p role="status">Môn này chưa có mùa giải.</p>
      )}
      {seasonsMode && (
        <Dialog
          open={Boolean(detail)}
          onOpenChange={(open) => {
            if (!open) setDetail(null);
          }}
        >
          <DialogContent
            data-season-detail
            initialFocus={() => document.querySelector('[data-season-detail] [data-slot="dialog-close"]')}
            className="sm:max-w-[720px]"
          >
            <DialogHeader className="pr-8">
              <DialogTitle>Chi tiết mùa giải</DialogTitle>
              <DialogDescription>Thành tích và bằng chứng của mùa đã chọn.</DialogDescription>
            </DialogHeader>
            {detail && (
              <>
                <ProfileSeasonEntry entry={detail} season={detail.season} />
                <p className="text-sm text-muted-foreground">
                  Tỷ lệ thắng: {seasonWinRate(personalStanding(detail))}
                </p>
              </>
            )}
          </DialogContent>
        </Dialog>
      )}
    </div>
  );
}

export default function ProfileHistoryPage({ mode = 'seasons' }) {
  const sports = useSeasonRead(() => getPublicSports().then((r) => r.data));
  const [chosen, setChosen] = useState('');
  const sportId = chosen;
  const title = mode === 'matches' ? 'Lịch sử thi đấu' : 'Lịch sử mùa giải';
  return (
    <AccountLayout>
      <header>
        <h1 className="text-2xl font-bold tracking-tight">{title}</h1>
        <p className="mt-2 text-sm text-muted-foreground">
          {mode === 'matches'
            ? 'Theo dõi kết quả thi đấu và thành tích theo mùa.'
            : 'Xem thành tích cá nhân và dữ liệu cuối mùa đã lưu.'}
        </p>
      </header>
      <Card>
        <CardContent className="min-w-0 space-y-5 p-5 sm:p-6">
          <ReadState loading={sports.loading} error={sports.error} retry={sports.retry} />
          {sports.data?.length > 0 ? (
            <SportAccountHistory
              key={`${mode}:${sportId}`}
              mode={mode}
              sportId={sportId}
              sports={sports.data}
              onSportChange={setChosen}
            />
          ) : (
            !sports.loading && !sports.error && <p role="status">Chưa có môn thể thao để xem lịch sử.</p>
          )}
        </CardContent>
      </Card>
    </AccountLayout>
  );
}
