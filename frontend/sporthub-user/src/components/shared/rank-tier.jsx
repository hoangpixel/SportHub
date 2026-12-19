import {
  CircleHelp,
  Crown,
  Diamond,
  Flame,
  Gem,
  Medal,
  Shield,
  ShieldCheck,
  Sparkles,
  Swords,
  Trophy,
} from 'lucide-react';
import { Badge } from '@/components/ui/badge';
import { cn } from '@/services/utils';
import { getRankAppearance, rankAppearance } from '@/services/rank-appearance';
import './rank-tier.css';

const icons = {
  CircleHelp,
  Crown,
  Diamond,
  Flame,
  Gem,
  Medal,
  Shield,
  ShieldCheck,
  Sparkles,
  Swords,
  Trophy,
};
const eliteTiers = new Set(['MASTER', 'GRANDMASTER', 'CHALLENGER']);

export function RankTierBadge({ tier, className }) {
  const appearance = getRankAppearance(tier),
    Icon = icons[appearance.icon];
  return (
    <Badge
      variant="outline"
      data-rank-tier={Object.hasOwn(rankAppearance, tier) ? tier : 'UNKNOWN'}
      style={appearance.style}
      title={`Bậc ${appearance.label}`}
      className={cn(
        'rank-visual rank-tier h-auto min-h-[22px] gap-1.5 rounded-md px-2 py-0.5 font-semibold leading-4',
        eliteTiers.has(tier) && 'rank-tier-elite',
        className
      )}
    >
      <Icon size={14} aria-hidden="true" focusable="false" />
      <span>{appearance.label}</span>
    </Badge>
  );
}

export function EloValue({ value, tier, className }) {
  const appearance = getRankAppearance(tier);
  return (
    <span
      className={cn('rank-visual elo-value whitespace-nowrap tabular-nums font-bold', className)}
      style={appearance.style}
    >
      <span className="sr-only">Điểm Elo: </span>
      {typeof value === 'number' && Number.isFinite(value) ? value : 'Chưa xác định'}
    </span>
  );
}
