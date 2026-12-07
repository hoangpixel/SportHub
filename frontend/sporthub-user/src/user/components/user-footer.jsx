import { Link } from 'react-router-dom';
import { ArrowRight, MessageCircle, Users } from 'lucide-react';

const footerGroups = [
  {
    title: "Khám phá",
    links: [
      { label: "Tìm và đặt sân", to: "/venues" },
      { label: "Tìm kèo Open Play", to: "/open-play" },
      { label: "Giải đấu thể thao", to: "/tournaments" },
    ],
  },
  {
    title: "Dành cho bạn",
    links: [
      { label: "Đội của tôi", to: "/my-teams" },
      { label: "Lịch đặt của tôi", to: "/my-bookings" },
      { label: "Hồ sơ cá nhân", to: "/profile" },
    ],
  },
];

export function UserFooter({ onOpenSupport }) {
  return (
    <footer className="mt-auto border-t border-border bg-card">
      <div className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8">
        <div className="grid gap-8 py-10 sm:grid-cols-2 lg:grid-cols-[1.5fr_1fr_1fr_1.2fr] lg:gap-10 lg:py-12">
          <div className="space-y-4">
            <Link
              to="/"
              aria-label="SportHub — Trang chủ"
              className="inline-flex items-center gap-2.5 rounded-md focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-foreground"
            >
              <img src="/cr72.png" alt="" className="size-8 object-contain dark:hidden" />
              <img src="/cr7-dark.png" alt="" className="hidden size-8 object-contain dark:block" />
              <span className="text-xl font-black tracking-tighter">
                SPORT<span className="text-primary font-black">HUB</span>
              </span>
            </Link>
            <p className="max-w-xs text-xs leading-relaxed text-muted-foreground">
              Nền tảng đặt sân thể thao thông minh chuẩn thi đấu. Kết nối vận động viên, tối ưu khung giờ và
              cùng nhau so tài.
            </p>
            <div className="inline-flex items-center gap-2 text-[11px] font-bold text-muted-foreground uppercase tracking-wider bg-muted/80 px-3 py-1 rounded-full border border-border/60">
              <span className="size-1.5 rounded-full bg-emerald-500" /> Chơi hết mình • Mọi lúc • Mọi nơi
            </div>
          </div>
          {footerGroups.map((group) => (
            <nav key={group.title} aria-label={"Liên kết cuối trang — " + group.title}>
              <h2 className="mb-4 text-sm font-bold">{group.title}</h2>
              <ul className="space-y-3">
                {group.links.map((link) => (
                  <li key={link.to}>
                    <Link
                      to={link.to}
                      className="rounded-sm text-sm text-muted-foreground transition-colors hover:text-primary focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary"
                    >
                      {link.label}
                    </Link>
                  </li>
                ))}
              </ul>
            </nav>
          ))}
          <div className="space-y-4">
            <h2 className="text-sm font-bold">Cần hỗ trợ?</h2>
            <p className="text-sm leading-6 text-muted-foreground">
              Bạn có câu hỏi về đặt sân hoặc tài khoản? Gửi tin nhắn cho đội ngũ SportHub.
            </p>
            <button
              type="button"
              onClick={onOpenSupport}
              className="inline-flex items-center gap-2 rounded-xl border border-border bg-foreground text-background px-4 py-2.5 text-xs font-extrabold transition-all hover:opacity-90 shadow-sm"
            >
              <MessageCircle className="size-4" aria-hidden="true" />
              {" Liên hệ hỗ trợ "}
              <ArrowRight className="size-4" aria-hidden="true" />
            </button>
          </div>
        </div>
        <div className="flex flex-col gap-2 border-t border-border py-5 pb-24 text-xs text-muted-foreground sm:flex-row sm:items-center sm:justify-between sm:pb-5 sm:pr-16">
          <p>© {new Date().getFullYear()} SportHub. Bảo lưu mọi quyền.</p>
          <p>Thể thao kết nối mọi người.</p>
        </div>
      </div>
    </footer>
  );
}
