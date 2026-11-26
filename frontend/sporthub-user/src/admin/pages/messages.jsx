import { useEffect, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import { PageHeader } from '@/components/shared';
import { getAuthClaims } from '@/services/authz';
import staffChatService from '@/services/support-chat/staffChatService';
import { supportText, supportReason } from '@/services/support-chat/support-contract';

const role = (claims, name) => claims.roles?.some(value => value.replace(/^ROLE_/, '') === name);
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
  const reply = admin || (scoped ? permission(claims, 'MANAGE_SUPPORT') :
    role(claims, 'STAFF') && permission(claims, 'MANAGE_GENERAL_SUPPORT'));
  const manage = admin || (scoped && role(claims, 'OWNER') && permission(claims, 'MANAGE_SUPPORT'));
  const mine = conversation.assignedStaff?.id === actorId(claims);
  return { reply: reply && conversation.status !== 'CLOSED', manage,
    claim: reply && conversation.status !== 'CLOSED' && (!conversation.assignedStaff || mine || manage),
    status: manage || (reply && mine) };
}
const sessionNow = () => getAuthClaims().isAuthenticated ? localStorage.getItem('accessToken') : null;
const validVersion = value => Number.isSafeInteger(value) && value >= 0;
const statusLabel = { OPEN: 'Đang mở', RESOLVED: 'Đã xử lý', CLOSED: 'Đã đóng' };
const button = 'rounded-lg border border-border px-3 py-2 text-xs font-semibold hover:bg-muted disabled:opacity-50';
const input = 'w-full rounded-lg border border-input bg-background p-2 text-sm';
const errorText = error => ({ 400: 'Thông tin không hợp lệ. Hãy kiểm tra nội dung và lý do.',
  401: 'Phiên đăng nhập không còn hợp lệ.', 403: 'Quyền truy cập đã bị từ chối. Dữ liệu được ẩn.',
  404: 'Hội thoại không còn tồn tại.', 409: 'Xung đột trạng thái. Hãy kiểm tra dữ liệu vừa tải lại trước khi gửi tiếp.'
}[error?.status] || 'Không thể xác nhận kết quả. Không tự động gửi lại thao tác.');

export default function MessagesPage() {
  const [, observe] = useState(sessionNow);
  useEffect(() => {
    const sync = () => observe(sessionNow());
    window.addEventListener('storage', sync); window.addEventListener('focus', sync);
    const timer = window.setInterval(sync, 250);
    return () => { window.clearInterval(timer); window.removeEventListener('storage', sync); window.removeEventListener('focus', sync); };
  }, []);
  const session = sessionNow();
  const claims = getAuthClaims();
  if (!session) return <p>Vui lòng <Link to="/login">đăng nhập</Link>.</p>;
  if (!supportOperatorEligible(claims)) return <p role="alert">Bạn không có quyền mở mục hỗ trợ.</p>;
  return <OperatorSupport key={session} session={session} />;
}

