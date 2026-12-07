import { useEffect, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import { Trophy, ArrowUpRight } from 'lucide-react';
import { Card, CardContent } from '@/components/ui/card';
import { seasonService } from '@/services/seasonService';
import { getPublicSports } from '@/services/sportService';
import {
  DataNotice,
  localDate,
  ReadState,
  SeasonSummary,
  useSeasonRead,
} from '@/components/shared/season-ui';
import { EloValue } from '@/components/shared/rank-tier';
import { RankBadge } from '@/components/shared/rank-emblem';
import { SeasonPicker } from '@/components/shared/season-picker';
import { SportPicker } from '@/components/shared/sport-picker';
import { defaultProfileSeason, ownSelectedSeason, personalStanding } from '@/services/profile-season';

export function ProfileSeasonEntry({ entry, season: selectedSeason }) {
  const season = entry?.season ?? selectedSeason;
  const standing = personalStanding(entry);
  const historical = season.status === "CLOSED";
  return (
    <article
      aria-label="Thành tích cá nhân trong mùa"
      className="min-w-0 rounded-2xl border bg-muted/10 p-4 sm:p-5 space-y-4"
    >
      <SeasonSummary season={season} />
      {entry ? (
        <DataNotice status={entry.dataStatus} />
      ) : (
        <p role="status" className="rounded-lg border bg-background p-3 text-sm text-muted-foreground">
          Chưa có thành tích của bạn cho mùa đã chọn. Bạn vẫn có thể chọn mùa khác hoặc xem bảng xếp hạng.
        </p>
      )}
      {standing && (
        <>
          <div className="grid gap-3 sm:grid-cols-2">
            <div className="rounded-xl border bg-background p-4">
              <p className="text-sm text-muted-foreground">
                Thứ hạng {historical ? "cuối mùa" : "trong mùa"}
              </p>
              <p className="mt-2 text-3xl font-bold tabular-nums">
                {Number.isSafeInteger(standing.position) && standing.position > 0
                  ? `#${standing.position}`
                  : "Chưa xếp hạng"}
              </p>
            </div>
            <div className="rounded-xl border bg-background p-4">
              <p className="text-sm text-muted-foreground">{historical ? "Elo cuối mùa" : "Elo trong mùa"}</p>
              <div className="mt-2 flex flex-wrap items-center gap-3">
                <span className="text-3xl font-bold tabular-nums">
                  <EloValue value={standing.ratingPoints} tier={standing.rankTier} />
                </span>
                <RankBadge tier={standing.rankTier} size="lg" />
              </div>
            </div>
          </div>
          <dl className="grid grid-cols-2 gap-3 sm:grid-cols-4">
            {[
              ["Số trận", standing.rankedMatches],
              ["Thắng", standing.wins],
              ["Thua", standing.losses],
              ["Hòa", standing.draws],
            ].map(([label, value]) => (
              <div key={label} className="rounded-xl border bg-background p-3">
                <dt className="text-sm text-muted-foreground">{label}</dt>
                <dd className="mt-1 text-xl font-semibold tabular-nums">{value ?? "Chưa có dữ liệu"}</dd>
              </div>
            ))}
          </dl>
          <p className="text-xs leading-relaxed text-muted-foreground">
            {historical
              ? "Thành tích cuối mùa lấy từ snapshot bất biến, không phải Elo live sau reset."
              : "Thống kê chỉ tính riêng mùa đã chọn theo dữ liệu đầu mùa được máy chủ xác minh."}
          </p>
          {historical && standing.nextSeasonInitialRating != null && (
            <p className="text-sm text-muted-foreground">
              Elo khởi đầu mùa kế tiếp: <EloValue value={standing.nextSeasonInitialRating} />
              {" · Chốt lúc "}
              {localDate(season.closedAt)}
            </p>
          )}
        </>
      )}
    </article>
  );
}

export function SportProfileHistory({ sportId, sports, onSportChange, sportTriggerRef }) {
  const [chosen, setChosen] = useState(null);
  const initial = useSeasonRead(() => defaultProfileSeason(seasonService, sportId), [sportId]);
  const selected = chosen ?? initial.data;
  const own = useSeasonRead(
    () => (selected ? ownSelectedSeason(seasonService, sportId, selected.id) : null),
    [sportId, selected?.id]
  );
  return (
    <div className="space-y-5">
      <div
        role="group"
        aria-label="Bộ lọc thành tích cá nhân"
        className={`grid min-w-0 items-start gap-5 ${sports.length > 1 ? "lg:grid-cols-2" : ""}`}
      >
        {sports.length > 1 ? (
          <SportPicker
            sports={sports}
            value={sports.find((s) => String(s.id) === String(sportId))}
            onChange={(s) => onSportChange(String(s.id))}
            triggerRef={sportTriggerRef}
          />
        ) : (
          <p className="text-sm font-medium">{sports[0]?.name}</p>
        )}
        <SeasonPicker
          sportId={sportId}
          value={selected ?? null}
          onChange={setChosen}
          placeholder="Chọn mùa giải"
          resetLabel="Chọn mùa mặc định"
          hint="Chọn bất kỳ mùa nào để xem thành tích cá nhân. Mùa mặc định ưu tiên mùa hiện tại, sau đó là mùa gần nhất có dữ liệu."
        />
      </div>
      {!chosen && <ReadState loading={initial.loading} error={initial.error} retry={initial.retry} />}
      {selected ? (
        <section aria-label="Kết quả mùa đã chọn" aria-busy={own.loading} className="space-y-3">
          <ReadState loading={own.loading} error={own.error} retry={own.retry} />
          {!own.loading && !own.error && <ProfileSeasonEntry entry={own.data} season={selected} />}
        </section>
      ) : (
        !initial.loading &&
        !initial.error && (
          <p role="status" className="rounded-xl border p-4 text-sm text-muted-foreground">
            Môn này chưa có mùa giải. Thành tích sẽ xuất hiện khi có mùa và dữ liệu hợp lệ.
          </p>
        )
      )}
    </div>
  );
}

export default function ProfileSeasonHistory() {
  const sports = useSeasonRead(() => getPublicSports().then((r) => r.data));
  const [sportSelection, setSport] = useState("");
  const sportTriggerRef = useRef(null);
  useEffect(() => {
    if (sportSelection) sportTriggerRef.current?.focus();
  }, [sportSelection]);
  const sportId = sportSelection || String(sports.data?.[0]?.id || "");
  return (
    <Card className="rounded-2xl border-border shadow-sm">
      <CardContent className="space-y-5 p-5 sm:p-6">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div className="min-w-0 space-y-2">
            <h2 className="flex items-start gap-2 text-xl font-bold">
              <Trophy className="mt-0.5 size-5 shrink-0 text-primary" aria-hidden="true" />
              Xếp hạng &amp; lịch sử mùa của tôi
            </h2>
            <p className="text-sm text-muted-foreground">
              Chọn môn và mùa để xem phong độ, thứ hạng và thành tích đã lưu.
            </p>
          </div>
          <Link
            className="inline-flex items-center gap-1 rounded text-sm font-medium text-primary underline underline-offset-4 focus-visible:outline-2 focus-visible:outline-ring"
            to="/leaderboard"
          >
            Xem bảng xếp hạng
            <ArrowUpRight className="size-4" aria-hidden="true" />
          </Link>
        </div>
        <ReadState loading={sports.loading} error={sports.error} retry={sports.retry} />
        {sports.data?.length > 0 ? (
          <SportProfileHistory
            key={sportId}
            sportId={sportId}
            sports={sports.data}
            onSportChange={setSport}
            sportTriggerRef={sportTriggerRef}
          />
        ) : (
          !sports.loading &&
          !sports.error && (
            <p role="status" className="text-sm text-muted-foreground">
              Chưa có môn thể thao để xem xếp hạng.
            </p>
          )
        )}
      </CardContent>
    </Card>
  );
}
