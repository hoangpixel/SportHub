import client from '@/config/axiosClient';
import { voidReason } from './season-contract';

const data = (response) => response.data;
// Bound hung requests in this module; a timed-out mutation is never retried automatically.
const request = { timeout: 30000 };
const get = (url, params, timeout = request.timeout, signal) =>
  client.get(url, { params, timeout, signal }).then(data);
export const seasonService = {
  list: (params) => get('/rank-seasons', params),
  detail: (id, params) => get(`/rank-seasons/${id}`, params),
  preview: (id, params) => get(`/rank-seasons/${id}/finalize-preview`, params, 60000),
  completionPreview: (id, params) => get(`/rank-seasons/${id}/completion-preview`, params, 60000),
  complete: (id, intent) =>
    client.post(`/rank-seasons/${id}/complete`, intent, { timeout: 60000 }).then(data),
  finalize: (id, intent) =>
    client.post(`/rank-seasons/${id}/finalize`, intent, { timeout: 60000 }).then(data),
  create: (body) =>
    client
      .post('/rank-seasons', body, request)
      .then((response) => ({ ...response.data, httpStatus: response.status })),
  transition: (id, action, expectedVersion) => {
    if (!['activate', 'close'].includes(action)) throw new Error('Thao tác không được hỗ trợ.');
    return client.post(`/rank-seasons/${id}/${action}`, { expectedVersion }, request).then(data);
  },
  void: (id, reason) =>
    client.post(`/rank-seasons/${id}/void`, { reason: voidReason(reason) }, request).then(data),
  readiness: (id, params) =>
    get(id ? `/rank-seasons/${id}/readiness` : '/rank-seasons/readiness', params, 60000),
  scheduler: () => get('/rank-seasons/scheduler'),
  seasons: (sportId, params, signal) =>
    get(`/season-rankings/sports/${sportId}/seasons`, params, undefined, signal),
  current: (sportId, params) => get(`/season-rankings/sports/${sportId}/current`, params),
  leaderboard: (id, params) => get(`/season-rankings/seasons/${id}/leaderboard`, params),
  mine: (params) => get('/season-rankings/me', params),
  matches: (params) => get('/ranked-matches/me', params),
};
