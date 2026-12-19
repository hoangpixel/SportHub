import { lazy, Suspense, useEffect, useLayoutEffect, useRef, useState } from 'react';
import { createPortal } from 'react-dom';
import { Trophy } from 'lucide-react';
import { Button } from '@/components/ui/button';
import './champion-celebration.css';

const ChampionStageEffects = lazy(() =>
  import("./ChampionStageEffects").catch(() => ({
    default: ({ fallback }) => fallback,
  }))
);

function StageFallback() {
  return ["left", "right"].map((side) => (
    <div key={side} className={`champion-stage-side champion-stage-side--${side}`} aria-hidden="true">
      <div className="champion-jet champion-jet--flame">
        <span className="champion-jet-plume" />
      </div>
      <div className="champion-jet champion-jet--spark">
        <span className="champion-jet-core" />
      </div>
    </div>
  ));
}

function ChampionLogo({ logoUrl, alt = "" }) {
  const [failedUrl, setFailedUrl] = useState(null);
  return logoUrl && failedUrl !== logoUrl ? (
    <img src={logoUrl} alt={alt} className="size-full object-contain" onError={() => setFailedUrl(logoUrl)} />
  ) : (
    <Trophy aria-hidden="true" className="size-3/5 text-warning-text" />
  );
}

export function ChampionCelebration({
  viewerKey,
  tournamentId,
  finalId,
  teamId,
  name,
  logoUrl,
  themeColor = "gold",
}) {
  const storageKey = `sporthub:champion:${viewerKey}:${tournamentId}:${finalId}:${teamId}`;
  const [show, setShow] = useState(() => {
    try {
      return sessionStorage.getItem(storageKey) !== "seen";
    } catch {
      return true;
    }
  });
  const [play, setPlay] = useState(0);
  const canvas = useRef(null);
  const epoch = useRef(0);

  useLayoutEffect(() => {
    if (show) epoch.current = performance.now();
  }, [show, play]);

  useEffect(() => {
    if (!show) return;
    try {
      sessionStorage.setItem(storageKey, "seen");
    } catch {
      /* Storage may be disabled. */
    }
    const dismiss = window.setTimeout(() => setShow(false), 3600);
    const closeOnEscape = (event) => {
      if (event.key === "Escape") setShow(false);
    };
    window.addEventListener("keydown", closeOnEscape);
    const bursts = [];
    let cancelled = false;
    let fireworks;
    if (!window.matchMedia?.("(prefers-reduced-motion: reduce)")?.matches) {
      import("canvas-confetti")
        .then(({ default: confetti }) => {
          if (cancelled || !canvas.current) return;
          fireworks = confetti.create(canvas.current, { resize: true, disableForReducedMotion: true });
          for (const delay of [500, 930, 1360]) {
            bursts.push(
              window.setTimeout(
                () => {
                  fireworks({
                    particleCount: 38,
                    spread: 72,
                    startVelocity: 44,
                    ticks: 80,
                    angle: 58,
                    origin: { x: 0.18, y: 0.72 },
                  });
                  fireworks({
                    particleCount: 38,
                    spread: 72,
                    startVelocity: 44,
                    ticks: 80,
                    angle: 122,
                    origin: { x: 0.82, y: 0.72 },
                  });
                },
                Math.max(0, delay - (performance.now() - epoch.current))
              )
            );
          }
        })
        .catch(() => {
          /* The champion stays visible if the effect cannot load. */
        });
    }
    return () => {
      cancelled = true;
      window.clearTimeout(dismiss);
      window.removeEventListener("keydown", closeOnEscape);
      bursts.forEach((id) => window.clearTimeout(id));
      fireworks?.reset();
    };
  }, [show, play, storageKey]);

  const reducedMotion = window.matchMedia?.("(prefers-reduced-motion: reduce)")?.matches;
  return (
    <>
      <Button
        type="button"
        size="sm"
        variant="outline"
        className="rounded-full"
        aria-label="Xem lại màn ăn mừng"
        onClick={() => {
          setPlay((value) => value + 1);
          setShow(true);
        }}
      >
        <Trophy aria-hidden="true" className="text-warning-text" /> Ăn mừng
      </Button>
      {show &&
        createPortal(
          <div key={play} className="pointer-events-none fixed inset-0 z-[100] grid place-items-center p-4">
            <canvas ref={canvas} aria-hidden="true" className="absolute inset-0 size-full" />
            <div
              className="champion-stage relative grid w-full max-w-4xl justify-items-center gap-3 text-center"
              data-theme={themeColor}
            >
              {!reducedMotion && (
                <Suspense fallback={null}>
                  <ChampionStageEffects epoch={epoch} themeColor={themeColor} fallback={<StageFallback />} />
                </Suspense>
              )}
              <div className="champion-stage-flash" aria-hidden="true" />
              <div className="champion-stage-logo relative z-10 grid size-24 place-items-center drop-shadow-lg sm:size-44">
                <ChampionLogo logoUrl={logoUrl} />
              </div>
              <div className="champion-flare-name">
                <p className="champion-fire-name px-4 py-1.5 text-xl font-extrabold [overflow-wrap:anywhere] sm:text-2xl">
                  <span>{name}</span>
                </p>
              </div>
            </div>
          </div>,
          document.body
        )}
    </>
  );
}
