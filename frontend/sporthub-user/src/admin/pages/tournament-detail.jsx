import { useState, useEffect, useRef } from 'react';
import { useParams, Link, Navigate, useNavigate } from 'react-router-dom';
import { ArrowLeft, CalendarDays, MapPin, Pencil, Share2, Trophy, Trash2, Users, RefreshCw, Clock, CheckCircle2, AlertTriangle, X } from 'lucide-react';
import { AdminTournamentMatches, GroupStandings } from '@/admin/components/admin-tournament-matches';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import { StatusBadge, tournamentStatusMeta } from '@/components/shared';
import { TournamentForm } from '@/admin/components/tournaments/tournament-form';
import { Bracket } from '@/admin/components/tournaments/bracket';
import { getTournament, getTournamentBracket, getTournamentStandings, generateTournamentBracket, scheduleMatch, getCourts, apiError } from '@/services/venueService';
import { formatTournamentFee, tournamentStates } from '@/services/tournament-workflow';
import { confirmDeleteAlert, showErrorAlert, showToast } from '@/services/toast';
import { tournamentService } from '@/services/tournamentService';
import authService from '@/services/authService';
import { Dialog, DialogContent, DialogTitle, DialogDescription } from '@/components/ui/dialog';
import { TournamentMatchWorkflow, TournamentRegistrationWorkflow } from '@/admin/components/tournament-workflow';
import { hasPermission } from '@/services/authz';

