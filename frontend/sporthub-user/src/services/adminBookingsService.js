import axiosClient from '@/config/axiosClient';
import { bookingAttendance } from '@/services/bookingAttendance';

export async function listAdminBookings(params, signal) {
  const { venueId, today, ...dates } = params;
  const { data } = await axiosClient.get('/admin/bookings', {
    params: venueId ? { ...dates, venueId } : dates, signal, skipUnauthorizedRedirect: true,
  });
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
