import UserAvatar from '@/components/ui/user-avatar';
import { useLocation, Link, useNavigate } from 'react-router-dom';
import { createContext, useState, useEffect } from 'react';
import {
  Search,
  Bell,
  User,
  Menu,
  X,
  Moon,
  Sun,
  ChevronDown,
  LogOut,
  Shield,
  KeyRound,
  CalendarDays,
  Users,
  Trophy,
} from 'lucide-react';
import { cn } from '@/services/utils';
import { jwtDecode } from "jwt-decode";
import { getAuthClaims } from '@/services/authz';
import { canManageSeasons } from '@/services/season-contract';
import axiosClient from '@/config/axiosClient';
import teamService from '@/services/teamService';
import { UserFooter } from './user-footer';
import { SupportWidget } from './support-widget';
import { useDrawerFocus } from '@/hooks/use-drawer-focus';

const navLinks = [
  { title: "Bảng xếp hạng", href: "/leaderboard" },
  { title: "Khám phá", href: "/" },
  { title: "Đặt sân", href: "/venues" },
  { title: "Tìm kèo", href: "/open-play" },
  { title: "Giải đấu", href: "/tournaments" },
  { title: "Đội của tôi", href: "/my-teams" },
  { title: "Lịch đặt của tôi", href: "/my-bookings" },
];

function activePath(pathname, href) {
  if (href === "/") return pathname === "/";
  return pathname.startsWith(href);
}

export const UserSupportContext = createContext(null);

