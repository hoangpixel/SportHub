import { useEffect, useRef, useState } from 'react';
import { Trophy } from 'lucide-react';
import { Card, CardContent } from '@/components/ui/card';
import { seasonService as api } from '@/services/seasonService';
import { getActiveSports } from '@/services/sportService';
import {
  DataNotice,
  ReadState,
  SeasonPager,
  SeasonSummary,
  Standings,
  useSeasonRead,
} from '@/components/shared/season-ui';
import { SeasonPicker } from '@/components/shared/season-picker';
import { SportPicker } from '@/components/shared/sport-picker';
import { userService } from '@/services/userService';
import { getAuthClaims } from '@/services/authz';
import { RankEmblem } from '@/components/shared/rank-emblem';
import { EloValue } from '@/components/shared/rank-tier';
import { getRankAsset } from '@/services/rank-assets';
import ProfileSeasonHistory from '@/user/components/profile-season-history';

export function LeaderboardView({ data, currentUserId }) {
  if (data.dataStatus === "NO_CURRENT_SEASON") {
    return (
      <div className="space-y-2">
        <DataNotice status={data.dataStatus} />
        <p className="text-sm text-muted-foreground">
          Bảng xếp hạng theo mùa sẽ xuất hiện khi mùa giải được kích hoạt. Xếp hạng cá nhân và thống kê tích
          lũy được hiển thị riêng.
        </p>
      </div>
    );
  }
  return (
    <div className="space-y-5">
      {data.season && <SeasonSummary season={data.season} />}
      <DataNotice status={data.dataStatus} />
      <p className="text-xs leading-relaxed text-muted-foreground">
        {data.dataStatus === "FINAL"
          ? "Thứ hạng cuối mùa lấy từ bản ghi kết quả đã chốt và không thay đổi."
          : "Xếp theo Elo giảm dần; khi bằng điểm, ưu tiên mã người chơi nhỏ hơn. Thống kê trận chỉ tính riêng mùa này, đã đối chiếu dữ liệu đầu mùa tại máy chủ."}
      </p>
      <Standings items={data.items} historical={data.dataStatus === "FINAL"} currentUserId={currentUserId} />
      {data.items.length === 0 && (
        <p className="text-sm text-muted-foreground">Chưa có kết quả để hiển thị.</p>
      )}
    </div>
  );
}
export function SportLeaderboard({ sportId, sports = [], onSportChange, sportTriggerRef }) {
  const [selected, setSeason] = useState(null),
    [page, setPage] = useState(1);
  const seasonId = selected?.id;
  const board = useSeasonRead(
    () =>
      seasonId ? api.leaderboard(seasonId, { page, size: 20 }) : api.current(sportId, { page, size: 20 }),
    [sportId, seasonId, page]
  );
  const scope = `${sportId}:${seasonId || "current"}`;
  const [pagination, setPagination] = useState(null);
  useEffect(() => {
    if (board.data) setPagination({ scope, total: board.data.total });
  }, [board.data, scope]);
  const total = board.data?.total ?? (pagination?.scope === scope ? pagination.total : null);
  const currentUserId = getAuthClaims().userId;
  const personal = useSeasonRead(() => (currentUserId ? userService.getMyRanks() : null), [currentUserId]);
  const rank = personal.data?.find((r) => String(r.sportId) === String(sportId));
  return (
    <div className="space-y-5">
      <Card>
        <CardContent>
          <div
            role="group"
            aria-label="Bộ lọc bảng xếp hạng"
            className="grid min-w-0 items-start gap-6 md:grid-cols-2"
          >
            <SportPicker
              triggerRef={sportTriggerRef}
              sports={sports}
              value={sports.find((s) => String(s.id) === String(sportId))}
              onChange={(sport) => onSportChange?.(String(sport.id))}
            />
            <SeasonPicker
              sportId={sportId}
              value={selected}
              onChange={(season) => {
                setSeason(season);
                setPage(1);
              }}
            />
          </div>
        </CardContent>
      </Card>
      {currentUserId && (
        <>
          <ReadState loading={personal.loading} error={personal.error} retry={personal.retry} />
          {!personal.loading && !personal.error && <PersonalRankCard rank={rank} />}
        </>
      )}
      <Card>
        <CardContent className="space-y-6">
          <section aria-label="Kết quả xếp hạng người chơi" aria-busy={board.loading} className="space-y-4">
            <ReadState loading={board.loading} error={board.error} retry={board.retry} />
            {board.data && <LeaderboardView data={board.data} currentUserId={currentUserId} />}
            {total !== null && (
              <SeasonPager
                label="Phân trang bảng xếp hạng"
                total={total}
                page={page}
                size={20}
                noun="người chơi"
                disabled={board.loading || !!board.error}
                onPage={setPage}
              />
            )}
          </section>
        </CardContent>
      </Card>
    </div>
  );
}
export function PersonalRankCard({ rank }) {
  return (
    <Card aria-label="Thành tích của bạn">
      <CardContent className="grid gap-6 lg:grid-cols-2 lg:items-center">
        <div>
          <h2 className="font-semibold">Thành tích của bạn</h2>
          <p className="mt-1 text-xs text-muted-foreground">
            Xếp hạng hiện tại và thống kê tích lũy, độc lập với mùa đang xem.
          </p>
          {rank ? (
            <div className="mt-4 flex items-center gap-4">
              <RankEmblem tier={rank.rankTier} size="hero" />
              <div>
                <p className="font-semibold">{getRankAsset(rank.rankTier).label}</p>
                <p className="mt-2 text-3xl font-bold">
                  <EloValue value={rank.ratingPoints} tier={rank.rankTier} />
                  <span className="ml-2 text-sm text-muted-foreground">Elo</span>
                </p>
              </div>
            </div>
          ) : (
            <p role="status" className="mt-4 text-sm text-muted-foreground">
              Chưa có thông tin xếp hạng cá nhân cho môn này.
            </p>
          )}
        </div>
        {rank && (
          <dl className="grid grid-cols-3 gap-3">
            {[
              ["Thắng", rank.wins],
              ["Thua", rank.losses],
              ["Trận đấu", rank.rankedMatches],
            ].map(([label, value]) => (
              <div key={label} className="rounded-xl border bg-muted/20 p-4 text-center">
                <dt className="text-xs text-muted-foreground">{label}</dt>
                <dd className="mt-2 text-2xl font-bold tabular-nums">
                  {typeof value === "number" ? value : "—"}
                </dd>
              </div>
            ))}
          </dl>
        )}
      </CardContent>
    </Card>
  );
}
export default function LeaderboardPage() {
  const sports = useSeasonRead(() => getActiveSports().then((r) => r.data));
  const [selection, setSelection] = useState("");
  const sportTriggerRef = useRef(null);
  // A sport switch replaces the keyed season/board scope; restore keyboard focus to its new trigger.
  useEffect(() => {
    if (selection) sportTriggerRef.current?.focus();
  }, [selection]);
  const sportId = sports.data?.some((sport) => String(sport.id) === selection)
    ? selection
    : String(sports.data?.[0]?.id || "");
  return (
    <div className="mx-auto max-w-6xl px-4 py-10 space-y-6">
      <header>
        <p className="text-primary font-semibold flex gap-2 items-center">
          <Trophy size={18} aria-hidden="true" /> Xếp hạng SportHub
        </p>
        <h1 className="text-3xl font-bold mt-2">Bảng xếp hạng theo mùa</h1>
        <p className="text-muted-foreground mt-2">
          Theo dõi phong độ hiện tại và thành tích các mùa đã chốt.
        </p>
      </header>
      {sports.data?.length > 0 ? (
        <SportLeaderboard
          key={sportId}
          sportId={sportId}
          sports={sports.data}
          onSportChange={setSelection}
          sportTriggerRef={sportTriggerRef}
        />
      ) : (
        <Card>
          <CardContent>
            <SportPicker
              sports={sports.data || []}
              onChange={(sport) => setSelection(String(sport.id))}
              loading={sports.loading}
              error={sports.error}
              retry={sports.retry}
            />
          </CardContent>
        </Card>
      )}
      {getAuthClaims().userId && <ProfileSeasonHistory />}
    </div>
  );
}
