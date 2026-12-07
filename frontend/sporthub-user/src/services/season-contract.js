export const seasonLabels = {
  UPCOMING: 'Sắp diễn ra',
  ACTIVE: 'Đang diễn ra',
  CLOSING: 'Đang đối soát',
  CLOSED: 'Đã chốt mùa',
  VOIDED: 'Đã hủy mùa',
};
export const dataLabels = {
  CURRENT: 'Thống kê riêng mùa hiện tại',
  PROVISIONAL_CLOSING: 'Đang đối soát kết quả — chưa chốt mùa',
  FINAL: 'Kết quả cuối mùa đã chốt',
  VOIDED_NO_ACHIEVEMENT: 'Mùa đã hủy, không reset Elo và không có thành tích cuối mùa.',
  SCHEDULED: 'Lịch dự kiến — chưa có thành tích',
  NO_CURRENT_SEASON: 'Chưa có mùa hiện tại',
  MISSING_ACTIVATION_PROOF: 'Chưa xác minh được quá trình khởi động mùa.',
  BASELINE_OR_PROVENANCE_UNAVAILABLE: 'Chưa xác minh được dữ liệu đầu mùa và nguồn gốc thống kê mùa.',
  AMBIGUOUS_CURRENT_SEASON: 'Có nhiều mùa hiện tại; cần quản trị viên đối soát.',
  SNAPSHOT_UNAVAILABLE: 'Chưa có bản ghi kết quả cuối mùa hợp lệ.',
  NO_SNAPSHOT_FOR_USER: 'Bạn không có bản ghi kết quả trong mùa này.',
  NOT_ENROLLED: 'Bạn chưa tham gia mùa này.',
};
export const canManageSeasons = (claims) =>
  claims.isAuthenticated && claims.permissions.includes('MANAGE_RANK_SEASONS');
export function localToUtc(value) {
  if (!/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}$/.test(value || '')) throw new Error('Ngày giờ local không hợp lệ.');
  const date = new Date(value);
  if (!Number.isFinite(date.getTime())) throw new Error('Ngày giờ không hợp lệ.');
  // Reject calendar rollover and nonexistent local times (DST), rather than silently changing input.
  const pad = (n) => String(n).padStart(2, '0');
  const roundtrip = `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T${pad(date.getHours())}:${pad(date.getMinutes())}`;
  if (roundtrip !== value) throw new Error('Ngày giờ không tồn tại trong múi giờ hiện tại.');
  return date.toISOString();
}
export function createSeasonPayload(form) {
  const sportId = Number(form.sportId),
    seasonNumber = Number(form.seasonNumber),
    name = (form.name || '').trim();
  if (
    !Number.isSafeInteger(sportId) ||
    sportId <= 0 ||
    !Number.isSafeInteger(seasonNumber) ||
    seasonNumber <= 0 ||
    seasonNumber > 2147483647
  )
    throw new Error('Chọn môn thể thao và số mùa nguyên dương.');
  if (!name || name.length > 150) throw new Error('Tên mùa phải có 1–150 ký tự.');
  const startAt = localToUtc(form.startAt),
    endAt = localToUtc(form.endAt);
  if (startAt >= endAt) throw new Error('Thời điểm bắt đầu phải trước kết thúc.');
  return { sportId, seasonNumber, name, startAt, endAt };
}
export function voidReason(value) {
  const reason = (value || '').trim();
  if (!reason || reason.length > 500) throw new Error('Lý do bắt buộc có 1–500 ký tự.');
  return reason;
}
export function seasonAction(season, now = Date.now()) {
  if (season?.status === 'UPCOMING' && now >= Date.parse(season.startAt) && now < Date.parse(season.endAt))
    return 'activate';
  if (season?.status === 'ACTIVE' && now >= Date.parse(season.endAt)) return 'close';
  return null;
}
export function seasonError(error) {
  if (['ECONNABORTED', 'ETIMEDOUT'].includes(error.code))
    return 'Yêu cầu quá thời gian chờ. Hãy làm mới trạng thái trước khi thử lại.';
  const status = error.response?.status;
  const labels = {
    400: 'Dữ liệu nhập không hợp lệ.',
    401: 'Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.',
    403: 'Bạn không còn quyền quản lý mùa.',
    404: 'Không tìm thấy dữ liệu.',
    409: 'Dữ liệu hoặc điều kiện đã thay đổi. Đã yêu cầu tải lại trạng thái mới nhất.',
  };
  const body = error.response?.data;
  const detail =
    body?.message || body?.code || (body?.errors ? Object.values(body.errors).flat().join(' ') : '');
  return `${labels[status] || 'Không thể tải dữ liệu. Bạn có thể thử lại.'}${detail ? ` ${detail}` : ''}`;
}
// One explicit attempt only. Even failed/conflicting responses may follow a committed command.
export async function runSeasonCommand(command, refresh) {
  let result, failure;
  try {
    result = await command();
  } catch (error) {
    failure = error;
  }
  try {
    await refresh();
  } catch (error) {
    if (!failure) failure = error;
  }
  if (failure) throw failure;
  return result;
}
