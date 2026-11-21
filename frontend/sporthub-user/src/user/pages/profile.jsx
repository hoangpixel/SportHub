import { useState, useEffect, useRef } from 'react';
import { Link } from 'react-router-dom';
import { User, KeyRound, CalendarDays, Users, LogOut, Camera, Loader2, Swords, Trophy } from 'lucide-react';
import { Card, CardContent } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { userService } from '@/services/userService';
import { authService } from '@/services/authService';
import { showToast, showErrorAlert } from '@/services/toast';
import { cn } from '@/services/utils';
import ProfileRankSummary from '@/user/components/profile-rank-summary';

export function ProfileSidebar({ activeTab }) {
  const handleLogout = () => {
    authService.logout();
  };

  return (
    <nav aria-label="Quản lý tài khoản" className="grid grid-cols-2 gap-1 w-full md:flex md:flex-col md:w-64 shrink-0">
      <Link
        to="/profile"
        aria-current={activeTab === 'profile' ? 'page' : undefined}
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
      {[['matches','/profile/matches','Lịch sử thi đấu',Swords],['seasons','/profile/seasons','Lịch sử mùa giải',Trophy]].map(([key,to,label,Icon])=><Link key={key} to={to} aria-current={activeTab===key?'page':undefined} className={cn('flex items-center gap-3 rounded-xl px-4 py-3 text-sm font-semibold transition-colors focus-visible:outline-2 focus-visible:outline-ring',activeTab===key?'bg-primary/10 text-primary':'text-muted-foreground hover:bg-muted hover:text-foreground')}><Icon className="size-4" aria-hidden="true"/>{label}</Link>)}
      <Link
        to="/change-password"
        aria-current={activeTab === 'password' ? 'page' : undefined}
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
        aria-current={activeTab === 'bookings' ? 'page' : undefined}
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
        aria-current={activeTab === 'teams' ? 'page' : undefined}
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
      <button
        onClick={handleLogout}
        className="flex items-center gap-3 rounded-xl px-4 py-3 text-sm font-semibold text-destructive hover:bg-destructive/10 transition-colors mt-4 text-left cursor-pointer w-full"
      >
        <LogOut className="size-4" />
        Đăng xuất
      </button>
    </nav>
  );
}

