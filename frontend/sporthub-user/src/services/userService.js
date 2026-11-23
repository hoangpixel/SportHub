import axiosClient from '@/config/axiosClient';

export const userService = {
  async getMyRanks() {
    const response = await axiosClient.get('/user-sport-ranks/me', {timeout:30000});
    return response.data;
  },
  /**
   * Lấy thông tin hồ sơ của tài khoản đang đăng nhập
   */
  async getProfile() {
    const response = await axiosClient.get('/users/me');
    return response.data;
  },

  /**
   * Cập nhật thông tin hồ sơ
   * @param {Object} data { fullName, phone, gender, dateOfBirth, address, city, avatarUrl }
   */
  async updateProfile(data) {
    const response = await axiosClient.put('/users/me', {
      fullName: data.fullName?.trim() || null,
      phone: data.phone?.trim() || null,
      gender: data.gender || null,
      dateOfBirth: data.dateOfBirth ? new Date(data.dateOfBirth).toISOString() : null,
      address: data.address?.trim() || null,
      city: data.city || null,
      avatarUrl: data.avatarUrl || null,
    });
    return response.data;
  },

  /**
   * Đổi mật khẩu tài khoản
   * @param {Object} data { oldPassword, newPassword, confirmPassword }
   */
  async changePassword(data) {
    const response = await axiosClient.put('/users/me/password', {
      oldPassword: data.oldPassword,
      newPassword: data.newPassword,
      confirmPassword: data.confirmPassword || data.confirmNewPassword,
      confirmNewPassword: data.confirmNewPassword || data.confirmPassword,
    });
    return response.data;
  },

  /**
   * Upload và cập nhật avatar
   * @param {File} file
   */
  async updateAvatar(file) {
    const formData = new FormData();
    formData.append('file', file);

    const response = await axiosClient.put('/users/me/avatar', formData, {
      headers: {
        'Content-Type': 'multipart/form-data',
      },
    });
    return response.data;
  },
};

export default userService;
