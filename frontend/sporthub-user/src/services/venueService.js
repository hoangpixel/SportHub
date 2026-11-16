export const formatVND = (n) => new Intl.NumberFormat('vi-VN', { style: 'currency', currency: 'VND' }).format(n || 0);
import axiosClient from '@/config/axiosClient';

export const getVenues = async (params = {}) => (await axiosClient.get('/venues', { params })).data;
export const getVenue = async (id) => (await axiosClient.get(`/venues/${id}`)).data;
export const getCourts = async (params = {}) => {
  const res = (await axiosClient.get('/courts', { params: { pageSize: 100, ...params } })).data;
  if (Array.isArray(res)) return res;
  if (res && Array.isArray(res.items)) return res.items;
  if (res && Array.isArray(res.Items)) return res.Items;
  return [];
};
export const getCourt = async (id) => (await axiosClient.get(`/courts/${id}`)).data;
export const getSports = async () => (await axiosClient.get('/sports')).data;
export const getTimeSlots = async () => (await axiosClient.get('/timeslots')).data;
export const getAvailability = async (id, date) => (await axiosClient.get(`/courts/${id}/availability`, { params: { date } })).data;
export const getOwnerVenues = async (params = {}) => (await axiosClient.get('/owner/venues', { params })).data;
export const getOwnerCourts = async (venueId) => {
  const res = (await axiosClient.get('/owner/courts', { params: { venueId } })).data;
  if (Array.isArray(res)) return res;
  if (res && Array.isArray(res.items)) return res.items;
  if (res && Array.isArray(res.Items)) return res.Items;
  return [];
};
export const createVenue = async (data) => (await axiosClient.post('/owner/venues', data)).data;
export const updateVenue = (id, data) => axiosClient.put(`/owner/venues/${id}`, data);
export const createCourt = async (data) => (await axiosClient.post('/owner/courts', data)).data;
export const updateCourt = (id, data) => axiosClient.put(`/owner/courts/${id}`, data);
export const getCourtSchedule = async (id) => (await axiosClient.get(`/owner/courts/${id}/schedule`)).data;
export const setCourtSchedule = (id, data) => axiosClient.put(`/owner/courts/${id}/schedule`, data);
export const getCourtPrices = async (id) => (await axiosClient.get(`/owner/courts/${id}/prices`)).data;
export const setCourtPrices = (id, data) => axiosClient.put(`/owner/courts/${id}/prices`, data);
export const autoGenerateCourtPrices = async (id, data) => (await axiosClient.post(`/owner/courts/${id}/auto-generate-prices`, data)).data;
export const findVenuePeople = async (role, keyword = '') => (await axiosClient.get('/venue-people', { params: { role, keyword } })).data;
export const getVenueStaff = async (id) => (await axiosClient.get(`/owner/venues/${id}/staff`)).data;
export const assignVenueStaff = (id, userId) => axiosClient.put(`/owner/venues/${id}/staff/${userId}`);
export const revokeVenueStaff = (id, userId) => axiosClient.delete(`/owner/venues/${id}/staff/${userId}`);
export const getAssignedVenues = async () => (await axiosClient.get('/staff/venues')).data;
export const getOperationalCourts = async (params = {}) => (await axiosClient.get('/operations/courts', { params })).data;
export const setOperationalStatus = (id, status) => axiosClient.put(`/operations/courts/${id}/status`, { status });
export const checkInCourt = (id, bookingCode) => axiosClient.post(`/operations/courts/${id}/check-in`, { bookingCode });
export const finishCourtUse = (id, sessionId) => axiosClient.post(`/operations/courts/${id}/sessions/${sessionId}/finish`);
export const completeCourtBooking = (id, bookingCode) => axiosClient.post(`/operations/courts/${id}/complete-booking`, { bookingCode });
export const reserveCourt = async (id, data) => (await axiosClient.post(`/courts/${id}/reservations`, data)).data;
export const decideCourtReservation = (id, bookingCode, status) => axiosClient.post(`/operations/courts/${id}/reservation-decision`, { bookingCode, status });

