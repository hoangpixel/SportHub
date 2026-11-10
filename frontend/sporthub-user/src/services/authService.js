import axiosClient from '@/config/axiosClient';

export const authService = {
  /**
   * Đăng nhập hệ thống
   * @param {Object} data { usernameOrEmail, password }
   */
  async login(data) {
    const response = await axiosClient.post('/auth/login', {
      usernameOrEmail: data.usernameOrEmail?.trim(),
      password: data.password,
    });

    if (response.data?.accessToken) {
      localStorage.setItem('accessToken', response.data.accessToken);
      localStorage.setItem('user', JSON.stringify(response.data));
    }

    return response.data;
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
