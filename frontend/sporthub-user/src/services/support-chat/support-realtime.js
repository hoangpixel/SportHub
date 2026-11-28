import { HubConnectionBuilder, HttpTransportType, LogLevel } from '@microsoft/signalr';
import { createSupportRealtime } from './support-realtime-core.js';

const base = (import.meta.env.VITE_API_BASE_URL || 'http://localhost:5170/api').replace(/\/api\/?$/, '');
const manager = createSupportRealtime(accessTokenFactory => new HubConnectionBuilder()
  // Official held-request transport keeps JWTs in Authorization headers, never URL/access logs.
  // This is SignalR's managed transport, not an application-level message polling timer.
  .withUrl(`${base}/hubs/support`, { accessTokenFactory, transport: HttpTransportType.LongPolling, withCredentials: false })
  .withAutomaticReconnect([0, 2000, 10000, 30000]).configureLogging(LogLevel.None).build(),
  () => localStorage.getItem('accessToken'));

export function subscribeSupportRealtime(session, callback) {
  // Opt in only after the separately approved database migration and runtime configuration.
  if (import.meta.env.VITE_SUPPORT_REALTIME_ENABLED !== 'true') return () => {};
  return manager.subscribe(session, callback);
}
