import { CheckCheck, Clock3, MoreHorizontal, Search, Send, UserRound } from 'lucide-react';
import Swal from 'sweetalert2';
import { PageHeader } from '@/components/shared';
import { useMemo, useState } from 'react';

function initials(name) {
  if (!name) return 'KH';
  return name.split(' ').slice(-2).map((part) => part[0]).join('').toUpperCase();
}

function formatTime(value) {
  if (!value) return '';
  return new Date(value).toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit' });
}

function formatDateTime(value) {
  if (!value) return 'Chưa có';
  return new Date(value).toLocaleString('vi-VN', { hour: '2-digit', minute: '2-digit', day: '2-digit', month: '2-digit', year: 'numeric' });
}

function statusLabel(status) {
  if (status === 'OPEN') return 'Đang xử lý';
  if (status === 'RESOLVED') return 'Đã xử lý';
  if (status === 'CLOSED') return 'Đã đóng';
  return status || 'Không rõ';
}

function statusClass(status) {
  if (status === 'OPEN') return 'bg-emerald-500/10 text-emerald-600 dark:text-emerald-400';
  if (status === 'RESOLVED') return 'bg-amber-500/10 text-amber-600 dark:text-amber-400';
  if (status === 'CLOSED') return 'bg-muted text-muted-foreground';
  return 'bg-muted text-muted-foreground';
}

// =========================================================================
// DỮ LIỆU MOCK ĐỂ TEST GIAO DIỆN VÀ GIAO TÁC VỤ CHO THÀNH VIÊN KHÁC
// =========================================================================
const INITIAL_CONVERSATIONS = [
  {
    id: 101,
    subject: 'Hỗ trợ dời lịch đặt sân tennis',
    status: 'OPEN',
    createdAt: new Date(Date.now() - 3600000 * 3).toISOString(),
    lastMessageAt: new Date(Date.now() - 60000 * 5).toISOString(),
    customer: {
      id: 1,
      username: 'minhhuy',
      fullName: 'Lê Minh Huy',
      phone: '0901 234 567',
    },
    assignedStaff: {
      id: 99,
      username: 'admin',
      fullName: 'Quản trị viên SportHub',
    },
  },
  {
    id: 102,
    subject: 'Xác nhận thanh toán đơn SH20092601',
    status: 'OPEN',
    createdAt: new Date(Date.now() - 3600000 * 12).toISOString(),
    lastMessageAt: new Date(Date.now() - 3600000 * 2).toISOString(),
    customer: {
      id: 2,
      username: 'thanhcong',
      fullName: 'Bùi Thành Công',
      phone: '0912 345 678',
    },
    assignedStaff: null,
  },
  {
    id: 103,
    subject: 'Khiếu nại đèn sân bóng rổ',
    status: 'RESOLVED',
    createdAt: new Date(Date.now() - 3600000 * 24).toISOString(),
    lastMessageAt: new Date(Date.now() - 3600000 * 8).toISOString(),
    customer: {
      id: 3,
      username: 'hoangphuc',
      fullName: 'Võ Hoàng Phúc Hy',
      phone: '0988 776 655',
    },
    assignedStaff: {
      id: 99,
      username: 'admin',
      fullName: 'Quản trị viên SportHub',
    },
  },
  {
    id: 104,
    subject: 'Hỏi về quy định giải đấu mùa hè',
    status: 'CLOSED',
    createdAt: new Date(Date.now() - 3600000 * 48).toISOString(),
    lastMessageAt: new Date(Date.now() - 3600000 * 26).toISOString(),
    customer: {
      id: 4,
      username: 'ducthang',
      fullName: 'Trịnh Việt Thắng',
      phone: '0933 112 233',
    },
    assignedStaff: {
      id: 88,
      username: 'staff_thuy',
      fullName: 'Nguyễn Thu Thủy',
    },
  },
];

