import { Select2 } from '@/components/ui/select2';
import { useEffect, useLayoutEffect, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import { PageHeader } from '@/components/shared';
import { getAuthClaims } from '@/services/authz';
import staffChatService from '@/services/support-chat/staffChatService';
import { supportText, supportReason } from '@/services/support-chat/support-contract';
import { subscribeSupportRealtime } from '@/services/support-chat/support-realtime';
import {
  SupportIcon,
  SupportAvatar,
  SupportStatus,
  SupportTime,
  SupportEmpty,
  supportSubjects,
  supportName,
} from '@/components/support/support-ui';

const role = (claims, name) => claims.roles?.some((value) => value.replace(/^ROLE_/, '') === name);
const permission = (claims, name) => claims.permissions?.includes(name) === true;
// Navigation/UI hints only. ACTIVE, exact grants and OWNER ownership are backend authority.
export function supportOperatorEligible(claims) {
  if (!claims.isAuthenticated) return false;
  if (role(claims, 'ADMIN')) return true;
  const scoped = permission(claims, 'VIEW_SUPPORT') || permission(claims, 'MANAGE_SUPPORT');
  const general = permission(claims, 'VIEW_GENERAL_SUPPORT') || permission(claims, 'MANAGE_GENERAL_SUPPORT');
  return (role(claims, 'STAFF') && (scoped || general)) || (role(claims, 'OWNER') && scoped);
}
function actorId(claims) {
  const value = String(claims.userId ?? '');
  const id = /^[1-9]\d*$/.test(value) ? Number(value) : NaN;
  return Number.isSafeInteger(id) && id <= 2147483647 ? id : null;
}
function capabilities(claims, conversation) {
  if (!conversation || !supportOperatorEligible(claims)) return {};
  const admin = role(claims, 'ADMIN');
  const scoped = conversation.venueId != null || conversation.tournamentId != null;
  const reply =
    admin ||
    (scoped
      ? permission(claims, 'MANAGE_SUPPORT')
      : role(claims, 'STAFF') && permission(claims, 'MANAGE_GENERAL_SUPPORT'));
  const manage = admin || (scoped && role(claims, 'OWNER') && permission(claims, 'MANAGE_SUPPORT'));
  const mine = conversation.assignedStaff?.id === actorId(claims);
  return {
    reply: reply && conversation.status !== 'CLOSED',
    manage,
    claim: reply && conversation.status !== 'CLOSED' && (!conversation.assignedStaff || mine || manage),
    status: manage || (reply && mine),
  };
}
const sessionNow = () => (getAuthClaims().isAuthenticated ? localStorage.getItem('accessToken') : null);
const validVersion = (value) => Number.isSafeInteger(value) && value >= 0;
const statusLabel = { OPEN: 'Đang mở', RESOLVED: 'Đã xử lý', CLOSED: 'Đã đóng' };
// Support timestamps are stored in UTC. MySQL can return them without an offset on read.
const supportUtc = (value) => value && (/(?:Z|[+-]\d{2}:\d{2})$/i.test(value) ? value : `${value}Z`);
const button = 'support-button';
const input = 'support-input';
const errorText = (error) =>
  ({
    400: 'Thông tin không hợp lệ. Hãy kiểm tra nội dung và lý do.',
    401: 'Phiên đăng nhập không còn hợp lệ.',
    403: 'Quyền truy cập đã bị từ chối. Dữ liệu được ẩn.',
    404: 'Hội thoại không còn tồn tại.',
    409: 'Xung đột trạng thái. Hãy kiểm tra dữ liệu vừa tải lại trước khi gửi tiếp.',
  })[error?.status] || 'Không thể xác nhận kết quả. Không tự động gửi lại thao tác.';

export default function MessagesPage() {
  const [, observe] = useState(sessionNow);
  useEffect(() => {
    const sync = () => observe(sessionNow());
    window.addEventListener('storage', sync);
    window.addEventListener('focus', sync);
    const timer = window.setInterval(sync, 250);
    return () => {
      window.clearInterval(timer);
      window.removeEventListener('storage', sync);
      window.removeEventListener('focus', sync);
    };
  }, []);
  const session = sessionNow();
  const claims = getAuthClaims();
  if (!session)
    return (
      <p>
        Vui lòng <Link to="/login">đăng nhập</Link>.
      </p>
    );
  if (!supportOperatorEligible(claims)) return <p role="alert">Bạn không có quyền mở mục hỗ trợ.</p>;
  return <OperatorSupport key={session} session={session} />;
}

function OperatorSupport({ session }) {
  const [unread, setUnread] = useState({}),
    [previews, setPreviews] = useState({});
  const realtime = useRef(null),
    realtimeDirty = useRef(false),
    refreshing = useRef(false);
  const [refreshRevision, setRefreshRevision] = useState(0);
  const [inbox, setInbox] = useState(null),
    [detail, setDetail] = useState(null),
    [messages, setMessages] = useState(null);
  const [recent, setRecent] = useState([]),
    [filter, setFilter] = useState('');
  const [openCount, setOpenCount] = useState(null),
    [history, setHistory] = useState(null);
  const [olderMessages, setOlderMessages] = useState(null),
    [olderLoading, setOlderLoading] = useState(false);
  const [actionOpen, setActionOpen] = useState(false);
  const [transferTarget, setTransferTarget] = useState('');
  const timeline = useRef(null),
    timelinePosition = useRef(null),
    nearBottom = useRef(true),
    lastTimelineId = useRef(null);
  const [search, setSearch] = useState(''),
    [createOpen, setCreateOpen] = useState(false);
  const [loading, setLoading] = useState(false),
    [pending, setPending] = useState(false);
  const [draft, setDraftState] = useState(''),
    [reason, setReason] = useState(''),
    [nextStatus, setNextStatus] = useState('RESOLVED');
  const draftRef = useRef('');
  const [notice, setNotice] = useState(''),
    [blocked, setBlocked] = useState(false);
  const [unknown, setUnknownState] = useState(null),
    [reviewed, setReviewed] = useState(false);
  const [actionRevision, setActionRevision] = useState(0),
    actionRevisionRef = useRef(0);
  const mounted = useRef(false),
    epoch = useRef(0),
    selected = useRef(null),
    controllers = useRef(new Set());
  const lock = useRef(null),
    unknownRef = useRef(null),
    blockedRef = useRef(false),
    detailRef = useRef(null);
  const claims = getAuthClaims(),
    id = actorId(claims),
    caps = capabilities(claims, detail);
  function setDraft(value) {
    draftRef.current = value;
    setDraftState(value);
  }
  function setUnknown(value) {
    unknownRef.current = value;
    setUnknownState(value);
  }
  function invalidate() {
    epoch.current++;
    for (const controller of controllers.current) controller.abort();
    controllers.current.clear();
  }
  function current(generation, conversationId) {
    return (
      mounted.current &&
      !blockedRef.current &&
      sessionNow() === session &&
      supportOperatorEligible(getAuthClaims()) &&
      epoch.current === generation &&
      selected.current === conversationId
    );
  }
  function clear() {
    setInbox(null);
    setDetail(null);
    detailRef.current = null;
    setMessages(null);
    setRecent([]);
    selected.current = null;
  }
  function showFailure(error, generation, conversationId, mutation = false, reconciling = false) {
    if (!current(generation, conversationId)) return;
    if (error?.code === 'CANCELED' && !mutation) return;
    setNotice(errorText(error));
    setLoading(false);
    if (error?.status === 404 && reconciling && unknownRef.current?.id === conversationId) {
      // A missing read is not evidence of rollback. Remove server data, retain only the
      // session-owned draft/reason and unresolved ID, and keep all sending locked.
      invalidate();
      clear();
      setReviewed(false);
      setUnknown({ id: conversationId, missing: true });
      setNotice(
        'Không tìm thấy hội thoại khi đối soát. 404 không chứng minh thao tác đã rollback. Không gửi lại tự động.'
      );
      return;
    }
    if ([401, 403, 404].includes(error?.status)) {
      setUnread({});
      setPreviews({});
      invalidate();
      clear();
      setDraft('');
      setReason('');
      if (error.status !== 404) {
        blockedRef.current = true;
        setBlocked(true);
        setUnknown(null);
      }
    } else if (mutation && error?.outcomeUnknown) {
      setUnknown({ id: conversationId });
      setReviewed(false);
    }
  }
  async function readInbox(page = 0, status = filter, append = false) {
    if (lock.current || blockedRef.current) return;
    invalidate();
    if (!append) {
      selected.current = null;
      clear();
    }
    setLoading(true);
    const generation = epoch.current,
      activeId = selected.current,
      controller = new AbortController();
    controllers.current.add(controller);
    try {
      if (!current(generation, activeId)) return;
      const result = await staffChatService.getConversations({
        page,
        size: 10,
        ...(status ? { status } : {}),
        signal: controller.signal,
      });
      if (current(generation, activeId)) {
        setInbox((previous) =>
          append && previous
            ? {
                ...result,
                loadedThrough: result.number,
                content: [
                  ...new Map([...previous.content, ...result.content].map((row) => [row.id, row])).values(),
                ],
              }
            : result
        );
        return true;
      }
    } catch (error) {
      showFailure(error, generation, activeId);
    } finally {
      controllers.current.delete(controller);
      if (mounted.current && epoch.current === generation) setLoading(false);
    }
    return false;
  }
  async function readDetail(conversationId, page = 0, reconciling = false, background = false) {
    invalidate();
    if (selected.current !== conversationId) {
      setOlderMessages(null);
      setHistory(null);
      setActionOpen(false);
      setTransferTarget('');
      timelinePosition.current = null;
    }
    selected.current = conversationId;
    if (!background) {
      setDetail(null);
      detailRef.current = null;
      setMessages(null);
      setRecent([]);
      setLoading(true);
    }
    const generation = epoch.current,
      controller = new AbortController();
    controllers.current.add(controller);
    try {
      if (!current(generation, conversationId)) return false;
      const conversation = await staffChatService.getConversation(conversationId, {
        signal: controller.signal,
      });
      if (!current(generation, conversationId)) return false;
      const result = await staffChatService.getMessages(conversationId, {
        page,
        size: 30,
        signal: controller.signal,
      });
      if (!current(generation, conversationId) || (background && lock.current)) return false;
      detailRef.current = conversation;
      setDetail(conversation);
      setNextStatus(conversation.status);
      setMessages(result);
      return true;
    } catch (error) {
      showFailure(error, generation, conversationId, false, reconciling);
    } finally {
      controllers.current.delete(controller);
      if (mounted.current && epoch.current === generation) setLoading(false);
    }
    return false;
  }
  useEffect(() => {
    mounted.current = true;
    void readInbox();
    return () => {
      mounted.current = false;
      invalidate();
    };
  }, []);

  realtime.current = async (event) => {
    if (!mounted.current || sessionNow() !== session || blockedRef.current) return;
    const events = event.type === 'batch' ? event.events : [event];
    const activeId = selected.current;
    const latestByConversation = new Map();
    const increments = {};
    for (const item of events) {
      if (item.type !== 'message') continue;
      latestByConversation.set(item.conversationId, item);
      if (item.conversationId !== activeId)
        increments[item.conversationId] = (increments[item.conversationId] || 0) + 1;
    }
    if (Object.keys(increments).length)
      setUnread((previous) => {
        const next = { ...previous };
        for (const id of Object.keys(increments)) next[id] = (next[id] || 0) + increments[id];
        return next;
      });
    if (lock.current || unknownRef.current || loading || refreshing.current) {
      realtimeDirty.current = true;
      return;
    }
    realtimeDirty.current = false;
    refreshing.current = true;
    let generation = epoch.current;
    const controller = new AbortController();
    try {
      if (activeId && events.some((item) => item.type === 'resync' || item.conversationId === activeId)) {
        const refresh = readDetail(activeId, 0, false, true);
        generation = epoch.current;
        await refresh;
      }
      if (!current(generation, activeId) || lock.current || unknownRef.current) return;
      controllers.current.add(controller);
      const result = await staffChatService.getConversations({
        page: 0,
        size: 10,
        ...(filter ? { status: filter } : {}),
        signal: controller.signal,
      });
      if (!current(generation, activeId) || lock.current || unknownRef.current) return;
      setInbox((previous) =>
        previous?.loadedThrough && !events.some((item) => item.type === 'resync')
          ? {
              ...previous,
              totalElements: result.totalElements,
              content: [
                ...result.content,
                ...previous.content.filter(
                  (row) =>
                    !result.content.some((currentRow) => currentRow.id === row.id) &&
                    !events.some((item) => item.conversationId === row.id)
                ),
              ],
            }
          : result
      );
      const visibleIds = new Set(result.content.map((item) => item.id));
      for (const id of latestByConversation.keys()) {
        if (!visibleIds.has(id) || !current(generation, activeId) || lock.current || unknownRef.current)
          continue;
        try {
          const latest = await staffChatService.getMessages(id, {
            page: 0,
            size: 1,
            signal: controller.signal,
          });
          if (current(generation, activeId) && !(lock.current || unknownRef.current))
            setPreviews((previous) => ({ ...previous, [id]: latest.content[0]?.content || '' }));
        } catch {
          if (current(generation, activeId)) setPreviews((previous) => ({ ...previous, [id]: '' }));
        }
      }
    } catch (error) {
      showFailure(error, generation, activeId);
    } finally {
      controllers.current.delete(controller);
      refreshing.current = false;
      if (mounted.current && realtimeDirty.current) setRefreshRevision((value) => value + 1);
    }
  };
  useEffect(() => subscribeSupportRealtime(session, (event) => void realtime.current?.(event)), [session]);
  useEffect(() => {
    if (detail?.id)
      setUnread((value) => {
        if (!value[detail.id]) return value;
        const next = { ...value };
        delete next[detail.id];
        return next;
      });
  }, [detail?.id]);
  useEffect(() => {
    if (!pending && !unknown && !loading && !refreshing.current && realtimeDirty.current)
      void realtime.current?.({ type: 'resync' });
  }, [pending, unknown, loading, refreshRevision]);

  async function mutate(kind, event, targetStatus = nextStatus) {
    event?.preventDefault();
    const conversation = detailRef.current,
      conversationId = selected.current,
      generation = epoch.current;
    if (
      actionRevision !== actionRevisionRef.current ||
      lock.current ||
      unknownRef.current ||
      loading ||
      !conversation ||
      conversation.id !== conversationId ||
      !validVersion(conversation.version) ||
      !current(generation, conversationId)
    )
      return;
    const actor = getAuthClaims(),
      hints = capabilities(actor, conversation),
      actorNumber = actorId(actor);
    let payload, context;
    try {
      if (kind === 'reply') {
        if (!hints.reply) return;
        payload = { content: supportText(draftRef.current, 10000), expectedVersion: conversation.version };
      } else if (kind === 'claim' || kind === 'transfer') {
        const target = kind === 'claim' ? actorNumber : actorId({ userId: transferTarget });
        if (!target || (kind === 'claim' ? !hints.claim : !hints.manage || conversation.status === 'CLOSED'))
          return;
        const previous = conversation.assignedStaff?.id ?? null;
        if (kind === 'transfer' && (!previous || previous === target)) return;
        const value = supportReason(
          reason === '' ? undefined : reason,
          previous != null && previous !== target
        );
        payload = {
          staffId: target,
          expectedVersion: conversation.version,
          ...(value === undefined ? {} : { reason: value }),
        };
        context = { previousAssigneeId: previous };
      } else {
        if (!hints.status || !['OPEN', 'RESOLVED', 'CLOSED'].includes(targetStatus)) return;
        if (
          targetStatus !== conversation.status &&
          ((targetStatus === 'OPEN' && !hints.manage) ||
            (conversation.status === 'CLOSED' && targetStatus !== 'OPEN'))
        )
          return;
        const value = supportReason(
          reason === '' ? undefined : reason,
          targetStatus === 'OPEN' && conversation.status !== 'OPEN'
        );
        payload = {
          status: targetStatus,
          expectedVersion: conversation.version,
          ...(value === undefined ? {} : { reason: value }),
        };
        context = { previousStatus: conversation.status };
      }
    } catch {
      setNotice(
        'Nội dung tối đa 10.000, lý do tối đa 500 ký tự; lý do không được trống khi mở lại hoặc nhận thay người khác.'
      );
      return;
    }
    const operation = { id: conversationId };
    lock.current = operation;
    actionRevisionRef.current++;
    setActionRevision(actionRevisionRef.current);
    setPending(true);
    setNotice('');
    try {
      const result =
        kind === 'reply'
          ? await staffChatService.sendMessage(conversationId, payload)
          : kind === 'claim' || kind === 'transfer'
            ? await staffChatService.assignConversation(conversationId, payload, context)
            : await staffChatService.updateConversationStatus(conversationId, payload, context);
      if (!current(generation, conversationId)) return;
      const updated = kind === 'reply' ? result.conversation : result;
      detailRef.current = updated;
      setDetail(updated);
      setNextStatus(updated.status);
      // Do not invent new totals or retain a row outside a filtered inbox after transition.
      setInbox(
        (previous) =>
          previous && {
            ...previous,
            content: previous.content.flatMap((item) => {
              if (item.id !== updated.id) return [item];
              return !filter || updated.status === filter ? [updated] : [];
            }),
          }
      );
      if (kind === 'reply') {
        setDraft('');
        setRecent((previous) =>
          [result.message, ...previous.filter((item) => item.id !== result.message.id)].slice(0, 30)
        );
      } else {
        setReason('');
        setTransferTarget('');
      }
    } catch (error) {
      if (!current(generation, conversationId)) return;
      showFailure(error, generation, conversationId, true);
      if (error?.status === 409) await readDetail(conversationId);
    } finally {
      if (lock.current === operation) {
        lock.current = null;
        actionRevisionRef.current++;
        if (mounted.current) {
          setActionRevision(actionRevisionRef.current);
          setPending(false);
        }
      }
    }
  }
  async function reconcile() {
    if (lock.current || !unknownRef.current) return;
    setReviewed(false);
    const generationBefore = epoch.current;
    const ok = await readDetail(unknownRef.current.id, 0, true);
    if (ok && current(generationBefore + 1, selected.current) && unknownRef.current) {
      setUnknown({ id: unknownRef.current.id });
      setReviewed(true);
    }
  }
  function discardMissingContext() {
    if (lock.current || loading || !unknownRef.current?.missing || !current(epoch.current, null)) return;
    // Explicitly discard local context, never replay or claim the original write failed.
    invalidate();
    clear();
    setUnknown(null);
    setReviewed(false);
    setDraft('');
    setReason('');
    actionRevisionRef.current++;
    setActionRevision(actionRevisionRef.current);
    setNotice(
      'Đã bỏ bản nháp và rời ngữ cảnh chưa xác định kết quả; không xác nhận rollback, không gửi lại thao tác.'
    );
    void readInbox(0);
  }

  async function showCreated(result) {
    setCreateOpen(false);
    setNotice('Đã tạo và gửi tin nhắn.');
    setFilter('');
    const generation = epoch.current + 1;
    await readInbox(0, '');
    if (current(generation, null)) void readDetail(result.id);
  }
  useEffect(() => {
    if (blocked || !staffChatService.getOpenCount) return;
    const controller = new AbortController();
    void staffChatService
      .getOpenCount(controller.signal)
      .then((count) => {
        if (!controller.signal.aborted && sessionNow() === session) setOpenCount(count);
      })
      .catch(() => {});
    return () => controller.abort();
  }, [blocked, session, inbox, detail?.status]);

  const detailId = detail?.id;
  useEffect(() => {
    if (!detailId || !staffChatService.getEvents) return;
    const controller = new AbortController();
    const generation = epoch.current;
    void staffChatService
      .getEvents(detailId, { page: 0, size: 30, signal: controller.signal })
      .then((result) => {
        if (!controller.signal.aborted && current(generation, detailId))
          setHistory((previous) =>
            previous?.id === detailId && previous.number > 0
              ? {
                  ...previous,
                  content: [
                    ...new Map(
                      [...result.content, ...previous.content].map((item) => [item.id, item])
                    ).values(),
                  ],
                }
              : { ...result, id: detailId }
          );
      })
      .catch(() => {});
    return () => controller.abort();
  }, [detailId, detail?.version]);

  async function loadOlder(kind) {
    const id = selected.current;
    const source = kind === 'message' ? olderMessages || messages : history;
    if (!source || source.last || olderLoading || !current(epoch.current, id)) return;
    const generation = epoch.current,
      controller = new AbortController();
    controllers.current.add(controller);
    setOlderLoading(true);
    try {
      const fetchPage = kind === 'message' ? staffChatService.getMessages : staffChatService.getEvents;
      const result = await fetchPage(id, { page: source.number + 1, size: 30, signal: controller.signal });
      if (!current(generation, id)) return;
      if (timeline.current)
        timelinePosition.current = {
          id,
          top: timeline.current.scrollTop,
          height: timeline.current.scrollHeight,
        };
      const earlier = kind === 'message' ? (olderMessages?.content ?? []) : (history?.content ?? []);
      const page = { ...result, id, content: [...earlier, ...result.content] };
      if (kind === 'message') setOlderMessages(page);
      else setHistory(page);
    } catch (error) {
      showFailure(error, generation, id);
    } finally {
      controllers.current.delete(controller);
      if (mounted.current) setOlderLoading(false);
    }
  }

  useLayoutEffect(() => {
    const pane = timeline.current;
    if (!pane || !detailId) return;
    const anchor = timelinePosition.current;
    if (anchor?.id === detailId) {
      pane.scrollTop = anchor.top + pane.scrollHeight - anchor.height;
      timelinePosition.current = null;
    } else if (lastTimelineId.current !== detailId || nearBottom.current) {
      pane.scrollTop = pane.scrollHeight;
      nearBottom.current = true;
    }
    lastTimelineId.current = detailId;
  }, [detailId, messages, recent, olderMessages, history]);

  // A child-only update (for example an old mutation's finally) may render before the
  // parent's observer runs. Never expose this subtree's state under another credential.
  if (sessionNow() !== session || !supportOperatorEligible(getAuthClaims()))
    return <p role="status">Phiên hỗ trợ đã thay đổi. Đang chờ đồng bộ đăng nhập.</p>;
  const valid = detail && validVersion(detail.version);
  const busy = pending || loading || !!unknown;
  const shown = [
    ...new Map(
      [...(olderMessages?.content ?? []), ...(messages?.content ?? []), ...recent].map((item) => [
        item.id,
        item,
      ])
    ).values(),
  ];
  const timelineItems = [
    ...shown.map((item) => ({ kind: 'message', item, at: supportUtc(item.sentAt) })),
    ...(history && history.id === detailId ? history.content : []).map((item) => ({
      kind: 'event',
      item,
      at: supportUtc(item.createdAt),
    })),
  ].sort((a, b) => Date.parse(a.at) - Date.parse(b.at) || a.item.id - b.item.id);
  const openLabel = openCount ?? (filter === 'OPEN' ? inbox?.totalElements : null);
  const title = (item) => item.customer.fullName || item.customer.username || 'Khách hàng';
  const matching = (inbox?.content || []).filter((item) =>
    `${title(item)} ${item.customer.username} ${item.subject || ''} ${item.id}`
      .toLocaleLowerCase('vi')
      .includes(search.toLocaleLowerCase('vi'))
  );
  const canCreate =
    role(claims, 'ADMIN') ||
    permission(claims, 'MANAGE_SUPPORT') ||
    (role(claims, 'STAFF') && permission(claims, 'MANAGE_GENERAL_SUPPORT'));
  return (
    <div className="support-workspace support-admin-page flex flex-col gap-6">
      <PageHeader
        title="Tin nhắn khách hàng"
        description="Theo dõi và hỗ trợ khách hàng qua hệ thống SportHub."
      >
        <span className="admin-support-open">
          <span aria-hidden="true" />
          {openLabel ?? '—'} yêu cầu đang mở
        </span>
      </PageHeader>
      {notice && (
        <p role="alert" className="support-alert">
          {notice}
        </p>
      )}
      {unknown && (
        <div role="alert" className="support-alert">
          <p>Chưa xác nhận kết quả. Giữ bản nháp và đối soát trước khi gửi tiếp; không tự động gửi lại.</p>
          {unknown.missing && (
            <div className="my-3 space-y-2">
              <p>Ngữ cảnh chưa xác định kết quả: hội thoại #{unknown.id}. Thông tin hội thoại đã được ẩn.</p>
              <label className="support-field">
                Bản nháp chưa gửi
                <textarea aria-label="Bản nháp chưa gửi" className={input} readOnly value={draft} />
              </label>
              {reason && (
                <label className="support-field">
                  Lý do chưa gửi
                  <textarea aria-label="Lý do chưa gửi" className={input} readOnly value={reason} />
                </label>
              )}
              <p>
                Nút bên dưới sẽ bỏ bản nháp và ngữ cảnh cục bộ. Kết quả thao tác trước đó vẫn chưa được xác
                nhận.
              </p>
              <button
                className={button}
                disabled={pending || loading || blocked}
                onClick={discardMissingContext}
              >
                Bỏ bản nháp và về inbox
              </button>
            </div>
          )}
          <button className={button} disabled={pending || loading || blocked} onClick={reconcile}>
            Tải lại để đối soát
          </button>
          {reviewed && (
            <button
              className={button}
              onClick={() => {
                setUnknown(null);
                setReviewed(false);
              }}
            >
              Tôi đã kiểm tra, cho phép thao tác tiếp
            </button>
          )}
        </div>
      )}
      {!blocked && (
        <div className="support-admin-grid" inert={createOpen}>
          <aside className="support-inbox" aria-label="Hộp thư hỗ trợ">
            <div className="support-inbox-tools">
              <label className="support-field">
                Tìm hội thoại
                <div className="support-search">
                  <SupportIcon name="search" />
                  <input
                    aria-label="Tìm hội thoại trong trang"
                    className={input}
                    placeholder="Tìm khách hàng / chủ đề..."
                    value={search}
                    onChange={(event) => setSearch(event.target.value)}
                    maxLength={100}
                  />
                </div>
              </label>
              {canCreate ? (
                <button
                  type="button"
                  className={`${button} support-button-primary`}
                  disabled={busy}
                  onClick={() => setCreateOpen(true)}
                >
                  <SupportIcon name="plus" />
                  Tạo cuộc hội thoại
                </button>
              ) : (
                <p className="text-xs text-muted-foreground">
                  Chế độ chỉ xem: bạn không có quyền tạo hội thoại.
                </p>
              )}
              <label className="support-field">
                Lọc trạng thái
                <Select2
                  aria-label="Trạng thái inbox"
                  className={input}
                  value={filter}
                  disabled={pending || !!unknown}
                  onChange={(event) => {
                    setFilter(event.target.value);
                    setDraft('');
                    setReason('');
                    void readInbox(0, event.target.value);
                  }}
                >
                  <option value="">Tất cả trạng thái</option>
                  {Object.entries(statusLabel).map(([value, label]) => (
                    <option key={value} value={value}>
                      {value === 'OPEN' ? 'Đang xử lý' : label}
                    </option>
                  ))}
                </Select2>
              </label>
            </div>
            <div className="support-inbox-scroll" aria-busy={loading}>
              {loading && !detail && (
                <p role="status" className="p-4 text-xs text-muted-foreground">
                  Đang tải…
                </p>
              )}
              {inbox && (
                <>
                  {inbox.empty ? (
                    <SupportEmpty title="Không có yêu cầu hỗ trợ.">
                      Các hội thoại bạn được phép xem sẽ xuất hiện ở đây.
                    </SupportEmpty>
                  ) : (
                    matching.length === 0 && (
                      <SupportEmpty title="Không tìm thấy hội thoại">
                        Thử từ khóa khác hoặc chuyển trang.
                      </SupportEmpty>
                    )
                  )}
                  {matching.map((item) => (
                    <button
                      key={item.id}
                      type="button"
                      data-conversation-id={item.id}
                      aria-current={selected.current === item.id}
                      disabled={pending || !!unknown}
                      className="support-conversation-row"
                      onClick={() => {
                        setNotice('');
                        setDraft('');
                        setReason('');
                        void readDetail(item.id);
                      }}
                    >
                      <SupportAvatar person={item.customer} />
                      <span className="support-row-copy">
                        <span className="support-row-heading">
                          <strong>{title(item)}</strong>
                          <SupportTime value={supportUtc(item.lastMessageAt ?? item.updatedAt)} />
                        </span>
                        <span className="support-row-subject">
                          #{item.id} — {item.subject ?? 'Yêu cầu hỗ trợ'}
                        </span>
                        {previews[item.id] && (
                          <span className="support-row-subject">{previews[item.id]}</span>
                        )}
                        <SupportStatus status={item.status} />
                        {unread[item.id] > 0 && (
                          <span className="support-status" aria-label="Tin nhắn chưa đọc">
                            {unread[item.id]} mới
                          </span>
                        )}
                      </span>
                    </button>
                  ))}
                </>
              )}
            </div>
            {inbox && !inbox.last && (
              <button
                type="button"
                className="admin-support-more"
                disabled={busy}
                onClick={() => void readInbox(inbox.number + 1, filter, true)}
              >
                Tải thêm hội thoại
              </button>
            )}
            {!inbox && notice && (
              <button
                type="button"
                className="admin-support-more"
                disabled={busy}
                onClick={() => void readInbox()}
              >
                Làm mới inbox
              </button>
            )}
          </aside>
          <section className="support-chat-main" aria-label="Nội dung hội thoại">
            {pending && (
              <p role="status" className="px-4 py-2 text-xs text-primary">
                Đang xử lý…
              </p>
            )}
            {!detail ? (
              <p className="admin-support-empty">
                {loading ? 'Đang tải hội thoại…' : 'Chọn một hội thoại để bắt đầu xử lý.'}
              </p>
            ) : (
              <>
                <header className="support-chat-header" data-active-conversation={detail.id}>
                  <div className="support-chat-person">
                    <SupportAvatar person={detail.customer} />
                    <div>
                      <h2>{title(detail)}</h2>
                      <p>
                        @{detail.customer.username} · {detail.subject ?? 'Yêu cầu hỗ trợ'}
                      </p>
                    </div>
                  </div>
                  <div className="admin-support-actions">
                    {caps.status && detail.status === 'OPEN' && (
                      <button
                        className={button}
                        disabled={busy || !valid}
                        onClick={() => void mutate('status', undefined, 'RESOLVED')}
                      >
                        Đã xử lý
                      </button>
                    )}
                    {caps.status && detail.status !== 'CLOSED' && (
                      <button
                        className={`${button} text-destructive`}
                        disabled={busy || !valid}
                        onClick={() => void mutate('status', undefined, 'CLOSED')}
                      >
                        Đóng
                      </button>
                    )}
                    {caps.manage && detail.status === 'CLOSED' && (
                      <button
                        className={button}
                        disabled={busy || !valid}
                        onClick={() => {
                          setNextStatus('OPEN');
                          setActionOpen(true);
                        }}
                      >
                        Mở lại
                      </button>
                    )}
                    {caps.claim && (
                      <button
                        className={button}
                        disabled={busy || !valid || !id}
                        onClick={() => void mutate('claim')}
                      >
                        Nhận xử lý
                      </button>
                    )}
                    {caps.manage && detail.assignedStaff && detail.status !== 'CLOSED' && (
                      <button
                        className={button}
                        disabled={busy || !valid}
                        onClick={() => setActionOpen(true)}
                      >
                        Chuyển giao
                      </button>
                    )}
                  </div>
                </header>
                {(caps.claim || caps.status) && (
                  <details
                    className="admin-support-options"
                    open={actionOpen}
                    onToggle={(event) => setActionOpen(event.currentTarget.open)}
                  >
                    <summary>Tùy chọn xử lý</summary>
                    <label className="support-field">
                      Lý do
                      <textarea
                        aria-label="Lý do"
                        className={input}
                        placeholder="Lý do thay đổi, nếu cần…"
                        maxLength={500}
                        value={reason}
                        disabled={pending}
                        onChange={(event) => setReason(event.target.value)}
                      />
                    </label>
                    {caps.manage && detail.assignedStaff && detail.status !== 'CLOSED' && (
                      <div className="admin-support-actions">
                        <label className="support-field">
                          Mã nhân viên nhận chuyển giao
                          <input
                            inputMode="numeric"
                            className={input}
                            value={transferTarget}
                            disabled={pending}
                            onChange={(event) => setTransferTarget(event.target.value)}
                          />
                        </label>
                        <button
                          type="button"
                          className={button}
                          disabled={busy || !valid || !reason.trim() || !actorId({ userId: transferTarget })}
                          onClick={() => void mutate('transfer')}
                        >
                          Xác nhận chuyển giao
                        </button>
                      </div>
                    )}
                    {caps.status && (
                      <div className="admin-support-actions">
                        <label className="support-field">
                          Trạng thái mới
                          <Select2
                            aria-label="Trạng thái mới"
                            className={input}
                            value={nextStatus}
                            disabled={pending}
                            onChange={(event) => setNextStatus(event.target.value)}
                          >
                            {Object.entries(statusLabel)
                              .filter(
                                ([value]) =>
                                  value === detail.status ||
                                  (value === 'OPEN' ? caps.manage : detail.status !== 'CLOSED')
                              )
                              .map(([value, label]) => (
                                <option key={value} value={value}>
                                  {label}
                                </option>
                              ))}
                          </Select2>
                        </label>
                        <button
                          type="button"
                          className={button}
                          disabled={busy || !valid}
                          onClick={() => void mutate('status')}
                        >
                          Cập nhật trạng thái
                        </button>
                      </div>
                    )}
                  </details>
                )}
                <div
                  ref={timeline}
                  className="support-message-scroll"
                  onScroll={(event) => {
                    const node = event.currentTarget;
                    nearBottom.current = node.scrollHeight - node.scrollTop - node.clientHeight < 80;
                  }}
                >
                  <div className="admin-support-history">
                    {(olderMessages || messages) && !(olderMessages || messages).last && (
                      <button
                        type="button"
                        disabled={olderLoading || busy}
                        onClick={() => void loadOlder('message')}
                      >
                        Tin nhắn cũ hơn
                      </button>
                    )}
                    {history && history.id === detailId && !history.last && (
                      <button
                        type="button"
                        disabled={olderLoading || busy}
                        onClick={() => void loadOlder('event')}
                      >
                        Lịch sử xử lý cũ hơn
                      </button>
                    )}
                  </div>
                  {timelineItems.map(({ kind, item, at }) =>
                    kind === 'event' ? (
                      <div className="support-message-meta" key={`event-${item.id}`}>
                        <p>{item.note || (item.newStatus && statusLabel[item.newStatus])}</p>
                        <span>
                          {item.actorDisplayName && `${item.actorDisplayName} · `}
                          <SupportTime value={at} date />
                        </span>
                      </div>
                    ) : (
                      <article
                        key={`message-${item.id}`}
                        data-message-id={item.id}
                        className={`support-message${item.sender.id !== detail.customer.id ? ' support-message-own' : ''}`}
                      >
                        <div className="support-bubble">
                          <p>{item.content}</p>
                          <SupportTime value={at} />
                        </div>
                        <span className="support-message-sender">
                          {supportName(item.sender)}
                          {item.sender.roles?.length ? ` · ${item.sender.roles.join(', ')}` : ''}
                        </span>
                      </article>
                    )
                  )}
                  {messages && !timelineItems.length && (
                    <p className="support-message-meta">Chưa có tin nhắn.</p>
                  )}
                </div>
                <div className="support-composer">
                  {caps.reply ? (
                    <form onSubmit={(event) => void mutate('reply', event)}>
                      <div className="support-quick-replies">
                        <button
                          type="button"
                          disabled={busy}
                          onClick={() => setDraft('Mình đã kiểm tra và sẽ hỗ trợ bạn ngay nhé.')}
                        >
                          Mẫu trả lời nhanh
                        </button>
                        <button
                          type="button"
                          disabled={busy}
                          onClick={() => setDraft('Bạn vui lòng gửi thêm thông tin giúp mình nhé.')}
                        >
                          Xin thêm thông tin
                        </button>
                      </div>
                      <label htmlFor="staff-support-reply" className="support-composer-label">
                        Phản hồi công khai
                      </label>
                      <p id="staff-support-reply-help" className="support-field-hint">
                        Enter để gửi, Shift+Enter để xuống dòng.
                      </p>
                      <div className="support-composer-row">
                        <textarea
                          id="staff-support-reply"
                          aria-label="Nội dung trả lời"
                          aria-describedby="staff-support-reply-help"
                          className={input}
                          placeholder="Nhập tin nhắn..."
                          rows={2}
                          maxLength={10000}
                          value={draft}
                          disabled={pending}
                          onChange={(event) => setDraft(event.target.value)}
                          onKeyDown={(event) => {
                            if (
                              event.key === 'Enter' &&
                              !event.shiftKey &&
                              !event.nativeEvent.isComposing &&
                              event.keyCode !== 229
                            ) {
                              event.preventDefault();
                              void mutate('reply');
                            }
                          }}
                        />
                        <button
                          type="submit"
                          className={`${button} support-button-primary support-send`}
                          disabled={busy || !valid || !draft.trim()}
                        >
                          <SupportIcon name="send" />
                          <span className="sr-only">Gửi trả lời</span>
                        </button>
                      </div>
                    </form>
                  ) : (
                    <p className="admin-support-readonly">
                      {detail.status === 'CLOSED'
                        ? 'Hội thoại đã đóng. Chỉ người quản lý có thể mở lại kèm lý do.'
                        : 'Bạn chưa được cấp quyền trả lời hội thoại này.'}
                    </p>
                  )}
                </div>
              </>
            )}
          </section>
          <aside className="support-info" aria-label="Thông tin khách hàng">
            {detail ? (
              <>
                <div className="support-info-person">
                  <SupportAvatar person={detail.customer} large />
                  <h3>{title(detail)}</h3>
                  <p>@{detail.customer.username}</p>
                  <SupportStatus status={detail.status} />
                </div>
                <dl>
                  <div>
                    <dt>Mã khách hàng</dt>
                    <dd>#{detail.customer.id}</dd>
                  </div>
                  <div>
                    <dt>Chủ đề</dt>
                    <dd>{detail.subject ?? 'Yêu cầu hỗ trợ'}</dd>
                  </div>
                  <div>
                    <dt>Người phụ trách</dt>
                    <dd>
                      {detail.assignedStaff?.fullName || detail.assignedStaff?.username || 'Chưa phân công'}
                    </dd>
                  </div>
                  <div>
                    <dt>Tạo lúc</dt>
                    <dd>
                      <SupportTime value={supportUtc(detail.createdAt)} date />
                    </dd>
                  </div>
                  <div>
                    <dt>Hoạt động gần nhất</dt>
                    <dd>
                      <SupportTime value={supportUtc(detail.lastMessageAt ?? detail.updatedAt)} date />
                    </dd>
                  </div>
                </dl>
                <div className="support-info-actions">
                  <h4>Tác vụ nhanh</h4>
                  <p>
                    <span>Khách hàng</span>
                    <strong>{title(detail)}</strong>
                  </p>
                  <p>
                    <span>Trạng thái</span>
                    <SupportStatus status={detail.status} />
                  </p>
                </div>
              </>
            ) : (
              <p className="text-center text-xs text-muted-foreground">Chưa chọn khách hàng.</p>
            )}
          </aside>
        </div>
      )}
      {!blocked && createOpen && (
        <CreateOperatorConversation
          session={session}
          onClose={() => setCreateOpen(false)}
          onCreated={showCreated}
          onReconcile={() => readInbox(0)}
          onDenied={(error) => {
            invalidate();
            clear();
            setDraft('');
            setReason('');
            setUnknown(null);
            blockedRef.current = true;
            setBlocked(true);
            setCreateOpen(false);
            setNotice(errorText(error));
          }}
        />
      )}
    </div>
  );
}

function CreateOperatorConversation({ session, onClose, onCreated, onDenied, onReconcile }) {
  const [query, setQuery] = useState(''),
    [contacts, setContacts] = useState(null),
    [customer, setCustomer] = useState(null);
  const [venueScope, setVenueScope] = useState(null),
    [venueId, setVenueId] = useState('');
  const [subject, setSubject] = useState('Đặt sân'),
    [heading, setHeading] = useState(''),
    [content, setContent] = useState('');
  const [pending, setPending] = useState(false),
    [loading, setLoading] = useState(false),
    [notice, setNotice] = useState('');
  const [uncertain, setUncertain] = useState(false),
    [checked, setChecked] = useState(false),
    [contactPage, setContactPage] = useState(0);
  const panel = useRef(null),
    alive = useRef(false),
    generation = useRef(0),
    lock = useRef(false),
    unknown = useRef(false),
    denied = useRef(false);
  const live = () =>
    alive.current && !denied.current && sessionNow() === session && supportOperatorEligible(getAuthClaims());
  useEffect(() => {
    alive.current = true;
    const opener = document.activeElement;
    panel.current?.querySelector('input')?.focus();
    const keyboard = (event) => {
      if (event.key === 'Escape' && !event.defaultPrevented) {
        event.preventDefault();
        if (!lock.current && !unknown.current && live()) onClose();
      }
      if (event.key === 'Tab') {
        const nodes = [
          ...(panel.current?.querySelectorAll(
            'button:not(:disabled),input:not(:disabled),select:not(:disabled),textarea:not(:disabled)'
          ) || []),
        ];
        const first = nodes[0],
          last = nodes.at(-1);
        if (
          event.shiftKey &&
          (document.activeElement === first || !panel.current?.contains(document.activeElement))
        ) {
          event.preventDefault();
          last?.focus();
        } else if (
          !event.shiftKey &&
          (document.activeElement === last || !panel.current?.contains(document.activeElement))
        ) {
          event.preventDefault();
          first?.focus();
        }
      }
    };
    document.addEventListener('keydown', keyboard);
    return () => {
      alive.current = false;
      generation.current++;
      document.removeEventListener('keydown', keyboard);
      if (sessionNow() === session) opener?.focus();
    };
  }, []);
  useEffect(() => {
    const version = ++generation.current,
      controller = new AbortController();
    setContacts(null);
    setLoading(true);
    const timer = window.setTimeout(async () => {
      try {
        if (!live()) return;
        const page = await staffChatService.searchCustomers({
          keyword: query,
          page: contactPage,
          size: 8,
          signal: controller.signal,
        });
        if (live() && version === generation.current) setContacts(page);
      } catch (error) {
        if (live() && version === generation.current && error?.code !== 'CANCELED') {
          if ([401, 403].includes(error?.status)) {
            denied.current = true;
            onDenied(error);
          } else setNotice('Không thể tải danh sách khách hàng. Hãy tìm lại.');
        }
      } finally {
        if (live() && version === generation.current) setLoading(false);
      }
    }, 200);
    return () => {
      window.clearTimeout(timer);
      controller.abort();
    };
  }, [query, contactPage]);
  const claims = getAuthClaims();
  const checkVenueScope = role(claims, 'STAFF') && !role(claims, 'ADMIN') && !role(claims, 'OWNER');
  useEffect(() => {
    if (!checkVenueScope || !customer) return;
    const controller = new AbortController();
    staffChatService
      .contactVenues(customer.id, { signal: controller.signal })
      .then((scope) => {
        if (!controller.signal.aborted && live()) {
          setVenueScope({ ...scope, customerId: customer.id });
          setVenueId(scope.venues.length === 1 ? String(scope.venues[0].id) : '');
        }
      })
      .catch((error) => {
        if (!controller.signal.aborted && live()) {
          setVenueScope({ customerId: customer.id, error: true });
          if ([401, 403].includes(error?.status)) {
            denied.current = true;
            onDenied(error);
          }
        }
      });
    return () => controller.abort();
  }, [customer, checkVenueScope]);
  const currentScope = venueScope?.customerId === customer?.id ? venueScope : null;
  const venueReady =
    !checkVenueScope ||
    (currentScope &&
      !currentScope.error &&
      (!currentScope.requiresVenue || currentScope.venues.some((venue) => String(venue.id) === venueId)));
  const finalSubject = heading.trim() ? `${subject} — ${heading}` : subject;
  const valid =
    !!customer &&
    venueReady &&
    content.trim().length > 0 &&
    content.length <= 10000 &&
    finalSubject.length <= 200;
  async function submit(event) {
    event.preventDefault();
    if (!live() || lock.current || unknown.current || !valid) return;
    const claims = getAuthClaims();
    if (
      !(
        role(claims, 'ADMIN') ||
        permission(claims, 'MANAGE_SUPPORT') ||
        (role(claims, 'STAFF') && permission(claims, 'MANAGE_GENERAL_SUPPORT'))
      )
    )
      return;
    let body;
    try {
      body = {
        customerUserId: customer.id,
        subject: supportText(finalSubject, 200),
        initialMessage: supportText(content, 10000),
      };
    } catch {
      setNotice('Kiểm tra chủ đề và nội dung tin nhắn.');
      return;
    }
    if (currentScope?.requiresVenue) body.venueId = Number(venueId);
    lock.current = true;
    setPending(true);
    setNotice('');
    let completed = false;
    try {
      const result = await staffChatService.createConversation(body);
      if (live()) {
        completed = true;
        onCreated(result);
      }
    } catch (error) {
      if (!live()) return;
      if ([401, 403].includes(error?.status)) {
        denied.current = true;
        onDenied(error);
        return;
      }
      if (error?.outcomeUnknown) {
        unknown.current = true;
        setUncertain(true);
      }
      setNotice(errorText(error));
    } finally {
      if (!completed) lock.current = false;
      if (live() && !completed) setPending(false);
    }
  }
  if (sessionNow() !== session || !supportOperatorEligible(getAuthClaims())) return null;
  return (
    <div className="support-modal-overlay admin-support-modal-overlay">
      <div
        ref={panel}
        role="dialog"
        aria-modal="true"
        aria-labelledby="support-create-title"
        aria-describedby="support-create-description"
        className="support-modal"
      >
        <div className="support-modal-heading">
          <div>
            <h2 id="support-create-title">Tạo cuộc hội thoại mới</h2>
            <p id="support-create-description" className="sr-only">
              Chọn khách hàng và nhập nội dung tin nhắn đầu tiên.
            </p>
          </div>
          <button
            className={button}
            aria-label="Đóng tạo hội thoại"
            disabled={pending || uncertain}
            onClick={onClose}
          >
            <SupportIcon name="close" />
          </button>
        </div>
        {notice && (
          <p role="alert" className="support-alert mb-4">
            {notice}
          </p>
        )}
        {uncertain && (
          <div role="alert" className="support-alert mb-4">
            <p>Chưa xác nhận kết quả tạo. Không gửi lại; kiểm tra inbox trước khi đóng.</p>
            <button
              type="button"
              className={button}
              disabled={pending || loading}
              onClick={async () => {
                if (!live()) return;
                setLoading(true);
                try {
                  const ok = await onReconcile();
                  if (live() && ok !== false) setChecked(true);
                } finally {
                  if (live()) setLoading(false);
                }
              }}
            >
              Kiểm tra inbox
            </button>
            {checked && (
              <button type="button" className={button} onClick={onClose}>
                Tôi đã kiểm tra, đóng yêu cầu
              </button>
            )}
          </div>
        )}
        <form onSubmit={submit}>
          <div className="support-field">
            <label htmlFor="support-customer-search">
              Khách hàng <span aria-hidden="true">*</span>
            </label>
            <div className="support-search">
              <SupportIcon name="search" />
              <input
                id="support-customer-search"
                aria-label="Tìm khách hàng"
                className={input}
                maxLength={100}
                placeholder="Tìm tên hoặc username…"
                disabled={pending || uncertain}
                value={query}
                onChange={(event) => {
                  setQuery(event.target.value);
                  setContactPage(0);
                }}
              />
            </div>
            {customer && (
              <span className="support-field-hint">
                Đã chọn: {supportName(customer)} · Khách hàng #{customer.id}
              </span>
            )}
            {loading && (
              <p role="status" className="support-field-hint">
                Đang tìm khách hàng…
              </p>
            )}
            {contacts && (
              <>
                <Select2
                  aria-label="Khách hàng có thể liên hệ"
                  className={input}
                  value={customer?.id ?? ''}
                  disabled={pending || uncertain}
                  placeholder="Chọn khách hàng từ kết quả"
                  onChange={(event) => {
                    const item = contacts.content.find((person) => String(person.id) === event.target.value);
                    if (!item) return;
                    setVenueScope(null);
                    setVenueId('');
                    setCustomer({ ...item });
                  }}
                >
                  <option value="" />
                  {customer && !contacts.content.some((item) => item.id === customer.id) && (
                    <option value={customer.id}>
                      {supportName(customer)} · Khách hàng #{customer.id}
                    </option>
                  )}
                  {contacts.content.map((item) => (
                    <option key={item.id} value={item.id}>
                      {supportName(item)} · @{item.username} · Khách hàng #{item.id}
                    </option>
                  ))}
                </Select2>
                {contacts.empty && (
                  <p className="p-3 text-xs text-muted-foreground">
                    Không tìm thấy khách hàng được phép liên hệ.
                  </p>
                )}
              </>
            )}
            {contacts && (!contacts.first || !contacts.last) && (
              <div className="flex gap-2">
                <button
                  type="button"
                  className={button}
                  disabled={loading || pending || uncertain || contacts.first}
                  onClick={() => setContactPage((value) => value - 1)}
                >
                  Khách hàng trước
                </button>
                <button
                  type="button"
                  className={button}
                  disabled={loading || pending || uncertain || contacts.last}
                  onClick={() => setContactPage((value) => value + 1)}
                >
                  Khách hàng sau
                </button>
              </div>
            )}
          </div>
          {checkVenueScope && customer && !currentScope && (
            <p role="status" className="support-field-hint">
              Đang kiểm tra cơ sở của khách hàng…
            </p>
          )}
          {currentScope?.error && (
            <p role="alert" className="support-field-hint">
              Không tải được cơ sở. Chọn lại khách hàng hoặc tải lại trang.
            </p>
          )}
          {currentScope?.requiresVenue && (
            <label className="support-field">
              Cơ sở hỗ trợ
              <Select2
                className={input}
                value={venueId}
                onChange={(event) => setVenueId(event.target.value)}
                disabled={pending || uncertain || !currentScope.venues.length}
              >
                <option value="">
                  {currentScope.venues.length ? 'Chọn cơ sở' : 'Khách chưa đặt sân tại cơ sở được phân công'}
                </option>
                {currentScope.venues.map((venue) => (
                  <option key={venue.id} value={venue.id}>
                    {venue.name}
                  </option>
                ))}
              </Select2>
            </label>
          )}
          <label className="support-field">
            <span>
              Chủ đề <span aria-hidden="true">*</span>
            </span>
            <Select2
              aria-label="Chủ đề hội thoại mới"
              className={input}
              disabled={pending || uncertain}
              value={subject}
              onChange={(event) => setSubject(event.target.value)}
            >
              {supportSubjects.map((value) => (
                <option key={value}>{value}</option>
              ))}
            </Select2>
          </label>
          <label className="support-field">
            Tiêu đề chi tiết (tùy chọn)
            <input
              aria-label="Tiêu đề chi tiết"
              className={input}
              maxLength={Math.max(0, 200 - subject.length - 3)}
              value={heading}
              disabled={pending || uncertain}
              onChange={(event) => setHeading(event.target.value)}
              placeholder="Thêm thông tin ngắn về yêu cầu"
            />
          </label>
          <label className="support-field">
            <span>
              Nội dung tin nhắn <span aria-hidden="true">*</span>
            </span>
            <textarea
              aria-label="Tin nhắn đầu tiên của operator"
              className={input}
              maxLength={10000}
              value={content}
              disabled={pending || uncertain}
              onChange={(event) => setContent(event.target.value)}
              placeholder="Nhập lời nhắn đầu tiên…"
            />
            <span className="support-field-hint">
              {content.length.toLocaleString('vi-VN')} / 10.000 ký tự
            </span>
          </label>
          <div className="support-modal-actions">
            <button type="button" className={button} disabled={pending || uncertain} onClick={onClose}>
              Hủy
            </button>
            <button
              type="submit"
              className={`${button} support-button-primary`}
              disabled={!valid || pending || uncertain}
            >
              <SupportIcon name="send" />
              {pending ? 'Đang tạo…' : 'Tạo & gửi tin nhắn'}
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}
