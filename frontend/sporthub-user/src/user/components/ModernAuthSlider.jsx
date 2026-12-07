import { useState, useEffect } from 'react';
import { Link, useNavigate, useLocation } from 'react-router-dom';
import { ArrowLeft, Loader2 } from 'lucide-react';
import { authService } from '@/services/authService';
import { showToast, showSuccessAlert, showErrorAlert } from '@/services/toast';
import GoogleSignIn from '@/components/auth/GoogleSignIn';
import ForgotPassword from '@/components/auth/ForgotPassword';

function AuthField({ id, label, error, ...inputProps }) {
  return (
    <div className="auth-field">
      <label htmlFor={id}>{label}</label>
      <input
        {...inputProps}
        id={id}
        required
        aria-invalid={Boolean(error)}
        aria-describedby={error ? `${id}-error` : undefined}
      />
      {error && (
        <p id={`${id}-error`} className="auth-field-error" role="alert">
          {error}
        </p>
      )}
    </div>
  );
}

export function ModernAuthSlider({ initialSignUp = false }) {
  const navigate = useNavigate();
  const location = useLocation();

  const [isActive, setIsActive] = useState(() => {
    if (typeof window !== "undefined") {
      return window.location.pathname.includes("register");
    }
    return initialSignUp;
  });

  // Sign In form fields
  const [signInEmail, setSignInEmail] = useState("");
  const [signInPassword, setSignInPassword] = useState("");

  // Sign Up form fields
  const [signUpName, setSignUpName] = useState("");
  const [signUpUsername, setSignUpUsername] = useState("");
  const [signUpEmail, setSignUpEmail] = useState("");
  const [signUpPassword, setSignUpPassword] = useState("");
  const [signUpConfirmPassword, setSignUpConfirmPassword] = useState("");

  const [isLoading, setIsLoading] = useState(false);
  const [forgotPassword, setForgotPassword] = useState(false);
  const [errorMessage, setErrorMessage] = useState("");
  const [signUpErrors, setSignUpErrors] = useState({});

  useEffect(() => {
    setIsActive(initialSignUp);
  }, [initialSignUp]);

  useEffect(() => {
    const handlePopState = () => {
      setIsActive(window.location.pathname.includes("register"));
    };
    window.addEventListener("popstate", handlePopState);
    return () => window.removeEventListener("popstate", handlePopState);
  }, []);

  // Handle Switch to Sign Up (Smooth in-place slide without unmounting)
  const handleToggleSignUp = () => {
    if (isLoading) return;
    setIsActive(true);
    setErrorMessage("");
    setSignUpErrors({});
    if (window.location.pathname !== "/register") {
      window.history.replaceState(null, "", "/register");
    }
  };

  // Handle Switch to Sign In (Smooth in-place slide without unmounting)
  const handleToggleSignIn = () => {
    if (isLoading) return;
    setIsActive(false);
    setErrorMessage("");
    setSignUpErrors({});
    if (window.location.pathname !== "/login") {
      window.history.replaceState(null, "", "/login");
    }
  };

  const completeSignIn = (res) => {
    showToast("Đăng nhập thành công!", "success");
    const fromPath = location.state?.from?.pathname;
    if (fromPath?.startsWith("/") && !fromPath.startsWith("//")) {
      navigate(fromPath, { replace: true });
      return;
    }
    const roles = (res.roles || []).map((role) => role.toUpperCase());
    navigate(
      roles.some((role) =>
        ["ADMIN", "ROLE_ADMIN", "OWNER", "ROLE_OWNER", "STAFF", "ROLE_STAFF"].includes(role)
      )
        ? "/admin"
        : "/",
      { replace: true }
    );
  };

  // Handle Sign In Submit
  const handleSignInSubmit = async (e) => {
    e.preventDefault();
    setErrorMessage("");

    if (!signInEmail.trim() || !signInPassword) {
      const msg = "Vui lòng nhập đầy đủ tài khoản/email và mật khẩu.";
      setErrorMessage(msg);
      showToast(msg, "warning");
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
      console.error("Sign In error:", { status: error.response?.status, code: error.code });
      const msg =
        error.response?.data?.message ||
        error.response?.data?.title ||
        "Tên đăng nhập hoặc mật khẩu không chính xác.";
      setErrorMessage(msg);
      showErrorAlert("Đăng nhập thất bại", msg);
    } finally {
      setIsLoading(false);
    }
  };

  // Handle Sign Up Submit
  const handleSignUpSubmit = async (e) => {
    e.preventDefault();
    setErrorMessage("");
    const username = signUpUsername.trim();
    const fullName = signUpName.trim();
    const email = signUpEmail.trim().toLowerCase();
    const errors = {};
    if (!fullName) errors.fullName = "Vui lòng nhập họ tên.";
    if (!username) errors.username = "Vui lòng nhập tên đăng nhập.";
    else if (username.length < 4 || username.length > 50)
      errors.username = "Tên đăng nhập phải từ 4 đến 50 ký tự.";
    else if (!/^[A-Za-z0-9]+$/.test(username))
      errors.username = "Tên đăng nhập chỉ gồm chữ cái không dấu và số.";
    if (!email) errors.email = "Vui lòng nhập email.";
    else if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email)) errors.email = "Email không đúng định dạng.";
    if (!signUpPassword) errors.password = "Vui lòng nhập mật khẩu.";
    else if (signUpPassword.length < 8 || signUpPassword.length > 100)
      errors.password = "Mật khẩu phải từ 8 đến 100 ký tự.";
    if (!signUpConfirmPassword) errors.confirmPassword = "Vui lòng xác nhận mật khẩu.";
    else if (signUpPassword !== signUpConfirmPassword)
      errors.confirmPassword = "Mật khẩu xác nhận không khớp.";
    if (Object.keys(errors).length) {
      setSignUpErrors(errors);
      const msg = "Vui lòng kiểm tra lại thông tin đăng ký.";
      setErrorMessage(msg);
      showToast(msg, "warning");
      return;
    }

    try {
      setIsLoading(true);
      await authService.register({
        username,
        email,
        fullName,
        password: signUpPassword,
      });

      await showSuccessAlert(
        "Đăng ký thành công!",
        "Tài khoản của bạn đã được khởi tạo thành công. Hãy đăng nhập ngay!"
      );

      // Pre-fill Sign In form with registered email
      setSignInEmail(username || email);
      setSignInPassword("");
      handleToggleSignIn();
    } catch (error) {
      console.error("Sign Up error:", { status: error.response?.status, code: error.code });
      const serverMessage =
        error.response?.data?.message ||
        error.response?.data?.title ||
        "Đăng ký tài khoản không thành công. Vui lòng thử lại.";
      const lowerMessage = String(serverMessage).toLowerCase();
      const errorCode = String(error.response?.data?.code || "").toLowerCase();
      const msg =
        (error.response?.status === 409 || errorCode.includes("conflict")) &&
        (lowerMessage.includes("email") || errorCode.includes("email"))
          ? "Email này đã được sử dụng."
          : (error.response?.status === 409 || errorCode.includes("conflict")) &&
              (lowerMessage.includes("user") ||
                lowerMessage.includes("username") ||
                errorCode.includes("user"))
            ? "Tên đăng nhập này đã được sử dụng."
            : serverMessage;
      setErrorMessage(msg);
      showErrorAlert("Đăng ký thất bại", msg);
    } finally {
      setIsLoading(false);
    }
  };

  const handleForgotPassword = (e) => {
    e.preventDefault();
    if (!isLoading) {
      setSignInPassword("");
      setForgotPassword(true);
    }
  };

  if (forgotPassword)
    return <ForgotPassword initialEmail={signInEmail} onBack={() => setForgotPassword(false)} />;

  return (
    <div className="auth-page-wrapper">
      {/* Return to Home & SportHub Brand */}
      <div className="auth-topbar mb-4 flex items-center justify-between px-2">
        <Link
          to="/"
          className="inline-flex items-center gap-2 text-xs font-bold text-muted-foreground hover:text-foreground transition-colors group"
        >
          <span className="flex size-7 items-center justify-center rounded-full bg-card border border-border shadow-2xs group-hover:border-primary/50 transition-colors">
            <ArrowLeft className="size-3.5 text-success" />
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
            SPORT<span className="text-success font-black">HUB</span>
          </span>
        </Link>
      </div>

      {/* Main Sliding Container */}
      <div className={`auth-container ${isActive ? "active" : ""}`} id="container">
        {/* Sign Up Form Panel */}
        <div className="auth-form-container auth-sign-up" inert={!isActive}>
          <form onSubmit={handleSignUpSubmit} noValidate aria-busy={isLoading}>
            <h1>Tạo tài khoản</h1>
            {isActive && (
              <GoogleSignIn onSuccess={completeSignIn} onBusyChange={setIsLoading} disabled={isLoading} />
            )}

            <span className="auth-subtext">Hoặc đăng ký bằng email</span>

            <div className="auth-fields">
              <AuthField
                id="register-full-name"
                label="Họ tên"
                type="text"
                placeholder="Nhập họ và tên"
                value={signUpName}
                error={signUpErrors.fullName}
                maxLength={150}
                autoComplete="name"
                disabled={isLoading}
                onChange={(event) => {
                  setSignUpName(event.target.value);
                  setSignUpErrors((previous) => ({ ...previous, fullName: undefined }));
                }}
              />
              <AuthField
                id="register-username"
                label="Tên đăng nhập"
                type="text"
                placeholder="Ví dụ: test01"
                value={signUpUsername}
                error={signUpErrors.username}
                maxLength={50}
                autoComplete="username"
                disabled={isLoading}
                onChange={(event) => {
                  setSignUpUsername(event.target.value);
                  setSignUpErrors((previous) => ({ ...previous, username: undefined }));
                }}
              />
              <AuthField
                id="register-email"
                label="Email đăng ký"
                type="email"
                placeholder="Nhập địa chỉ email"
                value={signUpEmail}
                error={signUpErrors.email}
                maxLength={150}
                autoComplete="email"
                disabled={isLoading}
                onChange={(event) => {
                  setSignUpEmail(event.target.value);
                  setSignUpErrors((previous) => ({ ...previous, email: undefined }));
                }}
              />
              <AuthField
                id="register-password"
                label="Mật khẩu đăng ký"
                type="password"
                placeholder="Nhập mật khẩu"
                value={signUpPassword}
                error={signUpErrors.password}
                maxLength={100}
                autoComplete="new-password"
                disabled={isLoading}
                onChange={(event) => {
                  setSignUpPassword(event.target.value);
                  setSignUpErrors((previous) => ({ ...previous, password: undefined }));
                }}
              />
              <AuthField
                id="register-confirm-password"
                label="Xác nhận mật khẩu"
                type="password"
                placeholder="Nhập lại mật khẩu"
                value={signUpConfirmPassword}
                error={signUpErrors.confirmPassword}
                maxLength={100}
                autoComplete="new-password"
                disabled={isLoading}
                onChange={(event) => {
                  setSignUpConfirmPassword(event.target.value);
                  setSignUpErrors((previous) => ({ ...previous, confirmPassword: undefined }));
                }}
              />
            </div>

            {errorMessage && isActive && (
              <p className="text-[11px] text-destructive font-medium my-1 max-w-[280px]">{errorMessage}</p>
            )}

            <button
              type="submit"
              className="auth-btn-main flex items-center justify-center gap-2"
              disabled={isLoading}
            >
              {isLoading && <Loader2 className="size-3.5 animate-spin" />}
              <span className="font-extrabold tracking-wider">
                {isLoading ? "Đang tạo tài khoản…" : "Đăng ký"}
              </span>
            </button>

            {/* Mobile-only toggle fallback */}
            <div className="min-[641px]:hidden mt-4 text-xs text-muted-foreground">
              Đã có tài khoản?{" "}
              <button
                type="button"
                onClick={handleToggleSignIn}
                className="font-bold text-success hover:underline"
              >
                Đăng nhập
              </button>
            </div>
          </form>
        </div>

        {/* Sign In Form Panel */}
        <div className="auth-form-container auth-sign-in" inert={isActive}>
          <form onSubmit={handleSignInSubmit} aria-busy={isLoading}>
            <h1>Đăng nhập</h1>
            {!isActive && (
              <GoogleSignIn onSuccess={completeSignIn} onBusyChange={setIsLoading} disabled={isLoading} />
            )}

            <span className="auth-subtext">Hoặc đăng nhập bằng tài khoản SportHub</span>

            <div className="auth-fields">
              <AuthField
                id="login-identifier"
                label="Tên đăng nhập hoặc email"
                type="text"
                value={signInEmail}
                onChange={(event) => setSignInEmail(event.target.value)}
                disabled={isLoading}
                autoComplete="username"
              />
              <AuthField
                id="login-password"
                label="Mật khẩu"
                type="password"
                value={signInPassword}
                onChange={(event) => setSignInPassword(event.target.value)}
                disabled={isLoading}
                autoComplete="current-password"
              />
            </div>

            <a href="#forgot" className="auth-forgot-link" onClick={handleForgotPassword}>
              Quên mật khẩu?
            </a>

            {errorMessage && !isActive && (
              <p className="text-[11px] text-destructive font-medium my-1 max-w-[280px]">{errorMessage}</p>
            )}

            <button
              type="submit"
              className="auth-btn-main flex items-center justify-center gap-2"
              disabled={isLoading}
            >
              {isLoading && <Loader2 className="size-3.5 animate-spin" />}
              <span className="font-extrabold tracking-wider">
                {isLoading ? "Đang đăng nhập…" : "Đăng nhập"}
              </span>
            </button>

            {/* Mobile-only toggle fallback */}
            <div className="min-[641px]:hidden mt-4 text-xs text-muted-foreground">
              Chưa có tài khoản?{" "}
              <button
                type="button"
                onClick={handleToggleSignUp}
                className="font-bold text-success hover:underline"
              >
                Đăng ký
              </button>
            </div>
          </form>
        </div>

        {/* Sliding welcome panel */}
        <div className="auth-toggle-container">
          <div className="auth-toggle">
            {/* Left toggle panel (visible when Sign Up is active) */}
            <div className="auth-toggle-panel auth-toggle-left" inert={!isActive}>
              <h2>Chào mừng trở lại!</h2>
              <p>Đăng nhập để tiếp tục sử dụng SportHub.</p>
              <button type="button" className="auth-btn-hidden" id="login" onClick={handleToggleSignIn}>
                Đăng nhập
              </button>
            </div>

            {/* Right toggle panel (visible when Sign In is active) */}
            <div className="auth-toggle-panel auth-toggle-right" inert={isActive}>
              <h2>Chào bạn!</h2>
              <p>Tạo tài khoản để bắt đầu sử dụng SportHub.</p>
              <button type="button" className="auth-btn-hidden" id="register" onClick={handleToggleSignUp}>
                Đăng ký
              </button>
            </div>
          </div>
        </div>
      </div>
    </div>
  );
}

export default ModernAuthSlider;
