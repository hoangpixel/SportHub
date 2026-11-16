import { useState } from 'react';
import { Trophy } from 'lucide-react';
import { Card, CardContent } from '@/components/ui/card';
import { seasonService as api } from '@/services/seasonService';
import { getPublicSports } from '@/services/sportService';
import { DataNotice, ReadState, SeasonPager, SeasonSummary, Standings, useSeasonRead } from '@/components/shared/season-ui';
import { seasonLabels } from '@/services/season-contract';

export function LeaderboardView({ data }) {
  return <div className="space-y-5">{data.season && <SeasonSummary season={data.season}/>}<DataNotice status={data.dataStatus}/>
    <p className="text-xs text-muted-foreground">{data.dataStatus === 'FINAL' ? 'Thứ hạng cuối mùa lấy từ snapshot bất biến.' : 'Thứ tự hiện tại: Elo giảm dần, UserId tăng dần khi bằng Elo. Thống kê trận thuộc riêng mùa, đã trừ baseline ở máy chủ.'}</p>
    <Standings items={data.items} historical={data.dataStatus === 'FINAL'}/>{data.items.length === 0 && <p className="text-sm text-muted-foreground">Chưa có kết quả để hiển thị.</p>}
  </div>;
}
function SportLeaderboard({ sportId }) {
  const [seasonId,setSeason] = useState(''), [seasonPage,setSeasonPage] = useState(1), [page,setPage] = useState(1);
  const seasons = useSeasonRead(() => api.seasons(sportId,{ page:seasonPage,size:20 }),[sportId,seasonPage]);
  const board = useSeasonRead(() => seasonId ? api.leaderboard(seasonId,{page,size:20}) : api.current(sportId,{page,size:20}),[sportId,seasonId,page]);
  return <Card><CardContent className="space-y-5"><label className="block space-y-2 text-sm font-medium">Chọn mùa<select aria-label="Chọn mùa" className="w-full rounded-lg border bg-background p-3" value={seasonId} onChange={e => {setSeason(e.target.value);setPage(1);}}><option value="">Mùa hiện tại</option>{seasons.data?.items.map(s => <option key={s.id} value={s.id}>Mùa {s.seasonNumber} · {s.name} · {seasonLabels[s.status]}</option>)}</select></label>
    <ReadState loading={seasons.loading} error={seasons.error} retry={seasons.retry}/>{seasons.data && seasons.data.total > 20 && <div aria-label="Phân trang danh sách mùa"><SeasonPager {...seasons.data} onPage={setSeasonPage}/></div>}
    <ReadState loading={board.loading} error={board.error} retry={board.retry}/>{board.data && <><LeaderboardView data={board.data}/><SeasonPager {...board.data} onPage={setPage}/></>}
  </CardContent></Card>;
}
export default function LeaderboardPage() {
  const sports = useSeasonRead(() => getPublicSports().then(r => r.data));
  const [selection,setSelection] = useState('');
  const sportId = selection || String(sports.data?.[0]?.id || '');
  return <div className="mx-auto max-w-6xl px-4 py-10 space-y-6"><header><p className="text-primary font-semibold flex gap-2 items-center"><Trophy size={18}/> SportHub Ranking</p><h1 className="text-3xl font-bold mt-2">Bảng xếp hạng theo mùa</h1><p className="text-muted-foreground mt-2">Theo dõi phong độ hiện tại và thành tích các mùa đã chốt.</p></header>
    <ReadState loading={sports.loading} error={sports.error} retry={sports.retry} empty={sports.data?.length === 0}/>{sports.data?.length > 0 && <><label className="block max-w-sm text-sm font-medium space-y-2">Môn thể thao<select aria-label="Môn thể thao" className="w-full rounded-lg border bg-background p-3" value={sportId} onChange={e => setSelection(e.target.value)}>{sports.data.map(s => <option key={s.id} value={s.id}>{s.name}</option>)}</select></label><SportLeaderboard key={sportId} sportId={sportId}/></>}
  </div>;
}
