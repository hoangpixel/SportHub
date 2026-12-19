import { useState } from 'react';
import ImagePreview, { PROFILE_PREVIEW_PIXELS } from './image-preview';
import { CircleHelp } from 'lucide-react';
import { getRankAsset, rankImageStyle } from '@/services/rank-assets';
import { getRankAppearance } from '@/services/rank-appearance';
import { EloValue } from './rank-tier';
import { cn } from '@/services/utils';
import './rank-emblem.css';

const sizes = { sm: 32, md: 40, lg: 56, hero: 88 };
function EmblemImage({ tier, pixels, decorative = false, className, responsive = false }) {
  const { src, label } = getRankAsset(tier);
  const [failed, setFailed] = useState(null);
  const imageStyle = rankImageStyle(tier, responsive ? 100 : pixels);
  const fittedStyle =
    responsive && imageStyle
      ? {
          ...imageStyle,
          ...Object.fromEntries(
            ['width', 'height', 'left', 'top'].map((key) => [key, `${imageStyle[key]}%`])
          ),
        }
      : imageStyle;
  const length = responsive ? 'var(--rank-preview-size)' : pixels;
  return (
    <span
      role={decorative ? undefined : 'img'}
      aria-label={decorative ? undefined : `Bậc ${label}`}
      aria-hidden={decorative ? true : undefined}
      title={`Bậc ${label}`}
      className={cn(
        'relative inline-flex shrink-0 items-center justify-center overflow-hidden align-middle',
        className
      )}
      style={{ width: length, height: length }}
    >
      {src && failed !== src ? (
        <img
          src={src}
          width={pixels}
          height={pixels}
          alt=""
          style={fittedStyle}
          className="object-contain"
          loading="lazy"
          decoding="async"
          onError={() => setFailed(src)}
        />
      ) : (
        <CircleHelp className="h-3/5 w-3/5 text-muted-foreground" aria-hidden="true" />
      )}
    </span>
  );
}
export function RankEmblem({ tier, size = 'md', decorative = false, enablePreview = true, className }) {
  const pixels = sizes[size] ?? sizes.md,
    { label } = getRankAsset(tier);
  if (!enablePreview)
    return <EmblemImage tier={tier} pixels={pixels} decorative={decorative} className={className} />;
  return (
    <ImagePreview
      title={`Bậc ${label}`}
      className={className}
      style={{ width: pixels, height: pixels }}
      preview={<EmblemImage tier={tier} pixels={PROFILE_PREVIEW_PIXELS} responsive decorative />}
    >
      <EmblemImage tier={tier} pixels={pixels} decorative />
    </ImagePreview>
  );
}

export function RankBadge({ tier, size = 'md', elo, className }) {
  const { src, label } = getRankAsset(tier);
  return (
    <span
      data-rank-tier={src ? tier : 'UNKNOWN'}
      title={`Bậc ${label}`}
      style={getRankAppearance(tier).style}
      className={cn(
        'rank-visual rank-tier inline-flex max-w-full items-center gap-2 rounded-lg border px-2 py-1 font-semibold leading-tight',
        className
      )}
    >
      <RankEmblem tier={tier} size={size} decorative />
      <span className="min-w-0 break-words">
        {label}
        {elo != null && (
          <span className="mt-1 block text-sm">
            <EloValue value={elo} tier={tier} /> Elo
          </span>
        )}
      </span>
    </span>
  );
}
