import { Link, useLocation } from 'react-router-dom';
import { User, KeyRound, CalendarDays, Users, LogOut, Swords, Trophy } from 'lucide-react';
import { authService } from '@/services/authService';
import { cn } from '@/services/utils';
export default function ProfileSidebar({ activeTab }) {
  const { pathname } = useLocation();
  activeTab =
    {
      '/profile': 'profile',
      '/match-history': 'matches',
      '/profile/matches': 'matches',
      '/profile/season-history': 'seasons',
      '/profile/seasons': 'seasons',
      '/change-password': 'password',
      '/my-bookings': 'bookings',
      '/my-teams': 'teams',
    }[pathname] || activeTab;
  const handleLogout = () => {
    authService.logout();
  };

  return (
    <nav
      aria-label="Quản lý tài khoản"
      className="grid grid-cols-2 gap-1 w-full md:flex md:flex-col md:w-64 shrink-0"
    >
      <Link
        to="/profile"
        aria-current={activeTab === 'profile' ? 'page' : undefined}
        className={cn(
          'flex items-center gap-3 rounded-xl px-4 py-3 text-sm font-semibold transition-colors',
          activeTab === 'profile'
            ? 'bg-accent text-primary'
            : 'text-muted-foreground hover:bg-muted hover:text-foreground'
        )}
      >
        <User className="size-4" />
        Hồ sơ cá nhân
      </Link>
      {[
        ['matches', '/profile/matches', 'Lịch sử thi đấu', Swords],
        ['seasons', '/profile/seasons', 'Lịch sử mùa giải', Trophy],
      ].map(([key, to, label, Icon]) => (
        <Link
          key={key}
          to={to}
          aria-current={activeTab === key ? 'page' : undefined}
          className={cn(
            'flex items-center gap-3 rounded-xl px-4 py-3 text-sm font-semibold transition-colors focus-visible:outline-2 focus-visible:outline-ring',
            activeTab === key
              ? 'bg-accent text-primary'
              : 'text-muted-foreground hover:bg-muted hover:text-foreground'
          )}
        >
          <Icon className="size-4" aria-hidden="true" />
          {label}
        </Link>
      ))}
      <Link
        to="/change-password"
        aria-current={activeTab === 'password' ? 'page' : undefined}
        className={cn(
          'flex items-center gap-3 rounded-xl px-4 py-3 text-sm font-semibold transition-colors',
          activeTab === 'password'
            ? 'bg-accent text-primary'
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
            ? 'bg-accent text-primary'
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
            ? 'bg-accent text-primary'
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
