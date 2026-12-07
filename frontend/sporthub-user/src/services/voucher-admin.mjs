// API dates without an offset are Vietnam local time, including usage timestamps.
export function voucherDate(value) {
  return new Date(/[zZ]$|[+-]\d{2}:\d{2}$/.test(value) ? value : value + '+07:00');
}

export function formatVoucherDate(value) {
  return new Intl.DateTimeFormat('vi-VN', {
    timeZone: 'Asia/Ho_Chi_Minh',
    day: '2-digit',
    month: '2-digit',
    year: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
    hourCycle: 'h23',
  })
    .format(voucherDate(value))
    .replace(/^(\d{2}:\d{2}) (.+)$/, '$2, $1');
}

export function voucherStatus(voucher, now = Date.now()) {
  if (!voucher.isActive) return 'stopped';
  if (voucherDate(voucher.expiryDate).getTime() <= now) return 'expired';
  if (voucher.usageLimit === 0 || voucher.used >= voucher.usageLimit) return 'exhausted';
  if (voucher.startDate && voucherDate(voucher.startDate).getTime() > now) return 'scheduled';
  return 'active';
}

export function formatVoucherNumber(value, grouped = true) {
  if (value === '') return '';
  const [integer, decimal] = String(value).split('.');
  const whole = grouped ? integer.replace(/\B(?=(\d{3})+(?!\d))/g, '.') : integer;
  return decimal === undefined ? whole : whole + ',' + decimal;
}

// Dots are grouping separators in the displayed Vietnamese amount.
export function parseVoucherNumber(display, grouped = true) {
  if (!/^[\d.,\s]*$/.test(display)) return null;
  const text = display.replace(/\s/g, '');
  const canonical = grouped ? text.replace(/\./g, '').replace(',', '.') : text.replace(',', '.');
  if (!/^\d*(\.\d{0,2})?$/.test(canonical)) return null;
  if (canonical === '') return '';
  const normalized = canonical.replace(/^0+(?=\d)/, '');
  return normalized.startsWith('.') ? '0' + normalized : normalized;
}

export function validVoucherNumber(value, min, max, integer = false) {
  const pattern = integer ? /^\d+$/ : /^\d+(\.\d{0,2})?$/;
  return pattern.test(String(value)) && Number(value) >= min && Number(value) <= max;
}

export function voucherPageNumbers(current, total) {
  if (total <= 7) return Array.from({ length: total }, (_, index) => index + 1);
  if (current <= 4) return [1, 2, 3, 4, 5, '…', total];
  if (current >= total - 3) return [1, '…', total - 4, total - 3, total - 2, total - 1, total];
  return [1, '…', current - 1, current, current + 1, '…', total];
}
