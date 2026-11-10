import { useEffect, useRef, useState } from 'react';
import { ArrowUp } from 'lucide-react';
import { cn } from '@/services/utils';

// Theo dõi hướng cuộn trang toàn cục: 'down' (lướt xuống) hoặc 'up' (lướt lên)
if (typeof window !== 'undefined') {
  if (!window.__scrollDirection) {
    window.__scrollDirection = 'down';
    let lastScrollY = window.scrollY;

    window.addEventListener(
      'scroll',
      () => {
        const currentScrollY = window.scrollY;
        if (currentScrollY > lastScrollY) {
          window.__scrollDirection = 'down';
        } else if (currentScrollY < lastScrollY) {
          window.__scrollDirection = 'up';
        }
        lastScrollY = currentScrollY;
      },
      { passive: true }
    );
  }
}

export function ScrollReveal({
  children,
  className = '',
  animation = 'fade-up', // 'fade-up' | 'fade-up-lg' | 'fade-down' | 'fade-left' | 'fade-right' | 'zoom-in' | 'zoom-out' | 'flip-up' | 'blur-in' | 'pop' | 'fade'
  duration = 650,
  delay = 0,
  threshold = 0.1,
  rootMargin = '0px 0px -40px 0px',
  as: Component = 'div',
  ...props
}) {
  const [isVisible, setIsVisible] = useState(false);
  const [isInstant, setIsInstant] = useState(false);
  const ref = useRef(null);

  useEffect(() => {
    const node = ref.current;
    if (!node) return;

    if (!('IntersectionObserver' in window)) {
      setIsVisible(true);
      setIsInstant(true);
      return;
    }

    const observer = new IntersectionObserver(
      ([entry]) => {
        if (entry.isIntersecting) {
          const isScrollingUp = window.__scrollDirection === 'up';

          if (isScrollingUp) {
            // Khi lướt lên: hiển thị mặc định ngay lập tức, không chạy hiệu ứng
            setIsInstant(true);
            setIsVisible(true);
          } else {
            // Khi lướt xuống: kích hoạt hiệu ứng hiển thị từ từ lên
            setIsInstant(false);
            setIsVisible(true);
          }
        } else {
          // Khi phần tử ra khỏi màn hình
          const isBelowScreen = entry.boundingClientRect.top > 0;
          if (isBelowScreen) {
            // Phần tử nằm phía dưới màn hình (đã cuộn lên qua nó):
            // Reset trạng thái ngầm để lần lướt xuống tiếp theo lại hiển thị từ từ
            setIsVisible(false);
            setIsInstant(true);
          }
          // Nếu phần tử trôi lên phía trên màn hình (đã cuộn xuống qua nó):
          // Giữ nguyên trạng thái hiển thị mặc định, khi người dùng lướt ngược lên sẽ thấy ngay không bị giật
        }
      },
      {
        threshold,
        rootMargin,
      }
    );

    observer.observe(node);
    return () => observer.disconnect();
  }, [threshold, rootMargin]);

  const getTransitionStyle = () => {
    switch (animation) {
      case 'fade-up':
        return isVisible
          ? 'opacity-100 translate-y-0 filter-none'
          : 'opacity-0 translate-y-9 blur-[3px] pointer-events-none';
      case 'fade-up-lg':
        return isVisible
          ? 'opacity-100 translate-y-0 filter-none'
          : 'opacity-0 translate-y-16 blur-[4px] pointer-events-none';
      case 'fade-down':
        return isVisible
          ? 'opacity-100 translate-y-0 filter-none'
          : 'opacity-0 -translate-y-9 blur-[3px] pointer-events-none';
      case 'fade-left':
        return isVisible
          ? 'opacity-100 translate-x-0 filter-none'
          : 'opacity-0 translate-x-12 blur-[3px] pointer-events-none';
      case 'fade-right':
        return isVisible
          ? 'opacity-100 translate-x-0 filter-none'
          : 'opacity-0 -translate-x-12 blur-[3px] pointer-events-none';
      case 'zoom-in':
        return isVisible
          ? 'opacity-100 scale-100 filter-none'
          : 'opacity-0 scale-92 blur-[3px] pointer-events-none';
      case 'zoom-out':
        return isVisible
          ? 'opacity-100 scale-100 filter-none'
          : 'opacity-0 scale-106 blur-[3px] pointer-events-none';
      case 'flip-up':
        return isVisible
          ? 'opacity-100 [transform:perspective(1000px)_rotateX(0deg)_translateY(0)] filter-none'
          : 'opacity-0 [transform:perspective(1000px)_rotateX(14deg)_translateY(28px)] blur-[3px] pointer-events-none';
      case 'blur-in':
        return isVisible
          ? 'opacity-100 filter-none'
          : 'opacity-0 blur-md pointer-events-none';
      case 'pop':
        return isVisible
          ? 'opacity-100 scale-100 filter-none'
          : 'opacity-0 scale-75 blur-[2px] pointer-events-none';
      case 'fade':
      default:
        return isVisible
          ? 'opacity-100 filter-none'
          : 'opacity-0 blur-[3px] pointer-events-none';
    }
  };

  return (
    <Component
      ref={ref}
      style={
        isInstant
          ? { transition: 'none' }
          : {
              transitionDuration: `${duration}ms`,
              transitionDelay: `${delay}ms`,
            }
      }
      className={cn(
        isInstant
          ? 'will-change-auto'
          : 'transition-all ease-[cubic-bezier(0.16,1,0.3,1)] will-change-[transform,opacity,filter]',
        getTransitionStyle(),
        className
      )}
      {...props}
    >
      {children}
    </Component>
  );
}

