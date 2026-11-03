import axiosClient from '@/config/axiosClient';

export const getVenues = async (params = {}) => (await axiosClient.get('/venues', { params })).data;
export const getVenue = async (id) => (await axiosClient.get(`/venues/${id}`)).data;
export const getCourts = async (params = {}) => (await axiosClient.get('/courts', { params })).data;
export const getCourt = async (id) => (await axiosClient.get(`/courts/${id}`)).data;
export const getSports = async () => (await axiosClient.get('/sports')).data;
export const getTimeSlots = async () => (await axiosClient.get('/timeslots')).data;
export const getAvailability = async (id, date) => (await axiosClient.get(`/courts/${id}/availability`, { params: { date } })).data;
export const getOwnerVenues = async (params = {}) => (await axiosClient.get('/owner/venues', { params })).data;
export const getOwnerCourts = async (venueId) => (await axiosClient.get('/owner/courts', { params: { venueId } })).data;
export const createVenue = async (data) => (await axiosClient.post('/owner/venues', data)).data;
export const updateVenue = (id, data) => axiosClient.put(`/owner/venues/${id}`, data);
export const createCourt = async (data) => (await axiosClient.post('/owner/courts', data)).data;
export const updateCourt = (id, data) => axiosClient.put(`/owner/courts/${id}`, data);
export const getCourtSchedule = async (id) => (await axiosClient.get(`/owner/courts/${id}/schedule`)).data;
export const setCourtSchedule = (id, data) => axiosClient.put(`/owner/courts/${id}/schedule`, data);
export const getCourtPrices = async (id) => (await axiosClient.get(`/owner/courts/${id}/prices`)).data;
export const setCourtPrices = (id, data) => axiosClient.put(`/owner/courts/${id}/prices`, data);
export const findVenuePeople = async (role, keyword = '') => (await axiosClient.get('/venue-people', { params: { role, keyword } })).data;
export const getVenueStaff = async (id) => (await axiosClient.get(`/owner/venues/${id}/staff`)).data;
export const assignVenueStaff = (id, userId) => axiosClient.put(`/owner/venues/${id}/staff/${userId}`);
export const revokeVenueStaff = (id, userId) => axiosClient.delete(`/owner/venues/${id}/staff/${userId}`);
export const getAssignedVenues = async () => (await axiosClient.get('/staff/venues')).data;
export const getOperationalCourts = async (params = {}) => (await axiosClient.get('/operations/courts', { params })).data;
export const setOperationalStatus = (id, status) => axiosClient.put(`/operations/courts/${id}/status`, { status });
export const checkInCourt = (id, bookingCode) => axiosClient.post(`/operations/courts/${id}/check-in`, { bookingCode });
export const finishCourtUse = (id, sessionId) => axiosClient.post(`/operations/courts/${id}/sessions/${sessionId}/finish`);
export const reserveCourt = async (id, data) => (await axiosClient.post(`/courts/${id}/reservations`, data)).data;
export const decideCourtReservation = (id, bookingCode, status) => axiosClient.post(`/operations/courts/${id}/reservation-decision`, { bookingCode, status });

export function apiError(error) {
  const data = error.response?.data;
  if (data?.errors) return Object.values(data.errors).flat().join(' ');
  return data?.message || (error.response?.status === 403 ? 'Bạn không có quyền thao tác dữ liệu này.'
    : error.response?.status === 404 ? 'Không tìm thấy dữ liệu.' : 'Không thể kết nối API. Vui lòng thử lại.');
}

export const localDate = () => new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Ho_Chi_Minh', year: 'numeric', month: '2-digit', day: '2-digit' }).format(new Date());
export const money = (value) => value == null ? 'Chưa có giá' : `${Number(value).toLocaleString('vi-VN')} đ`;
export const timeText = (value) => value?.startsWith('1.') ? '24:00' : value?.slice(0, 5) || '';
export const apiTime = (value) => value === '24:00' ? '1.00:00:00' : `${value}:00`;
