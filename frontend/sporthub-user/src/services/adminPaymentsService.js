import axiosClient from '@/config/axiosClient';

export async function listAdminPayments(page, size) {
  const { data } = await axiosClient.get('/admin/payments', {
    params: { page, size },
    skipUnauthorizedRedirect: true,
  });
  if (!Array.isArray(data?.items) || !Array.isArray(data?.methods) || !Number.isInteger(data.totalItems))
    throw new Error('Dữ liệu thanh toán không hợp lệ.');
  return data;
}
