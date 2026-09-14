import { useLocation, Link, useNavigate } from 'react-router-dom';
import { useState, useEffect } from 'react';
import {
  Search, Bell, User, Menu, X, Moon, Sun, ChevronDown,
  LogOut, Shield, KeyRound, CalendarDays, Users, Trophy
} from 'lucide-react';
import { cn } from '@/services/utils';
import { users } from '@/services/mock-data';

const navLinks = [
  { title: 'Khám phá', href: '/' },
  { title: 'Đặt sân', href: '/venues' },
  { title: 'Giải đấu', href: '/tournaments' },
  { title: 'Đội của tôi', href: '/my-teams' },
  { title: 'Lịch đặt của tôi', href: '/my-bookings' },
];

function activePath(pathname, href) {
  if (href === '/') return pathname === '/';
  return pathname.startsWith(href);
}

export function UserLayout({ children }) {
  const { pathname } = useLocation();
  const navigate = useNavigate();
  const [mobileOpen, setMobileOpen] = useState(false);
  const [userMenuOpen, setUserMenuOpen] = useState(false);
  const [isDark, setIsDark] = useState(() => {
    if (typeof window !== 'undefined') {
      return (
        document.documentElement.classList.contains('dark') ||
        localStorage.getItem('theme') === 'dark'
      );
    }
    return false;
  });

  const currentUser = users.find((u) => u.roles.includes('customer')) || { fullName: 'Minh Huy' };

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
    setUserMenuOpen(false);
  }, [pathname]);

  return (
    <div className="min-h-screen bg-[#f8fafc] dark:bg-[#0f1115] text-foreground font-sans flex flex-col">
      {/* Top Navbar */}
      <header className="sticky top-0 z-50 border-b border-border/80 bg-card/95 backdrop-blur supports-[backdrop-filter]:bg-card/85 shadow-sm">
        <div className="mx-auto flex h-16 max-w-7xl items-center justify-between gap-4 px-4 sm:px-6 lg:px-8">
          
          {/* Logo */}
          <Link to="/" className="flex items-center gap-2 text-xl font-extrabold tracking-tight shrink-0">
            <img src="/cr72.png" alt="SportHub" className="size-8 object-contain dark:hidden" />
            <img src="/cr7-dark.png" alt="SportHub" className="size-8 object-contain hidden dark:block" />
            <span className="text-foreground">
              Sport<span className="text-primary">Hub</span>
            </span>
          </Link>

          {/* Desktop Navigation */}
          <nav className="hidden md:flex items-center gap-6" aria-label="Menu chính">
            {navLinks.map((item) => {
              const active = activePath(pathname, item.href);
              return (
                <Link
                  key={item.href}
                  to={item.href}
                  className={cn(
                    'text-sm font-semibold transition-colors relative py-1',
                    active
                      ? 'text-primary font-bold after:absolute after:bottom-0 after:left-0 after:right-0 after:h-0.5 after:bg-primary after:rounded-full'
                      : 'text-muted-foreground hover:text-foreground'
                  )}
                >
                  {item.title}
                </Link>
              );
            })}
          </nav>

          {/* Right Actions */}
          <div className="flex items-center gap-3">
            {/* Search Icon */}
            <button
              onClick={() => navigate('/venues')}
              className="flex size-9 items-center justify-center rounded-full hover:bg-muted transition-colors cursor-pointer text-muted-foreground hover:text-foreground"
              aria-label="Tìm kiếm"
              title="Tìm kiếm"
            >
              <Search className="size-5" />
            </button>

            {/* Dark/Light Toggle */}
            <button
              onClick={() => setIsDark((v) => !v)}
              className="flex size-9 items-center justify-center rounded-full hover:bg-muted transition-colors cursor-pointer text-muted-foreground hover:text-foreground"
              aria-label={isDark ? 'Chế độ sáng' : 'Chế độ tối'}
            >
              {isDark ? <Sun className="size-5 text-amber-400" /> : <Moon className="size-5" />}
            </button>

            {/* Support Chat shortcut */}
            <Link
              to="/chat-support"
              className="relative flex size-9 items-center justify-center rounded-full hover:bg-muted transition-colors text-muted-foreground hover:text-foreground"
              title="Hỗ trợ trực tuyến"
            >
              <Bell className="size-5" />
              <span className="absolute top-1.5 right-1.5 flex size-2 rounded-full bg-primary" />
            </Link>

            {/* User Dropdown Profile */}
            <div className="relative">
              <button
                onClick={() => setUserMenuOpen((v) => !v)}
                className="flex items-center gap-2 rounded-full p-1 border border-border hover:bg-muted transition-colors cursor-pointer"
              >
                <div className="flex size-7 items-center justify-center rounded-full bg-primary text-xs font-bold text-primary-foreground">
                  MH
                </div>
                <span className="hidden sm:inline text-xs font-semibold px-1">
                  {currentUser.fullName}
                </span>
                <ChevronDown className="size-3.5 text-muted-foreground mr-1" />
              </button>

              {userMenuOpen && (
                <>
                  <div className="fixed inset-0 z-40" onClick={() => setUserMenuOpen(false)} />
                  <div className="absolute right-0 top-full mt-2 z-50 w-52 rounded-xl border border-border bg-popover p-1.5 text-popover-foreground shadow-lg">
                    <div className="px-3 py-2 border-b border-border mb-1">
                      <p className="text-xs font-bold">{currentUser.fullName}</p>
                      <p className="text-[11px] text-muted-foreground">minhhuy@email.com</p>
                    </div>
                    <Link
                      to="/profile"
                      className="flex items-center gap-2 rounded-lg px-3 py-2 text-xs font-medium hover:bg-accent cursor-pointer"
                    >
                      <User className="size-4 text-primary" /> Hồ sơ cá nhân
                    </Link>
                    <Link
                      to="/change-password"
                      className="flex items-center gap-2 rounded-lg px-3 py-2 text-xs font-medium hover:bg-accent cursor-pointer"
                    >
                      <KeyRound className="size-4 text-primary" /> Đổi mật khẩu
                    </Link>
                    <Link
                      to="/my-bookings"
                      className="flex items-center gap-2 rounded-lg px-3 py-2 text-xs font-medium hover:bg-accent cursor-pointer"
                    >
                      <CalendarDays className="size-4 text-primary" /> Lịch đặt của tôi
                    </Link>
                    <Link
                      to="/my-teams"
                      className="flex items-center gap-2 rounded-lg px-3 py-2 text-xs font-medium hover:bg-accent cursor-pointer"
                    >
                      <Users className="size-4 text-primary" /> Đội của tôi
                    </Link>
                    <div className="my-1 border-t border-border" />
                    <Link
                      to="/admin"
                      className="flex items-center gap-2 rounded-lg px-3 py-2 text-xs font-medium hover:bg-accent text-amber-600 dark:text-amber-400 cursor-pointer"
                    >
                      <Shield className="size-4" /> Trang Quản trị (Admin)
                    </Link>
                    <Link
                      to="/login"
                      className="flex items-center gap-2 rounded-lg px-3 py-2 text-xs font-medium hover:bg-destructive/10 text-destructive cursor-pointer"
                    >
                      <LogOut className="size-4" /> Đăng xuất
                    </Link>
                  </div>
                </>
              )}
            </div>

            {/* Mobile Hamburger */}
            <button
              className="flex size-9 items-center justify-center rounded-lg hover:bg-muted md:hidden cursor-pointer"
              onClick={() => setMobileOpen(true)}
              aria-label="Mở menu"
            >
              <Menu className="size-5" />
            </button>
          </div>
        </div>
      </header>

      {/* Mobile Drawer */}
      {mobileOpen && (
        <div className="fixed inset-0 z-50 md:hidden">
          <div className="absolute inset-0 bg-black/50 backdrop-blur-sm" onClick={() => setMobileOpen(false)} />
          <aside className="absolute right-0 top-0 h-full w-72 bg-card p-6 shadow-xl flex flex-col justify-between">
            <div>
              <div className="flex items-center justify-between mb-6">
                <span className="font-bold text-lg">Menu</span>
                <button onClick={() => setMobileOpen(false)} aria-label="Đóng">
                  <X className="size-5" />
                </button>
              </div>
              <nav className="flex flex-col gap-1">
                {navLinks.map((item) => {
                  const active = activePath(pathname, item.href);
                  return (
                    <Link
                      key={item.href}
                      to={item.href}
                      className={cn(
                        'flex items-center gap-3 rounded-lg px-3 py-2.5 text-sm font-semibold transition-colors',
                        active
                          ? 'bg-primary/10 text-primary'
                          : 'text-muted-foreground hover:bg-muted hover:text-foreground'
                      )}
                    >
                      {item.title}
                    </Link>
                  );
                })}
              </nav>
            </div>
            <div className="border-t pt-4">
              <Link to="/admin" className="flex items-center gap-2 text-xs font-semibold text-amber-600 mb-2">
                <Shield className="size-4" /> Chuyển sang Admin Portal
              </Link>
            </div>
          </aside>
        </div>
      )}

      {/* Main Body */}
      <main className="flex-1 w-full">
        {children}
      </main>

      {/* Floating Messenger / Chat Button (matching mockup) */}
      <Link
        to="/chat-support"
        className="fixed bottom-6 right-6 z-40 flex size-12 items-center justify-center rounded-full bg-primary text-primary-foreground shadow-lg hover:scale-110 transition-transform cursor-pointer"
        title="Chat hỗ trợ"
      >
        <svg viewBox="0 0 24 24" className="size-6 fill-current">
          <path d="M12 2C6.477 2 2 6.145 2 11.259c0 2.913 1.454 5.513 3.731 7.218v3.523l3.376-1.853c.928.257 1.905.394 2.893.394 5.523 0 10-4.145 10-9.282C22 6.145 17.523 2 12 2zm1.092 12.398l-2.553-2.724-4.981 2.724 5.48-5.817 2.617 2.724 4.917-2.724-5.48 5.817z" />
        </svg>
      </Link>
    </div>
  );
}