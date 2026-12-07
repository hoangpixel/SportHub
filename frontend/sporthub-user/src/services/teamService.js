import axiosClient from '@/config/axiosClient';

// Pages are 1-based, matching the backend contract.
export const teamService = {
  list: (params = {}) => axiosClient.get('/teams', { params }),
  mine: (params = {}) => axiosClient.get('/teams/my', { params }),
  details: (id) => axiosClient.get(`/teams/${id}`),
  members: (id) => axiosClient.get(`/teams/${id}/members`),
  create: (data) => axiosClient.post('/teams', data),
  update: (id, data) => axiosClient.put(`/teams/${id}`, data),
  setStatus: (id, status) => axiosClient.patch(`/teams/${id}/status`, { status }),
  invite: (id, email) => axiosClient.post(`/teams/${id}/invitations`, { email: email.trim() }),
  pendingInvitations: (id, params = {}) => axiosClient.get(`/teams/${id}/invitations`, { params }),
  myInvitations: (params = {}) => axiosClient.get('/team-invitations/my', { params }),
  acceptInvitation: (id) => axiosClient.post(`/team-invitations/${id}/accept`),
  declineInvitation: (id) => axiosClient.post(`/team-invitations/${id}/decline`),
  cancelInvitation: (id) => axiosClient.delete(`/team-invitations/${id}`),
  uploadLogo: (id, file) => {
    const data = new FormData();
    data.append('file', file);
    return axiosClient.put(`/teams/${id}/logo`, data, { headers: { 'Content-Type': 'multipart/form-data' } });
  },
  removeMember: (id, userId) => axiosClient.delete(`/teams/${id}/members/${userId}`),
};
export default teamService;