export function UserLayout({ children }) {
  const { pathname } = useLocation();
  const navigate = useNavigate();
  const [mobileOpen, setMobileOpen] = useState(false);
  const drawer = useDrawerFocus(mobileOpen, () => setMobileOpen(false));
  useEffect(() => {
    const desktop = window.matchMedia("(min-width: 1280px)");
    const closeOnDesktop = () => {
      if (desktop.matches) setMobileOpen(false);
    };
    desktop.addEventListener("change", closeOnDesktop);
    return () => desktop.removeEventListener("change", closeOnDesktop);
  }, []);
  const [userMenuOpen, setUserMenuOpen] = useState(false);
  const [chatWidgetOpen, setChatWidgetOpen] = useState(false);

  const [userProfile, setUserProfile] = useState(null);

  // 1. Lấy thông tin xác thực từ token và auth claims
  const token = typeof window !== "undefined" ? localStorage.getItem("accessToken") : null;
  const { roles, username: authUsername, email: authEmail, isAuthenticated } = getAuthClaims();
  const [invitationCount, setInvitationCount] = useState(0);
  useEffect(() => {
    setInvitationCount(0);
    if (!isAuthenticated) return;
    let requestId = 0;
    const refresh = async () => {
      const id = ++requestId;
      try {
        const { data } = await teamService.myInvitations({ page: 1, size: 1 });
        if (id === requestId) setInvitationCount(data.totalItems ?? 0);
      } catch {
        // Keep the last known count until the next refresh.
      }
    };
    refresh();
    const timer = window.setInterval(refresh, 30000);
    window.addEventListener("focus", refresh);
    window.addEventListener("team-invitations-changed", refresh);
    return () => {
      requestId++;
      window.clearInterval(timer);
      window.removeEventListener("focus", refresh);
      window.removeEventListener("team-invitations-changed", refresh);
    };
  }, [isAuthenticated, token]);
  const invitationBadge = isAuthenticated && invitationCount > 0 && (
    <span
      className="ml-1.5 inline-flex rounded-full bg-primary px-1.5 text-xs text-primary-foreground"
      aria-label={`${invitationCount} lời mời tham gia đội đang chờ`}
    >
      {invitationCount > 99 ? "99+" : invitationCount}
    </span>
  );
  const canAccessSeasons = canManageSeasons(getAuthClaims());
  let username = authUsername;
  let email = authEmail;

  const canAccessAdmin = roles?.some((r) =>
    ["ROLE_ADMIN", "ROLE_OWNER", "ROLE_STAFF", "ADMIN", "OWNER", "STAFF"].includes(r)
  );

  const handleOpenSupportChat = () => {
    if (!getAuthClaims().isAuthenticated) {
      navigate("/login");
      return;
    }
    setChatWidgetOpen((value) => !value);
  };

  const openSupport = () => {
    if (!getAuthClaims().isAuthenticated) navigate("/login");
    else setChatWidgetOpen(true);
  };

  const [isDark, setIsDark] = useState(() => {
    if (typeof window !== "undefined") {
      return document.documentElement.classList.contains("dark") || localStorage.getItem("theme") === "dark";
    }
    return false;
  });

  useEffect(() => {
    if (!token) return;

    const fetchUserHeader = async () => {
      try {
        const response = await axiosClient.get("/users/me");
        setUserProfile(response.data);
      } catch (err) {
        console.error("Không thể tải avatar trên header:", err);
      }
    };
    fetchUserHeader();

    const handleProfileUpdated = (e) => {
      if (e.detail) {
        setUserProfile(e.detail);
      }
    };

    window.addEventListener("userProfileUpdated", handleProfileUpdated);
    return () => {
      window.removeEventListener("userProfileUpdated", handleProfileUpdated);
    };
  }, [token]);

  useEffect(() => {
    if (isDark) {
      document.documentElement.classList.add("dark");
      localStorage.setItem("theme", "dark");
    } else {
      document.documentElement.classList.remove("dark");
      localStorage.setItem("theme", "light");
    }
  }, [isDark]);

  useEffect(() => {
    setMobileOpen(false);
    setUserMenuOpen(false);
  }, [pathname]);

  const handleLogout = () => {
    setChatWidgetOpen(false);
    localStorage.removeItem("accessToken");
    localStorage.removeItem("user");
    navigate("/login");
  };

  const currentDisplayName = userProfile?.fullName || userProfile?.username || username || "Thành viên";
  const avatarUrl = userProfile?.avatarUrl;

  return (
    <div className="min-h-screen bg-background text-foreground font-sans flex flex-col antialiased">
      {/* 2. Top Navbar */}
      <header
        inert={mobileOpen}
        className="sticky top-0 z-50 border-b border-border/70 bg-card/90 backdrop-blur-md supports-[backdrop-filter]:bg-card/80"
      >
        <div className="mx-auto flex h-16 max-w-7xl items-center justify-between gap-4 px-4 sm:px-6 lg:px-8">
          <Link to="/" className="flex items-center gap-2.5 text-xl font-black tracking-tight shrink-0 group">
            <span className="hidden min-[360px]:contents">
              <img
                src="/cr72.png"
                alt="SportHub"
                className="size-8 object-contain dark:hidden transition-transform group-hover:scale-105"
              />
              <img
                src="/cr7-dark.png"
                alt="SportHub"
                className="size-8 object-contain hidden dark:block transition-transform group-hover:scale-105"
              />
            </span>
            <span className="text-foreground tracking-tighter text-lg font-black">
              SPORT<span className="text-success font-black">HUB</span>
            </span>
          </Link>

          <nav className="hidden xl:flex items-center gap-4 whitespace-nowrap" aria-label="Menu chính">
            {navLinks.map((item) => {
              const active = activePath(pathname, item.href);
              return (
                <Link
                  key={item.href}
                  to={item.href}
                  className={cn(
                    "text-xs font-bold tracking-tight transition-all relative py-1.5",
                    active
                      ? "text-foreground font-extrabold after:absolute after:bottom-0 after:left-0 after:right-0 after:h-0.5 after:bg-foreground after:rounded-full"
                      : "text-muted-foreground hover:text-foreground"
                  )}
                >
                  {item.title}
                  {item.href === "/my-teams" && invitationBadge}
                </Link>
              );
            })}
          </nav>

          <div className="flex items-center gap-1 sm:gap-3">
            <button
              onClick={() => navigate("/venues")}
              className="flex size-9 items-center justify-center rounded-full hover:bg-muted transition-colors cursor-pointer text-muted-foreground hover:text-foreground"
              aria-label="Tìm kiếm"
              title="Tìm kiếm"
            >
              <Search className="size-5" />
            </button>

            <button
              onClick={() => setIsDark((v) => !v)}
              className="flex size-9 items-center justify-center rounded-full hover:bg-muted transition-colors cursor-pointer text-muted-foreground hover:text-foreground"
              aria-label={isDark ? "Chế độ sáng" : "Chế độ tối"}
            >
              {isDark ? <Sun className="size-5" /> : <Moon className="size-5" />}
            </button>

            {isAuthenticated ? (
              <div className="relative">
                <button
                  onClick={() => setUserMenuOpen((v) => !v)}
                  aria-expanded={userMenuOpen}
                  className="flex items-center gap-2 rounded-full border border-border bg-card p-1 text-foreground transition-colors hover:bg-accent focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring cursor-pointer"
                >
                  <UserAvatar
                    src={avatarUrl}
                    name={currentDisplayName}
                    className="size-7 rounded-full object-cover border border-border text-xs"
                  />

                  <span className="text-xs font-bold hidden sm:inline-block max-w-[120px] truncate">
                    {currentDisplayName}
                  </span>
                  <ChevronDown className="size-3.5 text-muted-foreground mr-1" />
                </button>

                {userMenuOpen && (
                  <>
                    <div className="fixed inset-0 z-40" onClick={() => setUserMenuOpen(false)} />
                    <div className="absolute right-0 top-full mt-2 w-56 rounded-2xl bg-card p-2 shadow-xl border border-border z-50 text-foreground animate-in fade-in zoom-in-95 duration-100">
                      <div className="px-3 py-2 border-b border-border mb-1">
                        <p className="text-xs font-bold truncate">{currentDisplayName}</p>
                        <p className="text-[11px] text-muted-foreground truncate">
                          {userProfile?.email || email}
                        </p>
                      </div>

                      <button
                        onClick={() => navigate("/profile")}
                        className="flex items-center gap-2 rounded-lg px-3 py-2 text-xs font-medium hover:bg-accent cursor-pointer w-full text-left"
                      >
                        <User className="size-4 text-success" /> Hồ sơ cá nhân
                      </button>

                      <Link
                        to="/change-password"
                        className="flex items-center gap-2 rounded-lg px-3 py-2 text-xs font-medium hover:bg-accent cursor-pointer"
                      >
                        <KeyRound className="size-4 text-success" /> Đổi mật khẩu
                      </Link>

                      <Link
                        to="/my-bookings"
                        className="flex items-center gap-2 rounded-lg px-3 py-2 text-xs font-medium hover:bg-accent cursor-pointer"
                      >
                        <CalendarDays className="size-4 text-success" /> Lịch đặt của tôi
                      </Link>

                      <Link
                        to="/my-teams"
                        className="flex items-center gap-2 rounded-lg px-3 py-2 text-xs font-medium hover:bg-accent cursor-pointer"
                      >
                        <Users className="size-4 text-success" /> Đội của tôi
                      </Link>

                      <div className="my-1 border-t border-border" />

                      {canAccessSeasons && (
                        <Link
                          to="/admin/rank-seasons"
                          className="flex items-center gap-2 rounded-lg px-3 py-2 text-xs font-medium hover:bg-accent"
                        >
                          <Trophy className="size-4 text-success" /> Quản lý mùa xếp hạng
                        </Link>
                      )}
                      {canAccessAdmin && (
                        <Link
                          to="/admin"
                          className="flex items-center gap-2 rounded-lg px-3 py-2 text-xs font-medium hover:bg-accent cursor-pointer"
                        >
                          <Shield className="size-4 text-success" /> Trang Quản trị (Admin)
                        </Link>
                      )}

                      <button
                        onClick={handleLogout}
                        className="flex items-center gap-2 rounded-lg px-3 py-2 text-xs font-medium hover:bg-destructive/10 text-destructive cursor-pointer w-full text-left"
                      >
                        <LogOut className="size-4" /> Đăng xuất
                      </button>
                    </div>
                  </>
                )}
              </div>
            ) : (
              <div className="flex items-center gap-2">
                <Link
                  to="/login"
                  className="inline-flex items-center justify-center rounded-xl bg-foreground text-background px-4 py-2 text-xs font-extrabold shadow-sm hover:opacity-90 transition-all cursor-pointer"
                >
                  Đăng nhập
                </Link>
              </div>
            )}

            <button
              ref={drawer.openerRef}
              className="flex size-9 items-center justify-center rounded-lg hover:bg-muted xl:hidden cursor-pointer"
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
        <div className="fixed inset-0 z-50 xl:hidden">
          <div
            className="absolute inset-0 bg-black/50 backdrop-blur-sm"
            onClick={() => setMobileOpen(false)}
          />
          <aside
            ref={drawer.panelRef}
            tabIndex={-1}
            role="dialog"
            aria-modal="true"
            aria-label="Menu người dùng"
            className="absolute right-0 top-0 h-full w-72 max-w-full bg-card p-6 shadow-xl flex flex-col justify-between overflow-y-auto"
          >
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
                        "flex items-center gap-3 rounded-lg px-3 py-2.5 text-sm font-semibold transition-colors",
                        active
                          ? "bg-accent text-accent-foreground"
                          : "text-muted-foreground hover:bg-muted hover:text-foreground"
                      )}
                    >
                      {item.title}
                      {item.href === "/my-teams" && invitationBadge}
                    </Link>
                  );
                })}
              </nav>
            </div>
            {canAccessSeasons && (
              <Link
                to="/admin/rank-seasons"
                className="flex items-center gap-2 border-t pt-4 text-sm font-semibold text-foreground"
              >
                <Trophy className="size-4 text-success" /> Quản lý mùa xếp hạng
              </Link>
            )}
            {canAccessAdmin && (
              <div className="border-t pt-4">
                <Link
                  to="/admin"
                  className="flex items-center gap-2 text-xs font-semibold text-foreground mb-2"
                >
                  <Shield className="size-4 text-success" /> Chuyển sang Admin Portal
                </Link>
              </div>
            )}
          </aside>
        </div>
      )}

      {/* Main Body */}
      <main inert={mobileOpen} className="flex-1 w-full">
        <UserSupportContext.Provider value={openSupport}>{children}</UserSupportContext.Provider>
      </main>

      {/* Footer */}
      <div inert={mobileOpen}>
        <UserFooter onOpenSupport={openSupport} />
      </div>

      <SupportWidget open={chatWidgetOpen} onClose={() => setChatWidgetOpen(false)} inert={mobileOpen} />

      {/* Floating Messenger Button */}
      <button
        inert={mobileOpen}
        onClick={handleOpenSupportChat}
        data-support-launcher
        className="fixed bottom-6 right-6 z-40 flex size-12 items-center justify-center rounded-full bg-primary text-primary-foreground shadow-lg hover:scale-110 transition-transform cursor-pointer"
        title="Chat hỗ trợ nhanh"
      >
        {chatWidgetOpen ? (
          <X className="size-6 text-white" />
        ) : (
          <div className="relative">
            <svg viewBox="0 0 24 24" className="size-6 fill-current">
              <path d="M12 2C6.477 2 2 6.145 2 11.259c0 2.913 1.454 5.513 3.731 7.218v3.523l3.376-1.853c.928.257 1.905.394 2.893.394 5.523 0 10-4.145 10-9.282C22 6.145 17.523 2 12 2zm1.092 12.398l-2.553-2.724-4.981 2.724 5.48-5.817 2.617 2.724 4.917-2.724-5.48 5.817z" />
            </svg>
            <span className="absolute -top-1 -right-1 flex size-2.5 rounded-full bg-warning ring-2 ring-primary" />
          </div>
        )}
      </button>
    </div>
  );
}
