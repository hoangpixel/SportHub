import { useState } from 'react';
import { Link } from 'react-router-dom';
import { ArrowRight, CircleHelp } from 'lucide-react';
import { userService } from '@/services/userService';
import { getPublicSports } from '@/services/sportService';
import { useSeasonRead, ReadState } from '@/components/shared/season-ui';
import { RankEmblem } from '@/components/shared/rank-emblem';
import { EloValue } from '@/components/shared/rank-tier';
import { getRankAsset } from '@/services/rank-assets';
import { SportPicker } from '@/components/shared/sport-picker';

export function ProfileRankView({ ranks = [], sports = [], loading, error, retry, variant = "profile" }) {
  const [chosen, setChosen] = useState("");
  const selected =
    sports.find((s) => String(s.id) === chosen) ??
    sports.find((s) => ranks.some((r) => Number(r.sportId) === Number(s.id))) ??
    sports[0];
  const rank = selected ? ranks.find((r) => Number(r.sportId) === Number(selected.id)) : null;
  if (variant === "team")
    return (
      <section
        aria-label="Xếp hạng cá nhân"
        aria-busy={loading}
        className="w-full min-w-0 rounded-2xl border bg-card p-4 text-card-foreground shadow-sm sm:p-5"
      >
        <div className="flex min-w-0 flex-col gap-4 sm:flex-row sm:items-center sm:justify-between">
          <div className="min-w-0">
            <h2 className="text-lg font-semibold tracking-tight">Xếp hạng cá nhân</h2>
            <p className="mt-1 text-sm text-muted-foreground">Theo dõi thành tích thi đấu của bạn</p>
          </div>
          {!loading && !error && (
            <div className="w-full max-w-52 shrink-0">
              <SportPicker
                sports={sports}
                value={selected}
                onChange={(s) => setChosen(String(s.id))}
                label="Môn xếp hạng cá nhân"
                showHint={false}
                hideLabel
                compact
              />
            </div>
          )}
        </div>
        {loading && (
          <p role="status" className="py-6 text-sm text-muted-foreground">
            Đang tải xếp hạng hiện tại…
          </p>
        )}
        {!loading && <ReadState error={error} retry={retry} />}
        {!loading && !error && (
          <>
            {!sports.length && (
              <p className="mt-3 text-xs text-muted-foreground">Chưa có môn thể thao để chọn.</p>
            )}
            {rank ? (
              <div className="mt-5 grid gap-5 lg:grid-cols-[minmax(0,1fr)_minmax(0,1.1fr)]">
                <div className="flex min-w-0 items-center justify-center gap-5 rounded-xl bg-muted/40 px-3 py-4 lg:justify-start lg:px-5">
                  <div className="flex size-28 shrink-0 items-center justify-center">
                    <RankEmblem
                      tier={rank.rankTier}
                      size="hero"
                      enablePreview={false}
                      className="scale-125"
                    />
                  </div>
                  <div className="min-w-0">
                    <p className="break-words text-xl font-semibold">{getRankAsset(rank.rankTier).label}</p>
                    <p className="mt-1 flex flex-wrap items-baseline gap-x-2 text-4xl font-bold tabular-nums sm:text-5xl">
                      <EloValue
                        value={rank.ratingPoints}
                        tier={rank.rankTier}
                        className="min-w-0 break-all whitespace-normal"
                      />
                      <span className="text-sm font-medium text-muted-foreground">Elo</span>
                    </p>
                  </div>
                </div>
                <dl className="grid grid-cols-4 items-center divide-x rounded-xl border bg-muted/20 py-5">
                  {[
                    ["Trận đấu", rank.rankedMatches],
                    ["Thắng", rank.wins],
                    ["Thua", rank.losses],
                    ["Hòa", rank.draws],
                  ].map(([label, value]) => (
                    <div key={label} className="min-w-0 px-1 text-center">
                      <dt className="text-xs text-muted-foreground sm:text-sm">{label}</dt>
                      <dd className="mt-2 break-all text-2xl font-semibold tabular-nums sm:text-3xl">
                        {typeof value === "number" ? value : "—"}
                      </dd>
                    </div>
                  ))}
                </dl>
              </div>
            ) : (
              <div
                role="status"
                className="my-5 flex items-center justify-center gap-3 text-sm text-muted-foreground"
              >
                <CircleHelp className="size-8 shrink-0" aria-hidden="true" />
                Chưa có xếp hạng
              </div>
            )}
          </>
        )}
        <footer className="mt-4 flex flex-col gap-2 border-t pt-3 sm:flex-row sm:items-center sm:justify-between">
          <p className="text-xs leading-relaxed text-muted-foreground">
            Xếp hạng cá nhân độc lập với đội của bạn.
          </p>
          <div className="flex justify-end sm:shrink-0">
            <Link
              to="/profile/seasons"
              className="inline-flex min-h-9 items-center gap-1.5 rounded text-sm font-medium text-primary underline-offset-4 hover:underline focus-visible:outline-2 focus-visible:outline-ring"
            >
              Lịch sử mùa giải
              <ArrowRight className="size-4 shrink-0" aria-hidden="true" />
            </Link>
          </div>
        </footer>
      </section>
    );
  return (
    <section
      aria-label="Xếp hạng hiện tại"
      aria-busy={loading}
      className="min-w-0 rounded-2xl border bg-muted/20 p-4 xl:min-w-80"
    >
      <h3 className="text-xs font-semibold uppercase tracking-wide text-muted-foreground">
        Xếp hạng hiện tại
      </h3>
      {loading && (
        <p role="status" className="py-6 text-sm text-muted-foreground">
          Đang tải xếp hạng hiện tại…
        </p>
      )}
      {!loading && <ReadState error={error} retry={retry} />}
      {!loading && !error && (
        <>
          <div className="mt-3">
            <SportPicker
              sports={sports}
              value={selected}
              onChange={(s) => setChosen(String(s.id))}
              label="Môn xếp hạng hiện tại"
              showHint={false}
            />
          </div>
          {!sports.length && (
            <p className="mt-2 text-xs text-muted-foreground">Chưa có môn thể thao để chọn.</p>
          )}
          {rank ? (
            <>
              <div className="mt-3 flex items-center gap-4">
                <RankEmblem tier={rank.rankTier} size="hero" />
                <div className="min-w-0">
                  <p className="text-sm font-semibold">{getRankAsset(rank.rankTier).label}</p>
                  <p className="mt-2 text-3xl font-bold tabular-nums">
                    <EloValue value={rank.ratingPoints} tier={rank.rankTier} />
                    <span className="ml-1 text-sm font-medium text-muted-foreground">Elo</span>
                  </p>
                </div>
              </div>
              <dl className="mt-3 grid grid-cols-4 gap-2 text-center">
                {[
                  ["Trận đấu", rank.rankedMatches],
                  ["Thắng", rank.wins],
                  ["Thua", rank.losses],
                  ["Hòa", rank.draws],
                ].map(([label, value]) => (
                  <div key={label}>
                    <dt className="text-xs text-muted-foreground">{label}</dt>
                    <dd className="font-semibold tabular-nums">{typeof value === "number" ? value : "—"}</dd>
                  </div>
                ))}
              </dl>
            </>
          ) : (
            <div role="status" className="mt-4 flex items-center gap-3 text-sm text-muted-foreground">
              <CircleHelp className="size-8 shrink-0" aria-hidden="true" />
              Chưa có xếp hạng
            </div>
          )}
        </>
      )}
      <Link
        to="/profile/seasons"
        className="mt-3 inline-block rounded text-xs font-medium text-primary underline underline-offset-4 focus-visible:outline-2 focus-visible:outline-ring"
      >
        Xem lịch sử mùa giải
      </Link>
    </section>
  );
}
export default function ProfileRankSummary({ variant = "profile" }) {
  const read = useSeasonRead(async () => {
    const [ranks, response] = await Promise.all([userService.getMyRanks(), getPublicSports()]);
    if (!Array.isArray(ranks) || !Array.isArray(response.data))
      throw new Error("Dữ liệu xếp hạng hiện tại chưa hợp lệ.");
    return { ranks, sports: response.data };
  });
  return (
    <ProfileRankView
      ranks={read.data?.ranks ?? []}
      sports={read.data?.sports ?? []}
      loading={read.loading}
      error={read.error}
      retry={read.retry}
      variant={variant}
    />
  );
}
