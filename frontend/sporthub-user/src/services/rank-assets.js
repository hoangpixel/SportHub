import iron from '@/assets/ranks/sat.png';
import bronze from '@/assets/ranks/dong.png';
import silver from '@/assets/ranks/bac.png';
import gold from '@/assets/ranks/vang.png';
import platinum from '@/assets/ranks/bachkim.png';
import emerald from '@/assets/ranks/lucbao.png';
import diamond from '@/assets/ranks/kimcuong.png';
import master from '@/assets/ranks/caothu.png';
import grandmaster from '@/assets/ranks/daicaothu.png';
import challenger from '@/assets/ranks/thachdau.png';
import { getRankAppearance } from './rank-appearance';

export const rankAssets = Object.freeze({
  IRON: iron,
  BRONZE: bronze,
  SILVER: silver,
  GOLD: gold,
  PLATINUM: platinum,
  EMERALD: emerald,
  DIAMOND: diamond,
  MASTER: master,
  GRANDMASTER: grandmaster,
  CHALLENGER: challenger,
});
export function getRankAsset(tier) {
  return {
    src: Object.hasOwn(rankAssets, tier) ? rankAssets[tier] : null,
    label: getRankAppearance(tier).label,
  };
}

// Original PNG dimensions and bounds of every nontransparent pixel. No bitmap is modified.
// Fit the artwork rather than its uneven transparent margins, keeping 2px clearance on all sides.
const artwork = Object.freeze({
  IRON: [280, 320, 34, 15, 213, 291],
  BRONZE: [468, 533, 50, 28, 368, 490],
  SILVER: [500, 500, 67, 31, 366, 454],
  GOLD: [280, 320, 17, 18, 246, 296],
  PLATINUM: [387, 645, 31, 133, 325, 382],
  EMERALD: [500, 500, 71, 44, 357, 422],
  DIAMOND: [467, 534, 18, 16, 431, 515],
  MASTER: [570, 438, 112, 23, 346, 395],
  GRANDMASTER: [412, 397, 49, 30, 303, 362],
  CHALLENGER: [688, 363, 193, 0, 302, 363],
});
export function rankImageStyle(tier, pixels) {
  if (!Object.hasOwn(artwork, tier)) return undefined;
  const [width, height, x, y, artWidth, artHeight] = artwork[tier];
  const scale = (pixels - 4) / Math.max(artWidth, artHeight);
  return {
    position: 'absolute',
    maxWidth: 'none',
    width: width * scale,
    height: height * scale,
    left: (pixels - artWidth * scale) / 2 - x * scale,
    top: (pixels - artHeight * scale) / 2 - y * scale,
  };
}
