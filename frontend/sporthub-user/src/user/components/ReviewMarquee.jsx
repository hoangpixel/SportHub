import { useLayoutEffect, useRef, useState } from 'react';

// Two equal groups keep the animation continuous when it returns to the first card.
export function ReviewMarquee({
  children,
  label = 'Đánh giá người chơi, tự cuộn ngang',
  fadeEdges = true,
  renderCopies,
}) {
  const viewport = useRef(null);
  const group = useRef(null);
  const [overflow, setOverflow] = useState(false);
  const [touching, setTouching] = useState(false);

  useLayoutEffect(() => {
    const measure = () => setOverflow(group.current.scrollWidth > viewport.current.clientWidth);
    const observer = new ResizeObserver(measure);
    observer.observe(viewport.current);
    observer.observe(group.current);
    measure();
    return () => observer.disconnect();
  }, [children]);

  return (
    <div
      ref={viewport}
      role="region"
      aria-label={label}
      tabIndex={overflow ? 0 : undefined}
      onTouchStart={() => setTouching(true)}
      onTouchEnd={() => setTouching(false)}
      onTouchCancel={() => setTouching(false)}
      className={`review-marquee relative w-full overflow-hidden motion-reduce:overflow-x-auto ${
        fadeEdges && overflow
          ? '[mask-image:linear-gradient(to_right,transparent,white_4%,white_96%,transparent)] motion-reduce:[mask-image:none]'
          : ''
      }`}
    >
      <div
        className={`flex w-max gap-5 py-3 sm:gap-6 ${overflow ? 'marquee-track' : ''}`}
        style={{ '--speed': '55s', animationPlayState: touching ? 'paused' : undefined }}
      >
        <div ref={group} className="flex gap-5 sm:gap-6">
          {children}
        </div>
        {overflow && (
          <div
            aria-hidden="true"
            inert={renderCopies ? undefined : true}
            className="flex gap-5 pr-5 sm:gap-6 sm:pr-6 motion-reduce:hidden"
          >
            {renderCopies ? renderCopies() : children}
          </div>
        )}
      </div>
    </div>
  );
}
