import { useEffect, useState } from 'react';
import { Button } from '@/components/ui/button';
import { Badge } from '@/components/ui/badge';
import { seasonLabels, seasonError, dataLabels } from '@/services/season-contract';

export function useSeasonRead(read, dependencies = []) {
  const [state, setState] = useState({ data:null, loading:true, error:null });
  const [revision, setRevision] = useState(0);
  useEffect(() => {
    let active = true;
    setState({ data:null, loading:true, error:null });
    Promise.resolve().then(read).then(data => { if (active) setState({ data, loading:false, error:null }); },
      error => { if (active) setState({ data:null, loading:false, error }); });
    return () => { active = false; };
  }, [...dependencies, revision]);
  return { ...state, retry:() => setRevision(n => n+1) };
}
export const localDate = value => value ? new Date(value).toLocaleString('vi-VN') : '—';
export function SeasonStatus({ status }) { return <Badge variant="outline">{seasonLabels[status] || status}</Badge>; }
export function ReadState({ loading, error, retry, empty = false }) {
  if (loading) return <p role="status" className="py-8 text-muted-foreground animate-pulse">Đang tải dữ liệu mùa…</p>;
  if (error) return <div role="alert" className="space-y-3 rounded-xl border border-destructive/40 p-4"><p>{seasonError(error)}</p><Button variant="outline" onClick={retry}>Thử lại</Button></div>;
  if (empty) return <p className="py-8 text-muted-foreground">Chưa có dữ liệu mùa.</p>;
  return null;
}
export function SeasonPager({ total, page, size, onPage, disabled = false }) {
  const pages = Math.max(1, Math.ceil(total / size));
  return <nav aria-label="Phân trang mùa" className="flex flex-wrap items-center justify-between gap-3 pt-4 text-sm">
    <span>Trang {page} / {pages} · {total} kết quả</span><div className="flex gap-2"><Button variant="outline" disabled={disabled || page <= 1} onClick={() => onPage(page-1)}>Trước</Button><Button variant="outline" disabled={disabled || page >= pages} onClick={() => onPage(page+1)}>Sau</Button></div>
  </nav>;
}
export function Standings({ items = [], historical = false }) {
  return <div className="overflow-x-auto"><table className="w-full text-sm text-left"><caption className="sr-only">Bảng xếp hạng theo mùa</caption>
    <thead><tr className="border-b text-muted-foreground">{['Hạng','Người chơi',historical ? 'Elo cuối mùa' : 'Elo','Bậc','Trận','Thắng','Thua','Hòa'].map(t => <th key={t} scope="col" className="p-3 whitespace-nowrap">{t}</th>)}</tr></thead>
    <tbody>{items.map(r => <tr key={r.userId} className="border-b hover:bg-muted/40"><td className="p-3 font-bold">#{r.position}</td><td className="p-3">Người chơi #{r.userId}</td><td className="p-3 font-semibold">{r.ratingPoints}</td><td className="p-3">{r.rankTier}</td><td className="p-3">{r.rankedMatches}</td><td className="p-3">{r.wins}</td><td className="p-3">{r.losses}</td><td className="p-3">{r.draws}</td></tr>)}</tbody>
  </table></div>;
}
export function SeasonSummary({ season }) {
  return <div className="space-y-2"><p className="text-sm text-muted-foreground">{season.sportName || `Môn #${season.sportId}`} · Mùa {season.seasonNumber}</p><h2 className="text-xl font-bold">{season.name}</h2><SeasonStatus status={season.status}/><p className="text-sm text-muted-foreground">{localDate(season.startAt)} → {localDate(season.endAt)} · Giờ địa phương ({Intl.DateTimeFormat().resolvedOptions().timeZone})</p></div>;
}
export function DataNotice({ status }) { return <p role="status" className="rounded-xl bg-muted p-3 text-sm">{dataLabels[status] || status}</p>; }
