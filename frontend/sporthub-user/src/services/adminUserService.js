import axiosClient from '@/config/axiosClient';

/**
 * Lấy danh sách tài khoản người dùng cho Admin (hỗ trợ tìm kiếm, phân trang)
 * @param {string} keyword
 * @param {number} page (0-based)
 * @param {number} size
 * @param {string} role
 * @param {string} status
 */
export const getAdminUsers = async (keyword = '', page = 0, size = 10, role = null, status = null) => {
  const params = {
    page: (page || 0) + 1, // backend dùng 1-based page
    size: size || 10,
  };

  if (keyword?.trim()) {
    params.keyword = keyword.trim();
  }
  if (role && role !== 'all') {
    params.role = role;
  }
  if (status && status !== 'all') {
    params.status = status;
  }

  const response = await axiosClient.get('/admin/users', { params });
  const data = response.data;

  // Chuẩn hóa dữ liệu tương thích với bảng UsersPage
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

export const getAdminUserById = (id) => {
  return axiosClient.get(`/admin/users/${id}`);
};

export const createAdminUser = (data) => {
  return axiosClient.post('/admin/users', {
    ...data,
    dateOfBirth: data.dateOfBirth ? new Date(data.dateOfBirth).toISOString() : null,
  });
};

export const updateAdminUser = (id, data) => {
  return axiosClient.put(`/admin/users/${id}`, {
    ...data,
    dateOfBirth: data.dateOfBirth ? new Date(data.dateOfBirth).toISOString() : null,
  });
};

export const updateAdminUserStatus = (id, status) => {
  return axiosClient.put(`/admin/users/${id}/status`, { status });
};

export const deactivateAdminUser = (id) => {
  return axiosClient.put(`/admin/users/${id}/status`, { status: 'INACTIVE' });
};

export const updateAdminUserRoles = (id, roles, expectedRoles) => {
  return axiosClient.put(`/admin/users/${id}/roles`, {
    roles: Array.isArray(roles) ? roles : [roles],
    ...(expectedRoles ? { expectedRoles } : {}),
  });
};

export const updateAdminUserAvatar = async (id, file) => {
  const formData = new FormData();
  formData.append('file', file);
  return axiosClient.put(`/admin/users/${id}/avatar`, formData, {
    headers: { 'Content-Type': 'multipart/form-data' },
  });
};

export const adminUserService = {
  getAdminUsers,
  getAdminUserById,
  createAdminUser,
  updateAdminUser,
  updateAdminUserStatus,
  deactivateAdminUser,
  updateAdminUserRoles,
  updateAdminUserAvatar,
};

export default adminUserService;
