import { useLocation, Link } from 'react-router-dom';
import { Activity, BarChart3, Bell, CalendarDays, Check, ChevronDown, CircleDollarSign, Gamepad2, Goal, Home, KeyRound, Menu, MessageCircle, Moon, Newspaper, Search, Settings, Shield, Sparkles, Star, Sun, Ticket, Trophy, Users, Volleyball, X, Zap, } from 'lucide-react';
import { useState, useEffect } from 'react';
import { notifications } from '@/services/mock-data';
import { cn } from '@/services/utils';

const operations = [
    { title: 'Tổng quan', href: '/admin', icon: Home },
    { title: 'Môn thể thao', href: '/admin/sports', icon: Activity },
    { title: 'Cơ sở & Sân', href: '/admin/venues', icon: Goal },
    { title: 'Lịch sân', href: '/admin/schedule', icon: CalendarDays },
    { title: 'Đặt sân', href: '/admin/bookings', icon: Ticket },
    { title: 'Tin nhắn', href: '/admin/messages', icon: MessageCircle, badge: 3 },
    { title: 'Giải đấu', href: '/admin/tournaments', icon: Trophy },
    { title: 'Đội thể thao', href: '/admin/teams', icon: Users },
    { title: 'Thanh toán', href: '/admin/payments', icon: CircleDollarSign },
    { title: 'Mã giảm giá', href: '/admin/vouchers', icon: Ticket },
    { title: 'Người dùng', href: '/admin/users', icon: Shield },
    { title: 'Phân quyền', href: '/admin/permissions', icon: KeyRound },
    { title: 'Đánh giá', href: '/admin/reviews', icon: Star },
];

const topNav = [
    { label: 'TỔNG QUAN', href: '/admin' },
    { label: 'CƠ SỞ & SÂN', href: '/admin/venues' },
    { label: 'LỊCH SÂN', href: '/admin/schedule' },
    { label: 'ĐẶT SÂN', href: '/admin/bookings' },
    { label: 'TIN NHẮN', href: '/admin/messages', badge: 3 },
    { label: 'GIẢI ĐẤU', href: '/admin/tournaments' },
    { label: 'ĐỘI THỂ THAO', href: '/admin/teams' },
    { label: 'THANH TOÁN', href: '/admin/payments' },
];

function activePath(pathname, href) {
    if (href === '/admin' || href === '/') {
        return pathname === '/admin';
    }
    return pathname.startsWith(href);
}

