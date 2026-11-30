import { useLayoutEffect, useRef, useState } from 'react';

// Use OpenPlayMarquee's animation, timing and edge mask. Two equal groups make
// translateX(-50%) end exactly at the next group's first card, including its gap.
export function ReviewMarquee({ children }) {
  const viewport = useRef(null);
  const group = useRef(null);
  const [overflow, setOverflow] = useState(false);
  const [touching, setTouching] = useState(false);

  useLayoutEffect(() => {
    const measure = () => {
      const trailingGap = parseFloat(getComputedStyle(group.current).paddingRight) || 0;
      setOverflow(group.current.scrollWidth - trailingGap > viewport.current.clientWidth + 1);
    };
    const observer = new ResizeObserver(measure);
    observer.observe(viewport.current);
    observer.observe(group.current);
    measure();
    return () => observer.disconnect();
  }, [children]);

  return (
    <div ref={viewport} role="region" aria-label="Đánh giá người chơi, tự cuộn ngang"
      tabIndex={overflow ? 0 : undefined}
      onTouchStart={() => setTouching(true)} onTouchEnd={() => setTouching(false)} onTouchCancel={() => setTouching(false)}
      className="review-marquee relative w-full overflow-hidden [mask-image:linear-gradient(to_right,transparent,white_4%,white_96%,transparent)]">
      <div className={`flex w-max py-3 ${overflow ? 'marquee-track' : ''}`}
        style={{ '--speed': '55s', animationPlayState: touching ? 'paused' : undefined }}>
        <div ref={group} className={`flex gap-5 sm:gap-6 ${overflow ? 'pr-5 sm:pr-6' : ''}`}>{children}</div>
        {overflow && <div aria-hidden="true" inert className="flex gap-5 sm:gap-6 pr-5 sm:pr-6">{children}</div>}
      </div>
    </div>
  );
}
