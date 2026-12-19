# Support realtime and email rollout

This implementation is source/offline validated only. Do not start this source against an old
schema: message writes now stage an outbox record in the same transaction. Apply the separately
reviewed `20261128023345_AddSupportNotificationOutbox` migration before deployment. No migration
or email send is authorized by the implementation task.

## Configuration (key names only)

All flags default to false when absent. Use normal ASP.NET process environment configuration
(replace `:` by `__`), or private deployment configuration. In Development the local `.env`
loader also allowlists `SupportRealtime__Enabled` and `SupportNotifications__Enabled`, below
process/CLI overrides. Mail settings remain separate; this change does not enable SMTP.

- `SupportNotifications:Enabled`: enables the outbox dispatcher; keep false until schema approval.
- `SupportRealtime:Enabled`: admits authenticated hub connections and sends realtime hints.
- `SupportEmail:Enabled`: explicit email opt-in, independent of Password Reset.
- `SupportEmail:FrontendBaseUrl`: approved absolute HTTPS SportHub URL, without credentials,
  query or fragment. The email contains a conversation reference and a login/view link, no body.
- `MailTransport:Host`, `MailTransport:Port`, `MailTransport:Username`,
  `MailTransport:Password`, `MailTransport:FromAddress`: separate SMTP transport settings.
  STARTTLS is mandatory (`EnableSsl=true`); implicit TLS-only endpoints are not supported.
- Frontend `VITE_SUPPORT_REALTIME_ENABLED`: build-time explicit opt-in; default disabled.
- Existing `VITE_API_BASE_URL` and backend `Cors:AllowedOrigins` remain authoritative.

Local example for a migrated database: set `SupportRealtime__Enabled=true` on the API,
allow `http://localhost:5173` in `Cors__AllowedOrigins__0`, and set
`VITE_API_BASE_URL=http://localhost:5170/api` and `VITE_SUPPORT_REALTIME_ENABLED=true`
in the frontend environment. Restart the API and Vite after changing their settings.
The browser will negotiate at `http://localhost:5170/hubs/support/negotiate`.
With a same-origin deployment under `/sporthub`, use `VITE_API_BASE_URL=/sporthub/api` and
forward both `/sporthub/api` and `/sporthub/hubs/support` to the app. Use the deployment's
path-base handling consistently for both routes. Set `VITE_SUPPORT_HUB_URL` (HTTP(S), including
the full hub path) only when the hub is routed separately. Rebuild the frontend for production
settings. The proxy needs to pass `Authorization` and allow SignalR's held requests to finish.

PasswordReset/PasswordResetSmtp behavior, config and OTP queue are unchanged.

## Data and delivery contract

`SupportNotificationOutbox` references Message and Conversation, has a stable unique EventId,
unique MessageId, event type, UTC creation time and PENDING/EXPANDED state. The two new tables
have RESTRICT foreign keys. Delivery's composite OutboxId/MessageId FK binds it to the correct
outbox message. The database unique key `(MessageId, RecipientUserId, Channel)` enforces dedup.
No body, email snapshot, JWT, credentials or provider exception is stored in the tables.

The store stages the outbox at StageMessage, using temporary-key navigations and the existing
runner's single SaveChanges+commit. Rolled-back attempts leave no committed outbox. No external
side effect is performed in the retry callback. Existing lifecycle events and Version are unchanged.

The opt-in worker reads committed outbox rows, expands one at a time with READ COMMITTED and
`FOR UPDATE SKIP LOCKED`, then commits recipients and EXPANDED together. Recipient resolution
uses current Policy B. A customer message targets eligible ACTIVE operators; an operator message
targets the ACTIVE conversation owner. Sender is excluded. Assignment alone grants no access.
Eligibility is checked again immediately before each external dispatch; this is not linearizable
revocation. Revocation can race the final check and external delivery. Email omits private content.

