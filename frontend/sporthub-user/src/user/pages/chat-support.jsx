import { useState } from 'react';
import { Send, Clock, Phone, Mail, HelpCircle, CheckCircle2, MessageSquare } from 'lucide-react';
import { Card, CardContent } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { chatMessages } from '@/services/mock-data';

export default function UserChatSupportPage() {
  const [messages, setMessages] = useState(chatMessages);
  const [input, setInput] = useState('');

  const handleSend = (e) => {
    e.preventDefault();
    if (!input.trim()) return;

    const newMsg = {
      id: Date.now(),
      sender: 'user',
      text: input,
      time: new Date().toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit' }),
    };
    setMessages((prev) => [...prev, newMsg]);
    setInput('');

    // Admin auto reply
    setTimeout(() => {
      setMessages((prev) => [
        ...prev,
        {
          id: Date.now() + 1,
          sender: 'admin',
          text: 'SportHub đã nhận thông tin. Admin sẽ phản hồi bạn ngay lập tức!',
          time: new Date().toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit' }),
        },
      ]);
    }, 1000);
  };

  return (
    <div className="py-8">
      <div className="mx-auto max-w-6xl px-4 sm:px-6 lg:px-8 space-y-6">
        <div>
          <span className="text-[11px] font-bold text-muted-foreground uppercase tracking-widest block">
            16. CHAT VỚI ADMIN
          </span>
          <h1 className="text-2xl font-black text-foreground">Hỗ trợ SportHub</h1>
          <p className="text-xs text-muted-foreground mt-0.5">
            Chúng tôi luôn sẵn sàng hỗ trợ bạn.
          </p>
        </div>

        <div className="grid grid-cols-1 lg:grid-cols-12 gap-8 h-[650px]">
          {/* Left Column: List of conversations (Matching Mockup 16) */}
          <div className="lg:col-span-3 space-y-3">
            <Card className="rounded-2xl border-border shadow-sm h-full">
              <CardContent className="p-4 space-y-2">
                <h3 className="font-bold text-xs uppercase tracking-wider text-muted-foreground mb-3">Cuộc hội thoại</h3>

                <div className="p-3 rounded-xl bg-primary/10 border border-primary/30 cursor-pointer space-y-1">
                  <div className="flex items-center justify-between">
                    <span className="font-bold text-xs text-primary">Hỗ trợ đặt sân</span>
                    <span className="text-[10px] text-muted-foreground font-mono">14:32</span>
                  </div>
                  <p className="text-[11px] text-muted-foreground line-clamp-1">Mình đã kiểm tra, lịch sân của bạn...</p>
                </div>

                <div className="p-3 rounded-xl bg-card hover:bg-muted border border-border cursor-pointer space-y-1">
                  <div className="flex items-center justify-between">
                    <span className="font-bold text-xs text-foreground">Hỗ trợ thanh toán</span>
                    <span className="text-[10px] text-muted-foreground font-mono">18/09</span>
                  </div>
                  <p className="text-[11px] text-muted-foreground line-clamp-1">Cảm ơn bạn đã liên hệ.</p>
                </div>

                <div className="p-3 rounded-xl bg-card hover:bg-muted border border-border cursor-pointer space-y-1">
                  <div className="flex items-center justify-between">
                    <span className="font-bold text-xs text-foreground">Góp ý dịch vụ</span>
                    <span className="text-[10px] text-muted-foreground font-mono">12/09</span>
                  </div>
                  <p className="text-[11px] text-muted-foreground line-clamp-1">SportHub xin cảm ơn ý kiến của...</p>
                </div>
              </CardContent>
            </Card>
          </div>

          {/* Middle Column: Chat Window (Matching Mockup 16) */}
          <div className="lg:col-span-6 flex flex-col h-full">
            <Card className="rounded-2xl border-border shadow-sm flex-1 flex flex-col overflow-hidden">
              {/* Header */}
              <div className="p-4 border-b border-border bg-card flex items-center justify-between shrink-0">
                <div className="flex items-center gap-3">
                  <div className="flex size-9 items-center justify-center rounded-full bg-primary font-bold text-white text-xs">
                    S
                  </div>
                  <div>
                    <h3 className="font-bold text-sm text-foreground">Admin SportHub</h3>
                    <p className="text-[10px] text-emerald-600 font-semibold flex items-center gap-1">
                      <span className="size-1.5 rounded-full bg-emerald-500 animate-pulse" /> Trực tuyến
                    </p>
                  </div>
                </div>
              </div>

              {/* Chat Body */}
              <div className="flex-1 p-4 overflow-y-auto space-y-4 bg-muted/30">
                {messages.map((msg) => {
                  if (msg.sender === 'card') {
                    return (
                      <div key={msg.id} className="flex justify-start">
                        <div className="max-w-xs bg-card p-3 rounded-2xl border border-border shadow-sm space-y-2 text-xs">
                          <div className="flex items-center gap-2 border-b border-border pb-2">
                            <span className="font-bold text-primary">{msg.bookingCard.title}</span>
                          </div>
                          <p className="text-muted-foreground">{msg.bookingCard.venue}</p>
                          <p className="text-muted-foreground font-mono">{msg.bookingCard.date}</p>
                          <p className="font-bold font-mono text-[11px]">Mã đặt sân: {msg.bookingCard.bookingId}</p>
                        </div>
                      </div>
                    );
                  }

                  const isUser = msg.sender === 'user';
                  return (
                    <div key={msg.id} className={cn('flex flex-col', isUser ? 'items-end' : 'items-start')}>
                      <div
                        className={cn(
                          'max-w-sm rounded-2xl px-4 py-2.5 text-xs shadow-sm leading-relaxed',
                          isUser
                            ? 'bg-primary text-primary-foreground rounded-br-none'
                            : 'bg-card border border-border text-foreground rounded-bl-none'
                        )}
                      >
                        {msg.text}
                      </div>
                      <span className="text-[9px] text-muted-foreground font-mono mt-1 px-1">{msg.time}</span>
                    </div>
                  );
                })}
              </div>

              {/* Chat Input */}
              <form onSubmit={handleSend} className="p-3 border-t border-border bg-card flex gap-2 shrink-0">
                <Input
                  placeholder="Nhập tin nhắn..."
                  value={input}
                  onChange={(e) => setInput(e.target.value)}
                  className="bg-background text-xs"
                />
                <Button type="submit" size="sm" className="font-bold shrink-0">
                  <Send className="size-4" />
                </Button>
              </form>
            </Card>
          </div>

          {/* Right Column: Support Info (Matching Mockup 16) */}
          <div className="lg:col-span-3 space-y-4">
            <Card className="rounded-2xl border-border shadow-sm h-full">
              <CardContent className="p-5 space-y-4 text-xs">
                <h3 className="font-bold text-xs uppercase tracking-wider text-muted-foreground">Thông tin hỗ trợ</h3>

                <div className="space-y-2">
                  <span className="font-semibold text-muted-foreground block">🕒 Thời gian hỗ trợ</span>
                  <p className="font-bold text-foreground">08:00 - 22:00 (Mỗi ngày)</p>
                </div>

                <div className="space-y-2 border-t border-border pt-3">
                  <span className="font-semibold text-muted-foreground block">💬 Kênh hỗ trợ</span>
                  <p className="text-muted-foreground">Chat trực tuyến</p>
                  <p className="text-muted-foreground">Email: support@sporthub.vn</p>
                  <p className="font-bold font-mono">Hotline: 1900 1234</p>
                </div>

                <div className="space-y-2 border-t border-border pt-3">
                  <span className="font-semibold text-muted-foreground block">❓ Chủ đề hỗ trợ</span>
                  <div className="space-y-1 text-muted-foreground font-medium">
                    <p>• Đặt sân</p>
                    <p>• Thanh toán</p>
                    <p>• Hủy/đổi lịch</p>
                    <p>• Tài khoản</p>
                    <p>• Khác</p>
                  </div>
                </div>

                <div className="p-3 rounded-xl bg-primary/10 border border-primary/20 space-y-1">
                  <span className="font-bold text-primary block">👥 Đội ngũ admin thật</span>
                  <p className="text-[11px] text-muted-foreground">Luôn sẵn sàng hỗ trợ bạn nhanh chóng và tận tâm.</p>
                </div>
              </CardContent>
            </Card>
          </div>
        </div>
      </div>
    </div>
  );
}