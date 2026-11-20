import {useState} from 'react';
import {Link} from 'react-router-dom';
import {CircleHelp} from 'lucide-react';
import {userService} from '@/services/userService';
import {getPublicSports} from '@/services/sportService';
import {useSeasonRead,ReadState} from '@/components/shared/season-ui';
import {RankEmblem} from '@/components/shared/rank-emblem';
import {EloValue} from '@/components/shared/rank-tier';
import {getRankAsset} from '@/services/rank-assets';
import {SportPicker} from '@/components/shared/sport-picker';

export function ProfileRankView({ranks=[],sports=[],loading,error,retry}) {
  const [chosen,setChosen]=useState('');
  const selected=sports.find(s=>String(s.id)===chosen)??sports.find(s=>ranks.some(r=>Number(r.sportId)===Number(s.id)))??sports[0];
  const rank=selected?ranks.find(r=>Number(r.sportId)===Number(selected.id)):null;
  return <section aria-label="Xếp hạng hiện tại" aria-busy={loading} className="min-w-0 rounded-2xl border bg-muted/20 p-4 xl:min-w-80">
    <h3 className="text-xs font-semibold uppercase tracking-wide text-muted-foreground">Xếp hạng hiện tại</h3>
    {loading&&<p role="status" className="py-6 text-sm text-muted-foreground">Đang tải xếp hạng hiện tại…</p>}
    {!loading&&<ReadState error={error} retry={retry}/>}
    {!loading&&!error&&<>
      <div className="mt-3"><SportPicker sports={sports} value={selected} onChange={s=>setChosen(String(s.id))} label="Môn xếp hạng hiện tại" showHint={false}/></div>
      {!sports.length&&<p className="mt-2 text-xs text-muted-foreground">Chưa có môn thể thao để chọn.</p>}
      {rank?<div className="mt-3 flex items-center gap-4"><RankEmblem tier={rank.rankTier} size="hero" previewScale={250/88}/><div className="min-w-0"><p className="text-sm font-semibold">{getRankAsset(rank.rankTier).label}</p><p className="mt-2 text-3xl font-bold tabular-nums"><EloValue value={rank.ratingPoints} tier={rank.rankTier}/><span className="ml-1 text-sm font-medium text-muted-foreground">Elo</span></p></div></div>:<div role="status" className="mt-4 flex items-center gap-3 text-sm text-muted-foreground"><CircleHelp className="size-8 shrink-0" aria-hidden="true"/>Chưa có xếp hạng</div>}
    </>}
    <Link to="/profile/seasons" className="mt-3 inline-block rounded text-xs font-medium text-primary underline underline-offset-4 focus-visible:outline-2 focus-visible:outline-ring">Xem lịch sử mùa giải</Link>
  </section>;
}
export default function ProfileRankSummary() {
  const read=useSeasonRead(async()=>{
    const [ranks,response]=await Promise.all([userService.getMyRanks(),getPublicSports()]);
    if(!Array.isArray(ranks)||!Array.isArray(response.data))throw new Error('Dữ liệu xếp hạng hiện tại chưa hợp lệ.');
    return {ranks,sports:response.data};
  });
  return <ProfileRankView ranks={read.data?.ranks??[]} sports={read.data?.sports??[]} loading={read.loading} error={read.error} retry={read.retry}/>;
}
