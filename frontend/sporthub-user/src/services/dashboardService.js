import axiosClient from '@/config/axiosClient';

export const getDashboard = (range = '7d') => axiosClient.get('/dashboard', { params: { range } }).then(response => response.data);