export default function UserProfilePage() {
  const fileInputRef = useRef(null);
  const [isLoading, setIsLoading] = useState(true);
  const [isSaving, setIsSaving] = useState(false);

  // Profile data from backend
  const [profile, setProfile] = useState({
    id: null,
    username: '',
    email: '',
    fullName: '',
    phone: '',
    gender: 'Nam',
    dateOfBirth: '',
    address: '',
    city: 'TP. Hồ Chí Minh',
    avatarUrl: '',
    roles: [],
  });

  // Selected new avatar file (pending save)
  const [selectedAvatarFile, setSelectedAvatarFile] = useState(null);
  const [avatarPreviewUrl, setAvatarPreviewUrl] = useState('');

  useEffect(() => {
    fetchProfile();
  }, []);

  const fetchProfile = async () => {
    try {
      setIsLoading(true);
      const data = await userService.getProfile();

      // Format dateOfBirth to YYYY-MM-DD for input type="date"
      let dobFormatted = '';
      if (data.dateOfBirth) {
        const dateObj = new Date(data.dateOfBirth);
        if (!isNaN(dateObj.getTime())) {
          dobFormatted = dateObj.toISOString().split('T')[0];
        }
      }

      setProfile({
        id: data.id,
        username: data.username || '',
        email: data.email || '',
        fullName: data.fullName || '',
        phone: data.phone || '',
        gender: data.gender || 'Nam',
        dateOfBirth: dobFormatted,
        address: data.address || '',
        city: data.city || 'TP. Hồ Chí Minh',
        avatarUrl: data.avatarUrl || '',
        roles: data.roles || [],
      });
      setSelectedAvatarFile(null);
      setAvatarPreviewUrl('');
    } catch (error) {
      console.error('Fetch profile error:', { status: error.response?.status, code: error.code });
      showErrorAlert('Không thể tải thông tin', 'Vui lòng kiểm tra kết nối và thử lại.');
    } finally {
      setIsLoading(false);
    }
  };

  const handleAvatarSelect = (e) => {
    const file = e.target.files?.[0];
    if (!file) return;

    if (!['image/jpeg', 'image/png', 'image/webp'].includes(file.type) || file.size > 5 * 1024 * 1024) {
      showErrorAlert('Ảnh không hợp lệ', 'Chọn ảnh JPG, PNG hoặc WEBP không quá 5MB.');
      return;
    }

    setSelectedAvatarFile(file);
    const preview = URL.createObjectURL(file);
    setAvatarPreviewUrl(preview);
    showToast('Đã chọn ảnh mới. Bấm "Lưu thay đổi" để cập nhật!', 'info');
  };

  const handleResetForm = () => {
    if (avatarPreviewUrl) {
      URL.revokeObjectURL(avatarPreviewUrl);
    }
    fetchProfile();
  };

  const handleSave = async (e) => {
    e.preventDefault();
    try {
      setIsSaving(true);
      let latestAvatarUrl = profile.avatarUrl;

      // 1. Nếu người dùng có chọn avatar mới -> upload trước
      if (selectedAvatarFile) {
        const avatarRes = await userService.updateAvatar(selectedAvatarFile);
        latestAvatarUrl = avatarRes.avatarUrl;
      }

      // 2. Cập nhật các trường thông tin cá nhân
      const updated = await userService.updateProfile({
        fullName: profile.fullName,
        phone: profile.phone,
        gender: profile.gender,
        dateOfBirth: profile.dateOfBirth ? profile.dateOfBirth : null,
        address: profile.address,
        city: profile.city,
        avatarUrl: latestAvatarUrl,
      });

      // Format dateOfBirth
      let dobFormatted = '';
      if (updated.dateOfBirth) {
        const dateObj = new Date(updated.dateOfBirth);
        if (!isNaN(dateObj.getTime())) {
          dobFormatted = dateObj.toISOString().split('T')[0];
        }
      }

      setProfile({
        ...profile,
        fullName: updated.fullName || '',
        phone: updated.phone || '',
        gender: updated.gender || 'Nam',
        dateOfBirth: dobFormatted,
        address: updated.address || '',
        city: updated.city || 'TP. Hồ Chí Minh',
        avatarUrl: updated.avatarUrl || latestAvatarUrl,
      });

      setSelectedAvatarFile(null);
      if (avatarPreviewUrl) {
        URL.revokeObjectURL(avatarPreviewUrl);
        setAvatarPreviewUrl('');
      }

      // Cập nhật thông tin toàn cục để Header navbar tự động đổi tên/avatar
      window.dispatchEvent(new CustomEvent('userProfileUpdated', { detail: updated }));

      // Cập nhật localStorage
      try {
        const storedUser = JSON.parse(localStorage.getItem('user') || '{}');
        localStorage.setItem('user', JSON.stringify({ ...storedUser, ...updated }));
      } catch {}

      showToast('Cập nhật thông tin cá nhân thành công!', 'success');
    } catch (error) {
      console.error('Update profile error:', { status: error.response?.status, code: error.code });
      const msg = error.response?.data?.message || 'Cập nhật thông tin thất bại. Vui lòng thử lại.';
      showErrorAlert('Lỗi cập nhật', msg);
    } finally {
      setIsSaving(false);
    }
  };

  const displayName = profile.fullName || profile.username || 'Thành viên';
  const displayAvatar = avatarPreviewUrl || profile.avatarUrl;
  const roleDisplay = profile.roles?.length ? profile.roles.join(', ') : 'USER';

  return (
    <div className="py-8">
      <div className="mx-auto max-w-6xl px-4 sm:px-6 lg:px-8">
        <div className="flex flex-col md:flex-row gap-8">
          <ProfileSidebar activeTab="profile" />

          <div className="flex-1 min-w-0 space-y-6">
            <div className="mb-6">
              <h1 className="text-2xl font-bold tracking-tight text-foreground">Tài khoản của tôi</h1>
              <p className="text-xs text-muted-foreground mt-1">
                Cập nhật thông tin cá nhân để hoàn thiện trải nghiệm SportHub.
              </p>
            </div>

            <Card className="rounded-2xl border-border shadow-sm">
              <CardContent className="p-6 sm:p-8">
                <h2 className="mb-5 text-xl font-bold">Hồ sơ cá nhân</h2>
                {isLoading ? (
                  <div className="flex flex-col items-center justify-center py-16 text-muted-foreground gap-3">
                    <Loader2 className="size-8 animate-spin text-primary" />
                    <p className="text-sm">Đang tải thông tin cá nhân...</p>
                  </div>
                ) : (
                  <>
                    {/* User Avatar Header */}
                    <div className="mb-8 grid min-w-0 items-center gap-6 border-b border-border pb-6 xl:grid-cols-[minmax(0,1fr)_auto]">
                    <div className="flex min-w-0 items-center gap-4">
                      <div className="relative">
                        {displayAvatar ? (
                          <img
                            src={displayAvatar}
                            alt={displayName}
                            className={cn(
                              "size-20 rounded-full object-cover border-2",
                              selectedAvatarFile ? "border-amber-500 ring-2 ring-amber-500/20" : "border-primary/30"
                            )}
                          />
                        ) : (
                          <div className="flex size-20 items-center justify-center rounded-full bg-primary/10 text-2xl font-bold text-primary">
                            {displayName.charAt(0).toUpperCase()}
                          </div>
                        )}
                        <input
                          type="file"
                          ref={fileInputRef}
                          onChange={handleAvatarSelect}
                          accept="image/jpeg,image/png,image/webp"
                          className="hidden"
                        />
                        <button
                          type="button"
                          onClick={() => fileInputRef.current?.click()}
                          disabled={isSaving}
                          title="Chọn ảnh đại diện mới"
                          aria-label="Chọn ảnh đại diện mới"
                          className="absolute bottom-0 right-0 flex size-7 items-center justify-center rounded-full bg-primary text-primary-foreground shadow-md hover:brightness-110 transition cursor-pointer disabled:opacity-50"
                        >
                          <Camera className="size-3.5" />
                        </button>
                      </div>
                      <div className="min-w-0 break-words [overflow-wrap:anywhere]">
                        <h3 className="text-lg font-bold flex items-center gap-2">
                          {displayName}
                          {selectedAvatarFile && (
                            <span className="text-[10px] font-normal px-2 py-0.5 rounded-full bg-amber-500/10 text-amber-600 dark:text-amber-400 border border-amber-500/20">
                              Ảnh mới chờ lưu
                            </span>
                          )}
                        </h3>
                        <p className="text-xs text-muted-foreground mb-1">@{profile.username} • {profile.email}</p>
                        <span className="inline-block rounded-full bg-primary/10 px-2.5 py-0.5 text-[11px] font-bold text-primary">
                          {roleDisplay}
                        </span>
                      </div>
                    </div>
                    <ProfileRankSummary/>
                    </div>

                    <form onSubmit={handleSave} className="space-y-4">
                      <div className="grid gap-4 sm:grid-cols-2">
                        <div className="space-y-1.5">
                          <Label htmlFor="profile-username" className="text-xs font-semibold">Tên đăng nhập</Label>
                          <Input
                            id="profile-username"
                            value={profile.username}
                            disabled
                            className="bg-muted text-sm cursor-not-allowed opacity-75"
                          />
                        </div>

                        <div className="space-y-1.5">
                          <Label htmlFor="profile-email" className="text-xs font-semibold">Email</Label>
                          <Input
                            id="profile-email"
                            type="email"
                            value={profile.email}
                            disabled
                            className="bg-muted text-sm cursor-not-allowed opacity-75"
                          />
                        </div>

                        <div className="space-y-1.5">
                          <Label htmlFor="profile-name" className="text-xs font-semibold">Họ và tên *</Label>
                          <Input
                            id="profile-name"
                            value={profile.fullName}
                            onChange={(e) => setProfile({ ...profile, fullName: e.target.value })}
                            className="bg-background text-sm"
                            placeholder="Nhập họ và tên"
                            required
                            disabled={isSaving}
                          />
                        </div>

                        <div className="space-y-1.5">
                          <Label htmlFor="profile-phone" className="text-xs font-semibold">Số điện thoại</Label>
                          <Input
                            id="profile-phone"
                            value={profile.phone}
                            onChange={(e) => setProfile({ ...profile, phone: e.target.value })}
                            className="bg-background text-sm"
                            placeholder="0912 345 678"
                            disabled={isSaving}
                          />
                        </div>

                        <div className="space-y-1.5">
                          <Label htmlFor="profile-gender" className="text-xs font-semibold">Giới tính</Label>
                          <Select
                            value={profile.gender}
                            onValueChange={(val) => setProfile({ ...profile, gender: val })}
                            disabled={isSaving}
                          >
                            <SelectTrigger id="profile-gender" className="bg-background text-sm w-full">
                              <SelectValue placeholder="Chọn giới tính" />
                            </SelectTrigger>
                            <SelectContent>
                              <SelectItem value="Nam">Nam</SelectItem>
                              <SelectItem value="Nữ">Nữ</SelectItem>
                              <SelectItem value="Khác">Khác</SelectItem>
                            </SelectContent>
                          </Select>
                        </div>

                        <div className="space-y-1.5">
                          <Label htmlFor="profile-birthday" className="text-xs font-semibold">Ngày sinh</Label>
                          <Input
                            id="profile-birthday"
                            type="date"
                            value={profile.dateOfBirth}
                            onChange={(e) => setProfile({ ...profile, dateOfBirth: e.target.value })}
                            className="bg-background text-sm"
                            disabled={isSaving}
                          />
                        </div>

                        <div className="space-y-1.5 sm:col-span-2">
                          <Label htmlFor="profile-city" className="text-xs font-semibold">Thành phố / Tỉnh</Label>
                          <Select
                            value={profile.city}
                            onValueChange={(val) => setProfile({ ...profile, city: val })}
                            disabled={isSaving}
                          >
                            <SelectTrigger id="profile-city" className="bg-background text-sm w-full">
                              <SelectValue placeholder="Chọn thành phố" />
                            </SelectTrigger>
                            <SelectContent>
                              <SelectItem value="TP. Hồ Chí Minh">TP. Hồ Chí Minh</SelectItem>
                              <SelectItem value="Hà Nội">Hà Nội</SelectItem>
                              <SelectItem value="Đà Nẵng">Đà Nẵng</SelectItem>
                              <SelectItem value="Cần Thơ">Cần Thơ</SelectItem>
                              <SelectItem value="Hải Phòng">Hải Phòng</SelectItem>
                              <SelectItem value="Bình Dương">Bình Dương</SelectItem>
                              <SelectItem value="Đồng Nai">Đồng Nai</SelectItem>
                              <SelectItem value="Khánh Hòa">Khánh Hòa</SelectItem>
                              <SelectItem value="Bà Rịa - Vũng Tàu">Bà Rịa - Vũng Tàu</SelectItem>
                              <SelectItem value="Khác">Khác</SelectItem>
                            </SelectContent>
                          </Select>
                        </div>

                        <div className="space-y-1.5 sm:col-span-2">
                          <Label htmlFor="profile-address" className="text-xs font-semibold">Địa chỉ chi tiết</Label>
                          <Input
                            id="profile-address"
                            value={profile.address}
                            onChange={(e) => setProfile({ ...profile, address: e.target.value })}
                            placeholder="Số nhà, tên đường, phường/xã, quận/huyện..."
                            className="bg-background text-sm"
                            disabled={isSaving}
                          />
                        </div>
                      </div>

                      <div className="flex items-center gap-3 pt-4 border-t border-border mt-6">
                        <Button
                          type="submit"
                          disabled={isSaving}
                          className="font-bold px-6 flex items-center gap-2"
                        >
                          {isSaving && <Loader2 className="size-4 animate-spin" />}
                          {isSaving ? 'Đang lưu...' : 'Lưu thay đổi'}
                        </Button>
                        <Button
                          type="button"
                          variant="outline"
                          className="px-6"
                          disabled={isSaving}
                          onClick={handleResetForm}
                        >
                          Hủy
                        </Button>
                      </div>
                    </form>
                  </>
                )}
              </CardContent>
            </Card>
          </div>
        </div>
      </div>
    </div>
  );
}