function OperatorSupport({ session }) {
  const [inbox, setInbox] = useState(null), [detail, setDetail] = useState(null), [messages, setMessages] = useState(null);
  const [recent, setRecent] = useState([]), [filter, setFilter] = useState('');
  const [loading, setLoading] = useState(false), [pending, setPending] = useState(false);
  const [draft, setDraftState] = useState(''), [reason, setReason] = useState(''), [nextStatus, setNextStatus] = useState('RESOLVED');
  const draftRef = useRef('');
  const [notice, setNotice] = useState(''), [blocked, setBlocked] = useState(false);
  const [unknown, setUnknownState] = useState(null), [reviewed, setReviewed] = useState(false);
  const [actionRevision, setActionRevision] = useState(0), actionRevisionRef = useRef(0);
  const mounted = useRef(false), epoch = useRef(0), selected = useRef(null), controllers = useRef(new Set());
  const lock = useRef(null), unknownRef = useRef(null), blockedRef = useRef(false), detailRef = useRef(null);
  const claims = getAuthClaims(), id = actorId(claims), caps = capabilities(claims, detail);
  function setDraft(value) { draftRef.current = value; setDraftState(value); }
  function setUnknown(value) { unknownRef.current = value; setUnknownState(value); }
  function invalidate() { epoch.current++; for (const controller of controllers.current) controller.abort(); controllers.current.clear(); }
  function current(generation, conversationId) {
    return mounted.current && !blockedRef.current && sessionNow() === session && supportOperatorEligible(getAuthClaims()) &&
      epoch.current === generation && selected.current === conversationId;
  }
  function clear() { setInbox(null); setDetail(null); detailRef.current = null; setMessages(null); setRecent([]); selected.current = null; }
  function showFailure(error, generation, conversationId, mutation = false, reconciling = false) {
    if (!current(generation, conversationId)) return;
    if (error?.code === 'CANCELED' && !mutation) return;
    setNotice(errorText(error)); setLoading(false);
    if (error?.status === 404 && reconciling && unknownRef.current?.id === conversationId) {
      // A missing read is not evidence of rollback. Remove server data, retain only the
      // session-owned draft/reason and unresolved ID, and keep all sending locked.
      invalidate(); clear(); setReviewed(false);
      setUnknown({ id: conversationId, missing: true });
      setNotice('Không tìm thấy hội thoại khi đối soát. 404 không chứng minh thao tác đã rollback. Không gửi lại tự động.');
      return;
    }
    if ([401, 403, 404].includes(error?.status)) {
      invalidate(); clear(); setDraft(''); setReason('');
      if (error.status !== 404) { blockedRef.current = true; setBlocked(true); setUnknown(null); }
    } else if (mutation && error?.outcomeUnknown) {
      setUnknown({ id: conversationId }); setReviewed(false);
    }
  }
  async function readInbox(page = 0, status = filter) {
    if (lock.current || blockedRef.current) return;
    invalidate(); selected.current = null; clear(); setLoading(true);
    const generation = epoch.current, controller = new AbortController(); controllers.current.add(controller);
    try {
      if (!current(generation, null)) return;
      const result = await staffChatService.getConversations({ page, size: 10, ...(status ? { status } : {}), signal: controller.signal });
      if (current(generation, null)) setInbox(result);
    } catch (error) { showFailure(error, generation, null); }
    finally { controllers.current.delete(controller); if (mounted.current && epoch.current === generation) setLoading(false); }
  }
  async function readDetail(conversationId, page = 0, reconciling = false) {
    invalidate(); selected.current = conversationId; setDetail(null); detailRef.current = null; setMessages(null); setRecent([]); setLoading(true);
    const generation = epoch.current, controller = new AbortController(); controllers.current.add(controller);
    try {
      if (!current(generation, conversationId)) return false;
      const conversation = await staffChatService.getConversation(conversationId, { signal: controller.signal });
      if (!current(generation, conversationId)) return false;
      const result = await staffChatService.getMessages(conversationId, { page, size: 30, signal: controller.signal });
      if (!current(generation, conversationId)) return false;
      detailRef.current = conversation; setDetail(conversation); setNextStatus(conversation.status); setMessages(result); return true;
    } catch (error) { showFailure(error, generation, conversationId, false, reconciling); }
    finally { controllers.current.delete(controller); if (mounted.current && epoch.current === generation) setLoading(false); }
    return false;
  }
  useEffect(() => {
    mounted.current = true; void readInbox();
    return () => { mounted.current = false; invalidate(); };
  }, []);

  async function mutate(kind, event) {
    event?.preventDefault();
    const conversation = detailRef.current, conversationId = selected.current, generation = epoch.current;
    if (actionRevision !== actionRevisionRef.current || lock.current || unknownRef.current || loading || !conversation || conversation.id !== conversationId ||
        !validVersion(conversation.version) || !current(generation, conversationId)) return;
    const actor = getAuthClaims(), hints = capabilities(actor, conversation), actorNumber = actorId(actor);
    let payload, context;
    try {
      if (kind === 'reply') {
        if (!hints.reply) return;
        payload = { content: supportText(draftRef.current, 10000), expectedVersion: conversation.version };
      } else if (kind === 'claim') {
        if (!hints.claim || !actorNumber) return;
        const previous = conversation.assignedStaff?.id ?? null;
        const value = supportReason(reason === '' ? undefined : reason, previous != null && previous !== actorNumber);
        payload = { staffId: actorNumber, expectedVersion: conversation.version, ...(value === undefined ? {} : { reason: value }) };
        context = { previousAssigneeId: previous };
      } else {
        if (!hints.status || !['OPEN', 'RESOLVED', 'CLOSED'].includes(nextStatus)) return;
        if (nextStatus !== conversation.status && ((nextStatus === 'OPEN' && !hints.manage) || (conversation.status === 'CLOSED' && nextStatus !== 'OPEN'))) return;
        const value = supportReason(reason === '' ? undefined : reason, nextStatus === 'OPEN' && conversation.status !== 'OPEN');
        payload = { status: nextStatus, expectedVersion: conversation.version, ...(value === undefined ? {} : { reason: value }) };
        context = { previousStatus: conversation.status };
      }
    } catch { setNotice('Nội dung tối đa 10.000, lý do tối đa 500 ký tự; lý do không được trống khi mở lại hoặc nhận thay người khác.'); return; }
    const operation = { id: conversationId }; lock.current = operation;
    actionRevisionRef.current++; setActionRevision(actionRevisionRef.current); setPending(true); setNotice('');
    try {
      const result = kind === 'reply' ? await staffChatService.sendMessage(conversationId, payload) : kind === 'claim' ?
        await staffChatService.assignConversation(conversationId, payload, context) : await staffChatService.updateConversationStatus(conversationId, payload, context);
      if (!current(generation, conversationId)) return;
      const updated = kind === 'reply' ? result.conversation : result;
      detailRef.current = updated; setDetail(updated); setNextStatus(updated.status);
      // Do not invent new totals or retain a row outside a filtered inbox after transition.
      setInbox(previous => filter && updated.status !== filter ? null : previous &&
        { ...previous, content: previous.content.map(item => item.id === updated.id ? updated : item) });
      if (kind === 'reply') {
        setDraft(''); setRecent(previous => [result.message, ...previous.filter(item => item.id !== result.message.id)].slice(0, 30));
      } else setReason('');
    } catch (error) {
      if (!current(generation, conversationId)) return;
      showFailure(error, generation, conversationId, true);
      if (error?.status === 409) await readDetail(conversationId);
    } finally {
      if (lock.current === operation) {
        lock.current = null; actionRevisionRef.current++;
        if (mounted.current) { setActionRevision(actionRevisionRef.current); setPending(false); }
      }
    }
  }
  async function reconcile() {
    if (lock.current || !unknownRef.current) return;
    setReviewed(false);
    const generationBefore = epoch.current;
    const ok = await readDetail(unknownRef.current.id, 0, true);
    if (ok && current(generationBefore + 1, selected.current) && unknownRef.current) {
      setUnknown({ id: unknownRef.current.id }); setReviewed(true);
    }
  }
  function discardMissingContext() {
    if (lock.current || loading || !unknownRef.current?.missing || !current(epoch.current, null)) return;
    // Explicitly discard local context, never replay or claim the original write failed.
    invalidate(); clear(); setUnknown(null); setReviewed(false); setDraft(''); setReason('');
    actionRevisionRef.current++; setActionRevision(actionRevisionRef.current);
    setNotice('Đã bỏ bản nháp và rời ngữ cảnh chưa xác định kết quả; không xác nhận rollback, không gửi lại thao tác.');
    void readInbox(0);
  }
  // A child-only update (for example an old mutation's finally) may render before the
  // parent's observer runs. Never expose this subtree's state under another credential.
  if (sessionNow() !== session || !supportOperatorEligible(getAuthClaims()))
    return <p role="status">Phiên hỗ trợ đã thay đổi. Đang chờ đồng bộ đăng nhập.</p>;
  const valid = detail && validVersion(detail.version);
  const busy = pending || loading || !!unknown;
  const shown = messages ? [...new Map([...(messages.number === 0 ? recent : []), ...messages.content].map(item => [item.id, item])).values()].slice(0, messages.size).reverse() : [];
  const title = item => item.customer.fullName || item.customer.username || 'Khách hàng';
  return <div className="flex flex-col gap-6">
    <PageHeader title="Tin nhắn khách hàng" description="Hỗ trợ khách hàng qua SportHub. Quyền thao tác được máy chủ kiểm tra." />
    {notice && <p role="alert" className="rounded-xl border border-border p-3 text-sm">{notice}</p>}
    {unknown && <div role="alert" className="rounded-xl border border-border p-3 text-sm">
      <p>Chưa xác nhận kết quả. Giữ bản nháp và đối soát trước khi gửi tiếp; không tự động gửi lại.</p>
      {unknown.missing && <div className="my-3 space-y-2">
        <p>Ngữ cảnh chưa xác định kết quả: hội thoại #{unknown.id}. Thông tin hội thoại đã được ẩn.</p>
        <label>Bản nháp chưa gửi<textarea aria-label="Bản nháp chưa gửi" className={input} readOnly value={draft} /></label>
        {reason && <label>Lý do chưa gửi<textarea aria-label="Lý do chưa gửi" className={input} readOnly value={reason} /></label>}
        <p>Nút bên dưới sẽ bỏ bản nháp và ngữ cảnh cục bộ. Kết quả thao tác trước đó vẫn chưa được xác nhận.</p>
        <button className={button} disabled={pending || loading || blocked} onClick={discardMissingContext}>Bỏ bản nháp và về inbox</button>
      </div>}
      <button className={button} disabled={pending || loading || blocked} onClick={reconcile}>Tải lại để đối soát</button>
      {reviewed && <button className={button} onClick={() => { setUnknown(null); setReviewed(false); }}>Tôi đã kiểm tra, cho phép thao tác tiếp</button>}
    </div>}
    {!blocked && <div className="grid min-h-[650px] overflow-hidden rounded-2xl border border-border bg-card shadow-sm lg:grid-cols-[320px_minmax(0,1fr)_260px]">
      <aside className="border-b border-border lg:border-b-0 lg:border-r">
        <div className="space-y-2 border-b border-border p-4">
          <label>Trạng thái inbox<select aria-label="Trạng thái inbox" className={input} value={filter} disabled={pending || !!unknown} onChange={event => { setFilter(event.target.value); setDraft(''); setReason(''); void readInbox(0, event.target.value); }}>
            <option value="">Tất cả trạng thái</option>{Object.entries(statusLabel).map(([value, label]) => <option key={value} value={value}>{label}</option>)}
          </select></label>
          <button className={button} disabled={pending || !!unknown} onClick={() => void readInbox()}>Làm mới inbox</button>
        </div>
        {loading && <p role="status" className="p-4">Đang tải…</p>}
        {inbox && <>
          {inbox.empty && <p className="p-4">Không có yêu cầu hỗ trợ.</p>}
          {inbox.content.map(item => <button key={item.id} type="button" data-conversation-id={item.id} disabled={pending || !!unknown} className="block w-full border-b border-border p-4 text-left hover:bg-muted/60" onClick={() => { setNotice(''); setDraft(''); setReason(''); void readDetail(item.id); }}>
            <strong>{title(item)}</strong><span className="block text-sm">#{item.id} — {item.subject ?? 'Yêu cầu hỗ trợ'}</span>
            <span className="text-xs">{statusLabel[item.status]} · {item.assignedStaff?.fullName || item.assignedStaff?.username || 'Chưa phân công'}</span>
          </button>)}
          <div className="flex items-center gap-2 p-3">
            <button className={button} disabled={busy || inbox.first} onClick={() => void readInbox(inbox.number - 1)}>Trang trước</button>
            <span>{inbox.number + 1} / {inbox.totalPages} · {inbox.totalElements} yêu cầu</span>
            <button className={button} disabled={busy || inbox.last} onClick={() => void readInbox(inbox.number + 1)}>Trang sau</button>
          </div>
        </>}
      </aside>
      <section className="flex min-w-0 flex-col">
        {pending && <p role="status" className="p-3">Đang xử lý…</p>}
        {!detail ? <p className="p-5">Chọn một hội thoại để xử lý.</p> : <>
          <header className="border-b border-border p-4"><h2 className="font-bold">#{detail.id} — {detail.subject ?? 'Yêu cầu hỗ trợ'}</h2><p>{statusLabel[detail.status]}</p></header>
          <div className="flex-1 space-y-3 overflow-y-auto bg-muted/20 p-5">
            {messages && <>
              <p className="text-xs">Trang tin nhắn {messages.number + 1} (trang 1 mới nhất)</p>
              {shown.map(item => <article data-message-id={item.id} key={item.id} className="rounded-2xl border border-border bg-card p-3">
                <strong className="text-xs">{item.sender.fullName || item.sender.username || 'Thành viên'}</strong>
                <p className="whitespace-pre-wrap break-words">{item.content}</p><time className="text-xs text-muted-foreground">{item.sentAt}</time>
              </article>)}
              {messages.empty && shown.length === 0 && <p>Chưa có tin nhắn.</p>}
              {messages.number > 0 && recent.length > 0 && <aside aria-label="Tin nhắn vừa gửi"><p>Tin vừa gửi (ngoài trang lịch sử)</p>{[...recent].reverse().map(item => <article key={item.id} data-message-id={item.id}><strong>{item.sender.fullName || item.sender.username}</strong><p className="whitespace-pre-wrap">{item.content}</p><time>{item.sentAt}</time></article>)}</aside>}
              <div className="flex flex-wrap gap-2">
                <button className={button} disabled={busy || messages.first} onClick={() => void readDetail(detail.id, messages.number - 1)}>Tin mới hơn</button>
                <button className={button} disabled={busy || messages.last} onClick={() => void readDetail(detail.id, messages.number + 1)}>Tin cũ hơn</button>
                <button className={button} disabled={busy} onClick={() => void readDetail(detail.id)}>Tải tin mới nhất</button>
              </div>
            </>}
          </div>
          <div className="border-t border-border p-4">
            {caps.reply ? <form onSubmit={event => void mutate('reply', event)}>
              <label>Nội dung trả lời<textarea aria-label="Nội dung trả lời" className={input} maxLength={10000} value={draft} disabled={pending} onChange={event => setDraft(event.target.value)} onKeyDown={event => {
                if (event.key === 'Enter' && !event.shiftKey && !event.nativeEvent.isComposing && event.keyCode !== 229) { event.preventDefault(); void mutate('reply'); }
              }} /></label>
              <button type="submit" className={button} disabled={busy || !valid}>Gửi trả lời</button>
            </form> : <p>{detail.status === 'CLOSED' ? 'Hội thoại đã đóng.' : 'Chỉ xem theo quyền hiện tại.'}</p>}
          </div>
        </>}
      </section>
      <aside className="border-l border-border bg-muted/20 p-5">
        {detail && <>
          <h3 className="font-bold">{title(detail)}</h3><p>@{detail.customer.username}</p>
          <p>Người phụ trách: {detail.assignedStaff?.fullName || detail.assignedStaff?.username || 'Chưa phân công'}</p>
          <p className="text-xs">Tạo lúc: {detail.createdAt}</p><p className="text-xs">Hoạt động: {detail.lastMessageAt ?? detail.updatedAt}</p>
          <p className="mt-3 text-xs">Các nút là gợi ý từ claims; grants, ownership và quyền thực tế do máy chủ xác nhận.</p>
          {(caps.claim || caps.status) && <label>Lý do<textarea aria-label="Lý do" className={input} maxLength={500} value={reason} disabled={pending} onChange={event => setReason(event.target.value)} /></label>}
          {caps.claim && <button className={button} disabled={busy || !valid || !id} onClick={() => void mutate('claim')}>Nhận xử lý</button>}
          {caps.claim && !id && <p>Không xác định được ID operator hợp lệ; không thể nhận xử lý.</p>}
          {caps.status && <form onSubmit={event => void mutate('status', event)} className="mt-3 space-y-2">
            <label>Trạng thái mới<select aria-label="Trạng thái mới" className={input} value={nextStatus} disabled={pending} onChange={event => setNextStatus(event.target.value)}>
              {Object.entries(statusLabel).filter(([value]) => value === detail.status || (value === 'OPEN' ? caps.manage : detail.status !== 'CLOSED')).map(([value, label]) => <option key={value} value={value}>{label}</option>)}
            </select></label>
            <button type="submit" className={button} disabled={busy || !valid}>Cập nhật trạng thái</button>
          </form>}
        </>}
      </aside>
    </div>}
  </div>;
}
