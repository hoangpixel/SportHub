import axiosClient from '@/config/axiosClient';

export const quotePaidCancellation = bookingId => axiosClient.get('/bookings/' + bookingId + '/cancellation').then(response => response.data);
export const confirmPaidCancellation = (bookingId, requestId, quote) => axiosClient.post('/bookings/' + bookingId + '/cancellation', {
  requestId, expectedRefundAmount: quote.refundAmount, policyVersion: quote.policyVersion,
}).then(response => response.data);
