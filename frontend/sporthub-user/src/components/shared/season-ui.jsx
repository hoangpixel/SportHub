import { useEffect, useState } from 'react';
import { Button } from '@/components/ui/button';
import { Badge } from '@/components/ui/badge';
import { ChevronLeft, ChevronRight } from 'lucide-react';
import { seasonLabels, seasonError, dataLabels } from '@/services/season-contract';

export function useSeasonRead(read, dependencies = []) {
  const [revision, setRevision] = useState(0);
  const key = [...dependencies,revision];
  const [state, setState] = useState({ data:null, loading:true, error:null, key:null });
  useEffect(() => {
    let active = true;
    setState({ data:null, loading:true, error:null, key });
    Promise.resolve().then(() => active ? read() : undefined).then(data => { if (active) setState({ data, loading:false, error:null, key }); },
      error => { if (active) setState({ data:null, loading:false, error, key }); });
    return () => { active = false; };
  }, [...dependencies, revision]);
  // Hide the previous dataset during the render that changes the request, before effects run.
  const current=state.key?.length===key.length && state.key.every((value,i)=>Object.is(value,key[i]));
  return { data:current?state.data:null, loading:!current || state.loading, error:current?state.error:null, retry:() => setRevision(n => n+1) };
}
export const localDate = value => value ? new Date(value).toLocaleString('vi-VN') : '—';
export function SeasonStatus({ status }) { return <Badge variant="outline">{Object.hasOwn(seasonLabels,status) ? seasonLabels[status] : 'Chưa xác định trạng thái'}</Badge>; }
export function ReadState({ loading, error, retry, empty = false }) {
  if (loading) return <p role="status" className="py-8 text-muted-foreground animate-pulse">Đang tải dữ liệu mùa…</p>;
  if (error) return <div role="alert" className="space-y-3 rounded-xl border border-destructive/40 p-4"><p>{seasonError(error)}</p><Button variant="outline" onClick={retry}>Thử lại</Button></div>;
  if (empty) return <p className="py-8 text-muted-foreground">Chưa có dữ liệu mùa.</p>;
  return null;
}
export function SeasonPager({ total, page, size, onPage, disabled = false, label = 'Phân trang mùa', noun = 'kết quả' }) {
  const pages = Math.max(1, Math.ceil(total / size));
  return <nav aria-label={label} className="flex flex-wrap items-center justify-between gap-3 pt-4 text-sm">
    <span aria-live="polite">Trang {page} / {pages} · {total} {noun}</span><div className="flex gap-2"><Button variant="outline" className="aria-disabled:opacity-50" focusableWhenDisabled={disabled} disabled={disabled || page <= 1} onClick={() => onPage(page-1)}><ChevronLeft size={15} aria-hidden="true"/>Trước</Button><Button variant="outline" className="aria-disabled:opacity-50" focusableWhenDisabled={disabled} disabled={disabled || page >= pages} onClick={() => onPage(page+1)}>Sau<ChevronRight size={15} aria-hidden="true"/></Button></div>
  </nav>;
}
export function Standings({ items = [], historical = false }) {
  return <><p className="text-xs text-muted-foreground sm:hidden">Cuộn ngang để xem đủ thống kê.</p><div tabIndex={0} role="region" aria-label="Bảng xếp hạng, có thể cuộn ngang" className="overflow-x-auto rounded-lg focus-visible:outline-2 focus-visible:outline-ring"><table className="w-full text-sm text-left"><caption className="sr-only">Bảng xếp hạng theo mùa</caption>
    <thead><tr className="border-b text-muted-foreground">{['Hạng','Người chơi',historical ? 'Elo cuối mùa' : 'Elo','Bậc','Trận','Thắng','Thua','Hòa'].map(t => <th key={t} scope="col" className="p-3 whitespace-nowrap">{t}</th>)}</tr></thead>
    <tbody>{items.map(r => <tr key={r.userId} className="border-b hover:bg-muted/40"><td className="p-3 font-bold">#{r.position}</td><td className="p-3 whitespace-nowrap">Người chơi #{r.userId}</td><td className="p-3 font-semibold">{r.ratingPoints}</td><td className="p-3 whitespace-nowrap">{rankTierLabel(r.rankTier)}</td><td className="p-3">{r.rankedMatches}</td><td className="p-3">{r.wins}</td><td className="p-3">{r.losses}</td><td className="p-3">{r.draws}</td></tr>)}</tbody>
  </table></div></>;
}
export function SeasonSummary({ season }) {
  return <div className="space-y-2 min-w-0 [overflow-wrap:anywhere]"><p className="text-sm text-muted-foreground">{season.sportName || `Môn #${season.sportId}`} · Mùa {season.seasonNumber}</p><h2 className="text-xl font-bold">{season.name}</h2><SeasonStatus status={season.status}/><p className="text-sm text-muted-foreground">{localDate(season.startAt)} → {localDate(season.endAt)} · Giờ địa phương ({Intl.DateTimeFormat().resolvedOptions().timeZone})</p></div>;
}
export function rankTierLabel(tier) { const labels={IRON:'Sắt',BRONZE:'Đồng',SILVER:'Bạc',GOLD:'Vàng',PLATINUM:'Bạch kim',EMERALD:'Lục bảo',DIAMOND:'Kim cương',MASTER:'Cao thủ',GRANDMASTER:'Đại cao thủ',CHALLENGER:'Thách đấu'};return Object.hasOwn(labels,tier)?labels[tier]:'Chưa xác định'; }
export function DataNotice({ status }) { return <p role="status" className="rounded-xl bg-muted p-3 text-sm">{Object.hasOwn(dataLabels,status) ? dataLabels[status] : 'Chưa xác minh được dữ liệu mùa giải.'}</p>; }
