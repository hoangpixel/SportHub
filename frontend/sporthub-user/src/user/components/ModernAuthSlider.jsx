import { useState, useEffect } from 'react';
import { Link, useNavigate, useLocation } from 'react-router-dom';
import { ArrowLeft, Loader2 } from 'lucide-react';
import { authService } from '@/services/authService';
import { showToast, showSuccessAlert, showErrorAlert } from '@/services/toast';

export function ModernAuthSlider({ initialSignUp = false }) {
  const navigate = useNavigate();
  const location = useLocation();

  const [isActive, setIsActive] = useState(() => {
    if (typeof window !== 'undefined') {
      return window.location.pathname.includes('register');
    }
    return initialSignUp;
  });

  // Sign In form fields
  const [signInEmail, setSignInEmail] = useState('');
  const [signInPassword, setSignInPassword] = useState('');

  // Sign Up form fields
  const [signUpName, setSignUpName] = useState('');
  const [signUpEmail, setSignUpEmail] = useState('');
  const [signUpPassword, setSignUpPassword] = useState('');

  const [isLoading, setIsLoading] = useState(false);
  const [errorMessage, setErrorMessage] = useState('');

  useEffect(() => {
    setIsActive(initialSignUp);
  }, [initialSignUp]);

  useEffect(() => {
    const handlePopState = () => {
      setIsActive(window.location.pathname.includes('register'));
    };
    window.addEventListener('popstate', handlePopState);
    return () => window.removeEventListener('popstate', handlePopState);
  }, []);

  // Handle Switch to Sign Up (Smooth in-place slide without unmounting)
  const handleToggleSignUp = () => {
    setIsActive(true);
    setErrorMessage('');
    if (window.location.pathname !== '/register') {
      window.history.replaceState(null, '', '/register');
    }
  };

  // Handle Switch to Sign In (Smooth in-place slide without unmounting)
  const handleToggleSignIn = () => {
    setIsActive(false);
    setErrorMessage('');
    if (window.location.pathname !== '/login') {
      window.history.replaceState(null, '', '/login');
    }
  };

  // Handle Sign In Submit
  const handleSignInSubmit = async (e) => {
    e.preventDefault();
    setErrorMessage('');

    if (!signInEmail.trim() || !signInPassword) {
      const msg = 'Vui lòng nhập đầy đủ tài khoản/email và mật khẩu.';
      setErrorMessage(msg);
      showToast(msg, 'warning');
      return;
    }

    try {
      setIsLoading(true);
      const res = await authService.login({
        usernameOrEmail: signInEmail.trim(),
        password: signInPassword,
      });

      showToast('Đăng nhập thành công!', 'success');

      const fromPath = location.state?.from?.pathname;
      if (fromPath) {
        navigate(fromPath, { replace: true });
        return;
      }

      const roles = (res.roles || []).map((r) => r.toUpperCase());
      const isAdminOrStaff = roles.some((r) =>
        ['ADMIN', 'ROLE_ADMIN', 'OWNER', 'ROLE_OWNER', 'STAFF', 'ROLE_STAFF'].includes(r)
      );

      if (isAdminOrStaff) {
        navigate('/admin', { replace: true });
      } else {
        navigate('/', { replace: true });
      }
    } catch (error) {
      console.error('Sign In error:', { status: error.response?.status, code: error.code });
      const msg =
        error.response?.data?.message ||
        error.response?.data?.title ||
        'Tên đăng nhập hoặc mật khẩu không chính xác.';
      setErrorMessage(msg);
      showErrorAlert('Đăng nhập thất bại', msg);
    } finally {
      setIsLoading(false);
    }
  };

  // Handle Sign Up Submit
  const handleSignUpSubmit = async (e) => {
    e.preventDefault();
    setErrorMessage('');

    if (!signUpName.trim() || !signUpEmail.trim() || !signUpPassword) {
      const msg = 'Vui lòng điền đầy đủ họ tên, email và mật khẩu.';
      setErrorMessage(msg);
      showToast(msg, 'warning');
      return;
    }

    if (signUpPassword.length < 8 || signUpPassword.length > 100) {
      const msg = 'Mật khẩu phải từ 8 đến 100 ký tự.';
      setErrorMessage(msg);
      showToast(msg, 'warning');
      return;
    }

    try {
      setIsLoading(true);
      const prefix = signUpEmail.split('@')[0].replace(/[^a-zA-Z0-9_]/g, '') || 'user';
      const safeUsername = prefix.length >= 3 ? prefix : prefix + Math.floor(100 + Math.random() * 900);

      await authService.register({
        username: safeUsername,
        email: signUpEmail.trim(),
        fullName: signUpName.trim(),
        password: signUpPassword,
      });

      await showSuccessAlert(
        'Đăng ký thành công!',
        'Tài khoản của bạn đã được khởi tạo thành công. Hãy đăng nhập ngay!'
      );

      // Pre-fill Sign In form with registered email
      setSignInEmail(signUpEmail.trim());
      setSignInPassword('');
      handleToggleSignIn();
    } catch (error) {
      console.error('Sign Up error:', { status: error.response?.status, code: error.code });
      const msg =
        error.response?.data?.message ||
        error.response?.data?.title ||
        'Đăng ký tài khoản không thành công. Vui lòng thử lại.';
      setErrorMessage(msg);
      showErrorAlert('Đăng ký thất bại', msg);
    } finally {
      setIsLoading(false);
    }
  };

  const handleSocialClick = (platform) => {
    showToast(`Đăng nhập qua ${platform} đang được chuẩn bị kết nối!`, 'info');
  };

  const handleForgotPassword = (e) => {
    e.preventDefault();
    showToast('Vui lòng liên hệ ban quản trị SportHub để được hỗ trợ cấp lại mật khẩu!', 'info');
  };

  return (
    <div className="auth-page-wrapper">
      {/* Return to Home & SportHub Brand */}
      <div className="w-full max-w-[768px] mb-4 flex items-center justify-between px-2">
        <Link
          to="/"
          className="inline-flex items-center gap-2 text-xs font-bold text-muted-foreground hover:text-foreground transition-colors group"
        >
          <span className="flex size-7 items-center justify-center rounded-full bg-card border border-border shadow-2xs group-hover:border-primary/50 transition-colors">
            <ArrowLeft className="size-3.5 text-primary" />
          </span>
          <span>Về trang chủ</span>
        </Link>
        <Link to="/" className="flex items-center gap-2 group">
          <img
            src="/cr72.png"
            alt="SportHub"
            className="size-7 object-contain dark:hidden transition-transform group-hover:scale-105"
          />
          <img
            src="/cr7-dark.png"
            alt="SportHub"
            className="size-7 object-contain hidden dark:block transition-transform group-hover:scale-105"
          />
          <span className="text-sm font-black tracking-tight text-foreground">
            SPORT<span className="text-primary font-black">HUB</span>
          </span>
        </Link>
      </div>

      {/* Main Sliding Container */}
      <div className={`auth-container ${isActive ? 'active' : ''}`} id="container">
        {/* Sign Up Form Panel */}
        <div className="auth-form-container auth-sign-up">
          <form onSubmit={handleSignUpSubmit}>
            <h1>Create Account</h1>
            
            <div className="auth-social-icons">
              <a
                href="#google"
                onClick={(e) => { e.preventDefault(); handleSocialClick('Google'); }}
                title="Sign up with Google"
              >
                <svg className="size-4 fill-current" viewBox="0 0 24 24">
                  <path d="M12.48 10.92v3.28h7.84c-.24 1.84-.853 3.187-1.787 4.133-1.147 1.147-2.933 2.4-6.053 2.4-4.827 0-8.6-3.893-8.6-8.72s3.773-8.72 8.6-8.72c2.6 0 4.507 1.027 5.907 2.347l2.307-2.307C18.747 1.44 16.133 0 12.48 0 5.867 0 .307 5.387.307 12s5.56 12 12.173 12c3.573 0 6.267-1.173 8.373-3.36 2.16-2.16 2.84-5.213 2.84-7.667 0-.76-.053-1.467-.173-2.053H12.48z" />
                </svg>
              </a>
              <a
                href="#facebook"
                onClick={(e) => { e.preventDefault(); handleSocialClick('Facebook'); }}
                title="Sign up with Facebook"
              >
                <svg className="size-4 fill-current" viewBox="0 0 24 24">
                  <path d="M24 12.073c0-6.627-5.373-12-12-12s-12 5.373-12 12c0 5.99 4.388 10.954 10.125 11.854v-8.385H7.078v-3.47h3.047V9.43c0-3.007 1.792-4.669 4.533-4.669 1.312 0 2.686.235 2.686.235v2.953H15.83c-1.491 0-1.956.925-1.956 1.874v2.25h3.328l-.532 3.47h-2.796v8.385C19.612 23.027 24 18.062 24 12.073z" />
                </svg>
              </a>
              <a
                href="#github"
                onClick={(e) => { e.preventDefault(); handleSocialClick('GitHub'); }}
                title="Sign up with GitHub"
              >
                <svg className="size-4 fill-current" viewBox="0 0 24 24">
                  <path d="M12 0C5.37 0 0 5.37 0 12c0 5.31 3.435 9.795 8.205 11.385.6.105.825-.255.825-.57 0-.285-.015-1.23-.015-2.235-3.015.555-3.795-.735-4.035-1.41-.135-.345-.72-1.41-1.23-1.695-.42-.225-1.02-.78-.015-.795.945-.015 1.62.87 1.845 1.23 1.08 1.815 2.805 1.305 3.495.99.105-.78.42-1.305.765-1.605-2.67-.3-5.46-1.335-5.46-5.925 0-1.305.465-2.385 1.23-3.225-.12-.3-.54-1.53.12-3.18 0 0 1.005-.315 3.3 1.23.96-.27 1.98-.405 3-.405s2.04.135 3 .405c2.295-1.56 3.3-1.23 3.3-1.23.66 1.65.24 2.88.12 3.18.765.84 1.23 1.905 1.23 3.225 0 4.605-2.805 5.625-5.475 5.925.435.375.81 1.095.81 2.22 0 1.605-.015 2.895-.015 3.3 0 .315.225.69.825.57A12.02 12.02 0 0024 12c0-6.63-5.37-12-12-12z" />
                </svg>
              </a>
              <a
                href="#linkedin"
                onClick={(e) => { e.preventDefault(); handleSocialClick('LinkedIn'); }}
                title="Sign up with LinkedIn"
              >
                <svg className="size-4 fill-current" viewBox="0 0 24 24">
                  <path d="M19 0h-14c-2.761 0-5 2.239-5 5v14c0 2.761 2.239 5 5 5h14c2.762 0 5-2.239 5-5v-14c0-2.761-2.238-5-5-5zm-11 19h-3v-11h3v11zm-1.5-12.268c-.966 0-1.75-.79-1.75-1.764s.784-1.764 1.75-1.764 1.75.79 1.75 1.764-.783 1.764-1.75 1.764zm13.5 12.268h-3v-5.604c0-3.368-4-3.113-4 0v5.604h-3v-11h3v1.765c1.396-2.586 7-2.777 7 2.476v6.759z" />
                </svg>
              </a>
            </div>

            <span className="auth-subtext">or use your email for registration</span>

            <input
              type="text"
              placeholder="Name"
              value={signUpName}
              maxLength={150}
              onChange={(e) => setSignUpName(e.target.value)}
              required
              disabled={isLoading}
            />
            <input
              type="email"
              placeholder="Email"
              value={signUpEmail}
              maxLength={150}
              onChange={(e) => setSignUpEmail(e.target.value)}
              required
              disabled={isLoading}
            />
            <input
              type="password"
              placeholder="Password"
              value={signUpPassword}
              minLength={8}
              maxLength={100}
              onChange={(e) => setSignUpPassword(e.target.value)}
              required
              disabled={isLoading}
            />

            {errorMessage && isActive && (
              <p className="text-[11px] text-red-500 font-medium my-1 max-w-[280px]">
                {errorMessage}
              </p>
            )}

            <button type="submit" className="auth-btn-main flex items-center justify-center gap-2" disabled={isLoading}>
              {isLoading && <Loader2 className="size-3.5 animate-spin text-white" />}
              <span className="text-white font-extrabold tracking-wider">{isLoading ? 'Processing...' : 'Sign Up'}</span>
            </button>

            {/* Mobile-only toggle fallback */}
            <div className="sm:hidden mt-4 text-xs text-muted-foreground">
              Đã có tài khoản?{' '}
              <button
                type="button"
                onClick={handleToggleSignIn}
                className="font-bold text-primary hover:underline"
              >
                Sign In
              </button>
            </div>
          </form>
        </div>

        {/* Sign In Form Panel */}
        <div className="auth-form-container auth-sign-in">
          <form onSubmit={handleSignInSubmit}>
            <h1>Sign In</h1>

            <div className="auth-social-icons">
              <a
                href="#google"
                onClick={(e) => { e.preventDefault(); handleSocialClick('Google'); }}
                title="Sign in with Google"
              >
                <svg className="size-4 fill-current" viewBox="0 0 24 24">
                  <path d="M12.48 10.92v3.28h7.84c-.24 1.84-.853 3.187-1.787 4.133-1.147 1.147-2.933 2.4-6.053 2.4-4.827 0-8.6-3.893-8.6-8.72s3.773-8.72 8.6-8.72c2.6 0 4.507 1.027 5.907 2.347l2.307-2.307C18.747 1.44 16.133 0 12.48 0 5.867 0 .307 5.387.307 12s5.56 12 12.173 12c3.573 0 6.267-1.173 8.373-3.36 2.16-2.16 2.84-5.213 2.84-7.667 0-.76-.053-1.467-.173-2.053H12.48z" />
                </svg>
              </a>
              <a
                href="#facebook"
                onClick={(e) => { e.preventDefault(); handleSocialClick('Facebook'); }}
                title="Sign in with Facebook"
              >
                <svg className="size-4 fill-current" viewBox="0 0 24 24">
                  <path d="M24 12.073c0-6.627-5.373-12-12-12s-12 5.373-12 12c0 5.99 4.388 10.954 10.125 11.854v-8.385H7.078v-3.47h3.047V9.43c0-3.007 1.792-4.669 4.533-4.669 1.312 0 2.686.235 2.686.235v2.953H15.83c-1.491 0-1.956.925-1.956 1.874v2.25h3.328l-.532 3.47h-2.796v8.385C19.612 23.027 24 18.062 24 12.073z" />
                </svg>
              </a>
              <a
                href="#github"
                onClick={(e) => { e.preventDefault(); handleSocialClick('GitHub'); }}
                title="Sign in with GitHub"
              >
                <svg className="size-4 fill-current" viewBox="0 0 24 24">
                  <path d="M12 0C5.37 0 0 5.37 0 12c0 5.31 3.435 9.795 8.205 11.385.6.105.825-.255.825-.57 0-.285-.015-1.23-.015-2.235-3.015.555-3.795-.735-4.035-1.41-.135-.345-.72-1.41-1.23-1.695-.42-.225-1.02-.78-.015-.795.945-.015 1.62.87 1.845 1.23 1.08 1.815 2.805 1.305 3.495.99.105-.78.42-1.305.765-1.605-2.67-.3-5.46-1.335-5.46-5.925 0-1.305.465-2.385 1.23-3.225-.12-.3-.54-1.53.12-3.18 0 0 1.005-.315 3.3 1.23.96-.27 1.98-.405 3-.405s2.04.135 3 .405c2.295-1.56 3.3-1.23 3.3-1.23.66 1.65.24 2.88.12 3.18.765.84 1.23 1.905 1.23 3.225 0 4.605-2.805 5.625-5.475 5.925.435.375.81 1.095.81 2.22 0 1.605-.015 2.895-.015 3.3 0 .315.225.69.825.57A12.02 12.02 0 0024 12c0-6.63-5.37-12-12-12z" />
                </svg>
              </a>
              <a
                href="#linkedin"
                onClick={(e) => { e.preventDefault(); handleSocialClick('LinkedIn'); }}
                title="Sign in with LinkedIn"
              >
                <svg className="size-4 fill-current" viewBox="0 0 24 24">
                  <path d="M19 0h-14c-2.761 0-5 2.239-5 5v14c0 2.761 2.239 5 5 5h14c2.762 0 5-2.239 5-5v-14c0-2.761-2.238-5-5-5zm-11 19h-3v-11h3v11zm-1.5-12.268c-.966 0-1.75-.79-1.75-1.764s.784-1.764 1.75-1.764 1.75.79 1.75 1.764-.783 1.764-1.75 1.764zm13.5 12.268h-3v-5.604c0-3.368-4-3.113-4 0v5.604h-3v-11h3v1.765c1.396-2.586 7-2.777 7 2.476v6.759z" />
                </svg>
              </a>
            </div>

            <span className="auth-subtext">or use your email password</span>

            <input
              type="text"
              placeholder="Email"
              value={signInEmail}
              onChange={(e) => setSignInEmail(e.target.value)}
              required
              disabled={isLoading}
              autoComplete="username"
            />
            <input
              type="password"
              placeholder="Password"
              value={signInPassword}
              onChange={(e) => setSignInPassword(e.target.value)}
              required
              disabled={isLoading}
              autoComplete="current-password"
            />

            <a href="#forgot" className="auth-forgot-link" onClick={handleForgotPassword}>
              Forgot Your Password?
            </a>

            {errorMessage && !isActive && (
              <p className="text-[11px] text-red-500 font-medium my-1 max-w-[280px]">
                {errorMessage}
              </p>
            )}

            <button type="submit" className="auth-btn-main flex items-center justify-center gap-2" disabled={isLoading}>
              {isLoading && <Loader2 className="size-3.5 animate-spin text-white" />}
              <span className="text-white font-extrabold tracking-wider">{isLoading ? 'Signing In...' : 'Sign In'}</span>
            </button>

            {/* Mobile-only toggle fallback */}
            <div className="sm:hidden mt-4 text-xs text-muted-foreground">
              Chưa có tài khoản?{' '}
              <button
                type="button"
                onClick={handleToggleSignUp}
                className="font-bold text-primary hover:underline"
              >
                Sign Up
              </button>
            </div>
          </form>
        </div>

        {/* Sliding Gradient Overlay Panel */}
        <div className="auth-toggle-container">
          <div className="auth-toggle">
            {/* Left toggle panel (visible when Sign Up is active) */}
            <div className="auth-toggle-panel auth-toggle-left">
              <h1>Welcome Back!</h1>
              <p>Enter your personal details to use all of site features</p>
              <button
                type="button"
                className="auth-btn-hidden"
                id="login"
                onClick={handleToggleSignIn}
              >
                Sign In
              </button>
            </div>

            {/* Right toggle panel (visible when Sign In is active) */}
            <div className="auth-toggle-panel auth-toggle-right">
              <h1>Hello, Friend!</h1>
              <p>Register with your personal details to use all of site features</p>
              <button
                type="button"
                className="auth-btn-hidden"
                id="register"
                onClick={handleToggleSignUp}
              >
                Sign Up
              </button>
            </div>
          </div>
        </div>
      </div>
    </div>
  );
}

export default ModernAuthSlider;
