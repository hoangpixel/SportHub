import axiosClient from '@/config/axiosClient';

export async function createPrivateBooking(request) {
  const { data } = await axiosClient.post('/bookings', request);
  if (
    !Number.isInteger(data?.id) ||
    data.id <= 0 ||
    !Number.isFinite(data.totalAmount) ||
    data.totalAmount < 0
  )
    throw new Error('Server khong tra ve ma don va tong tien hop le. Hay thu lai cung yeu cau.');
  return data;
}
