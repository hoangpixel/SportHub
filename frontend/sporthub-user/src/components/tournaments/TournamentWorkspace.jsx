import { Select2 } from '@/components/ui/select2';
import { useEffect, useRef, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { showConfirmAlert } from '@/services/toast';
import { Trophy, CalendarDays, MapPin, Users, Clock, ChevronRight, ArrowLeft } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { RemoteState, selectClass, useRemote } from '@/components/shared/venue-api';
import { PublicListPagination, usePublicListPage } from '@/components/shared/public-list-pagination';
import { tournamentService as api } from '@/services/tournamentService';
import { getTournamentBracket, apiError } from '@/services/venueService';
import { getAuthClaims } from '@/services/authz';
import {
  formatMatchDuration,
  formatTournamentFee,
  registrationIsOpen,
  registrationStates,
  tournamentImageUrl,
  tournamentStates,
} from '@/services/tournament-workflow';
import { Bracket } from '@/admin/components/tournaments/bracket';
import { ChampionCelebration } from './ChampionCelebration';

const day = (value) => value?.slice(0, 10) || "Chưa cấu hình";
const registrationTone = {
  PENDING: "border-warning/30 bg-warning/10 text-warning-text",
  APPROVED: "border-primary/30 bg-primary/10 text-primary",
  REJECTED: "border-destructive/30 bg-destructive/10 text-destructive",
};
async function loadTournament(id) {
  const [tournament, approved] = await Promise.all([api.details(id), api.approvedTeams(id)]);
  return { tournament, approved };
}

function RegistrationCounts({ tournament }) {
  return (
    <p className="flex items-center gap-2 text-sm">
      <Users size={16} />
      {tournament.registeredTeamsCount} hồ sơ · {tournament.approvedTeamsCount}/{tournament.maxTeams} đội đã
      duyệt · {Math.max(0, tournament.maxTeams - tournament.approvedTeamsCount)} chỗ còn lại
    </p>
  );
}

function ApprovedTeamLogo({ name, logoDisplayUrl }) {
  const [failedUrl, setFailedUrl] = useState(null);
  return (
    <div className="grid size-14 place-items-center overflow-hidden rounded-full bg-muted/40">
      {logoDisplayUrl && failedUrl !== logoDisplayUrl ? (
        <img
          src={logoDisplayUrl}
          alt={`Logo ${name}`}
          referrerPolicy="no-referrer"
          className="size-full object-cover"
          onError={() => setFailedUrl(logoDisplayUrl)}
        />
      ) : (
        <span className="font-bold text-primary">{name.slice(0, 2).toUpperCase()}</span>
      )}
    </div>
  );
}

function MyRegistrations({ tournament, refresh }) {
  const id = tournament.id;
  const resource = useRemote(async () => {
    const [summaries, teams] = await Promise.all([api.registrations(id), api.eligibleTeams(id)]);
    const registrations = await Promise.all(
      summaries.map(async (row) => ({
        ...row,
        ...(await api.registration(id, row.id)),
      }))
    );
    return { teams, registrations };
  }, [id]);
  const [draft, setDraft] = useState(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [message, setMessage] = useState("");
  const writing = useRef(false);

  const { teams = [], registrations = [] } = resource.data ?? {};
  const selectable = teams.filter((team) => !registrations.some((row) => row.teamId === team.id));
  const selected = teams.find((team) => team.id === draft?.teamId);
  const open = registrationIsOpen(tournament);
  const members = Array.isArray(selected?.members) ? selected.members : null;
  const chosen = members?.filter((member) => draft.userIds.includes(member.userId)) ?? [];

  function selectMember(userId, checked) {
    setDraft((current) => ({
      ...current,
      userIds: checked
        ? [...new Set([...current.userIds, userId])]
        : current.userIds.filter((id) => id !== userId),
    }));
  }

  async function save(event) {
    event.preventDefault();
    if (writing.current || !open || resource.loading || !selected || !chosen.length || chosen.length > 100)
      return;
    const ids = chosen.map((member) => member.userId);
    writing.current = true;
    setBusy(true);
    setError("");
    setMessage("");
    try {
      if (draft.registrationId) await api.nominate(id, draft.registrationId, ids);
      else await api.register(id, selected.id, ids);
      setMessage(draft.registrationId ? "Đã cập nhật đề cử." : "Đã gửi hồ sơ đăng ký.");
      setDraft(null);
      resource.reload();
      refresh();
    } catch (failure) {
      setError(apiError(failure));
      if (failure.response?.status === 403 || failure.response?.status === 409 || !failure.response) {
        setDraft(null);
        resource.reload();
        refresh();
      }
    } finally {
      writing.current = false;
      setBusy(false);
    }
  }

  async function withdraw(row) {
    if (writing.current || resource.loading || !open) return;
    writing.current = true;
    setBusy(true);
    try {
      const confirmed = await showConfirmAlert(
        "Hủy đăng ký giải đấu?",
        `Hồ sơ của đội ${row.teamName} sẽ được rút. Đội có thể đăng ký lại khi giải còn mở đăng ký.`,
        { confirmButtonText: "Hủy đăng ký", cancelButtonText: "Giữ hồ sơ", focusCancel: true, heightAuto: false }
      );
      if (!confirmed) return;
      setError("");
      setMessage("");
      await api.withdraw(id, row.id);
      setMessage("Đã hủy đăng ký.");
      if (draft?.registrationId === row.id) setDraft(null);
      resource.reload();
      refresh();
    } catch (failure) {
      setError(apiError(failure));
      resource.reload();
      refresh();
    } finally {
      writing.current = false;
      setBusy(false);
    }
  }

  return (
    <Card>
      <CardContent className="space-y-4 p-5">
        <h2 className="text-lg font-semibold">{open ? "Đăng ký đội tham gia" : "Hồ sơ đăng ký của bạn"}</h2>
        {open && <p>Đang mở đăng ký</p>}
        {open && tournament.isRanked && (
          <p className="text-sm text-muted-foreground">
            Người chơi mới có thể đăng ký giải Elo. Rank được khởi tạo khi người chơi bắt đầu trận Ranked đầu
            tiên trong mùa đang hoạt động.
          </p>
        )}
        <RemoteState resource={resource} />
        {error && (
          <p role="alert" className="text-destructive">
            {error}
          </p>
        )}
        {message && <p role="status">{message}</p>}
        {resource.data && (
          <>
            {open && (
              <form onSubmit={save} className="space-y-3">
                <label className="grid gap-1 text-sm">
                  Đội bạn đại diện
                  <Select2
                    className={selectClass}
                    disabled={busy || !!draft?.registrationId}
                    value={selected?.id ?? ""}
                    onChange={(event) =>
                      setDraft(
                        event.target.value ? { teamId: Number(event.target.value), userIds: [] } : null
                      )
                    }
                  >
                    <option value="">Chọn đội</option>
                    {(draft?.registrationId && selected ? [selected] : selectable).map((team) => (
                      <option key={team.id} value={team.id}>
                        {team.name}
                        {team.representativeRole === "OWNER"
                          ? " · Chủ đội"
                          : team.representativeRole === "CAPTAIN"
                            ? " · Đội trưởng"
                            : ""}
                      </option>
                    ))}
                  </Select2>
                </label>
                {!selectable.length && !draft?.registrationId && (
                  <p>Không còn đội đủ điều kiện chưa đăng ký.</p>
                )}
                {selected && !members && (
                  <div role="alert" className="space-y-2">
                    <p>
                      API chưa trả danh sách thành viên cho đội này. Hãy thử tải lại. Nếu lỗi tiếp diễn, kiểm
                      tra phiên bản backend đang chạy.
                    </p>
                    <Button type="button" variant="outline" disabled={busy} onClick={resource.reload}>
                      Tải lại danh sách thành viên
                    </Button>
                  </div>
                )}
                {members && (
                  <fieldset disabled={busy} className="space-y-2 rounded-lg border p-3">
                    <legend className="font-medium">Thành viên đề cử ({chosen.length})</legend>
                    {members.map((member) => (
                      <label key={member.userId} className="flex items-center gap-2 text-sm">
                        <input
                          type="checkbox"
                          checked={draft.userIds.includes(member.userId)}
                          onChange={(event) => selectMember(member.userId, event.target.checked)}
                        />
                        {member.name}
                        {member.teamRole === "OWNER"
                          ? " · Chủ đội"
                          : member.teamRole === "CAPTAIN"
                            ? " · Đội trưởng"
                            : ""}
                      </label>
                    ))}
                    {!members.length && <p>Đội chưa có thành viên đang hoạt động.</p>}
                    {chosen.length > 100 && <p role="alert">Chọn tối đa 100 thành viên.</p>}
                  </fieldset>
                )}
                {selected && (
                  <div className="flex gap-2">
                    <Button type="submit" disabled={busy || !chosen.length || chosen.length > 100}>
                      {draft.registrationId ? "Lưu đề cử" : "Gửi đăng ký"}
                    </Button>
                    <Button type="button" variant="outline" disabled={busy} onClick={() => setDraft(null)}>
                      Hủy thao tác
                    </Button>
                  </div>
                )}
              </form>
            )}
            <h3 className="font-semibold">Hồ sơ đội của bạn</h3>
            {!registrations.length && <p>Chưa có hồ sơ đăng ký.</p>}
            <ul className="space-y-2">
              {registrations.map((row) => (
                <li key={row.id} className="space-y-2 rounded-lg border p-3">
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <p className="font-semibold">{row.teamName}</p>
                    <span
                      className={`inline-flex items-center gap-1.5 rounded-full border px-2.5 py-1 text-xs font-bold ${registrationTone[row.status] ?? "bg-muted text-muted-foreground"}`}
                    >
                      <span aria-hidden="true" className="size-1.5 rounded-full bg-current" />
                      {registrationStates[row.status] || row.status}
                    </span>
                  </div>
                  {row.registeredAt && (
                    <p className="text-sm text-muted-foreground">Ngày gửi {day(row.registeredAt)}</p>
                  )}
                  <p className="text-sm">
                    {row.status === "APPROVED" ? "Đội hình đã khóa" : "Danh sách đề cử"}
                    {" · "}
                    {row.nominees?.map((member) => member.name).join(", ") || "Chưa có thành viên"}
                  </p>
                  {row.status === "REJECTED" && (
                    <p className="text-sm">
                      Mỗi đội có một hồ sơ cho mỗi giải. Hồ sơ bị từ chối được lưu để tra cứu và không thể gửi
                      lại trong demo.
                    </p>
                  )}
                  {row.status === "PENDING" && open && teams.some((team) => team.id === row.teamId) && (
                    <div className="flex flex-wrap gap-2">
                    <Button
                      type="button"
                      size="sm"
                      variant="outline"
                      disabled={busy}
                      onClick={() => {
                        setDraft({
                          teamId: row.teamId,
                          registrationId: row.id,
                          userIds: row.nominatedUserIds ?? [],
                        });
                        setError("");
                        setMessage("");
                      }}
                    >
                      Sửa đề cử
                    </Button>
                    <Button
                      type="button"
                      size="sm"
                      variant="outline"
                      disabled={busy || resource.loading}
                      onClick={() => withdraw(row)}
                    >
                      Hủy đăng ký
                    </Button>
                    </div>
                  )}
                </li>
              ))}
            </ul>
          </>
        )}
      </CardContent>
    </Card>
  );
}

const actionClass = "rounded-full bg-foreground font-bold text-background hover:bg-foreground/90";
const coverImage = "/images/venue-badminton.png";
const statusLabel = (status) =>
  ({ ONGOING: "Đang diễn ra", COMPLETED: "Đã kết thúc", UPCOMING: "Sắp diễn ra" })[status] ??
  tournamentStates[status] ??
  status;
const statusBadgeTone = {
  REGISTRATION_CLOSED: "border-warning/30 bg-warning/10 text-warning-text",
  COMPLETED: "border-primary/30 bg-primary/10 text-primary",
  ONGOING: "border-info/30 bg-info/10 text-info",
  REGISTRATION_OPEN: "border-info/30 bg-info/10 text-info",
  PAUSED: "border-warning/30 bg-warning/10 text-warning-text",
  CANCELLED: "border-destructive/30 bg-destructive/10 text-destructive",
};
const displayDate = (value) => (value ? day(value).split("-").reverse().join("/") : "Chưa cấu hình");
const dates = (t) => displayDate(t.startDate) + " – " + displayDate(t.endDate);
const venue = (t) => t.venueName || "Chưa chọn địa điểm";

function Cover({ tournament, hero = false }) {
  const imageUrl = tournamentImageUrl(tournament);
  const [failedUrl, setFailedUrl] = useState(null);
  const src = imageUrl && failedUrl !== imageUrl ? imageUrl : coverImage;
  return (
    <div
      className={
        hero
          ? "relative aspect-video overflow-hidden rounded-3xl bg-muted"
          : "relative aspect-[16/10] overflow-hidden bg-muted"
      }
    >
      <img
        src={src}
        alt=""
        loading={hero ? "eager" : "lazy"}
        className="size-full object-cover"
        onError={src === coverImage ? undefined : () => setFailedUrl(imageUrl)}
      />
      {hero ? (
        <div className="absolute inset-x-0 bottom-0 bg-gradient-to-t from-black/85 to-transparent px-5 pb-5 pt-14 text-white sm:px-7 sm:pb-7">
          <p className="font-serif text-xl italic sm:text-3xl">Play Move Belong</p>
          <p className="mt-1 font-bold sm:text-xl">Chinh phục đỉnh cao phong trào</p>
        </div>
      ) : (
        <span className="absolute right-3 top-3 rounded-full bg-black/80 px-3 py-1 text-xs font-bold text-white">
          {statusLabel(tournament.status)}
        </span>
      )}
    </div>
  );
}

function matchResult(match) {
  if (match.status === "CANCELLED") return "Đã hủy";
  if (match.status === "COMPLETED" && match.team1Score != null && match.team2Score != null)
    return match.team1Score + " : " + match.team2Score;
  return "Chưa có kết quả";
}

function pendingKnockout(groups, tournament) {
  const final = {
    id: "final",
    status: "WAITING",
    team1Name: "Thắng bán kết 1",
    team2Name: "Thắng bán kết 2",
  };
  if (groups.length === 2) {
    const [a, b] = groups.map((round) => round.groupName.replace(/^Group /, "Bảng "));
    return [
      {
        id: "semi",
        roundNumber: 1,
        name: "Bán kết",
        matches: [
          {
            id: "semi-1",
            matchNumber: 1,
            status: "WAITING",
            nextMatchId: final.id,
            nextMatchSlot: "TEAM1",
            team1Name: "Nhất " + a,
            team2Name: "Nhì " + b,
          },
          {
            id: "semi-2",
            matchNumber: 2,
            status: "WAITING",
            nextMatchId: final.id,
            nextMatchSlot: "TEAM2",
            team1Name: "Nhất " + b,
            team2Name: "Nhì " + a,
          },
        ],
      },
      {
        id: "final-round",
        roundNumber: 2,
        name: "Chung kết",
        matches: [
          final,
          {
            id: "third-place",
            status: "WAITING",
            isThirdPlace: true,
            team1Name: "Thua bán kết 1",
            team2Name: "Thua bán kết 2",
          },
        ],
      },
    ];
  }
  if (groups.length === 1 && tournament.options?.hasFinal && [3, 5].includes(tournament.approvedTeamsCount))
    return [
      {
        id: "final-round",
        roundNumber: 1,
        name: "Chung kết",
        matches: [{ ...final, team1Name: "Hạng nhất", team2Name: "Hạng nhì" }],
      },
    ];
  return [];
}

function TournamentBracketView({ tournament, viewerKey, onBack }) {
  const heading = useRef(null);
  useEffect(() => {
    heading.current?.focus();
    heading.current?.scrollIntoView?.({ block: "start" });
  }, []);
  const resource = useRemote(() => getTournamentBracket(tournament.id), [tournament.id]);
  const rounds = resource.data ?? [];
  const groups = rounds.filter((round) => round.groupName);
  const knockout = rounds.filter((round) => !round.groupName);
  const hasKnockout = tournament.bracketType !== "ROUND_ROBIN" && knockout.length > 0;
  const final =
    hasKnockout && tournament.status !== "CANCELLED"
      ? knockout.find((round) => round.name?.trim().toLowerCase() === "chung kết")?.matches?.[0]
      : null;
  const winnerSide =
    final?.status === "COMPLETED" && final.winnerTeamId
      ? final.winnerTeamId === final.team1Id
        ? 1
        : final.winnerTeamId === final.team2Id
          ? 2
          : null
      : null;
  const championName = winnerSide ? final[`team${winnerSide}Name`] : null;
  const preview =
    !hasKnockout && tournament.status !== "CANCELLED" ? pendingKnockout(groups, tournament) : [];
  return (
    <section className="min-w-0 space-y-7">
      <div className="flex flex-wrap items-center justify-between gap-4">
        <div>
          <p className="inline-flex rounded-full border bg-card px-3 py-1 text-xs font-semibold uppercase text-muted-foreground">
            Vòng đấu, lịch &amp; kết quả
          </p>
          <h2
            ref={heading}
            tabIndex={-1}
            className="mt-2 scroll-mt-32 text-3xl font-extrabold tracking-tight"
          >
            {tournament.name}
          </h2>
        </div>
        <div className="ml-auto flex flex-wrap items-center justify-end gap-2">
          {championName && (
            <ChampionCelebration
              key={`${viewerKey}:${tournament.id}:${final.id}:${final.winnerTeamId}`}
              viewerKey={viewerKey}
              tournamentId={tournament.id}
              finalId={final.id}
              teamId={final.winnerTeamId}
              name={championName}
              logoUrl={final[`team${winnerSide}LogoUrl`]}
            />
          )}
          <Button variant="outline" className="rounded-full" onClick={onBack}>
            <ArrowLeft className="size-4" /> Chi tiết giải
          </Button>
        </div>
      </div>
      <RemoteState resource={resource} />
      {(hasKnockout || preview.length > 0) && (
        <section className="min-w-0 overflow-hidden rounded-3xl border bg-card">
          <h3 className="flex items-center gap-2 border-b bg-muted/35 px-5 py-5 font-semibold">
            <Trophy className="size-5 text-warning-text" /> Sơ đồ nhánh đấu loại trực tiếp
          </h3>
          {!!preview.length && (
            <p className="px-5 pt-4 text-sm text-muted-foreground">
              Vị trí dự kiến. Đội đi tiếp sẽ được xác định sau khi vòng bảng hoàn tất.
            </p>
          )}
          <Bracket bracketRounds={hasKnockout ? knockout : preview} />
        </section>
      )}
      {resource.data && !rounds.length && (
        <p className="rounded-3xl border bg-card p-6 text-muted-foreground">Chưa có lịch thi đấu.</p>
      )}
      {!!groups.length && (
        <section className="min-w-0 overflow-hidden rounded-3xl border bg-card">
          <h3 className="flex items-center gap-2 border-b bg-muted/35 px-5 py-5 font-semibold">
            <Trophy className="size-5 text-warning-text" /> Sơ đồ vòng bảng
          </h3>
          <div className="grid gap-4 p-5 sm:grid-cols-2 lg:grid-cols-[repeat(auto-fit,minmax(240px,1fr))]">
            {groups.map((group) => (
              <div key={group.id} className="min-w-0 space-y-3 rounded-2xl border bg-muted/25 p-4">
                <h4 className="font-semibold">{group.groupName.replace(/^Group /, "Bảng ")}</h4>
                {(group.matches ?? []).map((match) => (
                  <div key={match.id} className="rounded-xl border bg-card p-3 text-sm">
                    <p className="break-words font-medium">
                      {match.team1Name || "Chờ xác định"} – {match.team2Name || "Chờ xác định"}
                    </p>
                    <p className="text-muted-foreground">{matchResult(match)}</p>
                  </div>
                ))}
              </div>
            ))}
          </div>
        </section>
      )}
      {!!rounds.length && (
        <section className="rounded-3xl border bg-card p-5 sm:p-7">
          <h3 className="mb-4 font-semibold">Lịch và kết quả thi đấu</h3>
          <div className="divide-y">
            {rounds.flatMap((round) =>
              (round.matches ?? []).map((match) => (
                <article key={match.id} className="grid gap-1 py-3 text-sm sm:grid-cols-3">
                  <span className="text-muted-foreground">{round.name}</span>
                  <span className="font-medium">
                    {match.team1Name || "Chờ xác định"} – {match.team2Name || "Chờ xác định"}
                  </span>
                  <span className="text-muted-foreground">
                    {matchResult(match)}
                    {" · "}
                    {match.scheduledStartAt
                      ? new Date(match.scheduledStartAt).toLocaleString("vi-VN")
                      : "Chưa xếp lịch"}
                    {match.courtName && " · " + match.courtName}
                  </span>
                </article>
              ))
            )}
          </div>
        </section>
      )}
    </section>
  );
}

function TournamentDetails({ id }) {
  const claims = getAuthClaims();
  const [view, setView] = useState("detail");
  const [error, setError] = useState("");
  const resource = useRemote(() => loadTournament(id), [id]);
  const [current, setCurrent] = useState(null);
  const data = current ?? resource.data;

  async function refresh() {
    setError("");
    try {
      setCurrent(await loadTournament(id));
    } catch (failure) {
      setError(apiError(failure));
    }
  }

  const t = data?.tournament;
  if (!t) return <RemoteState resource={resource} />;
  const occupancy = t.maxTeams > 0 ? Math.min(100, (t.approvedTeamsCount / t.maxTeams) * 100) : 0;
  const registrationOpen = registrationIsOpen(t);
  const completed = t.status === "COMPLETED";
  const resultsLabel = completed ? "Xem kết quả" : "Xem lịch thi đấu";
  const format =
    { SINGLE_ELIMINATION: "Loại trực tiếp", ROUND_ROBIN: "Vòng tròn" }[t.bracketType] ?? t.bracketType;

  return (
    <>
      {view === "bracket" && (
        <TournamentBracketView
          tournament={t}
          viewerKey={claims.userId == null ? "guest" : `user-${claims.userId}`}
          onBack={() => setView("detail")}
        />
      )}
      <div hidden={view === "bracket"} className="space-y-8">
        <nav
          aria-label="Đường dẫn"
          className="flex flex-wrap items-center gap-2 text-sm text-muted-foreground"
        >
          <Link className="hover:text-foreground" to="/tournaments">
            Giải đấu
          </Link>
          <ChevronRight className="size-4" />
          <span className="font-medium text-foreground">{t.name}</span>
        </nav>
        {error && (
          <div role="alert" className="space-y-2">
            <p>{error}</p>
            <Button variant="outline" onClick={refresh}>
              Đọc lại thông tin giải
            </Button>
          </div>
        )}
        {t.cancellationReason && (
          <p className="rounded-2xl border bg-card p-4">Lý do hủy giải: {t.cancellationReason}</p>
        )}
        <div className="flex flex-wrap items-center justify-between gap-4">
          <div>
            <h2 className="text-3xl font-extrabold tracking-tight sm:text-4xl">{t.name}</h2>
            <div className="mt-2 flex flex-wrap gap-2 text-sm">
              <span className="inline-flex items-center gap-1.5 rounded-full border bg-muted/60 px-3 py-1">
                <Trophy className="size-4 text-warning-text" />
                {t.sportName}
              </span>
              <span
                className={`inline-flex items-center gap-1.5 rounded-full border px-3 py-1 font-semibold ${statusBadgeTone[t.status] ?? "bg-muted text-foreground"}`}
              >
                <span aria-hidden="true" className="size-1.5 rounded-full bg-current" />
                {statusLabel(t.status)}
              </span>
            </div>
          </div>
          <div className="flex flex-wrap gap-2">
            <Button
              variant={registrationOpen ? "outline" : "default"}
              className="h-11 rounded-full px-5 font-bold"
              onClick={() => setView("bracket")}
            >
              {registrationOpen ? "Sơ đồ nhánh đấu" : resultsLabel}
            </Button>
            {registrationOpen ? (
              <a
                href="#dang-ky-doi"
                className={actionClass + " inline-flex h-11 items-center gap-2 px-5 text-sm"}
              >
                <Trophy className="size-4" /> Đăng ký đội
              </a>
            ) : (
              <a
                href="#doi-da-duyet"
                className="inline-flex h-11 items-center gap-2 rounded-full border px-5 text-sm font-semibold hover:bg-muted"
              >
                <Users className="size-4" /> Đội tham dự
              </a>
            )}
          </div>
        </div>
        <div className="grid items-start gap-7 lg:grid-cols-3">
          <div className="min-w-0 space-y-6 lg:col-span-2">
            <Cover tournament={t} hero />
            <div className="flex flex-wrap gap-6 border-b text-sm font-bold">
              <span className="border-b-2 border-foreground pb-3">Giới thiệu giải đấu</span>
              <button
                type="button"
                className="pb-3 text-muted-foreground hover:text-foreground"
                onClick={() => setView("bracket")}
              >
                Vòng đấu, lịch &amp; kết quả
              </button>
            </div>
            {t.description && (
              <p className="whitespace-pre-line text-sm leading-relaxed text-muted-foreground">
                {t.description}
              </p>
            )}
            <dl className="grid gap-4 rounded-2xl border bg-muted/40 p-4 text-sm sm:grid-cols-3">
              <div>
                <dt className="font-semibold">Thể thức</dt>
                <dd>{format || "Chưa cấu hình"}</dd>
              </div>
              <div>
                <dt className="font-semibold">Địa điểm</dt>
                <dd>{venue(t)}</dd>
              </div>
              <div>
                <dt className="font-semibold">Thời lượng trận</dt>
                <dd>{formatMatchDuration(t.matchDurationMinutes)}</dd>
              </div>
            </dl>
          </div>
          <aside className="space-y-6 rounded-3xl border bg-card p-6 shadow-xs">
            {!registrationOpen && (
              <p
                className={`rounded-xl border px-4 py-3 text-center text-sm font-semibold ${statusBadgeTone[t.status] ?? "bg-muted text-foreground"}`}
              >
                {completed
                  ? "Giải đấu đã kết thúc"
                  : t.status === "REGISTRATION_OPEN"
                    ? "Hiện không nhận đăng ký"
                    : statusLabel(t.status)}
              </p>
            )}
            <div className={registrationOpen ? undefined : "text-center"}>
              <p className="text-sm text-muted-foreground">Số đội đã duyệt</p>
              <p className="font-mono text-2xl font-extrabold">
                {t.approvedTeamsCount} / {t.maxTeams} đội
              </p>
              {registrationOpen && (
                <div className="mt-3 h-1.5 overflow-hidden rounded-full bg-muted" aria-hidden="true">
                  <div className="h-full rounded-full bg-foreground" style={{ width: occupancy + "%" }} />
                </div>
              )}
              <p className="mt-2 text-xs text-muted-foreground">
                {registrationOpen
                  ? `${t.registeredTeamsCount} hồ sơ · ${t.approvedTeamsCount}/${t.maxTeams} đội đã duyệt · ${Math.max(0, t.maxTeams - t.approvedTeamsCount)} chỗ còn lại`
                  : `${t.registeredTeamsCount} hồ sơ đã nhận`}
              </p>
            </div>
            {registrationOpen && (
              <div className="border-t pt-5">
                <p className="text-sm text-muted-foreground">Lệ phí đăng ký</p>
                <p className="font-mono text-2xl font-extrabold">{formatTournamentFee(t.entryFee)}</p>
              </div>
            )}
            {registrationOpen && (
              <a
                href="#dang-ky-doi"
                className={actionClass + " flex h-11 items-center justify-center text-sm"}
              >
                Đăng ký đội
              </a>
            )}
            <div className="space-y-2 border-t pt-5 text-sm">
              <p className="flex gap-2">
                <CalendarDays className="size-4 shrink-0 text-muted-foreground" />
                <span>
                  Thời gian diễn ra: <strong>{dates(t)}</strong>
                </span>
              </p>
              {registrationOpen && (
                <p className="flex gap-2">
                  <Clock className="size-4 shrink-0 text-muted-foreground" />
                  <span>
                    Hạn đăng ký: <strong>{displayDate(t.registrationEnd)}</strong> (giờ Việt Nam)
                  </span>
                </p>
              )}
              <p className="flex gap-2">
                <MapPin className="size-4 shrink-0 text-muted-foreground" />
                <span>
                  Địa điểm: <strong>{venue(t)}</strong>
                </span>
              </p>
            </div>
          </aside>
        </div>
        <div id="dang-ky-doi" className="grid scroll-mt-24 gap-7 lg:grid-cols-3">
          <div className="lg:col-span-2">
            {!claims.isAuthenticated && (
              <Link to="/login" className="underline">
                {registrationOpen ? "Đăng nhập để đăng ký và xem hồ sơ" : "Đăng nhập để xem hồ sơ của bạn"}
              </Link>
            )}
            {claims.isAuthenticated &&
              (claims.permissions.includes("REGISTER_TOURNAMENT") ? (
                <MyRegistrations tournament={t} refresh={refresh} />
              ) : (
                registrationOpen && <p>Tài khoản của bạn chưa có quyền đăng ký giải đấu.</p>
              ))}
          </div>
          <section id="doi-da-duyet" className="scroll-mt-24 rounded-3xl border bg-card p-6">
            <h3 className="font-semibold">Đội thể thao</h3>
            {data.approved.length ? (
              <ul className="mt-5 grid grid-cols-3 gap-x-3 gap-y-5">
                {data.approved.map((row) => (
                  <li key={row.id} className="flex min-w-0 flex-col items-center gap-2 text-center">
                    <ApprovedTeamLogo name={row.teamName} logoDisplayUrl={row.logoDisplayUrl} />
                    <span className="w-full break-words text-xs">{row.teamName}</span>
                  </li>
                ))}
              </ul>
            ) : (
              <p className="mt-5 text-sm text-muted-foreground">Chưa có đội được duyệt.</p>
            )}
          </section>
        </div>
      </div>
    </>
  );
}

const emptyFilters = { search: "", sport: "", status: "" };
const filterClass = "h-10 w-full rounded-full border bg-background px-4 text-sm";

function TournamentList() {
  const [draft, setDraft] = useState(emptyFilters);
  const [filters, setFilters] = useState(emptyFilters);
  const resource = useRemote(api.list);
  const tournaments = resource.data;
  const sports = new Map(tournaments?.map((t) => [String(t.sportId), t.sportName]));
  const statuses = [...new Set(tournaments?.map((t) => t.status))];
  const results = tournaments?.filter(
    (t) =>
      t.name.toLowerCase().includes(filters.search.trim().toLowerCase()) &&
      (!filters.sport || String(t.sportId) === filters.sport) &&
      (!filters.status || t.status === filters.status)
  );
  const { items, currentPage, totalPages, setPage } = usePublicListPage(results ?? []);
  const change = (key) => (event) => setDraft((previous) => ({ ...previous, [key]: event.target.value }));
  const resetFilters = () => {
    setDraft(emptyFilters);
    setFilters(emptyFilters);
    setPage(1);
  };
  return (
    <section className="space-y-6">
      <RemoteState resource={resource} />
      {results && (
        <>
          <form
            className="grid gap-3 rounded-3xl border bg-card p-3 shadow-xs sm:grid-cols-2 lg:grid-cols-4"
            onSubmit={(event) => {
              event.preventDefault();
              setFilters(draft);
              setPage(1);
            }}
          >
            <input
              className={filterClass}
              aria-label="Tên giải đấu"
              placeholder="Tên giải đấu..."
              value={draft.search}
              onChange={change("search")}
            />
            <Select2
              className={filterClass}
              aria-label="Môn thể thao"
              value={draft.sport}
              onChange={change("sport")}
            >
              <option value="">Tất cả môn</option>
              {[...sports].map(([id, name]) => (
                <option key={id} value={id}>
                  {name}
                </option>
              ))}
            </Select2>
            <Select2
              className={filterClass}
              aria-label="Trạng thái"
              value={draft.status}
              onChange={change("status")}
            >
              <option value="">Tất cả trạng thái</option>
              {statuses.map((status) => (
                <option key={status} value={status}>
                  {statusLabel(status)}
                </option>
              ))}
            </Select2>
            <div className="flex flex-wrap gap-2">
              <Button type="submit" className={actionClass + " h-10"}>
                Lọc giải đấu
              </Button>
              <Button type="button" variant="outline" className="h-10" onClick={resetFilters}>
                Đặt lại
              </Button>
            </div>
          </form>
          {!results.length && (
            <p className="rounded-3xl border bg-card p-6 text-muted-foreground">
              {tournaments.length ? "Không tìm thấy giải phù hợp." : "Chưa có giải đấu."}
            </p>
          )}
          <div className="grid gap-6 sm:grid-cols-2 lg:grid-cols-3">
            {items.map((t) => (
              <article
                key={t.id}
                className="flex min-w-0 flex-col overflow-hidden rounded-3xl border bg-card pt-4 shadow-xs"
              >
                <Cover tournament={t} />
                <div className="flex flex-1 flex-col gap-3 p-5 sm:p-6">
                  <h2 className="text-lg font-bold">
                    <Link to={"/tournaments/" + t.id} className="hover:underline">
                      {t.name}
                    </Link>
                  </h2>
                  <p className="flex items-center gap-2 text-sm text-muted-foreground">
                    <Trophy className="size-4 text-warning-text" />
                    {t.sportName}
                  </p>
                  <div className="space-y-1 text-sm text-muted-foreground">
                    <p className="flex items-center gap-2">
                      <CalendarDays className="size-4 shrink-0" />
                      {dates(t)}
                    </p>
                    <p className="flex items-center gap-2">
                      <MapPin className="size-4 shrink-0" />
                      {venue(t)}
                    </p>
                    <RegistrationCounts tournament={t} />
                  </div>
                  <p className="font-mono text-sm font-bold">{formatTournamentFee(t.entryFee)}</p>
                  <Link
                    to={"/tournaments/" + t.id}
                    className={
                      actionClass +
                      " mt-auto flex min-h-9 items-center justify-center px-3 text-center text-sm"
                    }
                  >
                    Xem chi tiết &amp; Nhánh đấu →
                  </Link>
                </div>
              </article>
            ))}
          </div>
          <PublicListPagination
            label="Phân trang danh sách giải đấu"
            currentPage={currentPage}
            totalPages={totalPages}
            setPage={setPage}
          />
        </>
      )}
    </section>
  );
}

export default function TournamentWorkspace() {
  const { id } = useParams();
  return (
    <div className="mx-auto max-w-[1440px] space-y-7 px-4 py-8 sm:px-6 lg:px-8">
      <header className="border-b pb-6">
        <span className="inline-flex rounded-full border bg-card px-3 py-1 text-xs font-bold uppercase text-muted-foreground">
          Giải đấu phong trào
        </span>
        <h1 className="mt-2 text-2xl font-extrabold tracking-tight sm:text-3xl">
          Sẵn sàng cho thử thách mới?
        </h1>
        <p className="mt-1 text-sm text-muted-foreground">
          Tham gia các giải đấu phong trào, theo dõi nhánh đấu và lịch thi đấu trên sân.
        </p>
      </header>
      {id ? <TournamentDetails key={id} id={id} /> : <TournamentList />}
    </div>
  );
}
