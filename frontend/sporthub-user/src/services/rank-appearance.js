// Presentation tokens only. Tier and Elo always come from the API, never from a local threshold.
function appearance(label, icon, accent, light, dark) {
  const theme = ([foreground, background, border]) => Object.freeze({ foreground, background, border });
  return Object.freeze({
    label,
    icon,
    accent,
    light: theme(light),
    dark: theme(dark),
    style: Object.freeze({
      '--rank-light-ink': light[0],
      '--rank-light-bg': light[1],
      '--rank-light-border': light[2],
      '--rank-dark-ink': dark[0],
      '--rank-dark-bg': dark[1],
      '--rank-dark-border': dark[2],
      '--rank-accent': accent,
    }),
  });
}
export const rankAppearance = Object.freeze({
  IRON: appearance(
    'Sắt',
    'Shield',
    '#737B84',
    ['#49525C', '#F0F2F4', '#A7AFB7'],
    ['#B7C1CD', '#242B34', '#53606D']
  ),
  BRONZE: appearance(
    'Đồng',
    'Swords',
    '#AD754C',
    ['#77451F', '#FBF0E8', '#C89874'],
    ['#E5AD7E', '#33271F', '#8E6245']
  ),
  SILVER: appearance(
    'Bạc',
    'ShieldCheck',
    '#94A7BA',
    ['#455E75', '#EFF4F9', '#A1B4C7'],
    ['#C5D7E7', '#24303E', '#617991']
  ),
  GOLD: appearance(
    'Vàng',
    'Medal',
    '#D4A32E',
    ['#795A08', '#FFF7DA', '#D4A32E'],
    ['#F4CD68', '#332D1D', '#907633']
  ),
  PLATINUM: appearance(
    'Bạch kim',
    'Gem',
    '#3EA9A5',
    ['#12615E', '#E5F6F3', '#68B8B0'],
    ['#7CDBD0', '#193432', '#3D827C']
  ),
  EMERALD: appearance(
    'Lục bảo',
    'Sparkles',
    '#159B6A',
    ['#07633F', '#E7F6ED', '#52AE80'],
    ['#66D5A0', '#173427', '#2D8057']
  ),
  DIAMOND: appearance(
    'Kim cương',
    'Diamond',
    '#58B7E6',
    ['#155E85', '#E8F5FD', '#73B7D8'],
    ['#91D7F8', '#1B3143', '#4B87A8']
  ),
  MASTER: appearance(
    'Cao thủ',
    'Flame',
    '#9664DB',
    ['#63349B', '#F3EDFC', '#B297D5'],
    ['#CCA6FF', '#2D2240', '#7953AA']
  ),
  GRANDMASTER: appearance(
    'Đại cao thủ',
    'Crown',
    '#BD354E',
    ['#942339', '#FDEDF0', '#D88B9B'],
    ['#FF9BAC', '#3D222D', '#A54B60']
  ),
  CHALLENGER: appearance(
    'Thách đấu',
    'Trophy',
    '#BEEFFF',
    ['#16566C', '#EBF9FF', '#8BCADB'],
    ['#D4F5FF', '#1E3646', '#7EB7D2']
  ),
});
const unknown = appearance(
  'Chưa xác định',
  'CircleHelp',
  '#737B84',
  ['#475569', '#F1F5F9', '#A7AFB7'],
  ['#CBD5E1', '#263244', '#64748B']
);
export const getRankAppearance = (tier) =>
  Object.hasOwn(rankAppearance, tier) ? rankAppearance[tier] : unknown;
export const rankTierLabel = (tier) => getRankAppearance(tier).label;