// Animated Counter: Đếm số tăng dần khi lướt xuống, hiển thị mặc định ngay khi lướt lên
export function AnimatedCounter({
  to,
  suffix = '',
  prefix = '',
  duration = 1800,
  delay = 100,
  decimals = 0,
  className = '',
}) {
  const [value, setValue] = useState(0);
  const [hasTriggered, setHasTriggered] = useState(false);
  const [isInstant, setIsInstant] = useState(false);
  const containerRef = useRef(null);

  useEffect(() => {
    const node = containerRef.current;
    if (!node) return;

    if (!('IntersectionObserver' in window)) {
      setValue(to);
      setHasTriggered(true);
      setIsInstant(true);
      return;
    }

    const observer = new IntersectionObserver(
      ([entry]) => {
        if (entry.isIntersecting) {
          const isScrollingUp = window.__scrollDirection === 'up';
          if (isScrollingUp) {
            // Lướt lên: hiển thị số mặc định ngay
            setValue(to);
            setHasTriggered(true);
            setIsInstant(true);
          } else if (!hasTriggered) {
            // Lướt xuống: kích hoạt đếm số mượt mà
            setIsInstant(false);
            setHasTriggered(true);
          }
        } else {
          const isBelow = entry.boundingClientRect.top > 0;
          if (isBelow) {
            // Nằm dưới màn hình: reset để lần lướt xuống tiếp theo chạy lại
            setHasTriggered(false);
            setValue(0);
          }
        }
      },
      { threshold: 0.15 }
    );

    observer.observe(node);
    return () => observer.disconnect();
  }, [hasTriggered, to]);

  useEffect(() => {
    if (!hasTriggered || isInstant) return;

    if (window.matchMedia('(prefers-reduced-motion: reduce)').matches) {
      setValue(to);
      return;
    }

    let raf = 0;
    const startTime = performance.now() + delay;

    const tick = (now) => {
      const progress = Math.min(1, Math.max(0, (now - startTime) / duration));
      const eased = 1 - Math.pow(1 - progress, 3);
      setValue(to * eased);

      if (progress < 1) {
        raf = requestAnimationFrame(tick);
      }
    };

    raf = requestAnimationFrame(tick);
    return () => cancelAnimationFrame(raf);
  }, [hasTriggered, isInstant, to, duration, delay]);

  const display = decimals > 0 
    ? value.toFixed(decimals).replace('.', ',') 
    : Math.round(value).toLocaleString('vi-VN');

  return (
    <span ref={containerRef} className={className}>
      {prefix}
      {display}
      {suffix}
    </span>
  );
}