export default function TournamentDetailPage({ matchesTournamentId }) {
    const { id } = useParams();
    const matchesOnly = matchesTournamentId != null;
    const navigate = useNavigate();
    const tournamentId = matchesTournamentId ?? Number(id);

    const [tournament, setTournament] = useState(null);
    const [editing, setEditing] = useState(false);
    const [standings, setStandings] = useState([]);
    const [bracketRounds, setBracketRounds] = useState([]);
    const [courts, setCourts] = useState([]);
    const [loading, setLoading] = useState(true);
    const [generating, setGenerating] = useState(false);
    const [deleting, setDeleting] = useState(false);
    const [currentPermissions, setCurrentPermissions] = useState(null);
    const deleteLock = useRef(false);

    // Match scheduling & score dialog state
    const [selectedMatch, setSelectedMatch] = useState(null);
    const [schedCourtId, setSchedCourtId] = useState('');
    const [schedDate, setSchedDate] = useState(new Date().toISOString().slice(0, 10));
    const [schedStartTime, setSchedStartTime] = useState('08:00');
    const [schedEndTime, setSchedEndTime] = useState('09:30');
    const [schedSaving, setSchedSaving] = useState(false);

    const [loadError,setLoadError] = useState(null);
    const [matchBusy,setMatchBusy] = useState(false);
    const generation=useRef(0), scheduleLock=useRef(false), generateLock=useRef(false), currentScope=useRef(tournamentId);
    currentScope.current=tournamentId;
    const canManageMatches=hasPermission(['MANAGE_MATCHES']);
    const canManageTournaments=hasPermission(['MANAGE_TOURNAMENTS']);

    const loadData = async () => {
        if(currentScope.current!==tournamentId)return;
        const request=++generation.current;setLoadError(null);
        try {
            const [tData,bData,cData,account]=await Promise.all([
                getTournament(tournamentId), getTournamentBracket(tournamentId), getCourts().catch(()=>[]),
                matchesOnly ? null : authService.getMe().catch(() => null),
            ]);
            const table = !matchesOnly && (bData.some(round => round.groupName) || tData.bracketType === 'ROUND_ROBIN') ? await getTournamentStandings(tournamentId) : [];
            if(request!==generation.current||currentScope.current!==tournamentId)return;
            setCurrentPermissions(Array.isArray(account?.permissions) ? account.permissions : null);
            setStandings(table);setTournament(tData);setBracketRounds(bData);setCourts(cData);
            setSelectedMatch(current=>current?bData.flatMap(r=>r.matches).find(m=>m.id===current.id)||null:null);
        }catch(error){if(request===generation.current&&currentScope.current===tournamentId){setLoadError(error);setTournament(null);setBracketRounds([]);setSelectedMatch(null);}throw error;}
        finally{if(request===generation.current&&currentScope.current===tournamentId)setLoading(false);}
    };
    useEffect(()=>{setLoading(true);setTournament(null);setSelectedMatch(null);loadData().catch(()=>{});return()=>{generation.current++;};},[tournamentId]);

    const handleGenerateBracket = async () => {
        if(generateLock.current||!canManageTournaments)return;generateLock.current=true;setGenerating(true);
        try {
            await generateTournamentBracket(tournamentId);
            showToast('Đã sinh lịch thi đấu!', 'success');
            await loadData();
        } catch (err) {
            showToast(apiError(err), 'error');
        } finally {
            generateLock.current=false;setGenerating(false);
        }
    };

    const openMatchDialog = (m) => {
        setSelectedMatch(m);
        setSchedCourtId(m.courtId ? String(m.courtId) : (courts[0]?.id ? String(courts[0].id) : ''));
        if (m.scheduledStartAt) {
            const start = new Date(m.scheduledStartAt);
            setSchedDate(start.toISOString().slice(0, 10));
            setSchedStartTime(start.toTimeString().slice(0, 5));
        } else {
            setSchedDate(new Date().toISOString().slice(0, 10));
            setSchedStartTime('08:00');
        }

        if (m.scheduledEndAt) {
            const end = new Date(m.scheduledEndAt);
            setSchedEndTime(end.toTimeString().slice(0, 5));
        } else {
            setSchedEndTime('09:30');
        }

    };

    const handleSaveSchedule = async (e) => {
        e.preventDefault();
        if(scheduleLock.current||matchBusy||!canManageMatches||selectedMatch?.status!=='SCHEDULED')return;
        if (!selectedMatch || !schedCourtId) {
            await showErrorAlert('Chưa chọn sân thi đấu', 'Vui lòng chọn sân thi đấu.');
            return;
        }

        const startAt = `${schedDate}T${schedStartTime}:00`;
        const endAt = `${schedDate}T${schedEndTime}:00`;

        scheduleLock.current=true;setSchedSaving(true);
        try {
            await scheduleMatch(selectedMatch.id, {
                courtId: Number(schedCourtId),
                scheduledStartAt: startAt,
                scheduledEndAt: endAt
            });
            showToast('Xếp lịch sân cho trận đấu thành công!', 'success');
            setSelectedMatch(null);
            await loadData();
        } catch (err) {
            await loadData().catch(()=>{});
            await showErrorAlert('Không thể xếp lịch sân', apiError(err));
        } finally {
            scheduleLock.current=false;setSchedSaving(false);
        }
    };

    if (loading) {
        return <div className="py-20 text-center text-muted-foreground">Đang tải dữ liệu giải đấu...</div>;
    }

    if(loadError)return <div role="alert" className="space-y-3 p-6">{matchesOnly && <Link to="/admin/matches">Quay lại danh sách giải</Link>}<p>{apiError(loadError)}</p><Button onClick={()=>loadData().catch(()=>{})}>Đọc lại giải đấu</Button></div>;
    if (!tournament) {
        return <Navigate to={matchesOnly ? "/admin/matches" : "/admin/tournaments"} replace />;
    }

    const t = tournament;
    const meta = tournamentStatusMeta[t.status?.toLowerCase()] || { tone: 'info', label: tournamentStates[t.status] || t.status };
    const hasBracket = bracketRounds.length > 0;
    const hasDeletePermission = currentPermissions?.includes('DELETE_TOURNAMENTS');
    const showDelete = canManageTournaments || currentPermissions?.includes('MANAGE_TOURNAMENTS') || hasDeletePermission;
    let deleteUnavailable = '';
    if (!currentPermissions) deleteUnavailable = 'Chưa kiểm tra được quyền xóa. Bấm Làm mới để thử lại.';
    else if (!hasDeletePermission) deleteUnavailable = 'Tài khoản chưa có quyền xóa giải đấu.';
    else if (!['DRAFT', 'UPCOMING', 'REGISTRATION_OPEN', 'REGISTRATION_CLOSED', 'CANCELLED'].includes(t.status))
        deleteUnavailable = 'Giải đã bắt đầu thi đấu nên không thể xóa.';
    else if (t.registeredTeamsCount > 0) deleteUnavailable = 'Giải đã có hồ sơ đăng ký nên không thể xóa.';
    else if (hasBracket || t.matchesCount > 0) deleteUnavailable = 'Giải đã có lịch thi đấu nên không thể xóa.';

    async function handleDelete() {
        if (deleteUnavailable || deleteLock.current) return;
        deleteLock.current = true;
        setDeleting(true);
        try {
            if (!await confirmDeleteAlert('giải đấu')) return;
            await tournamentService.remove(tournamentId);
            showToast('Đã xóa giải đấu.', 'success');
            if (currentScope.current === tournamentId) navigate('/admin/tournaments', { replace: true });
        } catch (error) {
            showToast(apiError(error), 'error');
        } finally {
            deleteLock.current = false;
            setDeleting(false);
        }
    }

    // Extract all matches for table view
    const allMatches = bracketRounds.flatMap(r => r.matches) || [];

    const matchDialog = (
      <Dialog open={!!selectedMatch} onOpenChange={open=>{if(!open&&!schedSaving&&!matchBusy)setSelectedMatch(null);}}>
        <DialogContent className="sm:max-w-3xl" showCloseButton={!schedSaving&&!matchBusy}>
          <DialogTitle>Quản lý trận #{selectedMatch?.id}</DialogTitle>
          <DialogDescription>{selectedMatch?.team1Name||'Đội 1'} và {selectedMatch?.team2Name||'Đội 2'}. Trạng thái và điều kiện thi đấu được đọc lại từ máy chủ.</DialogDescription>
          {selectedMatch&&<>
            <fieldset disabled={schedSaving||matchBusy||!canManageMatches||selectedMatch.status!=='SCHEDULED'} className="space-y-3 rounded-lg border p-3">
              <legend className="font-semibold">Xếp lịch cho trận chưa bắt đầu</legend>
              <label className="block space-y-1"><span>Sân thi đấu</span><select className="h-10 w-full rounded-lg border bg-background px-3" value={schedCourtId} onChange={e=>setSchedCourtId(e.target.value)}><option value="">Chọn sân</option>{courts.map(c=><option key={c.id} value={c.id}>{c.name}</option>)}</select></label>
              <div className="grid grid-cols-1 gap-3 sm:grid-cols-3"><label><span>Ngày thi đấu</span><input className="h-10 w-full rounded-lg border bg-background px-2" type="date" value={schedDate} onChange={e=>setSchedDate(e.target.value)}/></label><label><span>Bắt đầu</span><input className="h-10 w-full rounded-lg border bg-background px-2" type="time" value={schedStartTime} onChange={e=>setSchedStartTime(e.target.value)}/></label><label><span>Kết thúc</span><input className="h-10 w-full rounded-lg border bg-background px-2" type="time" value={schedEndTime} onChange={e=>setSchedEndTime(e.target.value)}/></label></div>
              <Button disabled={schedSaving||matchBusy||!schedCourtId||!canManageMatches||selectedMatch.status!=='SCHEDULED'} onClick={handleSaveSchedule}>Xác nhận xếp lịch sân</Button>
            </fieldset>
            <TournamentMatchWorkflow key={selectedMatch.id} matchId={selectedMatch.id} canManage={canManageMatches} externalBusy={schedSaving} onBusy={setMatchBusy} onChanged={loadData}/>
          </>}
        </DialogContent>
      </Dialog>
    );
    if (matchesOnly) return <>
      <AdminTournamentMatches tournament={t} matches={allMatches.filter(match => Number(match.tournamentId) === tournamentId)} onOperate={openMatchDialog} />
      {matchDialog}
    </>;

    return (<>
      <div className="flex flex-col gap-4">
        <Link to="/admin/tournaments" className="flex w-fit items-center gap-1 text-sm text-muted-foreground hover:text-foreground">
          <ArrowLeft className="size-4"/> Tất cả giải đấu
        </Link>
        <Link to={"/admin/matches?tournamentId=" + t.id} className="w-fit text-sm font-medium text-primary hover:underline">Xem các trận của giải</Link>
        <div className="flex flex-col gap-4 lg:flex-row lg:items-start lg:justify-between">
          <div className="subpage-heading-accent flex items-start gap-4">
            <div className="flex size-14 shrink-0 items-center justify-center rounded-xl bg-primary text-primary-foreground shadow-lg shadow-primary/20">
              <Trophy className="size-7"/>
            </div>
            <div className="flex flex-col gap-2">
              <div className="flex flex-wrap items-center gap-2">
                <h2 className="text-2xl font-bold tracking-tight text-balance">{t.name}</h2>
                <StatusBadge tone={meta.tone}>{meta.label}</StatusBadge>
              </div>
              {t.description && <p className="text-sm text-muted-foreground">{t.description}</p>}
              <div className="flex flex-wrap gap-x-4 gap-y-1 text-sm text-muted-foreground">
                <span className="flex items-center gap-1">
                  <CalendarDays className="size-4"/>
                  <span className="font-mono">
                    {String(t.startDate).slice(0, 10).split('-').reverse().join('/')} – {String(t.endDate).slice(0, 10).split('-').reverse().join('/')}
                  </span>
                </span>
                <span className="flex items-center gap-1">
                  <MapPin className="size-4"/> {t.venueName || 'Chưa chọn địa điểm'}
                </span>
                <span className="flex items-center gap-1">
                  <Users className="size-4"/> {t.registeredTeamsCount}/{t.maxTeams} đội · {t.sportName || `Môn #${t.sportId}`} · {t.bracketType}
                </span>
              </div>
            </div>
          </div>
          <div className="flex flex-wrap gap-2">
            {showDelete && <Button variant="destructive" disabled={deleting || Boolean(deleteUnavailable)}
              aria-describedby={deleteUnavailable ? 'tournament-delete-reason' : undefined} onClick={handleDelete}>
              <Trash2 className="size-4" /> {deleting ? 'Đang xử lý…' : 'Xóa giải đấu'}
            </Button>}
            <Button variant="outline" className="bg-card" onClick={()=>loadData().catch(()=>{})}>
              <RefreshCw className="size-4 mr-1"/> Làm mới
            </Button>
            <Button 
                onClick={handleGenerateBracket} 
                disabled={generating||hasBracket||!canManageTournaments||t.status!=='REGISTRATION_CLOSED'}
                className="bg-primary hover:bg-primary/90 text-primary-foreground font-semibold"
            >
              <Trophy className="size-4 mr-1"/>
              {generating ? 'Đang khởi tạo...' : hasBracket ? 'Lịch đã được tạo' : 'Sinh lịch thi đấu'}
            </Button>
            {showDelete && deleteUnavailable && <p id="tournament-delete-reason" className="basis-full text-xs text-muted-foreground">{deleteUnavailable}</p>}
          </div>
        </div>
      </div>

      <section className="grid gap-4 sm:grid-cols-3">
        <Card>
          <CardContent className="flex flex-col gap-1 p-5">
            <span className="text-sm text-muted-foreground">Lệ phí giải đấu</span>
            <span className="font-mono text-2xl font-semibold text-primary">{formatTournamentFee(t.entryFee)}</span>
            <span className="text-xs text-muted-foreground">Áp dụng cho mỗi đội tham gia</span>
          </CardContent>
        </Card>
        <Card>
          <CardContent className="flex flex-col gap-1 p-5">
            <span className="text-sm text-muted-foreground">Thời lượng trận đấu</span>
            <span className="font-mono text-2xl font-semibold">{t.matchDurationMinutes} phút</span>
            <span className="text-xs text-muted-foreground">Quy chuẩn xếp lịch thi đấu trên sân</span>
          </CardContent>
        </Card>
        <Card>
          <CardContent className="flex flex-col gap-1 p-5">
            <span className="text-sm text-muted-foreground">Tổng số trận đấu</span>
            <span className="font-mono text-2xl font-semibold text-primary">
              {t.matchesCount} trận
            </span>
          </CardContent>
        </Card>
      </section>

      <TournamentRegistrationWorkflow key={t.id} tournament={t} canManage={canManageTournaments} onChanged={loadData}/>
      {canManageTournaments && t.status === 'DRAFT' && <Button onClick={() => setEditing(value => !value)}>Sửa cấu hình giải</Button>}
      {editing && t.status === 'DRAFT' && <TournamentForm key={t.id} tournament={t} onCancel={() => setEditing(false)} onSaved={() => { setEditing(false); loadData().catch(() => {}); }} />}
      <Tabs defaultValue="bracket" className="gap-4">
        <TabsList>
          <TabsTrigger value="bracket">{standings.length > 0 ? 'Bảng xếp hạng' : 'Sơ đồ nhánh đấu (UC10)'}</TabsTrigger>
          <TabsTrigger value="matches">Bảng lịch thi đấu & Xếp sân</TabsTrigger>
        </TabsList>

        <TabsContent value="bracket">
          <Card>
            <CardHeader className="flex flex-row items-center justify-between">
              <div>
                <CardTitle>{standings.length > 0 ? 'Bảng xếp hạng vòng tròn' : 'Sơ đồ nhánh đấu loại trực tiếp'}</CardTitle>
                <CardDescription>{standings.length > 0 ? 'Thắng 3 điểm, hòa 1 điểm, thua 0 điểm. Mở tab Trận đấu để xếp lịch và nhập tỉ số.' : 'Chọn trận để xếp lịch sân hoặc cập nhật tỉ số.'}</CardDescription>
              </div>
            </CardHeader>
            <CardContent>
              {standings.length > 0 && <GroupStandings rows={standings} />}
              {bracketRounds.some(round => !round.groupName) && !(t.bracketType === 'ROUND_ROBIN') ? (
                <Bracket 
                    bracketRounds={bracketRounds.filter(round => !round.groupName)}
                    onSelectMatch={openMatchDialog} 
                />
              ) : !hasBracket ? (
                <div className="py-16 text-center flex flex-col items-center gap-3">
                  <Trophy className="size-12 text-muted-foreground/40"/>
                  <p className="text-muted-foreground text-sm font-medium">Chưa có lịch thi đấu.</p>
                  <Button onClick={handleGenerateBracket} disabled={generating||hasBracket||!canManageTournaments||t.status!=='REGISTRATION_CLOSED'}>
                    Sinh lịch thi đấu
                  </Button>
                </div>
              ) : null}
            </CardContent>
          </Card>
        </TabsContent>

        <TabsContent value="matches">
          <Card>
            <CardHeader>
              <CardTitle>Danh sách trận đấu & Trạng thái phân bổ sân</CardTitle>
              <CardDescription>Bảo vệ lịch sân qua CourtWriteLock · Tránh xung đột với lịch đặt sân của khách hàng</CardDescription>
            </CardHeader>
            <CardContent className="p-0">
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead className="pl-4">Vòng đấu</TableHead>
                    <TableHead>Trận #</TableHead>
                    <TableHead>Sân thi đấu</TableHead>
                    <TableHead>Khung giờ thi đấu</TableHead>
                    <TableHead className="text-right">Đội 1</TableHead>
                    <TableHead className="text-center">Tỉ số</TableHead>
                    <TableHead>Đội 2</TableHead>
                    <TableHead>Đội thắng</TableHead>
                    <TableHead className="pr-4 text-right">Thao tác</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {allMatches.length === 0 ? (
                    <TableRow>
                      <TableCell colSpan={9} className="py-10 text-center text-muted-foreground">
                        Chưa có trận đấu. Vui lòng bấm "Sinh lịch thi đấu" ở trên.
                      </TableCell>
                    </TableRow>
                  ) : (
                    allMatches.map((m) => (
                      <TableRow key={m.id} className="hover:bg-muted/50">
                        <TableCell className="pl-4 font-semibold text-primary">{m.roundName || `Vòng ${m.roundId}`}</TableCell>
                        <TableCell className="font-mono">#{m.matchNumber}</TableCell>
                        <TableCell>
                          {m.courtName ? (
                            <span className="font-medium text-foreground flex items-center gap-1">
                              <MapPin className="size-3 text-primary"/> {m.courtName}
                            </span>
                          ) : (
                            <span className="italic text-muted-foreground text-xs">Chưa xếp sân</span>
                          )}
                        </TableCell>
                        <TableCell className="font-mono text-xs">
                          {m.scheduledStartAt ? (
                            <span>{new Date(m.scheduledStartAt).toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit' })} – {new Date(m.scheduledEndAt).toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit' })} ({new Date(m.scheduledStartAt).toLocaleDateString('vi-VN')})</span>
                          ) : (
                            <span className="italic text-muted-foreground">Chưa có giờ</span>
                          )}
                        </TableCell>
                        <TableCell className="text-right font-medium">{m.team1Name || <span className="italic text-muted-foreground text-xs">Chờ xác định</span>}</TableCell>
                        <TableCell className="text-center font-mono font-bold text-base">
                          {m.status === 'COMPLETED' ? `${m.team1Score} : ${m.team2Score}` : '– : –'}
                        </TableCell>
                        <TableCell className="font-medium">{m.team2Name || <span className="italic text-muted-foreground text-xs">Chờ xác định</span>}</TableCell>
                        <TableCell>
                          {m.winnerTeamName ? (
                            <span className="text-xs font-bold text-primary flex items-center gap-1">
                              <CheckCircle2 className="size-3"/> {m.winnerTeamName}
                            </span>
                          ) : (
                            <span className="text-xs text-muted-foreground">--</span>
                          )}
                        </TableCell>
                        <TableCell className="pr-4 text-right">
                          <Button size="sm" variant="outline" onClick={() => openMatchDialog(m)}>
                            Xếp sân / Tỉ số
                          </Button>
                        </TableCell>
                      </TableRow>
                    ))
                  )}
                </TableBody>
              </Table>
            </CardContent>
          </Card>
        </TabsContent>
      </Tabs>

      {matchDialog}
    </>);
}
