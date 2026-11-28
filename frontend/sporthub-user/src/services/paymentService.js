import axiosClient from '@/config/axiosClient';

function receipt(data) {
  if (!Number.isInteger(data?.bookingId) || ![data.subtotal, data.discount, data.totalAmount].every(value => Number.isFinite(value) && value >= 0)
      || Math.abs(data.subtotal - data.discount - data.totalAmount) > 0.005)
    throw new Error('Server khong tra ve thong tin thanh toan hop le.');
  return data;
}

export async function loadBookingPayment(bookingId) {
  return receipt((await axiosClient.get('/bookings/' + bookingId + '/payment')).data);
}

export async function startMockPayment(bookingId, requestId, priceRevision, expectedTotal) {
  return receipt((await axiosClient.post('/bookings/' + bookingId + '/payment/attempts', { requestId, priceRevision, expectedTotal })).data);
}

export async function completeMockPayment(bookingId, paymentId, result) {
  return receipt((await axiosClient.post('/bookings/' + bookingId + '/payment/attempts/' + paymentId + '/mock-result', { result })).data);
}


export async function startPayOSPayment(bookingId, priceRevision, expectedTotal) {
  return receipt((await axiosClient.post('/bookings/' + bookingId + '/payment/payos', { priceRevision, expectedTotal })).data);
}

export function newerPaymentReceipt(current, next) {
  if (!current || current.bookingId !== next.bookingId) return next;
  if ((current.priceRevision ?? 0) > (next.priceRevision ?? 0)) return current;
  if (current.payment?.status === 'SUCCESS' && next.payment?.status !== 'SUCCESS') return current;
  if (Date.parse(current.serverNowUtc) > Date.parse(next.serverNowUtc)) return current;
  return next;
}
