import { validateAvailability } from './court-contract.mjs';
import axiosClient from '@/config/axiosClient';

export const formatVND = (n) =>
  new Intl.NumberFormat('vi-VN', { style: 'currency', currency: 'VND' }).format(n || 0);

export const formatVenueTime = (value) => {
  if (value == null || value === '') return '';
  const text = String(value);
  return text.length >= 5 ? text.slice(0, 5) : text;
};

export const formatCourtType = (value) => {
  const normalized = String(value || '')
    .trim()
    .toUpperCase();
  if (normalized === 'INDOOR') return 'Trong nhà';
  if (normalized === 'OUTDOOR') return 'Ngoài trời';
  return value?.trim() || 'Chưa cập nhật loại sân';
};

export const getCourtScheduleForDate = (schedules, date) => {
  if (!Array.isArray(schedules) || !date) return null;
  const dayOfWeek = new Date(`${date}T00:00:00Z`).getUTCDay();
  return schedules.find((schedule) => Number(schedule.dayOfWeek) === dayOfWeek) || null;
};

export const formatScheduleRange = (schedule) => {
  if (!schedule) return 'Chưa cấu hình giờ chơi';
  if (schedule.isClosed) return 'Đóng cửa';
  const open = formatVenueTime(schedule.openTime);
  const close = formatVenueTime(schedule.closeTime);
  return open && close ? `${open} – ${close}` : 'Chưa cấu hình giờ chơi';
};

export const formatCourtScheduleSummary = (schedules) => {
  if (!Array.isArray(schedules) || schedules.length === 0) return 'Chưa cấu hình giờ chơi';
  const dayNames = ['CN', 'Thứ 2', 'Thứ 3', 'Thứ 4', 'Thứ 5', 'Thứ 6', 'Thứ 7'];
  const ordered = [...schedules].sort((left, right) => Number(left.dayOfWeek) - Number(right.dayOfWeek));
  const firstRange = formatScheduleRange(ordered[0]);
  if (ordered.length === 7 && ordered.every((schedule) => formatScheduleRange(schedule) === firstRange)) {
    return `${firstRange} (hằng ngày)`;
  }
  return ordered
    .map((schedule) => `${dayNames[Number(schedule.dayOfWeek)] || 'Ngày'}: ${formatScheduleRange(schedule)}`)
    .join(' · ');
};
export const getVenues = async (params = {}, signal) => {
  const data = (await axiosClient.get('/venues', { params, signal })).data;
  if (!Array.isArray(data)) throw new Error('Dữ liệu cơ sở không hợp lệ.');
  return data;
};
export const getVenue = async (id) => (await axiosClient.get(`/venues/${id}`)).data;
export const getCourts = async (params = {}) => {
  const first = await getCourtsPage({ pageSize: 100, ...params });
  if (!first || !Array.isArray(first.items) || !Number.isInteger(first.totalPages)) {
    throw new Error('Dữ liệu phân trang sân không hợp lệ.');
  }
  if (params.pageNumber != null) return first.items;
  const items = [...first.items];
  for (let pageNumber = first.page + 1; pageNumber <= first.totalPages; pageNumber++) {
    const next = await getCourtsPage({ ...params, pageSize: first.size, pageNumber });
    if (!Array.isArray(next.items)) throw new Error('Dữ liệu phân trang sân không hợp lệ.');
    items.push(...next.items);
  }
  return items;
};
export const getCourtsPage = async (params = {}) => (await axiosClient.get('/courts', { params })).data;
export const getManagedVenue = async (id) => {
  const venues = await getOwnerVenues();
  const venue = venues.find((item) => item.id === Number(id));
  if (!venue) throw new Error('Không tìm thấy cơ sở thuộc quyền quản lý.');
  return venue;
};
export const getManagedCourt = async (id) => {
  const courts = await getOwnerCourts();
  const court = courts.find((item) => item.id === Number(id));
  if (!court) throw new Error('Không tìm thấy sân thuộc quyền quản lý.');
  return court;
};
export const deleteVenue = (id) => axiosClient.delete(`/owner/venues/${id}`);
export const deactivateCourt = (id) =>
  axiosClient.put(`/owner/courts/${id}/status`, null, { params: { isActive: false } });