// Hiệu ứng gõ chữ Typewriter: Hỗ trợ gõ khi cuộn xuống và gõ ngay lập tức khi mở (autoStart/triggerOnOpen)
export function TypewriterText({
  text = '',
  speed = 36, // Tốc độ gõ chữ (ms/ký tự)
  delay = 120, // Độ trễ ban đầu
  className = '',
  cursor = true,
  cursorClassName = '',
  hideCursorOnComplete = true,
  threshold = 0.15,
  autoStart = false, // Khi mở ra (modal/accordion/faq): tự động gõ chữ ngay khi hiển thị
  allowSkipOnClick = true, // Nhấp vào chữ để hoàn tất gõ ngay lập tức
  as: Component = 'span',
}) {
  const [displayedText, setDisplayedText] = useState('');
  const [isTyping, setIsTyping] = useState(false);
  const [isComplete, setIsComplete] = useState(false);
  const [showCursor, setShowCursor] = useState(cursor);
  const [inViewDown, setInViewDown] = useState(false);
  const ref = useRef(null);

  useEffect(() => {
    // Nếu autoStart bật (ví dụ nội dung câu trả lời FAQ vừa được bấm mở):
    if (autoStart) {
      const node = ref.current;
      if (!node) {
        setInViewDown(true);
        return;
      }

      const rect = node.getBoundingClientRect();
      const inViewport = rect.top < window.innerHeight && rect.bottom > 0;
      if (inViewport) {
        // Đang hiển thị trước mắt người dùng -> Kích hoạt gõ chữ ngay
        setInViewDown(true);
      } else {
        // Nếu nằm ngoài màn hình (ví dụ mở sẵn lúc load trang) -> Đợi cuộn tới nơi
        const observer = new IntersectionObserver(
          ([entry]) => {
            if (entry.isIntersecting) {
              setInViewDown(true);
              observer.disconnect();
            }
          },
          { threshold: 0.1 }
        );
        observer.observe(node);
        return () => observer.disconnect();
      }
      return;
    }

    const node = ref.current;
    if (!node) return;

    if (!('IntersectionObserver' in window)) {
      setDisplayedText(text);
      setIsComplete(true);
      setShowCursor(false);
      return;
    }

    const observer = new IntersectionObserver(
      ([entry]) => {
        if (entry.isIntersecting) {
          const isScrollingUp = window.__scrollDirection === 'up';

          if (isScrollingUp) {
            // Khi lướt lên: hiển thị toàn bộ chữ mặc định ngay lập tức, không chạy hiệu ứng gõ
            setDisplayedText(text);
            setIsComplete(true);
            setShowCursor(false);
            setIsTyping(false);
            setInViewDown(false);
          } else {
            // Khi lướt xuống: kích hoạt gõ chữ từng từ một
            if (!isComplete) {
              setInViewDown(true);
            }
          }
        } else {
          const isBelow = entry.boundingClientRect.top > 0;
          if (isBelow) {
            // Ra khỏi tầm nhìn phía dưới: reset ngầm để khi lướt xuống lại sẽ gõ lại
            setDisplayedText('');
            setIsComplete(false);
            setIsTyping(false);
            setInViewDown(false);
            setShowCursor(cursor);
          }
        }
      },
      { threshold, rootMargin: '0px 0px -30px 0px' }
    );

    observer.observe(node);
    return () => observer.disconnect();
  }, [text, cursor, threshold, isComplete, autoStart]);

  useEffect(() => {
    if (!inViewDown) return;

    if (typeof window !== 'undefined' && window.matchMedia('(prefers-reduced-motion: reduce)').matches) {
      setDisplayedText(text);
      setIsComplete(true);
      setShowCursor(false);
      return;
    }

    let intervalId;
    let cursorTimer;
    let index = 0;

    const startTimeout = setTimeout(() => {
      setIsTyping(true);
      setShowCursor(true);
      intervalId = setInterval(() => {
        index++;
        setDisplayedText(text.slice(0, index));
        if (index >= text.length) {
          clearInterval(intervalId);
          setIsTyping(false);
          setIsComplete(true);

          if (hideCursorOnComplete) {
            cursorTimer = setTimeout(() => {
              setShowCursor(false);
            }, 750);
          }
        }
      }, speed);
    }, delay);

    return () => {
      clearTimeout(startTimeout);
      clearInterval(intervalId);
      clearTimeout(cursorTimer);
    };
  }, [inViewDown, text, speed, delay, hideCursorOnComplete]);

  const handleSkip = () => {
    if (allowSkipOnClick && !isComplete) {
      setDisplayedText(text);
      setIsTyping(false);
      setIsComplete(true);
      setShowCursor(false);
    }
  };

  return (
    <Component
      ref={ref}
      onClick={handleSkip}
      className={cn('inline', allowSkipOnClick && !isComplete && 'cursor-pointer', className)}
    >
      <span>{displayedText || (isTyping ? '\u00A0' : '')}</span>
      {cursor && showCursor && (
        <span
          className={cn(
            'inline-block ml-0.5 w-[2px] h-[0.9em] align-middle animate-pulse shadow-xs',
            cursorClassName || 'bg-primary'
          )}
          aria-hidden="true"
        />
      )}
    </Component>
  );
}

