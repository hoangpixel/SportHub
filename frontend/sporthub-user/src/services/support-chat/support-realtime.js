import { HubConnectionBuilder, HttpTransportType, LogLevel } from '@microsoft/signalr';
import axiosClient from '../../config/axiosClient.js';
import { createSupportRealtime } from './support-realtime-core.js';
import { supportHubUrl } from './support-hub-url.js';

const manager = createSupportRealtime(
  (accessTokenFactory) =>
    new HubConnectionBuilder()
      // Official held-request transport keeps JWTs in Authorization headers, never URL/access logs.
      // This is SignalR's managed transport, not an application-level message polling timer.
      .withUrl(
        supportHubUrl(
          axiosClient.defaults.baseURL,
          import.meta.env.VITE_SUPPORT_HUB_URL,
          window.location.href
        ),
        { accessTokenFactory, transport: HttpTransportType.LongPolling, withCredentials: false }
      )
      .withAutomaticReconnect([0, 2000, 10000, 30000])
      .configureLogging(LogLevel.None)
      .build(),
  () => localStorage.getItem('accessToken')
);

export function subscribeSupportRealtime(session, callback) {
  if (!session || import.meta.env.VITE_SUPPORT_REALTIME_ENABLED !== 'true') return () => {};
  let timer;
  let events = [];
  let unsubscribe;
  try {
    unsubscribe = manager.subscribe(session, (event) => {
      events.push(event);
      if (timer !== undefined) return;
      timer = setTimeout(() => {
        timer = undefined;
        const batch = events;
        events = [];
        if (localStorage.getItem('accessToken') === session) void callback({ type: 'batch', events: batch });
      }, 100);
    });
  } catch {
    return () => {};
  } // A misconfigured optional hub must leave REST usable.
  const online = () => manager.online();
  window.addEventListener('online', online);
  return () => {
    clearTimeout(timer);
    window.removeEventListener('online', online);
    unsubscribe();
  };
}
