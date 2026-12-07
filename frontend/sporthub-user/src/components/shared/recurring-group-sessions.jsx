import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { Button } from '@/components/ui/button';
import { recurringApi } from '@/services/recurringBookingService';
import { BookingCheckInQr } from '@/user/components/booking-check-in-qr';
import { hasPermission } from '@/services/authz';
import { recurringDate, recurringDateTime } from '@/services/recurring-selection.mjs';

const labels = {
  PENDING: 'Chờ thanh toán',
  CONFIRMED: 'Đã xác nhận',
  COMPLETED: 'Hoàn tất',
  CANCELLED: 'Đã hủy',
  EXPIRED: 'Đã hết hạn',
};

export function GroupSessions({ groupId, customer = false }) {
  const [detail, setDetail] = useState(null);
  const [error, setError] = useState('');
  const [revision, setRevision] = useState(0);
  useEffect(() => {
    let active = true;
    setDetail(null);
    setError('');
    recurringApi
      .group(groupId)
      .then((value) => {
        if (active) setDetail(value);
      })
      .catch((failure) => {
        if (active) setError(failure.response?.data?.message || 'Không tải được danh sách từng buổi.');
      });
    return () => {
      active = false;
    };
  }, [groupId, revision]);
  if (error)
    return (
      <div role="alert" className="space-y-2 text-sm text-destructive">
        <p>{error}</p>
        <Button size="sm" variant="outline" onClick={() => setRevision((value) => value + 1)}>
          Thử lại
        </Button>
      </div>
    );
  if (!detail)
    return (
      <p role="status" className="text-sm text-muted-foreground">
        Đang tải từng buổi…
      </p>
    );
  const { group, sessions } = detail;
  return (
    <div className="space-y-2 rounded-xl border p-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <p className="font-semibold">
          Nhóm đặt sân #{group.id} · {labels[group.status] || group.status}
        </p>
        <Button size="sm" variant="outline" onClick={() => setRevision((value) => value + 1)}>
          Làm mới các buổi
        </Button>
      </div>
      <p className="text-xs text-muted-foreground">
        Mỗi buổi có mã đặt sân riêng. Sau khi thanh toán, mở QR của đúng buổi để nhân viên check-in/out như
        đặt sân lẻ.
      </p>
      {group.status === 'PENDING' && (
        <p className="text-sm font-medium">
          Hạn thanh toán: {recurringDateTime(group.holdExpiresAtUtc || group.expiresAt)} (giờ Việt Nam). Tối
          đa 24 giờ, chậm nhất trước buổi đầu 48 giờ.
        </p>
      )}
      {customer && group.status === 'PENDING' && (
        <Button asChild size="sm">
          <Link to={`/payment?bookingGroupId=${group.id}`}>Thanh toán nhóm</Link>
        </Button>
      )}
      {sessions.map((session) => (
        <div
          key={session.id}
          className="flex flex-wrap items-center justify-between gap-2 border-t pt-2 text-sm"
        >
          <div className="min-w-0 space-y-1">
            <p>
              {recurringDate(session.bookingDate)} · {labels[session.status] || session.status}
              {" · "}
              {Number(session.totalAmount).toLocaleString('vi-VN')} ₫
            </p>
            <p className="break-all font-mono text-xs text-muted-foreground">
              Mã đặt sân: {session.bookingCode || '#' + session.id}
            </p>
          </div>
          {customer && session.status === 'CONFIRMED' && hasPermission('VIEW_OWN_BOOKINGS') && (
            <BookingCheckInQr bookingId={session.id} />
          )}
          {!customer && (
            <Button asChild size="sm" variant="outline">
              <Link to={`/admin/bookings?bookingId=${session.id}&date=${session.bookingDate?.slice(0, 10)}`}>
                Xem đơn buổi chơi
              </Link>
            </Button>
          )}
          {customer && (session.canReview || session.review) && (
            <Button asChild size="sm" variant="outline">
              <Link to={`/review-court?bookingId=${session.id}`}>
                {session.review ? 'Xem đánh giá' : 'Đánh giá'}
              </Link>
            </Button>
          )}
        </div>
      ))}
    </div>
  );
}
