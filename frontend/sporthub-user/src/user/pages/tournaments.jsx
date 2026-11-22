import { useState, useEffect } from 'react';
import { useParams, Link } from 'react-router-dom';
import { Trophy, Calendar, MapPin, Users, Clock, Zap, CheckCircle2, ChevronRight, ArrowLeft } from 'lucide-react';
import { Card, CardContent } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { Bracket } from '@/admin/components/tournaments/bracket';
import { tournaments as mockTournaments, sports as mockSports } from '@/services/mock-data';
import { getTournaments, getTournamentBracket, getSports, formatVND, registerTournamentTeam } from '@/services/venueService';
import teamService from '@/services/teamService';
import { cn } from '@/services/utils';

export default function UserTournamentsPage() {
  const { id } = useParams();
  const [view, setView] = useState(id ? 'detail' : 'list'); // 'list' | 'detail' | 'register' | 'bracket'

  const [tournamentsList, setTournamentsList] = useState(mockTournaments);
  const [sportsList, setSportsList] = useState(mockSports);
  const [selectedSport, setSelectedSport] = useState('all');
  const [selectedStatus, setSelectedStatus] = useState('all');
  const [search, setSearch] = useState('');

  const [currentTournament, setCurrentTournament] = useState(null);
  const [bracketRounds, setBracketRounds] = useState([]);
  const [selectedTeamId, setSelectedTeamId] = useState('1');
  const [availableTeams, setAvailableTeams] = useState([]);
  const [selectedUserIds, setSelectedUserIds] = useState([]);
  const [agreed, setAgreed] = useState(true);
  const [registrationLoading, setRegistrationLoading] = useState(false);
  const [registrationBusy, setRegistrationBusy] = useState(false);
  const [registrationError, setRegistrationError] = useState('');

  // Load danh sách giải đấu từ API thật
  useEffect(() => {
    let active = true;
    Promise.allSettled([getTournaments(), getSports()]).then(([tRes, sRes]) => {
      if (!active) return;
      if (tRes.status === 'fulfilled' && Array.isArray(tRes.value) && tRes.value.length > 0) {
        const mapped = tRes.value.map(t => ({
          ...t,
          id: t.id,
          name: t.name,
          banner: t.bannerUrl || t.banner || '/images/venue-badminton.png',
          sportName: t.sportName || 'Thể thao',
          sportId: t.sportId,
          status: (t.status || 'registration').toLowerCase(),
          statusLabel: t.status === 'REGISTRATION_OPEN' ? 'Đang nhận đăng ký' : (t.status === 'COMPLETED' ? 'Đã kết thúc' : 'Đang diễn ra'),
          dateRangeText: t.startDate ? `${new Date(t.startDate).toLocaleDateString('vi-VN')} - ${new Date(t.endDate).toLocaleDateString('vi-VN')}` : '20/09/2026 - 30/09/2026',
          venueName: t.venueName || 'SportHub Arena',
          registeredTeams: t.registeredTeamsCount || t.registeredTeams || 8,
          maxTeams: t.maxTeams || 8,
          entryFeeText: formatVND(t.entryFee || 500000),
          format: t.bracketType || 'Loại trực tiếp (Single Elimination 8 đội)',
          description: t.description || 'Giải đấu phong trào thể thao chuyên nghiệp dành cho các câu lạc bộ và người chơi đam mê.',
          locationText: t.venueAddress || t.venueName || 'SportHub Arena'
        }));
        setTournamentsList(mapped);
      }
      if (sRes.status === 'fulfilled' && Array.isArray(sRes.value) && sRes.value.length > 0) {
        setSportsList(sRes.value);
      }
    });
    return () => { active = false; };
  }, []);

  // Khi chọn giải đấu, nạp thông tin chi tiết & nhánh đấu
  const targetId = Number(id || (tournamentsList[0]?.id ?? 1));
  const tournament = currentTournament || tournamentsList[0] || mockTournaments[0];
  useEffect(() => {
    let active = true;
    const found = tournamentsList.find(t => t.id === targetId) || tournamentsList[0] || mockTournaments[0];
    setCurrentTournament(found);

    getTournamentBracket(targetId)
      .then(b => {
        if (!active) return;
        if (Array.isArray(b) && b.length > 0) {
          setBracketRounds(b);
        } else {
          setBracketRounds([]);
        }
      })
      .catch(() => {
        if (active) setBracketRounds([]);
      });

    return () => { active = false; };
  }, [targetId, tournamentsList]);

  useEffect(() => {
    if (view !== 'register' || !tournament) return;
    let active = true;
    setRegistrationLoading(true);
    setRegistrationError('');
    teamService.mine({ page: 1, size: 100, status: 'ACTIVE' })
      .then(async response => {
        if (!active) return;
        const items = (response.data.items || []).filter(team => !tournament.sportId || team.sportId === Number(tournament.sportId));
        const details = await Promise.all(items.map(team => teamService.details(team.id).then(result => result.data).catch(() => null)));
        if (!active) return;
        const realTeams = details.filter(Boolean);
        setAvailableTeams(realTeams);
        const first = realTeams[0];
        if (first) {
          setSelectedTeamId(String(first.id));
          setSelectedUserIds((first.members || []).filter(member => member.status === 'ACTIVE').map(member => member.userId));
        } else {
          setSelectedTeamId('');
          setSelectedUserIds([]);
        }
      })
      .catch(error => {
        if (active) setRegistrationError(error.response?.data?.message || 'Không tải được danh sách đội.');
      })
      .finally(() => {
        if (active) setRegistrationLoading(false);
      });
    return () => { active = false; };
  }, [view, tournament?.id, tournament?.sportId]);

  const filteredTournaments = tournamentsList.filter((t) => {
    if (search && !t.name.toLowerCase().includes(search.toLowerCase())) return false;
    if (selectedSport !== 'all' && String(t.sportId) !== selectedSport) return false;
    if (selectedStatus !== 'all' && t.status !== selectedStatus) return false;
    return true;
  });

  const handleConfirmRegister = async (e) => {
    e.preventDefault();
    if (!agreed) {
      setRegistrationError('Bạn cần đồng ý thể lệ giải đấu trước khi đăng ký.');
      return;
    }
    if (!selectedTeamId || selectedUserIds.length === 0) {
      setRegistrationError('Hãy chọn đội và ít nhất một thành viên đề cử.');
      return;
    }
    setRegistrationBusy(true);
    setRegistrationError('');
    try {
      await registerTournamentTeam(tournament.id, {
        teamId: Number(selectedTeamId),
        userIds: selectedUserIds
      });
      setView('bracket');
      const bracket = await getTournamentBracket(tournament.id).catch(() => []);
      setBracketRounds(Array.isArray(bracket) ? bracket : []);
    } catch (error) {
      setRegistrationError(error.response?.data?.message || 'Không thể đăng ký đội vào giải đấu.');
    } finally {
      setRegistrationBusy(false);
    }
  };

  return (
    <div className="py-8 bg-background">
      <div className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8 space-y-6">
        
        {/* Header */}
        <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-4 border-b border-border pb-6">
          <div>
            <div className="inline-flex items-center gap-2 rounded-full border border-border bg-card px-3 py-0.5 text-[11px] font-bold uppercase tracking-wider text-muted-foreground mb-2">
              GIẢI ĐẤU PHONG TRÀO
            </div>
            <h1 className="text-2xl font-extrabold tracking-tight text-foreground sm:text-3xl">Sẵn sàng cho thử thách mới?</h1>
            <p className="text-xs text-muted-foreground mt-0.5">
              Tham gia các giải đấu phong trào, theo dõi nhánh đấu loại trực tiếp và lịch thi đấu trên sân.
            </p>
          </div>

          {view !== 'list' && (
            <Button variant="outline" size="sm" onClick={() => setView('list')} className="font-bold text-xs rounded-full border-border hover:bg-muted">
              ← Danh sách giải đấu
            </Button>
          )}
        </div>

        {/* TRANG: DANH SÁCH GIẢI ĐẤU */}
        {view === 'list' && (
          <div className="space-y-6">
            {/* Filter Bar */}
            <div className="grid grid-cols-1 sm:grid-cols-4 gap-3 bg-card p-3 rounded-2xl border border-border shadow-xs">
              <div className="relative">
                <Input
                  placeholder="Tên giải đấu..."
                  value={search}
                  onChange={(e) => setSearch(e.target.value)}
                  className="bg-card text-xs pr-8 rounded-full border-border"
                />
              </div>

              <Select value={selectedSport} onValueChange={setSelectedSport}>
                <SelectTrigger className="bg-card text-xs rounded-full border-border">
                  <SelectValue>{selectedSport === 'all' ? 'Tất cả môn' : (sportsList.find(s => String(s.id) === String(selectedSport))?.name || 'Tất cả môn')}</SelectValue>
                </SelectTrigger>
                <SelectContent className="rounded-xl border-border">
                  <SelectItem value="all">Tất cả môn</SelectItem>
                  {sportsList.map((s) => (
                    <SelectItem key={s.id} value={String(s.id)}>{s.name}</SelectItem>
                  ))}
                </SelectContent>
              </Select>

              <Select value={selectedStatus} onValueChange={setSelectedStatus}>
                <SelectTrigger className="bg-card text-xs rounded-full border-border">
                  <SelectValue>{selectedStatus === 'all' ? 'Tất cả trạng thái' : selectedStatus === 'registration' ? 'Đang nhận đăng ký' : selectedStatus === 'ongoing' ? 'Đang diễn ra' : selectedStatus === 'completed' ? 'Đã kết thúc' : 'Tất cả trạng thái'}</SelectValue>
                </SelectTrigger>
                <SelectContent className="rounded-xl border-border">
                  <SelectItem value="all">Tất cả trạng thái</SelectItem>
                  <SelectItem value="registration">Đang nhận đăng ký</SelectItem>
                  <SelectItem value="ongoing">Đang diễn ra</SelectItem>
                  <SelectItem value="completed">Đã kết thúc</SelectItem>
                </SelectContent>
              </Select>

              <Button className="font-bold text-xs rounded-full bg-foreground text-background hover:bg-foreground/90">
                Lọc giải đấu
              </Button>
            </div>

            {/* Tournament Cards Grid */}
            <div className="grid grid-cols-1 md:grid-cols-3 gap-6">
              {filteredTournaments.map((t) => (
                <Card key={t.id} className="rounded-2xl border-border bg-card shadow-xs hover:shadow-md hover:border-foreground/30 transition-all duration-200 overflow-hidden group">
                  <div className="aspect-[16/10] overflow-hidden relative bg-muted">
                    <img 
                      src={t.banner} 
                      alt={t.name} 
                      className="size-full object-cover transition-transform duration-300 group-hover:scale-105"
                      onError={(e) => { e.currentTarget.src = '/images/venue-badminton.png'; }}
                    />
                    <span className={cn(
                      "absolute top-3 right-3 rounded-full px-3 py-1 text-xs font-bold shadow-md backdrop-blur-md border flex items-center gap-1.5",
                      t.status === 'registration' || t.status === 'registration_open'
                        ? "bg-emerald-500/90 text-white border-emerald-300/40 shadow-emerald-500/25"
                        : "bg-black/75 text-white border-white/20"
                    )}>
                      {(t.status === 'registration' || t.status === 'registration_open') && <span className="size-2 rounded-full bg-white animate-pulse" />}
                      {t.statusLabel}
                    </span>
                  </div>

                  <CardContent className="p-5 space-y-3">
                    <h3 className="font-bold text-base text-foreground line-clamp-1">{t.name}</h3>
                    <p className="text-xs text-muted-foreground">🏆 {t.sportName}</p>

                    <div className="space-y-1 text-xs text-muted-foreground pt-1">
                      <p className="flex items-center gap-1.5 font-mono">
                        📅 {t.dateRangeText}
                      </p>
                      <p className="flex items-center gap-1.5">
                        <MapPin className="size-3.5 text-muted-foreground shrink-0" /> {t.venueName}
                      </p>
                      <p className="flex items-center gap-1.5">
                        <Users className="size-3.5 text-muted-foreground" /> {t.registeredTeams} trên {t.maxTeams} đội
                      </p>
                      <p className="font-bold font-mono text-foreground text-sm pt-1">
                        {t.entryFeeText}
                      </p>
                    </div>

                    <Button
                      className="w-full font-bold text-xs mt-2 rounded-full bg-foreground text-background hover:bg-foreground/90 cursor-pointer"
                      onClick={() => {
                        setCurrentTournament(t);
                        setView('detail');
                      }}
                    >
                      Xem chi tiết & Nhánh đấu →
                    </Button>
                  </CardContent>
                </Card>
              ))}
            </div>
          </div>
        )}

        {/* TRANG: CHI TIẾT GIẢI ĐẤU */}
        {view === 'detail' && tournament && (
          <div className="space-y-8">
            <div className="flex items-center gap-2 text-xs text-muted-foreground">
              <button onClick={() => setView('list')} className="hover:text-foreground">Giải đấu</button>
              <ChevronRight className="size-3" />
              <span className="font-semibold text-foreground">{tournament.name}</span>
            </div>

            <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-4">
              <div>
                <h2 className="text-3xl font-extrabold tracking-tight text-foreground">{tournament.name}</h2>
                <div className="flex items-center gap-2 mt-2">
                  <span className="text-xs font-semibold text-foreground bg-muted border border-border px-3 py-1 rounded-full">🏆 {tournament.sportName}</span>
                  <span className="text-xs font-semibold text-foreground bg-muted border border-border px-3 py-1 rounded-full">
                    {tournament.statusLabel}
                  </span>
                </div>
              </div>

              <div className="flex gap-2">
                <Button onClick={() => setView('bracket')} variant="outline" className="font-bold text-sm px-5 h-11 rounded-full border-border">
                  Sơ đồ nhánh đấu
                </Button>
                <Button onClick={() => setView('register')} className="font-bold text-sm px-6 h-11 shadow-xs rounded-full bg-foreground text-background hover:bg-foreground/90">
                  🏆 Đăng ký đội
                </Button>
              </div>
            </div>

            {/* Banner & Tournament Stats */}
            <div className="grid grid-cols-1 lg:grid-cols-12 gap-8">
              <div className="lg:col-span-8 space-y-6">
                <div className="aspect-[16/9] rounded-3xl overflow-hidden shadow-xs border border-border relative bg-muted">
                  <img 
                    src={tournament.banner} 
                    alt={tournament.name} 
                    className="size-full object-cover" 
                    onError={(e) => { e.currentTarget.src = '/images/venue-badminton.png'; }}
                  />
                  <div className="absolute inset-0 bg-gradient-to-t from-black/80 via-transparent" />
                  <div className="absolute bottom-6 left-6 text-white space-y-1">
                    <p className="font-serif italic text-2xl">Play Move Belong</p>
                    <p className="font-black text-lg text-white">Chinh phục đỉnh cao phong trào</p>
                  </div>
                </div>

                {/* Tabs */}
                <div className="flex border-b border-border text-sm font-bold gap-6">
                  <button onClick={() => setView('detail')} className="pb-3 border-b-2 border-foreground text-foreground">
                    Giới thiệu giải đấu
                  </button>
                  <button onClick={() => setView('bracket')} className="pb-3 text-muted-foreground hover:text-foreground">
                    Vòng đấu, lịch & kết quả
                  </button>
                </div>

                <div className="space-y-4 text-xs leading-relaxed text-muted-foreground">
                  <p>{tournament.description}</p>
                  <div className="grid grid-cols-2 gap-4 bg-muted/60 border border-border p-4 rounded-2xl">
                    <div>
                      <span className="font-bold text-foreground block">Nội dung thi đấu</span>
                      <p>{tournament.format}</p>
                    </div>
                    <div>
                      <span className="font-bold text-foreground block">Địa điểm</span>
                      <p>{tournament.locationText}</p>
                    </div>
                  </div>
                </div>
              </div>

              {/* Right Stats Box */}
              <div className="lg:col-span-4 space-y-6">
                <Card className="rounded-2xl border-border bg-card shadow-xs p-6 space-y-4">
                  <div>
                    <span className="text-xs text-muted-foreground block">Số đội tham gia</span>
                    <span className="text-2xl font-black text-foreground font-mono">{tournament.registeredTeams} / {tournament.maxTeams} đội</span>
                    <div className="w-full h-1.5 bg-muted rounded-full overflow-hidden mt-2">
                      <div className="h-full bg-foreground rounded-full" style={{ width: `${(tournament.registeredTeams / tournament.maxTeams) * 100}%` }} />
                    </div>
                  </div>

                  <div className="border-t border-border pt-4">
                    <span className="text-xs text-muted-foreground block">Phí đăng ký</span>
                    <span className="text-2xl font-black text-foreground font-mono">{tournament.entryFeeText}</span>
                  </div>

                  <Button onClick={() => setView('register')} className="w-full font-bold h-11 text-sm shadow-xs mt-2 rounded-full bg-foreground text-background hover:bg-foreground/90">
                    Đăng ký đội
                  </Button>

                  <div className="space-y-2 text-xs border-t border-border pt-4">
                    <div className="flex items-center gap-2">
                      <Calendar className="size-4 text-muted-foreground" />
                      <span>Thời gian diễn ra: <strong className="font-mono text-foreground">{tournament.dateRangeText}</strong></span>
                    </div>
                    <div className="flex items-center gap-2">
                      <Clock className="size-4 text-muted-foreground" />
                      <span>Hạn đăng ký: <strong className="font-mono text-foreground">{tournament.registrationDeadline || 'Trước ngày khởi tranh'}</strong></span>
                    </div>
                    <div className="flex items-center gap-2">
                      <MapPin className="size-4 text-muted-foreground" />
                      <span>Địa điểm: <strong className="text-foreground">{tournament.venueName}</strong></span>
                    </div>
                  </div>
                </Card>
              </div>
            </div>
          </div>
        )}

        {/* TRANG: ĐĂNG KÝ THAM GIA GIẢI */}
        {view === 'register' && tournament && (
          <div className="space-y-6">
            <div>
              <div className="inline-flex items-center gap-2 rounded-full border border-border bg-card px-3 py-0.5 text-[11px] font-bold uppercase tracking-wider text-muted-foreground mb-2">
                ĐĂNG KÝ THAM GIA GIẢI
              </div>
              <h2 className="text-2xl font-extrabold tracking-tight text-foreground sm:text-3xl">Đưa đội của bạn vào cuộc chơi.</h2>
              <p className="text-xs text-muted-foreground mt-0.5">Chọn đội của bạn để tham gia giải đấu và cùng chinh phục thử thách mới.</p>
            </div>

            <div className="grid grid-cols-1 lg:grid-cols-12 gap-8">
              <div className="lg:col-span-7 space-y-6">
                <Card className="rounded-2xl border-border bg-card shadow-xs">
                  <CardContent className="p-6 space-y-6">
                    <h3 className="font-bold text-sm text-foreground">Chọn đội tham gia</h3>

                    <div className="space-y-3">
                      {registrationLoading && <p className="text-xs text-muted-foreground">Đang tải đội của bạn...</p>}
                      {!registrationLoading && availableTeams.map((t) => (
                        <label
                          key={t.id}
                          className={cn(
                            'flex items-center justify-between p-4 rounded-2xl border transition-all cursor-pointer',
                            selectedTeamId === t.id.toString()
                              ? 'border-foreground bg-muted/60 shadow-xs'
                              : 'border-border hover:bg-muted/40'
                          )}
                        >
                          <div className="flex items-center gap-3">
                            <input
                              type="radio"
                              name="teamSelect"
                              checked={selectedTeamId === t.id.toString()}
                              onChange={() => {
                                setSelectedTeamId(t.id.toString());
                                setSelectedUserIds((t.members || []).filter(member => member.status === 'ACTIVE').map(member => member.userId));
                                setRegistrationError('');
                              }}
                              className="accent-foreground"
                            />
                            <div className="flex size-10 items-center justify-center rounded-xl bg-foreground text-background font-bold text-xs">
                              {(t.name || '?').slice(0, 2).toUpperCase()}
                            </div>
                            <div>
                              <p className="font-bold text-sm text-foreground">{t.name}</p>
                              <p className="text-[10px] text-muted-foreground">🏸 {t.sportName} • {t.memberCount} thành viên</p>
                            </div>
                          </div>
                        </label>
                      ))}
                      {!registrationLoading && availableTeams.length === 0 && (
                        <p className="text-sm text-muted-foreground">Bạn chưa có đội hoạt động phù hợp môn của giải đấu.</p>
                      )}
                    </div>

                    <div className="border-t border-border pt-4 space-y-3">
                      <h4 className="font-bold text-xs text-foreground uppercase tracking-wider">Thành viên trong đội</h4>
                      <div className="grid grid-cols-2 gap-3 text-xs">
                        {(availableTeams.find(team => String(team.id) === selectedTeamId)?.members || []).filter(member => member.status === 'ACTIVE').map(member => (
                          <label key={member.userId} className="p-3 rounded-xl bg-muted/60 border border-border font-semibold flex items-center justify-between gap-2">
                            <span>{member.fullName}</span>
                            <input
                              type="checkbox"
                              checked={selectedUserIds.includes(member.userId)}
                              onChange={event => setSelectedUserIds(ids => event.target.checked ? [...ids, member.userId] : ids.filter(id => id !== member.userId))}
                              className="accent-foreground"
                            />
                          </label>
                        ))}
                      </div>
                    </div>

                    <div className="pt-2">
                      <label className="flex items-center gap-2 text-xs font-semibold cursor-pointer text-foreground">
                        <input
                          type="checkbox"
                          checked={agreed}
                          onChange={(e) => setAgreed(e.target.checked)}
                          className="accent-foreground rounded"
                        />
                        Tôi đã đọc và đồng ý với thể lệ giải đấu.
                      </label>
                    </div>
                  </CardContent>
                </Card>
              </div>

              {/* Right Summary */}
              <div className="lg:col-span-5 space-y-6">
                <Card className="rounded-2xl border-border bg-card shadow-xs p-6 space-y-4">
                  <h3 className="font-bold text-base text-foreground">Thông tin giải đấu</h3>

                  <div className="flex items-center gap-3">
                    <img src={tournament.banner} alt={tournament.name} className="size-16 rounded-xl object-cover border border-border" />
                    <div>
                      <h4 className="font-bold text-sm text-foreground">{tournament.name}</h4>
                      <span className="inline-block rounded-full bg-muted border border-border px-2 py-0.5 text-[10px] font-bold text-foreground mt-1">
                        {tournament.statusLabel}
                      </span>
                    </div>
                  </div>

                  <div className="space-y-2 text-xs border-t border-border pt-3 font-mono">
                    <div className="flex justify-between">
                      <span className="text-muted-foreground">📅 Ngày bắt đầu</span>
                      <span className="font-bold text-foreground">{tournament.startDate ? String(tournament.startDate).slice(0, 10) : '20/09/2026'}</span>
                    </div>
                    <div className="flex justify-between">
                      <span className="text-muted-foreground">💰 Phí đăng ký</span>
                      <span className="font-bold text-foreground text-sm">{tournament.entryFeeText}</span>
                    </div>
                  </div>

                  {registrationError && <p role="alert" className="text-xs text-destructive">{registrationError}</p>}
                  <Button disabled={registrationBusy || !selectedTeamId} onClick={handleConfirmRegister} className="w-full font-bold h-11 text-sm shadow-xs rounded-full bg-foreground text-background hover:bg-foreground/90">
                    {registrationBusy ? 'Đang đăng ký...' : 'Xác nhận đăng ký'}
                  </Button>
                  <Button variant="outline" className="w-full text-xs font-bold rounded-full border-border hover:bg-muted" onClick={() => setView('detail')}>
                    Quay lại
                  </Button>

                  <p className="text-[10px] text-muted-foreground text-center">
                    ℹ️ Đội đã đăng ký không thể đăng ký lại.
                  </p>
                </Card>
              </div>
            </div>
          </div>
        )}

        {/* TRANG: SƠ ĐỒ VÒNG ĐẤU & LỊCH THI ĐẤU (UC10) */}
        {view === 'bracket' && tournament && (
          <div className="space-y-8">
            <div className="flex items-center justify-between">
              <div>
                <div className="inline-flex items-center gap-2 rounded-full border border-border bg-card px-3 py-0.5 text-[11px] font-bold uppercase tracking-wider text-muted-foreground mb-2">
                  VÒNG ĐẤU, LỊCH & KẾT QUẢ
                </div>
                <h2 className="text-3xl font-extrabold tracking-tight text-foreground">{tournament.name}</h2>
                <p className="text-xs text-muted-foreground mt-1">
                  Nhánh đấu Single Elimination và lịch thi đấu chi tiết trên sân theo thời gian thực.
                </p>
              </div>
              <Button variant="outline" size="sm" onClick={() => setView('detail')} className="rounded-full">
                ← Chi tiết giải
              </Button>
            </div>

            {/* Sơ đồ nhánh đấu trực quan */}
            <Card className="rounded-2xl border-border bg-card shadow-xs overflow-hidden">
              <div className="p-4 border-b border-border flex items-center justify-between bg-muted/30">
                <h3 className="font-bold text-sm text-foreground flex items-center gap-2">
                  <Trophy className="size-4 text-amber-500" /> Sơ đồ nhánh đấu loại trực tiếp
                </h3>
                <span className="text-xs font-mono text-muted-foreground">
                  {bracketRounds.length > 0 ? 'Dữ liệu thời gian thực từ BTC' : 'Sơ đồ mẫu'}
                </span>
              </div>
              <div className="p-2 sm:p-6 overflow-x-auto">
                <Bracket tournamentId={tournament.id} bracketRounds={bracketRounds} />
              </div>
            </Card>
          </div>
        )}

      </div>
    </div>
  );
}
