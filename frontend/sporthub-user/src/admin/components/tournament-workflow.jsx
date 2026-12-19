import { Select2 } from '@/components/ui/select2';
import { useEffect, useRef, useState } from 'react';
import { Button } from '@/components/ui/button';
import { Badge } from '@/components/ui/badge';
import { Card, CardContent } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import * as api from '@/services/venueService';
import { tournamentService as registrationApi } from '@/services/tournamentService';
import { teamService } from '@/services/teamService';
import { hasPermission } from '@/services/authz';
import { showConfirmAlert, showErrorAlert } from '@/services/toast';
import { RemoteState, useRemote } from '@/components/shared/venue-api';
import {
  canCancelTournament,
  commandGate,
  matchCapabilities,
  matchStates,
  nextTournamentStatus,
  nominatedUsers,
  registrationIsOpen,
  registrationStates,
  resultCommand,
  sportsmanshipCommand,
  startCommand,
  tournamentError,
  tournamentStates,
} from '@/services/tournament-workflow';

const selectClass = "h-10 w-full rounded-lg border bg-background px-3 text-foreground";
function WorkflowStep({ number, title, description, children, tone = "success" }) {
  return (
    <section className="space-y-3 rounded-xl border bg-card p-4">
      <div className="flex items-center gap-3">
        <span
          className={`grid size-8 shrink-0 place-items-center rounded-lg text-xs font-bold ${tone === "info" ? "bg-info/10 text-info" : "bg-success/10 text-success"}`}
        >
          {number}
        </span>
        <h3 className="font-semibold">{title}</h3>
      </div>
      {description && <p className="text-xs text-muted-foreground">{description}</p>}
      {children}
    </section>
  );
}
export function TournamentMatchWorkflow({
  matchId,
  canManage,
  onChanged,
  onBusy,
  externalBusy = false,
  team1Name,
  team2Name,
}) {
  const [state, setState] = useState(null),
    [loading, setLoading] = useState(true),
    [error, setError] = useState(null),
    [busy, setBusy] = useState(false),
    [intent, setIntent] = useState(null);
  const [users, setUsers] = useState([]),
    [draft, setDraft] = useState({
      kind: "NORMAL",
      team1Score: 0,
      team2Score: 0,
      tieBreakType: "",
      tieBreakWinnerTeamId: "",
      reason: "",
      forfeitingTeamId: "",
    });
  const [sportsmanship, setSportsmanship] = useState({ team1Penalty: "", team2Penalty: "", accepted: false });
  const gate = useRef(commandGate()),
    generation = useRef(0);
  async function read() {
    const request = ++generation.current;
    setLoading(true);
    setState(null);
    try {
      const next = await api.getMatchStartRoster(matchId);
      if (request === generation.current) {
        setState(next);
        setError(null);
        setUsers([]);
        setSportsmanship({
          team1Penalty: next.sportsmanshipTeam1Penalty == null ? "" : String(next.sportsmanshipTeam1Penalty),
          team2Penalty: next.sportsmanshipTeam2Penalty == null ? "" : String(next.sportsmanshipTeam2Penalty),
          accepted: false,
        });
        if (next.status === "COMPLETED") setIntent(null);
      }
      return next;
    } catch (e) {
      if (request === generation.current) {
        setState(null);
        setError(e);
      }
      throw e;
    } finally {
      if (request === generation.current) setLoading(false);
    }
  }
  useEffect(() => {
    if (canManage) read().catch(() => {});
    else setLoading(false);
    return () => {
      generation.current++;
    };
  }, [matchId, canManage]);
  const available = matchCapabilities(state, canManage),
    disabled = busy || externalBusy || loading || !!intent;
  const isGroup = !!state?.groupName || state?.bracketType === "ROUND_ROBIN";
  const sportsmanshipConfirmed = !!state?.sportsmanshipConfirmedAt;
  const wholeNumber = (value) => /^\d+$/.test(String(value ?? "")) && Number(value) <= 2147483647;
  const sportsmanshipValid =
    wholeNumber(sportsmanship.team1Penalty) && wholeNumber(sportsmanship.team2Penalty);
  const change = (key, value) => setDraft((d) => ({ ...d, [key]: value }));
  async function submit(original) {
    if (gate.current.running || externalBusy) return;
    try {
      await gate.current.run(
        async () => {
          setBusy(true);
          onBusy?.(true);
          setError(null);
          try {
            if (original.action === "start") return await api.startMatch(matchId, original.body);
            if (original.action === "sportsmanship")
              return await api.confirmMatchSportsmanship(matchId, original.body);
            return await api.recordMatchResult(matchId, original.body);
          } catch (e) {
            if (!e.response) setIntent(original);
            throw e;
          }
        },
        async () => {
          const refreshed = await read();
          await onChanged?.(refreshed);
        }
      );
      setIntent(null);
    } catch (e) {
      setError(e);
      if (e.response) setIntent(null);
      if (e.response?.status === 403 || e.response?.status === 404) setState(null);
    } finally {
      setBusy(false);
      onBusy?.(false);
    }
  }
  function start() {
    try {
      submit({ action: "start", body: startCommand(state, users, canManage) });
    } catch (e) {
      setError(e);
    }
  }
  function confirmSportsmanship() {
    try {
      submit({ action: "sportsmanship", body: sportsmanshipCommand(state, sportsmanship, canManage) });
    } catch (e) {
      setError(e);
    }
  }
  function result() {
    try {
      submit({ action: "result", body: resultCommand(state, draft, canManage) });
    } catch (e) {
      setError(e);
    }
  }
  if (!canManage)
    return <p role="status">Bạn cần quyền quản lý trận đấu để xem đội hình và thực hiện thao tác.</p>;
  const teamIds = [state?.team1Id, state?.team2Id];
  const teamNames = [team1Name || state?.team1Name, team2Name || state?.team2Name];
  const teamLabel = (index) => teamNames[index] || `Đội ${index + 1}`;
  const teamLabelById = (id) => {
    const index = teamIds.indexOf(id);
    return index < 0 ? "Đội" : teamLabel(index);
  };
  const playerLabel = (player) =>
    player.displayName?.trim() || player.fullName?.trim() || player.username?.trim() || "Cầu thủ";
  const selectedNames = (state?.players || [])
    .filter((player) => state.selectedUserIds?.includes(player.userId))
    .map(playerLabel);
  return (
    <section aria-label="Quy trình trận đấu" className="space-y-4">
      {loading && <p role="status">Đang đọc trạng thái và đội hình đã chốt…</p>}
      {error && (
        <div role="alert" className="rounded-lg border border-destructive/40 p-3">
          {error.response || error.isAxiosError ? tournamentError(error) : error.message}
        </div>
      )}
      <Button variant="outline" disabled={busy || externalBusy} onClick={() => read().catch(() => {})}>
        Đọc lại trạng thái trận
      </Button>
      {intent && (
        <div role="alert" className="space-y-2 rounded-lg border p-3">
          <p>
            Chưa xác nhận kết quả gửi. Không tạo yêu cầu khác; đọc lại trạng thái hoặc gửi lại đúng yêu cầu
            trước đó.
          </p>
          <Button disabled={busy || externalBusy || !state} onClick={() => submit(intent)}>
            Gửi lại yêu cầu đã xác nhận
          </Button>
        </div>
      )}
      {state && (
        <>
          <p role="status" className="font-semibold">
            Trận: {matchStates[state.status] || "Trạng thái chưa hỗ trợ"}
            {" · Giải: "}
            {tournamentStates[state.tournamentStatus] || state.tournamentStatus}
          </p>
          <p className="text-sm text-muted-foreground">
            {state.ranked
              ? "Trận xếp hạng: máy chủ kiểm tra mùa, dữ liệu đầu mùa và Elo."
              : "Trận không xếp hạng: vẫn cần đội hình hợp lệ; không thay đổi Elo."}
          </p>
          {available.completed ? (
            <>
              <WorkflowStep number="01" title="Chọn cầu thủ thi đấu">
                <p className="rounded-lg bg-muted/40 p-3 text-sm">
                  Người thi đấu thực tế: {selectedNames.join(", ") || "Không có dữ liệu"}.
                </p>
              </WorkflowStep>
              {isGroup && (
                <WorkflowStep number="02" title="Xác nhận tinh thần thể thao">
                  {sportsmanshipConfirmed ? (
                    <p className="rounded-lg bg-muted/40 p-3 text-sm">
                      Đã xác nhận điểm trừ: {teamLabel(0)} {state.sportsmanshipTeam1Penalty} · {teamLabel(1)}{" "}
                      {state.sportsmanshipTeam2Penalty}.
                    </p>
                  ) : (
                    <p className="rounded-lg bg-muted/40 p-3 text-sm">
                      Trận đã hoàn tất nhưng không có dữ liệu xác nhận tinh thần thể thao.
                    </p>
                  )}
                </WorkflowStep>
              )}
              <WorkflowStep number="03" title="Ghi nhận kết quả trận đấu" tone="info">
                <p role="status">
                  Kết quả đã được ghi nhận bất biến: {state.score1 ?? "—"} : {state.score2 ?? "—"}
                  {" · "}
                  {state.kind === "DRAW_WITH_TIEBREAK"
                    ? "Hòa, có phân định thắng nhánh"
                    : state.kind === "FORFEIT"
                      ? "Bỏ cuộc sau khi bắt đầu"
                      : state.kind === "WALKOVER"
                        ? "Thắng không thi đấu"
                        : "Thắng / thua"}
                  . {state.winner ? `Đội thắng nhánh: ${teamLabelById(state.winner)}.` : ""}
                </p>
              </WorkflowStep>
            </>
          ) : (
            <>
              {state.status === "SCHEDULED" && (
                <WorkflowStep
                  number="01"
                  title="Chọn cầu thủ thi đấu"
                  description="Chỉ chọn cầu thủ từ đội hình đăng ký đã được duyệt và chốt."
                >
                  <fieldset disabled={disabled} className="space-y-3">
                    <div className="grid gap-3 md:grid-cols-2">
                      {[state.team1Id, state.team2Id].filter(Boolean).map((team, index) => (
                        <fieldset key={team} className="min-w-0 space-y-2 rounded-xl border p-3">
                          <legend className="px-1 text-xs font-semibold">
                            Đội {index + 1} người chơi thực tế · {teamLabel(index)}
                          </legend>
                          {state.players
                            .filter((p) => p.tournamentTeamId === team)
                            .map((p) => (
                              <label
                                key={p.userId}
                                className="flex min-w-0 items-center gap-2 rounded-lg border bg-background p-3 text-sm"
                              >
                                <input
                                  type="checkbox"
                                  aria-label={playerLabel(p)}
                                  checked={users.includes(p.userId)}
                                  disabled={!p.eligible || disabled}
                                  onChange={(e) =>
                                    setUsers((u) =>
                                      e.target.checked ? [...u, p.userId] : u.filter((id) => id !== p.userId)
                                    )
                                  }
                                />
                                <span className="min-w-0 truncate">
                                  {playerLabel(p)}
                                  {!p.eligible ? " — hiện không đủ điều kiện" : ""}
                                </span>
                              </label>
                            ))}
                        </fieldset>
                      ))}
                    </div>
                    {!state.players.length && (
                      <p role="status">
                        Chưa có đội hình hợp lệ đã chốt cho cả hai đội. Hoàn tất đăng ký và duyệt đội hình
                        trước.
                      </p>
                    )}
                    <Button disabled={disabled || !available.start} onClick={start}>
                      Xác nhận bắt đầu trận
                    </Button>
                  </fieldset>
                </WorkflowStep>
              )}
              {state.status === "IN_PROGRESS" && (
                <WorkflowStep number="01" title="Chọn cầu thủ thi đấu">
                  <p className="rounded-lg bg-muted/40 p-3 text-sm">
                    Người thi đấu thực tế: {selectedNames.join(", ") || "Không có dữ liệu người thi đấu"}. Đội
                    hình đã khóa sau khi trận bắt đầu.
                  </p>
                </WorkflowStep>
              )}
              {isGroup && state.status === "IN_PROGRESS" && (
                <WorkflowStep
                  number="02"
                  title="Xác nhận điểm trừ Fair Play bổ sung"
                  description="Chỉ nhập điểm trừ ngoài thẻ phạt. Nhập 0 nếu đội không có điểm trừ bổ sung. Thẻ phạt được nhập riêng ở bước 03."
                >
                  {sportsmanshipConfirmed ? (
                    <p role="status" className="rounded-lg bg-muted/40 p-3 text-sm">
                      Đã xác nhận điểm trừ bổ sung: {teamLabel(0)} {state.sportsmanshipTeam1Penalty} · {teamLabel(1)}{" "}
                      {state.sportsmanshipTeam2Penalty}.
                    </p>
                  ) : (
                    <fieldset disabled={disabled} className="space-y-3">
                      <div className="grid gap-3 sm:grid-cols-2">
                        {teamIds.map((team, index) => (
                          <label key={team || index} className="min-w-0 space-y-1.5 text-sm font-medium">
                            <span>Điểm trừ bổ sung · {teamLabel(index)}</span>
                            <Input
                              type="number"
                              min="0"
                              max="2147483647"
                              step="1"
                              placeholder="0"
                              value={sportsmanship[`team${index + 1}Penalty`]}
                              onChange={(event) =>
                                setSportsmanship((current) => ({
                                  ...current,
                                  [`team${index + 1}Penalty`]: event.target.value,
                                  accepted: false,
                                }))
                              }
                            />
                          </label>
                        ))}
                      </div>
                      <label className="flex items-start gap-2 rounded-lg bg-muted/50 p-3 text-xs">
                        <input
                          type="checkbox"
                          className="mt-0.5"
                          checked={sportsmanship.accepted}
                          onChange={(event) =>
                            setSportsmanship((current) => ({ ...current, accepted: event.target.checked }))
                          }
                        />
                        <span>
                          Tôi xác nhận điểm trừ bổ sung của cả hai đội, kể cả khi bằng 0.
                        </span>
                      </label>
                      <Button
                        disabled={disabled || !sportsmanship.accepted || !sportsmanshipValid}
                        onClick={confirmSportsmanship}
                      >
                        Xác nhận điểm trừ bổ sung
                      </Button>
                    </fieldset>
                  )}
                </WorkflowStep>
              )}
              {(available.result || available.walkover) && (
                <WorkflowStep number="03" title="Ghi nhận kết quả trận đấu" tone="info">
                  {isGroup && state.status === "IN_PROGRESS" && !sportsmanshipConfirmed && (
                    <p role="status" className="rounded-lg border border-warning/40 bg-warning/5 p-3 text-xs">
                      Vui lòng xác nhận điểm trừ bổ sung trước khi ghi kết quả trận vòng bảng.
                    </p>
                  )}
                  <fieldset
                    disabled={
                      disabled || (isGroup && state.status === "IN_PROGRESS" && !sportsmanshipConfirmed)
                    }
                    className="space-y-3"
                  >
                    <label className="block space-y-1">
                      <span>Loại kết quả</span>
                      <Select2
                        aria-label="Loại kết quả"
                        className={selectClass}
                        value={available.result ? draft.kind : "WALKOVER"}
                        onChange={(e) => change("kind", e.target.value)}
                      >
                        {available.result ? (
                          <>
                            <option value="NORMAL">Tỉ số (thắng, thua hoặc hòa)</option>
                            <option value="FORFEIT">Bỏ cuộc sau khi bắt đầu</option>
                          </>
                        ) : (
                          <option value="WALKOVER">Thắng không thi đấu (trận chưa bắt đầu)</option>
                        )}
                      </Select2>
                    </label>
                    {available.result && draft.kind === "NORMAL" ? (
                      <>
                        <div className="grid grid-cols-2 gap-3">
                          {["team1Score", "team2Score"].map((key, i) => (
                            <label key={key} className="space-y-1">
                              <span>Tỉ số · {teamLabel(i)}</span>
                              <Input
                                type="number"
                                min="0"
                                max="2147483647"
                                step="1"
                                value={draft[key]}
                                onChange={(e) => change(key, e.target.value)}
                              />
                            </label>
                          ))}
                        </div>
                        {(state.groupName || state.bracketType === "ROUND_ROBIN") &&
                          ["home", "away"].map((side, index) => (
                            <fieldset key={side} className="grid gap-2 sm:grid-cols-3">
                                <legend>Số thẻ phạt thực tế · {teamLabel(index)}</legend>
                              {Object.entries({
                                yellow: "Thẻ vàng",
                                indirectRed: "Thẻ đỏ gián tiếp",
                                directRed: "Thẻ đỏ trực tiếp",
                              }).map(([field, label]) => (
                                <label key={field}>
                                  {label}
                                  <Input
                                    type="number"
                                    min={0}
                                    step={1}
                                    value={draft[side + "Cards"]?.[field] ?? 0}
                                    onChange={(event) =>
                                      change(side + "Cards", {
                                        ...draft[side + "Cards"],
                                        [field]: event.target.value,
                                      })
                                    }
                                  />
                                </label>
                              ))}
                            </fieldset>
                          ))}
                        {!state.groupName &&
                          state.bracketType !== "ROUND_ROBIN" &&
                          state.usesTournamentEngine &&
                          Number(draft.team1Score) === Number(draft.team2Score) && (
                            <div className="grid grid-cols-2 gap-3">
                              <label>
                                Luân lưu đội 1
                                <Input
                                  type="number"
                                  min={0}
                                  step={1}
                                  value={draft.penaltiesHome ?? ""}
                                  onChange={(event) => change("penaltiesHome", event.target.value)}
                                />
                              </label>
                              <label>
                                Luân lưu đội 2
                                <Input
                                  type="number"
                                  min={0}
                                  step={1}
                                  value={draft.penaltiesAway ?? ""}
                                  onChange={(event) => change("penaltiesAway", event.target.value)}
                                />
                              </label>
                            </div>
                          )}
                        {!state.groupName &&
                          !state.usesTournamentEngine &&
                          state.bracketType !== "ROUND_ROBIN" &&
                          Number(draft.team1Score) === Number(draft.team2Score) && (
                            <div className="space-y-3">
                              <p>Trận hòa vẫn tính Elo HÒA. Cần phân định đội đi tiếp/thắng chung kết.</p>
                              <label className="block space-y-1">
                                <span>Đội thắng phân định</span>
                                <Select2
                                  aria-label="Đội thắng phân định"
                                  className={selectClass}
                                  value={draft.tieBreakWinnerTeamId}
                                  onChange={(e) => change("tieBreakWinnerTeamId", e.target.value)}
                                >
                                  <option value="">Chọn đội</option>
                                  {[state.team1Id, state.team2Id].map((id, index) => (
                                    <option key={id} value={id}>
                                      {teamLabel(index)}
                                    </option>
                                  ))}
                                </Select2>
                              </label>
                              <label className="block space-y-1">
                                <span>Hình thức phân định</span>
                                <Input
                                  maxLength={50}
                                  value={draft.tieBreakType}
                                  onChange={(e) => change("tieBreakType", e.target.value)}
                                />
                              </label>
                            </div>
                          )}
                      </>
                    ) : (
                      <>
                        <p>Không tạo điểm Elo hoặc bộ đếm trận xếp hạng từ kết quả hành chính này.</p>
                        <label className="block space-y-1">
                          <span>Đội bỏ cuộc</span>
                          <Select2
                            aria-label="Đội bỏ cuộc"
                            className={selectClass}
                            value={draft.forfeitingTeamId}
                            onChange={(e) => change("forfeitingTeamId", e.target.value)}
                          >
                            <option value="">Chọn đội</option>
                            {[state.team1Id, state.team2Id].map((id, index) => (
                              <option key={id} value={id}>
                                {teamLabel(index)}
                              </option>
                            ))}
                          </Select2>
                        </label>
                        <label className="block space-y-1">
                          <span>Lý do (1–500 ký tự)</span>
                          <textarea
                            className={selectClass + " h-20 py-2"}
                            maxLength={500}
                            value={draft.reason}
                            onChange={(e) => change("reason", e.target.value)}
                          />
                        </label>
                      </>
                    )}
                    <Button
                      disabled={disabled}
                      onClick={() => {
                        if (!available.result) {
                          try {
                            submit({
                              action: "result",
                              body: resultCommand(state, { ...draft, kind: "WALKOVER" }, canManage),
                            });
                          } catch (e) {
                            setError(e);
                          }
                        } else result();
                      }}
                    >
                      Xác nhận ghi kết quả
                    </Button>
                  </fieldset>
                </WorkflowStep>
              )}
            </>
          )}
        </>
      )}
    </section>
  );
}

