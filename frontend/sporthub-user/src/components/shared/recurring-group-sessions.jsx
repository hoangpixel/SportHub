import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { Button } from '@/components/ui/button';
import { recurringApi } from '@/services/recurringBookingService';

const labels = { PENDING: 'Chờ thanh toán', CONFIRMED: 'Đã xác nhận', COMPLETED: 'Hoàn tất', CANCELLED: 'Đã hủy', EXPIRED: 'Đã hết hạn' };

export function GroupSessions({ groupId, customer = false }) {
  const [detail, setDetail] = useState(null);
  const [error, setError] = useState('');
  useEffect(() => {
    let active = true;
    recurringApi.group(groupId).then(value => { if (active) setDetail(value); })
      .catch(failure => { if (active) setError(failure.response?.data?.message || 'Không tải được danh sách từng buổi.'); });
    return () => { active = false; };
  }, [groupId]);
  if (error) return <p role="alert" className="text-sm text-destructive">{error}</p>;
  if (!detail) return <p role="status" className="text-sm text-muted-foreground">Đang tải từng buổi…</p>;
  const { group, sessions } = detail;
  return <div className="space-y-2 rounded-xl border p-4">
    <p className="font-semibold">Nhóm đặt sân #{group.id} · {labels[group.status] || group.status}</p>
    {customer && group.status === 'PENDING' && <Button asChild size="sm"><Link to={`/payment?bookingGroupId=${group.id}`}>Thanh toán nhóm</Link></Button>}
    {sessions.map(session => <div key={session.id} className="flex flex-wrap items-center justify-between gap-2 border-t pt-2 text-sm">
      <span>{session.bookingDate?.slice(0, 10)} · {labels[session.status] || session.status} · {Number(session.totalAmount).toLocaleString('vi-VN')} ₫</span>
      {customer && (session.canReview || session.review) && <Button asChild size="sm" variant="outline">
        <Link to={`/review-court?bookingId=${session.id}`}>{session.review ? 'Xem đánh giá' : 'Đánh giá'}</Link>
      </Button>}
    </div>)}
  </div>;
}
