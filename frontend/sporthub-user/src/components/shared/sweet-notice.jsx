import { Children, isValidElement, useEffect, useRef } from 'react';
import Swal from 'sweetalert2';

let queue = Promise.resolve();
const pending = new Set();

function messageOf(node) {
  if (!node) return '';
  const copy = node.cloneNode(true);
  copy.querySelectorAll('button, a').forEach((action) => action.remove());
  return copy.textContent.trim();
}

function actionsIn(children) {
  return Children.toArray(children).flatMap((child) => {
    if (!isValidElement(child)) return [];
    if (child.props.onClick || child.props.to || child.type === 'button' || child.type === 'a')
      return [child];
    return actionsIn(child.props.children);
  });
}

// State remains in the calling form. Repeated renders and shared form/page errors
// must not open the same notification twice.
export default function SweetNotice({ children, icon = 'error', ...props }) {
  const marker = useRef(null);
  const previous = useRef('');
  useEffect(() => {
    const text = messageOf(marker.current);
    if (!text || previous.current === text) return;
    previous.current = text;
    const key = `${icon}:${text}`;
    if (pending.has(key)) return;
    pending.add(key);
    queue = queue
      .catch(() => {})
      .then(async () => {
        if (!marker.current?.isConnected || messageOf(marker.current) !== text) return;
        await Swal.fire({
          target: document.body,
          icon,
          text,
          title: icon === 'error' ? 'Không thể hoàn tất' : icon === 'success' ? 'Thành công' : 'Thông báo',
          confirmButtonText: 'Đã hiểu',
          heightAuto: false,
        });
      })
      .catch(() => {})
      .finally(() => pending.delete(key));
    // Do not cancel on an ordinary re-render: only the notification text matters.
    return undefined;
  });
  return (
    <>
      <span {...props} ref={marker} hidden aria-hidden="true">
        {children}
      </span>
      {actionsIn(children)}
    </>
  );
}
