import axiosClient from '@/config/axiosClient';
import { hasRole } from '@/services/authz';

const ownerScoped = () => hasRole(['OWNER']) && !hasRole(['ADMIN']);

export const getLatestPublicReviews = async (take = 3) => {
  const { data } = await axiosClient.get('/reviews/public', { params: { take } });
  if (!Array.isArray(data)) throw new Error('Dữ liệu đánh giá không hợp lệ.');
  return data.slice(0, Math.min(take, 10));
};

export const getCourtReviews = (courtId, skip = 0, take = 10) =>
  axiosClient
    .get('/courts/' + courtId + '/reviews', { params: { skip, take } })
    .then((response) => response.data);
export const getManagedVenueReviews = (venueId, skip, take, signal) =>
  axiosClient
    .get(`/management/venues/${venueId}/reviews`, { params: { skip, take }, signal })
    .then((response) => response.data);
export const getManagedReviews = (skip = 0, take = 20, { venueId, courtId, rating, search, isHidden } = {}) =>
  axiosClient
    .get(ownerScoped() ? '/owner/reviews' : '/admin/reviews', {
      params: {
        skip,
        take,
        ...(venueId != null ? { venueId } : {}),
        ...(courtId != null ? { courtId } : {}),
        ...(rating != null ? { rating } : {}),
        ...(search?.trim() ? { search: search.trim() } : {}),
        ...(isHidden != null ? { isHidden } : {}),
      },
    })
    .then((response) => response.data);
export const getManagedReviewFilters = () =>
  axiosClient
    .get(ownerScoped() ? '/owner/reviews/filters' : '/admin/reviews/filters')
    .then((response) => response.data);
export const setReviewVisibility = (id, isHidden, reason) =>
  axiosClient
    .patch((ownerScoped() ? '/owner/reviews/' : '/admin/reviews/') + id + '/visibility', { isHidden, reason })
    .then((response) => response.data);

export const getMyBookings = (skip = 0, take = 50) =>
  axiosClient.get('/bookings/mine', { params: { skip, take } }).then((response) => response.data);
export const getMyBooking = (bookingId) =>
  axiosClient.get('/bookings/' + bookingId).then((response) => response.data);
export const getMyReviews = (skip = 0, take = 50) =>
  axiosClient.get('/reviews/mine', { params: { skip, take } }).then((response) => response.data);
export const createBookingReview = (bookingId, rating, comment) =>
  axiosClient
    .post('/bookings/' + bookingId + '/review', { rating, comment })
    .then((response) => response.data);
export const updateBookingReview = (bookingId, rating, comment) =>
  axiosClient
    .put('/bookings/' + bookingId + '/review', { rating, comment })
    .then((response) => response.data);
export const reviewError = (failure) =>
  failure.response?.data?.message ||
  Object.values(failure.response?.data?.errors || {})
    .flat()
    .join(' ') ||
  failure.message ||
  'Không tải được dữ liệu. Vui lòng thử lại.';
