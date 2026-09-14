import { useState } from 'react';
import { ShieldCheck, Eye, EyeOff, CheckCircle2 } from 'lucide-react';
import { Card, CardContent } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { ProfileSidebar } from './profile';

export default function UserChangePasswordPage() {
  const [showPassword, setShowPassword] = useState(false);
  const [currentPassword, setCurrentPassword] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');

  const handleSubmit = (e) => {
    e.preventDefault();
    if (newPassword !== confirmPassword) {
      alert('Mật khẩu xác nhận chưa khớp!');
      return;
    }
    alert('Cập nhật mật khẩu thành công!');
    setCurrentPassword('');
    setNewPassword('');
    setConfirmPassword('');
  };

  return (
    <div className="py-8">
      <div className="mx-auto max-w-6xl px-4 sm:px-6 lg:px-8">
        <div className="flex flex-col md:flex-row gap-8">
          <ProfileSidebar activeTab="password" />

          <div className="flex-1">
            <div className="mb-6">
              <h1 className="text-2xl font-bold tracking-tight text-foreground">Đổi mật khẩu</h1>
              <p className="text-xs text-muted-foreground mt-1">
                Đặt mật khẩu mới để bảo vệ tài khoản của bạn tốt hơn.
              </p>
            </div>

            <div className="grid gap-6 lg:grid-cols-3">
              <Card className="lg:col-span-2 rounded-2xl border-border shadow-sm">
                <CardContent className="p-6 sm:p-8">
                  <form onSubmit={handleSubmit} className="space-y-4">
                    <div className="space-y-1.5">
                      <Label className="text-xs font-semibold">Mật khẩu hiện tại</Label>
                      <div className="relative">
                        <Input
                          type={showPassword ? 'text' : 'password'}
                          placeholder="Nhập mật khẩu hiện tại"
                          className="bg-background text-sm pr-9"
                          value={currentPassword}
                          onChange={(e) => setCurrentPassword(e.target.value)}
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
                      <Label className="text-xs font-semibold">Mật khẩu mới</Label>
                      <div className="relative">
                        <Input
                          type={showPassword ? 'text' : 'password'}
                          placeholder="Nhập mật khẩu mới"
                          className="bg-background text-sm pr-9"
                          value={newPassword}
                          onChange={(e) => setNewPassword(e.target.value)}
                          required
                        />
                      </div>
                    </div>

                    <div className="space-y-1.5">
                      <Label className="text-xs font-semibold">Xác nhận mật khẩu mới</Label>
                      <div className="relative">
                        <Input
                          type={showPassword ? 'text' : 'password'}
                          placeholder="Nhập lại mật khẩu mới"
                          className="bg-background text-sm pr-9 border-destructive"
                          value={confirmPassword}
                          onChange={(e) => setConfirmPassword(e.target.value)}
                          required
                        />
                      </div>
                      {confirmPassword && confirmPassword !== newPassword && (
                        <p className="text-[11px] text-destructive mt-1 font-semibold">
                          ⚠️ Mật khẩu xác nhận chưa khớp.
                        </p>
                      )}
                    </div>

                    <Button type="submit" className="font-bold px-6 mt-4">
                      Cập nhật mật khẩu
                    </Button>
                  </form>
                </CardContent>
              </Card>

              {/* Account Security Tips Box (matching mockup Trang 04) */}
              <div className="lg:col-span-1">
                <Card className="rounded-2xl border-border bg-card shadow-sm">
                  <CardContent className="p-6">
                    <div className="flex size-12 items-center justify-center rounded-2xl bg-primary/10 text-primary mb-4">
                      <ShieldCheck className="size-6" />
                    </div>
                    <h3 className="font-bold text-base mb-2">Bảo mật tài khoản</h3>
                    <p className="text-xs text-muted-foreground mb-4">
                      Sử dụng mật khẩu mạnh để bảo vệ tài khoản và thông tin cá nhân của bạn.
                    </p>
                    <ul className="space-y-2.5 text-xs">
                      <li className="flex items-center gap-2 text-foreground font-medium">
                        <CheckCircle2 className="size-4 text-emerald-500 shrink-0" />
                        Ít nhất 8 ký tự
                      </li>
                      <li className="flex items-center gap-2 text-foreground font-medium">
                        <CheckCircle2 className="size-4 text-emerald-500 shrink-0" />
                        Bao gồm chữ và số
                      </li>
                      <li className="flex items-center gap-2 text-foreground font-medium">
                        <CheckCircle2 className="size-4 text-emerald-500 shrink-0" />
                        Không sử dụng thông tin cá nhân
                      </li>
                    </ul>
                  </CardContent>
                </Card>
              </div>
            </div>
          </div>
        </div>
      </div>
    </div>
  );
}