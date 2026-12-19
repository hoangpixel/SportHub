import axiosClient from '@/config/axiosClient';

export const getCurrentPendingBooking = () =>
  axiosClient.get('/bookings/pending-personal').then((response) => response.data);

export const cancelPendingBooking = (bookingId) =>
  axiosClient.post('/bookings/' + bookingId + '/cancel').then((response) => response.data);
export const quotePendingVoucher = (bookingId, voucherCode) =>
  axiosClient
    .post('/bookings/' + bookingId + '/voucher/quote', { voucherCode: voucherCode?.trim() || null })
    .then((response) => response.data);
export const updatePendingVoucher = (bookingId, quote) =>
  axiosClient
    .put('/bookings/' + bookingId + '/voucher', {
      voucherCode: quote.voucherCode,
      priceRevision: quote.priceRevision,
      expectedTotal: quote.totalAmount,
    })
    .then((response) => response.data);
