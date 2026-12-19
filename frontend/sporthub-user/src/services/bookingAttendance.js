import axiosClient from '@/config/axiosClient';

const venueAttendance = (venueId) => `/operations/venues/${venueId}/attendance`;
const options = (signal) => ({ signal, skipUnauthorizedRedirect: true });

export const bookingAttendance = {
  async code(bookingId, signal) {
    const { data } = await axiosClient.post(`/bookings/${bookingId}/check-in-code`, null, options(signal));
    if (typeof data?.value !== 'string' || !Number.isFinite(Date.parse(data.expiresAt)))
      throw new Error('Mã check-in trả về không hợp lệ.');
    return data;
  },
  async list(venueId, day, signal) {
    const { data } = await axiosClient.get(venueAttendance(venueId), { ...options(signal), params: { day } });
    if (!Array.isArray(data)) throw new Error('Danh sách check-in không hợp lệ.');
    return data;
  },
  async scan(venueId, code, signal) {
    const { data } = await axiosClient.post(venueAttendance(venueId) + '/scan', { code }, options(signal));
    if (!Array.isArray(data)) throw new Error('Kết quả quét QR không hợp lệ.');
    return data;
  },
  async record(venueId, { id, bookingId, day, action }) {
    return (await axiosClient.put(venueAttendance(venueId) + '/' + id, { bookingId, day, action }, options()))
      .data;
  },
};
