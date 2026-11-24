import axios from 'axios';

const axiosClient = axios.create({
  baseURL: import.meta.env.VITE_API_BASE_URL || 'http://localhost:5170/api',
  headers: {
    'Content-Type': 'application/json',
  },
});

axiosClient.interceptors.request.use(
  (config) => {
    const token = localStorage.getItem('accessToken');

    if (token && token !== 'undefined' && token !== 'null') {
      config.headers.Authorization = `Bearer ${token}`;
    }

    return config;
  },
  (error) => Promise.reject(error)
);

axiosClient.interceptors.response.use(
  (response) => response,
  (error) => {
    // A rejected Google credential is distinct from an invalid SportHub bearer.
    // Keep the current session during failed reauthentication/linking; account/JWT
    // failures (including ACCOUNT_UNAVAILABLE) still use the existing logout path.
    const rejectedGoogleCredential = error.response?.data?.code === 'GOOGLE_TOKEN_INVALID'
      && ['/auth/google', '/auth/google/link'].includes(error.config?.url);
    if (error.response?.status === 401 && !rejectedGoogleCredential) {
      localStorage.removeItem('accessToken');
      localStorage.removeItem('user');

      const path = window.location.pathname;
      if (path !== '/login' && path !== '/register') {
        window.location.href = '/login';
      }
    }

    return Promise.reject(error);
  }
);

export default axiosClient;
