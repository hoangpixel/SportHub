import axiosClient from '@/config/axiosClient';
import { bookingAttendance } from '@/services/bookingAttendance';

export async function listAdminBookings(params = {}, signal) {
  const clean = {};
  for (const [key, value] of Object.entries(params)) {
    if (value !== '' && value !== null && value !== undefined && key !== 'today') {
      clean[key] = value;
    }
  }
  const { data } = await axiosClient.get('/admin/bookings', {
    params: clean,
    signal,
    skipUnauthorizedRedirect: true,
  });
  return data;
}

export async function lookupAdminUsers(q, signal, limit = 20) {
  const { data } = await axiosClient.get('/admin/users/lookup', {
    params: { q, limit },
    signal,
  });
  if (!Array.isArray(data)) throw new Error('Dữ liệu tài khoản khách hàng không hợp lệ.');
  return data;
}

export async function customerBookingOptions(search, signal) {
  return (await axiosClient.get('/admin/bookings/create-options', { params: { search }, signal })).data;
}

export async function quoteCustomerBooking(request, signal) {
  return (await axiosClient.post('/admin/bookings/quote', request, { signal })).data;
}

export async function createCustomerBooking(request) {
  return (await axiosClient.post('/admin/bookings', request)).data;
}

export async function createAdminBookingPaymentQr(bookingId) {
  return (await axiosClient.post(`/admin/bookings/${bookingId}/payment-qr`)).data;
}

export async function confirmAdminBookingCash(bookingId, payload = {}) {
  return (await axiosClient.post(`/admin/bookings/${bookingId}/confirm-cash`, payload)).data;
}

export async function cancelAdminBooking(bookingId, reason) {
  return (await axiosClient.post(`/admin/bookings/${bookingId}/cancel`, { reason })).data;
}

export async function markAdminBookingRefunded(bookingId, note) {
  return (await axiosClient.post(`/admin/bookings/${bookingId}/refund/mark-paid`, { note: note || null }))
    .data;
}

export async function updateAdminOpenPlayJoinDeadline(bookingId, payload) {
  return (await axiosClient.put(`/admin/open-play/${bookingId}/join-deadline`, payload)).data;
}

export function runBookingOperation(booking) {
  const { type, courtId, sessionId, venueId, day } = booking.action;
  if (venueId && day && sessionId && ['CHECK_IN', 'CHECK_OUT'].includes(type)) {
    return bookingAttendance.record(venueId, { id: sessionId, bookingId: booking.id, day, action: type });
  }
  const base = `/operations/courts/${courtId}`;
  if (type === 'CHECK_OUT') return axiosClient.post(`${base}/sessions/${sessionId}/finish`);
  const paths = { CHECK_IN: 'check-in', COMPLETE: 'complete-booking' };
  if (!paths[type]) throw new Error('Thao tác không được hỗ trợ.');
  return axiosClient.post(`${base}/${paths[type]}`, { bookingCode: booking.bookingCode });
}
