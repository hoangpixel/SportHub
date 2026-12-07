import axiosClient from '@/config/axiosClient';

export async function getPrivateBookingQuote(request) {
  const { data } = await axiosClient.post('/bookings/quote', request);
  if (
    ![data?.subtotal, data?.discount, data?.totalAmount].every(
      (value) => Number.isFinite(value) && value >= 0
    ) ||
    Math.abs(data.subtotal - data.discount - data.totalAmount) > 0.005 ||
    !(data.voucherCode == null || typeof data.voucherCode === 'string')
  )
    throw new Error('Server khong tra ve bao gia hop le. Vui long thu lai.');
  return data;
}
