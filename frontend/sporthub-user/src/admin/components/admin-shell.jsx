import { useLocation, Link, useNavigate } from 'react-router-dom';
import { useEffect, useState } from 'react';
import {
  Activity,
  BarChart3,
  CalendarDays,
  Check,
  ChevronDown,
  CircleDollarSign,
  FileSignature,
  ExternalLink,
  Gamepad2,
  Goal,
  Home,
  KeyRound,
  LogOut,
  Menu,
  MessageCircle,
  Moon,
  Newspaper,
  Settings,
  Shield,
  Sparkles,
  Star,
  Sun,
  Ticket,
  Trophy,
  User,
  UserRoundPlus,
  Users,
  Volleyball,
  X,
  Zap,
} from 'lucide-react';
import { getAuthClaims, hasPermission } from '@/services/authz';
import axiosClient from '@/config/axiosClient';
import { cn } from '@/services/utils';
import { useDrawerFocus } from '@/hooks/use-drawer-focus';

const operations = [
  { title: 'Tổng quan', href: '/admin', icon: Home },
  { title: 'Mùa xếp hạng', href: '/admin/rank-seasons', icon: Trophy, permissions: ['MANAGE_RANK_SEASONS'], strictPermission: true },
  { title: 'Cơ sở & Sân', href: '/admin/venues', icon: Goal, permissions: ['VIEW_VENUES'] },
  { title: 'Lịch sân', href: '/admin/schedule', icon: CalendarDays, permissions: ['VIEW_COURTS'] },
  { title: 'Quản lý đặt sân', href: '/admin/bookings', icon: Ticket, permissions: ['MANAGE_BOOKINGS', 'VIEW_OWNER_BOOKINGS'] },
  { title: 'Open Play', href: '/admin/open-play', icon: UserRoundPlus, permissions: ['MANAGE_OPEN_PLAY_PARTICIPANTS'] },
  { title: 'Môn thể thao', href: '/admin/sports', icon: Volleyball, permissions: ['VIEW_SPORTS'] },
  { title: 'Tin nhắn', href: '/admin/messages', icon: MessageCircle, permissions: ['VIEW_SUPPORT', 'MANAGE_SUPPORT'] },
  { title: 'Giải đấu', href: '/admin/tournaments', icon: Trophy, permissions: ['VIEW_TOURNAMENTS'] },
  { title: 'Quản lý trận đấu', href: '/admin/matches', icon: Gamepad2, permissions: ['VIEW_MATCHES', 'MANAGE_MATCHES'] },
  { title: 'Đội thể thao', href: '/admin/teams', icon: Users, permissions: ['VIEW_TEAMS'] },
  { title: 'Hợp đồng', href: '/admin/contracts', icon: FileSignature },
  { title: 'Thanh toán', href: '/admin/payments', icon: CircleDollarSign, permissions: ['VIEW_PAYMENTS', 'VIEW_OWNER_BOOKINGS'] },
  { title: 'Mã giảm giá', href: '/admin/vouchers', icon: Ticket, permissions: ['VIEW_VOUCHERS'] },
  { title: 'Người dùng', href: '/admin/users', icon: Shield, permissions: ['VIEW_USERS'] },
  { title: 'Phân quyền', href: '/admin/permissions', icon: KeyRound, permissions: ['VIEW_ROLES', 'VIEW_PERMISSIONS'], requireAllPermissions: true },
  { title: 'Đánh giá', href: '/admin/reviews', icon: Star, permissions: ['MODERATE_REVIEWS'] },
];

function activePath(pathname, href) {
  if (href === '/admin' || href === '/') return pathname === '/admin';
  return pathname.startsWith(href);
}

