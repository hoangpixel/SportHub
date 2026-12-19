import { getAvailability, apiError } from '@/services/venueService';

export function weeklyBookingDates(startDate) {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(startDate)) throw new Error('Ngay bat dau khong hop le.');
  const start = new Date(startDate + 'T00:00:00Z');
  if (
    !Number.isFinite(start.valueOf()) ||
    start.toISOString().slice(0, 10) !== startDate ||
    start.getUTCFullYear() >= 9999
  )
    throw new Error('Ngay bat dau khong hop le.');
  return Array.from({ length: 4 }, (_, index) => {
    const date = new Date(start);
    date.setUTCDate(date.getUTCDate() + index * 7);
    if (date.getUTCFullYear() >= 9999) throw new Error('Ngay ket thuc khong hop le.');
    return date.toISOString().slice(0, 10);
  });
}

function minutes(value) {
  const match = /^(\d{2}):(\d{2})(?::00)?$/.exec(String(value));
  if (!match || Number(match[1]) > 23 || Number(match[2]) > 59) return null;
  return Number(match[1]) * 60 + Number(match[2]);
}

export async function getRecurringBookingPreview(request, readAvailability = getAvailability) {
  const { courtId, startDate, startTime, endTime } = request;
  if (!Number.isInteger(courtId) || courtId <= 0) throw new Error('Chon san hop le.');
  const from = minutes(startTime),
    until = minutes(endTime);
  if (from === null || until === null || from >= until) throw new Error('Chon khoang gio trong cung ngay.');
  const dates = weeklyBookingDates(startDate);
  const rows = await Promise.all(
    dates.map(async (date) => {
      try {
        const availability = await readAvailability(courtId, date);
        if (!Array.isArray(availability)) throw new Error('Availability response is not an array.');
        const slots = availability
          .map((slot) => ({ ...slot, from: minutes(slot.startTime), until: minutes(slot.endTime) }))
          .filter(
            (slot) =>
              slot.from !== null &&
              slot.until !== null &&
              slot.from >= from &&
              slot.until <= until &&
              slot.from < slot.until
          )
          .sort((first, second) => first.from - second.from);
        let cursor = from;
        const ids = new Set();
        for (const slot of slots) {
          if (
            slot.from !== cursor ||
            !Number.isInteger(slot.timeSlotId) ||
            slot.timeSlotId <= 0 ||
            ids.has(slot.timeSlotId) ||
            !Number.isFinite(slot.price) ||
            slot.price < 0 ||
            typeof slot.isAvailable !== 'boolean'
          ) {
            return { date, status: 'UNKNOWN', price: null, slotIds: [] };
          }
          cursor = slot.until;
          ids.add(slot.timeSlotId);
        }
        if (cursor !== until) return { date, status: 'NOT_OFFERED', price: null, slotIds: [] };
        return {
          date,
          status: slots.every((slot) => slot.isAvailable) ? 'AVAILABLE' : 'CONFLICT',
          price: slots.reduce((total, slot) => total + slot.price, 0),
          slotIds: [...ids],
        };
      } catch (error) {
        return { date, status: 'UNKNOWN', price: null, slotIds: [], error: apiError(error) };
      }
    })
  );
  return {
    rows,
    savedCount: 0,
    readOnly: true,
    referenceTotal: rows.every((row) => row.price !== null)
      ? rows.reduce((total, row) => total + row.price, 0)
      : null,
  };
}