export const deleteCourt = (id) => axiosClient.delete(`/owner/courts/${id}`);
export const getCourt = async (id) => (await axiosClient.get(`/courts/${id}`)).data;
export const getSports = async (activeOnly = false) =>
  (
    await axiosClient.get('/sports', {
      params: activeOnly ? { activeOnly: true } : undefined,
    })
  ).data;
export const getTimeSlots = async () => (await axiosClient.get('/timeslots')).data;
export const getCourtBaseSlots = async (id, date) =>
  validateAvailability((await axiosClient.get(`/courts/${id}/base-slots`, { params: { date } })).data);
export const getAvailability = async (id, date, signal) =>
  validateAvailability(
    (await axiosClient.get(`/courts/${id}/availability`, { params: { date }, signal })).data
  );
export const getOwnerVenues = async (params = {}) =>
  (await axiosClient.get('/owner/venues', { params })).data;
export const getOwnerCourts = async (venueId) => {
  const res = (await axiosClient.get('/owner/courts', { params: { venueId } })).data;
  if (Array.isArray(res)) return res;
  if (res && Array.isArray(res.items)) return res.items;
  if (res && Array.isArray(res.Items)) return res.Items;
  throw new Error('Dữ liệu danh sách sân không hợp lệ.');
};
export const createVenue = async (data) => (await axiosClient.post('/owner/venues', data)).data;
export const geocodeVenueAddress = async (address, { signal } = {}) => {
  const response = await axiosClient.post('/owner/venues/geocode', address, { signal });
  if (!response.data || !Object.hasOwn(response.data, 'location'))
    throw new Error('Dữ liệu tìm địa chỉ không hợp lệ.');
  const { location } = response.data;
  if (
    location !== null &&
    (!location ||
      !['exact', 'address-suggestion', 'street', 'area'].includes(location.matchLevel) ||
      typeof location.canSave !== 'boolean' ||
      (location.canSave && location.matchLevel !== 'exact'))
  ) {
    throw new Error('Dữ liệu tìm địa chỉ không hợp lệ.');
  }
  return location;
};
export const updateVenue = (id, data) => axiosClient.put(`/owner/venues/${id}`, data);
export const createCourt = async (data) => (await axiosClient.post('/owner/courts', data)).data;
export const updateCourt = (id, data) => axiosClient.put(`/owner/courts/${id}`, data);
export const getCourtSchedule = async (id) => (await axiosClient.get(`/owner/courts/${id}/schedule`)).data;
export const setCourtSchedule = (id, data, { initializeFromVenue = false } = {}) =>
  initializeFromVenue
    ? axiosClient.put(`/owner/courts/${id}/schedule`, data, { params: { initializeFromVenue: true } })
    : axiosClient.put(`/owner/courts/${id}/schedule`, data);
export const getCourtPrices = async (id) => (await axiosClient.get(`/owner/courts/${id}/prices`)).data;
export const setCourtPrices = (id, data) => axiosClient.put(`/owner/courts/${id}/prices`, data);
export const autoGenerateCourtPrices = async (id, data) =>
  (await axiosClient.post(`/owner/courts/${id}/auto-generate-prices`, data)).data;
export const findVenuePeople = async (role, keyword = '', signal, venueId) =>
  (await axiosClient.get('/venue-people', { params: { role, keyword, venueId }, signal })).data;
export const getVenueStaff = async (id, signal) =>
  (await axiosClient.get(`/owner/venues/${id}/staff`, { signal })).data;
export const assignVenueStaff = (id, userId, signal) =>
  axiosClient.put(`/owner/venues/${id}/staff/${userId}`, null, { signal });
export const revokeVenueStaff = (id, userId, signal) =>
  axiosClient.delete(`/owner/venues/${id}/staff/${userId}`, { signal });
export const getAssignedCourts = async (venueId) =>
  (await axiosClient.get('/staff/courts', { params: { venueId } })).data;
export const getAssignedCourtPrices = async (id) =>
  (await axiosClient.get(`/staff/courts/${id}/prices`)).data;
export const getAssignedVenues = async () => (await axiosClient.get('/staff/venues')).data;
export const getOperationalCourts = async (params = {}) =>
  (await axiosClient.get('/operations/courts', { params })).data;
export const setOperationalStatus = (id, status) =>
  axiosClient.put(`/operations/courts/${id}/status`, { status });
