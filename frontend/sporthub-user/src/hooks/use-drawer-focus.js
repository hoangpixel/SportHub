import { useEffect, useRef } from 'react';

// Shared layout drawer behavior: focus stays in the modal, Escape closes, and focus returns to its opener.
export function useDrawerFocus(open, close) {
  const panelRef = useRef(null),
    openerRef = useRef(null);
  useEffect(() => {
    if (!open) return;
    const opener = document.activeElement;
    const panel = panelRef.current;
    const focusable = () =>
      [
        ...(panel?.querySelectorAll(
          'a[href],button:not([disabled]),input:not([disabled]),select:not([disabled]),textarea:not([disabled]),[tabindex="0"]'
        ) || []),
      ].filter((e) => e.getClientRects().length && !e.closest('[inert]'));
    (focusable()[0] || panel)?.focus();
    const oldOverflow = document.body.style.overflow;
    document.body.style.overflow = 'hidden';
    function keydown(event) {
      if (event.key === 'Escape') {
        event.preventDefault();
        close();
      }
      if (event.key !== 'Tab') return;
      const list = focusable(),
        first = list[0],
        last = list.at(-1);
      if (!first) {
        event.preventDefault();
        panel?.focus();
      } else if (
        event.shiftKey &&
        (document.activeElement === first || !panel.contains(document.activeElement))
      ) {
        event.preventDefault();
        last.focus();
      } else if (
        !event.shiftKey &&
        (document.activeElement === last || !panel.contains(document.activeElement))
      ) {
        event.preventDefault();
        first.focus();
      }
    }
    document.addEventListener('keydown', keydown);
    return () => {
      document.removeEventListener('keydown', keydown);
      document.body.style.overflow = oldOverflow;
      if (opener?.isConnected && opener.getClientRects().length) opener.focus();
      else if (openerRef.current?.getClientRects().length) openerRef.current.focus();
      else document.querySelector('header a[href]')?.focus();
    };
  }, [open]);
  return { panelRef, openerRef };
}
