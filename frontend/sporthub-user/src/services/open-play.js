export const openPlayLevelLabels = {
  ANY: 'Mọi trình độ',
  BEGINNER: 'Mới bắt đầu',
  INTERMEDIATE: 'Trung bình',
  ADVANCED: 'Khá',
};
export const openPlayLevels = [
  openPlayLevelLabels.BEGINNER,
  openPlayLevelLabels.INTERMEDIATE,
  openPlayLevelLabels.ADVANCED,
  openPlayLevelLabels.ANY,
];

export function openPlayDate(offset = 0) {
  const date = new Date(Date.now() + offset * 86400000);
  const parts = new Intl.DateTimeFormat('en-CA', {
    timeZone: 'Asia/Ho_Chi_Minh',
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
  }).formatToParts(date);
  return ['year', 'month', 'day'].map((type) => parts.find((part) => part.type === type).value).join('-');
}
