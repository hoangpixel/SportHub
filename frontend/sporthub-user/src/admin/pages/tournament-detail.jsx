import { Select2 } from '@/components/ui/select2';
import { useState, useEffect, useRef } from 'react';
import { useParams, Link, Navigate, useNavigate } from 'react-router-dom';
import {
  ArrowLeft,
  CalendarClock,
  CalendarDays,
  MapPin,
  Pause,
  Pencil,
  Play,
  Share2,
  Trophy,
  Trash2,
  Users,
  RefreshCw,
  Clock,
  CheckCircle2,
  AlertTriangle,
  X,
} from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { StatusBadge, tournamentStatusMeta } from '@/components/shared';
import { TournamentForm } from '@/admin/components/tournaments/tournament-form';
import { Bracket } from '@/admin/components/tournaments/bracket';
import {
  getTournament,
  getTournamentBracket,
  getTournamentStandings,
  generateTournamentBracket,
  scheduleMatch,
  getCourts,
  apiError,
  setTournamentStatus,
  extendTournament,
} from '@/services/venueService';
import {
  formatMatchDuration,
  formatTournamentFee,
  isMatchDuration,
  matchEndTime,
  matchScheduleInput,
  matchStates,
  tournamentStates,
} from '@/services/tournament-workflow';
import { confirmDeleteAlert, showConfirmAlert, showErrorAlert, showToast } from '@/services/toast';
import { tournamentService } from '@/services/tournamentService';
import authService from '@/services/authService';
import { Dialog, DialogContent, DialogTitle, DialogDescription, DialogFooter } from '@/components/ui/dialog';
import {
  TournamentMatchWorkflow,
  TournamentRegistrationWorkflow,
} from '@/admin/components/tournament-workflow';
import { hasPermission } from '@/services/authz';
import { seasonService } from '@/services/seasonService';

const vietnamDate = (value) =>
  value
    ? new Intl.DateTimeFormat("vi-VN", {
        day: "2-digit",
        month: "2-digit",
        year: "numeric",
        timeZone: "Asia/Ho_Chi_Minh",
      }).format(new Date(value))
    : "—";

const vietnamDateTime = (value) =>
  value
    ? new Intl.DateTimeFormat("vi-VN", {
        hour: "2-digit",
        minute: "2-digit",
        day: "2-digit",
        month: "2-digit",
        year: "numeric",
        timeZone: "Asia/Ho_Chi_Minh",
      }).format(new Date(value))
    : "—";

function vietnamDateInput(value) {
  if (!value) return "";
  const parts = new Intl.DateTimeFormat("en-CA", {
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
    timeZone: "Asia/Ho_Chi_Minh",
  }).formatToParts(new Date(value));
  const get = (type) => parts.find((part) => part.type === type)?.value;
  return `${get("year")}-${get("month")}-${get("day")}`;
}

function maxTournamentEndDate(seasonEndAt) {
  const seasonEndDate = vietnamDateInput(seasonEndAt);
  if (!seasonEndDate) return "";
  const date = new Date(`${seasonEndDate}T00:00:00Z`);
  date.setUTCDate(date.getUTCDate() - 1);
  return date.toISOString().slice(0, 10);
}

function dateAfter(value) {
  const date = new Date(`${String(value || "").slice(0, 10)}T00:00:00Z`);
  if (Number.isNaN(date.getTime())) return "";
  date.setUTCDate(date.getUTCDate() + 1);
  return date.toISOString().slice(0, 10);
}

function tournamentFormat(tournament, teamCount) {
  if (teamCount < 3) return "Chưa đủ đội";
  const fourTeamMode = String(tournament.options?.fourTeams ?? 0);
  if (teamCount === 4 && ["1", "Knockout"].includes(fourTeamMode)) return "Loại trực tiếp";
  const twelveTeamMode = String(tournament.options?.twelveTeams ?? 0);
  if (teamCount === 12 && ["1", "FourGroups"].includes(twelveTeamMode)) return "4 bảng";
  const groups = teamCount <= 5 ? 1 : teamCount <= 8 ? 2 : teamCount <= 12 ? 3 : teamCount / 4;
  return groups === 1 ? "Vòng bảng" : `${groups} bảng`;
}

function RoundRobinMatchCard({ match, venueName, onSelectMatch }) {
  const hasScore = match.status === "IN_PROGRESS" || match.status === "COMPLETED";
  const tone =
    match.status === "COMPLETED" ? "success" : match.status === "IN_PROGRESS" ? "warning" : "neutral";
  return (
    <button
      type="button"
      onClick={() => onSelectMatch(match)}
      className="w-full rounded-lg border bg-background p-3 text-left transition-colors hover:bg-muted/40"
    >
      <div className="mb-2 flex items-center justify-between gap-2 text-xs">
        <span className="font-semibold">Trận {match.matchNumber}</span>
        <StatusBadge tone={tone}>{matchStates[match.status] || "Chưa xác định"}</StatusBadge>
      </div>
      <div className="grid grid-cols-[minmax(0,1fr)_auto] gap-x-3 gap-y-1 text-sm">
        <span className="truncate">{match.team1Name || "Chờ xác định"}</span>
        <strong className="font-mono">{hasScore ? (match.team1Score ?? "—") : "—"}</strong>
        <span className="truncate">{match.team2Name || "Chờ xác định"}</span>
        <strong className="font-mono">{hasScore ? (match.team2Score ?? "—") : "—"}</strong>
      </div>
      <p className="mt-2 text-[11px] text-muted-foreground">
        {match.scheduledStartAt ? vietnamDateTime(match.scheduledStartAt) : "Chưa xếp lịch"}
        {" · "}
        {match.courtName || "Chưa xếp sân"}
        {" · Cơ sở: "}
        {venueName || "Chưa chọn cơ sở"}
      </p>
    </button>
  );
}

function RoundRobinSchedule({ rounds, venueName, onSelectMatch }) {
  const groups = rounds
    .filter((round) => round.groupName)
    .map((round) => {
      const matches = [...round.matches].sort((left, right) => left.matchNumber - right.matchNumber);
      const teamIds = new Set(
        matches.flatMap((match) => [match.team1Id, match.team2Id]).filter(Number.isInteger)
      );
      const matchesPerRound = Math.max(1, Math.floor(teamIds.size / 2));
      const scheduledRounds = [];
      matches.forEach((match, index) => {
        const roundIndex = Math.floor(index / matchesPerRound);
        (scheduledRounds[roundIndex] ??= []).push(match);
      });
      return { name: round.groupName, rounds: scheduledRounds };
    });
  if (!groups.length)
    return (
      <div className="grid gap-3 md:grid-cols-2 xl:grid-cols-3">
        {rounds.map((round) => (
          <section key={round.id} className="min-w-0 space-y-3 rounded-xl border bg-card p-3">
            <h3 className="text-sm font-bold">{round.name || `Vòng ${round.roundNumber}`}</h3>
            <div className="space-y-2">
              {round.matches.map((match) => (
                <RoundRobinMatchCard
                  key={match.id}
                  match={match}
                  venueName={venueName}
                  onSelectMatch={onSelectMatch}
                />
              ))}
            </div>
          </section>
        ))}
      </div>
    );
  const roundCount = Math.max(...groups.map((group) => group.rounds.length));
  return (
    <div className="grid gap-3 md:grid-cols-2 xl:grid-cols-3">
      {Array.from({ length: roundCount }, (_, roundIndex) => (
        <section key={roundIndex} className="min-w-0 space-y-3 rounded-xl border bg-card p-3">
          <h3 className="text-sm font-bold">Vòng {roundIndex + 1}</h3>
          {groups.map((group) => {
            const matches = group.rounds[roundIndex] || [];
            return (
              matches.length > 0 && (
                <div key={group.name} className="space-y-2">
                  <h4 className="text-xs font-semibold text-muted-foreground">{group.name}</h4>
                  {matches.map((match) => (
                    <RoundRobinMatchCard
                      key={match.id}
                      match={match}
                      venueName={venueName}
                      onSelectMatch={onSelectMatch}
                    />
                  ))}
                </div>
              )
            );
          })}
        </section>
      ))}
    </div>
  );
}

