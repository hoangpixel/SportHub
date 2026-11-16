import client from '@/config/axiosClient';
import { voidReason } from './season-contract';

const data = response => response.data;
export const seasonService = {
  list: params => client.get('/rank-seasons', { params }).then(data),
  detail: (id, params) => client.get(`/rank-seasons/${id}`, { params }).then(data),
  create: body => client.post('/rank-seasons', body).then(response => ({ ...response.data, httpStatus: response.status })),
  transition: (id, action, expectedVersion) => {
    if (!['activate','close'].includes(action)) throw new Error('Thao tác không được hỗ trợ.');
    return client.post(`/rank-seasons/${id}/${action}`, { expectedVersion }).then(data);
  },
  void: (id, reason) => client.post(`/rank-seasons/${id}/void`, { reason: voidReason(reason) }).then(data),
  readiness: (id, params) => client.get(id ? `/rank-seasons/${id}/readiness` : '/rank-seasons/readiness', { params }).then(data),
  scheduler: () => client.get('/rank-seasons/scheduler').then(data),
  seasons: (sportId, params) => client.get(`/season-rankings/sports/${sportId}/seasons`, { params }).then(data),
  current: (sportId, params) => client.get(`/season-rankings/sports/${sportId}/current`, { params }).then(data),
  leaderboard: (id, params) => client.get(`/season-rankings/seasons/${id}/leaderboard`, { params }).then(data),
  mine: params => client.get('/season-rankings/me', { params }).then(data),
};
