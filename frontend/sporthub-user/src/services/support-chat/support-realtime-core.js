// Dependency injection keeps offline transport tests on the actual lifecycle implementation.
export function createSupportRealtime(
  makeConnection,
  currentSession,
  schedule = setTimeout,
  cancel = clearTimeout
) {
  let active = null;
  let stopping = Promise.resolve();
  function stop(entry) {
    if (entry.stopped) return entry.stopPromise;
    entry.stopped = true;
    cancel(entry.timer);
    entry.stopPromise = Promise.resolve(entry.connection.stop()).catch(() => {});
    // A new session/remount must not start while the previous transport is still stopping.
    stopping = Promise.all([stopping, entry.stopPromise]).then(() => {});
    return entry.stopPromise;
  }
  return {
    subscribe(session, listener) {
      if (!session || currentSession() !== session) return () => {};
      if (active && active.session !== session) {
        stop(active);
        active = null;
      }
      if (!active) {
        const entry = {
          session,
          listeners: new Set(),
          seen: new Set(),
          stopped: false,
          timer: null,
          starting: false,
        };
        const valid = () => !entry.stopped && currentSession() === session;
        const notify = (event) => {
          for (const callback of entry.listeners) {
            if (!valid()) break;
            callback(event);
          }
        };
        entry.connection = makeConnection(() =>
          valid() ? session : Promise.reject(new Error('Session changed'))
        );
        const messageChanged = ({ messageId, conversationId }) => {
          if (entry.seen.has(messageId)) return;
          entry.seen.add(messageId);
          if (entry.seen.size > 2048) entry.seen.delete(entry.seen.values().next().value);
          notify({ type: 'message', conversationId, messageId });
        };
        entry.connection.on('SupportMessageCreated', (event) => {
          if (
            !valid() ||
            !event ||
            !/^[a-f0-9]{32}$/.test(event.eventId) ||
            !Number.isSafeInteger(event.conversationId) ||
            event.conversationId <= 0 ||
            !Number.isSafeInteger(event.messageId) ||
            event.messageId <= 0 ||
            typeof event.timestamp !== 'string' ||
            !Number.isFinite(Date.parse(event.timestamp))
          )
            return;
          // ACK duplicates too; a lost ACK must not cause duplicate UI records.
          void entry.connection.invoke('Acknowledge', event.eventId).catch(() => {});
          messageChanged(event);
        });
        entry.connection.onreconnected(() => notify({ type: 'resync' }));
        entry.connection.on('SupportConversationChanged', (event) => {
          if (
            valid() &&
            event &&
            Number.isSafeInteger(event.conversationId) &&
            event.conversationId > 0 &&
            Number.isSafeInteger(event.version) &&
            event.version >= 0
          ) {
            if (Number.isSafeInteger(event.messageId) && event.messageId > 0) messageChanged(event);
            else notify({ type: 'changed', conversationId: event.conversationId });
          }
        });
        entry.connection.on('SupportInboxChanged', () => notify({ type: 'resync' }));
        let failures = 0;
        const queueStart = (delay) => {
          if (!valid() || entry.timer !== null || entry.starting) return;
          entry.timer = schedule(() => {
            entry.timer = null;
            return start();
          }, delay);
        };
        const start = async () => {
          if (!valid() || entry.starting) return;
          entry.starting = true;
          let failed = false;
          try {
            await stopping;
            if (!valid()) return;
            await entry.connection.start();
            failures = 0;
            if (valid()) notify({ type: 'resync' });
            else stop(entry);
          } catch {
            failed = true;
          } finally {
            entry.starting = false;
          }
          // onclose may fire inside a failed start. This is the sole retry owner for that path.
          if (failed && valid() && failures++ < 5) queueStart(Math.min(30000, 1000 * 2 ** failures));
        };
        entry.connection.onclose(() => {
          if (valid() && !entry.starting) queueStart(3000);
        });
        entry.wake = () => {
          if (entry.connection.state === 'Disconnected') {
            failures = 0;
            queueStart(0);
          }
        };
        active = entry;
        // Defer start until the first listener is installed.
        queueStart(0);
      }
      const entry = active;
      entry.listeners.add(listener);
      return () => {
        entry.listeners.delete(listener);
        if (!entry.listeners.size) {
          stop(entry);
          if (active === entry) active = null;
        }
      };
    },
    online() {
      active?.wake();
    },
  };
}
