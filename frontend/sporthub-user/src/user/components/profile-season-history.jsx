import { useState } from 'react';
import { Link } from 'react-router-dom';
import { Card, CardContent } from '@/components/ui/card';
import { seasonService } from '@/services/seasonService';
import { DataNotice, localDate, ReadState, SeasonPager, SeasonSummary, Standings, useSeasonRead } from '@/components/shared/season-ui';
import { EloValue } from '@/components/shared/rank-tier';

export function ProfileSeasonEntry({ entry }) {
  const { season, dataStatus, current, final } = entry;
  const standing = season.status === 'CLOSED' ? final : ['ACTIVE','CLOSING'].includes(season.status) ? current : null;
  return <article className="rounded-xl border p-4 space-y-4"><SeasonSummary season={season}/><DataNotice status={dataStatus}/>{standing && <Standings items={[standing]} historical={season.status === 'CLOSED'}/>}
    {season.status === 'CLOSED' && final && <p className="text-sm">Elo khởi đầu mùa kế tiếp: <EloValue value={final.nextSeasonInitialRating}/> · Chốt lúc {localDate(season.closedAt)}</p>}
  </article>;
}
export default function ProfileSeasonHistory() {
  const [page,setPage] = useState(1);
  const state = useSeasonRead(() => seasonService.mine({page,size:10}),[page]);
  return <Card className="mt-6"><CardContent className="space-y-5"><div className="flex flex-wrap justify-between gap-2"><h2 className="text-xl font-bold">Xếp hạng & lịch sử mùa của tôi</h2><Link className="text-primary underline text-sm" to="/leaderboard">Xem bảng xếp hạng</Link></div><ReadState {...state} empty={state.data?.total === 0}/>{state.data && <>{state.data.items.map(entry => <ProfileSeasonEntry key={entry.season.id} entry={entry}/>)}<SeasonPager {...state.data} onPage={setPage}/></>}</CardContent></Card>;
}
