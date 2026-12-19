import axios from 'axios';

const axiosClient = axios.create({
  baseURL: import.meta.env.VITE_API_BASE_URL || 'http://localhost:5170/api',
  headers: {
    'Content-Type': 'application/json',
  },
});

const requestSessions = new WeakMap();
const failedSessions = new WeakMap();
const notSent = new WeakSet();
// Called synchronously by Support adapters, before Axios's asynchronous interceptor chain.
// Identity stays in a closure, never a query/body/custom header or diagnostic field.
axiosClient.bindSupportSession = () => {
  const owner = localStorage.getItem('accessToken');
  return (config) => {
    const adapter = axios.getAdapter(config.adapter || axiosClient.defaults.adapter);
    return {
      ...config,
      adapter: (finalConfig) => {
        if (!owner || localStorage.getItem('accessToken') !== owner) {
          const error = new axios.CanceledError('Support session changed.');
          notSent.add(error);
          return Promise.reject(error);
        }
        // Last synchronous boundary before handing control to the actual transport adapter.
        finalConfig.headers.set('Authorization', `Bearer ${owner}`);
        requestSessions.set(finalConfig, owner);
        return adapter(finalConfig);
      },
    };
  };
};
axiosClient.isSupportNotSent = (error) => notSent.has(error);

axiosClient.interceptors.request.use(
  (config) => {
    const token = localStorage.getItem('accessToken');
    requestSessions.set(config, token);

    if (token && token !== 'undefined' && token !== 'null') {
      config.headers.Authorization = `Bearer ${token}`;
    }

    // Custom adapters may reject without error.config. Retain private provenance without
    // mutating the error or exposing credentials; this also preserves existing 401 behavior.
    const adapter = axios.getAdapter(config.adapter || axiosClient.defaults.adapter);
    config.adapter = async (finalConfig) => {
      try {
        return await adapter(finalConfig);
      } catch (error) {
        if (error && typeof error === 'object')
          failedSessions.set(
            error,
            requestSessions.has(finalConfig) ? requestSessions.get(finalConfig) : token
          );
        throw error;
      }
    };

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
    const rejectedGoogleCredential =
      error.response?.data?.code === 'GOOGLE_TOKEN_INVALID' &&
      ['/auth/google', '/auth/google/link'].includes(error.config?.url);
    const config = error.config;
    const knownFailure = error && typeof error === 'object' && failedSessions.has(error);
    const requestSession = knownFailure
      ? failedSessions.get(error)
      : config &&
        (requestSessions.has(config)
          ? requestSessions.get(config)
          : (config.headers?.get?.('Authorization') ?? config.headers?.Authorization)?.replace(
              /^Bearer /,
              ''
            ));
    const currentToken = localStorage.getItem('accessToken');
    if (
      error.response?.status === 401 &&
      !rejectedGoogleCredential &&
      (config || knownFailure) &&
      (requestSession ?? null) === currentToken
    ) {
      localStorage.removeItem('accessToken');
      localStorage.removeItem('user');

      const path = window.location.pathname;
      if (!error.config?.skipUnauthorizedRedirect && path !== '/login' && path !== '/register') {
        window.location.href = '/login';
      }
    }

    return Promise.reject(error);
  }
);

export default axiosClient;