export const checkInCourt = (id, bookingCode) =>
  axiosClient.post(`/operations/courts/${id}/check-in`, { bookingCode });
export const finishCourtUse = (id, sessionId) =>
  axiosClient.post(`/operations/courts/${id}/sessions/${sessionId}/finish`);
export const completeCourtBooking = (id, bookingCode) =>
  axiosClient.post(`/operations/courts/${id}/complete-booking`, { bookingCode });
export const reserveCourt = async (id, data) =>
  (await axiosClient.post(`/courts/${id}/reservations`, data)).data;
export const decideCourtReservation = (id, bookingCode, status) =>
  axiosClient.post(`/operations/courts/${id}/reservation-decision`, { bookingCode, status });

export const uploadImage = async (file, folder = 'venues') => {
  const formData = new FormData();
  formData.append('file', file);
  const response = await axiosClient.post('/upload/image', formData, {
    params: { folder },
    headers: { 'Content-Type': 'multipart/form-data' },
  });
  if (!response.data?.url) throw new Error('Máy chủ không trả về đường dẫn ảnh.');
  return response.data;
};

export function apiError(error) {
  const data = error.response?.data;
  if (data?.errors) return Object.values(data.errors).flat().join(' ');
  if (data?.message) return data.message;
  if (error.response?.status === 403) return 'Bạn không có quyền thao tác dữ liệu này.';
  if (error.response?.status === 404) return 'Không tìm thấy dữ liệu hoặc API (404).';
  return error.message || 'Không thể kết nối API. Vui lòng thử lại.';
}

export const localDate = () =>
  new Intl.DateTimeFormat('en-CA', {
    timeZone: 'Asia/Ho_Chi_Minh',
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
  }).format(new Date());
export const money = (value) =>
  value == null ? 'Chưa có giá' : `${Number(value).toLocaleString('vi-VN')} đ`;
export const timeText = (value) => (value?.startsWith('1.') ? '24:00' : value?.slice(0, 5) || '');
export const apiTime = (value) => (value === '24:00' ? '1.00:00:00' : `${value}:00`);

export const getTournaments = async () => (await axiosClient.get('/tournaments')).data;
export const getTournament = async (id) => (await axiosClient.get(`/tournaments/${id}`)).data;
export const getTournamentStandings = async (id) =>
  (await axiosClient.get(`/tournaments/${id}/standings`)).data;
export const getTournamentBracket = async (id) => (await axiosClient.get(`/tournaments/${id}/bracket`)).data;
export const generateTournamentBracket = async (id) =>
  (await axiosClient.post(`/tournaments/${id}/bracket/generate`)).data;
export const scheduleMatch = async (id, data) =>
  (await axiosClient.put(`/matches/${id}/schedule`, data)).data;
export const recordMatchResult = async (id, data) =>
  (await axiosClient.post(`/matches/${id}/result`, data, { timeout: 30000 })).data;
export const getMatchStartRoster = async (id) =>
  (await axiosClient.get(`/matches/${id}/start-roster`, { timeout: 30000 })).data;
export const startMatch = async (id, data) =>
  (await axiosClient.post(`/matches/${id}/start`, data, { timeout: 30000 })).data;
export const confirmMatchSportsmanship = async (id, data) =>
  (await axiosClient.put(`/matches/${id}/sportsmanship`, data, { timeout: 30000 })).data;
export const getTournamentRegistrations = async (id) =>
  (await axiosClient.get(`/tournaments/${id}/registrations`, { timeout: 30000 })).data;
export const getTournamentRegistration = async (id, registration) =>
  (await axiosClient.get(`/tournaments/${id}/registrations/${registration}`, { timeout: 30000 })).data;
export const registerTournamentTeam = async (id, data) =>
  (await axiosClient.post(`/tournaments/${id}/registrations`, data, { timeout: 30000 })).data;
export const nominateTournamentRoster = async (id, registration, data) =>
  (await axiosClient.put(`/tournaments/${id}/registrations/${registration}/roster`, data, { timeout: 30000 }))
    .data;
export const reviewTournamentRegistration = async (id, registration, approve) =>
  (
    await axiosClient.post(
      `/tournaments/${id}/registrations/${registration}/review`,
      { approve },
      { timeout: 30000 }
    )
  ).data;