export function AdminShell({ children }) {
    const { pathname } = useLocation();
    const [mobileOpen, setMobileOpen] = useState(false);
    const [isDark, setIsDark] = useState(() => {
        if (typeof window !== 'undefined') {
            return document.documentElement.classList.contains('dark') || localStorage.getItem('theme') === 'dark';
        }
        return false;
    });
    const [lang, setLang] = useState('vi');
    const [langOpen, setLangOpen] = useState(false);

    useEffect(() => {
        if (isDark) {
            document.documentElement.classList.add('dark');
            localStorage.setItem('theme', 'dark');
        } else {
            document.documentElement.classList.remove('dark');
            localStorage.setItem('theme', 'light');
        }
    }, [isDark]);

    const unread = notifications.filter((n) => !n.read).length;
    return (<div className="min-h-screen bg-background text-foreground">
      <aside className={cn('sports-rail', mobileOpen && 'sports-rail-open')}>
        <div className="flex items-center justify-between px-2 lg:justify-center">
          <Link to="/admin" className="flex items-center justify-center transition-transform hover:scale-105" aria-label="SportHub">
            <img src="/cr72.png" alt="SportHub Logo" className="size-9 shrink-0 object-contain dark:hidden" />
            <img src="/cr7-dark.png" alt="SportHub Logo" className="size-9 shrink-0 object-contain hidden dark:block" />
          </Link>
          <button className="lg:hidden" onClick={() => setMobileOpen(false)} aria-label="Đóng menu"><X className="size-5"/></button>
        </div>
        <div className="my-5 h-px bg-border/70"/>
        <nav className="flex flex-col gap-2 px-2" aria-label="Điều hướng quản trị">
          {operations.map((item) => {
            const Icon = item.icon;
            const active = activePath(pathname, item.href);
            return (<Link key={item.href} to={item.href} onClick={() => setMobileOpen(false)} className={cn('rail-link group', active && 'rail-link-active')} title={item.title}>
                <Icon className="size-5"/>
                {item.badge && <span className="notification-dot">{item.badge}</span>}
                <span className="rail-label">{item.title}</span>
              </Link>);
        })}
        </nav>
      </aside>

      <div className="sports-content">
        <header className="sports-header">
          <button className="mr-3 rounded-lg p-2 hover:bg-muted lg:hidden" onClick={() => setMobileOpen(true)} aria-label="Mở menu"><Menu className="size-5"/></button>
          <Link to="/admin" className="sports-wordmark" aria-label="SportHub">
            Sport<span>Hub</span>
          </Link>
          <nav className="top-nav hidden lg:flex" aria-label="Danh mục">
            {topNav.map((item) => (
              <Link
                key={item.label}
                to={item.href}
                className={cn('top-nav-link flex items-center gap-1.5', activePath(pathname, item.href) && 'top-nav-link-active')}
              >
                <span>{item.label}</span>
                {item.badge && (
                  <span className="flex h-4 min-w-4 items-center justify-center rounded-full bg-amber-500 px-1 font-mono text-[9px] font-bold text-white shadow-sm">
                    {item.badge}
                  </span>
                )}
              </Link>
            ))}
          </nav>
          <div className="ml-auto flex items-center gap-2">
            <div className="hidden items-center gap-2 rounded-full bg-muted px-3 py-2 text-xs font-semibold md:flex"><span className="size-2 rounded-full bg-primary"/>15:41 <span className="font-normal text-muted-foreground">(GMT+1)</span><ChevronDown className="size-3"/></div>
            {/* Nút đổi background Tối / Sáng */}
            <button
              onClick={() => setIsDark((v) => !v)}
              className="flex size-9 items-center justify-center rounded-full border border-border bg-card/80 p-2 text-foreground hover:bg-muted transition-colors cursor-pointer"
              aria-label={isDark ? "Chuyển sang chế độ sáng" : "Chuyển sang chế độ tối"}
              title={isDark ? "Chuyển sang chế độ sáng" : "Chuyển sang chế độ tối"}
            >
              {isDark ? <Sun className="size-4 text-amber-400" /> : <Moon className="size-4" />}
            </button>

            {/* Bánh răng chuyển đổi ngôn ngữ */}
            <div className="relative">
              <button
                onClick={() => setLangOpen((v) => !v)}
                className="relative flex size-9 items-center justify-center rounded-full border border-border bg-card/80 p-2 text-foreground hover:bg-muted transition-colors cursor-pointer"
                aria-label="Chuyển đổi ngôn ngữ"
                title={`Ngôn ngữ: ${lang === 'vi' ? 'Tiếng Việt' : 'English'}`}
              >
                <Settings className="size-4 transition-transform duration-200 hover:rotate-45" />
                <span className="absolute -bottom-1 -right-1 flex h-3.5 min-w-3.5 items-center justify-center rounded-full bg-primary px-0.5 font-mono text-[8px] font-bold text-primary-foreground shadow-sm">
                  {lang.toUpperCase()}
                </span>
              </button>

              {langOpen && (
                <>
                  <div className="fixed inset-0 z-40" onClick={() => setLangOpen(false)} />
                  <div className="absolute right-0 top-full mt-2 z-50 min-w-[150px] rounded-xl border border-border bg-popover p-1.5 text-popover-foreground shadow-lg">
                    <p className="px-2.5 py-1 text-[10px] font-semibold text-muted-foreground uppercase tracking-wider">
                      Ngôn ngữ / Language
                    </p>
                    <button
                      onClick={() => { setLang('vi'); setLangOpen(false); }}
                      className={cn("flex w-full items-center justify-between gap-2 rounded-lg px-2.5 py-1.5 text-xs font-medium transition-colors hover:bg-accent cursor-pointer", lang === 'vi' && "bg-accent/70 font-bold text-primary")}
                    >
                      <span className="flex items-center gap-1.5">🇻🇳 Tiếng Việt</span>
                      {lang === 'vi' && <Check className="size-3.5 text-primary" />}
                    </button>
                    <button
                      onClick={() => { setLang('en'); setLangOpen(false); }}
                      className={cn("flex w-full items-center justify-between gap-2 rounded-lg px-2.5 py-1.5 text-xs font-medium transition-colors hover:bg-accent cursor-pointer", lang === 'en' && "bg-accent/70 font-bold text-primary")}
                    >
                      <span className="flex items-center gap-1.5">🇬🇧 English</span>
                      {lang === 'en' && <Check className="size-3.5 text-primary" />}
                    </button>
                  </div>
                </>
              )}
            </div>
            <button className="rounded-full bg-primary px-5 py-2.5 text-xs font-bold text-primary-foreground shadow-sm hover:brightness-95">LOGIN</button>
          </div>
        </header>
        {pathname === '/admin' ? (
          children
        ) : (
          <main className="w-full p-4 sm:p-6 lg:p-8 flex flex-col gap-6 min-h-[calc(100vh-70px)]">
            {children}
          </main>
        )}
      </div>
    </div>);
}

export function SportsSectionIcon({ icon: Icon, label }) {
    return <span className="flex items-center gap-2 text-xs font-bold uppercase tracking-wider text-muted-foreground"><Icon className="size-4"/>{label}</span>;
}

export const sportsIcons = { Activity, BarChart3, Gamepad2, MessageCircle, Newspaper, Shield, Sparkles, Volleyball, Zap };
