import { useEffect, useRef, useState } from 'react';
import { loadBookingPayment } from '@/services/paymentService';
import { getMyBooking } from '@/services/reviewService';
import { getCurrentPendingBooking } from '@/services/pendingBookingService';
import { recalledPendingBooking, rememberPendingBooking } from '@/services/pendingBookingRecovery';
import { remainingHoldSeconds } from './booking-hold';
import { getAuthClaims } from '@/services/authz';

export function usePendingBooking(requestId) {
  const owner = getAuthClaims().userId;
  const [state, setState] = useState({ loading: Boolean(owner), receipt: null, details: null, error: '' });
  const [now, setNow] = useState(Date.now());
  const readRef = useRef(null);
  useEffect(() => {
    if (!owner) {
      setState({ owner, loading: false, receipt: null, details: null, error: '' });
      return;
    }
    let active = true;
    let reading = false;
    const read = async () => {
      if (reading) return;
      reading = true;
      try {
        // Server discovery works in another tab or after storage was cleared.
        const { bookingId } = await getCurrentPendingBooking();
        if (bookingId == null) {
          if (active) setState({ owner, loading: false, receipt: null, details: null, error: '' });
        } else {
          if (!Number.isSafeInteger(bookingId) || bookingId <= 0)
            throw new Error('Invalid pending booking ID');
          const [receipt, details] = await Promise.all([
            loadBookingPayment(bookingId),
            getMyBooking(bookingId),
          ]);
          if (receipt.bookingId !== bookingId) throw new Error('Mismatched booking ID');
          if (active) {
            rememberPendingBooking(bookingId);
            setState({ owner, receipt, details, at: Date.now(), loading: false, error: '' });
          }
        }
      } catch {
        if (active)
          setState({
            owner,
            loading: false,
            receipt: null,
            details: null,
            error: 'Chưa kiểm tra được đơn chờ. Vui lòng tải lại trước khi đặt tiếp.',
          });
      } finally {
        reading = false;
      }
    };
    readRef.current = read;
    read();
    const poll = setInterval(read, 3000);
    const tick = setInterval(() => setNow(Date.now()), 1000);
    window.addEventListener('pageshow', read);
    window.addEventListener('focus', read);
    return () => {
      active = false;
      readRef.current = null;
      clearInterval(poll);
      clearInterval(tick);
      window.removeEventListener('pageshow', read);
      window.removeEventListener('focus', read);
    };
  }, [owner]);
  const remaining = remainingHoldSeconds(
    state.receipt?.holdExpiresAtUtc,
    state.receipt?.serverNowUtc,
    state.at,
    now
  );
  const loading = Boolean(owner) && (state.loading || state.owner !== owner);
  const pending =
    !loading &&
    state.receipt?.bookingStatus === 'PENDING' &&
    state.receipt?.payment?.status !== 'SUCCESS' &&
    remaining > 0;
  useEffect(() => {
    if (remaining === 0) readRef.current?.();
  }, [remaining]);
  // Keep an already submitted confirmation immutable. New selections get a new request ID.
  const consumed = Boolean(owner && requestId && recalledPendingBooking(requestId));
  return {
    ...state,
    loading,
    remaining,
    pending,
    consumed,
    blocked: consumed || loading || Boolean(state.error) || pending,
  };
}
