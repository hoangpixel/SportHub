import axiosClient from '@/config/axiosClient';

export const listAdminVouchers = (skip = 0, take = 20, search = '', filters = {}) =>
  axiosClient
    .get('/admin/vouchers', {
      params: {
        skip,
        take,
        search: search.trim() || undefined,
        status: filters.status === 'all' ? undefined : filters.status,
        discountType: filters.discountType === 'all' ? undefined : filters.discountType,
      },
    })
    .then((response) => response.data);
export const saveAdminVoucher = (id, data) =>
  (id ? axiosClient.put('/admin/vouchers/' + id, data) : axiosClient.post('/admin/vouchers', data)).then(
    (response) => response.data
  );
export const setVoucherActive = (id, isActive) =>
  axiosClient.patch('/admin/vouchers/' + id + '/active', { isActive }).then((response) => response.data);
export const listVoucherUsages = (id, skip = 0, take = 20) =>
  axiosClient
    .get('/admin/vouchers/' + id + '/usages', { params: { skip, take } })
    .then((response) => response.data);