function ApprovedRegistrationCard({ row, name }) {
  const nominatedIds = row.nominatedUserIds ?? [];
  const frozenIds = row.frozenRoster?.map((member) => member.userId) ?? [];
  const names = new Map(row.nominees?.map((member) => [member.userId, member.name]));
  const renderPlayers = (ids, label) => (
    <ul aria-label={label} className="flex flex-wrap gap-2">
      {ids.map((id) => (
        <li
          key={id}
          className="max-w-full break-words rounded-full border border-border bg-background px-3 py-1 text-sm"
        >
          {names.get(id) || `Người chơi #${id}`}
        </li>
      ))}
    </ul>
  );

  return (
    <li className="space-y-4 rounded-xl border bg-card p-4">
      <div className="flex items-start justify-between gap-3">
        <h3 className="min-w-0 break-words font-semibold">{name}</h3>
        <Badge variant="outline" className="border-success/25 bg-success/10 text-success">
          Đã duyệt
        </Badge>
      </div>
      <div className="space-y-2">
        <p className="text-sm text-muted-foreground">Đề cử {nominatedIds.length} vận động viên</p>
        {nominatedIds.length > 0 && renderPlayers(nominatedIds, "Vận động viên đề cử")}
      </div>
      <div className="space-y-2 rounded-lg border bg-muted/40 p-3">
        <h4 className="text-sm font-semibold">Đội hình đã chốt</h4>
        {frozenIds.length > 0 ? (
          renderPlayers(frozenIds, "Vận động viên đã chốt")
        ) : (
          <p className="text-sm text-muted-foreground">Chưa có vận động viên đã chốt.</p>
        )}
      </div>
    </li>
  );
}

