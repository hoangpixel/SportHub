import { useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { Eye, EyeOff, Loader2 } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { authService } from '@/services/authService';
import { showSuccessAlert, showErrorAlert } from '@/services/toast';

export default function UserRegisterPage() {
  const navigate = useNavigate();
  const [showPassword, setShowPassword] = useState(false);
  const [showConfirmPassword, setShowConfirmPassword] = useState(false);
  const [username, setUsername] = useState('');
  const [fullName, setFullName] = useState('');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');
  const [isLoading, setIsLoading] = useState(false);
  const [errorMessage, setErrorMessage] = useState('');

  const handleSubmit = async (e) => {
    e.preventDefault();
    setErrorMessage('');

    if (password.length < 6) {
      setErrorMessage('Mật khẩu phải có ít nhất 6 ký tự.');
      return;
    }

    if (password !== confirmPassword) {
      setErrorMessage('Mật khẩu xác nhận không khớp.');
      return;
    }

    try {
      setIsLoading(true);
      await authService.register({
        username: username.trim(),
        email: email.trim(),
        fullName: fullName.trim() || username.trim(),
        password,
      });

      await showSuccessAlert(
        'Đăng ký thành công!',
        'Tài khoản của bạn đã được khởi tạo. Hãy đăng nhập để bắt đầu trải nghiệm SportHub.'
      );

      navigate('/login');
    } catch (error) {
      console.error('Register error:', error);
      const message =
        error.response?.data?.message ||
        error.response?.data?.title ||
        'Đăng ký tài khoản không thành công. Vui lòng thử lại.';
      setErrorMessage(message);
      showErrorAlert('Đăng ký thất bại', message);
    } finally {
      setIsLoading(false);
    }
  };

  return (
    <div className="min-h-screen bg-[#f8fafc] dark:bg-[#0f1115] flex items-center justify-center p-4 sm:p-6 lg:p-8">
      <div className="w-full max-w-md bg-card rounded-2xl border border-border shadow-xl p-8 sm:p-10">
        <div className="text-center mb-6">
          <Link to="/" className="inline-flex items-center gap-2 font-bold text-xl text-foreground mb-4">
            <img src="/cr72.png" alt="SportHub" className="size-8 object-contain dark:hidden" />
            <img src="/cr7-dark.png" alt="SportHub" className="size-8 object-contain hidden dark:block" />
            Sport<span className="text-primary">Hub</span>
          </Link>
          <h2 className="text-2xl font-bold tracking-tight text-foreground">Bắt đầu hành trình thể thao.</h2>
          <p className="text-xs text-muted-foreground mt-1">
            Tạo tài khoản để khám phá, đặt sân và kết nối cùng cộng đồng SportHub.
          </p>
        </div>

        {errorMessage && (
          <div className="mb-4 p-3 rounded-lg bg-destructive/10 border border-destructive/20 text-destructive text-xs font-medium">
            {errorMessage}
          </div>
        )}

        <form onSubmit={handleSubmit} className="space-y-4">
          <div className="space-y-1.5">
            <Label htmlFor="username" className="text-xs font-semibold">Tên đăng nhập *</Label>
            <Input
              id="username"
              type="text"
              placeholder="Ví dụ: minhhuy"
              className="bg-background text-sm"
              value={username}
              onChange={(e) => setUsername(e.target.value)}
              required
              disabled={isLoading}
              autoComplete="username"
            />
          </div>

          <div className="space-y-1.5">
            <Label htmlFor="fullName" className="text-xs font-semibold">Họ và tên</Label>
            <Input
              id="fullName"
              type="text"
              placeholder="Ví dụ: Nguyễn Minh Huy"
              className="bg-background text-sm"
              value={fullName}
              onChange={(e) => setFullName(e.target.value)}
              disabled={isLoading}
              autoComplete="name"
            />
          </div>

          <div className="space-y-1.5">
            <Label htmlFor="email" className="text-xs font-semibold">Email *</Label>
            <Input
              id="email"
              type="email"
              placeholder="nhap@email.com"
              className="bg-background text-sm"
              value={email}
              onChange={(e) => setEmail(e.target.value)}
              required
              disabled={isLoading}
              autoComplete="email"
            />
          </div>

          <div className="space-y-1.5">
            <Label htmlFor="password" className="text-xs font-semibold">Mật khẩu *</Label>
            <div className="relative">
              <Input
                id="password"
                type={showPassword ? 'text' : 'password'}
                placeholder="Tạo mật khẩu (tối thiểu 6 ký tự)"
                className="bg-background text-sm pr-9"
                value={password}
                onChange={(e) => setPassword(e.target.value)}
                required
                disabled={isLoading}
                autoComplete="new-password"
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

          <div className="space-y-1.5">
            <Label htmlFor="confirmPassword" className="text-xs font-semibold">Xác nhận mật khẩu *</Label>
            <div className="relative">
              <Input
                id="confirmPassword"
                type={showConfirmPassword ? 'text' : 'password'}
                placeholder="Nhập lại mật khẩu"
                className="bg-background text-sm pr-9"
                value={confirmPassword}
                onChange={(e) => setConfirmPassword(e.target.value)}
                required
                disabled={isLoading}
                autoComplete="new-password"
              />
              <button
                type="button"
                onClick={() => setShowConfirmPassword(!showConfirmPassword)}
                className="absolute right-3 top-1/2 -translate-y-1/2 text-muted-foreground hover:text-foreground"
                disabled={isLoading}
              >
                {showConfirmPassword ? <EyeOff className="size-4" /> : <Eye className="size-4" />}
              </button>
            </div>
          </div>

          <Button
            type="submit"
            disabled={isLoading}
            className="w-full font-bold size-10 text-sm shadow-md mt-2 flex items-center justify-center gap-2"
          >
            {isLoading && <Loader2 className="size-4 animate-spin" />}
            {isLoading ? 'Đang tạo tài khoản...' : 'Tạo tài khoản'}
          </Button>
        </form>

        <p className="mt-6 text-center text-xs text-muted-foreground">
          Đã có tài khoản?{' '}
          <Link to="/login" className="font-bold text-primary hover:underline">
            Đăng nhập
          </Link>
        </p>
      </div>
    </div>
  );
}