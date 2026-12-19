import { useEffect, useState } from 'react';
import { Button } from '@/components/ui/button';
import { Badge } from '@/components/ui/badge';
import { ChevronLeft, ChevronRight } from 'lucide-react';
import { seasonLabels, seasonError, dataLabels } from '@/services/season-contract';
import { EloValue } from './rank-tier';
import { RankBadge } from './rank-emblem';
import PlayerPreview from './player-preview';
export { rankTierLabel } from '@/services/rank-appearance';

export function useSeasonRead(read, dependencies = []) {
  const [revision, setRevision] = useState(0);
  const key = [...dependencies, revision];
  const [state, setState] = useState({ data: null, loading: true, error: null, key: null });
  useEffect(() => {
    let active = true;
    setState({ data: null, loading: true, error: null, key });
    Promise.resolve()
      .then(() => (active ? read() : undefined))
      .then(
        (data) => {
          if (active) setState({ data, loading: false, error: null, key });
        },
        (error) => {
          if (active) setState({ data: null, loading: false, error, key });
        }
      );
    return () => {
      active = false;
    };
  }, [...dependencies, revision]);
  // Hide the previous dataset during the render that changes the request, before effects run.
  const current = state.key?.length === key.length && state.key.every((value, i) => Object.is(value, key[i]));
  return {
    data: current ? state.data : null,
    loading: !current || state.loading,
    error: current ? state.error : null,
    retry: () => setRevision((n) => n + 1),
  };
}
export const localDate = (value) => (value ? new Date(value).toLocaleString("vi-VN") : "—");
export function SeasonStatus({ status }) {
  return (
    <Badge variant="outline">
      {Object.hasOwn(seasonLabels, status) ? seasonLabels[status] : "Chưa xác định trạng thái"}
    </Badge>
  );
}
export function ReadState({ loading, error, retry, empty = false }) {
  if (loading)
    return (
      <p role="status" className="py-8 text-muted-foreground animate-pulse">
        Đang tải dữ liệu mùa…
      </p>
    );
  if (error)
    return (
      <div role="alert" className="space-y-3 rounded-xl border border-destructive/40 p-4">
        <p>{seasonError(error)}</p>
        <Button variant="outline" onClick={retry}>
          Thử lại
        </Button>
      </div>
    );
  if (empty) return <p className="py-8 text-muted-foreground">Chưa có dữ liệu mùa.</p>;
  return null;
}
export function SeasonPager({
  total,
  page,
  size,
  onPage,
  disabled = false,
  label = "Phân trang mùa",
  noun = "kết quả",
}) {
  const pages = Math.max(1, Math.ceil(total / size));
  return (
    <nav aria-label={label} className="flex flex-wrap items-center justify-between gap-3 pt-4 text-sm">
      <span aria-live="polite">
        Trang {page} / {pages} · {total} {noun}
      </span>
      <div className="flex gap-2">
        <Button
          variant="outline"
          className="aria-disabled:opacity-50"
          focusableWhenDisabled={disabled}
          disabled={disabled || page <= 1}
          onClick={() => onPage(page - 1)}
        >
          <ChevronLeft size={15} aria-hidden="true" />
          Trước
        </Button>
        <Button
          variant="outline"
          className="aria-disabled:opacity-50"
          focusableWhenDisabled={disabled}
          disabled={disabled || page >= pages}
          onClick={() => onPage(page + 1)}
        >
          Sau
          <ChevronRight size={15} aria-hidden="true" />
        </Button>
      </div>
    </nav>
  );
}
export function Standings({ items = [], historical = false, currentUserId }) {
  return (
    <>
      <p className="text-xs text-muted-foreground sm:hidden">Cuộn ngang để xem đủ thống kê.</p>
      <div
        tabIndex={0}
        role="region"
        aria-label="Bảng xếp hạng, có thể cuộn ngang"
        className="overflow-x-auto rounded-xl border bg-card shadow-sm focus-visible:outline-2 focus-visible:outline-ring"
      >
        <table className="w-full min-w-[950px] table-fixed text-center text-sm [&_th]:text-center [&_td]:align-middle">
          <caption className="sr-only">Bảng xếp hạng theo mùa</caption>
          <colgroup>
            {["6%", "30%", "13%", "19%", "8%", "8%", "8%", "8%"].map((width, i) => (
              <col key={i} style={{ width }} />
            ))}
          </colgroup>
          <thead>
            <tr className="border-b bg-muted/30 text-muted-foreground">
              {[
                "Hạng",
                "Người chơi",
                historical ? "Elo cuối mùa" : "Elo",
                "Bậc",
                "Trận",
                "Thắng",
                "Thua",
                "Hòa",
              ].map((t) => (
                <th key={t} scope="col" className="p-3 whitespace-nowrap">
                  {t}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {items.map((r) => {
              const current = currentUserId != null && String(r.userId) === String(currentUserId);
              return (
                <tr
                  key={r.userId}
                  aria-current={current ? "true" : undefined}
                  className={`border-b hover:bg-muted/40 transition-colors duration-200 motion-reduce:transition-none ${current ? "bg-primary/5" : ""}`}
                >
                  <td className="p-3 font-bold tabular-nums">#{r.position}</td>
                  <td className="min-w-0 p-3">
                    <PlayerPreview
                      player={{ fullName: r.playerName || `Người chơi #${r.userId}`, avatarUrl: r.avatarUrl }}
                      current={current}
                    />
                  </td>
                  <td className="p-3">
                    <EloValue value={r.ratingPoints} tier={r.rankTier} />
                  </td>
                  <td className="p-3">
                    <RankBadge tier={r.rankTier} size="sm" />
                  </td>
                  <td className="p-3 tabular-nums">{r.rankedMatches}</td>
                  <td className="p-3 tabular-nums">{r.wins}</td>
                  <td className="p-3 tabular-nums">{r.losses}</td>
                  <td className="p-3 tabular-nums">{r.draws}</td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
    </>
  );
}
export function SeasonSummary({ season }) {
  return (
    <div className="space-y-2 min-w-0 [overflow-wrap:anywhere]">
      <p className="text-sm text-muted-foreground">
        {season.sportName || `Môn #${season.sportId}`} · Mùa {season.seasonNumber}
      </p>
      <h2 className="text-xl font-bold">{season.name}</h2>
      <SeasonStatus status={season.status} />
      <p className="text-sm text-muted-foreground">
        {localDate(season.startAt)} → {localDate(season.endAt)} · Giờ địa phương (
        {Intl.DateTimeFormat().resolvedOptions().timeZone})
      </p>
    </div>
  );
}
export function DataNotice({ status }) {
  return (
    <p role="status" className="rounded-xl bg-muted p-3 text-sm">
      {Object.hasOwn(dataLabels, status) ? dataLabels[status] : "Chưa xác minh được dữ liệu mùa giải."}
    </p>
  );
}
