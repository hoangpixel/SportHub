export const matchStates = {
  SCHEDULED: 'Chưa bắt đầu',
  IN_PROGRESS: 'Đang thi đấu',
  COMPLETED: 'Đã hoàn tất',
  CANCELLED: 'Đã hủy',
};
export const tournamentStates = {
  DRAFT: 'Bản nháp',
  REGISTRATION_OPEN: 'Đang đăng ký',
  REGISTRATION_CLOSED: 'Đã khóa đăng ký',
  ONGOING: 'Đang thi đấu',
  PAUSED: 'Tạm dừng',
  CANCELLED: 'Đã hủy',
  COMPLETED: 'Đã kết thúc',
};
export const registrationStates = {
  PENDING: 'Chờ duyệt',
  APPROVED: 'Đã duyệt và chốt',
  REJECTED: 'Đã từ chối',
};
const tournamentFeeFormat = new Intl.NumberFormat('vi-VN', {
  style: 'currency',
  currency: 'VND',
  maximumFractionDigits: 2,
});
export const formatTournamentFee = (amount) => tournamentFeeFormat.format(amount);
export const tournamentImageUrl = (tournament) =>
  tournament?.imageDisplayUrl || tournament?.imageUrl || tournament?.bannerUrl;
export const isMatchDuration = (value) =>
  Number.isInteger(Number(value)) && Number(value) >= 1 && Number(value) <= 1440;
export const formatMatchDuration = (value) =>
  isMatchDuration(value) ? `${value} phút/trận` : 'Chưa cấu hình';

export function matchEndTime(startTime, duration) {
  if (!/^(?:[01]\d|2[0-3]):[0-5]\d$/.test(startTime) || !isMatchDuration(duration)) return '';
  const [hours, minutes] = startTime.split(':').map(Number);
  const end = hours * 60 + minutes + Number(duration);
  if (end >= 1440) return '';
  return [Math.floor(end / 60), end % 60].map((value) => String(value).padStart(2, '0')).join(':');
}

export function matchScheduleInput(value = new Date()) {
  // Schedule rows without an offset already contain Vietnam wall-clock time.
  if (typeof value === 'string' && /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}(?::\d{2}(?:\.\d+)?)?$/.test(value))
    return { date: value.slice(0, 10), time: value.slice(11, 16) };
  const parts = new Intl.DateTimeFormat('en-GB', {
    timeZone: 'Asia/Ho_Chi_Minh',
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
    hourCycle: 'h23',
  }).formatToParts(new Date(value));
  const get = (type) => parts.find((part) => part.type === type).value;
  return { date: `${get('year')}-${get('month')}-${get('day')}`, time: `${get('hour')}:${get('minute')}` };
}
export function registrationIsOpen(tournament, date = new Date()) {
  const today = new Intl.DateTimeFormat('en-CA', {
    timeZone: 'Asia/Ho_Chi_Minh',
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
  }).format(date);
  const start = tournament.registrationStart?.slice(0, 10);
  const end = tournament.registrationEnd?.slice(0, 10);
  return tournament.status === 'REGISTRATION_OPEN' && !!start && !!end && today >= start && today <= end;
}
export const nextTournamentStatus = {
  DRAFT: 'REGISTRATION_OPEN',
  REGISTRATION_OPEN: 'REGISTRATION_CLOSED',
  REGISTRATION_CLOSED: 'ONGOING',
  ONGOING: 'COMPLETED',
};
export const canCancelTournament = (status) =>
  ['DRAFT', 'UPCOMING', 'REGISTRATION_OPEN', 'REGISTRATION_CLOSED'].includes(status);