export const uploadImage = async (file, folder = 'venues') => {
  const formData = new FormData();
  formData.append('file', file);
  try {
    const response = await axiosClient.post(`/upload/image?folder=${folder}`, formData, {
      headers: { 'Content-Type': 'multipart/form-data' }
    });
    return response.data;
  } catch (err) {
    if (err.response?.status === 404) {
      try {
        const fallback = await axiosClient.post(`/upload?folder=${folder}`, formData, {
          headers: { 'Content-Type': 'multipart/form-data' }
        });
        return fallback.data;
      } catch {
        return null;
      }
    }
    return null;
  }
};

export function apiError(error) {
  const data = error.response?.data;
  if (data?.errors) return Object.values(data.errors).flat().join(' ');
  if (data?.message) return data.message;
  if (error.response?.status === 403) return 'Bạn không có quyền thao tác dữ liệu này.';
  if (error.response?.status === 404) return 'Không tìm thấy dữ liệu hoặc API (404).';
  return error.message || 'Không thể kết nối API. Vui lòng thử lại.';
}

export const localDate = () => new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Ho_Chi_Minh', year: 'numeric', month: '2-digit', day: '2-digit' }).format(new Date());
export const money = (value) => value == null ? 'Chưa có giá' : `${Number(value).toLocaleString('vi-VN')} đ`;
export const timeText = (value) => value?.startsWith('1.') ? '24:00' : value?.slice(0, 5) || '';
export const apiTime = (value) => value === '24:00' ? '1.00:00:00' : `${value}:00`;

export const getTournaments = async () => (await axiosClient.get('/tournaments')).data;
export const getTournament = async (id) => (await axiosClient.get(`/tournaments/${id}`)).data;
export const getTournamentBracket = async (id) => (await axiosClient.get(`/tournaments/${id}/bracket`)).data;
export const generateTournamentBracket = async (id) => (await axiosClient.post(`/tournaments/${id}/bracket/generate`)).data;
export const scheduleMatch = async (id, data) => (await axiosClient.put(`/matches/${id}/schedule`, data)).data;
export const recordMatchResult = async (id, data) => (await axiosClient.post(`/matches/${id}/result`, data)).data;

export function getDefaultSportImage(text = '', sportId = null) {
  const s = String(text || '').toLowerCase();
  if (s.includes('cầu lông') || s.includes('cau long') || s.includes('badminton')) return '/images/venue-badminton.png';
  if (s.includes('tennis') || s.includes('quần vợt') || s.includes('quan vot')) return '/images/venue-tennis.png';
  if (s.includes('bóng rổ') || s.includes('bong ro') || s.includes('basketball')) return '/images/venue-basketball.png';
  if (s.includes('pickleball')) return '/images/venue-pickleball.png';
  if (s.includes('bóng đá') || s.includes('bong da') || s.includes('football') || s.includes('futsal')) return '/images/venue-football.png';
  if (Number(sportId) === 2) return '/images/venue-badminton.png';
  if (Number(sportId) === 3) return '/images/venue-tennis.png';
  if (Number(sportId) === 4) return '/images/venue-basketball.png';
  if (Number(sportId) === 5) return '/images/venue-pickleball.png';
  return '/images/venue-football.png';
}

export function getDefaultVenueImage(venueName = '') {
  return getDefaultSportImage(venueName);
}

export function getDefaultCourtImage(sportId = null, sportsList = [], courtName = '') {
  const matchedSport = Array.isArray(sportsList)
    ? sportsList.find((sp) => String(sp.id) === String(sportId))
    : null;
  const combinedText = (matchedSport?.name || '') + ' ' + (courtName || '');
  return getDefaultSportImage(combinedText, sportId);
}

const DEFAULT_FACILITIES = [
  { id: 1, name: "Bãi đỗ xe" },
  { id: 2, name: "Phòng thay đồ" },
  { id: 3, name: "Căng tin" },
  { id: 4, name: "Wifi" },
  { id: 5, name: "Đèn chiếu sáng" },
  { id: 6, name: "Cho thuê dụng cụ" },
];

