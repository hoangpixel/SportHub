export function normalizePhone(value) {
  let phone = String(value ?? '')
    .trim()
    .replace(/[\s().-]/g, '');
  if (phone.startsWith('+84')) phone = '0' + phone.slice(3);
  return /^(?:0[35789][0-9]{8}|02[0-9]{9})$/.test(phone) ? phone : null;
}
export const phoneError = (value) =>
  !String(value ?? '').trim()
    ? 'Vui lòng nhập số điện thoại'
    : normalizePhone(value)
      ? ''
      : 'Số điện thoại không hợp lệ';
