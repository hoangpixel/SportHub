import { useState } from 'react';
import { Link, useNavigate, useLocation } from 'react-router-dom';
import { Eye, EyeOff, Loader2 } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { authService } from '@/services/authService';
import { showToast, showErrorAlert } from '@/services/toast';

export default function UserLoginPage() {
  const navigate = useNavigate();
  const location = useLocation();
  const [showPassword, setShowPassword] = useState(false);
  const [usernameOrEmail, setUsernameOrEmail] = useState('');
  const [password, setPassword] = useState('');
  const [isLoading, setIsLoading] = useState(false);
  const [errorMessage, setErrorMessage] = useState('');

  const handleSubmit = async (e) => {
    e.preventDefault();
    setErrorMessage('');

    if (!usernameOrEmail.trim() || !password) {
      setErrorMessage('Vui lòng điền đầy đủ tài khoản và mật khẩu.');
      return;
    }

    try {
      setIsLoading(true);
      const res = await authService.login({
        usernameOrEmail: usernameOrEmail.trim(),
        password,
      });

      showToast('Đăng nhập thành công!', 'success');

      // Check if user has redirect from protected route state
      const fromPath = location.state?.from?.pathname;
      if (fromPath) {
        navigate(fromPath, { replace: true });
        return;
      }

      // Check role redirection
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
      console.error('Login error:', error);
      const message =
        error.response?.data?.message ||
        error.response?.data?.title ||
        'Tên đăng nhập hoặc mật khẩu không chính xác.';
      setErrorMessage(message);
      showErrorAlert('Đăng nhập thất bại', message);
    } finally {
      setIsLoading(false);
    }
  };

  return (
    <div className="min-h-screen bg-[#f8fafc] dark:bg-[#0f1115] flex items-center justify-center p-4 sm:p-6 lg:p-8">
      <div className="w-full max-w-4xl bg-card rounded-2xl border border-border shadow-xl overflow-hidden grid md:grid-cols-2">
        {/* Left Hero Card */}
        <div className="relative bg-gradient-to-br from-primary via-primary/90 to-blue-700 p-8 text-primary-foreground flex flex-col justify-between overflow-hidden">
          <div className="absolute inset-0 pitch-stripes opacity-25 pointer-events-none" />
          <div className="relative z-10">
            <Link to="/" className="inline-flex items-center gap-2 font-bold text-xl text-white mb-8">
              <img src="/cr72.png" alt="SportHub" className="size-8 object-contain" />
              SportHub
            </Link>
            <h1 className="text-3xl font-extrabold tracking-tight sm:text-4xl leading-tight mb-4">
              Trở lại sân chơi của bạn.
            </h1>
            <p className="text-sm opacity-90 leading-relaxed max-w-sm">
              Thể thao kết nối những người tuyệt vời. Cùng SportHub, mỗi trận đấu là một câu chuyện mới.
            </p>
          </div>

          <div className="relative z-10 mt-12 pt-6 border-t border-white/20 flex items-center justify-between text-xs">
            <div className="bg-white/10 backdrop-blur rounded-lg px-3 py-2 border border-white/20">
              <span className="font-semibold block text-white">Better Players</span>
              <span className="text-white/80">A Healthier You</span>
            </div>
            <div className="flex gap-2 text-[10px] font-mono tracking-widest text-white/80 uppercase">
              <span>SÂN TỐT</span> • <span>CỘNG ĐỒNG THẬT</span>
            </div>
          </div>
        </div>

        {/* Right Form Card */}
        <div className="p-8 sm:p-10 flex flex-col justify-center">
          <div className="mb-6">
            <h2 className="text-2xl font-bold tracking-tight text-foreground">Chào mừng trở lại</h2>
            <p className="text-xs text-muted-foreground mt-1">
              Đăng nhập để tiếp tục hành trình thể thao cùng SportHub.
            </p>
          </div>

          {errorMessage && (
            <div className="mb-4 p-3 rounded-lg bg-destructive/10 border border-destructive/20 text-destructive text-xs font-medium">
              {errorMessage}
            </div>
          )}

          <form onSubmit={handleSubmit} className="space-y-4">
            <div className="space-y-1.5">
              <Label htmlFor="usernameOrEmail" className="text-xs font-semibold">
                Email hoặc Tên đăng nhập
              </Label>
              <div className="relative">
                <Input
                  id="usernameOrEmail"
                  type="text"
                  placeholder="admin@sporthub.vn hoặc username"
                  className="bg-background text-sm"
                  value={usernameOrEmail}
                  onChange={(e) => setUsernameOrEmail(e.target.value)}
                  required
                  disabled={isLoading}
                  autoComplete="username"
                />
              </div>
            </div>

            <div className="space-y-1.5">
              <div className="flex items-center justify-between">
                <Label htmlFor="password" className="text-xs font-semibold">Mật khẩu</Label>
                <a
                  href="#"
                  onClick={(e) => {
                    e.preventDefault();
                    showToast('Vui lòng liên hệ ban quản trị để khôi phục mật khẩu!', 'info');
                  }}
                  className="text-xs text-primary font-medium hover:underline"
                >
                  Quên mật khẩu?
                </a>
              </div>
              <div className="relative">
                <Input
                  id="password"
                  type={showPassword ? 'text' : 'password'}
                  placeholder="Nhập mật khẩu"
                  className="bg-background text-sm pr-9"
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                  required
                  disabled={isLoading}
                  autoComplete="current-password"
                />
                <button
                  type="button"
                  onClick={() => setShowPassword(!showPassword)}
                  className="absolute right-3 top-1/2 -translate-y-1/2 text-muted-foreground hover:text-foreground"
                  disabled={isLoading}
                >
                  {showPassword ? <EyeOff className="size-4" /> : <Eye className="size-4" />}
                </button>
              </div>
            </div>

            <Button
              type="submit"
              disabled={isLoading}
              className="w-full font-bold size-10 text-sm shadow-md mt-2 flex items-center justify-center gap-2"
            >
              {isLoading && <Loader2 className="size-4 animate-spin" />}
              {isLoading ? 'Đang đăng nhập...' : 'Đăng nhập'}
            </Button>
          </form>

          <p className="mt-6 text-center text-xs text-muted-foreground">
            Chưa có tài khoản?{' '}
            <Link to="/register" className="font-bold text-primary hover:underline">
              Đăng ký
            </Link>
          </p>
        </div>
      </div>
    </div>
  );
}