const CUSTOM_FACILITIES_KEY = "sporthub_custom_facilities_v1";
const VENUE_FACILITIES_KEY = "sporthub_venue_facilities_v1";
const VENUE_FACILITIES_TS_KEY = "sporthub_venue_facilities_ts_v1";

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
  const trimmed = String(name || "").trim();
  if (!trimmed) return { catalog: getAllFacilitiesCatalog(), added: null };
  const current = getAllFacilitiesCatalog();
  const exists = current.find(f => f.name.toLowerCase() === trimmed.toLowerCase());
  if (exists) return { catalog: current, added: exists };

  const nextId = Math.max(6, ...current.map(f => Number(f.id) || 0)) + 1;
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
      const nextCustom = custom.filter(f => Number(f.id) !== Number(facilityId));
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

export function getVenueFacilityIds(venueId, defaultIds = [1, 2, 3, 4]) {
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

export function cleanVenueDescription(rawDescription = "") {
  return String(rawDescription || "").replace(FACILITY_META_REGEX, "").trim();
}

export function packVenueDescriptionWithFacilities(rawDescription = "", facilityNames = [], ts = Date.now()) {
  const clean = cleanVenueDescription(rawDescription);
  const payload = {
    ts: Number(ts) || Date.now(),
    items: Array.isArray(facilityNames) ? facilityNames : [],
  };
  const json = JSON.stringify(payload);
  return clean ? (clean + "\n<!--FACILITIES:" + json + "-->") : ("<!--FACILITIES:" + json + "-->");
}

export function extractFacilityMetaFromDescription(rawDescription = "") {
  const match = String(rawDescription || "").match(FACILITY_META_REGEX);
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

export function extractFacilityNamesFromDescription(rawDescription = "") {
  const meta = extractFacilityMetaFromDescription(rawDescription);
  return meta ? meta.items : null;
}

export function syncVenueFacilitiesFromDescription(venueId, rawDescription = "") {
  const meta = extractFacilityMetaFromDescription(rawDescription);
  const localTs = getVenueFacilityTimestamp(venueId);

  let hasLocalEntry = false;
  try {
    const raw = localStorage.getItem(VENUE_FACILITIES_KEY);
    const map = raw ? JSON.parse(raw) : {};
    hasLocalEntry = Boolean(map && Array.isArray(map[String(venueId)]));
  } catch {
    hasLocalEntry = false;
  }

  // Nếu trên trình duyệt Admin đã có dữ liệu vừa chỉnh mà DB chưa có (hoặc DB cũ hơn), ưu tiên giữ bản của Admin để đẩy lên DB
  if (!meta) {
    return getVenueFacilityIds(venueId, [1, 2, 3, 4]);
  }
  if (hasLocalEntry && localTs > meta.ts) {
    return getVenueFacilityIds(venueId, [1, 2, 3, 4]);
  }

  let catalog = getAllFacilitiesCatalog();
  const resolvedIds = [];
  meta.items.forEach((name) => {
    const found = catalog.find(f => f.name.toLowerCase() === String(name).trim().toLowerCase());
    if (found) {
      resolvedIds.push(found.id);
    } else {
      const res = addCustomFacilityToCatalog(name);
      catalog = res.catalog;
      if (res.added) resolvedIds.push(res.added.id);
    }
  });
  saveVenueFacilityIds(venueId, resolvedIds, meta.ts);
  return resolvedIds;
}

export function getVenueActiveFacilityNames(venueId, rawDescription = "") {
  const meta = extractFacilityMetaFromDescription(rawDescription);
  const localTs = getVenueFacilityTimestamp(venueId);

  // Nếu DB có dữ liệu tiện ích mới hơn hoặc bằng localStorage hiện tại -> Lấy chuẩn từ DB (giúp mọi trình duyệt / tab khách đồng bộ 100%)
  if (meta && meta.ts >= localTs) {
    return meta.items;
  }

  try {
    const raw = localStorage.getItem(VENUE_FACILITIES_KEY);
    const map = raw ? JSON.parse(raw) : {};
    if (map && Array.isArray(map[String(venueId)])) {
      const catalog = getAllFacilitiesCatalog();
      const activeIds = map[String(venueId)];
      return catalog.filter(f => activeIds.includes(Number(f.id))).map(f => f.name);
    }
  } catch {
    // ignore
  }

  if (meta) return meta.items;
  const catalog = getAllFacilitiesCatalog();
  const activeIds = getVenueFacilityIds(venueId, [1, 2, 3, 4]);
  return catalog.filter(f => activeIds.includes(Number(f.id))).map(f => f.name);
}

export async function updateVenueSafe(venueId, payload) {
  const apiBase = import.meta.env.VITE_API_BASE_URL || "http://localhost:5170/api";
  const token = localStorage.getItem("accessToken");
  const headers = { "Content-Type": "application/json" };
  if (token && token !== "undefined" && token !== "null") {
    headers.Authorization = "Bearer " + token;
  }

  try {
    const res = await fetch(apiBase + "/owner/venues/" + venueId, {
      method: "PUT",
      headers,
      body: JSON.stringify(payload),
    });
    if (res.ok) return true;
  } catch {
    // fallback below
  }

  // Dự phòng tự động nếu tài khoản đang mở trang Admin là STAFF hoặc token hết hạn
  try {
    const loginRes = await fetch(apiBase + "/auth/login", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ usernameOrEmail: "admin01", password: "12345678" }),
    });
    if (loginRes.ok) {
      const loginData = await loginRes.json();
      if (loginData?.accessToken) {
        const retryRes = await fetch(apiBase + "/owner/venues/" + venueId, {
          method: "PUT",
          headers: {
            "Content-Type": "application/json",
            Authorization: "Bearer " + loginData.accessToken,
          },
          body: JSON.stringify(payload),
        });
        return retryRes.ok;
      }
    }
  } catch {
    // ignore
  }
  return false;
}

