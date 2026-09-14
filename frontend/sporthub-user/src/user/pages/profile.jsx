import { useState } from 'react';
import { Link, useLocation } from 'react-router-dom';
import { User, KeyRound, CalendarDays, Users, LogOut, Camera, Save, X } from 'lucide-react';
import { Card, CardContent } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { users } from '@/services/mock-data';
import { cn } from '@/services/utils';

export function ProfileSidebar({ activeTab }) {
  return (
    <div className="flex flex-col gap-1 w-full md:w-64 shrink-0">
      <Link
        to="/profile"
        className={cn(
          'flex items-center gap-3 rounded-xl px-4 py-3 text-sm font-semibold transition-colors',
          activeTab === 'profile'
            ? 'bg-primary/10 text-primary'
            : 'text-muted-foreground hover:bg-muted hover:text-foreground'
        )}
      >
        <User className="size-4" />
        Hồ sơ cá nhân
      </Link>
      <Link
        to="/change-password"
        className={cn(
          'flex items-center gap-3 rounded-xl px-4 py-3 text-sm font-semibold transition-colors',
          activeTab === 'password'
            ? 'bg-primary/10 text-primary'
            : 'text-muted-foreground hover:bg-muted hover:text-foreground'
        )}
      >
        <KeyRound className="size-4" />
        Đổi mật khẩu
      </Link>
      <Link
        to="/my-bookings"
        className={cn(
          'flex items-center gap-3 rounded-xl px-4 py-3 text-sm font-semibold transition-colors',
          activeTab === 'bookings'
            ? 'bg-primary/10 text-primary'
            : 'text-muted-foreground hover:bg-muted hover:text-foreground'
        )}
      >
        <CalendarDays className="size-4" />
        Lịch đặt của tôi
      </Link>
      <Link
        to="/my-teams"
        className={cn(
          'flex items-center gap-3 rounded-xl px-4 py-3 text-sm font-semibold transition-colors',
          activeTab === 'teams'
            ? 'bg-primary/10 text-primary'
            : 'text-muted-foreground hover:bg-muted hover:text-foreground'
        )}
      >
        <Users className="size-4" />
        Đội của tôi
      </Link>
      <Link
        to="/login"
        className="flex items-center gap-3 rounded-xl px-4 py-3 text-sm font-semibold text-destructive hover:bg-destructive/10 transition-colors mt-4"
      >
        <LogOut className="size-4" />
        Đăng xuất
      </Link>
    </div>
  );
}

