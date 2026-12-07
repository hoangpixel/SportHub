import { useEffect, useRef } from 'react';
import { Select2 } from '@/components/ui/select2';
import './support-chat.css';

export const supportSubjects = ['Đặt sân', 'Thanh toán', 'Tài khoản', 'Góp ý', 'Khác'];
export function SupportSubjectPicker({ value, onChange, disabled }) {
  const options = value && !supportSubjects.includes(value) ? [...supportSubjects, value] : supportSubjects;
  return (
    <Select2
      aria-label="Chủ đề"
      searchLabel="Tìm hoặc nhập chủ đề"
      searchPlaceholder="Tìm hoặc nhập chủ đề…"
      className="support-input w-full"
      placeholder="Chọn hoặc nhập chủ đề"
      maxTagLength={200}
      value={value ?? ''}
      disabled={disabled}
      onChange={(event) => onChange(event.target.value)}
    >
      <option value="" data-select2-option />
      {options.map((subject) => (
        <option key={subject} value={subject} data-select2-option>
          {subject}
        </option>
      ))}
    </Select2>
  );
}
export const supportStatusLabels = { OPEN: 'Đang mở', RESOLVED: 'Đã xử lý', CLOSED: 'Đã đóng' };
export const supportName = (person) => person?.fullName || person?.username || 'Khách hàng';
export function SupportIcon({ name = 'chat', ...props }) {
  const paths = {
    chat: 'M21 11.5a8.4 8.4 0 0 1-.9 3.8 8.5 8.5 0 0 1-7.6 4.7 8.4 8.4 0 0 1-3.8-.9L3 21l1.9-5.7a8.4 8.4 0 0 1-.9-3.8 8.5 8.5 0 0 1 4.7-7.6 8.4 8.4 0 0 1 3.8-.9h.5a8.5 8.5 0 0 1 8 8v.5Z',
    search: 'm21 21-4.4-4.4M19 10.5a8.5 8.5 0 1 1-17 0 8.5 8.5 0 0 1 17 0Z',
    plus: 'M12 5v14M5 12h14',
    close: 'm6 6 12 12M6 18 18 6',
    send: 'm22 2-7 20-4-9-9-4 20-7ZM22 2 11 13',
    chevron: 'm6 9 6 6 6-6',
    arrow: 'm12 5-7 7 7 7M5 12h14',
    refresh: 'M20 7v5h-5M4 17v-5h5M6.1 7a7 7 0 0 1 11.6-2L20 8M4 16l2.3 3A7 7 0 0 0 18 17',
  };
  return (
    <svg
      {...props}
      aria-hidden="true"
      width="18"
      height="18"
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth="1.7"
      strokeLinecap="round"
      strokeLinejoin="round"
    >
      <path d={paths[name] || paths.chat} />
    </svg>
  );
}
export function SupportAvatar({ person, large = false }) {
  return (
    <span aria-hidden="true" className={`support-avatar${large ? ' support-avatar-large' : ''}`}>
      {supportName(person).trim().slice(0, 1).toLocaleUpperCase('vi')}
    </span>
  );
}
export function SupportStatus({ status }) {
  return (
    <span className="support-status" data-status={status}>
      {supportStatusLabels[status] || status}
    </span>
  );
}
export function SupportTime({ value, date = false }) {
  const parsed = value && new Date(value);
  const valid = parsed && !Number.isNaN(parsed.getTime());
  return (
    <time dateTime={valid ? value : undefined} title={valid ? parsed.toLocaleString('vi-VN') : undefined}>
      {valid
        ? parsed.toLocaleString(
            'vi-VN',
            date
              ? { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' }
              : { hour: '2-digit', minute: '2-digit' }
          )
        : '—'}
    </time>
  );
}
export function SupportEmpty({ title, children }) {
  return (
    <div className="support-empty">
      <span className="support-empty-icon">
        <SupportIcon />
      </span>
      <h3>{title}</h3>
      {children && <p>{children}</p>}
    </div>
  );
}
export function SupportBubble({ message, own }) {
  return (
    <article data-message-id={message.id} className={`support-message${own ? ' support-message-own' : ''}`}>
      <div className="support-bubble">
        <p>{message.content}</p>
        <SupportTime value={message.sentAt} />
      </div>
      <span className="support-message-sender">{supportName(message.sender)}</span>
    </article>
  );
}
export function SupportMessageList({ children, conversationId, page, revision, className = '' }) {
  const scroller = useRef(null),
    nearBottom = useRef(true),
    previous = useRef(null);
  useEffect(() => {
    const key = `${conversationId}:${page}`;
    if (scroller.current && (previous.current !== key || (page === 0 && nearBottom.current)))
      scroller.current.scrollTo({ top: scroller.current.scrollHeight, behavior: 'auto' });
    previous.current = key;
  }, [conversationId, page, revision]);
  return (
    <div
      ref={scroller}
      className={`support-message-scroll ${className}`}
      onScroll={(event) => {
        const node = event.currentTarget;
        nearBottom.current = node.scrollHeight - node.scrollTop - node.clientHeight < 100;
      }}
    >
      {children}
    </div>
  );
}
export function SupportQuickReplies({ onChoose, disabled, customer = false }) {
  const replies = customer
    ? [
        ['Hỏi đặt sân', 'Tôi cần được hỗ trợ về việc đặt sân.'],
        ['Thanh toán', 'Tôi cần kiểm tra thông tin thanh toán.'],
      ]
    : [
        ['Chào khách hàng', 'Chào bạn, SportHub đã nhận được yêu cầu. Mình có thể hỗ trợ gì thêm cho bạn?'],
        ['Xin thêm thông tin', 'Bạn có thể cung cấp thêm thông tin để SportHub hỗ trợ chính xác hơn không?'],
      ];
  return (
    <div className="support-quick-replies" aria-label="Gợi ý trả lời">
      {replies.map(([label, content]) => (
        <button key={label} type="button" disabled={disabled} onClick={() => onChoose(content)}>
          {label}
        </button>
      ))}
    </div>
  );
}
