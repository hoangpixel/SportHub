import { venueDate, shiftVenueDate } from './court-contract.mjs';

// Only API booking details identify the court, including after payment-page refresh.
export function bookingReturnTarget(details, now = Date.now()) {
  const slot = details?.slots?.find((item) => Number.isSafeInteger(item.courtId) && item.courtId > 0);
  if (!slot) return null;
  const date = slot.date?.slice(0, 10);
  const today = venueDate(now);
  const selectable =
    /^\d{4}-\d{2}-\d{2}$/.test(date || '') && date >= today && date <= shiftVenueDate(today, 6);
  const day = selectable ? date : today;
  return { to: `/court-booking/${slot.courtId}?date=${day}`, state: { date: day, resetSelection: true } };
}
