import { useState } from 'react';
import axiosClient from '@/config/axiosClient';
import { getPublicSports } from '@/services/sportService';
import { rankAppearance } from '@/services/rank-appearance';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/components/ui/dialog';
import { RemoteState, useRemote } from '@/components/shared/venue-api';
import AvatarPreview from '@/components/shared/avatar-preview';
import UserAvatar from '@/components/ui/user-avatar';
import SearchableSelect from '@/components/shared/searchable-select';
import PrivateTextPreview from '@/components/shared/private-text-preview';
import { RankBadge } from '@/components/shared/rank-emblem';

const tiers = [{ value: '', label: 'Tất cả bậc' }, ...Object.entries(rankAppearance).map(([value, appearance]) => ({ value, label: appearance.label }))];
const readSports = async () => (await getPublicSports()).data;
const rankName = rank => rank.fullName || rank.username;
const stats = [['rankedMatches', 'Trận xếp hạng'], ['wins', 'Thắng'], ['draws', 'Hòa'], ['losses', 'Thua']];

export default function AdminRanksPage() {
  const sports = useRemote(readSports);
  const [sport, setSport] = useState('');
  const selectedSport = sport || sports.data?.[0]?.id;
  return <section className="space-y-5">
    <header><h1 className="text-2xl font-bold">Xếp hạng người chơi</h1><p className="text-sm text-muted-foreground">Tra cứu Rank và Elo theo môn thể thao.</p></header>
    <RemoteState resource={sports} />
    {sports.data?.length ? <>
      <SearchableSelect label="Môn thể thao" value={selectedSport} onChange={setSport}
        options={sports.data.map(item => ({ value: item.id, label: item.name }))} />
      <RankResults key={selectedSport} sportId={selectedSport} />
    </> : sports.data && <p>Chưa có môn thể thao.</p>}
  </section>;
}

function RankResults({ sportId }) {
  const [keyword, setKeyword] = useState('');
  const [search, setSearch] = useState('');
  const [tier, setTier] = useState('');
  const [page, setPage] = useState(1);
  const [detail, setDetail] = useState(null);
  const ranks = useRemote(async () => (await axiosClient.get('/user-sport-ranks/admin', {
    params: { sportId, page, tier: tier || undefined, search: search || undefined },
  })).data, [sportId, tier, page, search]);
  const pages = ranks.data ? Math.ceil(ranks.data.totalItems / ranks.data.pageSize) : 0;

  return <>
    <form className="grid items-end gap-3 sm:grid-cols-[minmax(0,2fr)_minmax(0,1fr)_auto]"
      onSubmit={event => { event.preventDefault(); setSearch(keyword.trim()); setPage(1); }}>
      <label className="grid gap-1 text-sm">Tìm người chơi<Input placeholder="Họ tên, username hoặc email" value={keyword} maxLength={150} onChange={event => setKeyword(event.target.value)} /></label>
      <SearchableSelect label="Bậc Rank" value={tier} onChange={value => { setTier(value); setPage(1); }} options={tiers} />
      <Button type="submit">Tìm kiếm</Button>
    </form>
    <RemoteState resource={ranks} />
    {ranks.data?.items.length ? <>
      <div className="overflow-x-auto rounded-xl border bg-card"><table className="w-full min-w-max text-left text-sm">
        <thead className="bg-muted/60 text-muted-foreground"><tr>
          {['Người chơi', 'Email', 'Rank', 'Elo', 'Trận', 'Chi tiết'].map(title => <th key={title} scope="col" className="px-4 py-3">{title}</th>)}
        </tr></thead>
        <tbody>{ranks.data.items.map(rank => <tr key={rank.id} className="border-t">
          <td className="px-4 py-3"><div className="flex items-center gap-3">
            <AvatarPreview src={rank.avatarUrl} name={rankName(rank)} username={rank.username} className="size-9 rounded-full object-cover" />
            <div className="min-w-0"><p className="max-w-56 truncate font-semibold" title={rankName(rank)}>{rankName(rank)}</p>
              <div className="max-w-48"><PrivateTextPreview label="Tên tài khoản" value={'@' + rank.username} /></div></div>
          </div></td>
          <td className="px-4 py-3"><div className="max-w-56"><PrivateTextPreview label="Email" value={rank.email || 'Chưa có email'} /></div></td>
          <td className="px-4 py-3"><RankBadge tier={rank.rankTier} size="sm" /></td>
          <td className="px-4 py-3 font-bold tabular-nums">{rank.ratingPoints}</td>
          <td className="px-4 py-3 tabular-nums">{rank.rankedMatches}</td>
          <td className="px-4 py-3"><Button variant="outline" size="sm" onClick={() => setDetail(rank)}>Xem chi tiết</Button></td>
        </tr>)}</tbody>
      </table></div>
      {pages > 1 && <nav className="flex flex-wrap items-center justify-center gap-3" aria-label="Phân trang xếp hạng">
        <Button variant="outline" disabled={page === 1} onClick={() => setPage(page - 1)}>Trước</Button>
        <span>Trang {page}/{pages}</span>
        <Button variant="outline" disabled={page >= pages} onClick={() => setPage(page + 1)}>Sau</Button>
      </nav>}
    </> : ranks.data && <p className="rounded-xl border border-dashed p-8 text-center text-muted-foreground">Không có người chơi phù hợp.</p>}
    <Dialog open={!!detail} onOpenChange={open => { if (!open) setDetail(null); }}>
      {detail && <DialogContent>
        <DialogTitle>Chi tiết xếp hạng</DialogTitle>
        <DialogDescription>{detail.sportName}</DialogDescription>
        <div className="flex min-w-0 items-center gap-4 rounded-xl border p-4">
          <UserAvatar src={detail.avatarUrl} name={rankName(detail)} className="size-16 shrink-0 rounded-full object-cover" />
          <div className="min-w-0">
            <p className="truncate font-semibold" title={rankName(detail)}>{rankName(detail)}</p>
            <p className="truncate text-muted-foreground" title={detail.username}>@{detail.username}</p>
            <p className="truncate text-muted-foreground" title={detail.email}>{detail.email}</p>
          </div>
        </div>
        <div><RankBadge tier={detail.rankTier} elo={detail.ratingPoints} /></div>
        <dl className="grid grid-cols-2 gap-3">
          {stats.map(([key, label]) => <div key={key} className="rounded-lg border bg-card p-3"><dt className="text-muted-foreground">{label}</dt><dd className="font-bold tabular-nums">{detail[key]}</dd></div>)}
        </dl>
      </DialogContent>}
    </Dialog>
  </>;
}