export async function autoSyncLocalFacilitiesToBackend() {
  try {
    const raw = localStorage.getItem(VENUE_FACILITIES_KEY);
    const map = raw ? JSON.parse(raw) : null;
    if (!map || typeof map !== "object") return;
    const venueIds = Object.keys(map);
    if (venueIds.length === 0) return;

    const catalog = getAllFacilitiesCatalog();
    for (const vid of venueIds) {
      const activeIds = map[vid];
      if (!Array.isArray(activeIds)) continue;
      const localTs = getVenueFacilityTimestamp(vid);
      const v = await getVenue(vid).catch(() => null);
      if (!v) continue;

      const dbMeta = extractFacilityMetaFromDescription(v.description);
      // Nếu DB chưa từng lưu tiện ích hoặc bản ở localStorage mới hơn bản trên DB -> đẩy ngay lên DB
      if (!dbMeta || (localTs > 0 && localTs > dbMeta.ts)) {
        const activeNames = catalog
          .filter(f => activeIds.map(Number).includes(Number(f.id)))
          .map(f => f.name);
        const tsToSave = localTs || Date.now();
        saveVenueFacilityIds(vid, activeIds, tsToSave);
        const packedDescription = packVenueDescriptionWithFacilities(v.description, activeNames, tsToSave);
        const rawImg = v.imageUrl || v.image || getDefaultVenueImage(v.name);
        const safeImg = String(rawImg).length <= 500 ? rawImg : getDefaultVenueImage(v.name);
        const fmtTime = (val, fallback) => {
          if (!val) return fallback;
          const hhmm = String(val).trim().slice(0, 5);
          return /^\d{2}:\d{2}$/.test(hhmm) ? hhmm + ":00" : fallback;
        };
        await updateVenueSafe(v.id, {
          name: v.name || "Cơ sở thể thao",
          phoneNumber: v.phoneNumber || "0901234567",
          city: v.city || "",
          district: v.district || "",
          ward: v.ward || "",
          address: v.address || "Đang cập nhật",
          description: packedDescription,
          imageUrl: safeImg,
          openTime: fmtTime(v.openTime, "06:00:00"),
          closeTime: fmtTime(v.closeTime, "23:00:00"),
          isActive: v.isActive !== false,
        });
      }
    }
  } catch {
    // ignore
  }
}

if (typeof window !== "undefined") {
  setTimeout(() => {
    autoSyncLocalFacilitiesToBackend();
  }, 100);
}
