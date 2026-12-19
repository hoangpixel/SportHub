export const getDistrict = (venue) => (venue.district || '').split(',')[0].trim();
export const getWard = (venue) =>
  venue.ward ||
  venue.address
    ?.split(',')
    .map((part) => part.trim())
    .find((part) => /^(phường|xã|thị trấn)\s/i.test(part)) ||
  '';

export const normalizeLocation = (value) =>
  (value ?? '')
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .replace(/[đĐ]/g, 'd')
    .toLowerCase()
    .replace(/^(thanh pho|tp\.?|tinh|quan|huyen|thi xa|phuong|xa|thi tran)\s+/, '')
    .trim();

export const sameLocation = (first, second) => normalizeLocation(first) === normalizeLocation(second);
