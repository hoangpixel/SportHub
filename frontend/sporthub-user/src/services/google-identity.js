let scriptPromise;

export function loadGoogleIdentity() {
  if (window.google?.accounts?.id) return Promise.resolve(window.google.accounts.id);
  if (!scriptPromise) {
    scriptPromise = new Promise((resolve, reject) => {
      const script = document.createElement('script');
      const fail = () => {
        clearTimeout(timer);
        script.remove();
        scriptPromise = undefined;
        reject(new Error('Không thể tải Google. Vui lòng tải lại trang và thử lại.'));
      };
      const timer = setTimeout(fail, 15000);
      script.src = 'https://accounts.google.com/gsi/client?hl=vi';
      script.async = true;
      script.onload = () => {
        if (!window.google?.accounts?.id) return fail();
        clearTimeout(timer);
        resolve(window.google.accounts.id);
      };
      script.onerror = fail;
      document.head.appendChild(script);
    });
  }
  return scriptPromise;
}

// Display only fixed messages: never render raw request/provider details or credentials.
export function googleAuthError(error) {
  const code = error.response?.data?.code;
  const messages = {
    GOOGLE_AUTH_NOT_CONFIGURED: 'Đăng nhập Google chưa được cấu hình trên máy chủ.',
    GOOGLE_AUTH_UNAVAILABLE: 'Không thể xác minh Google lúc này. Vui lòng thử lại sau.',
    GOOGLE_TOKEN_INVALID: 'Google ID token không hợp lệ hoặc đã hết hạn. Hãy đăng nhập Google lại.',
    GOOGLE_EMAIL_CONFLICT:
      'Email đã có tài khoản SportHub. Hãy đăng nhập tài khoản hiện có rồi liên kết Google trong hồ sơ.',
    GOOGLE_IDENTITY_CONFLICT:
      'Google hoặc tài khoản SportHub đã có liên kết khác. Không thể thay thế hay gộp tài khoản.',
    GOOGLE_LINK_PASSWORD_INVALID: 'Mật khẩu SportHub xác nhận không đúng hoặc tài khoản chưa có mật khẩu.',
    ACCOUNT_UNAVAILABLE: 'Tài khoản SportHub hiện không hoạt động.',
  };
  return (
    messages[code] ||
    {
      400: 'Yêu cầu Google không hợp lệ. Vui lòng thử lại.',
      401: 'Phiên đăng nhập không hợp lệ. Vui lòng đăng nhập lại.',
      403: 'Không thể xác nhận liên kết bằng mật khẩu hiện tại.',
      409: 'Tài khoản đã có liên kết hoặc email khác. Vui lòng kiểm tra lại.',
      503: 'Đăng nhập Google đang không khả dụng. Vui lòng thử lại sau.',
    }[error.response?.status] ||
    'Chưa xác nhận được kết quả Google. Vui lòng kiểm tra trạng thái trước khi thử lại.'
  );
}
