import axiosClient from '@/config/axiosClient';

export const tournamentService = {
  list: async () => (await axiosClient.get('/tournaments')).data,
  details: async (id) => (await axiosClient.get(`/tournaments/${id}`)).data,
  create: async (data) => (await axiosClient.post('/tournaments', data)).data,
  update: async (id, data) => (await axiosClient.put(`/tournaments/${id}`, data)).data,
  updateImage: (id, imageUrl) => axiosClient.put(`/tournaments/${id}/image`, { imageUrl }),
  uploadImage: async (file) => {
    const data = new FormData();
    data.append('file', file);
    return (
      await axiosClient.post('/tournaments/image', data, {
        headers: { 'Content-Type': 'multipart/form-data' },
      })
    ).data;
  },
  updateMatchDuration: (id, matchDurationMinutes) =>
    axiosClient.put(`/tournaments/${id}/match-duration`, { matchDurationMinutes }),
  remove: (id) => axiosClient.delete(`/tournaments/${id}`),
  eligibleTeams: async (id) => (await axiosClient.get(`/tournaments/${id}/eligible-teams`)).data,
  registrations: async (id) => (await axiosClient.get(`/tournaments/${id}/registrations/my`)).data,
  withdraw: (id, registrationId) => axiosClient.delete(`/tournaments/${id}/registrations/${registrationId}`),
  listRegistrations: async (id) =>
    (await axiosClient.get(`/tournaments/${id}/registrations`, { timeout: 30000 })).data,
  registration: async (id, registrationId) =>
    (await axiosClient.get(`/tournaments/${id}/registrations/${registrationId}`, { timeout: 30000 })).data,
  register: async (id, teamId, userIds) =>
    (
      await axiosClient.post(
        `/tournaments/${id}/registrations`,
        { teamId: Number(teamId), userIds },
        { timeout: 30000 }
      )
    ).data,
  nominate: async (id, registrationId, userIds) =>
    (
      await axiosClient.put(
        `/tournaments/${id}/registrations/${registrationId}/roster`,
        { userIds },
        { timeout: 30000 }
      )
    ).data,
  review: async (id, registrationId, status) =>
    (
      await axiosClient.post(
        `/tournaments/${id}/registrations/${registrationId}/review`,
        { approve: status === 'APPROVED' },
        { timeout: 30000 }
      )
    ).data,
  approvedTeams: async (id) => (await axiosClient.get(`/tournaments/${id}/approved-teams`)).data,
};
