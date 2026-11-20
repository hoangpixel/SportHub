import { PageHeader } from '@/components/shared';
import { ScheduleGrid } from '@/admin/components/schedule/schedule-grid';
import './schedule.css';

export default function SchedulePage() {
    return (<div className="schedule-page">
      <PageHeader
        title="Lịch sân"
        description="Bảng court_schedules × time_slots · nhấn vào ô trống để tạo phiếu đặt, nhấn ô đã đặt để xem chi tiết"
      />
      <ScheduleGrid />
    </div>);
}