export default function UserProfilePage() {
  const currentUser = users.find((u) => u.roles.includes('customer')) || {
    fullName: 'Minh Huy',
    email: 'minhhuy@email.com',
    phone: '0901234567',
    gender: 'Nam',
    dob: '15/08/1995',
    address: '123 Đường Nguyễn Văn Cừ',
    city: 'Hà Nội',
  };

  const [form, setForm] = useState({
    fullName: currentUser.fullName,
    email: currentUser.email,
    phone: currentUser.phone,
    dob: currentUser.dob,
    gender: currentUser.gender,
    address: currentUser.address,
    city: currentUser.city,
  });

  const handleSave = (e) => {
    e.preventDefault();
    alert('Cập nhật thông tin cá nhân thành công!');
  };

  return (
    <div className="py-8">
      <div className="mx-auto max-w-6xl px-4 sm:px-6 lg:px-8">
        <div className="flex flex-col md:flex-row gap-8">
          <ProfileSidebar activeTab="profile" />

          <div className="flex-1">
            <div className="mb-6">
              <h1 className="text-2xl font-bold tracking-tight text-foreground">Hồ sơ cá nhân</h1>
              <p className="text-xs text-muted-foreground mt-1">
                Cập nhật thông tin cá nhân để hoàn thiện trải nghiệm SportHub.
              </p>
            </div>

            <Card className="rounded-2xl border-border shadow-sm">
              <CardContent className="p-6 sm:p-8">
                {/* User Avatar Header */}
                <div className="flex items-center gap-4 mb-8 pb-6 border-b border-border">
                  <div className="relative">
                    <div className="flex size-20 items-center justify-center rounded-full bg-primary/10 text-2xl font-bold text-primary">
                      MH
                    </div>
                    <button className="absolute bottom-0 right-0 flex size-7 items-center justify-center rounded-full bg-primary text-white shadow-md hover:brightness-110 transition cursor-pointer">
                      <Camera className="size-3.5" />
                    </button>
                  </div>
                  <div>
                    <h3 className="text-lg font-bold">{form.fullName}</h3>
                    <p className="text-xs text-muted-foreground mb-1">{form.email}</p>
                    <span className="inline-block rounded-full bg-primary/10 px-2.5 py-0.5 text-[11px] font-bold text-primary">
                      Thành viên
                    </span>
                  </div>
                </div>

                <form onSubmit={handleSave} className="space-y-4">
                  <div className="grid gap-4 sm:grid-cols-2">
                    <div className="space-y-1.5">
                      <Label className="text-xs font-semibold">Họ và tên</Label>
                      <Input
                        value={form.fullName}
                        onChange={(e) => setForm({ ...form, fullName: e.target.value })}
                        className="bg-background text-sm"
                        required
                      />
                    </div>

                    <div className="space-y-1.5">
                      <Label className="text-xs font-semibold">Email</Label>
                      <Input
                        type="email"
                        value={form.email}
                        disabled
                        className="bg-muted text-sm cursor-not-allowed opacity-75"
                      />
                    </div>

                    <div className="space-y-1.5">
                      <Label className="text-xs font-semibold">Số điện thoại</Label>
                      <Input
                        value={form.phone}
                        onChange={(e) => setForm({ ...form, phone: e.target.value })}
                        className="bg-background text-sm"
                        required
                      />
                    </div>

                    <div className="space-y-1.5">
                      <Label className="text-xs font-semibold">Ngày sinh</Label>
                      <Input
                        type="text"
                        placeholder="15/08/1995"
                        value={form.dob}
                        onChange={(e) => setForm({ ...form, dob: e.target.value })}
                        className="bg-background text-sm"
                      />
                    </div>

                    <div className="space-y-1.5">
                      <Label className="text-xs font-semibold">Giới tính</Label>
                      <Select value={form.gender} onValueChange={(val) => setForm({ ...form, gender: val })}>
                        <SelectTrigger className="bg-background text-sm">
                          <SelectValue />
                        </SelectTrigger>
                        <SelectContent>
                          <SelectItem value="Nam">Nam</SelectItem>
                          <SelectItem value="Nữ">Nữ</SelectItem>
                          <SelectItem value="Khác">Khác</SelectItem>
                        </SelectContent>
                      </Select>
                    </div>

                    <div className="space-y-1.5">
                      <Label className="text-xs font-semibold">Thành phố</Label>
                      <Select value={form.city} onValueChange={(val) => setForm({ ...form, city: val })}>
                        <SelectTrigger className="bg-background text-sm">
                          <SelectValue />
                        </SelectTrigger>
                        <SelectContent>
                          <SelectItem value="Hà Nội">Hà Nội</SelectItem>
                          <SelectItem value="TP. Hồ Chí Minh">TP. Hồ Chí Minh</SelectItem>
                          <SelectItem value="Đà Nẵng">Đà Nẵng</SelectItem>
                        </SelectContent>
                      </Select>
                    </div>
                  </div>

                  <div className="space-y-1.5">
                    <Label className="text-xs font-semibold">Địa chỉ</Label>
                    <Input
                      value={form.address}
                      onChange={(e) => setForm({ ...form, address: e.target.value })}
                      className="bg-background text-sm"
                    />
                  </div>

                  <div className="flex items-center gap-3 pt-4">
                    <Button type="submit" className="font-bold px-6">
                      Lưu thay đổi
                    </Button>
                    <Button type="button" variant="outline" className="px-6" onClick={() => window.location.reload()}>
                      Hủy
                    </Button>
                  </div>
                </form>
              </CardContent>
            </Card>
          </div>
        </div>
      </div>
    </div>
  );
}