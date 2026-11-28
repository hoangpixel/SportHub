import { useEffect, useState } from 'react';
import { Card, CardContent } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import teamService from '@/services/teamService';
import { showToast } from '@/services/toast';
import TeamLogo from './TeamLogo';

export default function TeamInvitations({ teamId, revision, onChanged }) {
  const [page, setPage] = useState(1);
  const [result, setResult] = useState({ items: [], totalItems: 0, totalPages: 0 });
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [refresh, setRefresh] = useState(0);
  useEffect(() => { setPage(1); }, [teamId]);
  useEffect(() => {
    let active = true; setLoading(true);
    (teamId ? teamService.pendingInvitations(teamId, { page, size: 10 }) : teamService.myInvitations({ page, size: 10 }))
      .then(r => { if (active) { if (page > 1 && !r.data.items.length) setPage(1); else setResult(r.data); } })
      .catch(e => { if (active) setError(e.response?.data?.message || 'Không tải được lời mời.'); })
      .finally(() => { if (active) setLoading(false); });
    return () => { active = false; };
  }, [teamId, page, revision, refresh]);
  const respond = async (invitation, operation) => {
    setBusy(true); setError('');
    try {
      await operation(invitation.id);
      if (!teamId) window.dispatchEvent(new Event('team-invitations-changed'));
      showToast(teamId ? 'Đã hủy lời mời.' : operation === teamService.acceptInvitation ? 'Đã tham gia đội.' : 'Đã từ chối lời mời.');
      onChanged();
    }
    catch (e) { setError(e.response?.data?.message || 'Không xử lý được lời mời.'); }
    finally { setBusy(false); setRefresh(v => v + 1); }
  };
  return <Card className="rounded-2xl"><CardContent className="p-6 space-y-4">
    <h2 className="font-bold">{teamId ? 'Lời mời đang chờ' : 'Lời mời tham gia đội'} <span aria-label="Số lời mời đang chờ" className="rounded-full bg-primary/10 px-2 text-primary">{result.totalItems}</span></h2>
    {error && <p role="alert" className="text-sm text-destructive">{error} <Button variant="ghost" disabled={busy} onClick={() => { setError(''); setRefresh(v => v + 1); }}>Thử lại</Button></p>}
    {loading ? <p role="status">Đang tải lời mời…</p> : <>
      {!result.items.length && !error && <p className="text-sm text-muted-foreground">Không có lời mời đang chờ.</p>}
      <ul className="divide-y">{result.items.map(invitation => <li key={invitation.id} className="flex flex-wrap items-center gap-3 py-3">
        <TeamLogo team={{ name: invitation.teamName, logoUrl: invitation.logoUrl, logoDisplayUrl: invitation.logoDisplayUrl }} />
        <div className="flex-1 min-w-40"><p className="text-sm font-semibold">{teamId ? `Đã mời ${invitation.inviteeName}` : `Bạn được mời tham gia đội ${invitation.teamName} — ${invitation.sportName}.`}</p>
          <p className="text-xs text-muted-foreground">Người gửi: {invitation.inviterName} · {new Date(invitation.createdAt + (/[zZ]|[+-]\d\d:\d\d$/.test(invitation.createdAt) ? '' : 'Z')).toLocaleDateString('vi-VN')}</p>
          {!teamId && !invitation.canAccept && <p className="text-xs text-muted-foreground">Đội không hoạt động hoặc người gửi không còn quyền mời.</p>}</div>
        {teamId ? <Button variant="outline" disabled={busy} onClick={() => respond(invitation, teamService.cancelInvitation)}>Hủy lời mời</Button> : <div className="flex gap-2">
          <Button disabled={busy || !invitation.canAccept} onClick={() => respond(invitation, teamService.acceptInvitation)}>Chấp nhận</Button>
          <Button variant="outline" disabled={busy} onClick={() => respond(invitation, teamService.declineInvitation)}>Từ chối</Button></div>}
      </li>)}</ul>
      {result.totalPages > 1 && <nav className="flex items-center gap-3" aria-label="Phân trang lời mời"><Button variant="outline" disabled={busy || page <= 1} onClick={() => setPage(v => v - 1)}>Trước</Button><span>{page}/{result.totalPages}</span><Button variant="outline" disabled={busy || page >= result.totalPages} onClick={() => setPage(v => v + 1)}>Sau</Button></nav>}
    </>}
  </CardContent></Card>;
}