export function TournamentRegistrationWorkflow({ tournament, canManage, onChanged }) {
  const [rows, setRows] = useState([]);
  const [loading, setLoading] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState(null);
  const [denied, setDenied] = useState(false);
  const [team, setTeam] = useState("");
  const [users, setUsers] = useState("");
  const [editing, setEditing] = useState(null);
  const [pending, setPending] = useState(null);
  const [cancelling, setCancelling] = useState(false);
  const [reason, setReason] = useState("");
  const gate = useRef(commandGate());
  const generation = useRef(0);
  const open = registrationIsOpen(tournament);
  const canNominate = canManage && hasPermission(["REGISTER_TOURNAMENT"]);
  const useTeamDirectory = canNominate && hasPermission(["VIEW_TEAMS"]);
  const teams = useRemote(async () => {
    if (!open || !useTeamDirectory) return [];
    const params = { sportId: tournament.sportId, status: "ACTIVE", size: 100 };
    const first = (await teamService.list(params)).data;
    const pages = await Promise.all(
      Array.from({ length: Math.max(0, first.totalPages - 1) }, (_, index) =>
        teamService.list({ ...params, page: index + 2 })
      )
    );
    return [...first.items, ...pages.flatMap((page) => page.data.items)];
  }, [open, useTeamDirectory, tournament.sportId]);
  const members = useRemote(async () => {
    if (!open || !useTeamDirectory || !team) return null;
    const response = await teamService.members(team);
    return { team, items: response.data.filter((member) => member.status === "ACTIVE") };
  }, [open, useTeamDirectory, team]);

  async function read() {
    const request = ++generation.current;
    setLoading(true);
    setRows([]);
    try {
      const list = await registrationApi.listRegistrations(tournament.id);
      const full = await Promise.all(list.map((row) => registrationApi.registration(tournament.id, row.id)));
      if (request === generation.current) {
        setRows(full);
        setError(null);
        setDenied(false);
      }
    } catch (failure) {
      if (request === generation.current) {
        setError(failure);
        setDenied(failure.response?.status === 403);
      }
      throw failure;
    } finally {
      if (request === generation.current) setLoading(false);
    }
  }

  useEffect(() => {
    if (canManage) read().catch(() => {});
    return () => {
      generation.current++;
    };
  }, [tournament.id, canManage]);

  function resetDraft() {
    setEditing(null);
    setUsers("");
    setTeam("");
  }

  async function mutate(action) {
    if (gate.current.running || (pending && action !== pending.write)) return;
    let acknowledged = false;
    try {
      await gate.current.run(
        async () => {
          setBusy(true);
          setError(null);
          await action();
          acknowledged = true;
        },
        async () => {
          await read();
          await onChanged?.();
        }
      );
      setPending(null);
      resetDraft();
    } catch (failure) {
      setError(failure);
      setPending(!failure.response && !acknowledged ? { write: action } : null);
      const message = api.apiError(failure);
      if (failure.response?.status === 409 && message.startsWith("Trùng cầu thủ đã chốt ở đội khác:")) {
        await showErrorAlert("Trùng cầu thủ", message);
      }
      if (failure.response?.status === 403) {
        setDenied(true);
        setRows([]);
      }
    } finally {
      setBusy(false);
    }
  }

  const selectedIds = users ? users.split(",").map(Number) : [];
  const availableMembers = members.data?.team === team ? members.data.items : null;
  const selectedMembers = availableMembers?.filter((member) => selectedIds.includes(member.userId)) ?? [];

  function nominate(event) {
    event.preventDefault();
    try {
      const ids = useTeamDirectory
        ? nominatedUsers(selectedMembers.map((member) => member.userId).join(","))
        : nominatedUsers(users);
      if (!editing && (!Number.isSafeInteger(Number(team)) || Number(team) <= 0 || Number(team) > 2147483647))
        throw new Error("Nhập mã đội hợp lệ.");
      mutate(() =>
        editing
          ? registrationApi.nominate(tournament.id, editing, ids)
          : registrationApi.register(tournament.id, team, ids)
      );
    } catch (failure) {
      setError(failure);
    }
  }

  if (!canManage) return <p className="text-sm">Cần quyền quản lý giải để xét duyệt hồ sơ.</p>;
  const seats = Math.max(0, tournament.maxTeams - tournament.approvedTeamsCount);
  const disabled = busy || loading || !!pending;

  return (
    <Card>
      <CardContent className="space-y-4">
        <h2 className="text-lg font-bold">Đăng ký và chốt đội hình</h2>
        <p>{tournamentStates[tournament.status] || tournament.status}</p>
        {tournament.cancellationReason && <p>Lý do hủy giải: {tournament.cancellationReason}</p>}
        {tournament.status === "PAUSED" && (
          <p>Giải đang tạm dừng. Các trận đã bắt đầu vẫn có thể ghi kết quả.</p>
        )}
        <p>
          {tournament.registeredTeamsCount} hồ sơ · {tournament.approvedTeamsCount}/{tournament.maxTeams} đội
          đã duyệt · {seats} chỗ còn lại
        </p>
        {error && <p role="alert">{api.apiError(error)}</p>}
        {loading && <p role="status">Đang đọc đăng ký và đội hình…</p>}
        <Button
          variant="outline"
          disabled={busy || loading}
          onClick={() =>
            read()
              .then(() => onChanged?.())
              .catch(setError)
          }
        >
          Đọc lại danh sách đăng ký
        </Button>
        {pending && (
          <p role="alert">Kết quả ghi chưa được xác nhận. Đọc lại trạng thái trước khi gửi lại yêu cầu.</p>
        )}
        {pending && !denied && !loading && (
          <Button disabled={busy} onClick={() => mutate(pending.write)}>
            Gửi lại yêu cầu đăng ký đã xác nhận
          </Button>
        )}
        {!denied && (
          <>
            <ul className="space-y-3">
              {rows.map((row) => {
                const name = row.teamName || "Đội #" + row.teamId;
                if (row.status === "APPROVED")
                  return <ApprovedRegistrationCard key={row.id} row={row} name={name} />;
                const roster =
                  row.nominees?.map((member) => member.name).join(", ") ||
                  row.nominatedUserIds?.map((id) => "#" + id).join(", ");
                return (
                  <li key={row.id} className="space-y-2 rounded-lg border p-3">
                    <p className="font-medium">
                      {name} · {registrationStates[row.status] || row.status}
                    </p>
                    <p className="text-sm">Danh sách đề cử · {roster || "Chưa có người chơi"}</p>
                    {row.status === "PENDING" && open && (
                      <div className="flex flex-wrap gap-2">
                        <Button
                          disabled={disabled || seats === 0}
                          onClick={() =>
                            mutate(() => registrationApi.review(tournament.id, row.id, "APPROVED"))
                          }
                        >
                          Duyệt và chốt {name}
                        </Button>
                        <Button
                          variant="outline"
                          disabled={disabled}
                          onClick={() =>
                            mutate(() => registrationApi.review(tournament.id, row.id, "REJECTED"))
                          }
                        >
                          Từ chối {name}
                        </Button>
                        {canNominate && (
                          <Button
                            variant="outline"
                            disabled={disabled}
                            onClick={() => {
                              setEditing(row.id);
                              setTeam(String(row.teamId));
                              setUsers(row.nominatedUserIds.join(","));
                            }}
                          >
                            Sửa đề cử {name}
                          </Button>
                        )}
                      </div>
                    )}
                  </li>
                );
              })}
            </ul>
            {!loading && !error && !rows.length && <p>Chưa có đăng ký.</p>}
            {open && canNominate && (
              <form onSubmit={nominate}>
                <fieldset disabled={disabled} className="space-y-3 rounded-lg border p-3">
                  <legend>{editing ? "Sửa danh sách chưa chốt" : "Đăng ký đội và đề cử người chơi"}</legend>
                  {useTeamDirectory ? (
                    <>
                      <RemoteState resource={teams} />
                      <label className="block space-y-1">
                        <span>Đội</span>
                        <Select2
                          className={selectClass}
                          disabled={!!editing || teams.loading || !!teams.error}
                          value={team}
                          onChange={(event) => {
                            setTeam(event.target.value);
                            setUsers("");
                          }}
                        >
                          <option value="">Chọn đội</option>
                          {editing ? (
                            <option value={team}>
                              {rows.find((row) => row.id === editing)?.teamName || "Đội #" + team}
                            </option>
                          ) : (
                            teams.data
                              ?.filter((candidate) => !rows.some((row) => row.teamId === candidate.id))
                              .map((candidate) => (
                                <option key={candidate.id} value={candidate.id}>
                                  {candidate.name}
                                </option>
                              ))
                          )}
                        </Select2>
                      </label>
                      {team && (
                        <>
                          <RemoteState resource={members} />
                          {availableMembers && (
                            <div className="space-y-1">
                              <p className="font-medium">Thành viên đề cử ({selectedMembers.length})</p>
                              {!availableMembers.length && <p>Đội chưa có thành viên đang hoạt động.</p>}
                              {availableMembers.map((member) => (
                                <label key={member.userId} className="flex items-center gap-2">
                                  <input
                                    type="checkbox"
                                    checked={selectedIds.includes(member.userId)}
                                    onChange={(event) => {
                                      setUsers(
                                        (event.target.checked
                                          ? [...selectedIds, member.userId]
                                          : selectedIds.filter((id) => id !== member.userId)
                                        ).join(",")
                                      );
                                    }}
                                  />
                                  {member.fullName}
                                  {member.teamRole === "OWNER"
                                    ? " · Chủ đội"
                                    : member.teamRole === "CAPTAIN"
                                      ? " · Đội trưởng"
                                      : ""}
                                </label>
                              ))}
                              {selectedMembers.length > 100 && (
                                <p role="alert">Chọn tối đa 100 thành viên.</p>
                              )}
                            </div>
                          )}
                        </>
                      )}
                    </>
                  ) : (
                    <>
                      <label className="block space-y-1">
                        <span>Mã đội</span>
                        <Input
                          type="number"
                          min="1"
                          max="2147483647"
                          step="1"
                          required
                          disabled={!!editing}
                          value={team}
                          onChange={(event) => setTeam(event.target.value)}
                        />
                      </label>
                      <label className="block space-y-1">
                        <span>Mã thành viên đề cử, phân cách bằng dấu phẩy</span>
                        <Input required value={users} onChange={(event) => setUsers(event.target.value)} />
                      </label>
                      <p className="text-sm">
                        Tài khoản thiếu quyền xem danh sách đội. Nhập 1–100 mã thành viên đang hoạt động,
                        không trùng và thuộc đúng đội.
                      </p>
                    </>
                  )}
                  <Button
                    type="submit"
                    disabled={
                      useTeamDirectory &&
                      (!team ||
                        members.loading ||
                        !!members.error ||
                        !selectedMembers.length ||
                        selectedMembers.length > 100)
                    }
                  >
                    {editing ? "Lưu đề cử" : "Đăng ký đội"}
                  </Button>
                  {editing && (
                    <Button type="button" variant="outline" onClick={resetDraft}>
                      Hủy sửa đề cử
                    </Button>
                  )}
                </fieldset>
              </form>
            )}
            {nextTournamentStatus[tournament.status] && (
              <Button
                disabled={disabled}
                variant="outline"
                onClick={async () => {
                  if (
                    await showConfirmAlert(
                      "Xác nhận chuyển trạng thái giải?",
                      "Chuyển giải sang " + tournamentStates[nextTournamentStatus[tournament.status]] + "?"
                    )
                  )
                    mutate(() =>
                      api.setTournamentStatus(tournament.id, nextTournamentStatus[tournament.status])
                    );
                }}
              >
                Chuyển sang {tournamentStates[nextTournamentStatus[tournament.status]]}
              </Button>
            )}
            {["ONGOING", "PAUSED"].includes(tournament.status) && (
              <Button
                disabled={disabled}
                variant="outline"
                onClick={async () => {
                  const resume = tournament.status === "PAUSED";
                  if (
                    await showConfirmAlert(
                      resume ? "Tiếp tục giải đấu?" : "Tạm dừng giải đấu?",
                      resume
                        ? "Các thao tác thi đấu sẽ được mở lại."
                        : "Các trận mới sẽ không thể bắt đầu trong thời gian tạm dừng."
                    )
                  )
                    mutate(() => api.setTournamentStatus(tournament.id, resume ? "ONGOING" : "PAUSED"));
                }}
              >
                {tournament.status === "PAUSED" ? "Tiếp tục giải" : "Tạm dừng giải"}
              </Button>
            )}
            {canCancelTournament(tournament.status) &&
              (cancelling ? (
                <form
                  className="space-y-2"
                  onSubmit={(event) => {
                    event.preventDefault();
                    if (reason.trim())
                      mutate(() => api.setTournamentStatus(tournament.id, "CANCELLED", reason.trim()));
                  }}
                >
                  <label className="block space-y-1">
                    <span>Lý do hủy giải</span>
                    <Input
                      required
                      maxLength={500}
                      value={reason}
                      onChange={(event) => setReason(event.target.value)}
                    />
                  </label>
                  <p className="text-sm text-muted-foreground">
                    Hồ sơ đăng ký được lưu để tra cứu. Các trận chưa bắt đầu sẽ bị hủy và lịch sân được giải
                    phóng.
                  </p>
                  <div className="flex gap-2">
                    <Button type="submit" variant="destructive" disabled={disabled || !reason.trim()}>
                      Xác nhận hủy giải
                    </Button>
                    <Button
                      type="button"
                      variant="outline"
                      disabled={disabled}
                      onClick={() => setCancelling(false)}
                    >
                      Quay lại
                    </Button>
                  </div>
                </form>
              ) : (
                <Button disabled={disabled} variant="destructive" onClick={() => setCancelling(true)}>
                  Hủy giải
                </Button>
              ))}
          </>
        )}
      </CardContent>
    </Card>
  );
}