Delivery acquisition is an atomic conditional UPDATE with a unique lease owner and two-minute
expiry. Acquisition first records LEASED (no external invocation). Expired LEASED is safe to
reacquire; an owned, unexpired conditional transition to SENDING gates every external invocation.
EMAIL SENDING is persisted before transport invocation. Success means SMTP acceptance
acknowledgement, not inbox placement/read acknowledgement. Any exception after invocation is
AMBIGUOUS; expired EMAIL SENDING also becomes AMBIGUOUS. Neither is automatically retried.
Only provably unsent pre-send config failures retry with bounded exponential backoff (five sends
maximum). FAILED/SUPPRESSED/AMBIGUOUS are terminal for automatic processing. No admin replay
endpoint or cleanup is included. Preserve ambiguous records for separately approved investigation.

Realtime sends minimal IDs/timestamp to server-selected, credential-current connections only.
REALTIME remains AWAITING_ACK until an authenticated, currently authorized recipient acknowledges
the EventId. SendAsync completion alone is not SENT. Lost ACK may redeliver; browser message-ID
dedup and authorized REST projections handle duplicates. Realtime retries are bounded, not an
offline user's durable push inbox; opening/reconnecting always performs REST resynchronization.

Creation, replies, assignment and status changes send a post-commit invalidation to currently
authorized connections even when the worker is disabled. Message hints include an ID for recipients
eligible for an unread indicator, shared with outbox deduplication. A former assignee outside the
current scope receives only a general inbox refresh signal, with no conversation identifier.
Reconnect GET corrects missed hints. A failed hint cannot change the committed workflow result.

## Browser transport and UI

The official `@microsoft/signalr` client uses managed LongPolling deliberately: JWT stays in the
Authorization header instead of a WebSocket/SSE URL query where normal HTTP access logs could
record it. No query-token authentication bypass, cookie auth or global Auth/Axios changes.
This is a held-request SignalR transport, not application message polling. WebSockets are not
enabled in this patch; review URL-token logging and proxy security separately before changing it.

One shared connection per credential/session among mounted Support consumers; logout/credential
rotation disposes it via existing session observation. Existing session detection interval remains;
each callback and token factory independently rejects a changed session immediately. Logger is off.
Reconnection refreshes inbox/detail via authorized GET. UI keeps drafts, bounded message order,
ExpectedVersion, synchronous write locks and unknown-outcome recovery. Notifications during a
mutation/unknown outcome defer refresh; they never replay a mutation or silently reconcile one.
Unread is session-only, clears on selection/session change, and is not cross-device read state.
Preview text is fetched through authorized REST, never carried in the event or email.

Initial deployment supports a single API process with an in-process connection registry. Delivery
leases serialize storage workers, but scale-out realtime routing/backplane is not implemented.

## Required manual acceptance (separate approvals)

1. Independently review the new migration/SQL; confirm existing schema at CP7, clean backup,
   writer quiescence and partial-MySQL-DDL recovery procedure. Do not replay old CP4–CP7 runners.
2. Separately approve/apply only the new migration. Verify tables, constraints, indexes and history.
3. Start with email disabled and worker/realtime enabled on the isolated acceptance DB. Test two
   authenticated browsers: create/reply, list preview/unread, refresh, reconnect and Customer B denial.
4. Test live grant/ownership/capability revocation, expired/refreshed credentials, multiple connections,
   message rollback/uncertain commit and worker restart/lease recovery. Offline doubles do not prove
   MySQL locking, isolation, FK, rollback or HTTP/JWT/CORS behavior.
5. Only after owner approves the complete resolved test-recipient set and test send, opt into
   SupportEmail with private config. Use isolated acceptance accounts with approved mailboxes;
   do not enable it against a pending backlog containing unapproved recipients.
   Confirm recipient policy, no body leakage, TLS, SMTP acknowledgement and ambiguous timeout
   handling. Never automatically resend an ambiguous message; do not claim exactly-once email.

No migration, startup, live browser message, real email, account fixture or seed was executed by
the offline implementation. Historical security suite results are not new runtime acceptance.
