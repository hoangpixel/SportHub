import { getAuthClaims } from './authz';

const key = () => 'sporthub.pendingBooking.' + (getAuthClaims().userId || 'anonymous');

export function rememberPendingBooking(bookingId, requestId) {
  if (!Number.isSafeInteger(bookingId) || bookingId <= 0) return;
  try {
    sessionStorage.setItem(key(), String(bookingId));
    if (requestId) sessionStorage.setItem(key() + '.request.' + requestId, String(bookingId));
  } catch {
    /* Storage can be disabled; the payment URL remains authoritative. */
  }
}

export function recalledPendingBooking(requestId) {
  try {
    const id = Number(sessionStorage.getItem(key() + (requestId ? '.request.' + requestId : '')));
    return Number.isSafeInteger(id) && id > 0 ? id : null;
  } catch {
    return null;
  }
}