export default function TournamentDetailPage({
  embedded = false,
  tournamentId: suppliedTournamentId,
  onClose,
  onDeleted,
} = {}) {
  const { id } = useParams();
  const navigate = useNavigate();
  const tournamentId = Number(suppliedTournamentId ?? id);

  const [tournament, setTournament] = useState(null);
  const [editing, setEditing] = useState(false);
  const [activeTab, setActiveTab] = useState("overview");
  const [standings, setStandings] = useState([]);
  const [rankSeason, setRankSeason] = useState(null);
  const [rankSeasonError, setRankSeasonError] = useState(null);
  const [bracketRounds, setBracketRounds] = useState([]);
  const [courts, setCourts] = useState([]);
  const [loading, setLoading] = useState(true);
  const [generating, setGenerating] = useState(false);
  const [deleting, setDeleting] = useState(false);
  const [statusBusy, setStatusBusy] = useState(false);
  const [extensionOpen, setExtensionOpen] = useState(false);
  const [extensionDate, setExtensionDate] = useState("");
  const [extensionBusy, setExtensionBusy] = useState(false);
  const [extensionError, setExtensionError] = useState("");
  const [durationDraft, setDurationDraft] = useState(null);
  const [durationBusy, setDurationBusy] = useState(false);
  const [durationError, setDurationError] = useState("");
  const [currentPermissions, setCurrentPermissions] = useState(null);
  const deleteLock = useRef(false);

  // Match scheduling & score dialog state
  const [selectedMatch, setSelectedMatch] = useState(null);
  const [schedCourtId, setSchedCourtId] = useState("");
  const [schedDate, setSchedDate] = useState(() => matchScheduleInput().date);
  const [schedStartTime, setSchedStartTime] = useState("08:00");
  const schedEndTime = matchEndTime(schedStartTime, tournament?.matchDurationMinutes);
  const [schedSaving, setSchedSaving] = useState(false);

  const [loadError, setLoadError] = useState(null);
  const [matchBusy, setMatchBusy] = useState(false);
  const generation = useRef(0),
    scheduleLock = useRef(false),
    generateLock = useRef(false),
    currentScope = useRef(tournamentId);
  currentScope.current = tournamentId;
  const canManageMatches = hasPermission(["MANAGE_MATCHES"]);
  const canManageTournaments = hasPermission(["MANAGE_TOURNAMENTS"]);

  const loadData = async () => {
    if (currentScope.current !== tournamentId) return;
    const request = ++generation.current;
    setLoadError(null);
    try {
      const [tData, bData, account] = await Promise.all([
        getTournament(tournamentId),
        getTournamentBracket(tournamentId),
        authService.getMe().catch(() => null),
      ]);
      const [table, cData, seasonResult] = await Promise.all([
        bData.some((round) => round.groupName) || tData.bracketType === "ROUND_ROBIN"
          ? getTournamentStandings(tournamentId)
          : [],
        tData.venueId ? getCourts({ venueId: tData.venueId }).catch(() => []) : [],
        tData.isRanked
          ? seasonService.current(tData.sportId, { page: 1, size: 1 }).then(
              (data) => ({ data }),
              (error) => ({ error })
            )
          : Promise.resolve({ data: null }),
      ]);
      if (request !== generation.current || currentScope.current !== tournamentId) return;
      setCurrentPermissions(Array.isArray(account?.permissions) ? account.permissions : null);
      setStandings(table);
      setTournament(tData);
      setBracketRounds(bData);
      setCourts(cData);
      setRankSeason(seasonResult.data?.season || null);
      setRankSeasonError(seasonResult.error || null);
      setSelectedMatch((current) =>
        current ? bData.flatMap((r) => r.matches).find((m) => m.id === current.id) || null : null
      );
    } catch (error) {
      if (request === generation.current && currentScope.current === tournamentId) {
        setLoadError(error);
        setTournament(null);
        setBracketRounds([]);
        setSelectedMatch(null);
      }
      throw error;
    } finally {
      if (request === generation.current && currentScope.current === tournamentId) setLoading(false);
    }
  };
  useEffect(() => {
    setLoading(true);
    setTournament(null);
    setSelectedMatch(null);
    setDurationDraft(null);
    loadData().catch(() => {});
    return () => {
      generation.current++;
    };
  }, [tournamentId]);

  const handleGenerateBracket = async () => {
    if (generateLock.current || !canManageTournaments) return;
    generateLock.current = true;
    setGenerating(true);
    try {
      await generateTournamentBracket(tournamentId);
      showToast("Đã sinh lịch thi đấu!", "success");
      await loadData();
    } catch (err) {
      showToast(apiError(err), "error");
    } finally {
      generateLock.current = false;
      setGenerating(false);
    }
  };

  const handleStopOrResume = async () => {
    if (statusBusy || !canManageTournaments) return;
    const resume = tournament.status === "PAUSED";
    const nextStatus = resume ? "ONGOING" : "PAUSED";
    if (
      !(await showConfirmAlert(
        resume ? "Tiếp tục giải đấu?" : "Dừng giải đấu?",
        resume
          ? "Giải sẽ tiếp tục cho phép bắt đầu các trận chưa thi đấu."
          : "Giải sẽ tạm dừng; lịch sử đội, trận đấu và điểm xếp hạng được giữ nguyên."
      ))
    )
      return;
    setStatusBusy(true);
    try {
      await setTournamentStatus(tournamentId, nextStatus);
      showToast(resume ? "Đã tiếp tục giải đấu." : "Đã dừng giải đấu.", "success");
      await loadData();
    } catch (error) {
      showToast(apiError(error), "error");
    } finally {
      setStatusBusy(false);
    }
  };

  const handleExtendTournament = async (event) => {
    event.preventDefault();
    if (extensionBusy || !canManageTournaments) return;
    const maximumDate = rankSeason?.endAt ? maxTournamentEndDate(rankSeason.endAt) : "";
    if (
      !extensionDate ||
      extensionDate <= String(tournament.endDate).slice(0, 10) ||
      (maximumDate && extensionDate > maximumDate)
    ) {
      setExtensionError(
        maximumDate
          ? `Chọn ngày sau ngày kết thúc hiện tại và không muộn hơn ${maximumDate.split("-").reverse().join("/")}.`
          : "Chọn ngày kết thúc mới sau ngày hiện tại."
      );
      return;
    }
    setExtensionBusy(true);
    setExtensionError("");
    try {
      await extendTournament(tournamentId, extensionDate);
      showToast("Đã gia hạn giải đấu.", "success");
      setExtensionOpen(false);
      await loadData();
    } catch (error) {
      setExtensionError(apiError(error));
    } finally {
      setExtensionBusy(false);
    }
  };

  const handleUpdateDuration = async (event) => {
    event.preventDefault();
    if (
      durationBusy ||
      !canManageTournaments ||
      !tournament?.canEditMatchDuration ||
      !isMatchDuration(durationDraft)
    )
      return;
    setDurationBusy(true);
    setDurationError("");
    try {
      await tournamentService.updateMatchDuration(tournamentId, Number(durationDraft));
      setDurationDraft(null);
      showToast("Đã cập nhật thời lượng trận đấu.", "success");
      await loadData();
    } catch (error) {
      setDurationError(apiError(error));
    } finally {
      setDurationBusy(false);
    }
  };

  const openMatchDialog = (m) => {
    setSelectedMatch(m);
    const assignedCourt = courts.find((court) => court.id === m.courtId);
    setSchedCourtId(String((assignedCourt ?? (m.courtId == null ? courts[0] : null))?.id ?? ""));
    const start = matchScheduleInput(m.scheduledStartAt || undefined);
    setSchedDate(start.date);
    setSchedStartTime(m.scheduledStartAt ? start.time : "08:00");
  };

  const handleSaveSchedule = async (e) => {
    e.preventDefault();
    if (
      scheduleLock.current ||
      matchBusy ||
      !canManageMatches ||
      selectedMatch?.status !== "SCHEDULED" ||
      !schedDate ||
      !schedEndTime
    )
      return;
    if (!courts.some((court) => String(court.id) === schedCourtId)) {
      await showErrorAlert("Chưa chọn sân thi đấu", "Vui lòng chọn sân thi đấu.");
      return;
    }

    const startAt = `${schedDate}T${schedStartTime}:00`;
    const endAt = `${schedDate}T${schedEndTime}:00`;

    scheduleLock.current = true;
    setSchedSaving(true);
    try {
      await scheduleMatch(selectedMatch.id, {
        courtId: Number(schedCourtId),
        scheduledStartAt: startAt,
        scheduledEndAt: endAt,
      });
      showToast("Xếp lịch sân cho trận đấu thành công!", "success");
      setSelectedMatch(null);
      await loadData();
    } catch (err) {
      await loadData().catch(() => {});
      await showErrorAlert("Không thể xếp lịch sân", apiError(err));
    } finally {
      scheduleLock.current = false;
      setSchedSaving(false);
    }
  };

  if (loading) {
    return <div className="py-20 text-center text-muted-foreground">Đang tải dữ liệu giải đấu...</div>;
  }

  if (loadError)
    return (
      <div role="alert" className="space-y-3 p-6">
        <p>{apiError(loadError)}</p>
        <Button onClick={() => loadData().catch(() => {})}>Đọc lại giải đấu</Button>
      </div>
    );
  if (!tournament && embedded) {
    return (
      <div role="alert" className="space-y-3 p-6">
        <p>Không tìm thấy giải đấu.</p>
        <Button onClick={onClose}>Đóng</Button>
      </div>
    );
  }
  if (!tournament) {
    return <Navigate to="/admin/tournaments" replace />;
  }

  const t = tournament;
  const meta = tournamentStatusMeta[t.status?.toLowerCase()] || {
    tone: "info",
    label: tournamentStates[t.status] || t.status,
  };
  const hasBracket = bracketRounds.length > 0;
  const hasDeletePermission = currentPermissions?.includes("DELETE_TOURNAMENTS");
  const showDelete =
    canManageTournaments || currentPermissions?.includes("MANAGE_TOURNAMENTS") || hasDeletePermission;
  let deleteUnavailable = "";
  if (!currentPermissions) deleteUnavailable = "Chưa kiểm tra được quyền xóa. Bấm Làm mới để thử lại.";
  else if (!hasDeletePermission) deleteUnavailable = "Tài khoản chưa có quyền xóa giải đấu.";
  else if (!["DRAFT", "UPCOMING", "REGISTRATION_OPEN", "REGISTRATION_CLOSED", "CANCELLED"].includes(t.status))
    deleteUnavailable = "Giải đã bắt đầu thi đấu nên không thể xóa.";
  else if (t.registeredTeamsCount > 0) deleteUnavailable = "Giải đã có hồ sơ đăng ký nên không thể xóa.";
  else if (hasBracket || t.matchesCount > 0) deleteUnavailable = "Giải đã có lịch thi đấu nên không thể xóa.";

  async function handleDelete() {
    if (deleteUnavailable || deleteLock.current) return;
    deleteLock.current = true;
    setDeleting(true);
    try {
      if (!(await confirmDeleteAlert("giải đấu"))) return;
      await tournamentService.remove(tournamentId);
      showToast("Đã xóa giải đấu.", "success");
      if (currentScope.current === tournamentId) {
        if (embedded) onDeleted?.(tournamentId);
        else navigate("/admin/tournaments", { replace: true });
      }
    } catch (error) {
      showToast(apiError(error), "error");
    } finally {
      deleteLock.current = false;
      setDeleting(false);
    }
  }

  // Extract all matches for table view
  const allMatches = bracketRounds.flatMap((r) => r.matches) || [];
  const matchesByStatus = {
    scheduled: allMatches.filter((match) => match.status === "SCHEDULED").length,
    inProgress: allMatches.filter((match) => match.status === "IN_PROGRESS").length,
    completed: allMatches.filter((match) => match.status === "COMPLETED").length,
  };
  const officialTeams = new Map();
  standings.forEach((row) => officialTeams.set(String(row.teamId), { id: row.teamId, name: row.teamName }));
  allMatches.forEach((match) => {
    [
      [match.team1Id, match.team1Name],
      [match.team2Id, match.team2Name],
    ].forEach(([id, name]) => {
      if (id != null || name) {
        const key = String(id ?? name);
        if (!officialTeams.has(key)) officialTeams.set(key, { id, name: name || `Đội #${id}` });
      }
    });
  });
  const standingsByGroup = new Map();
  standings.forEach((row) => {
    const groupName = row.group || "Bảng xếp hạng";
    if (!standingsByGroup.has(groupName)) standingsByGroup.set(groupName, []);
    standingsByGroup.get(groupName).push(row);
  });

  return (
    <div className={`space-y-4 ${embedded ? "pt-4 sm:pt-6" : ""}`}>
      {!embedded && (
        <div className="flex flex-col gap-4">
          <Link
            to="/admin/tournaments"
            className="flex w-fit items-center gap-1 text-sm text-muted-foreground hover:text-foreground"
          >
            <ArrowLeft className="size-4" /> Tất cả giải đấu
          </Link>
          <div className="flex flex-col gap-4 lg:flex-row lg:items-start lg:justify-between">
            <div className="subpage-heading-accent flex items-start gap-4">
              <div className="flex size-14 shrink-0 items-center justify-center rounded-xl bg-primary text-primary-foreground shadow-lg shadow-primary/20">
                <Trophy className="size-7" />
              </div>
              <div className="flex flex-col gap-2">
                <div className="flex flex-wrap items-center gap-2">
                  <h2 className="text-2xl font-bold tracking-tight text-balance">{t.name}</h2>
                  <StatusBadge tone={meta.tone}>{meta.label}</StatusBadge>
                </div>
                {t.description && <p className="text-sm text-muted-foreground">{t.description}</p>}
                <div className="flex flex-wrap gap-x-4 gap-y-1 text-sm text-muted-foreground">
                  <span className="flex items-center gap-1">
                    <CalendarDays className="size-4" />
                    {String(t.startDate).slice(0, 10).split("-").reverse().join("/")}
                    {" – "}
                    {String(t.endDate).slice(0, 10).split("-").reverse().join("/")}
                  </span>
                  <span className="flex items-center gap-1">
                    <MapPin className="size-4" />
                    {t.venueName || "Chưa chọn địa điểm"}
                  </span>
                  <span className="flex items-center gap-1">
                    <Users className="size-4" />
                    {t.registeredTeamsCount}/{t.maxTeams} đội · {t.sportName || `Môn #${t.sportId}`}
                    {" · "}
                    {t.bracketType}
                  </span>
                </div>
              </div>
            </div>
            <div className="flex flex-wrap gap-2">
              {(hasPermission("VIEW_MATCHES") || hasPermission("MANAGE_MATCHES")) && (
                <Button
                  variant="outline"
                  nativeButton={false}
                  render={<Link to={`/admin/matches?tournamentId=${tournamentId}`}>Điều hành trận đấu</Link>}
                />
              )}
              {showDelete && (
                <Button
                  variant="destructive"
                  disabled={deleting || Boolean(deleteUnavailable)}
                  aria-describedby={deleteUnavailable ? "tournament-delete-reason" : undefined}
                  onClick={handleDelete}
                >
                  <Trash2 className="size-4" /> {deleting ? "Đang xử lý…" : "Xóa giải đấu"}
                </Button>
              )}
              <Button variant="outline" className="bg-card" onClick={() => loadData().catch(() => {})}>
                <RefreshCw className="mr-1 size-4" />
                Làm mới
              </Button>
              <Button
                onClick={handleGenerateBracket}
                disabled={
                  generating || hasBracket || !canManageTournaments || t.status !== "REGISTRATION_CLOSED"
                }
                className="bg-primary font-semibold text-primary-foreground hover:bg-primary/90"
              >
                <Trophy className="mr-1 size-4" />
                {generating ? "Đang khởi tạo..." : hasBracket ? "Lịch đã được tạo" : "Sinh lịch thi đấu"}
              </Button>
              {showDelete && deleteUnavailable && (
                <p id="tournament-delete-reason" className="basis-full text-xs text-muted-foreground">
                  {deleteUnavailable}
                </p>
              )}
            </div>
          </div>
        </div>
      )}
      {embedded && (hasPermission("VIEW_MATCHES") || canManageMatches) && (
        <div className="flex flex-wrap items-center justify-between gap-3 rounded-xl bg-emerald-950 px-4 py-3 text-emerald-50">
          <div>
            <p className="font-semibold">Sẵn sàng điều hành trận đấu trên sân</p>
            <p className="text-xs text-emerald-100/80">
              Duyệt đội và sắp lịch trận đấu ngay trong trang điều hành.
            </p>
          </div>
          <Button
            variant="secondary"
            nativeButton={false}
            render={<Link to={`/admin/matches?tournamentId=${tournamentId}`}>Điều hành trận đấu ↗</Link>}
          />
        </div>
      )}
      {embedded && (
        <Card className="border-emerald-900/20">
          <CardContent className="space-y-4 p-4 sm:p-6">
            <div className="flex flex-wrap items-start justify-between gap-3">
              <div className="flex items-start gap-3">
                <span className="grid size-12 shrink-0 place-items-center rounded-xl bg-success/10 text-success">
                  <CalendarClock className="size-6" />
                </span>
                <div>
                  <h2 className="text-lg font-bold">Điều chỉnh tiến độ giải</h2>
                  <p className="text-sm text-muted-foreground">
                    Hết ngày thi đấu không tự kết thúc giải. Xử lý các trận còn lại tại đây.
                  </p>
                </div>
              </div>
              <div className="flex flex-wrap gap-2">
                {showDelete && (
                  <Button
                    size="sm"
                    variant="destructive"
                    disabled={deleting || Boolean(deleteUnavailable)}
                    aria-describedby={deleteUnavailable ? "embedded-tournament-delete-reason" : undefined}
                    onClick={handleDelete}
                  >
                    <Trash2 className="size-4" />
                    {deleting ? "Đang xử lý…" : "Xóa giải"}
                  </Button>
                )}
                <Button size="sm" variant="outline" onClick={() => loadData().catch(() => {})}>
                  <RefreshCw className="size-4" />
                  Làm mới
                </Button>
              </div>
            </div>
            <div className="flex flex-wrap gap-2 text-sm">
              <span className="rounded-lg border bg-background px-3 py-2">
                Kết thúc <strong className="ml-1">{vietnamDate(t.endDate)}</strong>
              </span>
              <span className="rounded-lg border bg-background px-3 py-2">
                Chưa bắt đầu <strong className="ml-1">{matchesByStatus.scheduled}</strong>
              </span>
              <span className="rounded-lg border bg-background px-3 py-2">
                Đang đấu <strong className="ml-1">{matchesByStatus.inProgress}</strong>
              </span>
              <span className="rounded-lg border bg-background px-3 py-2">
                Đã hoàn tất <strong className="ml-1">{matchesByStatus.completed}</strong>
              </span>
            </div>
            {t.isRanked && (
              <section className="space-y-3 rounded-xl border bg-card p-4">
                <div>
                  <h3 className="font-semibold text-success">
                    Mùa xếp hạng{rankSeason ? ` · [${rankSeason.seasonNumber}] ${rankSeason.name}` : ""}
                  </h3>
                  <p className="text-sm text-muted-foreground">
                    Mùa dùng để quản lý kết quả và điểm xếp hạng của các giải cùng môn.
                  </p>
                </div>
                {rankSeasonError ? (
                  <p role="alert" className="text-sm text-destructive">
                    {apiError(rankSeasonError)}
                  </p>
                ) : rankSeason ? (
                  <div className="grid gap-3 sm:grid-cols-2">
                    <div>
                      <p className="text-xs text-muted-foreground">Bắt đầu</p>
                      <p className="font-semibold">{vietnamDateTime(rankSeason.startAt)}</p>
                    </div>
                    <div>
                      <p className="text-xs text-muted-foreground">Đóng mùa</p>
                      <p className="font-semibold">{vietnamDateTime(rankSeason.endAt)}</p>
                    </div>
                    <p className="text-xs text-muted-foreground sm:col-span-2">
                      {"Giờ Việt Nam · Ngày kết thúc giải tối đa: "}
                      <strong>{vietnamDate(maxTournamentEndDate(rankSeason.endAt))}</strong>.
                    </p>
                  </div>
                ) : (
                  <p role="status" className="text-sm text-muted-foreground">
                    Không tìm thấy mùa xếp hạng hiện hành cho môn thể thao này.
                  </p>
                )}
              </section>
            )}
            <div className="flex flex-wrap items-center gap-2">
              <Button
                type="button"
                variant="outline"
                disabled={
                  !canManageTournaments ||
                  !["ONGOING", "PAUSED"].includes(t.status) ||
                  (t.isRanked && !rankSeason) ||
                  (!!rankSeason && maxTournamentEndDate(rankSeason.endAt) <= String(t.endDate).slice(0, 10))
                }
                onClick={() => {
                  setExtensionDate(dateAfter(t.endDate));
                  setExtensionError("");
                  setExtensionOpen(true);
                }}
              >
                <CalendarClock className="size-4" />
                Gia hạn giải
              </Button>
              {t.status === "ONGOING" && (
                <Button
                  type="button"
                  variant="outline"
                  disabled={!canManageTournaments || statusBusy}
                  onClick={handleStopOrResume}
                >
                  <Pause className="size-4 text-destructive" />
                  Dừng giải
                </Button>
              )}
              {t.status === "PAUSED" && (
                <Button
                  type="button"
                  variant="outline"
                  disabled={!canManageTournaments || statusBusy}
                  onClick={handleStopOrResume}
                >
                  <Play className="size-4" />
                  Tiếp tục giải
                </Button>
              )}
              {canManageTournaments && t.status === "DRAFT" && (
                <Button
                  type="button"
                  variant="ghost"
                  onClick={() => {
                    setActiveTab("overview");
                    setEditing(true);
                  }}
                >
                  <Pencil className="size-4" />
                  Cập nhật thông tin
                </Button>
              )}
            </div>
            {showDelete && deleteUnavailable && (
              <p id="embedded-tournament-delete-reason" className="text-xs text-muted-foreground">
                {deleteUnavailable}
              </p>
            )}
            <p className="flex items-center gap-2 text-xs text-muted-foreground">
              <CheckCircle2 className="size-4 shrink-0" />
              Giữ nguyên lịch sử đội, trận đấu và điểm xếp hạng.
            </p>
          </CardContent>
        </Card>
      )}
      {t.status === "CANCELLED" && (
        <div
          role="status"
          className="rounded-xl border border-destructive/30 bg-destructive/10 p-4 text-sm text-destructive"
        >
          <strong>Giải đấu đã dừng.</strong> Lịch sử đăng ký, lịch đấu và kết quả đã lưu vẫn được giữ để tra
          cứu.{t.cancellationReason && ` Lý do: ${t.cancellationReason}`}
        </div>
      )}

      <Tabs value={activeTab} onValueChange={setActiveTab} className="gap-4">
        <TabsList
          className={`sticky ${embedded ? "top-0" : "top-[60px] md:top-16"} z-10 grid h-auto !h-auto w-full grid-cols-2 gap-1 border bg-background p-1 md:grid-cols-4`}
        >
          <TabsTrigger value="overview" className="min-h-9 gap-1 whitespace-nowrap px-1 text-xs">
            <Trophy className="size-3.5" />
            Tổng quan
          </TabsTrigger>
          <TabsTrigger value="registrations" className="min-h-9 gap-1 whitespace-nowrap px-1 text-xs">
            <Users className="size-3.5" />
            Đăng ký & duyệt đội
          </TabsTrigger>
          <TabsTrigger value="format" className="min-h-9 gap-1 whitespace-nowrap px-1 text-xs">
            <CalendarDays className="size-3.5" />
            Thể thức & lịch đấu
          </TabsTrigger>
          <TabsTrigger value="results" className="min-h-9 gap-1 whitespace-nowrap px-1 text-xs">
            <CheckCircle2 className="size-3.5" />
            Kết quả & bảng điểm
          </TabsTrigger>
        </TabsList>

        <TabsContent value="overview" className="space-y-4">
          <Card>
            <CardContent className="flex flex-wrap items-start justify-between gap-3 p-5">
              <div>
                <p className="text-xs font-semibold text-muted-foreground">
                  {t.sportName || `Môn #${t.sportId}`}
                </p>
                <h2 className="text-lg font-bold">Thông tin giải đấu</h2>
                {t.description ? (
                  <p className="mt-1 text-sm text-muted-foreground">{t.description}</p>
                ) : (
                  <p className="mt-1 text-sm text-muted-foreground">Chưa có mô tả.</p>
                )}
              </div>
              <StatusBadge tone={meta.tone}>{meta.label}</StatusBadge>
            </CardContent>
          </Card>
          <section className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
            {[
              ["Tổng số đăng ký", t.registeredTeamsCount ?? 0],
              ["Đội đã duyệt / sức chứa", `${t.approvedTeamsCount ?? 0}/${t.maxTeams ?? "—"}`],
              ["Chỗ còn lại", Math.max(0, (t.maxTeams ?? 0) - (t.approvedTeamsCount ?? 0))],
              ["Số trận đã tạo", t.matchesCount ?? 0],
            ].map(([label, value]) => (
              <Card key={label}>
                <CardContent className="space-y-1 p-4">
                  <p className="text-xs text-muted-foreground">{label}</p>
                  <p className="font-mono text-2xl font-bold">{value}</p>
                </CardContent>
              </Card>
            ))}
          </section>
          <div className="grid gap-4 lg:grid-cols-2">
            <Card>
              <CardHeader>
                <CardTitle className="flex items-center gap-2 text-base">
                  <CalendarDays className="size-4" />
                  Lịch trình
                </CardTitle>
              </CardHeader>
              <CardContent className="grid gap-4 sm:grid-cols-2">
                <div>
                  <p className="text-xs text-muted-foreground">Thời gian đăng ký</p>
                  <p className="mt-1 font-medium">
                    {String(t.registrationStart || "")
                      .slice(0, 10)
                      .split("-")
                      .reverse()
                      .join("/") || "—"}
                    {" – "}
                    {String(t.registrationEnd || "")
                      .slice(0, 10)
                      .split("-")
                      .reverse()
                      .join("/") || "—"}
                  </p>
                </div>
                <div>
                  <p className="text-xs text-muted-foreground">Thời gian thi đấu</p>
                  <p className="mt-1 font-medium">
                    {String(t.startDate || "")
                      .slice(0, 10)
                      .split("-")
                      .reverse()
                      .join("/")}
                    {" – "}
                    {String(t.endDate || "")
                      .slice(0, 10)
                      .split("-")
                      .reverse()
                      .join("/")}
                  </p>
                </div>
              </CardContent>
            </Card>
            <Card>
              <CardHeader>
                <CardTitle className="flex items-center gap-2 text-base">
                  <MapPin className="size-4" />
                  Địa điểm
                </CardTitle>
              </CardHeader>
              <CardContent className="space-y-2">
                <div>
                  <p className="text-xs text-muted-foreground">Cơ sở tổ chức</p>
                  <p className="mt-1 font-medium">{t.venueName || "Chưa chọn cơ sở"}</p>
                </div>
                <div>
                  <p className="text-xs text-muted-foreground">Sân mặc định</p>
                  <p className="mt-1 font-medium">{t.defaultCourtName || "Sẽ chọn khi xếp lịch"}</p>
                </div>
              </CardContent>
            </Card>
            <Card>
              <CardHeader>
                <CardTitle className="flex items-center gap-2 text-base">
                  <Users className="size-4" />
                  Sức chứa
                </CardTitle>
              </CardHeader>
              <CardContent className="grid gap-3 sm:grid-cols-3">
                <div>
                  <p className="text-xs text-muted-foreground">Số đội tối đa</p>
                  <p className="mt-1 font-semibold">{t.maxTeams}</p>
                </div>
                <div>
                  <p className="text-xs text-muted-foreground">Vận động viên tối thiểu mỗi đội</p>
                  <p className="mt-1 font-semibold">{t.minPlayersPerTeam ?? "Mặc định"}</p>
                </div>
                <div>
                  <p className="text-xs text-muted-foreground">Vận động viên tối đa mỗi đội</p>
                  <p className="mt-1 font-semibold">{t.maxPlayersPerTeam ?? "Mặc định"}</p>
                </div>
              </CardContent>
            </Card>
            <Card>
              <CardHeader>
                <CardTitle className="flex items-center gap-2 text-base">
                  <Clock className="size-4" />
                  Cấu hình thi đấu
                </CardTitle>
              </CardHeader>
              <CardContent className="grid gap-3 sm:grid-cols-2">
                <div>
                  <p className="text-xs text-muted-foreground">Thời lượng trận đấu</p>
                  <p className="mt-1 font-semibold">{formatMatchDuration(t.matchDurationMinutes)}</p>
                  {canManageTournaments && t.canEditMatchDuration && t.status !== "DRAFT" && (
                    <Button
                      type="button"
                      variant="outline"
                      size="sm"
                      className="mt-2"
                      onClick={() => {
                        setDurationError("");
                        setDurationDraft(String(t.matchDurationMinutes ?? ""));
                      }}
                    >
                      Đổi thời lượng
                    </Button>
                  )}
                </div>
                <div>
                  <p className="text-xs text-muted-foreground">Phân loại</p>
                  <p className="mt-1 font-semibold">{t.isRanked ? "Xếp hạng" : "Phong trào"}</p>
                </div>
                <div>
                  <p className="text-xs text-muted-foreground">Thể thức</p>
                  <p className="mt-1 font-semibold">
                    {t.bracketType === "ROUND_ROBIN" ? "Vòng tròn" : "Loại trực tiếp"}
                  </p>
                </div>
                <div>
                  <p className="text-xs text-muted-foreground">Lệ phí</p>
                  <p className="mt-1 font-semibold">{formatTournamentFee(t.entryFee)}</p>
                </div>
              </CardContent>
            </Card>
          </div>
          {canManageTournaments && t.status === "DRAFT" && (
            <Button onClick={() => setEditing((value) => !value)}>
              <Pencil className="size-4" />
              Sửa cấu hình giải
            </Button>
          )}
          {editing && t.status === "DRAFT" && (
            <TournamentForm
              key={t.id}
              tournament={t}
              onCancel={() => setEditing(false)}
              onSaved={() => {
                setEditing(false);
                loadData().catch(() => {});
              }}
            />
          )}
        </TabsContent>

        <TabsContent value="registrations" className="space-y-4">
          <TournamentRegistrationWorkflow
            key={t.id}
            tournament={t}
            canManage={canManageTournaments}
            onChanged={loadData}
          />
        </TabsContent>

        <TabsContent value="format" className="space-y-4">
          <Card>
            <CardHeader>
              <CardTitle>Cấu hình thể thức theo số đội thực tế</CardTitle>
              <CardDescription>
                Thể thức được xác định từ số đội đã duyệt và cấu hình giải đấu đã lưu.
              </CardDescription>
            </CardHeader>
            <CardContent className="space-y-3">
              <label className="grid max-w-md gap-1.5 text-sm font-medium">
                Cấu hình hiện tại
                <Select2
                  aria-label="Cấu hình thể thức hiện tại"
                  disabled
                  value={String(t.approvedTeamsCount ?? 0)}
                  className="h-10 rounded-lg border border-input bg-background px-3 text-foreground disabled:cursor-default disabled:opacity-100"
                >
                  <option value={String(t.approvedTeamsCount ?? 0)}>
                    {t.approvedTeamsCount ?? 0} đội · {tournamentFormat(t, Number(t.approvedTeamsCount ?? 0))}
                  </option>
                </Select2>
              </label>
              <p className="text-xs text-muted-foreground">
                Cấu hình sẽ được dùng khi khởi tạo cấu trúc giải; đội tham dự được đọc trực tiếp từ danh sách
                đã duyệt.
              </p>
            </CardContent>
          </Card>
          <Card>
            <CardHeader className="flex flex-row flex-wrap items-center justify-between gap-3">
              <div>
                <CardTitle>Khởi tạo cấu trúc giải</CardTitle>
                <CardDescription>
                  Đội, thể thức và cấu trúc đã lưu được đọc trực tiếp từ máy chủ.
                </CardDescription>
              </div>
              <Button variant="outline" onClick={() => loadData().catch(() => {})}>
                <RefreshCw className="size-4" />
                Tải lại sơ đồ
              </Button>
            </CardHeader>
            <CardContent className="space-y-4">
              <div className="flex flex-wrap items-center justify-between gap-3">
                <div>
                  <h3 className="font-semibold">Sơ đồ thi đấu</h3>
                  <p className="text-xs text-muted-foreground">
                    {hasBracket
                      ? "Lịch thi đấu đã được khởi tạo."
                      : "Đóng đăng ký và duyệt đủ đội trước khi khởi tạo."}
                  </p>
                </div>
                {!hasBracket && (
                  <Button
                    onClick={handleGenerateBracket}
                    disabled={
                      generating ||
                      !canManageTournaments ||
                      t.status !== "REGISTRATION_CLOSED" ||
                      Number(t.approvedTeamsCount ?? 0) < 3
                    }
                  >
                    <Trophy className="size-4" />
                    {generating ? "Đang khởi tạo..." : "Khởi tạo cấu trúc giải"}
                  </Button>
                )}
              </div>
              {!hasBracket ? (
                <div className="rounded-xl border border-dashed py-12 text-center text-sm text-muted-foreground">
                  Chưa có cấu trúc thi đấu.
                </div>
              ) : bracketRounds.some((round) => round.groupName) || t.bracketType === "ROUND_ROBIN" ? (
                <RoundRobinSchedule
                  rounds={bracketRounds}
                  venueName={t.venueName}
                  onSelectMatch={openMatchDialog}
                />
              ) : bracketRounds.some((round) => round.matches?.length) ? (
                <Bracket
                  bracketRounds={bracketRounds.filter((round) => !round.groupName)}
                  onSelectMatch={openMatchDialog}
                />
              ) : (
                <p className="rounded-xl border bg-muted/30 p-4 text-sm text-muted-foreground">
                  Cấu trúc giải đã tạo nhưng chưa có trận để hiển thị.
                </p>
              )}
              {t.status === "ONGOING" && (hasPermission("VIEW_MATCHES") || canManageMatches) && (
                <Button
                  nativeButton={false}
                  render={<Link to={`/admin/matches?tournamentId=${tournamentId}`}>Điều hành trận đấu</Link>}
                />
              )}
            </CardContent>
          </Card>
        </TabsContent>

        <TabsContent value="results" className="space-y-5">
          <section className="flex flex-col gap-4 rounded-2xl border bg-gradient-to-r from-primary/10 via-card to-card p-4 sm:flex-row sm:items-center sm:justify-between sm:p-5">
            <div className="flex items-start gap-3">
              <span className="grid size-11 shrink-0 place-items-center rounded-xl bg-primary/10 text-primary">
                <Trophy className="size-5" />
              </span>
              <div>
                <p className="text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                  {t.sportName || `Môn #${t.sportId}`} · {t.name}
                </p>
                <h2 className="mt-1 text-xl font-bold tracking-tight">Vòng đấu, lịch & kết quả</h2>
                <p className="mt-1 text-sm text-muted-foreground">
                  Theo dõi tiến độ thi đấu và thứ hạng các đội.
                </p>
              </div>
            </div>
            <Button
              type="button"
              size="sm"
              variant="outline"
              className="shrink-0 bg-background"
              onClick={() => loadData().catch(() => {})}
            >
              <RefreshCw className="size-4" />
              Tải lại kết quả
            </Button>
          </section>
          <section className="grid grid-cols-2 gap-3 xl:grid-cols-4" aria-label="Tổng quan trận đấu">
            {[
              { label: "Tổng số trận", value: allMatches.length, icon: CalendarDays, tone: "text-primary" },
              {
                label: "Sắp diễn ra",
                value: matchesByStatus.scheduled,
                icon: Clock,
                tone: "text-muted-foreground",
              },
              { label: "Đang thi đấu", value: matchesByStatus.inProgress, icon: Users, tone: "text-warning" },
              {
                label: "Đã hoàn tất",
                value: matchesByStatus.completed,
                icon: CheckCircle2,
                tone: "text-success",
              },
            ].map(({ label, value, icon: Icon, tone }) => (
              <div key={label} className="flex items-center gap-3 rounded-xl border bg-card p-3 sm:p-4">
                <span className={`grid size-9 shrink-0 place-items-center rounded-lg bg-muted/60 ${tone}`}>
                  <Icon className="size-4" />
                </span>
                <div className="min-w-0">
                  <p className="text-xs text-muted-foreground">{label}</p>
                  <p className="text-xl font-bold tabular-nums">{value}</p>
                </div>
              </div>
            ))}
          </section>
          <Card>
            <CardHeader className="flex flex-row items-center justify-between gap-3">
              <div>
                <CardTitle>Đội chính thức</CardTitle>
                <CardDescription>Các đội đã xuất hiện trong cấu trúc thi đấu.</CardDescription>
              </div>
              <span className="shrink-0 rounded-full bg-muted px-3 py-1 text-sm font-semibold">
                {officialTeams.size} đội
              </span>
            </CardHeader>
            <CardContent>
              {officialTeams.size ? (
                <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-3">
                  {[...officialTeams.values()].map((team, index) => (
                    <div
                      key={team.id ?? team.name}
                      className="flex min-w-0 items-center gap-3 rounded-xl border bg-background p-3 transition-colors hover:bg-muted/30"
                    >
                      <span className="grid size-10 shrink-0 place-items-center rounded-full bg-primary/10 text-sm font-bold text-primary">
                        {String(team.name || "?")
                          .slice(0, 2)
                          .toUpperCase()}
                      </span>
                      <div className="min-w-0">
                        <p className="text-xs text-muted-foreground">Đội {index + 1}</p>
                        <p className="truncate font-semibold">{team.name}</p>
                      </div>
                    </div>
                  ))}
                </div>
              ) : (
                <p className="rounded-xl border border-dashed p-6 text-center text-sm text-muted-foreground">
                  Chưa có đội được xác định trong lịch thi đấu.
                </p>
              )}
            </CardContent>
          </Card>
          {standingsByGroup.size > 0 && (
            <Card>
              <CardHeader>
                <CardTitle>Bảng xếp hạng</CardTitle>
                <CardDescription>
                  Thứ hạng và thành tích hiện tại của các đội trong từng bảng.
                </CardDescription>
              </CardHeader>
              <CardContent className="grid gap-4 xl:grid-cols-2">
                {[...standingsByGroup].map(([groupName, rows]) => (
                  <section key={groupName} className="min-w-0 overflow-hidden rounded-xl border">
                    <div className="flex items-center justify-between border-b bg-muted/40 px-4 py-3">
                      <h3 className="font-semibold">{groupName}</h3>
                      <span className="text-xs text-muted-foreground">{rows.length} đội</span>
                    </div>
                    <div className="divide-y">
                      {rows.map((row) => (
                        <div
                          key={row.teamId}
                          className="grid grid-cols-[auto_minmax(0,1fr)_auto] items-center gap-3 px-4 py-3"
                        >
                          <span
                            className={`grid size-8 place-items-center rounded-full text-sm font-bold ${row.rank === 1 ? "bg-primary text-primary-foreground" : "bg-muted text-muted-foreground"}`}
                          >
                            {row.rank}
                          </span>
                          <div className="min-w-0">
                            <p className="truncate font-semibold">{row.teamName}</p>
                            <p className="mt-0.5 text-xs leading-relaxed text-muted-foreground">
                              {row.played} trận · {row.wins}T {row.draws}H {row.losses}B · BT {row.goalsFor}–
                              {row.goalsAgainst} · HS {row.goalDifference}
                              {row.fairPlay != null && ` · Fair play ${row.fairPlay}`}
                              {row.drawLot != null && ` · Bốc thăm ${row.drawLot}`}
                            </p>
                          </div>
                          <div className="text-right">
                            <p className="text-xs text-muted-foreground">Điểm</p>
                            <p className="text-lg font-bold tabular-nums">{row.points}</p>
                          </div>
                        </div>
                      ))}
                    </div>
                  </section>
                ))}
              </CardContent>
            </Card>
          )}
          {bracketRounds.some((round) => !round.groupName) && t.bracketType !== "ROUND_ROBIN" && (
            <Card>
              <CardHeader>
                <CardTitle>Sơ đồ nhánh đấu loại trực tiếp</CardTitle>
                <CardDescription>Bấm vào trận để xem chi tiết hoặc cập nhật kết quả.</CardDescription>
              </CardHeader>
              <CardContent className="p-0">
                <Bracket
                  bracketRounds={bracketRounds.filter((round) => !round.groupName)}
                  onSelectMatch={openMatchDialog}
                />
              </CardContent>
            </Card>
          )}
          <Card>
            <CardHeader>
              <CardTitle>Lịch thi đấu & kết quả</CardTitle>
              <CardDescription>
                Chọn một trận để xem thông tin, xếp sân hoặc cập nhật kết quả.
              </CardDescription>
            </CardHeader>
            <CardContent>
              {allMatches.length === 0 ? (
                <p className="rounded-xl border border-dashed p-8 text-center text-sm text-muted-foreground">
                  Chưa có trận đấu. Vui lòng tạo cấu trúc giải tại tab Thể thức & lịch đấu.
                </p>
              ) : (
                <div className="grid gap-3 xl:grid-cols-2">
                  {allMatches.map((match) => {
                    const scheduledStart = match.scheduledStartAt ? new Date(match.scheduledStartAt) : null;
                    const scheduledEnd = match.scheduledEndAt ? new Date(match.scheduledEndAt) : null;
                    const timeLabel = scheduledStart
                      ? `${vietnamDateTime(scheduledStart)}${scheduledEnd ? ` – ${new Intl.DateTimeFormat("vi-VN", { hour: "2-digit", minute: "2-digit", timeZone: "Asia/Ho_Chi_Minh" }).format(scheduledEnd)}` : ""}`
                      : "Chưa xếp lịch";
                    const courtLabel =
                      match.courtName || (match.courtId ? `Sân #${match.courtId}` : "Chưa xếp sân");
                    const tone =
                      match.status === "COMPLETED"
                        ? "success"
                        : match.status === "IN_PROGRESS"
                          ? "warning"
                          : match.status === "CANCELLED"
                            ? "destructive"
                            : "neutral";
                    const hasScore = match.status === "IN_PROGRESS" || match.status === "COMPLETED";
                    return (
                      <button
                        key={match.id}
                        type="button"
                        onClick={() => openMatchDialog(match)}
                        aria-label={`Quản lý trận ${match.matchNumber}`}
                        className="group w-full rounded-xl border bg-card p-4 text-left transition-all hover:border-primary/40 hover:bg-muted/20 hover:shadow-sm"
                      >
                        <span className="flex flex-wrap items-center justify-between gap-2">
                          <span className="text-xs font-semibold text-muted-foreground">
                            {match.roundName || `Vòng ${match.roundId}`} · Trận {match.matchNumber}
                          </span>
                          <StatusBadge tone={tone}>
                            {matchStates[match.status] || "Chưa xác định"}
                          </StatusBadge>
                        </span>
                        <span className="mt-4 grid grid-cols-[minmax(0,1fr)_auto] items-center gap-x-3 gap-y-2">
                          <span className="truncate font-semibold">{match.team1Name || "Chờ xác định"}</span>
                          <span className="font-mono text-lg font-bold tabular-nums">
                            {hasScore ? (match.team1Score ?? "—") : "—"}
                          </span>
                          <span className="truncate font-semibold">{match.team2Name || "Chờ xác định"}</span>
                          <span className="font-mono text-lg font-bold tabular-nums">
                            {hasScore ? (match.team2Score ?? "—") : "—"}
                          </span>
                        </span>
                        <span className="mt-4 flex flex-wrap gap-x-4 gap-y-2 border-t pt-3 text-xs text-muted-foreground">
                          <span className="flex items-center gap-1">
                            <Clock className="size-3.5" />
                            {timeLabel}
                          </span>
                          <span className="flex items-center gap-1">
                            <MapPin className="size-3.5" />
                            {courtLabel} · Cơ sở: {t.venueName || "Chưa chọn cơ sở"}
                          </span>
                        </span>
                      </button>
                    );
                  })}
                </div>
              )}
            </CardContent>
          </Card>
        </TabsContent>
      </Tabs>

      <Dialog
        open={!!selectedMatch}
        onOpenChange={(open) => {
          if (!open && !schedSaving && !matchBusy) setSelectedMatch(null);
        }}
      >
        <DialogContent className="sm:max-w-3xl" showCloseButton={!schedSaving && !matchBusy}>
          <DialogTitle>Quản lý trận #{selectedMatch?.id}</DialogTitle>
          <DialogDescription>
            {selectedMatch?.team1Name || "Đội 1"} và {selectedMatch?.team2Name || "Đội 2"}. Trạng thái và điều
            kiện thi đấu được đọc lại từ máy chủ.
          </DialogDescription>
          {selectedMatch && (
            <>
              <fieldset
                disabled={
                  schedSaving || matchBusy || !canManageMatches || selectedMatch.status !== "SCHEDULED"
                }
                className="space-y-3 rounded-lg border p-3"
              >
                <legend className="font-semibold">Xếp lịch cho trận chưa bắt đầu</legend>
                <label className="block space-y-1">
                  <span>Sân thi đấu</span>
                  <Select2
                    className="h-10 w-full rounded-lg border bg-background px-3"
                    value={schedCourtId}
                    onChange={(e) => setSchedCourtId(e.target.value)}
                    disabled={courts.length === 0}
                  >
                    <option value="">Chọn sân</option>
                    {courts.map((c) => (
                      <option key={c.id} value={c.id}>
                        {c.name}
                      </option>
                    ))}
                  </Select2>
                </label>
                {courts.length === 0 && (
                  <p className="text-sm text-muted-foreground">
                    {tournament.venueId
                      ? "Không có sân để chọn tại cơ sở của giải đấu."
                      : "Giải đấu chưa chọn cơ sở."}
                  </p>
                )}
                <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
                  <label>
                    <span>Ngày thi đấu</span>
                    <input
                      className="h-10 w-full rounded-lg border bg-background px-2"
                      type="date"
                      value={schedDate}
                      onChange={(e) => setSchedDate(e.target.value)}
                    />
                  </label>
                  <label>
                    <span>Bắt đầu</span>
                    <input
                      className="h-10 w-full rounded-lg border bg-background px-2"
                      type="time"
                      value={schedStartTime}
                      onChange={(e) => setSchedStartTime(e.target.value)}
                    />
                  </label>
                  <label>
                    <span>Kết thúc (tự tính)</span>
                    <input
                      className="h-10 w-full rounded-lg border bg-muted px-2"
                      type="time"
                      value={schedEndTime}
                      readOnly
                    />
                  </label>
                </div>
                <p className="text-sm text-muted-foreground">
                  Thời lượng của giải: {formatMatchDuration(t.matchDurationMinutes)}.
                </p>
                {isMatchDuration(t.matchDurationMinutes) && schedStartTime && !schedEndTime && (
                  <p className="text-sm text-destructive">
                    Chọn giờ bắt đầu để trận kết thúc trong cùng ngày.
                  </p>
                )}
                <Button
                  disabled={
                    schedSaving ||
                    matchBusy ||
                    !schedDate ||
                    !schedEndTime ||
                    !courts.some((court) => String(court.id) === schedCourtId) ||
                    !canManageMatches ||
                    selectedMatch.status !== "SCHEDULED"
                  }
                  onClick={handleSaveSchedule}
                >
                  Xác nhận xếp lịch sân
                </Button>
              </fieldset>
              <TournamentMatchWorkflow
                key={selectedMatch.id}
                matchId={selectedMatch.id}
                team1Name={selectedMatch.team1Name}
                team2Name={selectedMatch.team2Name}
                canManage={canManageMatches}
                externalBusy={schedSaving}
                onBusy={setMatchBusy}
                onChanged={loadData}
              />
            </>
          )}
        </DialogContent>
      </Dialog>
      <Dialog
        open={durationDraft !== null}
        onOpenChange={(open) => {
          if (!open && !durationBusy) setDurationDraft(null);
        }}
      >
        <DialogContent className="sm:max-w-md" showCloseButton={!durationBusy}>
          <DialogTitle>Đổi thời lượng trận đấu</DialogTitle>
          <DialogDescription>
            Thời lượng này được dùng để tính giờ kết thúc khi xếp lịch cho giải.
          </DialogDescription>
          <form onSubmit={handleUpdateDuration} className="space-y-4">
            <label className="grid gap-1.5 text-sm font-medium">
              Thời lượng (phút)
              <input
                type="number"
                required
                min={1}
                max={1440}
                value={durationDraft ?? ""}
                disabled={durationBusy}
                onChange={(event) => setDurationDraft(event.target.value)}
                className="h-10 rounded-lg border border-input bg-background px-3"
              />
            </label>
            {durationError && (
              <p role="alert" className="text-sm text-destructive">
                {durationError}
              </p>
            )}
            <DialogFooter>
              <Button
                type="button"
                variant="outline"
                disabled={durationBusy}
                onClick={() => setDurationDraft(null)}
              >
                Hủy
              </Button>
              <Button type="submit" disabled={durationBusy || !isMatchDuration(durationDraft)}>
                Lưu thời lượng
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
      <Dialog
        open={extensionOpen}
        onOpenChange={(open) => {
          if (!open && !extensionBusy) setExtensionOpen(false);
        }}
      >
        <DialogContent className="sm:max-w-md" showCloseButton={!extensionBusy}>
          <DialogTitle>Gia hạn giải đấu</DialogTitle>
          <DialogDescription>
            Chọn ngày kết thúc mới. Lịch sử đội, trận đấu và điểm xếp hạng hiện có sẽ được giữ nguyên.
          </DialogDescription>
          <form onSubmit={handleExtendTournament} className="space-y-4">
            <label className="grid gap-1.5 text-sm font-medium">
              Ngày kết thúc mới
              <input
                type="date"
                required
                min={dateAfter(tournament.endDate)}
                max={rankSeason?.endAt ? maxTournamentEndDate(rankSeason.endAt) : undefined}
                value={extensionDate}
                onChange={(event) => {
                  setExtensionDate(event.target.value);
                  setExtensionError("");
                }}
                className="h-10 rounded-lg border border-input bg-background px-3"
              />
            </label>
            {rankSeason?.endAt && (
              <p className="text-xs text-muted-foreground">
                Tối đa đến {vietnamDate(maxTournamentEndDate(rankSeason.endAt))} theo thời hạn mùa xếp hạng.
              </p>
            )}
            {extensionError && (
              <p
                role="alert"
                className="rounded-lg border border-destructive/30 bg-destructive/5 p-3 text-sm text-destructive"
              >
                {extensionError}
              </p>
            )}
            <DialogFooter>
              <Button
                type="button"
                variant="outline"
                disabled={extensionBusy}
                onClick={() => setExtensionOpen(false)}
              >
                Hủy
              </Button>
              <Button type="submit" disabled={extensionBusy}>
                {extensionBusy ? "Đang gia hạn…" : "Xác nhận gia hạn"}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
    </div>
  );
}
