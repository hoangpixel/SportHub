import { PageHeader } from '@/components/shared';
import { ScheduleGrid } from '@/admin/components/schedule/schedule-grid';
import { hasRole } from '@/services/authz';
import './schedule.css';

export default function SchedulePage() {
  const staffOnly = hasRole(['STAFF']) && !hasRole(['OWNER', 'ADMIN']);
  return (
    <div className="schedule-page">
      <PageHeader
        title="Lịch sân"
        description={
          staffOnly
            ? 'Xem lịch sân tại các cơ sở được phân công.'
            : 'Chọn ô còn trống để tạo phiếu đặt sân hoặc chọn ô đã đặt để xem chi tiết.'
        }
      />
      <ScheduleGrid staffOnly={staffOnly} />
    </div>
  );
}
