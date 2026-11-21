import { useState } from 'react';
import { Link } from 'react-router-dom';
import { ReadState, SeasonPager, useSeasonRead } from '@/components/shared/season-ui';
import { RankBadge } from '@/components/shared/rank-emblem';
import { Badge } from '@/components/ui/badge';
import { seasonService } from '@/services/seasonService';

const results={WIN:'Thắng',LOSS:'Thua',DRAW:'Hòa',FORFEIT:'Xử lý bỏ cuộc'};
export function MatchResultBadge({result}) {
  return <Badge variant="outline" className={result==='WIN'?'border-primary/25 bg-primary/10 text-primary':result==='LOSS'?'border-destructive/25 bg-destructive/5 text-destructive':'bg-muted text-foreground'}>{results[result]??'Chưa xác minh'}</Badge>;
}
export function MatchPlayedTime({value}) {
  const date=value?new Date(value):null;
  if(!date||!Number.isFinite(date.getTime()))return <span className="text-muted-foreground">Chưa rõ thời gian</span>;
  return <time dateTime={value} className="block whitespace-nowrap tabular-nums"><span className="block font-medium">{date.toLocaleDateString('vi-VN',{day:'2-digit',month:'2-digit',year:'numeric'})}</span><span className="mt-1 block text-xs text-muted-foreground">{date.toLocaleTimeString('vi-VN',{hour:'2-digit',minute:'2-digit'})}</span></time>;
}
const ratingVerified=m=>m.ratingEvidence==='PERSISTED_RECEIPT';
const deltaText=m=>!ratingVerified(m)||m.eloDelta==null?'—':m.eloDelta>0?`+${m.eloDelta}`:m.eloDelta;
const deltaColor=m=>!ratingVerified(m)?'text-muted-foreground':m.eloDelta>0?'text-primary':m.eloDelta<0?'text-destructive':'text-foreground';
function TieBreak({match:m}) { return m.wonTieBreak!=null?<p className="mt-2 text-xs leading-relaxed text-muted-foreground">{m.wonTieBreak?'Thắng':'Thua'} tie-break · Elo tính hòa</p>:null; }
function HistoricalTier({match:m}) {return ratingVerified(m)&&m.tierAfter?<RankBadge tier={m.tierAfter} size="sm"/>:<span className="text-xs text-muted-foreground">{ratingVerified(m)?'Chưa có bậc':'Chưa xác minh Elo'}</span>;}
export function MatchHistoryTable({items=[],sports=[]}) {
  const sportLabel=m=>`${sports.find(s=>Number(s.id)===m.sportId)?.name??`Môn #${m.sportId}`} · Mùa #${m.rankSeasonId}`;
  if(!items.length)return <p role="status" className="rounded-xl border p-6 text-sm text-muted-foreground">Không có trận đã hoàn tất phù hợp bộ lọc.</p>;
  return <><p className="text-xs text-muted-foreground">Thời gian theo múi giờ địa phương ({Intl.DateTimeFormat().resolvedOptions().timeZone}).</p>
    <div className="grid gap-4 md:grid-cols-2 xl:hidden">{items.map(m=><article key={m.matchId} aria-label={`Trận #${m.matchId}`} className="min-w-0 space-y-4 rounded-2xl border bg-card p-4 sm:p-5">
      <header className="flex items-start justify-between gap-3"><div><p className="mb-2 text-xs font-medium text-primary">{sportLabel(m)}</p><h3 className="font-bold">Trận #{m.matchId}</h3><p className="mt-1 text-xs text-muted-foreground">{m.roundName??'Chưa rõ vòng'} · Giải #{m.tournamentId}</p></div><MatchResultBadge result={m.result}/></header>
      <div className="rounded-xl bg-muted/30 p-3"><p className="break-words font-semibold [overflow-wrap:anywhere]">{m.ownTeamName??`Đội #${m.ownTeamId}`}</p><p className="mt-1 break-words text-sm text-muted-foreground [overflow-wrap:anywhere]">Đối thủ: {m.opponentTeamName??`Đội #${m.opponentTeamId}`}</p><div className="mt-3 flex items-end justify-between gap-3"><MatchPlayedTime value={m.playedAt}/><p className="text-2xl font-bold tabular-nums">{m.ownScore!=null&&m.opponentScore!=null?`${m.ownScore} – ${m.opponentScore}`:'—'}</p></div><TieBreak match={m}/></div>
      <dl className="grid grid-cols-3 gap-2"><div><dt className="text-xs text-muted-foreground">Elo trước</dt><dd className="mt-1 text-lg font-semibold tabular-nums">{ratingVerified(m)?m.eloBefore??'—':'—'}</dd></div><div><dt className="text-xs text-muted-foreground">Thay đổi Elo</dt><dd className={`mt-1 text-lg font-bold tabular-nums ${deltaColor(m)}`}>{deltaText(m)}</dd></div><div><dt className="text-xs text-muted-foreground">Elo sau trận</dt><dd className="mt-1 text-lg font-semibold tabular-nums">{ratingVerified(m)?m.eloAfter??'—':'—'}</dd></div></dl><HistoricalTier match={m}/>
    </article>)}</div>
    <div role="region" aria-label="Lịch sử trận đấu, có thể cuộn ngang" tabIndex={0} className="hidden overflow-x-auto rounded-xl border focus-visible:outline-2 focus-visible:outline-ring xl:block">
    <table className="w-full min-w-[900px] table-fixed text-left text-sm"><caption className="sr-only">Kết quả và Elo từ biên nhận lịch sử từng trận</caption><colgroup>{[14,11,23,13,8,9,10,12].map((width,i)=><col key={i} style={{width:`${width}%`}}/>)}</colgroup>
      <thead className="bg-muted/40"><tr>{['Trận / vòng','Thời gian','Hai đội','Kết quả','Tỷ số','Elo trước','Thay đổi Elo','Elo sau / Bậc'].map(label=><th scope="col" key={label} className="px-3 py-4 font-semibold">{label}</th>)}</tr></thead>
      <tbody>{items.map(m=>{
        const rated=m.ratingEvidence==='PERSISTED_RECEIPT';
        return <tr key={m.matchId} className="border-t align-top hover:bg-muted/30">
          <td className="p-3"><p className="mb-2 text-xs font-medium text-primary">{sportLabel(m)}</p><p className="font-semibold">Trận #{m.matchId}</p><p className="mt-1 text-xs text-muted-foreground">{m.roundName??'Chưa rõ vòng'} · Giải #{m.tournamentId}</p>{m.matchDetailUrl&&/^\/matches\/\d+$/.test(m.matchDetailUrl)&&<Link to={m.matchDetailUrl} className="text-primary underline">Xem chi tiết</Link>}</td>
          <td className="p-3"><MatchPlayedTime value={m.playedAt}/></td><td className="space-y-2 break-words p-3 [overflow-wrap:anywhere]"><p className="font-semibold">{m.ownTeamName??`Đội #${m.ownTeamId}`}</p><p className="text-xs text-muted-foreground">Đối thủ: <span className="text-sm">{m.opponentTeamName??`Đội #${m.opponentTeamId}`}</span></p></td>
          <td className="p-3"><MatchResultBadge result={m.result}/><TieBreak match={m}/></td>
          <td className="p-3 font-semibold tabular-nums">{m.ownScore!=null&&m.opponentScore!=null?`${m.ownScore} – ${m.opponentScore}`:'—'}</td>
          <td className="p-3 tabular-nums">{rated?(m.eloBefore??'—'):'—'}</td>
          <td className={`p-3 text-base font-bold tabular-nums ${deltaColor(m)}`}>{deltaText(m)}</td>
          <td className="p-3"><p className="mb-2 text-base font-semibold tabular-nums">{rated?(m.eloAfter??'—'):'—'}</p><HistoricalTier match={m}/></td>
        </tr>;
      })}</tbody>
    </table>
  </div></>;
}
export default function PersonalMatchHistory({sportId,seasonId,sports=[]}) {
  const [result,setResult]=useState(''),[page,setPage]=useState(1);
  const read=useSeasonRead(()=>seasonService.matches({...sportId?{sportId:Number(sportId)}:{},...seasonId?{rankSeasonId:Number(seasonId)}:{},result:result||undefined,page,size:10}),[sportId,seasonId,result,page]);
  return <section aria-label="Lịch sử ranked matches" className="space-y-4" aria-busy={read.loading}>
    <label className="block space-y-2 text-sm font-medium"><span className="block">Kết quả trận đấu</span><select value={result} onChange={e=>{setResult(e.target.value);setPage(1);}} className="h-12 w-full rounded-lg border border-input bg-background px-3 focus-visible:outline-2 focus-visible:outline-ring sm:w-60"><option value="">Tất cả</option><option value="WIN">Thắng</option><option value="LOSS">Thua</option><option value="DRAW">Hòa</option><option value="FORFEIT">Bỏ cuộc</option></select></label>
    <ReadState loading={read.loading} error={read.error} retry={read.retry}/>
    {!read.loading&&!read.error&&read.data&&<><MatchHistoryTable items={read.data.items} sports={sports}/><SeasonPager total={read.data.total} page={page} size={10} onPage={setPage} label="Phân trang lịch sử trận đấu" noun="trận"/></>}
    <p className="text-xs leading-relaxed text-muted-foreground">Elo từng trận lấy từ biên nhận đã lưu, độc lập với Elo hiện tại và reset cuối mùa. Dấu — nghĩa là chưa có bằng chứng hợp lệ. Tên đội là thông tin hiển thị hiện tại của đội đã tham gia.</p>
  </section>;
}
