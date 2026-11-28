import { useEffect, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { Plus, Users, Shield, Edit, LogOut, UserRoundMinus, UserPlus } from 'lucide-react';
import { Card, CardContent } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Textarea } from '@/components/ui/textarea';
import { Dialog, DialogContent, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import teamService from '@/services/teamService';
import { getPublicSports } from '@/services/sportService';
import { getAuthClaims, hasPermission } from '@/services/authz';
import { showToast } from '@/services/toast';
import { saveTeamWithLogo } from '@/services/teamActions';
import TeamLogo from './TeamLogo';
import TeamLogoPicker from './TeamLogoPicker';
import TeamInvitations from './TeamInvitations';
import TeamMembershipConfirm from './TeamMembershipConfirm';

const blank = { name: '', sportId: '', description: '' };
const message = error => error.response?.data?.message || Object.values(error.response?.data?.errors || {}).flat().join(' ') ||
  (error.response?.status === 403 ? 'Bạn không có quyền thực hiện thao tác này.' : 'Không thể tải hoặc lưu dữ liệu. Vui lòng thử lại.');

export default function TeamWorkspace({ admin = false }) {
  const [params, setParams] = useSearchParams();
  const teamId = Number(params.get('team')) || 0;
  const [view, setView] = useState('detail');
  const [page, setPage] = useState(1);
  const [keyword, setKeyword] = useState('');
  const [sportId, setSportId] = useState('');
  const [status, setStatus] = useState('');
  const [result, setResult] = useState({ items: [], totalPages: 0, totalItems: 0 });
  const [sports, setSports] = useState([]);
  const [team, setTeam] = useState(null);
  const [form, setForm] = useState(blank);
  const [email, setEmail] = useState('');
  const [loading, setLoading] = useState(true);
  const [detailLoading, setDetailLoading] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [sportError, setSportError] = useState('');
  const [revision, setRevision] = useState(0);
  const [logoFile, setLogoFile] = useState(null);
  const [confirmation, setConfirmation] = useState(null);
  const [notice, setNotice] = useState('');
  const canCreate = hasPermission('CREATE_TEAM');
  const currentUserId = Number(getAuthClaims().userId);

  useEffect(() => {
    let active = true;
    getPublicSports().then(r => { if (active) { setSports(r.data); setSportError(''); } })
      .catch(e => { if (active) setSportError(message(e)); });
    return () => { active = false; };
  }, [revision]);

  useEffect(() => {
    let active = true;
    setLoading(true); setError('');
    const query = { page, size: 12, keyword: keyword.trim() || undefined, sportId: sportId || undefined, status: status || undefined };
    (admin ? teamService.list(query) : teamService.mine(query)).then(r => {
      if (!active) return;
      if (page > 1 && !r.data.items.length) { setPage(1); return; }
      setResult(r.data);
    }).catch(e => { if (active) { setResult({ items: [], totalPages: 0, totalItems: 0 }); setError(message(e)); } })
      .finally(() => { if (active) setLoading(false); });
    return () => { active = false; };
  }, [admin, page, keyword, sportId, status, revision]);

  useEffect(() => {
    let active = true;
    setTeam(null); setEmail(''); setConfirmation(null);
    if (!teamId) { setDetailLoading(false); return; }
    setDetailLoading(true); setError('');
    teamService.details(teamId).then(r => { if (active) setTeam(r.data); })
      .catch(e => { if (active) setError(message(e)); })
      .finally(() => { if (active) setDetailLoading(false); });
    return () => { active = false; };
  }, [teamId, revision]);

  const choose = id => { setView('detail'); setParams({ team: String(id) }); setConfirmation(null); setError(''); };
  const back = () => { setView('detail'); setParams({}); setConfirmation(null); setLogoFile(null); setError(''); };
  const field = name => ({ value: form[name], onChange: e => setForm(previous => ({ ...previous, [name]: e.target.value })) });
  const mutate = async (action, success, after) => {
    setBusy(true); setError(''); setNotice('');
    try { const response = await action(); after?.(response?.data); setRevision(v => v + 1); showToast(success); }
    catch (e) { setError(message(e)); }
    finally { setBusy(false); }
  };
  const submit = async event => {
    event.preventDefault();
    setBusy(true); setError(''); setNotice('');
    const creating = view === 'create';
    const data = { name: form.name.trim(), description: form.description.trim() || null, ...(creating ? { sportId: Number(form.sportId) } : {}) };
    try {
      const saved = await saveTeamWithLogo({ id: creating ? null : teamId, data, file: logoFile });
      choose(saved.team.id); setLogoFile(null); setRevision(v => v + 1);
      if (saved.logoError) {
        const text = `${creating ? 'Đội đã được tạo' : 'Thông tin đội đã được lưu'}, nhưng logo chưa được cập nhật. ${message(saved.logoError)}`;
        setNotice(text); showToast(text, 'warning');
      } else showToast(creating ? 'Đã tạo đội.' : 'Đã cập nhật đội.');
    } catch (e) { setError(message(e)); }
    finally { setBusy(false); }
  };
  const confirmMembership = () => {
    if (!confirmation || busy) return;
    const leaving = confirmation.kind === 'leave';
    mutate(() => teamService.removeMember(teamId, leaving ? currentUserId : confirmation.member.userId),
      leaving ? 'Đã rời đội.' : 'Đã loại thành viên khỏi đội.', () => { setConfirmation(null); if (leaving) back(); });
  };
  const active = team?.status === 'ACTIVE';
  const showForm = view === 'create' || (teamId && team && view === 'edit');
  const closeForm = () => {
    if (busy) return;
    setView('detail');
    setLogoFile(null);
    setError('');
  };

  return <section className="space-y-6" aria-label={admin ? 'Quản lý đội thể thao' : 'Đội của tôi'}>
    <div className="flex flex-wrap items-center justify-between gap-4 border-b border-border pb-6">
      <div className={admin ? "subpage-heading-accent" : undefined}><span className="text-[11px] font-bold text-muted-foreground uppercase tracking-widest">{admin ? 'ĐỘI THỂ THAO' : 'ĐỘI CỦA TÔI'}</span>
        <h1 className="text-2xl font-black sm:text-3xl">{admin ? 'Quản lý đội thể thao' : 'Cùng đồng đội, tiến xa hơn.'}</h1>
        <p className="text-xs text-muted-foreground mt-1">Quản lý đội và thành viên lâu dài của SportHub.</p></div>
      <div className="flex gap-2">
        {(teamId !== 0 || view === 'create') && <Button variant="outline" disabled={busy} onClick={back}>← Danh sách đội</Button>}
        {!teamId && view !== 'create' && canCreate && <Button onClick={() => { setForm(blank); setLogoFile(null); setView('create'); setError(''); setNotice(''); }}><Plus className="size-4" /> Tạo đội mới</Button>}
      </div>
    </div>
    {error && !showForm && <div role="alert" className="rounded-lg border border-destructive p-3 text-sm text-destructive">{error}<Button variant="ghost" onClick={() => setRevision(v => v + 1)} disabled={busy}>Thử tải lại</Button></div>}
    {sportError && !showForm && <p role="alert" className="text-sm text-destructive">Không tải được môn thể thao: {sportError}</p>}
    {notice && <p role="alert" className="rounded-lg border p-3 text-sm">{notice}</p>}
    {!admin && !teamId && view !== 'create' && <TeamInvitations revision={revision} onChanged={() => setRevision(v => v + 1)} />}
    <Dialog open={Boolean(showForm)} onOpenChange={open => { if (!open) closeForm(); }}>
      <DialogContent className="sm:max-w-2xl" showCloseButton={!busy}>
      <DialogHeader className="pr-10"><DialogTitle>{view === 'create' ? 'Tạo đội mới' : 'Chỉnh sửa đội'}</DialogTitle></DialogHeader>
      {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
      {sportError && <p role="alert" className="text-sm text-destructive">Không tải được môn thể thao: {sportError}</p>}
      <form onSubmit={submit} aria-busy={busy}>
      <fieldset disabled={busy} className="space-y-4">
        <div className="space-y-1"><Label htmlFor="team-name">Tên đội *</Label><Input id="team-name" required maxLength={150} {...field('name')} /></div>
        {view === 'create' && <div className="space-y-1"><Label htmlFor="team-sport">Môn thể thao *</Label>
          <select id="team-sport" required className="w-full rounded-md border border-input bg-background p-2 text-sm" {...field('sportId')}><option value="">Chọn môn thể thao</option>{sports.filter(s => s.status === 'ACTIVE').map(s => <option key={s.id} value={s.id}>{s.name}</option>)}</select></div>}
        <TeamLogoPicker currentUrl={view === 'create' ? null : team?.logoDisplayUrl} file={logoFile} onChange={setLogoFile} disabled={busy} />
        <div className="space-y-1"><Label htmlFor="team-description">Mô tả</Label><Textarea id="team-description" maxLength={10000} {...field('description')} /></div>
        <div className="flex gap-2"><Button disabled={busy || (view === 'create' && !form.sportId)} type="submit">{busy ? (logoFile ? 'Đang lưu / upload logo…' : 'Đang lưu…') : 'Lưu đội'}</Button><Button variant="outline" type="button" disabled={busy} onClick={closeForm}>Hủy</Button></div>
      </fieldset>
      </form>
      </DialogContent>
    </Dialog>
    {teamId ? <>
      {detailLoading ? <p role="status">Đang tải đội…</p> : team && <div className="grid gap-6 lg:grid-cols-3">
        <Card className="rounded-2xl"><CardContent className="p-6 space-y-4">
          <TeamLogo team={team} /><h2 className="text-xl font-bold">{team.name}</h2><p className="text-sm text-muted-foreground">{team.sportName} · {active ? 'Hoạt động' : 'Vô hiệu hóa'}</p>
          <p className="text-sm">Chủ đội: {team.ownerName}</p><p className="text-sm whitespace-pre-wrap">{team.description || 'Chưa có mô tả.'}</p>
          <p className="text-sm flex items-center gap-2"><Users className="size-4" />{team.memberCount} thành viên hiện tại</p>
          {team.currentUserRole && <p className="text-sm font-semibold">Vai trò của bạn: {team.currentUserRole === 'OWNER' ? 'Chủ đội (OWNER)' : 'Thành viên (MEMBER)'}</p>}
          {team.canManage && <div className="flex flex-wrap gap-2">
            {active && <Button variant="outline" disabled={busy} onClick={() => { setForm({ name: team.name, description: team.description || '', sportId: String(team.sportId) }); setLogoFile(null); setView('edit'); }}><Edit className="size-4" /> Chỉnh sửa / Thay logo</Button>}
            <Button variant="outline" disabled={busy} onClick={() => mutate(() => teamService.setStatus(teamId, active ? 'INACTIVE' : 'ACTIVE'), active ? 'Đã vô hiệu hóa đội.' : 'Đã kích hoạt đội.')}>{active ? 'Vô hiệu hóa đội' : 'Kích hoạt đội'}</Button>
          </div>}
          {active && team.currentUserRole === 'MEMBER' && <Button variant="outline" disabled={busy} onClick={() => setConfirmation({ kind: 'leave', teamName: team.name })}><LogOut className="size-4" /> Rời đội</Button>}
          {!active && <p className="text-sm text-muted-foreground">Đội đã vô hiệu hóa. Thành viên được giữ lại; thao tác thành viên tạm dừng.</p>}
        </CardContent></Card>
        <Card className="rounded-2xl lg:col-span-2"><CardContent className="p-6 space-y-4">
          <h2 className="font-bold flex items-center gap-2"><Shield className="size-4" /> Thành viên của đội</h2>
          {team.canManage && active && <form className="flex gap-2" onSubmit={event => { event.preventDefault(); mutate(() => teamService.invite(teamId, email), 'Đã gửi lời mời. Người nhận cần chấp nhận để tham gia đội.', () => setEmail('')); }}>
            <Input aria-label="Email người được mời" type="email" required maxLength={150} placeholder="Email tài khoản SportHub đã đăng ký" value={email} onChange={e => setEmail(e.target.value)} /><Button type="submit" disabled={busy}><UserPlus className="size-4" /> Gửi lời mời</Button>
          </form>}
          <ul className="divide-y">{team.members.map(member => <li key={member.userId} className="flex items-center gap-3 py-3">
            {member.avatarUrl && <img src={member.avatarUrl} alt="" className="size-9 rounded-full object-cover" />}
            <div className="flex-1"><p className="text-sm font-semibold">{member.fullName}</p><p className="text-xs text-muted-foreground">{member.teamRole === 'OWNER' ? 'Chủ đội' : 'Thành viên'} · {member.status} · tham gia {new Date(member.joinedAt).toLocaleDateString('vi-VN')}</p></div>
            {team.canManage && active && member.userId !== team.ownerUserId && <Button variant="ghost" aria-label={`Loại ${member.fullName}`} disabled={busy} onClick={() => setConfirmation({ kind: 'remove', member })}><UserRoundMinus className="size-4" /> Loại thành viên</Button>}
          </li>)}</ul>{!team.members.length && <p className="text-sm text-muted-foreground">Chưa có thành viên.</p>}
          {team.canManage && <TeamInvitations teamId={teamId} revision={revision} onChanged={() => setRevision(v => v + 1)} />}
        </CardContent></Card>
      </div>}
    </> : <>
      <div className="flex flex-wrap gap-3">
        <Input aria-label="Tìm tên đội" className="max-w-xs" placeholder="Tìm theo tên đội…" maxLength={150} value={keyword} onChange={e => { setKeyword(e.target.value); setPage(1); }} />
        <select aria-label="Lọc môn thể thao" className="rounded-md border border-input bg-background p-2 text-sm" value={sportId} onChange={e => { setSportId(e.target.value); setPage(1); }}><option value="">Tất cả môn thể thao</option>{sports.map(s => <option key={s.id} value={s.id}>{s.name}</option>)}</select>
        <select aria-label="Lọc trạng thái" className="rounded-md border border-input bg-background p-2 text-sm" value={status} onChange={e => { setStatus(e.target.value); setPage(1); }}><option value="">Tất cả trạng thái được phép xem</option><option value="ACTIVE">Hoạt động</option><option value="INACTIVE">Vô hiệu hóa</option></select>
      </div>
      {loading ? <p role="status">Đang tải danh sách đội…</p> : <>
        <div className="grid gap-6 md:grid-cols-3">{result.items.map(item => <Card key={item.id} className="rounded-2xl hover:shadow-md"><CardContent className="p-6 space-y-4 text-center">
          <div className="flex justify-center"><TeamLogo team={item} /></div><div><h2 className="font-bold">{item.name}</h2><p className="text-xs text-muted-foreground">{item.sportName} · {item.status === 'ACTIVE' ? 'Hoạt động' : 'Vô hiệu hóa'}</p></div>
          <p className="text-sm">{item.memberCount} thành viên · {item.currentUserRole === 'OWNER' ? 'Bạn là chủ đội' : item.currentUserRole ? 'Bạn là thành viên' : item.ownerName}</p><Button className="w-full" variant="outline" onClick={() => choose(item.id)}>Xem đội →</Button>
        </CardContent></Card>)}</div>
        {!result.items.length && !error && <Card className="border-dashed rounded-2xl"><CardContent className="p-8 text-center text-sm text-muted-foreground">Chưa có đội phù hợp. Bạn có thể thay đổi bộ lọc{canCreate ? ' hoặc tạo đội mới.' : '.'}</CardContent></Card>}
        {result.totalPages > 0 && <nav className="flex justify-center items-center gap-3" aria-label="Phân trang đội"><Button variant="outline" disabled={page <= 1} onClick={() => setPage(v => v - 1)}>Trước</Button><span className="text-sm">Trang {page}/{result.totalPages} · {result.totalItems} đội</span><Button variant="outline" disabled={page >= result.totalPages} onClick={() => setPage(v => v + 1)}>Sau</Button></nav>}
      </>}
    </>}
    <TeamMembershipConfirm action={confirmation} busy={busy} onCancel={() => setConfirmation(null)} onConfirm={confirmMembership} />
  </section>;
}
