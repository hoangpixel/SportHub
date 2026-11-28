import { useState, useEffect } from 'react';
import { Link, useNavigate, useLocation } from 'react-router-dom';
import { ArrowLeft, Loader2 } from 'lucide-react';
import { authService } from '@/services/authService';
import { showToast, showSuccessAlert, showErrorAlert } from '@/services/toast';
import GoogleSignIn from '@/components/auth/GoogleSignIn';
import ForgotPassword from '@/components/auth/ForgotPassword';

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
  const [forgotPassword, setForgotPassword] = useState(false);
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
    if (isLoading) return;
    setIsActive(true);
    setErrorMessage('');
    if (window.location.pathname !== '/register') {
      window.history.replaceState(null, '', '/register');
    }
  };

  // Handle Switch to Sign In (Smooth in-place slide without unmounting)
  const handleToggleSignIn = () => {
    if (isLoading) return;
    setIsActive(false);
    setErrorMessage('');
    if (window.location.pathname !== '/login') {
      window.history.replaceState(null, '', '/login');
    }
  };

  const completeSignIn = (res) => {
    showToast('Đăng nhập thành công!', 'success');
    const fromPath = location.state?.from?.pathname;
    if (fromPath?.startsWith('/') && !fromPath.startsWith('//')) { navigate(fromPath, { replace: true }); return; }
    const roles = (res.roles || []).map(role => role.toUpperCase());
    navigate(roles.some(role => ['ADMIN', 'ROLE_ADMIN', 'OWNER', 'ROLE_OWNER', 'STAFF', 'ROLE_STAFF'].includes(role)) ? '/admin' : '/', { replace: true });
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

      completeSignIn(res);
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

  const handleForgotPassword = (e) => {
    e.preventDefault();
    if (!isLoading) { setSignInPassword(''); setForgotPassword(true); }
  };

  if (forgotPassword) return <ForgotPassword initialEmail={signInEmail} onBack={() => setForgotPassword(false)} />;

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
            {isActive && <GoogleSignIn onSuccess={completeSignIn} onBusyChange={setIsLoading} disabled={isLoading}/>}
            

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
              <p className="text-[11px] text-destructive font-medium my-1 max-w-[280px]">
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
            {!isActive && <GoogleSignIn onSuccess={completeSignIn} onBusyChange={setIsLoading} disabled={isLoading}/>}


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
              <p className="text-[11px] text-destructive font-medium my-1 max-w-[280px]">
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
