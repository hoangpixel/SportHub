import axiosClient from '@/config/axiosClient';

function saveSession(data) {
  if (data?.accessToken) {
    localStorage.setItem('accessToken', data.accessToken);
    localStorage.setItem('user', JSON.stringify(data));
  }
  return data;
}

export const authService = {
  async requestPasswordOtp(email) {
    return (await axiosClient.post('/auth/password-reset/request', { email }, { timeout: 30000 })).data;
  },
  async verifyPasswordOtp(email, otp, challengeId) {
    return (
      await axiosClient.post('/auth/password-reset/verify', { email, challengeId, otp }, { timeout: 30000 })
    ).data;
  },
  async resetPassword(email, resetToken, newPassword, confirmPassword) {
    return (
      await axiosClient.post(
        '/auth/password-reset/reset',
        { email, resetToken, newPassword, confirmPassword },
        { timeout: 30000 }
      )
    ).data;
  },
  async googleLogin(idToken) {
    const response = await axiosClient.post('/auth/google', { idToken }, { timeout: 30000 });
    return saveSession(response.data);
  },
  async linkGoogle(idToken, currentPassword) {
    await axiosClient.post('/auth/google/link', { idToken, currentPassword }, { timeout: 30000 });
    // Linking does not replace the SportHub session, roles or profile.
  },
  /**
   * Đăng nhập hệ thống
   * @param {Object} data { usernameOrEmail, password }
   */
  async login(data) {
    const response = await axiosClient.post('/auth/login', {
      usernameOrEmail: data.usernameOrEmail?.trim(),
      password: data.password,
    });

    return saveSession(response.data);
  },

  /**
   * Đăng ký tài khoản
   * @param {Object} data { username, email, password, fullName, phone }
   */
  async register(data) {
    const response = await axiosClient.post('/auth/register', {
      username: data.username?.trim(),
      email: data.email?.trim().toLowerCase(),
      password: data.password,
      fullName: data.fullName?.trim() || data.username?.trim(),
      phone: data.phone?.trim() || null,
    });

    return response.data;
  },

  /**
   * Đăng xuất khỏi hệ thống
   */
  async logout({ beforeRedirect } = {}) {
    localStorage.removeItem('accessToken');
    localStorage.removeItem('user');
    // Clear credentials before waiting for a notification or another UI action.
    try {
      if (beforeRedirect) await beforeRedirect();
    } finally {
      window.location.href = '/login';
    }
  },

  /**
   * Lấy thông tin người dùng hiện tại từ API
   */
  async getMe() {
    const response = await axiosClient.get('/users/me');
    return response.data;
  },
};

export default authService;
