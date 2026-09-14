import { useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { Eye, EyeOff } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';

export default function UserRegisterPage() {
  const navigate = useNavigate();
  const [showPassword, setShowPassword] = useState(false);
  const [username, setUsername] = useState('');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');

  const handleSubmit = (e) => {
    e.preventDefault();
    alert('Đăng ký tài khoản thành công!');
    navigate('/login');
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

        <form onSubmit={handleSubmit} className="space-y-4">
          <div className="space-y-1.5">
            <Label htmlFor="username" className="text-xs font-semibold">Tên đăng nhập</Label>
            <Input
              id="username"
              type="text"
              placeholder="Ví dụ: minhhuy"
              className="bg-background text-sm"
              value={username}
              onChange={(e) => setUsername(e.target.value)}
              required
            />
          </div>

          <div className="space-y-1.5">
            <Label htmlFor="email" className="text-xs font-semibold">Email</Label>
            <Input
              id="email"
              type="email"
              placeholder="nhap@email.com"
              className="bg-background text-sm"
              value={email}
              onChange={(e) => setEmail(e.target.value)}
              required
            />
          </div>

          <div className="space-y-1.5">
            <Label htmlFor="password" className="text-xs font-semibold">Mật khẩu</Label>
            <div className="relative">
              <Input
                id="password"
                type={showPassword ? 'text' : 'password'}
                placeholder="Tạo mật khẩu"
                className="bg-background text-sm pr-9"
                value={password}
                onChange={(e) => setPassword(e.target.value)}
                required
              />
              <button
                type="button"
                onClick={() => setShowPassword(!showPassword)}
                className="absolute right-3 top-1/2 -translate-y-1/2 text-muted-foreground hover:text-foreground"
              >
                {showPassword ? <EyeOff className="size-4" /> : <Eye className="size-4" />}
              </button>
            </div>
          </div>

          <div className="space-y-1.5">
            <Label htmlFor="confirmPassword" className="text-xs font-semibold">Xác nhận mật khẩu</Label>
            <div className="relative">
              <Input
                id="confirmPassword"
                type={showPassword ? 'text' : 'password'}
                placeholder="Nhập lại mật khẩu"
                className="bg-background text-sm pr-9"
                value={confirmPassword}
                onChange={(e) => setConfirmPassword(e.target.value)}
                required
              />
            </div>
            <p className="text-[11px] text-muted-foreground mt-1">
              Mật khẩu cần có ít nhất 8 ký tự, bao gồm chữ và số.
            </p>
          </div>

          <Button type="submit" className="w-full font-bold size-10 text-sm shadow-md mt-2">
            Tạo tài khoản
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