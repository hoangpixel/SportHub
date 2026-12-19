import { slotTime, venueDate, shiftVenueDate } from './court-contract.mjs';

export const recurringMinStartDate = (today = venueDate()) => shiftVenueDate(today, 3);

export const recurringWeekdays = ['Thứ 2', 'Thứ 3', 'Thứ 4', 'Thứ 5', 'Thứ 6', 'Thứ 7', 'Chủ nhật'];
const minutes = (value) => {
  const match = /^(\d{2}):(\d{2})/.exec(slotTime(value));
  if (!match) return NaN;
  const hour = Number(match[1]),
    minute = Number(match[2]);
  return hour <= 24 && minute < 60 && (hour < 24 || minute === 0) ? hour * 60 + minute : NaN;
};

export function recurringSlots(court, venue = {}, startDate = venueDate()) {
  if (!Array.isArray(court?.prices) || !Array.isArray(court?.schedules)) return null;
  const slots = new Map();
  for (const price of court.prices) {
    const start = minutes(price.startTime),
      end = minutes(price.endTime);
    if (
      price.isActive === false ||
      !Number.isInteger(price.timeSlotId) ||
      price.timeSlotId <= 0 ||
      !Number.isFinite(price.price) ||
      price.price <= 0 ||
      !(start < end) ||
      (price.effectiveTo && price.effectiveTo.slice(0, 10) < startDate)
    )
      continue;
    if (
      (venue.openTime && start < minutes(venue.openTime)) ||
      (venue.closeTime && end > minutes(venue.closeTime))
    )
      continue;
    if (
      !court.schedules.some(
        (day) =>
          day.isClosed === false &&
          (price.dayOfWeek == null || Number(day.dayOfWeek) === Number(price.dayOfWeek)) &&
          minutes(day.openTime) <= start &&
          minutes(day.closeTime) >= end
      )
    )
      continue;
    slots.set(price.timeSlotId, {
      id: price.timeSlotId,
      startTime: slotTime(price.startTime).slice(0, 5),
      endTime: slotTime(price.endTime).slice(0, 5),
    });
  }
  return [...slots.values()].sort(
    (a, b) =>
      minutes(a.startTime) - minutes(b.startTime) || minutes(a.endTime) - minutes(b.endTime) || a.id - b.id
  );
}

export function toggleRecurringSlot(slots, selected, slotId) {
  const slot = slots.find((item) => item.id === slotId);
  if (!slot) return selected;
  const range = slots.filter((item) => selected.includes(item.id));
  const index = range.findIndex((item) => item.id === slotId);
  if (index >= 0) return (index === 0 ? range.slice(1) : range.slice(0, index)).map((item) => item.id);
  if (slot.endTime === range[0]?.startTime) return [slot.id, ...range.map((item) => item.id)];
  if (slot.startTime === range.at(-1)?.endTime) return [...range.map((item) => item.id), slot.id];
  return [slot.id];
}

export function recurringSelectionIssue(selection, slots, today = venueDate()) {
  const date = selection.startDate;
  if (
    !/^\d{4}-\d{2}-\d{2}$/.test(date) ||
    Number.isNaN(Date.parse(`${date}T00:00:00Z`)) ||
    new Date(`${date}T00:00:00Z`).toISOString().slice(0, 10) !== date ||
    date < today
  )
    return `Chọn ngày bắt đầu từ ${recurringDate(today)} trở đi.`;
  if (![1, 2, 3].includes(selection.months)) return 'Chọn thời hạn từ 1 đến 3 tháng.';
  if (!selection.weekdays.length) return 'Chọn ít nhất một ngày chơi trong tuần.';
  if (!selection.timeSlotIds.length) return 'Chọn khung giờ chơi mong muốn.';
  const chosen = (slots || []).filter((slot) => selection.timeSlotIds.includes(slot.id));
  if (chosen.length !== selection.timeSlotIds.length) return 'Khung giờ đã thay đổi. Vui lòng chọn lại.';
  if (chosen.some((slot, index) => index > 0 && chosen[index - 1].endTime !== slot.startTime))
    return 'Các khung giờ phải liền nhau trong cùng một buổi.';
  return '';
}

export const recurringMoney = (value) =>
  new Intl.NumberFormat('vi-VN', { style: 'currency', currency: 'VND', maximumFractionDigits: 0 }).format(
    value
  );
export const recurringDate = (value) =>
  String(value || '')
    .slice(0, 10)
    .split('-')
    .reverse()
    .join('/');
export const recurringDateTime = (value) => {
  if (!value) return '—';
  const date = new Date(/(?:Z|[+-]\d{2}:\d{2})$/i.test(value) ? value : value + 'Z');
  return Number.isNaN(date.getTime())
    ? '—'
    : new Intl.DateTimeFormat('vi-VN', {
        dateStyle: 'short',
        timeStyle: 'short',
        timeZone: 'Asia/Ho_Chi_Minh',
      }).format(date);
};
export const recurringCountdown = (seconds) =>
  seconds >= 3600
    ? `${Math.floor(seconds / 3600)}:${String(Math.floor((seconds % 3600) / 60)).padStart(2, '0')}:${String(seconds % 60).padStart(2, '0')}`
    : `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}`;
