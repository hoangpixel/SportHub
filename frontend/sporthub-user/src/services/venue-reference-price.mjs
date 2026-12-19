export function venueReferencePrices(ranges) {
  if (!Array.isArray(ranges) || !ranges.length) return ['Xem bảng giá theo khung giờ'];
  const valid = ranges.filter(
    (range) =>
      Number.isFinite(range.unitMinutes) &&
      range.unitMinutes > 0 &&
      Number.isFinite(range.minPrice) &&
      Number.isFinite(range.maxPrice) &&
      range.minPrice >= 0 &&
      range.maxPrice >= range.minPrice
  );
  if (valid.length !== ranges.length) return ['Xem bảng giá theo khung giờ'];
  const number = (value) => value.toLocaleString('vi-VN');
  return valid.map(
    (range) =>
      `Khoảng ${number(range.minPrice)}${range.maxPrice !== range.minPrice ? '–' + number(range.maxPrice) : ''}đ / ${number(range.unitMinutes)} phút`
  );
}
