import { useEffect, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import customerChatService from '@/services/support-chat/customerChatService';
import { supportText } from '@/services/support-chat/support-contract';
import { getAuthClaims } from '@/services/authz';

// UI session hints are never authority. Every API operation is authorized by Policy B.
const sessionNow = () => getAuthClaims().isAuthenticated ? localStorage.getItem('accessToken') : null;
const validVersion = value => Number.isSafeInteger(value) && value >= 0;
const button = 'rounded-lg border border-border px-3 py-2 text-xs hover:bg-muted disabled:opacity-50';
const input = 'w-full rounded-lg border border-border bg-background p-2 text-sm';
const statusLabel = { OPEN: 'Đang mở', RESOLVED: 'Đã xử lý', CLOSED: 'Đã đóng' };
const safeError = error => ({
  400: 'Thông tin không hợp lệ. Hãy kiểm tra nội dung đã nhập.',
  401: 'Phiên đăng nhập không còn hợp lệ. Vui lòng đăng nhập lại.',
  403: 'Bạn không còn quyền truy cập yêu cầu này.',
  404: 'Yêu cầu này không còn tồn tại.',
  409: 'Có xung đột trạng thái. Đang tải lại để bạn kiểm tra trước khi gửi lại.',
}[error?.status] || 'Không thể xác nhận kết quả. Hãy kiểm tra trạng thái trước khi thử lại.');

export function SupportWidget({ open, onClose, inert = false }) {
  const [, refresh] = useState(sessionNow);
  useEffect(() => {
    const sync = () => refresh(sessionNow());
    window.addEventListener('storage', sync); window.addEventListener('focus', sync);
    const timer = window.setInterval(sync, 250);
    return () => {
      window.clearInterval(timer); window.removeEventListener('storage', sync); window.removeEventListener('focus', sync);
    };
  }, []);
  // Every render selects a fresh protected subtree by actual credential, not observer state.
  // Its state/refs/promises cannot be reused by another session, even before passive effects.
  const session = sessionNow();
  return <SupportSessionWidget key={session ?? 'anonymous'} session={session} open={open} onClose={onClose} inert={inert} />;
}

function SupportSessionWidget({ session, open, onClose, inert }) {
  const [list, setList] = useState(null);
  const [conversation, setConversation] = useState(null);
  const [messages, setMessages] = useState(null);
  const [recentReplies, setRecentReplies] = useState([]);
  const [mode, setMode] = useState('list');
  const [loading, setLoading] = useState(false);
  const [pending, setPending] = useState(false);
  const [notice, setNotice] = useState('');
  const [denied, setDenied] = useState(false);
  const [subject, setSubject] = useState('');
  const [initialMessage, setInitialMessage] = useState('');
  const [draft, setDraft] = useState('');
  const [uncertain, setUncertainState] = useState(null);
  const uncertainRef = useRef(null);
  const [reconciled, setReconciled] = useState(false);
  const epoch = useRef(0), controllers = useRef(new Set()), selected = useRef(null);
  const mutation = useRef(null), mounted = useRef(false), blockedSession = useRef(null);
  const live = useRef({ open, session });
  live.current = { open, session };

  function setUncertain(value) {
    // The write lock must change synchronously, before React commits the next render.
    uncertainRef.current = value; setUncertainState(value);
  }

  function invalidate() {
    epoch.current++;
    for (const controller of controllers.current) controller.abort();
    controllers.current.clear();
  }
  function current(generation, identity, id) {
    return mounted.current && live.current.open && epoch.current === generation &&
      live.current.session === identity && sessionNow() === identity && identity !== null &&
      blockedSession.current !== identity && selected.current === id;
  }
  function clearProtected() {
    setConversation(null); setMessages(null); setRecentReplies([]); setList(null); selected.current = null;
  }
  function failure(error, generation, identity, id, write = false) {
    if (!current(generation, identity, id)) return;
    if (error?.code === 'CANCELED' && !write) return;
    setNotice(safeError(error));
    setLoading(false);
    if (error?.status === 401) {
      blockedSession.current = identity;
      invalidate(); clearProtected(); setSubject(''); setInitialMessage(''); setDraft('');
      setUncertain(null); setDenied(true); setMode('list');
    } else if (error?.status === 403 || error?.status === 404) {
      invalidate(); clearProtected(); setDraft(''); setMode('list'); setDenied(error.status === 403);
    } else if (write && error?.outcomeUnknown) {
      setUncertain({ kind: id === null ? 'create' : 'reply', id }); setReconciled(false);
    }
  }
  async function readList(page = 0) {
    invalidate(); selected.current = null;
    setMode('list'); setConversation(null); setMessages(null); setList(null); setLoading(true);
    const generation = epoch.current, identity = live.current.session;
    const controller = new AbortController(); controllers.current.add(controller);
    try {
      if (!current(generation, identity, null)) return;
      const data = await customerChatService.getMyConversations({ page, size: 10, signal: controller.signal });
      if (current(generation, identity, null)) { setList(data); setDenied(false); return true; }
    } catch (error) { failure(error, generation, identity, null); }
    finally { controllers.current.delete(controller); if (current(generation, identity, null)) setLoading(false); }
  }
  async function readConversation(id, page = 0) {
    invalidate(); selected.current = id;
    setMode('detail'); setConversation(null); setMessages(null); setRecentReplies([]); setLoading(true);
    const generation = epoch.current, identity = live.current.session;
    const controller = new AbortController(); controllers.current.add(controller);
    try {
      if (!current(generation, identity, id)) return;
      const detail = await customerChatService.getConversation(id, { signal: controller.signal });
      if (!current(generation, identity, id)) return;
      const data = await customerChatService.getMessages(id, { page, size: 30, signal: controller.signal });
      if (current(generation, identity, id)) {
        setConversation(detail); setMessages(data); setDenied(false); return true;
      }
    } catch (error) { failure(error, generation, identity, id); }
    finally { controllers.current.delete(controller); if (current(generation, identity, id)) setLoading(false); }
  }

  useEffect(() => {
    mounted.current = true;
    return () => {
      mounted.current = false; invalidate();
    };
  }, []);
  useEffect(() => {
    blockedSession.current = null; mutation.current = null;
    setPending(false); setUncertain(null); setReconciled(false);
    setSubject(''); setInitialMessage(''); setDraft(''); setNotice(''); setDenied(false);
  }, [session]);
  useEffect(() => {
    invalidate(); clearProtected(); setLoading(false);
    if (!open && mutation.current) {
      setUncertain({ kind: mutation.current.kind, id: mutation.current.id }); setReconciled(false);
    }
    if (open && session && blockedSession.current !== session) void readList();
    return invalidate;
  }, [open, session]);

  function newConversation() {
    if (mutation.current || uncertainRef.current) return;
    invalidate(); selected.current = null; setConversation(null); setMessages(null);
    setMode('create'); setNotice(''); setLoading(false); setDraft('');
  }
  async function submit(event) {
    event.preventDefault();
    const identity = live.current.session, id = selected.current;
    if (mutation.current || uncertainRef.current || loading || denied || !current(epoch.current, identity, id)) return;
    const creating = mode === 'create';
    let payload;
    try {
      if (creating) payload = { subject: supportText(subject, 200), initialMessage: supportText(initialMessage, 10000) };
      else {
        if (!conversation || conversation.id !== id || conversation.status === 'CLOSED' || !validVersion(conversation.version)) return;
        payload = { content: supportText(draft, 10000), expectedVersion: conversation.version };
      }
    } catch { setNotice('Thông tin không hợp lệ. Chủ đề tối đa 200, nội dung tối đa 10.000 ký tự và không được để trống.'); return; }
    const generation = epoch.current;
    const operation = { identity, id, kind: creating ? 'create' : 'reply' };
    mutation.current = operation; setPending(true); setNotice('');
    try {
      // Do not abort writes on close: cancellation would not prove rollback.
      const result = creating ? await customerChatService.createConversation(payload) : await customerChatService.sendMessage(id, payload);
      if (!current(generation, identity, id)) {
        if (mounted.current && sessionNow() === identity && live.current.session === identity) {
          setUncertain({ kind: operation.kind, id }); setReconciled(false);
        }
        return;
      }
      if (creating) {
        setSubject(''); setInitialMessage(''); setDraft('');
        await readConversation(result.id);
      } else {
        setConversation(result.conversation); setDraft('');
        // Keep the exact page DTO/metadata. Confirmed replies are a separate bounded overlay,
        // deduplicated by server ID; no fabricated totals or Version. On historical pages,
        // show them separately rather than mixing different pages or discarding the envelope.
        setRecentReplies(previous => [result.message, ...previous.filter(item => item.id !== result.message.id)].slice(0, 30));
      }
    } catch (error) {
      if (!current(generation, identity, id)) {
        if (mounted.current && sessionNow() === identity && live.current.session === identity) {
          setUncertain({ kind: operation.kind, id }); setReconciled(false);
        }
        return;
      }
      failure(error, generation, identity, id, true);
      if (error?.status === 409) {
        if (creating) await readList(); else await readConversation(id);
      }
    } finally {
      if (mutation.current === operation) { mutation.current = null; if (mounted.current) setPending(false); }
    }
  }
  async function reconcile() {
    if (mutation.current || !uncertain) return;
    setNotice('Kiểm tra lại thủ công; hệ thống chưa có khóa chống tạo trùng. Không tự động gửi lại.');
    const ok = uncertain.kind === 'reply' ? await readConversation(uncertain.id) : await readList();
    if (ok) setReconciled(true);
  }

  if (!open) return null;
  const authenticated = session && session === sessionNow() && blockedSession.current !== session;
  const visibleMessages = messages ? [...new Map([
    ...(messages.number === 0 ? recentReplies : []), ...messages.content,
  ].map(item => [item.id, item])).values()].slice(0, messages.size).reverse() : [];
  return (
    <section inert={inert} role="region" aria-label="SportHub Support" className="fixed bottom-20 right-4 z-50 flex h-[min(600px,75dvh)] w-[calc(100%-2rem)] max-w-96 flex-col overflow-hidden rounded-2xl border border-border bg-card text-foreground shadow-2xl">
      <header className="flex items-center justify-between bg-primary p-3 text-primary-foreground">
        <h2 className="text-sm font-bold">SportHub Support</h2>
        <button type="button" onClick={onClose} aria-label="Đóng hỗ trợ" className={button}>Đóng</button>
      </header>
      {!authenticated ? <p className="p-4 text-sm">Vui lòng <Link to="/login">đăng nhập</Link> để được hỗ trợ.</p> : <>
        <div className="flex gap-2 border-b border-border p-2">
          <button type="button" disabled={pending} onClick={() => { setNotice(''); void readList(); }} className={button}>Danh sách</button>
          <button type="button" disabled={pending || !!uncertain || denied} onClick={newConversation} className={button}>Yêu cầu mới</button>
        </div>
        {notice && <p role="alert" className="p-3 text-xs">{notice}</p>}
        {uncertain && <div role="alert" className="border-b border-border p-3 text-xs">
          <p>Chưa xác nhận kết quả gửi. Giữ nguyên bản nháp; không tự động gửi lại. Hãy đối chiếu yêu cầu và tin nhắn trước khi quyết định gửi tiếp.</p>
          <button type="button" disabled={pending} onClick={reconcile} className={button}>Tải lại để đối soát</button>
          {reconciled && <button type="button" onClick={() => { setUncertain(null); setReconciled(false); }} className={button}>Tôi đã kiểm tra, cho phép gửi tiếp</button>}
        </div>}
        <div className="flex-1 space-y-3 overflow-y-auto p-3 text-sm" aria-busy={loading || pending}>
          {loading && <p role="status">Đang tải hỗ trợ…</p>}
          {pending && <p role="status">Đang gửi…</p>}
          {mode === 'list' && list && <>
            {list.empty && <p>Chưa có yêu cầu hỗ trợ.</p>}
            {list.content.map(item => <button key={item.id} type="button" disabled={pending || uncertain?.kind === 'reply'} className="block w-full rounded-lg border border-border p-3 text-left" onClick={() => { setNotice(''); setDraft(''); void readConversation(item.id); }}>
              <span>#{item.id} — {item.subject ?? 'Không có chủ đề'}</span>
              <span className="block text-xs">{statusLabel[item.status]} · {item.assignedStaff?.fullName || item.assignedStaff?.username || 'Chưa phân công'}</span>
              <time className="text-xs">{item.lastMessageAt ?? item.updatedAt}</time>
            </button>)}
            <div className="flex items-center gap-2">
              <button disabled={loading || list.first || pending} className={button} onClick={() => void readList(list.number - 1)}>Trang trước</button>
              <span>Trang {list.number + 1} · {list.totalElements} yêu cầu</span>
              <button disabled={loading || list.last || pending} className={button} onClick={() => void readList(list.number + 1)}>Trang sau</button>
            </div>
          </>}
          {mode === 'detail' && conversation && <>
            <h3>#{conversation.id} — {conversation.subject ?? 'Không có chủ đề'}</h3>
            <p>{statusLabel[conversation.status]} · {conversation.assignedStaff?.fullName || conversation.assignedStaff?.username || 'Chưa phân công'}</p>
            {messages && <>
              <p className="text-xs">Trang tin nhắn {messages.number + 1} (trang 1 là mới nhất)</p>
              {visibleMessages.map(item => <article key={item.id} data-message-id={item.id} className="rounded-lg border border-border bg-muted/20 p-2">
                <p className="text-xs font-bold">{item.sender.fullName || item.sender.username || 'Thành viên'}</p>
                <p className="whitespace-pre-wrap break-words">{item.content}</p><time className="text-xs">{item.sentAt}</time>
              </article>)}
              {messages.empty && visibleMessages.length === 0 && <p>Chưa có tin nhắn.</p>}
              {recentReplies.length > 0 && <>
                {messages.number > 0 && <aside aria-label="Tin nhắn vừa gửi" className="border-t border-border pt-2">
                  <p>Tin nhắn vừa gửi (ngoài trang lịch sử đang xem)</p>
                  {[...recentReplies].reverse().map(item => <article key={item.id} data-message-id={item.id}>
                    <p className="text-xs font-bold">{item.sender.fullName || item.sender.username || 'Thành viên'}</p>
                    <p className="whitespace-pre-wrap break-words">{item.content}</p><time className="text-xs">{item.sentAt}</time>
                  </article>)}
                </aside>}
                <button className={button} disabled={pending || loading} onClick={() => void readConversation(conversation.id)}>Tải trang tin mới nhất</button>
              </>}
              <div className="flex gap-2">
                <button className={button} disabled={pending || loading || messages.first} onClick={() => void readConversation(conversation.id, messages.number - 1)}>Tin mới hơn</button>
                <button className={button} disabled={pending || loading || messages.last} onClick={() => void readConversation(conversation.id, messages.number + 1)}>Tin cũ hơn</button>
              </div>
            </>}
            {conversation.status === 'CLOSED' ? <p>Yêu cầu này đã đóng. Bạn có thể tạo yêu cầu mới.</p> : <form onSubmit={submit}>
              <label>Nội dung trả lời<textarea aria-label="Nội dung trả lời" className={input} maxLength={10000} value={draft} disabled={pending} onChange={event => setDraft(event.target.value)} /></label>
              <button type="submit" className={button} disabled={pending || loading || !!uncertain || !validVersion(conversation.version)}>Gửi trả lời</button>
            </form>}
          </>}
          {mode === 'create' && <form onSubmit={submit} className="space-y-3">
            <label>Chủ đề<input aria-label="Chủ đề" className={input} maxLength={200} value={subject} disabled={pending} onChange={event => setSubject(event.target.value)} /></label>
            <label>Tin nhắn đầu tiên<textarea aria-label="Tin nhắn đầu tiên" className={input} maxLength={10000} value={initialMessage} disabled={pending} onChange={event => setInitialMessage(event.target.value)} /></label>
            <button type="submit" className={button} disabled={pending || !!uncertain}>Tạo yêu cầu</button>
          </form>}
          {mode !== 'create' && uncertain?.kind === 'create' && <p className="whitespace-pre-wrap">Bản nháp: {subject} — {initialMessage}</p>}
        </div>
      </>}
    </section>
  );
}
