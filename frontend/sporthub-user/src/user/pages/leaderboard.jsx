import { useEffect, useState } from 'react';
import { Trophy } from 'lucide-react';
import { Card, CardContent } from '@/components/ui/card';
import { seasonService as api } from '@/services/seasonService';
import { getPublicSports } from '@/services/sportService';
import { DataNotice, ReadState, SeasonPager, SeasonSummary, Standings, useSeasonRead } from '@/components/shared/season-ui';
import { SeasonPicker } from '@/components/shared/season-picker';

export function LeaderboardView({ data }) {
  return <div className="space-y-5">{data.season && <SeasonSummary season={data.season}/>}<DataNotice status={data.dataStatus}/>
    <p className="text-xs leading-relaxed text-muted-foreground">{data.dataStatus === 'FINAL' ? 'Thứ hạng cuối mùa lấy từ bản ghi kết quả đã chốt và không thay đổi.' : 'Xếp theo Elo giảm dần; khi bằng điểm, ưu tiên mã người chơi nhỏ hơn. Thống kê trận chỉ tính riêng mùa này, đã đối chiếu dữ liệu đầu mùa tại máy chủ.'}</p>
    <Standings items={data.items} historical={data.dataStatus === 'FINAL'}/>{data.items.length === 0 && <p className="text-sm text-muted-foreground">Chưa có kết quả để hiển thị.</p>}
  </div>;
}
export function SportLeaderboard({ sportId }) {
  const [selected,setSeason] = useState(null), [page,setPage] = useState(1);
  const seasonId=selected?.id;
  const board = useSeasonRead(() => seasonId ? api.leaderboard(seasonId,{page,size:20}) : api.current(sportId,{page,size:20}),[sportId,seasonId,page]);
  const scope=`${sportId}:${seasonId || 'current'}`;
  const [pagination,setPagination]=useState(null);
  useEffect(()=>{if(board.data)setPagination({scope,total:board.data.total});},[board.data,scope]);
  const total=board.data?.total ?? (pagination?.scope===scope?pagination.total:null);
  return <Card><CardContent className="space-y-6"><SeasonPicker sportId={sportId} value={selected} onChange={season=>{setSeason(season);setPage(1);}}/>
    <section aria-label="Kết quả xếp hạng người chơi" aria-busy={board.loading} className="space-y-4"><ReadState loading={board.loading} error={board.error} retry={board.retry}/>{board.data && <LeaderboardView data={board.data}/>}{total!==null && <SeasonPager label="Phân trang bảng xếp hạng" total={total} page={page} size={20} noun="người chơi" disabled={board.loading || !!board.error} onPage={setPage}/>}</section>
  </CardContent></Card>;
}
export default function LeaderboardPage() {
  const sports = useSeasonRead(() => getPublicSports().then(r => r.data));
  const [selection,setSelection] = useState('');
  const sportId = selection || String(sports.data?.[0]?.id || '');
  return <div className="mx-auto max-w-6xl px-4 py-10 space-y-6"><header><p className="text-primary font-semibold flex gap-2 items-center"><Trophy size={18} aria-hidden="true"/> Xếp hạng SportHub</p><h1 className="text-3xl font-bold mt-2">Bảng xếp hạng theo mùa</h1><p className="text-muted-foreground mt-2">Theo dõi phong độ hiện tại và thành tích các mùa đã chốt.</p></header>
    <ReadState loading={sports.loading} error={sports.error} retry={sports.retry} empty={sports.data?.length === 0}/>{sports.data?.length > 0 && <><label className="block max-w-sm text-sm font-medium space-y-2">Môn thể thao<select aria-label="Môn thể thao" className="w-full rounded-lg border bg-background p-3" value={sportId} onChange={e => setSelection(e.target.value)}>{sports.data.map(s => <option key={s.id} value={s.id}>{s.name}</option>)}</select></label><SportLeaderboard key={sportId} sportId={sportId}/></>}
  </div>;
}