export const setTournamentStatus = async (id, status, reason) =>
  (await axiosClient.post(`/tournaments/${id}/status`, { status, reason }, { timeout: 30000 })).data;
export const extendTournament = async (id, endDate) =>
  (await axiosClient.post(`/tournaments/${id}/extend`, { endDate }, { timeout: 30000 })).data;

export function getDefaultSportImage(text = '', sportId = null) {
  const s = String(text || '').toLowerCase();
  if (s.includes('cầu lông') || s.includes('cau long') || s.includes('badminton'))
    return '/images/venue-badminton.png';
  if (s.includes('tennis') || s.includes('quần vợt') || s.includes('quan vot'))
    return '/images/venue-tennis.png';
  if (s.includes('bóng rổ') || s.includes('bong ro') || s.includes('basketball'))
    return '/images/venue-basketball.png';
  if (s.includes('pickleball')) return '/images/venue-pickleball.png';
  if (s.includes('bóng đá') || s.includes('bong da') || s.includes('football') || s.includes('futsal'))
    return '/images/venue-football.png';
  if (Number(sportId) === 2) return '/images/venue-badminton.png';
  if (Number(sportId) === 3) return '/images/venue-tennis.png';
  if (Number(sportId) === 4) return '/images/venue-basketball.png';
  if (Number(sportId) === 5) return '/images/venue-pickleball.png';
  return '/images/venue-football.png';
}

export function getDefaultVenueImage() {
  return getDefaultCourtImage();
}

export function getDefaultCourtImage() {
  return '/images/court_default.jpg';
}

const DEFAULT_FACILITIES = [
  { id: 1, name: 'Bãi đỗ xe' },
  { id: 2, name: 'Phòng thay đồ' },
  { id: 3, name: 'Căng tin' },
  { id: 4, name: 'Wifi' },
  { id: 5, name: 'Đèn chiếu sáng' },
  { id: 6, name: 'Cho thuê dụng cụ' },
];

const CUSTOM_FACILITIES_KEY = 'sporthub_custom_facilities_v1';
const VENUE_FACILITIES_KEY = 'sporthub_venue_facilities_v1';
const VENUE_FACILITIES_TS_KEY = 'sporthub_venue_facilities_ts_v1';

export function getAllFacilitiesCatalog() {
  try {
    const raw = localStorage.getItem(CUSTOM_FACILITIES_KEY);
    const custom = raw ? JSON.parse(raw) : [];
    if (Array.isArray(custom) && custom.length > 0) {
      return [...DEFAULT_FACILITIES, ...custom];
    }
  } catch {
    // ignore storage errors
  }
  return DEFAULT_FACILITIES;
}

export function addCustomFacilityToCatalog(name) {
  const trimmed = String(name || '').trim();
  if (!trimmed) return { catalog: getAllFacilitiesCatalog(), added: null };
  const current = getAllFacilitiesCatalog();
  const exists = current.find((f) => f.name.toLowerCase() === trimmed.toLowerCase());
  if (exists) return { catalog: current, added: exists };

  const nextId = Math.max(6, ...current.map((f) => Number(f.id) || 0)) + 1;
  const newItem = { id: nextId, name: trimmed, isCustom: true };
  try {
    const raw = localStorage.getItem(CUSTOM_FACILITIES_KEY);
    const custom = raw ? JSON.parse(raw) : [];
    const nextCustom = Array.isArray(custom) ? [...custom, newItem] : [newItem];
    localStorage.setItem(CUSTOM_FACILITIES_KEY, JSON.stringify(nextCustom));
  } catch {
    // ignore
  }
  return { catalog: [...current, newItem], added: newItem };
}

export function removeCustomFacilityFromCatalog(facilityId) {
  try {
    const raw = localStorage.getItem(CUSTOM_FACILITIES_KEY);
    const custom = raw ? JSON.parse(raw) : [];
    if (Array.isArray(custom)) {
      const nextCustom = custom.filter((f) => Number(f.id) !== Number(facilityId));
      localStorage.setItem(CUSTOM_FACILITIES_KEY, JSON.stringify(nextCustom));
    }
  } catch {
    // ignore
  }
  return getAllFacilitiesCatalog();
}

