import axiosClient from '@/config/axiosClient';

export const getDashboard = (range = '7d', signal) =>
  axiosClient.get('/dashboard', { params: { range }, signal }).then((response) => response.data);
export const getDashboardCompetition = (signal) =>
  axiosClient.get('/dashboard/competition', { signal }).then((response) => response.data);
