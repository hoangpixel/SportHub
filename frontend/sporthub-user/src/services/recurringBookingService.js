import axiosClient from '@/config/axiosClient';

export const recurringApi = {
  policy: (id) => axiosClient.get(`/courts/${id}/recurring-policy`).then((r) => r.data),
  savePolicy: (id, body) => axiosClient.put(`/owner/courts/${id}/recurring-policy`, body).then((r) => r.data),
  quote: (body, discountPercent) =>
    axiosClient.post('/booking-groups/quote', body, { params: { discountPercent } }).then((r) => r.data),
  submit: (body) => axiosClient.post('/recurring-booking-requests', body).then((r) => r.data),
  mine: (skip = 0, take = 20, status, search) =>
    axiosClient
      .get('/recurring-booking-requests', {
        params: {
          skip,
          take,
          ...(status ? { status } : {}),
          ...(search?.trim() ? { search: search.trim() } : {}),
        },
      })
      .then((r) => r.data),
  owner: (skip = 0, take = 20, status) =>
    axiosClient
      .get('/owner/recurring-booking-requests', { params: { skip, take, ...(status ? { status } : {}) } })
      .then((r) => r.data),
  admin: (skip = 0, take = 20, status) =>
    axiosClient
      .get('/admin/recurring-booking-requests', { params: { skip, take, ...(status ? { status } : {}) } })
      .then((r) => r.data),
  approve: (id, version) =>
    axiosClient.post(`/admin/recurring-booking-requests/${id}/approve`, { version }).then((r) => r.data),
  managerReject: (id, version, reason) =>
    axiosClient
      .post(`/admin/recurring-booking-requests/${id}/reject`, { version, reason })
      .then((r) => r.data),
  offerQuote: (id, body) =>
    axiosClient.post(`/admin/recurring-booking-requests/${id}/quote`, body).then((r) => r.data),
  managerOffer: (id, body) =>
    axiosClient.post(`/admin/recurring-booking-requests/${id}/offer`, body).then((r) => r.data),
  request: (id) => axiosClient.get(`/recurring-booking-requests/${id}`).then((r) => r.data),
  offer: (id, body) =>
    axiosClient.post(`/owner/recurring-booking-requests/${id}/offer`, body).then((r) => r.data),
  ownerReject: (id, version, reason) =>
    axiosClient
      .post(`/owner/recurring-booking-requests/${id}/reject`, { version, reason })
      .then((r) => r.data),
  accept: (id, version) =>
    axiosClient.post(`/recurring-booking-requests/${id}/accept`, { version }).then((r) => r.data),
  reject: (id, version, reason) =>
    axiosClient.post(`/recurring-booking-requests/${id}/reject`, { version, reason }).then((r) => r.data),
  group: (id) => axiosClient.get(`/booking-groups/${id}`).then((r) => r.data),
  cancelGroup: (id) => axiosClient.post(`/booking-groups/${id}/cancel`).then((r) => r.data),
  groupPayment: (id) => axiosClient.get(`/booking-groups/${id}/payment`).then((r) => r.data),
  payGroup: (id) => axiosClient.post(`/booking-groups/${id}/payment/payos`).then((r) => r.data),
};