export function getVenueFacilityTimestamp(venueId) {
  try {
    const raw = localStorage.getItem(VENUE_FACILITIES_TS_KEY);
    const map = raw ? JSON.parse(raw) : {};
    return Number(map?.[String(venueId)]) || 0;
  } catch {
    return 0;
  }
}

export function getVenueFacilityIds(venueId, defaultIds = []) {
  try {
    const raw = localStorage.getItem(VENUE_FACILITIES_KEY);
    const map = raw ? JSON.parse(raw) : {};
    if (map && Array.isArray(map[String(venueId)])) {
      return map[String(venueId)];
    }
  } catch {
    // ignore
  }
  return defaultIds;
}

export function saveVenueFacilityIds(venueId, facilityIds, ts = Date.now()) {
  try {
    const raw = localStorage.getItem(VENUE_FACILITIES_KEY);
    const map = raw ? JSON.parse(raw) : {};
    map[String(venueId)] = Array.from(new Set((facilityIds || []).map(Number)));
    localStorage.setItem(VENUE_FACILITIES_KEY, JSON.stringify(map));

    const rawTs = localStorage.getItem(VENUE_FACILITIES_TS_KEY);
    const tsMap = rawTs ? JSON.parse(rawTs) : {};
    tsMap[String(venueId)] = Number(ts) || Date.now();
    localStorage.setItem(VENUE_FACILITIES_TS_KEY, JSON.stringify(tsMap));
  } catch {
    // ignore
  }
  return facilityIds;
}

const FACILITY_META_REGEX = /\n?<!--FACILITIES:(.*?)-->/s;

export function cleanVenueDescription(rawDescription = '') {
  return String(rawDescription || '')
    .replace(FACILITY_META_REGEX, '')
    .trim();
}

export function packVenueDescriptionWithFacilities(rawDescription = '', facilityNames = [], ts = Date.now()) {
  const clean = cleanVenueDescription(rawDescription);
  const payload = {
    ts: Number(ts) || Date.now(),
    items: Array.isArray(facilityNames) ? facilityNames : [],
  };
  const json = JSON.stringify(payload);
  return clean ? clean + '\n<!--FACILITIES:' + json + '-->' : '<!--FACILITIES:' + json + '-->';
}

export function extractFacilityMetaFromDescription(rawDescription = '') {
  const match = String(rawDescription || '').match(FACILITY_META_REGEX);
  if (!match || !match[1]) return null;
  try {
    const parsed = JSON.parse(match[1]);
    if (Array.isArray(parsed)) {
      return { ts: 1, items: parsed };
    }
    if (parsed && Array.isArray(parsed.items)) {
      return { ts: Number(parsed.ts) || 1, items: parsed.items };
    }
    return null;
  } catch {
    return null;
  }
}

export function extractFacilityNamesFromDescription(rawDescription = '') {
  const meta = extractFacilityMetaFromDescription(rawDescription);
  return meta ? meta.items : null;
}

export function syncVenueFacilitiesFromDescription(venueId, rawDescription = '') {
  const names = extractFacilityMetaFromDescription(rawDescription)?.items || [];
  return getAllFacilitiesCatalog()
    .filter((item) => names.includes(item.name))
    .map((item) => item.id);
}

export function getVenueActiveFacilityNames(venueId, rawDescription = '') {
  return extractFacilityMetaFromDescription(rawDescription)?.items || [];
}

// Explicit user actions only. Never log in, change identity or replay local data on import.
const pendingVenueUpdates = new Map();
export function updateVenueSafe(venueId, payload) {
  const key = String(venueId);
  const identity = localStorage.getItem('accessToken');
  const body = JSON.stringify(payload);
  const pending = pendingVenueUpdates.get(key);
  if (pending) {
    if (pending.identity === identity && pending.body === body) return pending.promise;
    return Promise.reject(
      new Error('Một yêu cầu cập nhật cơ sở đang được xử lý. Hãy chờ kết quả trước khi lưu tiếp.')
    );
  }
  const promise = updateVenue(venueId, payload)
    .then(() => true)
    .finally(() => {
      if (pendingVenueUpdates.get(key)?.promise === promise) pendingVenueUpdates.delete(key);
    });
  pendingVenueUpdates.set(key, { identity, body, promise });
  return promise;
}