const INITIAL_MESSAGES_MAP = {
  101: [
    {
      id: 1,
      content: 'Chào admin, tối nay mình có lịch đặt sân tennis lúc 19:00 mà trời mưa to quá, mình có thể dời sang ngày mai được không ạ?',
      sentAt: new Date(Date.now() - 60000 * 30).toISOString(),
      sender: {
        id: 1,
        username: 'minhhuy',
        fullName: 'Lê Minh Huy',
        roles: ['ROLE_USER'],
      },
    },
    {
      id: 2,
      content: 'Dạ chào bạn Huy! SportHub hỗ trợ dời lịch miễn phí khi thời tiết xấu bạn nhé. Bạn muốn dời sang khung giờ nào ngày mai ạ?',
      sentAt: new Date(Date.now() - 60000 * 20).toISOString(),
      sender: {
        id: 99,
        username: 'admin',
        fullName: 'Quản trị viên SportHub',
        roles: ['ROLE_ADMIN'],
      },
    },
    {
      id: 3,
      content: 'Khoảng 18:00 hoặc 19:00 ngày mai sân 1 còn trống không admin kiểm tra giúp mình với nhé.',
      sentAt: new Date(Date.now() - 60000 * 5).toISOString(),
      sender: {
        id: 1,
        username: 'minhhuy',
        fullName: 'Lê Minh Huy',
        roles: ['ROLE_USER'],
      },
    },
  ],
  102: [
    {
      id: 4,
      content: 'Mình vừa chuyển khoản qua VNPay cho đơn SH20092601 nhưng hệ thống vẫn báo chờ thanh toán ạ.',
      sentAt: new Date(Date.now() - 3600000 * 2).toISOString(),
      sender: {
        id: 2,
        username: 'thanhcong',
        fullName: 'Bùi Thành Công',
        roles: ['ROLE_USER'],
      },
    },
  ],
  103: [
    {
      id: 5,
      content: 'Sân bóng rổ số 2 bị chập 1 bóng đèn ở góc phải sân, mong bên mình sửa sớm giúp tụi mình.',
      sentAt: new Date(Date.now() - 3600000 * 12).toISOString(),
      sender: {
        id: 3,
        username: 'hoangphuc',
        fullName: 'Võ Hoàng Phúc Hy',
        roles: ['ROLE_USER'],
      },
    },
    {
      id: 6,
      content: 'Cảm ơn phản hồi của bạn. Đội kỹ thuật đã thay bóng đèn mới và kiểm tra an toàn rồi nhé ạ.',
      sentAt: new Date(Date.now() - 3600000 * 8).toISOString(),
      sender: {
        id: 99,
        username: 'admin',
        fullName: 'Quản trị viên SportHub',
        roles: ['ROLE_ADMIN'],
      },
    },
  ],
  104: [
    {
      id: 7,
      content: 'Cho mình hỏi hạn chót đăng ký giải đấu hè là ngày mấy vậy shop?',
      sentAt: new Date(Date.now() - 3600000 * 28).toISOString(),
      sender: {
        id: 4,
        username: 'ducthang',
        fullName: 'Trịnh Việt Thắng',
        roles: ['ROLE_USER'],
      },
    },
    {
      id: 8,
      content: 'Dạ giải đấu đã chốt danh sách vào ngày hôm qua rồi bạn nhé. Hẹn bạn ở giải đấu mùa thu tới!',
      sentAt: new Date(Date.now() - 3600000 * 26).toISOString(),
      sender: {
        id: 88,
        username: 'staff_thuy',
        fullName: 'Nguyễn Thu Thủy',
        roles: ['ROLE_STAFF'],
      },
    },
  ],
};

