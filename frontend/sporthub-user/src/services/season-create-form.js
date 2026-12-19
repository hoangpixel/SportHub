import { localToUtc } from './season-contract.js';

export const validCreationSports = (sports) =>
  sports.filter((sport) => {
    const id = Number(sport.id);
    return sport.status !== 'INACTIVE' && Number.isSafeInteger(id) && id > 0 && id <= 2147483647;
  });
export function validateSeasonCreation(form, sports) {
  const errors = {};
  if (!validCreationSports(sports).some((s) => String(s.id) === String(form.sportId)))
    errors.sportId = 'Chọn một môn thể thao cụ thể trong danh sách.';
  const number = Number(form.seasonNumber);
  if (!Number.isSafeInteger(number) || number < 1 || number > 2147483647)
    errors.seasonNumber = 'Nhập số mùa nguyên từ 1 đến 2147483647.';
  if (!form.name.trim() || form.name.trim().length > 150) errors.name = 'Nhập tên mùa từ 1 đến 150 ký tự.';
  const times = {};
  for (const key of ['startAt', 'endAt'])
    try {
      times[key] = localToUtc(form[key]);
    } catch {
      errors[key] = 'Chọn ngày và giờ địa phương hợp lệ.';
    }
  if (times.startAt && times.endAt && times.endAt <= times.startAt)
    errors.endAt = 'Thời điểm kết thúc phải sau thời điểm bắt đầu.';
  return errors;
}
