import { useEffect, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import customerChatService from '@/services/support-chat/customerChatService';
import { supportText } from '@/services/support-chat/support-contract';
import { subscribeSupportRealtime } from '@/services/support-chat/support-realtime';
import { getAuthClaims } from '@/services/authz';
import { SupportIcon, SupportStatus, SupportTime, SupportEmpty, SupportBubble, SupportMessageList, SupportQuickReplies, SupportSubjectPicker } from '@/components/support/support-ui';

// UI session hints are never authority. Every API operation is authorized by Policy B.
const sessionNow = () => getAuthClaims().isAuthenticated ? localStorage.getItem('accessToken') : null;
const validVersion = value => Number.isSafeInteger(value) && value >= 0;
const button = 'support-button';
const input = 'support-input';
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
  const [unread, setUnread] = useState({}), [previews, setPreviews] = useState({});
  const realtime = useRef(null), realtimeDirty = useRef(false);
  const notificationsDenied = useRef(false);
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
  const [heading, setHeading] = useState(''), [historyOpen, setHistoryOpen] = useState(false), [historySearch, setHistorySearch] = useState('');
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
      notificationsDenied.current = true;
      setUnread({}); setPreviews({});
      blockedSession.current = identity;
      invalidate(); clearProtected(); setSubject(''); setHeading(''); setInitialMessage(''); setDraft('');
      setUncertain(null); setDenied(true); setMode('list');
    } else if (error?.status === 403 || error?.status === 404) {
      notificationsDenied.current = true;
      setUnread({}); setPreviews({});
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
      if (current(generation, identity, null)) { setList(data); setDenied(false); notificationsDenied.current = false; return true; }
    } catch (error) { failure(error, generation, identity, null); }
    finally { controllers.current.delete(controller); if (current(generation, identity, null)) setLoading(false); }
  }
  async function readConversation(id, page = 0) {
    invalidate(); selected.current = id;
    setMode('detail'); setHistoryOpen(false); setConversation(null); setMessages(null); setRecentReplies([]); setLoading(true);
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
    setSubject(''); setHeading(''); setInitialMessage(''); setDraft(''); setNotice(''); setDenied(false);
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
    setMode('create'); setNotice(''); setLoading(false); setDraft(''); setHeading(''); setHistoryOpen(false); setSubject(value => value || 'Đặt sân');
  }
  async function submit(event) {
    event.preventDefault();
    const identity = live.current.session, id = selected.current;
    if (mutation.current || uncertainRef.current || loading || denied || !current(epoch.current, identity, id)) return;
    const creating = mode === 'create';
    let payload;
    try {
      if (creating) payload = { subject: supportText(heading.trim() ? `${subject} — ${heading}` : subject, 200), initialMessage: supportText(initialMessage, 10000) };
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
        setSubject(''); setHeading(''); setInitialMessage(''); setDraft('');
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

  realtime.current = async event => {
    if (!mounted.current || sessionNow() !== session || blockedSession.current === session || notificationsDenied.current) return;
    if (event.type === 'message' && (!open || event.conversationId !== selected.current))
      setUnread(value => ({ ...value, [event.conversationId]: (value[event.conversationId] || 0) + 1 }));
    if (!open || mutation.current || uncertainRef.current || loading) { realtimeDirty.current = true; return; }
    realtimeDirty.current = false;
    const activeId = selected.current;
    if (activeId && (event.type === 'resync' || event.conversationId === activeId))
      await readConversation(activeId, messages?.number ?? 0);
    if (!mounted.current || notificationsDenied.current || sessionNow() !== session || mutation.current || uncertainRef.current) return;
    const generation = epoch.current, controller = new AbortController(); controllers.current.add(controller);
    try {
      const result = await customerChatService.getMyConversations({ page: list?.number ?? 0, size: 10, signal: controller.signal });
      if (current(generation, session, activeId) && !mutation.current && !uncertainRef.current) setList(result);
      if (event.type === 'message' && current(generation, session, activeId) && !mutation.current && !uncertainRef.current) {
        const latest = await customerChatService.getMessages(event.conversationId, { page: 0, size: 1, signal: controller.signal });
        if (current(generation, session, activeId) && !mutation.current && !uncertainRef.current)
          setPreviews(value => ({ ...value, [event.conversationId]: latest.content[0]?.content || '' }));
      }
    } catch (error) { failure(error, generation, session, activeId); }
    finally { controllers.current.delete(controller); }
  };
  useEffect(() => subscribeSupportRealtime(session, event => void realtime.current?.(event)), [session]);
  useEffect(() => {
    if (open && conversation?.id) setUnread(value => { if (!value[conversation.id]) return value; const next = { ...value }; delete next[conversation.id]; return next; });
  }, [open, conversation?.id]);
  useEffect(() => {
    if (open && !pending && !uncertain && !loading && realtimeDirty.current) void realtime.current?.({ type: 'resync' });
  }, [open, pending, uncertain, loading]);

  if (!open) return session && sessionNow() === session && blockedSession.current !== session && Object.values(unread).some(Boolean)
    ? <span className="support-unread-floating" role="status" aria-label="Tin nhắn hỗ trợ chưa đọc">{Object.values(unread).reduce((sum, value) => sum + value, 0)}</span> : null;
  const authenticated = session && session === sessionNow() && blockedSession.current !== session;
  const visibleMessages = messages ? [...new Map([
    ...(messages.number === 0 ? recentReplies : []), ...messages.content,
  ].map(item => [item.id, item])).values()].slice(0, messages.size).reverse() : [];
  const historyItems = (list?.content || []).filter(item => `${item.id} ${item.subject || ''} ${statusLabel[item.status]}`.toLocaleLowerCase('vi').includes(historySearch.toLocaleLowerCase('vi')));
  const creatingSubject = heading.trim() ? `${subject} — ${heading}` : subject;
  const createValid = !!subject.trim() && creatingSubject.length <= 200 && !!initialMessage.trim() && initialMessage.length <= 10000;
  const historyRows = <>
    {list && historyItems.map(item => <button key={item.id} type="button" disabled={pending || uncertain?.kind === 'reply'} className="support-conversation-row" aria-current={conversation?.id === item.id} onClick={() => { setNotice(''); setDraft(''); void readConversation(item.id); }}>
      <div className="support-row-copy"><span className="text-xs font-semibold">#{item.id} — {item.subject ?? 'Không có chủ đề'}</span><span className="support-row-subject">{item.assignedStaff?.fullName || item.assignedStaff?.username || 'Chưa phân công'}</span>{previews[item.id] && <span className="support-row-subject">{previews[item.id]}</span>}<span className="support-row-heading"><SupportStatus status={item.status} /><SupportTime value={item.lastMessageAt ?? item.updatedAt} /></span>{unread[item.id] > 0 && <span className="support-status" aria-label="Tin nhắn chưa đọc">{unread[item.id]} mới</span>}</div>
    </button>)}
    {list && (list.empty || historyItems.length === 0) && <SupportEmpty title={list.empty ? 'Chưa có yêu cầu hỗ trợ.' : 'Không tìm thấy yêu cầu'}>Tạo một cuộc trò chuyện để SportHub hỗ trợ bạn.</SupportEmpty>}
    {list && <div className="support-pagination"><button disabled={loading || list.first || pending} className={button} onClick={() => void readList(list.number - 1)}>Trang trước</button><span>Trang {list.number + 1} · {list.totalElements} yêu cầu</span><button disabled={loading || list.last || pending} className={button} onClick={() => void readList(list.number + 1)}>Trang sau</button></div>}
  </>;
  return (
    <section inert={inert} role="region" aria-label="SportHub Support" className="support-widget">
      <header className="support-widget-header">
        <div><h2>SportHub Support</h2><p>{mode === 'create' ? 'Yêu cầu mới' : conversation ? statusLabel[conversation.status] : 'Luôn sẵn sàng lắng nghe bạn'}</p></div>
        <button type="button" onClick={onClose} aria-label="Đóng hỗ trợ" className={button}><SupportIcon name="close" /><span className="sr-only">Đóng</span></button>
      </header>
      {!authenticated ? <SupportEmpty title="Chào bạn!"><span>Vui lòng <Link to="/login" className="font-semibold text-primary underline">đăng nhập</Link> để được hỗ trợ.</span></SupportEmpty> : <>
        <div className="support-widget-nav">
          <div className="support-widget-nav-heading"><span className="mr-auto">Lịch sử hội thoại</span><button type="button" className={button} aria-label="Danh sách" title="Về danh sách hội thoại" disabled={pending} onClick={() => { setHistoryOpen(false); setNotice(''); void readList(); }}><SupportIcon name="refresh" /><span className="sr-only">Danh sách</span></button><button type="button" disabled={pending || !!uncertain || denied} onClick={newConversation} className={`${button} support-button-primary`}><SupportIcon name="plus" />Yêu cầu mới</button></div>
          <button type="button" className="support-history-trigger" aria-expanded={historyOpen} aria-controls="support-history-options" disabled={pending} onClick={() => setHistoryOpen(value => !value)}><span>{mode === 'create' ? 'Đang tạo yêu cầu mới' : conversation ? `#${conversation.id} · ${conversation.subject ?? 'Yêu cầu hỗ trợ'}` : 'Chọn cuộc hội thoại'}</span><SupportIcon name="chevron" /></button>
          {conversation && mode === 'detail' && <p className="support-field-hint mt-2">Người phụ trách: <strong>{conversation.assignedStaff?.fullName || conversation.assignedStaff?.username || 'Chưa phân công'}</strong></p>}
          {historyOpen && <div id="support-history-options" className="support-history-menu"><div className="support-search"><SupportIcon name="search" /><input aria-label="Tìm lịch sử trong trang" className={input} placeholder="Tìm chủ đề, mã hoặc trạng thái…" maxLength={100} value={historySearch} onChange={event => setHistorySearch(event.target.value)} /></div><p className="support-field-hint px-2 py-1">Tìm trong trang lịch sử hiện tại.</p>{historyRows}<button type="button" className={button} disabled={pending} onClick={() => { setHistoryOpen(false); setNotice(''); void readList(); }}>Danh sách</button></div>}

        </div>
        {notice && <p role="alert" className="support-widget-notice">{notice}</p>}
        {uncertain && <div role="alert" className="support-widget-notice"><p>Chưa xác nhận kết quả gửi. Giữ nguyên bản nháp; không tự động gửi lại. Hãy đối chiếu yêu cầu và tin nhắn trước khi quyết định gửi tiếp.</p><button type="button" disabled={pending} onClick={reconcile} className={button}>Tải lại để đối soát</button>{reconciled && <button type="button" onClick={() => { setUncertain(null); setReconciled(false); }} className={button}>Tôi đã kiểm tra, cho phép gửi tiếp</button>}</div>}
        {loading && <p role="status" className="support-widget-notice">Đang tải hỗ trợ…</p>}
        {pending && <p role="status" className="support-widget-notice">Đang gửi…</p>}
        {mode === 'list' && <div className="support-message-scroll" aria-busy={loading}><div className="support-search mb-2"><SupportIcon name="search" /><input aria-label="Tìm yêu cầu trong trang" className={input} placeholder="Tìm yêu cầu hỗ trợ…" value={historySearch} maxLength={100} onChange={event => setHistorySearch(event.target.value)} /></div>{historyRows}{!list && !loading && <SupportEmpty title="Chưa tải được hội thoại"><span>Kiểm tra kết nối rồi tải lại danh sách để tiếp tục.</span><button type="button" className={`${button} mt-3`} disabled={pending} onClick={() => void readList()}>Danh sách</button></SupportEmpty>}</div>}
        {mode === 'detail' && conversation && <>
          <SupportMessageList conversationId={conversation.id} page={messages?.number} revision={visibleMessages.map(item => item.id).join(',')}>
            <h3 className="sr-only">#{conversation.id} — {conversation.subject ?? 'Không có chủ đề'}</h3>
            {messages && <>
              <p className="support-message-meta">Trang tin nhắn {messages.number + 1} (trang 1 là mới nhất)</p>
              {visibleMessages.map(item => <SupportBubble key={item.id} message={item} own={item.sender.id === conversation.customer.id} />)}
              {messages.empty && visibleMessages.length === 0 && <SupportEmpty title="Chưa có tin nhắn.">Mọi trao đổi về yêu cầu này sẽ hiển thị ở đây.</SupportEmpty>}
              {recentReplies.length > 0 && <>
                {messages.number > 0 && <aside aria-label="Tin nhắn vừa gửi"><p className="support-message-meta">Tin nhắn vừa gửi (ngoài trang lịch sử đang xem)</p>{[...recentReplies].reverse().map(item => <SupportBubble key={item.id} message={item} own={item.sender.id === conversation.customer.id} />)}</aside>}
                <button className={button} disabled={pending || loading} onClick={() => void readConversation(conversation.id)}>Tải trang tin mới nhất</button>
              </>}
              <div className="flex flex-wrap justify-center gap-2 py-3"><button className={button} disabled={pending || loading || messages.first} onClick={() => void readConversation(conversation.id, messages.number - 1)}>Tin mới hơn</button><button className={button} disabled={pending || loading || messages.last} onClick={() => void readConversation(conversation.id, messages.number + 1)}>Tin cũ hơn</button></div>
            </>}
          </SupportMessageList>
          {conversation.status === 'CLOSED' ? <p className="support-composer text-xs text-muted-foreground">Yêu cầu này đã đóng. Bạn có thể tạo yêu cầu mới.</p> : <form onSubmit={submit} className="support-composer">
            <SupportQuickReplies customer disabled={pending || loading || !!uncertain || denied} onChoose={setDraft} />
            <label className="support-field"><span className="sr-only">Nội dung trả lời</span><div className="support-composer-row"><textarea aria-label="Nội dung trả lời" className={input} placeholder="Nhập tin nhắn…" maxLength={10000} value={draft} disabled={pending} onChange={event => setDraft(event.target.value)} onKeyDown={event => {
              if (event.key === 'Enter' && !event.shiftKey && !event.nativeEvent.isComposing && event.keyCode !== 229) { event.preventDefault(); void submit(event); }
            }} /><button type="submit" className={`${button} support-button-primary support-send`} disabled={pending || !!uncertain || !validVersion(conversation.version) || !draft.trim()}><SupportIcon name="send" /><span className="sr-only">Gửi</span></button></div></label>
          </form>}
        </>}
        {mode === 'create' && <form onSubmit={submit} className="support-widget-create">
          <div className="support-widget-create-fields"><div className="support-field"><span>Chủ đề</span><SupportSubjectPicker value={subject} onChange={setSubject} disabled={pending} /></div><details><summary className="support-field-hint cursor-pointer">Tiêu đề chi tiết (tùy chọn)</summary><label className="support-field mt-2"><span className="sr-only">Tiêu đề chi tiết yêu cầu</span><input aria-label="Tiêu đề chi tiết yêu cầu" className={input} maxLength={Math.max(0, 200 - subject.length - 3)} value={heading} disabled={pending} onChange={event => setHeading(event.target.value)} /></label></details></div>
          <div className="support-message-scroll"><SupportEmpty title="Bắt đầu cuộc trò chuyện">Chọn chủ đề và nhập tin nhắn đầu tiên để tạo yêu cầu hỗ trợ.</SupportEmpty></div>
          <div className="support-composer"><SupportQuickReplies customer disabled={pending || !!uncertain || denied} onChoose={setInitialMessage} /><label className="support-field"><span className="sr-only">Tin nhắn đầu tiên</span><div className="support-composer-row"><textarea aria-label="Tin nhắn đầu tiên" className={input} placeholder="Bạn cần SportHub hỗ trợ điều gì?" maxLength={10000} value={initialMessage} disabled={pending} onChange={event => setInitialMessage(event.target.value)} /><button type="submit" className={`${button} support-button-primary support-send`} disabled={pending || !!uncertain || !createValid}><SupportIcon name="send" /><span className="sr-only">Tạo yêu cầu</span></button></div></label></div>
        </form>}
        {mode !== 'create' && uncertain?.kind === 'create' && <p className="support-widget-notice whitespace-pre-wrap">Bản nháp: {subject} — {heading} — {initialMessage}</p>}
      </>}
    </section>
  );
}