export default function MessagesPage() {
  const [conversations, setConversations] = useState(INITIAL_CONVERSATIONS);
  const [selectedConversation, setSelectedConversation] = useState(INITIAL_CONVERSATIONS[0]);
  const [messagesMap, setMessagesMap] = useState(INITIAL_MESSAGES_MAP);

  // Tài khoản Admin thao tác (giả lập)
  const [operator] = useState({
    id: 99,
    username: 'admin',
    fullName: 'Quản trị viên SportHub',
    roles: ['ADMIN', 'ROLE_ADMIN'],
  });

  const [query, setQuery] = useState('');
  const [draft, setDraft] = useState('');
  const [statusFilter, setStatusFilter] = useState('');

  const messages = useMemo(() => {
    if (!selectedConversation?.id) return [];
    return messagesMap[selectedConversation.id] || [];
  }, [selectedConversation?.id, messagesMap]);

  const filtered = useMemo(() => {
    let list = conversations;
    if (statusFilter) {
      list = list.filter((conv) => conv.status === statusFilter);
    }
    const keyword = query.trim().toLowerCase();
    if (keyword) {
      list = list.filter((conversation) => {
        const customerName = conversation.customer?.fullName || '';
        const username = conversation.customer?.username || '';
        const subject = conversation.subject || '';
        return (
          customerName.toLowerCase().includes(keyword) ||
          username.toLowerCase().includes(keyword) ||
          subject.toLowerCase().includes(keyword)
        );
      });
    }
    return list;
  }, [conversations, query, statusFilter]);

  const openCount = conversations.filter((conversation) => conversation.status === 'OPEN').length;
  const isAdmin = operator?.roles?.includes('ADMIN') || operator?.roles?.includes('ROLE_ADMIN');
  const isAssignedToMe = selectedConversation?.assignedStaff?.id === operator?.id;
  const canReply = Boolean(selectedConversation && selectedConversation.status !== 'CLOSED' && (isAdmin || isAssignedToMe));

  const updateConversationInState = (updated) => {
    setSelectedConversation(updated);
    setConversations((current) => current.map((item) => (item.id === updated.id ? updated : item)));
  };

  const handleAssignToMe = () => {
    if (!selectedConversation || !operator?.id) return;
    const updated = {
      ...selectedConversation,
      assignedStaff: {
        id: operator.id,
        username: operator.username,
        fullName: operator.fullName,
      },
    };
    updateConversationInState(updated);
    Swal.fire({ icon: 'success', title: 'Đã nhận xử lý', timer: 1200, showConfirmButton: false });
  };

  const handleStatusChange = (status) => {
    if (!selectedConversation) return;
    const updated = { ...selectedConversation, status };
    updateConversationInState(updated);
  };

  const sendMessage = () => {
    const content = draft.trim();
    if (!content || !selectedConversation) return;

    if (!canReply) {
      const message = selectedConversation.status === 'CLOSED'
        ? 'Hội thoại này đã đóng.'
        : 'Bạn cần nhận xử lý hội thoại trước khi trả lời.';
      Swal.fire({ icon: 'warning', title: 'Chưa thể gửi tin nhắn', text: message });
      return;
    }

    const newMessage = {
      id: Date.now(),
      content,
      sentAt: new Date().toISOString(),
      sender: {
        id: operator.id,
        username: operator.username,
        fullName: operator.fullName,
        roles: operator.roles,
      },
    };

    setMessagesMap((prev) => ({
      ...prev,
      [selectedConversation.id]: [...(prev[selectedConversation.id] || []), newMessage],
    }));

    const lastMessageAt = newMessage.sentAt;
    const updated = { ...selectedConversation, lastMessageAt };
    updateConversationInState(updated);
    setDraft('');
  };

  const customer = selectedConversation?.customer;
  const assignedStaff = selectedConversation?.assignedStaff;

  return (
    <div className="flex flex-col gap-6">
      <PageHeader title="Tin nhắn khách hàng" description="Theo dõi và hỗ trợ khách hàng qua hệ thống SportHub.">
        <div className="flex items-center gap-2 rounded-full bg-success/10 px-3 py-2 text-xs font-semibold text-success">
          <span className="size-2 rounded-full bg-success" /> {openCount} yêu cầu đang mở
        </div>
      </PageHeader>

      <div className="mt-6 grid min-h-[650px] overflow-hidden rounded-2xl border border-border bg-card shadow-sm lg:grid-cols-[320px_minmax(0,1fr)_260px]">
        {/* Cột danh sách hội thoại */}
        <aside className="border-b border-border lg:border-b-0 lg:border-r">
          <div className="space-y-3 border-b border-border p-4">
            <div className="relative">
              <Search className="absolute left-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" />
              <input
                value={query}
                onChange={(event) => setQuery(event.target.value)}
                placeholder="Tìm khách hàng / chủ đề..."
                className="h-10 w-full rounded-lg border border-input bg-muted/50 pl-9 pr-3 text-sm outline-none ring-primary focus:ring-2"
              />
            </div>
            <select
              value={statusFilter}
              onChange={(event) => setStatusFilter(event.target.value)}
              className="h-9 w-full rounded-lg border border-input bg-background px-3 text-xs outline-none focus:ring-2 focus:ring-primary"
            >
              <option value="">Tất cả trạng thái</option>
              <option value="OPEN">Đang xử lý</option>
              <option value="RESOLVED">Đã xử lý</option>
              <option value="CLOSED">Đã đóng</option>
            </select>
          </div>

          <div className="flex max-h-[570px] flex-col overflow-y-auto">
            {filtered.length === 0 ? (
              <div className="p-5 text-center text-xs text-muted-foreground">Không có yêu cầu hỗ trợ.</div>
            ) : (
              filtered.map((conversation) => {
                const name = conversation.customer?.fullName || conversation.customer?.username || 'Khách hàng';
                const active = selectedConversation?.id === conversation.id;
                return (
                  <button
                    key={conversation.id}
                    onClick={() => setSelectedConversation(conversation)}
                    className={`flex items-start gap-3 border-b border-border p-4 text-left transition hover:bg-muted/60 ${active ? 'bg-primary/8' : ''}`}
                  >
                    <span className="flex size-10 shrink-0 items-center justify-center rounded-full bg-primary/15 text-xs font-bold text-primary">
                      {initials(name)}
                    </span>
                    <span className="min-w-0 flex-1">
                      <span className="flex items-center justify-between gap-2">
                        <strong className="truncate text-sm">{name}</strong>
                        <small className="shrink-0 text-[10px] text-muted-foreground">
                          {formatTime(conversation.lastMessageAt)}
                        </small>
                      </span>
                      <span className="mt-1 block truncate text-xs text-muted-foreground">
                        {conversation.subject || 'Yêu cầu hỗ trợ'}
                      </span>
                      <span className={`mt-2 inline-flex rounded-full px-2 py-0.5 text-[10px] font-semibold ${statusClass(conversation.status)}`}>
                        {statusLabel(conversation.status)}
                      </span>
                    </span>
                  </button>
                );
              })
            )}
          </div>
        </aside>

        {/* Khung chat nội dung */}
        <section className="flex min-h-[650px] flex-col">
          {!selectedConversation ? (
            <div className="flex flex-1 items-center justify-center text-sm text-muted-foreground">
              Chọn một hội thoại để bắt đầu xử lý.
            </div>
          ) : (
            <>
              <header className="flex items-center justify-between gap-3 border-b border-border px-5 py-4">
                <div className="flex min-w-0 items-center gap-3">
                  <span className="flex size-10 shrink-0 items-center justify-center rounded-full bg-primary/15 text-sm font-bold text-primary">
                    {initials(customer?.fullName || customer?.username)}
                  </span>
                  <div className="min-w-0">
                    <h3 className="truncate font-bold">{customer?.fullName || customer?.username || 'Khách hàng'}</h3>
                    <p className="truncate text-xs text-muted-foreground">
                      @{customer?.username} · {selectedConversation.subject || 'Yêu cầu hỗ trợ'}
                    </p>
                  </div>
                </div>
                <div className="flex shrink-0 items-center gap-2">
                  {!assignedStaff && (
                    <button onClick={handleAssignToMe} className="rounded-lg bg-primary px-3 py-2 text-xs font-bold text-primary-foreground hover:brightness-95">
                      Nhận xử lý
                    </button>
                  )}
                  {selectedConversation.status === 'OPEN' && (
                    <button onClick={() => handleStatusChange('RESOLVED')} className="rounded-lg border border-border px-3 py-2 text-xs font-semibold hover:bg-muted">
                      Đã xử lý
                    </button>
                  )}
                  {selectedConversation.status !== 'CLOSED' && (
                    <button onClick={() => handleStatusChange('CLOSED')} className="rounded-lg border border-border px-3 py-2 text-xs font-semibold text-destructive hover:bg-destructive/10">
                      Đóng
                    </button>
                  )}
                  {selectedConversation.status === 'CLOSED' && (
                    <button onClick={() => handleStatusChange('OPEN')} className="rounded-lg border border-border px-3 py-2 text-xs font-semibold hover:bg-muted">
                      Mở lại
                    </button>
                  )}
                  <button onClick={() => Swal.fire({ icon: 'info', title: 'Đã làm mới dữ liệu mock', timer: 1000, showConfirmButton: false })} className="rounded-lg p-2 text-muted-foreground hover:bg-muted" title="Làm mới">
                    <MoreHorizontal className="size-4" />
                  </button>
                </div>
              </header>

              <div className="flex-1 space-y-4 overflow-y-auto bg-muted/20 p-5">
                {messages.length === 0 ? (
                  <div className="text-center text-xs text-muted-foreground">Chưa có tin nhắn.</div>
                ) : (
                  messages.map((message) => {
                    const isCustomerMessage = message.sender?.id === customer?.id;
                    const senderName = message.sender?.fullName || message.sender?.username || 'Người dùng';
                    const senderRole = message.sender?.roles?.join(', ') || '';
                    return (
                      <div key={message.id} className={`flex flex-col ${isCustomerMessage ? 'items-start' : 'items-end'}`}>
                        <div className={`max-w-[78%] rounded-2xl px-4 py-3 text-sm ${isCustomerMessage ? 'rounded-bl-md bg-card shadow-sm' : 'rounded-br-md bg-primary text-primary-foreground'}`}>
                          <p>{message.content}</p>
                          <div className={`mt-1 flex items-center justify-end gap-1 text-[10px] ${isCustomerMessage ? 'text-muted-foreground' : 'text-primary-foreground/70'}`}>
                            <span>{formatTime(message.sentAt)}</span>
                            {!isCustomerMessage && <CheckCheck className="size-3" />}
                          </div>
                        </div>
                        <span className="mt-1 px-1 text-[10px] text-muted-foreground">
                          {senderName}{senderRole ? ` · ${senderRole}` : ''}
                        </span>
                      </div>
                    );
                  })
                )}
              </div>

              <div className="border-t border-border bg-card p-4">
                {selectedConversation.status === 'CLOSED' ? (
                  <div className="rounded-xl bg-muted px-4 py-3 text-center text-xs text-muted-foreground">
                    Hội thoại đã đóng. Mở lại nếu cần tiếp tục hỗ trợ.
                  </div>
                ) : !canReply ? (
                  <div className="rounded-xl bg-amber-500/10 px-4 py-3 text-center text-xs font-medium text-amber-700 dark:text-amber-400">
                    Hội thoại đang thuộc nhân viên khác hoặc chưa được giao cho bạn. Hãy nhận xử lý trước khi trả lời.
                  </div>
                ) : (
                  <>
                    <div className="mb-2 flex gap-2">
                      <button
                        className="rounded-full border border-border px-3 py-1 text-[11px] text-muted-foreground hover:bg-muted"
                        onClick={() => setDraft('Mình đã kiểm tra và sẽ hỗ trợ bạn ngay nhé.')}
                      >
                        Mẫu trả lời nhanh
                      </button>
                      <button
                        className="rounded-full border border-border px-3 py-1 text-[11px] text-muted-foreground hover:bg-muted"
                        onClick={() => setDraft('Bạn vui lòng gửi thêm thông tin giúp mình nhé.')}
                      >
                        Xin thêm thông tin
                      </button>
                    </div>
                    <div className="flex items-end gap-2 rounded-xl border border-input bg-muted/30 p-2">
                      <textarea
                        value={draft}
                        onChange={(event) => setDraft(event.target.value)}
                        onKeyDown={(event) => {
                          if (event.key === 'Enter' && !event.shiftKey && !event.nativeEvent.isComposing && event.keyCode !== 229) {
                            event.preventDefault();
                            sendMessage();
                          }
                        }}
                        placeholder="Nhập tin nhắn..."
                        rows={1}
                        className="max-h-24 min-h-9 flex-1 resize-none bg-transparent px-1 py-2 text-sm outline-none"
                      />
                      <button
                        onClick={sendMessage}
                        disabled={!draft.trim()}
                        className="rounded-lg bg-primary p-2 text-primary-foreground shadow-sm transition hover:brightness-95 disabled:cursor-not-allowed disabled:opacity-50"
                        aria-label="Gửi tin nhắn"
                      >
                        <Send className="size-4" />
                      </button>
                    </div>
                  </>
                )}
              </div>
            </>
          )}
        </section>

        {/* Cột thông tin chi tiết khách hàng bên phải */}
        <aside className="hidden border-l border-border bg-muted/20 p-5 lg:block">
          {!selectedConversation ? (
            <div className="text-center text-xs text-muted-foreground">Chưa chọn khách hàng.</div>
          ) : (
            <>
              <div className="flex flex-col items-center border-b border-border pb-5">
                <span className="flex size-20 items-center justify-center rounded-full bg-primary/15 text-xl font-bold text-primary">
                  {initials(customer?.fullName || customer?.username)}
                </span>
                <h3 className="mt-3 text-center font-bold">{customer?.fullName || customer?.username}</h3>
                <p className="text-xs text-muted-foreground">@{customer?.username}</p>
                <span className={`mt-2 rounded-full px-2.5 py-1 text-[10px] font-bold ${statusClass(selectedConversation.status)}`}>
                  {statusLabel(selectedConversation.status)}
                </span>
              </div>
              <div className="space-y-4 py-5 text-xs">
                <div>
                  <p className="mb-1 text-muted-foreground">Mã khách hàng</p>
                  <p className="font-mono font-medium">#{customer?.id}</p>
                </div>
                <div>
                  <p className="mb-1 text-muted-foreground">Số điện thoại</p>
                  <p className="font-medium">{customer?.phone || 'Chưa cập nhật'}</p>
                </div>
                <div>
                  <p className="mb-1 text-muted-foreground">Chủ đề</p>
                  <p className="font-medium">{selectedConversation.subject || 'Yêu cầu hỗ trợ'}</p>
                </div>
                <div>
                  <p className="mb-1 text-muted-foreground">Người phụ trách</p>
                  <p className="font-medium">{assignedStaff?.fullName || assignedStaff?.username || 'Chưa phân công'}</p>
                </div>
                <div>
                  <p className="mb-1 text-muted-foreground">Tạo lúc</p>
                  <p className="font-medium">{formatDateTime(selectedConversation.createdAt)}</p>
                </div>
                <div>
                  <p className="mb-1 text-muted-foreground">Hoạt động gần nhất</p>
                  <p className="font-medium">{formatDateTime(selectedConversation.lastMessageAt)}</p>
                </div>
              </div>
              <div className="border-t border-border pt-4">
                <p className="mb-3 text-xs font-bold uppercase tracking-wider text-muted-foreground">Tác vụ nhanh</p>
                <button className="flex w-full items-center gap-2 rounded-lg border border-border bg-card px-3 py-2 text-xs font-semibold hover:bg-muted">
                  <UserRound className="size-4" /> Khách hàng #{customer?.id}
                </button>
                <div className="mt-2 flex items-center gap-2 rounded-lg border border-border bg-card px-3 py-2 text-xs">
                  <Clock3 className="size-4" />
                  <span>{statusLabel(selectedConversation.status)}</span>
                </div>
              </div>
            </>
          )}
        </aside>
      </div>
    </div>
  );
}