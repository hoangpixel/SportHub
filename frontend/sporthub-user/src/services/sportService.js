import axiosClient from '@/config/axiosClient';

/**
 * Lấy danh sách môn thể thao có phân trang và tìm kiếm cho Admin
 * @param {string} keyword
 * @param {number} page (0-based)
 * @param {number} size
 */
export const getSports = async (keyword = '', page = 0, size = 10, status = null) => {
  const params = {
    page: (page || 0) + 1, // backend dùng 1-based page
    size: size || 10,
  };

  if (keyword?.trim()) {
    params.keyword = keyword.trim();
  }
  if (status && status !== 'all') params.status = status;

  const response = await axiosClient.get('/admin/sports', { params });
  const data = response.data;

  // Chuẩn hóa dữ liệu cho SportsPage
  return {
    ...response,
    data: {
      content: data.items || [],
      totalPages: data.totalPages || 0,
      totalElements: data.totalItems || 0,
      page: data.page - 1,
      size: data.size,
    },
  };
};

/**
 * Lấy danh sách môn thể thao cho Public (User)
 */
export const getPublicSports = () => axiosClient.get('/sports');

export const getActiveSports = () => axiosClient.get('/sports', { params: { activeOnly: true } });

export const getSportById = (id) => {
  return axiosClient.get(`/sports/${id}`);
};

export const createSport = (data) => {
  return axiosClient.post('/admin/sports', {
    name: data.name?.trim(),
    description: data.description?.trim() || null,
    iconUrl: data.iconUrl || null,
    defaultMatchDurationMinutes:
      data.defaultMatchDurationMinutes == null ? 60 : Number(data.defaultMatchDurationMinutes),
    status: data.status || 'ACTIVE',
  });
};

export const updateSport = (id, data) => {
  return axiosClient.put(`/admin/sports/${id}`, {
    name: data.name?.trim(),
    description: data.description?.trim() || null,
    iconUrl: data.iconUrl || null,
    defaultMatchDurationMinutes:
      data.defaultMatchDurationMinutes == null ? 60 : Number(data.defaultMatchDurationMinutes),
    status: data.status ?? null,
  });
};

export const updateSportStatus = (id, status) => axiosClient.patch(`/admin/sports/${id}/status`, { status });

export const updateSportIcon = (id, file) => {
  const formData = new FormData();
  formData.append('file', file);
  return axiosClient.put(`/admin/sports/${id}/image`, formData, {
    headers: {
      'Content-Type': 'multipart/form-data',
    },
  });
};

export const deleteSport = (id) => {
  return axiosClient.delete(`/admin/sports/${id}`);
};

export const sportService = {
  getSports,
  getPublicSports,
  getActiveSports,
  getSportById,
  createSport,
  updateSport,
  updateSportStatus,
  updateSportIcon,
  deleteSport,
};

export default sportService;
