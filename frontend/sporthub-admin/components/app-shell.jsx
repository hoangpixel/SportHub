'use client';
import { usePathname } from 'next/navigation';
import Link from 'next/link';
import { Activity, BarChart3, Bell, CalendarDays, CircleDollarSign, Gamepad2, Goal, Home, KeyRound, Menu, MessageCircle, Newspaper, Search, Settings, Shield, Sparkles, Star, Ticket, Trophy, Users, Volleyball, X, Zap, } from 'lucide-react';
import { useState } from 'react';
import { notifications } from '@/lib/mock-data';
import { cn } from '@/lib/utils';
const operations = [
    { title: 'Tổng quan', href: '/', icon: Home },
    { title: 'Cơ sở & Sân', href: '/venues', icon: Goal },
    { title: 'Lịch sân', href: '/schedule', icon: CalendarDays },
    { title: 'Đặt sân', href: '/bookings', icon: Ticket },
    { title: 'Giải đấu', href: '/tournaments', icon: Trophy },
    { title: 'Đội thể thao', href: '/teams', icon: Users },
    { title: 'Thanh toán', href: '/payments', icon: CircleDollarSign },
    { title: 'Mã giảm giá', href: '/vouchers', icon: Ticket },
    { title: 'Người dùng', href: '/users', icon: Shield },
    { title: 'Phân quyền', href: '/permissions', icon: KeyRound },
    { title: 'Đánh giá', href: '/reviews', icon: Star },
];
const topNav = [
    { label: 'TỔNG QUAN', href: '/' },
    { label: 'LỊCH SÂN', href: '/schedule' },
    { label: 'THANH TOÁN', href: '/payments' },
    { label: 'TIN NHẮN', href: '/messages' },
    { label: 'KHUYẾN MÃI', href: '/vouchers' },
    { label: 'GIẢI ĐẤU', href: '/tournaments' },
    { label: 'ĐỘI BÓNG', href: '/teams' },
];
function activePath(pathname, href) {
    return href === '/' ? pathname === '/' : pathname.startsWith(href);
}
export function AppShell({ children }) {
    const pathname = usePathname();
    const [mobileOpen, setMobileOpen] = useState(false);
    const unread = notifications.filter((n) => !n.read).length;
    return (<div className="min-h-screen bg-background text-foreground">
      <aside className={cn('sports-rail', mobileOpen && 'sports-rail-open')}>
        <div className="flex items-center justify-between px-3 lg:justify-center">
          <Link href="/" aria-label="SportHub">
            <img src="/cr71-removebg-preview.png" alt="SportHub" className="h-8 w-auto object-contain" />
          </Link>
          <button className="lg:hidden" onClick={() => setMobileOpen(false)} aria-label="Đóng menu"><X className="size-5"/></button>
        </div>
        <div className="my-5 h-px bg-border/70"/>
        <nav className="flex flex-col gap-2 px-2" aria-label="Điều hướng quản trị">
          {operations.map((item) => {
            const Icon = item.icon;
            const active = activePath(pathname, item.href);
            return (<Link key={item.href} href={item.href} onClick={() => setMobileOpen(false)} className={cn('rail-link group', active && 'rail-link-active')} title={item.title}>
                <Icon className="size-5"/>
                <span className="rail-label">{item.title}</span>
              </Link>);
        })}
        </nav>
        <div className="mt-auto flex flex-col gap-2 px-2">
          <button className="rail-link" aria-label="Thông báo"><Bell className="size-5"/><span className="notification-dot">{unread}</span></button>
          <button className="rail-link" aria-label="Cài đặt"><Settings className="size-5"/></button>
          <div className="mx-auto mb-2 flex size-9 items-center justify-center rounded-full bg-foreground text-xs font-bold text-background">QT</div>
        </div>
      </aside>

      <div className="sports-content">
        <header className="sports-header">
          <button className="mr-3 rounded-lg p-2 hover:bg-muted lg:hidden" onClick={() => setMobileOpen(true)} aria-label="Mở menu"><Menu className="size-5"/></button>
          <Link href="/" className="sports-wordmark">Sport<span>Hub</span></Link>
          <nav className="top-nav hidden lg:flex" aria-label="Danh mục">
            {topNav.map((item) => <Link key={item.label} href={item.href} className={cn('top-nav-link', activePath(pathname, item.href) && 'top-nav-link-active')}>{item.label}</Link>)}
          </nav>
          <div className="ml-auto flex items-center gap-2">
            <div className="hidden items-center gap-2 rounded-full bg-muted px-3 py-2 text-xs font-semibold md:flex"><span className="size-2 rounded-full bg-primary"/>Hôm nay <span className="font-normal text-muted-foreground">(GMT+7)</span></div>
            <button className="hidden rounded-full border border-border p-2 hover:bg-muted sm:block" aria-label="Tìm kiếm"><Search className="size-4"/></button>
            <button className="rounded-full bg-primary px-5 py-2.5 text-xs font-bold text-primary-foreground shadow-sm hover:brightness-95">ĐĂNG NHẬP</button>
          </div>
        </header>
        {children}
      </div>
    </div>);
}
export function SportsSectionIcon({ icon: Icon, label }) {
    return <span className="flex items-center gap-2 text-xs font-bold uppercase tracking-wider text-muted-foreground"><Icon className="size-4"/>{label}</span>;
}
export const sportsIcons = { Activity, BarChart3, Gamepad2, MessageCircle, Newspaper, Shield, Sparkles, Volleyball, Zap };
