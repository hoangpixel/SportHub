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

