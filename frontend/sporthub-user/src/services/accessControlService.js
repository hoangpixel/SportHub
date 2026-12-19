import axiosClient from '@/config/axiosClient';

export const getRoles = () => {
  return axiosClient.get('/admin/roles');
};

export const getRoleById = (id) => {
  return axiosClient.get(`/admin/roles/${id}`);
};

export const createRole = (data) => {
  return axiosClient.post('/admin/roles', data);
};

export const updateRolePermissions = (id, permissions, expectedPermissions) => {
  return axiosClient.put(`/admin/roles/${id}/permissions`, {
    permissions: Array.isArray(permissions) ? permissions : [permissions],
    ...(expectedPermissions ? { expectedPermissions } : {}),
  });
};

export const getPermissions = () => {
  return axiosClient.get('/admin/permissions');
};

export const accessControlService = {
  getRoles,
  getRoleById,
  createRole,
  updateRolePermissions,
  getPermissions,
};

export default accessControlService;
