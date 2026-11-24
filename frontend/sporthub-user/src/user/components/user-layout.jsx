import { useLocation, Link, useNavigate } from 'react-router-dom';
import { useState, useEffect } from 'react';
import {
  Search, Bell, User, Menu, X, Moon, Sun, ChevronDown, Send,
  LogOut, Shield, KeyRound, CalendarDays, Users, Trophy
} from 'lucide-react';
import { cn } from '@/services/utils';
import { jwtDecode } from "jwt-decode";
import { getAuthClaims } from '@/services/authz';
import { canManageSeasons } from '@/services/season-contract';
import axiosClient from '@/config/axiosClient';
import teamService from '@/services/teamService';
import { UserFooter } from './user-footer';
import { useDrawerFocus } from '@/hooks/use-drawer-focus';

const navLinks = [
  { title: 'Bảng xếp hạng', href: '/leaderboard' },
  { title: 'Khám phá', href: '/' },
  { title: 'Đặt sân', href: '/venues' },
  { title: 'Tìm kèo', href: '/open-play' },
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
  const drawer = useDrawerFocus(mobileOpen, () => setMobileOpen(false));
  useEffect(() => {
    const desktop=window.matchMedia('(min-width: 1280px)');
    const closeOnDesktop=()=>{if(desktop.matches)setMobileOpen(false);};
    desktop.addEventListener('change',closeOnDesktop);return ()=>desktop.removeEventListener('change',closeOnDesktop);
  },[]);
  const [userMenuOpen, setUserMenuOpen] = useState(false);
  const [chatWidgetOpen, setChatWidgetOpen] = useState(false);
  const [chatInput, setChatInput] = useState('');

  const [userProfile, setUserProfile] = useState(null);

  // 1. Lấy thông tin xác thực từ token và auth claims
  const token = typeof window !== 'undefined' ? localStorage.getItem('accessToken') : null;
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
    window.addEventListener('focus', refresh);
    window.addEventListener('team-invitations-changed', refresh);
    return () => {
      requestId++;
      window.clearInterval(timer);
      window.removeEventListener('focus', refresh);
      window.removeEventListener('team-invitations-changed', refresh);
    };
  }, [isAuthenticated, token]);
  const invitationBadge = isAuthenticated && invitationCount > 0 && (
    <span className="ml-1.5 inline-flex rounded-full bg-primary px-1.5 text-xs text-primary-foreground"
      aria-label={`${invitationCount} lời mời tham gia đội đang chờ`}>{invitationCount > 99 ? '99+' : invitationCount}</span>
  );
  const canAccessSeasons = canManageSeasons(getAuthClaims());
  let username = authUsername;
  let email = authEmail;

  const canAccessAdmin = roles?.some((r) =>
    ['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF', 'ADMIN', 'OWNER', 'STAFF'].includes(r)
  );

  // =========================================================================
  // DỮ LIỆU MOCK HỖ TRỢ TRỰC TUYẾN (DÙNG ĐỂ TEST GIAO DIỆN & GỬI BẠN LÀM API)
  // =========================================================================
  const [supportConversations, setSupportConversations] = useState([
    { id: 101, subject: 'Đặt sân', status: 'IN_PROGRESS' },
    { id: 102, subject: 'Thanh toán', status: 'CLOSED' }
  ]);

  const [mockMessagesDb, setMockMessagesDb] = useState({
    101: [
      {
        id: 1,
        content: 'Chào bạn! SportHub có thể hỗ trợ gì về lịch đặt sân cho bạn hôm nay ạ?',
        sentAt: new Date(Date.now() - 1000 * 60 * 15).toISOString(),
        sender: {
          username: 'staff_thuy',
          fullName: 'Nguyễn Thu Thủy (CSKH)',
          phone: '0912 345 678',
          roles: ['ROLE_STAFF']
        }
      },
      {
        id: 2,
        content: 'Mình muốn hỏi về việc dời lịch đặt sân tennis tối nay sang ngày mai được không ạ?',
        sentAt: new Date(Date.now() - 1000 * 60 * 10).toISOString(),
        sender: {
          username: username || 'current_user',
          fullName: userProfile?.fullName || username,
          roles: ['ROLE_USER']
        }
      },
      {
        id: 3,
        content: 'Dạ hoàn toàn được bạn nhé! Bạn vui lòng cung cấp mã đơn hoặc số điện thoại đặt sân để mình kiểm tra khung giờ trống nha.',
        sentAt: new Date(Date.now() - 1000 * 60 * 5).toISOString(),
        sender: {
          username: 'admin_sporthub',
          fullName: 'Trần Văn Bảo (Quản lý)',
          phone: '0988 776 655',
          roles: ['ROLE_ADMIN']
        }
      }
    ],
    102: [
      {
        id: 4,
        content: 'Đơn hàng SH20092601 của bạn đã được hệ thống xác nhận thanh toán thành công qua VNPay.',
        sentAt: new Date(Date.now() - 1000 * 60 * 60 * 24).toISOString(),
        sender: {
          username: 'system_accountant',
          fullName: 'Kế toán SportHub',
          phone: '028 7300 8888',
          roles: ['ROLE_STAFF']
        }
      }
    ]
  });

  const [supportConversationId, setSupportConversationId] = useState(101);
  const [widgetMessages, setWidgetMessages] = useState([]);
  const [newSupportMode, setNewSupportMode] = useState(false);
  const [supportSubject, setSupportSubject] = useState('Đặt sân');

  const activeConversation = supportConversations.find((item) => item.id === supportConversationId) || null;

  function getSupportRoleLabel(roles = []) {
    if (roles.includes('ADMIN') || roles.includes('ROLE_ADMIN')) return 'Admin';
    if (roles.includes('STAFF') || roles.includes('ROLE_STAFF')) return 'Nhân viên hỗ trợ';
    if (roles.includes('OWNER') || roles.includes('ROLE_OWNER')) return 'Chủ sân';
    return 'Thành viên';
  }

  // Load tin nhắn tương ứng với cuộc hội thoại đang chọn
  useEffect(() => {
    if (supportConversationId && mockMessagesDb[supportConversationId]) {
      setWidgetMessages(mockMessagesDb[supportConversationId]);
    } else {
      setWidgetMessages([]);
    }
  }, [supportConversationId, mockMessagesDb]);

  const handleSelectSupportConversation = (conversationId) => {
    const id = Number(conversationId);
    setSupportConversationId(id);
    setNewSupportMode(false);
  };

  const handleNewSupportConversation = () => {
    setSupportConversationId(null);
    setWidgetMessages([]);
    setNewSupportMode(true);
    setSupportSubject('Đặt sân');
  };

  const handleOpenSupportChat = () => {
    if (!isAuthenticated) {
      navigate('/login');
      return;
    }
    setChatWidgetOpen((v) => !v);
  };

  // Mock gửi tin nhắn và tự động phản hồi
  const handleSendWidgetMsg = (e) => {
    e.preventDefault();
    const content = chatInput.trim();
    if (!content) return;

    let targetConvId = supportConversationId;

    // Nếu đang tạo yêu cầu mới
    if (!targetConvId) {
      targetConvId = Date.now();
      const newConv = {
        id: targetConvId,
        subject: supportSubject,
        status: 'OPEN'
      };
      setSupportConversations((prev) => [newConv, ...prev]);
      setSupportConversationId(targetConvId);
      setNewSupportMode(false);
    }

    // Tạo tin nhắn của user
    const userMsg = {
      id: Date.now(),
      content: content,
      sentAt: new Date().toISOString(),
      sender: {
        username: username || 'current_user',
        fullName: userProfile?.fullName || username,
        roles: ['ROLE_USER']
      }
    };

    setMockMessagesDb((prev) => ({
      ...prev,
      [targetConvId]: [...(prev[targetConvId] || []), userMsg]
    }));
    setChatInput('');

    // Mock giả lập nhân viên trả lời sau 1 giây
    setTimeout(() => {
      const staffReply = {
        id: Date.now() + 1,
        content: `SportHub đã tiếp nhận yêu cầu về "${supportSubject}". Nhân viên phụ trách sẽ hỗ trợ bạn ngay lập tức!`,
        sentAt: new Date().toISOString(),
        sender: {
          username: 'staff_hotline',
          fullName: 'Lê Minh Trí (Trực ca)',
          phone: '0903 999 888',
          roles: ['ROLE_STAFF']
        }
      };

      setMockMessagesDb((prev) => ({
        ...prev,
        [targetConvId]: [...(prev[targetConvId] || []), staffReply]
      }));
    }, 1000);
  };

  // =========================================================================

  const [isDark, setIsDark] = useState(() => {
    if (typeof window !== 'undefined') {
      return (
        document.documentElement.classList.contains('dark') ||
        localStorage.getItem('theme') === 'dark'
      );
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

    window.addEventListener('userProfileUpdated', handleProfileUpdated);
    return () => {
      window.removeEventListener('userProfileUpdated', handleProfileUpdated);
    };
  }, [token]);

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

  const handleLogout = () => {
    localStorage.removeItem("accessToken");
    localStorage.removeItem("user");
    navigate("/login");
  };

  const currentDisplayName = userProfile?.fullName || userProfile?.username || username || "Thành viên";
  const avatarUrl = userProfile?.avatarUrl;

  return (
    <div className="min-h-screen bg-background text-foreground font-sans flex flex-col antialiased">

      {/* 2. Top Navbar */}
      <header inert={mobileOpen} className="sticky top-0 z-50 border-b border-border/70 bg-card/90 backdrop-blur-md supports-[backdrop-filter]:bg-card/80">
        <div className="mx-auto flex h-16 max-w-7xl items-center justify-between gap-4 px-4 sm:px-6 lg:px-8">

          <Link to="/" className="flex items-center gap-2.5 text-xl font-black tracking-tight shrink-0 group">
            <span className="hidden min-[360px]:contents"><img src="/cr72.png" alt="SportHub" className="size-8 object-contain dark:hidden transition-transform group-hover:scale-105" />
            <img src="/cr7-dark.png" alt="SportHub" className="size-8 object-contain hidden dark:block transition-transform group-hover:scale-105" /></span>
            <span className="text-foreground tracking-tighter text-lg font-black">
              SPORT<span className="text-primary font-black">HUB</span>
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
                    'text-xs font-bold tracking-tight transition-all relative py-1.5',
                    active
                      ? 'text-foreground font-extrabold after:absolute after:bottom-0 after:left-0 after:right-0 after:h-0.5 after:bg-foreground after:rounded-full'
                      : 'text-muted-foreground hover:text-foreground'
                  )}
                >
                  {item.title}
                  {item.href === '/my-teams' && invitationBadge}
                </Link>
              );
            })}
          </nav>

          <div className="flex items-center gap-1 sm:gap-3">
            <button
              onClick={() => navigate('/venues')}
              className="flex size-9 items-center justify-center rounded-full hover:bg-muted transition-colors cursor-pointer text-muted-foreground hover:text-foreground"
              aria-label="Tìm kiếm"
              title="Tìm kiếm"
            >
              <Search className="size-5" />
            </button>

            <button
              onClick={() => setIsDark((v) => !v)}
              className="flex size-9 items-center justify-center rounded-full hover:bg-muted transition-colors cursor-pointer text-muted-foreground hover:text-foreground"
              aria-label={isDark ? 'Chế độ sáng' : 'Chế độ tối'}
            >
              {isDark ? <Sun className="size-5 text-amber-400" /> : <Moon className="size-5" />}
            </button>

            {isAuthenticated ? (
              <div className="relative">
                <button
                  onClick={() => setUserMenuOpen((v) => !v)}
                  className="flex items-center gap-2 rounded-full p-1 hover:bg-muted transition-colors cursor-pointer border border-border/60"
                >
                  {avatarUrl ? (
                    <img
                      src={avatarUrl}
                      alt="Avatar"
                      className="size-7 rounded-full object-cover border border-border"
                    />
                  ) : (
                    <div className="flex size-7 items-center justify-center rounded-full bg-primary text-xs font-bold text-primary-foreground">
                      {username?.charAt(0)?.toUpperCase() || "A"}
                    </div>
                  )}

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
                        <p className="text-[11px] text-muted-foreground truncate">{userProfile?.email || email}</p>
                      </div>

                      <button
                        onClick={() => navigate('/profile')}
                        className="flex items-center gap-2 rounded-lg px-3 py-2 text-xs font-medium hover:bg-accent cursor-pointer w-full text-left"
                      >
                        <User className="size-4 text-primary" /> Hồ sơ cá nhân
                      </button>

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

                      {canAccessSeasons && <Link to="/admin/rank-seasons" className="flex items-center gap-2 rounded-lg px-3 py-2 text-xs font-medium hover:bg-accent text-primary"><Trophy className="size-4"/> Quản lý mùa xếp hạng</Link>}
                      {canAccessAdmin && (
                        <Link
                          to="/admin"
                          className="flex items-center gap-2 rounded-lg px-3 py-2 text-xs font-medium hover:bg-accent text-amber-800 dark:text-amber-400 cursor-pointer"
                        >
                          <Shield className="size-4" /> Trang Quản trị (Admin)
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
          <div className="absolute inset-0 bg-black/50 backdrop-blur-sm" onClick={() => setMobileOpen(false)} />
          <aside ref={drawer.panelRef} tabIndex={-1} role="dialog" aria-modal="true" aria-label="Menu người dùng" className="absolute right-0 top-0 h-full w-72 max-w-full bg-card p-6 shadow-xl flex flex-col justify-between overflow-y-auto">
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
                      {item.href === '/my-teams' && invitationBadge}
                    </Link>
                  );
                })}
              </nav>
            </div>
            {canAccessSeasons && <Link to="/admin/rank-seasons" className="flex items-center gap-2 border-t pt-4 text-sm font-semibold text-primary"><Trophy className="size-4"/> Quản lý mùa xếp hạng</Link>}
            {canAccessAdmin && (
              <div className="border-t pt-4">
                <Link
                  to="/admin"
                  className="flex items-center gap-2 text-xs font-semibold text-amber-800 mb-2"
                >
                  <Shield className="size-4" /> Chuyển sang Admin Portal
                </Link>
              </div>
            )}
          </aside>
        </div>
      )}

      {/* Main Body */}
      <main inert={mobileOpen} className="flex-1 w-full">
        {children}
      </main>

      {/* Footer */}
      <div inert={mobileOpen}><UserFooter /></div>

      {/* FLOATING CHAT WIDGET POPUP OVERLAY */}
      {chatWidgetOpen && (
        <div inert={mobileOpen} className="fixed bottom-20 right-6 z-50 w-80 sm:w-96 rounded-2xl bg-card border border-border shadow-2xl overflow-hidden flex flex-col h-[480px] animate-in fade-in slide-in-from-bottom-5 duration-200">
          <div className="p-3.5 bg-primary text-primary-foreground flex items-center justify-between shrink-0 shadow-sm">
            <div className="flex items-center gap-2.5">
              <div className="flex size-8 items-center justify-center rounded-full bg-white/20 font-bold text-white text-xs border border-white/30">AD</div>
              <div>
                <h4 className="font-bold text-xs leading-tight text-white">SportHub Support</h4>
                <p className="text-[10px] text-white/80 flex items-center gap-1 font-medium"><span className="size-1.5 rounded-full bg-emerald-400" /> Trực tuyến hỗ trợ</p>
              </div>
            </div>

            <button onClick={() => setChatWidgetOpen(false)} className="p-1 rounded-md hover:bg-white/10 text-white/90 hover:text-white transition cursor-pointer" title="Đóng">
              <X className="size-4" />
            </button>
          </div>

          <div className="border-b border-border bg-card p-2.5">
            <div className="flex gap-2">
              <select value={supportConversationId || ''} onChange={(e) => handleSelectSupportConversation(e.target.value)} className="min-w-0 flex-1 rounded-lg border border-border bg-background px-2 py-1.5 text-[11px]">
                <option value="" disabled>Chọn yêu cầu hỗ trợ</option>
                {supportConversations.map((conversation) => (
                  <option key={conversation.id} value={conversation.id}>
                    #{conversation.id} - {conversation.subject} - {conversation.status}
                  </option>
                ))}
              </select>

              <button type="button" onClick={handleNewSupportConversation} className="rounded-lg bg-primary px-2.5 py-1.5 text-[11px] font-bold text-primary-foreground cursor-pointer">
                + Mới
              </button>
            </div>

            {newSupportMode && (
              <select value={supportSubject} onChange={(e) => setSupportSubject(e.target.value)} className="mt-2 w-full rounded-lg border border-border bg-background px-2 py-1.5 text-[11px]">
                <option value="Đặt sân">Đặt sân</option>
                <option value="Thanh toán">Thanh toán</option>
                <option value="Mã giảm giá">Mã giảm giá</option>
                <option value="Giải đấu">Giải đấu</option>
                <option value="Tài khoản">Tài khoản</option>
                <option value="Khác">Khác</option>
              </select>
            )}
          </div>

          <div className="flex-1 p-3.5 overflow-y-auto space-y-3 bg-muted/20 text-xs">
            {widgetMessages.map((m) => {
              const isUser = m.sender?.username === username;
              const senderName = m.sender?.fullName || m.sender?.username || 'SportHub';

              return (
                <div key={m.id} className={cn('flex flex-col', isUser ? 'items-end' : 'items-start')}>
                  <div className={cn('max-w-[82%] rounded-2xl px-3.5 py-2 text-xs shadow-sm leading-relaxed', isUser ? 'bg-primary text-primary-foreground rounded-br-none' : 'bg-card border border-border text-foreground rounded-bl-none')}>
                    {m.content}
                  </div>
                  {!isUser && (
                    <span className="text-[10px] text-muted-foreground mt-1 px-1">
                      {senderName} - {m.sender?.phone || 'Chưa cập nhật SĐT'} - {getSupportRoleLabel(m.sender?.roles)}
                    </span>
                  )}
                  <span className="text-[9px] text-muted-foreground font-mono mt-0.5 px-1">
                    {m.sentAt ? new Date(m.sentAt).toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit' }) : ''}
                  </span>
                </div>
              );
            })}
          </div>

          <div className="px-3 py-1.5 bg-card border-t border-border/50 flex gap-1.5 overflow-x-auto text-[10px] shrink-0">
            <button
              onClick={() => setChatInput('Hỗ trợ đổi lịch sân bóng')}
              className="px-2.5 py-1 rounded-full bg-muted hover:bg-primary/10 hover:text-primary transition shrink-0 font-medium cursor-pointer"
            >
              Hỏi đặt sân
            </button>
            <button
              onClick={() => setChatInput('Kiểm tra thanh toán đơn SH20092601')}
              className="px-2.5 py-1 rounded-full bg-muted hover:bg-primary/10 hover:text-primary transition shrink-0 font-medium cursor-pointer"
            >
              Hỗ trợ thanh toán
            </button>
          </div>

          {activeConversation?.status === 'CLOSED' && !newSupportMode ? (
            <div className="border-t border-border bg-card p-3 text-center">
              <p className="text-xs text-muted-foreground">Yêu cầu này đã được đóng.</p>
              <button type="button" onClick={handleNewSupportConversation} className="mt-2 text-xs font-bold text-primary hover:underline cursor-pointer">
                Tạo yêu cầu hỗ trợ mới
              </button>
            </div>
          ) : (
            <form onSubmit={handleSendWidgetMsg} className="p-2.5 border-t border-border bg-card flex items-center gap-1.5 shrink-0">
              <input
                type="text"
                placeholder={newSupportMode ? `Nhập nội dung về ${supportSubject}...` : 'Nhập tin nhắn...'}
                value={chatInput}
                onChange={(e) => setChatInput(e.target.value)}
                className="flex-1 bg-muted/50 border border-border rounded-xl px-3 py-2 text-xs focus:outline-none focus:ring-1 focus:ring-primary text-foreground"
              />
              <button type="submit" className="flex size-8 items-center justify-center rounded-xl bg-primary text-primary-foreground hover:brightness-110 transition shrink-0 cursor-pointer shadow-sm">
                <Send className="size-3.5" />
              </button>
            </form>
          )}
        </div>
      )}

      {/* Floating Messenger Button */}
      <button
        inert={mobileOpen}
        onClick={handleOpenSupportChat}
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
            <span className="absolute -top-1 -right-1 flex size-2.5 rounded-full bg-amber-400 ring-2 ring-primary" />
          </div>
        )}
      </button>
    </div>
  );
}