const positive = (v) => Number.isSafeInteger(Number(v)) && Number(v) > 0;
export function nominatedUsers(text) {
  const values = text
    .trim()
    .split(/[\s,;]+/)
    .filter(Boolean)
    .map(Number);
  if (
    !values.length ||
    values.length > 100 ||
    values.some((v) => !positive(v)) ||
    new Set(values).size !== values.length
  )
    throw new Error('Cần 1–100 mã người chơi khác nhau, là số nguyên dương.');
  return values;
}
export function matchCapabilities(state, canManage) {
  const teams = state?.team1Id && state?.team2Id && state.team1Id !== state.team2Id;
  const canManageFormat =
    !!canManage && teams && ['SINGLE_ELIMINATION', 'ROUND_ROBIN'].includes(state.bracketType);
  const ongoing = canManageFormat && state.tournamentStatus === 'ONGOING';
  const roster = state?.players || [];
  return {
    start: !!(
      ongoing &&
      state.status === 'SCHEDULED' &&
      [state.team1Id, state.team2Id].every((t) => roster.some((p) => p.tournamentTeamId === t && p.eligible))
    ),
    result: !!(
      canManageFormat &&
      state.status === 'IN_PROGRESS' &&
      ['ONGOING', 'PAUSED'].includes(state.tournamentStatus)
    ),
    walkover: !!(ongoing && state.status === 'SCHEDULED' && roster.length),
    completed: state?.status === 'COMPLETED',
  };
}
export function startCommand(state, users, canManage = true) {
  const selected = new Set(users);
  if (
    !matchCapabilities(state, canManage).start ||
    !users.length ||
    selected.size !== users.length ||
    users.some((u) => !state.players.some((p) => p.userId === u && p.eligible)) ||
    ![state.team1Id, state.team2Id].every((t) =>
      state.players.some((p) => p.tournamentTeamId === t && selected.has(p.userId))
    )
  )
    throw new Error('Chọn người chơi đủ điều kiện từ danh sách đã chốt ở cả hai đội.');
  return { userIds: [...users] };
}
export function sportsmanshipCommand(state, draft, canManage = true) {
  if (
    !canManage ||
    state?.status !== 'IN_PROGRESS' ||
    (!state.groupName && state.bracketType !== 'ROUND_ROBIN')
  )
    throw new Error('Chỉ xác nhận tinh thần thể thao cho trận vòng bảng đang thi đấu.');
  const wholeNumber = (value) => /^\d+$/.test(String(value ?? '')) && Number(value) <= 2147483647;
  if (!wholeNumber(draft.team1Penalty) || !wholeNumber(draft.team2Penalty))
    throw new Error('Nhập điểm trừ là số nguyên không âm cho cả hai đội.');
  if (!draft.accepted) throw new Error('Xác nhận đây là tổng điểm trừ cuối cùng cho cả hai đội.');
  return { team1Penalty: Number(draft.team1Penalty), team2Penalty: Number(draft.team2Penalty) };
}
export function resultCommand(state, draft, canManage = true) {
  const allowed = matchCapabilities(state, canManage),
    kind = draft.kind || 'NORMAL';
  if (kind === 'WALKOVER' || kind === 'FORFEIT') {
    if (!(kind === 'WALKOVER' ? allowed.walkover : allowed.result))
      throw new Error('Trạng thái trận không cho phép kết quả hành chính này.');
    const team = Number(draft.forfeitingTeamId),
      reason = (draft.reason || '').trim();
    if (![state.team1Id, state.team2Id].includes(team) || !reason || reason.length > 500)
      throw new Error('Chọn đội bỏ cuộc và nhập lý do 1–500 ký tự.');
    return { kind, forfeitingTeamId: team, reason };
  }
  if (kind !== 'NORMAL' || !allowed.result)
    throw new Error('Chỉ nhập tỉ số sau khi máy chủ xác nhận trận đã bắt đầu.');
  const a = Number(draft.team1Score),
    b = Number(draft.team2Score);
  if (
    draft.team1Score === '' ||
    draft.team2Score === '' ||
    ![a, b].every((v) => Number.isInteger(v) && v >= 0 && v <= 2147483647)
  )
    throw new Error('Tỉ số phải là số nguyên không âm.');
  const command = { kind: 'NORMAL', team1Score: a, team2Score: b };
  const group = !!state.groupName || state.bracketType === 'ROUND_ROBIN';
  const wholeNumber = (value) => /^\d+$/.test(String(value ?? '')) && Number(value) <= 2147483647;
  if (group) {
    for (const side of ['home', 'away']) {
      const cards = draft[side + 'Cards'] ?? {};
      const fields = ['yellow', 'indirectRed', 'directRed'];
      if (fields.some((field) => !wholeNumber(cards[field] ?? 0)))
        throw new Error('Số thẻ phải là số nguyên không âm.');
      command[side + 'Cards'] = Object.fromEntries(fields.map((field) => [field, Number(cards[field] ?? 0)]));
    }
  } else if (a === b && state.usesTournamentEngine) {
    if (
      !wholeNumber(draft.penaltiesHome) ||
      !wholeNumber(draft.penaltiesAway) ||
      Number(draft.penaltiesHome) === Number(draft.penaltiesAway)
    )
      throw new Error('Nhập hai tỷ số luân lưu khác nhau.');
    command.penaltiesHome = Number(draft.penaltiesHome);
    command.penaltiesAway = Number(draft.penaltiesAway);
  } else if (a === b) {
    const winner = Number(draft.tieBreakWinnerTeamId),
      type = (draft.tieBreakType || '').trim();
    if (![state.team1Id, state.team2Id].includes(winner) || !type || type.length > 50)
      throw new Error(
        'Trận hòa Single Elimination cần đội thắng phân định và hình thức phân định, kể cả chung kết.'
      );
    Object.assign(command, { tieBreakWinnerTeamId: winner, tieBreakType: type });
  }
  return command; // DRAW Elo is decided by the server; no Elo values/deltas sent.
}
export function tournamentError(error) {
  const code = error.response?.data?.code;
  const message = error.response?.data?.message;
  if (code === 'SportInactive') return 'Môn thể thao đang ngừng hoạt động.';
  if (code === 'ActiveSeasonRequired')
    return 'Môn này cần mùa xếp hạng đang hoạt động và trong thời hạn để bắt đầu trận Elo.';
  if (code === 'ValidEnrollmentRequired')
    return 'Có người chơi chưa có đăng ký hợp lệ trong mùa xếp hạng đang hoạt động.';
  if (code === 'RegisteredRanksRequired') return 'Có người chơi chưa có Rank của môn thi đấu.';
  if (message === 'SportsmanshipRequired')
    return 'Cần xác nhận điểm tinh thần thể thao cho cả hai đội trước khi ghi kết quả.';
  if (message === 'SportsmanshipImmutable')
    return 'Điểm tinh thần thể thao đã xác nhận và không thể thay đổi.';
  const labels = {
    400: 'Dữ liệu không hợp lệ.',
    401: 'Phiên đăng nhập đã hết hạn.',
    403: 'Bạn không còn quyền thực hiện thao tác này.',
    404: 'Không tìm thấy trận hoặc giải đấu.',
    409: 'Dữ liệu hoặc điều kiện đã thay đổi. Hãy đọc lại trạng thái máy chủ.',
  };
  return (
    labels[error.response?.status] ||
    (!error.response
      ? 'Chưa xác nhận được kết quả gửi. Đọc lại trạng thái trước khi tiếp tục.'
      : 'Máy chủ chưa xử lý được yêu cầu. Hãy thử đọc lại trạng thái.')
  );
}
export function commandGate() {
  let running = false;
  return {
    get running() {
      return running;
    },
    async run(write, read) {
      if (running) return { ignored: true };
      running = true;
      try {
        let value, error;
        try {
          value = await write();
        } catch (e) {
          error = e;
        }
        try {
          await read();
        } catch (e) {
          if (!error) error = e;
        }
        if (error) throw error;
        return value;
      } finally {
        running = false;
      }
    },
  };
}