export function AdminShell({ children }) {
  const { pathname } = useLocation();
  const navigate = useNavigate();

  const [mobileOpen, setMobileOpen] = useState(false);
  const [mobileViewport,setMobileViewport] = useState(() => typeof window !== 'undefined' && !!window.matchMedia?.('(max-width: 1023px)').matches);
  const drawer = useDrawerFocus(mobileViewport && mobileOpen, () => setMobileOpen(false));
  useEffect(() => {
    const media=window.matchMedia('(max-width: 1023px)');const update=()=>setMobileViewport(media.matches);
    media.addEventListener('change',update);return ()=>media.removeEventListener('change',update);
  },[]);
  const [adminProfile, setAdminProfile] = useState(null);
  const [adminMenuOpen, setAdminMenuOpen] = useState(false);

  const [isDark, setIsDark] = useState(() => {
    if (typeof window !== 'undefined') {
      return document.documentElement.classList.contains('dark') || localStorage.getItem('theme') === 'dark';
    }
    return false;
  });

  const [lang, setLang] = useState('vi');
  const [langOpen, setLangOpen] = useState(false);

  const token = typeof window !== 'undefined' ? localStorage.getItem('accessToken') : null;
  const { roles, username: authUsername, isAuthenticated } = getAuthClaims();
  const username = authUsername;

  const isAdmin = roles.includes('ROLE_ADMIN') || roles.includes('ADMIN');

  const visibleOperations = operations.filter((item) => {
    if (item.adminOnly) return roles.some(role => role.replace(/^ROLE_/, '') === 'ADMIN');
    if (item.ownerOnly) return roles.some(role => role.replace(/^ROLE_/, '') === 'OWNER');
    if (item.href === '/admin/messages') {
      // Navigation hint only; exact visibility/ACTIVE status remains backend Policy B.
      const actor = getAuthClaims();
      const hasRole = name => actor.roles.some(value => value.replace(/^ROLE_/, '') === name);
      const scoped = actor.permissions.some(value => ['VIEW_SUPPORT', 'MANAGE_SUPPORT'].includes(value));
      const general = actor.permissions.some(value => ['VIEW_GENERAL_SUPPORT', 'MANAGE_GENERAL_SUPPORT'].includes(value));
      return actor.isAuthenticated && (hasRole('ADMIN') || (hasRole('STAFF') && (scoped || general)) || (hasRole('OWNER') && scoped));
    }
    if (!item.permissions || item.permissions.length === 0) return true;
    return hasPermission(item.permissions, item.requireAllPermissions === true);
  });

  const getRoleLabel = () => {
    if (roles.includes('ROLE_ADMIN') || roles.includes('ADMIN')) return 'Quản trị viên';
    if (roles.includes('ROLE_STAFF') || roles.includes('STAFF')) return 'Nhân viên hỗ trợ';
    if (roles.includes('ROLE_OWNER') || roles.includes('OWNER')) return 'Chủ sân';
    return 'Thành viên';
  };

  const handleLogout = () => {
    localStorage.removeItem('accessToken');
    localStorage.removeItem('user');
    navigate('/login');
  };

  useEffect(() => {
    if (!isAuthenticated) {
      setAdminProfile(null);
      return;
    }

    axiosClient.get('/users/me')
      .then(({ data }) => setAdminProfile(data))
      .catch((error) => console.error('Không thể tải thông tin người dùng quản trị:', error));
  }, [isAuthenticated]);

  useEffect(() => {
    if (isDark) {
      document.documentElement.classList.add('dark');
      localStorage.setItem('theme', 'dark');
    } else {
      document.documentElement.classList.remove('dark');
      localStorage.setItem('theme', 'light');
    }
  }, [isDark]);

  useEffect(() => {
    setMobileOpen(false);
    setAdminMenuOpen(false);
    setLangOpen(false);
  }, [pathname]);

  return (
    <div className="admin-shell min-h-screen bg-background text-foreground">
      {/* Mobile Drawer Backdrop */}
      {mobileOpen && (
        <div
          className="fixed inset-0 z-30 bg-black/60 backdrop-blur-xs lg:hidden transition-opacity"
          onClick={() => setMobileOpen(false)}
          aria-hidden="true"
        />
      )}

      {/* Sidebar Rail - Fixed on Left with names for every item */}
      <aside ref={drawer.panelRef} tabIndex={-1} role={mobileViewport && mobileOpen ? 'dialog' : undefined} aria-modal={mobileViewport && mobileOpen ? true : undefined} aria-label="Menu quản trị" inert={mobileViewport && !mobileOpen} className={cn('sports-rail flex flex-col', mobileOpen && 'sports-rail-open')}>
        {/* Brand Header */}
        <div className="flex h-16 shrink-0 items-center justify-between px-4 border-b border-border">
          <Link to="/admin" className="flex items-center gap-3 transition-transform hover:scale-102">
            <img src="/cr72.png" alt="SportHub Logo" className="size-8 shrink-0 object-contain dark:hidden" />
            <img src="/cr7-dark.png" alt="SportHub Logo" className="hidden size-8 shrink-0 object-contain dark:block" />
            <div className="flex flex-col">
              <span className="text-base font-black tracking-tight text-foreground flex items-center">
                Sport<span className="text-primary font-black">Hub</span>
              </span>
              <span className="text-[10px] font-bold uppercase tracking-wider text-muted-foreground">Cổng quản trị</span>
            </div>
          </Link>

          <button
            className="rounded-lg p-1.5 text-muted-foreground hover:bg-muted lg:hidden cursor-pointer"
            onClick={() => setMobileOpen(false)}
            aria-label="Đóng menu"
          >
            <X className="size-5" />
          </button>
        </div>

        {/* Section Label */}
        <div className="px-4 pt-4 pb-1 text-[11px] font-bold uppercase tracking-wider text-muted-foreground">
          Danh mục quản lý
        </div>

        {/* Navigation list with both Icon and Label Name */}
        <nav className="flex-1 overflow-y-auto px-3 py-1 space-y-1" aria-label="Điều hướng quản trị">
          {visibleOperations.map((item) => {
            const Icon = item.icon;
            const active = activePath(pathname, item.href);

            return (
              <Link
                key={item.href}
                to={item.href}
                onClick={() => setMobileOpen(false)}
                className={cn('rail-link group', active && 'rail-link-active')}
                title={item.title}
              >
                <Icon className={cn('size-4.5 shrink-0 transition-colors', active ? 'text-primary' : 'text-muted-foreground group-hover:text-foreground')} />
                <span className="rail-label truncate flex-1 font-medium">{item.title}</span>
              </Link>
            );
          })}
        </nav>

        {/* Sidebar Footer - Admin User Info */}
        <div className="border-t border-border p-3 shrink-0">
          <div className="flex items-center gap-2.5 rounded-xl bg-muted/40 p-2.5 border border-border/50">
            {adminProfile?.avatarUrl ? (
              <img src={adminProfile.avatarUrl} alt="Avatar" className="size-8 shrink-0 rounded-lg border border-border object-cover" />
            ) : (
              <div className="flex size-8 shrink-0 items-center justify-center rounded-lg bg-primary text-xs font-bold text-primary-foreground shadow-2xs">
                {(adminProfile?.fullName || adminProfile?.username || username || 'A').charAt(0).toUpperCase()}
              </div>
            )}
            <div className="min-w-0 flex-1">
              <p className="truncate text-xs font-bold text-foreground">
                {adminProfile?.fullName || adminProfile?.username || username || 'Quản trị viên'}
              </p>
              <p className="truncate text-[10px] text-muted-foreground font-medium">{getRoleLabel()}</p>
            </div>
            <button
              onClick={handleLogout}
              className="rounded-lg p-1.5 text-muted-foreground transition-colors hover:bg-destructive/10 hover:text-destructive cursor-pointer"
              title="Đăng xuất"
              aria-label="Đăng xuất"
            >
              <LogOut className="size-4" />
            </button>
          </div>
        </div>
      </aside>

      {/* Main Content Area */}
      <div className="sports-content" inert={mobileViewport && mobileOpen}>
        <header className="sports-header">
          {/* Mobile Menu Toggle */}
          <button
            ref={drawer.openerRef}
            className="mr-2 rounded-lg p-2 text-foreground hover:bg-muted lg:hidden cursor-pointer"
            onClick={() => setMobileOpen(true)}
            aria-label="Mở menu"
          >
            <Menu className="size-5" />
          </button>

          {/* Wordmark (mobile only) */}
          <Link to="/admin" className="sports-wordmark lg:hidden" aria-label="SportHub">
            Sport<span>Hub</span>
          </Link>
          <div className="hidden min-w-0 items-center gap-2 text-sm md:flex" aria-label="Vị trí hiện tại">
            <span className="font-semibold text-muted-foreground">Quản trị</span>
            <span className="text-border" aria-hidden="true">/</span>
            <span className="truncate font-bold text-foreground">
              {visibleOperations.find(item => activePath(pathname, item.href))?.title || 'Tổng quan'}
            </span>
          </div>

          <div className="ml-auto flex items-center gap-2">
            {/* Link xem trang người dùng */}
            <Link
              to="/"
              target="_blank"
              rel="noopener noreferrer"
              className="hidden sm:inline-flex items-center gap-1.5 rounded-full border border-border bg-card px-3 py-1.5 text-xs font-semibold text-muted-foreground transition-colors hover:bg-muted hover:text-foreground"
              title="Mở giao diện người dùng"
            >
              <span>Xem trang người dùng</span>
              <ExternalLink className="size-3 text-muted-foreground" />
            </Link>

            {/* Chuyển theme Sáng / Tối */}
            <button
              onClick={() => setIsDark((v) => !v)}
              className="flex size-9 items-center justify-center rounded-full border border-border bg-card p-2 text-foreground transition-colors hover:bg-muted cursor-pointer"
              aria-label={isDark ? 'Chuyển sang chế độ sáng' : 'Chuyển sang chế độ tối'}
              title={isDark ? 'Chuyển sang chế độ sáng' : 'Chuyển sang chế độ tối'}
            >
              {isDark ? <Sun className="size-4 text-warning-text" /> : <Moon className="size-4" />}
            </button>

            {/* Menu chuyển đổi ngôn ngữ */}
            <div className="relative">
              <button
                onClick={() => setLangOpen((v) => !v)}
                className="relative flex size-9 items-center justify-center rounded-full border border-border bg-card p-2 text-foreground transition-colors hover:bg-muted cursor-pointer"
                aria-label={`Chuyển đổi ngôn ngữ ${lang.toUpperCase()}`}
                title={`Ngôn ngữ: ${lang === 'vi' ? 'Tiếng Việt' : 'English'}`}
              >
                <Settings className="size-4 transition-transform duration-200 hover:rotate-45" />
                <span className="absolute -bottom-1 -right-1 flex h-3.5 min-w-3.5 items-center justify-center rounded-full bg-primary px-0.5 font-mono text-[8px] font-bold text-primary-foreground shadow-xs">
                  {lang.toUpperCase()}
                </span>
              </button>

              {langOpen && (
                <>
                  <div className="fixed inset-0 z-40" onClick={() => setLangOpen(false)} />
                  <div className="absolute right-0 top-full z-50 mt-2 min-w-[150px] rounded-xl border border-border bg-popover p-1.5 text-popover-foreground shadow-lg">
                    <p className="px-2.5 py-1 text-[10px] font-semibold uppercase tracking-wider text-muted-foreground">
                      Ngôn ngữ / Language
                    </p>

                    <button
                      onClick={() => {
                        setLang('vi');
                        setLangOpen(false);
                      }}
                      className={cn(
                        'flex w-full items-center justify-between gap-2 rounded-lg px-2.5 py-1.5 text-xs font-medium transition-colors hover:bg-accent cursor-pointer',
                        lang === 'vi' && 'bg-accent/70 font-bold text-primary'
                      )}
                    >
                      <span className="flex items-center gap-1.5">🇻🇳 Tiếng Việt</span>
                      {lang === 'vi' && <Check className="size-3.5 text-primary" />}
                    </button>

                    <button
                      onClick={() => {
                        setLang('en');
                        setLangOpen(false);
                      }}
                      className={cn(
                        'flex w-full items-center justify-between gap-2 rounded-lg px-2.5 py-1.5 text-xs font-medium transition-colors hover:bg-accent cursor-pointer',
                        lang === 'en' && 'bg-accent/70 font-bold text-primary'
                      )}
                    >
                      <span className="flex items-center gap-1.5">🇬🇧 English</span>
                      {lang === 'en' && <Check className="size-3.5 text-primary" />}
                    </button>
                  </div>
                </>
              )}
            </div>

            {/* Menu tài khoản Admin */}
            <div className="relative">
              <button
                onClick={() => setAdminMenuOpen((v) => !v)}
                className="flex items-center gap-2 rounded-full border border-border bg-card px-2.5 py-1.5 transition-colors hover:bg-muted cursor-pointer"
              >
                {adminProfile?.avatarUrl ? (
                  <img src={adminProfile.avatarUrl} alt="Avatar" className="size-7 rounded-full border border-border object-cover" />
                ) : (
                  <div className="flex size-7 items-center justify-center rounded-full bg-primary text-xs font-bold text-primary-foreground shadow-2xs">
                    {(adminProfile?.fullName || adminProfile?.username || username || 'A').charAt(0).toUpperCase()}
                  </div>
                )}

                <div className="hidden text-left sm:block">
                  <p className="max-w-[120px] truncate text-xs font-bold text-foreground">
                    {adminProfile?.fullName || adminProfile?.username || username || 'Tài khoản'}
                  </p>
                  <p className="text-[10px] text-muted-foreground">{getRoleLabel()}</p>
                </div>

                <ChevronDown className="size-3.5 text-muted-foreground" />
              </button>

              {adminMenuOpen && (
                <>
                  <div className="fixed inset-0 z-40" onClick={() => setAdminMenuOpen(false)} />
                  <div className="absolute right-0 top-full z-50 mt-2 w-56 rounded-xl border border-border bg-popover p-2 text-popover-foreground shadow-lg">
                    <div className="border-b border-border px-3 py-2">
                      <p className="truncate text-xs font-bold">
                        {adminProfile?.fullName || adminProfile?.username || username || 'Tài khoản'}
                      </p>
                      <p className="truncate text-[11px] text-muted-foreground">
                        {adminProfile?.email || 'Chưa cập nhật email'}
                      </p>
                      <p className="mt-1 text-[10px] font-semibold text-primary">{getRoleLabel()}</p>
                    </div>

                    <button
                      onClick={() => navigate('/profile')}
                      className="mt-1 flex w-full items-center gap-2 rounded-lg px-3 py-2 text-left text-xs font-medium transition-colors hover:bg-accent cursor-pointer"
                    >
                      <User className="size-4" />
                      Hồ sơ cá nhân
                    </button>

                    <button
                      onClick={handleLogout}
                      className="flex w-full items-center gap-2 rounded-lg px-3 py-2 text-left text-xs font-medium text-destructive transition-colors hover:bg-destructive/10 cursor-pointer"
                    >
                      <LogOut className="size-4" />
                      Đăng xuất
                    </button>
                  </div>
                </>
              )}
            </div>
          </div>
        </header>

        {pathname === '/admin' ? (
          children
        ) : (
          <main className="flex min-h-[calc(100vh-64px)] w-full flex-col gap-6 p-4 sm:p-6 lg:p-8">
            {children}
          </main>
        )}
      </div>
    </div>
  );
}

export function SportsSectionIcon({ icon: Icon, label }) {
  return (
    <span className="flex items-center gap-2 text-xs font-bold uppercase tracking-wider text-muted-foreground">
      <Icon className="size-4" />
      {label}
    </span>
  );
}

export const sportsIcons = {
  Activity,
  BarChart3,
  Gamepad2,
  MessageCircle,
  Newspaper,
  Shield,
  Sparkles,
  Volleyball,
  Zap,
};