// Thanh tiến trình cuộn trang siêu mượt ở đỉnh màn hình
export function ScrollProgressBar({ className = '' }) {
  const [scrollProgress, setScrollProgress] = useState(0);

  useEffect(() => {
    const handleScroll = () => {
      const totalScroll = document.documentElement.scrollHeight - window.innerHeight;
      if (totalScroll > 0) {
        const currentProgress = (window.scrollY / totalScroll) * 100;
        setScrollProgress(Math.min(100, Math.max(0, currentProgress)));
      }
    };

    window.addEventListener('scroll', handleScroll, { passive: true });
    return () => window.removeEventListener('scroll', handleScroll);
  }, []);

  return (
    <div
      className={cn(
        'fixed top-0 left-0 right-0 h-[3px] z-[99] bg-transparent pointer-events-none',
        className
      )}
    >
      <div
        className="h-full bg-gradient-to-r from-emerald-500 via-primary to-sky-500 transition-all duration-150 ease-out shadow-[0_0_8px_rgba(16,185,129,0.5)]"
        style={{ width: `${scrollProgress}%` }}
      />
    </div>
  );
}

// Nút lướt nhanh về đầu trang xuất hiện mượt mà khi cuộn xuống
export function ScrollToTopButton({ threshold = 350, className = '' }) {
  const [visible, setVisible] = useState(false);

  useEffect(() => {
    const handleScroll = () => {
      setVisible(window.scrollY > threshold);
    };

    window.addEventListener('scroll', handleScroll, { passive: true });
    return () => window.removeEventListener('scroll', handleScroll);
  }, [threshold]);

  const scrollToTop = () => {
    window.scrollTo({
      top: 0,
      behavior: 'smooth',
    });
  };

  return (
    <button
      type="button"
      onClick={scrollToTop}
      aria-label="Cuộn về đầu trang"
      className={cn(
        'fixed bottom-6 left-6 z-40 flex size-11 items-center justify-center rounded-full bg-card/90 backdrop-blur-md border border-border text-foreground shadow-lg hover:bg-muted hover:scale-110 active:scale-95 transition-all duration-300 cursor-pointer group',
        visible ? 'opacity-100 translate-y-0 pointer-events-auto' : 'opacity-0 translate-y-4 pointer-events-none',
        className
      )}
    >
      <ArrowUp className="size-5 transition-transform group-hover:-translate-y-0.5" />
    </button>
  );
}
