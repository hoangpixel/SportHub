import axiosClient from '@/config/axiosClient';

export const tournamentService = {
  list: async () => (await axiosClient.get('/tournaments')).data,
  details: async id => (await axiosClient.get(`/tournaments/${id}`)).data,
  create: async data => (await axiosClient.post('/tournaments', data)).data,
  update: async (id, data) => (await axiosClient.put(`/tournaments/${id}`, data)).data,
  eligibleTeams: async id => (await axiosClient.get(`/tournaments/${id}/eligible-teams`)).data,
  registrations: async id => (await axiosClient.get(`/tournaments/${id}/registrations/my`)).data,
  register: async (id, teamId, userIds) => (await axiosClient.post(`/tournaments/${id}/registrations`, { teamId: Number(teamId), userIds })).data,
  review: async (id, registrationId, status) => (await axiosClient.post(`/tournaments/${id}/registrations/${registrationId}/review`, { approve: status === 'APPROVED' })).data,
  approvedTeams: async id => (await axiosClient.get(`/tournaments/${id}/approved-teams`)).data,
};
