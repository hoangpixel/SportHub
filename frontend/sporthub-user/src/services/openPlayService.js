import axiosClient from '@/config/axiosClient';

export async function listOpenPlaySessions(params = {}, signal) {
  const { data } = await axiosClient.get('/open-play', { params, signal });
  if (!data || !Array.isArray(data.items) || !Number.isInteger(data.totalItems))
    throw new Error('Dữ liệu Open Play không hợp lệ.');
  return data;
}

export async function getOpenPlaySession(id, signal) {
  return (await axiosClient.get(`/open-play/${id}`, { signal })).data;
}

export async function createOpenPlaySession(request) {
  return (await axiosClient.post('/open-play', request)).data;
}

export const joinOpenPlaySession = (id, quantity = 1) =>
  axiosClient.post(`/open-play/${id}/join`, { quantity });
export const leaveOpenPlaySession = id => axiosClient.delete(`/open-play/${id}/leave`);

export async function getOpenPlayParticipants(id, signal) {
  const { data } = await axiosClient.get(`/open-play/${id}/participants`, { signal });
  if (!Array.isArray(data)) throw new Error('Dữ liệu participant không hợp lệ.');
  return data;
}

export const addOpenPlayGuest = (id, guest) => axiosClient.post(`/open-play/${id}/participants/guests`, guest);
export const addOpenPlayRegisteredUser = (id, user) =>
  axiosClient.post(`/open-play/${id}/participants/users`, user);
export async function searchOpenPlayUsers(bookingId, username, signal) {
  const { data } = await axiosClient.get(`/open-play/${bookingId}/users`, {
    params: { username },
    signal,
  });
  if (!Array.isArray(data)) throw new Error('Dữ liệu tài khoản người chơi không hợp lệ.');
  return data;
}
export const removeOpenPlayParticipant = (id, participantId) =>
  axiosClient.delete(`/open-play/${id}/participants/${participantId}`);

export async function getOpenPlayBookingOptions(ids, signal) {
  const params = new URLSearchParams();
  for (const id of ids) params.append('bookingIds', id);
  return (await axiosClient.get('/open-play/my-bookings', { params, signal })).data;
}

export const publishOpenPlay = async request => (await axiosClient.post('/open-play/publish', request)).data;
export const updateOpenPlay = async (id, request) => (await axiosClient.put(`/open-play/${id}`, request)).data;
export const listManagedOpenPlay = async (params, signal) =>
  (await axiosClient.get('/open-play/manage', { params, signal })).data;
export const getManagedOpenPlayCourts = async () =>
  (await axiosClient.get('/open-play/manage/courts')).data;
export const getManagedOpenPlay = async id =>
  (await axiosClient.get(`/open-play/manage/${id}`)).data;
export const closeOpenPlay = (id, reason) => axiosClient.post(`/open-play/${id}/close`, { reason });
