import { useState, useEffect } from 'react';
import { useParams, Link, Navigate } from 'react-router-dom';
import { ArrowLeft, CalendarDays, MapPin, Pencil, Share2, Trophy, Users, RefreshCw, Clock, CheckCircle2, AlertTriangle, X } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import { StatusBadge, tournamentStatusMeta } from '@/components/shared';
import { Bracket } from '@/admin/components/tournaments/bracket';
import { findSport, findUser, findVenue, formatVND, tournaments as mockTournaments, tournamentRounds as mockRounds, matches as mockMatches, tournamentTeams as mockTeams, findTeam, findCourt } from '@/services/mock-data';
import { getTournament, getTournamentBracket, generateTournamentBracket, scheduleMatch, recordMatchResult, getCourts, apiError } from '@/services/venueService';
import { showToast } from '@/services/toast';

export default function TournamentDetailPage() {
    const { id } = useParams();
    const tournamentId = Number(id);

    const [tournament, setTournament] = useState(null);
    const [bracketRounds, setBracketRounds] = useState([]);
    const [courts, setCourts] = useState([]);
    const [loading, setLoading] = useState(true);
    const [generating, setGenerating] = useState(false);

    // Match scheduling & score dialog state
    const [selectedMatch, setSelectedMatch] = useState(null);
    const [schedCourtId, setSchedCourtId] = useState('');
    const [schedDate, setSchedDate] = useState(new Date().toISOString().slice(0, 10));
    const [schedStartTime, setSchedStartTime] = useState('08:00');
    const [schedEndTime, setSchedEndTime] = useState('09:30');
    const [schedError, setSchedError] = useState('');
    const [schedSaving, setSchedSaving] = useState(false);

    const [team1Score, setTeam1Score] = useState(0);
    const [team2Score, setTeam2Score] = useState(0);
    const [scoreSaving, setScoreSaving] = useState(false);
    const [scoreError, setScoreError] = useState('');

    const loadData = async () => {
        try {
            const [tData, bData, cData] = await Promise.all([
                getTournament(tournamentId).catch(() => null),
                getTournamentBracket(tournamentId).catch(() => []),
                getCourts().catch(() => [])
            ]);

            if (tData) {
                setTournament(tData);
            } else {
                const mock = mockTournaments.find(x => x.id === tournamentId);
                setTournament(mock || null);
            }

            if (bData && bData.length > 0) {
                setBracketRounds(bData);
            } else {
                // If API returns no bracket, check mock
                setBracketRounds([]);
            }

            if (cData && cData.length > 0) {
                setCourts(cData);
            }
        } catch {
            const mock = mockTournaments.find(x => x.id === tournamentId);
            setTournament(mock || null);
        } finally {
            setLoading(false);
        }
    };

    useEffect(() => {
        loadData();
    }, [tournamentId]);

    const handleGenerateBracket = async () => {
        setGenerating(true);
        try {
            await generateTournamentBracket(tournamentId);
            showToast('Sinh nhánh đấu Single Elimination 8 đội thành công!', 'success');
            await loadData();
        } catch (err) {
            showToast(apiError(err), 'error');
        } finally {
            setGenerating(false);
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

        setSchedError('');
        setTeam1Score(m.team1Score ?? 0);
        setTeam2Score(m.team2Score ?? 0);
        setScoreError('');
    };

    const handleSaveSchedule = async (e) => {
        e.preventDefault();
        if (!selectedMatch || !schedCourtId) {
            setSchedError('Vui lòng chọn sân thi đấu.');
            return;
        }

        const startAt = `${schedDate}T${schedStartTime}:00`;
        const endAt = `${schedDate}T${schedEndTime}:00`;

        setSchedSaving(true);
        setSchedError('');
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
            setSchedError(apiError(err));
        } finally {
            setSchedSaving(false);
        }
    };

    const handleSaveScore = async (e) => {
        e.preventDefault();
        if (!selectedMatch) return;

        setScoreSaving(true);
        setScoreError('');
        try {
            await recordMatchResult(selectedMatch.id, {
                team1Score: Number(team1Score),
                team2Score: Number(team2Score)
            });
            showToast('Cập nhật tỉ số & đẩy đội thắng sang vòng sau thành công!', 'success');
            setSelectedMatch(null);
            await loadData();
        } catch (err) {
            setScoreError(apiError(err));
        } finally {
            setScoreSaving(false);
        }
    };

    if (loading) {
        return <div className="py-20 text-center text-muted-foreground">Đang tải dữ liệu giải đấu...</div>;
    }

    if (!tournament) {
        return <Navigate to="/admin/tournaments" replace />;
    }

    const t = tournament;
    const meta = tournamentStatusMeta[t.status?.toLowerCase()] || { tone: 'info', label: t.status || 'Đang diễn ra' };
    const hasBracket = bracketRounds.length > 0 || mockRounds.some(r => r.tournamentId === t.id);

    // Extract all matches for table view
    const allMatches = bracketRounds.flatMap(r => r.matches) || [];

    return (<>
      <div className="flex flex-col gap-4">
        <Link to="/admin/tournaments" className="flex w-fit items-center gap-1 text-sm text-muted-foreground hover:text-foreground">
          <ArrowLeft className="size-4"/> Tất cả giải đấu
        </Link>
        <div className="flex flex-col gap-4 lg:flex-row lg:items-start lg:justify-between">
          <div className="flex items-start gap-4">
            <div className="flex size-14 shrink-0 items-center justify-center rounded-xl bg-primary text-primary-foreground shadow-lg shadow-primary/20">
              <Trophy className="size-7"/>
            </div>
            <div className="flex flex-col gap-2">
              <div className="flex flex-wrap items-center gap-2">
                <h2 className="text-2xl font-bold tracking-tight text-balance">{t.name}</h2>
                <StatusBadge tone={meta.tone}>{meta.label}</StatusBadge>
              </div>
              <div className="flex flex-wrap gap-x-4 gap-y-1 text-sm text-muted-foreground">
                <span className="flex items-center gap-1">
                  <CalendarDays className="size-4"/>
                  <span className="font-mono">
                    {String(t.startDate).slice(0, 10).split('-').reverse().join('/')} – {String(t.endDate).slice(0, 10).split('-').reverse().join('/')}
                  </span>
                </span>
                <span className="flex items-center gap-1">
                  <MapPin className="size-4"/> {t.venueName || findVenue(t.venueId)?.name || 'SportHub Arena'}
                </span>
                <span className="flex items-center gap-1">
                  <Users className="size-4"/> {t.registeredTeamsCount ?? t.registeredTeams ?? 8}/{t.maxTeams || 8} đội · {t.sportName || findSport(t.sportId)?.name || 'Bóng đá'} · {t.bracketType || 'Single Elimination'}
                </span>
              </div>
            </div>
          </div>
          <div className="flex flex-wrap gap-2">
            <Button variant="outline" className="bg-card" onClick={loadData}>
              <RefreshCw className="size-4 mr-1"/> Làm mới
            </Button>
            <Button 
                onClick={handleGenerateBracket} 
                disabled={generating}
                className="bg-emerald-600 hover:bg-emerald-700 text-white font-semibold"
            >
              <Trophy className="size-4 mr-1"/>
              {generating ? 'Đang khởi tạo...' : hasBracket ? 'Tạo lại nhánh đấu (8 đội)' : 'Sinh nhánh đấu tự động'}
            </Button>
          </div>
        </div>
      </div>

      <section className="grid gap-4 sm:grid-cols-3">
        <Card>
          <CardContent className="flex flex-col gap-1 p-5">
            <span className="text-sm text-muted-foreground">Lệ phí giải đấu</span>
            <span className="font-mono text-2xl font-semibold text-primary">{formatVND(t.entryFee || 500000)}</span>
            <span className="text-xs text-muted-foreground">Áp dụng cho mỗi đội tham gia</span>
          </CardContent>
        </Card>
        <Card>
          <CardContent className="flex flex-col gap-1 p-5">
            <span className="text-sm text-muted-foreground">Thời lượng trận đấu</span>
            <span className="font-mono text-2xl font-semibold">{t.matchDurationMinutes || 90} phút</span>
            <span className="text-xs text-muted-foreground">Quy chuẩn xếp lịch thi đấu trên sân</span>
          </CardContent>
        </Card>
        <Card>
          <CardContent className="flex flex-col gap-1 p-5">
            <span className="text-sm text-muted-foreground">Tổng số trận đấu</span>
            <span className="font-mono text-2xl font-semibold text-emerald-600 dark:text-emerald-400">
              {allMatches.length > 0 ? allMatches.length : 7} trận
            </span>
            <span className="text-xs text-muted-foreground">3 vòng: Tứ kết (4) → Bán kết (2) → Chung kết (1)</span>
          </CardContent>
        </Card>
      </section>

      <Tabs defaultValue="bracket" className="gap-4">
        <TabsList>
          <TabsTrigger value="bracket">Sơ đồ nhánh đấu (UC10)</TabsTrigger>
          <TabsTrigger value="matches">Bảng lịch thi đấu & Xếp sân</TabsTrigger>
        </TabsList>

        <TabsContent value="bracket">
          <Card>
            <CardHeader className="flex flex-row items-center justify-between">
              <div>
                <CardTitle>Sơ đồ nhánh đấu loại trực tiếp (Single Elimination 8 đội)</CardTitle>
                <CardDescription>Bấm trực tiếp vào từng trận đấu để <b>Xếp lịch sân</b> (kiểm tra conflict) hoặc <b>Cập nhật tỉ số</b> (tự động đẩy đội thắng)</CardDescription>
              </div>
              <span className="text-xs bg-muted px-2.5 py-1 rounded-md text-muted-foreground font-mono">
                {bracketRounds.length > 0 ? 'Dữ liệu API thật' : 'Dữ liệu Mock'}
              </span>
            </CardHeader>
            <CardContent>
              {hasBracket ? (
                <Bracket 
                    tournamentId={t.id} 
                    bracketRounds={bracketRounds} 
                    onSelectMatch={openMatchDialog} 
                />
              ) : (
                <div className="py-16 text-center flex flex-col items-center gap-3">
                  <Trophy className="size-12 text-muted-foreground/40"/>
                  <p className="text-muted-foreground text-sm font-medium">Chưa có nhánh đấu cho giải này.</p>
                  <Button onClick={handleGenerateBracket} disabled={generating}>
                    Sinh nhánh đấu Single Elimination 8 đội ngay
                  </Button>
                </div>
              )}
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
                        Chưa có trận đấu. Vui lòng bấm "Sinh nhánh đấu tự động" ở trên.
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
                            <span className="text-xs font-bold text-emerald-600 dark:text-emerald-400 flex items-center gap-1">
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

      {/* MODAL DIALOG: XẾP LỊCH SÂN & CẬP NHẬT TỈ SỐ */}
      {selectedMatch && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/60 p-4 backdrop-blur-sm">
          <div className="bg-card border border-border shadow-2xl rounded-2xl w-full max-w-2xl max-h-[90vh] overflow-y-auto flex flex-col animate-in fade-in zoom-in-95 duration-200">
            {/* Modal Header */}
            <div className="bg-muted px-6 py-4 flex items-center justify-between border-b border-border">
              <div className="flex flex-col">
                <span className="text-xs font-semibold text-primary uppercase tracking-wider">
                  {selectedMatch.roundName || 'Trận đấu'} · Trận #{selectedMatch.matchNumber}
                </span>
                <h3 className="text-lg font-bold text-foreground">
                  {selectedMatch.team1Name || 'Đội 1'} vs {selectedMatch.team2Name || 'Đội 2'}
                </h3>
              </div>
              <button 
                onClick={() => setSelectedMatch(null)}
                className="size-8 rounded-full hover:bg-background flex items-center justify-center text-muted-foreground hover:text-foreground transition-colors"
              >
                <X className="size-5"/>
              </button>
            </div>

            <div className="p-6 flex flex-col gap-6">
              {/* PHẦN 1: XẾP LỊCH SÂN THI ĐẤU */}
              <div className="flex flex-col gap-3 p-4 bg-muted/40 rounded-xl border border-border">
                <div className="flex items-center gap-2 text-sm font-bold text-foreground">
                  <MapPin className="size-4 text-primary"/>
                  <span>1. Xếp lịch sân thi đấu (Kiểm tra Conflict)</span>
                </div>

                {schedError && (
                  <div className="bg-destructive/10 text-destructive text-xs p-3 rounded-lg flex items-start gap-2 border border-destructive/20">
                    <AlertTriangle className="size-4 shrink-0 mt-0.5"/>
                    <span>{schedError}</span>
                  </div>
                )}

                <div className="grid grid-cols-2 gap-3 text-xs">
                  <div className="col-span-2 flex flex-col gap-1">
                    <label className="font-semibold text-muted-foreground">Chọn Sân thi đấu:</label>
                    <select
                      value={schedCourtId}
                      onChange={(e) => setSchedCourtId(e.target.value)}
                      className="h-9 px-3 rounded-lg border border-border bg-background text-foreground text-xs"
                    >
                      <option value="">-- Chọn sân --</option>
                      {courts.map(c => (
                        <option key={c.id} value={c.id}>
                          {c.name} ({c.courtType || 'Sân tiêu chuẩn'})
                        </option>
                      ))}
                    </select>
                  </div>

                  <div className="flex flex-col gap-1">
                    <label className="font-semibold text-muted-foreground">Ngày thi đấu:</label>
                    <input
                      type="date"
                      value={schedDate}
                      onChange={(e) => setSchedDate(e.target.value)}
                      className="h-9 px-3 rounded-lg border border-border bg-background text-foreground text-xs"
                    />
                  </div>

                  <div className="flex items-center gap-2">
                    <div className="flex-1 flex flex-col gap-1">
                      <label className="font-semibold text-muted-foreground">Bắt đầu:</label>
                      <input
                        type="time"
                        value={schedStartTime}
                        onChange={(e) => setSchedStartTime(e.target.value)}
                        className="h-9 px-2 rounded-lg border border-border bg-background text-foreground text-xs font-mono"
                      />
                    </div>
                    <div className="flex-1 flex flex-col gap-1">
                      <label className="font-semibold text-muted-foreground">Kết thúc:</label>
                      <input
                        type="time"
                        value={schedEndTime}
                        onChange={(e) => setSchedEndTime(e.target.value)}
                        className="h-9 px-2 rounded-lg border border-border bg-background text-foreground text-xs font-mono"
                      />
                    </div>
                  </div>
                </div>

                <Button 
                  size="sm" 
                  onClick={handleSaveSchedule} 
                  disabled={schedSaving}
                  className="mt-1 w-full"
                >
                  {schedSaving ? 'Đang kiểm tra & Lưu...' : 'Xác nhận xếp lịch sân'}
                </Button>
              </div>

              {/* PHẦN 2: CẬP NHẬT TỈ SỐ & ĐẨY ĐỘI THẮNG */}
              <div className="flex flex-col gap-3 p-4 bg-muted/40 rounded-xl border border-border">
                <div className="flex items-center gap-2 text-sm font-bold text-foreground">
                  <Trophy className="size-4 text-amber-500"/>
                  <span>2. Cập nhật tỉ số & Đẩy nhánh đấu</span>
                </div>

                {scoreError && (
                  <div className="bg-destructive/10 text-destructive text-xs p-3 rounded-lg flex items-start gap-2 border border-destructive/20">
                    <AlertTriangle className="size-4 shrink-0 mt-0.5"/>
                    <span>{scoreError}</span>
                  </div>
                )}

                <div className="grid grid-cols-2 gap-4 items-center py-2">
                  <div className="flex flex-col items-center gap-1 text-center">
                    <span className="text-xs font-semibold truncate max-w-[150px]">{selectedMatch.team1Name || 'Đội 1'}</span>
                    <input
                      type="number"
                      min="0"
                      value={team1Score}
                      onChange={(e) => setTeam1Score(e.target.value)}
                      className="size-14 text-center text-2xl font-bold font-mono rounded-xl border-2 border-border bg-background text-foreground"
                    />
                  </div>
                  <div className="flex flex-col items-center gap-1 text-center">
                    <span className="text-xs font-semibold truncate max-w-[150px]">{selectedMatch.team2Name || 'Đội 2'}</span>
                    <input
                      type="number"
                      min="0"
                      value={team2Score}
                      onChange={(e) => setTeam2Score(e.target.value)}
                      className="size-14 text-center text-2xl font-bold font-mono rounded-xl border-2 border-border bg-background text-foreground"
                    />
                  </div>
                </div>

                <Button 
                  size="sm" 
                  variant="secondary"
                  onClick={handleSaveScore} 
                  disabled={scoreSaving}
                  className="w-full bg-amber-500 hover:bg-amber-600 text-white font-semibold"
                >
                  {scoreSaving ? 'Đang cập nhật...' : 'Lưu kết quả & Đẩy đội thắng sang vòng sau'}
                </Button>
              </div>
            </div>
          </div>
        </div>
      )}
    </>);
}
