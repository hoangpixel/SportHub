import { useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import {
  Users,
  MapPin,
  Clock,
  Calendar,
  Flame,
  ArrowRight,
  ShieldCheck,
  ChevronRight
} from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { ScrollReveal } from '@/components/shared/ScrollReveal';

export const liveOpenPlayMatches = [
  {
    id: 'op-1',
    sport: 'Cầu lông',
    sportIcon: '🏸',
    sportCode: 'badminton',
    title: 'Cầu lông đôi nam nữ — Tìm thêm 2 tay vợt',
    venue: 'Phú Thọ Sports Center',
    district: 'Quận 11, TP. HCM',
    time: '18:00 - 20:00',
    dateText: 'Tối nay',
    level: 'Trung bình',
    participants: 4,
    capacity: 6,
    fee: 60000,
    host: 'Minh Anh',
    hostAvatar: 'https://images.unsplash.com/photo-1534528741775-53994a69daeb?w=100&auto=format&fit=crop&q=80',
    perks: 'Sân thảm BWF, đã có cầu Yonex, nước suối miễn phí',
    urgency: 'Chỉ còn 2 slot',
  },
  {
    id: 'op-2',
    sport: 'Bóng đá',
    sportIcon: '⚽',
    sportCode: 'football',
    title: 'Bóng đá 5 người — Giao lưu vui vẻ sau giờ làm',
    venue: 'An Phú Sports Complex',
    district: 'TP. Thủ Đức, TP. HCM',
    time: '19:30 - 21:00',
    dateText: 'Tối nay',
    level: 'Mọi trình độ',
    participants: 8,
    capacity: 10,
    fee: 50000,
    host: 'Hoàng Nam',
    hostAvatar: 'https://images.unsplash.com/photo-1507003211169-0a1dd7228f2d?w=100&auto=format&fit=crop&q=80',
    perks: 'Cỏ nhân tạo mới, đã có áo pitch chia đội, trọng tài bắt vui',
    urgency: 'Thiếu 2 người',
  },
  {
    id: 'op-3',
    sport: 'Pickleball',
    sportIcon: '🏓',
    sportCode: 'pickleball',
    title: 'Giao lưu Pickleball Dinks & Drives (Trình 2.5 - 3.5)',
    venue: 'Saigon Pickleball Club',
    district: 'Quận 7, TP. HCM',
    time: '18:30 - 20:30',
    dateText: 'Tối nay',
    level: 'Bán chuyên',
    participants: 5,
    capacity: 8,
    fee: 80000,
    host: 'Thảo Linh',
    hostAvatar: 'https://images.unsplash.com/photo-1517841905240-472988babdf9?w=100&auto=format&fit=crop&q=80',
    perks: 'Bóng Franklin X-40, mặt sân Acrylic, giao lưu thân thiện',
    urgency: 'Còn 3 slot',
  },
  {
    id: 'op-4',
    sport: 'Tennis',
    sportIcon: '🎾',
    sportCode: 'tennis',
    title: 'Tennis đánh đôi buổi sáng — Tìm 1 đồng đội bắt cặp',
    venue: 'Kỳ Hòa Tennis Club',
    district: 'Quận 10, TP. HCM',
    time: '06:30 - 08:30',
    dateText: 'Sáng mai',
    level: 'Khá',
    participants: 3,
    capacity: 4,
    fee: 100000,
    host: 'Quốc Huy',
    hostAvatar: 'https://images.unsplash.com/photo-1500648767791-00dcc994a43e?w=100&auto=format&fit=crop&q=80',
    perks: 'Sân cứng tiêu chuẩn ATP, có nhặt bóng, trà đá giải nhiệt',
    urgency: 'Chỉ thiếu 1 người',
  },
  {
    id: 'op-5',
    sport: 'Bóng rổ',
    sportIcon: '🏀',
    sportCode: 'basketball',
    title: 'Bóng rổ 3x3 Half-Court — Đấu giao hữu tính điểm',
    venue: 'VietGoal Sports Arena',
    district: 'Quận Tân Phú, TP. HCM',
    time: '16:30 - 18:30',
    dateText: 'Chiều mai',
    level: 'Trung bình',
    participants: 4,
    capacity: 6,
    fee: 45000,
    host: 'Đức Long',
    hostAvatar: 'https://images.unsplash.com/photo-1492562080023-ab3db95bfbce?w=100&auto=format&fit=crop&q=80',
    perks: 'Sân sàn gỗ trong nhà, bảng rổ kính lực, bóng Molten xịn',
    urgency: 'Cần thêm 2 bạn',
  },
  {
    id: 'op-6',
    sport: 'Cầu lông',
    sportIcon: '🏸',
    sportCode: 'badminton',
    title: 'Cầu lông giao lưu Newbie — Học hỏi kỹ thuật cơ bản',
    venue: 'CLB Cầu Lông Tân Bình',
    district: 'Quận Tân Bình, TP. HCM',
    time: '19:00 - 21:00',
    dateText: 'Ngày mai',
    level: 'Mới bắt đầu',
    participants: 2,
    capacity: 6,
    fee: 50000,
    host: 'Ngọc Mai',
    hostAvatar: 'https://images.unsplash.com/photo-1544005313-94ddf0286df2?w=100&auto=format&fit=crop&q=80',
    perks: 'Vui vẻ không quạo, có người kèm cho người mới tập chơi',
    urgency: 'Còn 4 chỗ',
  },
];

export function OpenPlayMarquee() {
  const navigate = useNavigate();
  const [selectedMatch, setSelectedMatch] = useState(null);

  // Seamless infinite marquee items
  const marqueeItems = [...liveOpenPlayMatches, ...liveOpenPlayMatches, ...liveOpenPlayMatches];

  const handleJoinClick = () => {
    navigate('/open-play');
  };

  return (
    <section className="relative overflow-hidden py-12 lg:py-14 bg-muted/40 border-y border-border">
      {/* Header section with ScrollReveal */}
      <div className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8 mb-7">
        <ScrollReveal animation="fade-up" duration={650}>
          <div className="flex flex-col md:flex-row md:items-end justify-between gap-3">
            <div className="space-y-1.5">
              <div className="inline-flex items-center gap-2 rounded-full border border-border bg-card px-3 py-0.5 text-[11px] font-bold uppercase tracking-wider text-muted-foreground shadow-xs">
                <span className="size-2 rounded-full bg-emerald-500 animate-pulse" />
                KÈO GHÉP ĐẤU HÔM NAY
              </div>
              <h2 className="text-2xl sm:text-3xl font-extrabold tracking-tight text-foreground">
                Tìm bạn chơi cùng & Ghép kèo tức thì
              </h2>
              <p className="text-xs sm:text-sm text-muted-foreground max-w-xl">
                Không lo thiếu người. Hàng chục trận giao lưu từ phong trào đến bán chuyên được mở mỗi ngày quanh khu vực của bạn.
              </p>
            </div>

            <Link
              to="/open-play"
              className="inline-flex items-center gap-1 text-xs font-bold text-foreground hover:underline whitespace-nowrap self-start md:self-auto"
            >
              <span>Xem tất cả kèo</span>
              <ArrowRight className="size-3.5 shrink-0" />
            </Link>
          </div>
        </ScrollReveal>
      </div>

      {/* Marquee Scroller Wrapper with Soft Edge Fade and ScrollReveal */}
      <ScrollReveal animation="fade-up" delay={120} duration={750}>
        <div className="relative w-full overflow-hidden [mask-image:linear-gradient(to_right,transparent,white_4%,white_96%,transparent)]">
          <div
            className="flex gap-5 sm:gap-6 w-max marquee-track hover:[animation-play-state:paused] py-3 cursor-pointer"
            style={{ '--speed': '55s' }}
          >
            {marqueeItems.map((match, index) => {
              const slotsLeft = match.capacity - match.participants;
              const progressPercent = Math.round((match.participants / match.capacity) * 100);

              return (
                <div
                  key={`${match.id}-${index}`}
                  onClick={() => setSelectedMatch(match)}
                  className="group relative w-[320px] sm:w-[380px] lg:w-[410px] shrink-0 transition-transform duration-200 hover:-translate-y-1.5"
                >
                  <div className="relative rounded-2xl p-5 sm:p-6 border border-border bg-card hover:border-foreground/40 shadow-xs hover:shadow-md transition-all flex flex-col justify-between h-full space-y-4">
                    {/* Top Bar: Sport Tag & Urgency Badge */}
                    <div className="flex items-center justify-between gap-2">
                      <div className="flex items-center gap-2">
                        <span className="text-xs font-bold px-2.5 py-1 rounded-full bg-muted border border-border text-foreground flex items-center gap-1.5 shadow-2xs">
                          <span className="text-sm">{match.sportIcon}</span> {match.sport}
                        </span>
                        <span className="text-xs font-semibold text-muted-foreground bg-muted/60 px-2 py-0.5 rounded-md">
                          {match.level}
                        </span>
                      </div>

                      <span className="text-xs font-black text-amber-800 dark:text-amber-300 bg-gradient-to-r from-amber-500/20 via-orange-500/20 to-red-500/15 border border-amber-500/40 dark:border-amber-400/40 px-3 py-1 rounded-full flex items-center gap-1.5 shadow-xs">
                        <Flame className="size-3.5 text-orange-500 fill-orange-500 shrink-0 animate-pulse" />
                        <span>{match.urgency}</span>
                      </span>
                    </div>

                    {/* Title & Location */}
                    <div className="space-y-2">
                      <h3 className="font-extrabold text-base sm:text-lg text-foreground line-clamp-2 leading-snug group-hover:underline">
                        {match.title}
                      </h3>

                      <div className="space-y-1.5 text-xs sm:text-[13px] text-muted-foreground pt-0.5">
                        <p className="flex items-center gap-2 font-medium text-foreground/90 truncate">
                          <MapPin className="size-3.5 text-muted-foreground shrink-0" />
                          <span className="truncate font-semibold">{match.venue}</span>
                          <span className="text-xs text-muted-foreground shrink-0">({match.district})</span>
                        </p>
                        <p className="flex items-center gap-2 text-xs">
                          <Clock className="size-3.5 text-muted-foreground shrink-0" />
                          <span className="font-bold text-foreground">{match.dateText}</span>
                          <span>·</span>
                          <span className="font-mono font-semibold">{match.time}</span>
                        </p>
                      </div>

                      {/* Perks Preview */}
                      <p className="text-[11px] text-muted-foreground line-clamp-1 italic bg-muted/40 px-2.5 py-1 rounded-lg border border-border/60">
                        ✨ {match.perks}
                      </p>
                    </div>

                    {/* Slot Progress Bar */}
                    <div className="space-y-1.5 pt-3 border-t border-border">
                      <div className="flex items-center justify-between text-xs">
                        <span className="text-muted-foreground flex items-center gap-1.5 font-medium">
                          <Users className="size-3.5 text-muted-foreground" /> Chỗ đã đăng ký:
                        </span>
                        <span className="font-mono font-bold text-foreground text-xs sm:text-sm">
                          {match.participants}/{match.capacity} người
                        </span>
                      </div>
                      <div className="w-full bg-muted rounded-full h-1.5 overflow-hidden">
                        <div
                          className="bg-primary h-full rounded-full transition-all"
                          style={{ width: `${progressPercent}%` }}
                        />
                      </div>
                    </div>

                    {/* Bottom Bar: Host & Fee */}
                    <div className="flex items-center justify-between pt-3 border-t border-border">
                      <div className="flex items-center gap-2.5">
                        <img
                          src={match.hostAvatar}
                          alt={match.host}
                          className="size-8 rounded-full object-cover border border-border"
                        />
                        <div>
                          <span className="text-[10px] uppercase font-semibold text-muted-foreground block leading-tight">Chủ kèo</span>
                          <span className="text-xs sm:text-sm font-bold text-foreground leading-tight">{match.host}</span>
                        </div>
                      </div>

                      <div className="text-right">
                        <span className="text-[10px] uppercase font-semibold text-muted-foreground block leading-tight">Phí tham gia</span>
                        <span className="text-sm sm:text-base font-black font-mono text-foreground leading-tight">
                          {match.fee.toLocaleString('vi-VN')}đ
                          <span className="text-xs font-normal text-muted-foreground">/người</span>
                        </span>
                      </div>
                    </div>
                  </div>
                </div>
              );
            })}
          </div>
        </div>
      </ScrollReveal>

      {/* Quick Details Modal */}
      {selectedMatch && (
        <Dialog open={Boolean(selectedMatch)} onOpenChange={() => setSelectedMatch(null)}>
          <DialogContent className="sm:max-w-md rounded-2xl p-6 bg-card border border-border shadow-xl">
            <DialogHeader className="text-left space-y-2">
              <div className="flex items-center justify-between gap-2">
                <span className="text-xs font-bold px-2.5 py-0.5 rounded-full border border-border bg-muted text-foreground flex items-center gap-1">
                  <span>{selectedMatch.sportIcon}</span> {selectedMatch.sport}
                </span>
                <span className="text-xs font-black text-amber-800 dark:text-amber-300 bg-gradient-to-r from-amber-500/20 via-orange-500/20 to-red-500/15 border border-amber-500/40 dark:border-amber-400/40 px-3 py-1 rounded-full flex items-center gap-1.5 shadow-xs">
                  <Flame className="size-3.5 text-orange-500 fill-orange-500 shrink-0 animate-pulse" /> {selectedMatch.urgency}
                </span>
              </div>
              <DialogTitle className="text-lg font-bold text-foreground">
                {selectedMatch.title}
              </DialogTitle>
            </DialogHeader>

            <div className="space-y-4 pt-2">
              <div className="p-4 rounded-xl bg-muted/50 border border-border space-y-2 text-xs">
                <div className="flex items-start gap-2">
                  <MapPin className="size-4 text-muted-foreground shrink-0 mt-0.5" />
                  <div>
                    <span className="font-bold text-foreground block text-sm">{selectedMatch.venue}</span>
                    <span className="text-muted-foreground">{selectedMatch.district}</span>
                  </div>
                </div>

                <div className="flex items-center gap-2 pt-2 border-t border-border">
                  <Calendar className="size-4 text-muted-foreground shrink-0" />
                  <div>
                    <span className="font-semibold text-foreground">{selectedMatch.dateText}</span>
                    <span className="text-muted-foreground"> ({selectedMatch.time})</span>
                  </div>
                </div>

                <div className="flex items-center gap-2 pt-2 border-t border-border">
                  <ShieldCheck className="size-4 text-emerald-600 shrink-0" />
                  <span className="text-muted-foreground">{selectedMatch.perks}</span>
                </div>
              </div>

              {/* Progress & Slots */}
              <div className="p-3.5 rounded-xl bg-muted/40 border border-border space-y-2">
                <div className="flex items-center justify-between text-xs">
                  <span className="font-bold text-foreground">Tiến độ ghép kèo</span>
                  <span className="font-mono font-bold text-foreground">
                    {selectedMatch.participants}/{selectedMatch.capacity} slot
                  </span>
                </div>
                <div className="w-full bg-muted rounded-full h-1.5 overflow-hidden">
                  <div
                    className="bg-primary h-full rounded-full"
                    style={{ width: `${Math.round((selectedMatch.participants / selectedMatch.capacity) * 100)}%` }}
                  />
                </div>
                <p className="text-[11px] text-muted-foreground">
                  Hiện còn trống <strong className="text-foreground">{selectedMatch.capacity - selectedMatch.participants} chỗ</strong>. Đăng ký sớm để giữ vị trí thi đấu.
                </p>
              </div>

              {/* Host & Fee */}
              <div className="flex items-center justify-between p-3.5 rounded-xl border border-border">
                <div className="flex items-center gap-2.5">
                  <img
                    src={selectedMatch.hostAvatar}
                    alt={selectedMatch.host}
                    className="size-8 rounded-full object-cover border border-border"
                  />
                  <div>
                    <span className="text-[10px] text-muted-foreground uppercase font-semibold block">Người tạo kèo</span>
                    <span className="text-xs font-bold text-foreground">{selectedMatch.host}</span>
                  </div>
                </div>
                <div className="text-right">
                  <span className="text-[10px] text-muted-foreground block">Chi phí</span>
                  <span className="text-base font-extrabold font-mono text-foreground">
                    {selectedMatch.fee.toLocaleString('vi-VN')}đ
                  </span>
                </div>
              </div>

              {/* CTA Buttons */}
              <div className="pt-2 flex gap-3">
                <Button
                  variant="outline"
                  onClick={() => setSelectedMatch(null)}
                  className="w-1/3 rounded-full font-bold cursor-pointer border-border hover:bg-muted"
                >
                  Đóng
                </Button>
                <Button
                  onClick={handleJoinClick}
                  className="w-2/3 rounded-full font-bold bg-foreground text-background hover:bg-foreground/90 shadow-xs cursor-pointer"
                >
                  Tham gia kèo này →
                </Button>
              </div>
            </div>
          </DialogContent>
        </Dialog>
      )}
    </section>
  );
}
