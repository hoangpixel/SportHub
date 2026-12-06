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
