import { Select2 } from '@/components/ui/select2';
import { useEffect, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { Card, CardContent } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { getRecurringBookingPreview } from '@/services/recurringBookingPreview';
import { apiError, formatVND } from '@/services/venueService';

const labels = {
  AVAILABLE: 'Trống tại thời điểm kiểm tra',
  CONFLICT: 'Không còn trống (Booking/Match hoặc đã qua giờ)',
  NOT_OFFERED: 'Không có khung giờ/giá phủ đủ khoảng đã chọn',
  UNKNOWN: 'Chưa xác minh được, không coi là trống',
};

export default function RecurringBookingPreview({ courts, courtId, date }) {
  const [search, setSearch] = useSearchParams();
  const [form, setForm] = useState(() => ({
    courtId: search.get('weeklyCourt') || String(courtId),
    startDate: search.get('weeklyStart') || date,
    startTime: search.get('weeklyFrom') || '18:00',
    endTime: search.get('weeklyTo') || '19:00',
  }));
  const [revision, setRevision] = useState(0);
  const [result, setResult] = useState(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const query = search.toString();
  useEffect(() => {
    let active = true;
    if (search.get('weeklyPreview') !== '1') return;
    setBusy(true);
    setError('');
    setResult(null);
    const request = {
      courtId: Number(search.get('weeklyCourt')),
      startDate: search.get('weeklyStart'),
      startTime: search.get('weeklyFrom'),
      endTime: search.get('weeklyTo'),
    };
    setForm({ ...request, courtId: String(request.courtId) });
    const read = courts.some((court) => court.id === request.courtId)
      ? getRecurringBookingPreview(request)
      : Promise.reject(new Error('Chon san trong dia diem dang xem.'));
    read
      .then((data) => {
        if (active) setResult(data);
      })
      .catch((failure) => {
        if (active) setError(apiError(failure));
      })
      .finally(() => {
        if (active) setBusy(false);
      });
    return () => {
      active = false;
    };
  }, [query, revision, courts]);
  const change = (key) => (event) => {
    setForm((current) => ({ ...current, [key]: event.target.value }));
    setResult(null);
    setError('');
  };
  const submit = (event) => {
    event.preventDefault();
    const next = new URLSearchParams(search);
    Object.entries({
      weeklyPreview: '1',
      weeklyCourt: form.courtId,
      weeklyStart: form.startDate,
      weeklyFrom: form.startTime,
      weeklyTo: form.endTime,
    }).forEach(([key, value]) => next.set(key, value));
    setSearch(next, { replace: true });
    setRevision((current) => current + 1);
  };
  return (
    <Card>
      <CardContent className="space-y-4 p-5">
        <h2 className="text-lg font-semibold">Lịch cố định hàng tuần — xem trước 4 buổi</h2>
        <p className="text-sm text-muted-foreground">
          Đọc lịch trống và giá thật, không giữ chỗ và không tạo đơn. Chưa có API lưu chuỗi; cần chốt cách xử
          lý buổi trùng và thanh toán trước khi mở đặt lịch cố định.
        </p>
        <form onSubmit={submit}>
          <fieldset disabled={busy} className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
            <label className="grid gap-1 text-sm">
              Sân
              <Select2
                className="rounded border bg-background p-2"
                value={form.courtId}
                onChange={change('courtId')}
              >
                {courts.map((court) => (
                  <option key={court.id} value={court.id}>
                    {court.name}
                  </option>
                ))}
              </Select2>
            </label>
            <label className="grid gap-1 text-sm">
              Ngày đầu (lặp mỗi 7 ngày)
              <input
                className="rounded border bg-background p-2"
                type="date"
                required
                value={form.startDate}
                onChange={change('startDate')}
              />
            </label>
            <label className="grid gap-1 text-sm">
              Từ giờ
              <input
                className="rounded border bg-background p-2"
                type="time"
                required
                value={form.startTime}
                onChange={change('startTime')}
              />
            </label>
            <label className="grid gap-1 text-sm">
              Đến giờ
              <input
                className="rounded border bg-background p-2"
                type="time"
                required
                value={form.endTime}
                onChange={change('endTime')}
              />
            </label>
            <Button type="submit">{busy ? 'Đang đọc lịch...' : 'Kiểm tra 4 buổi'}</Button>
          </fieldset>
        </form>
        {error && (
          <p role="alert" className="text-sm text-destructive">
            {error}
          </p>
        )}
        {result && (
          <div aria-live="polite" className="space-y-3">
            <div className="overflow-x-auto">
              <table className="w-full text-left text-sm">
                <thead>
                  <tr>
                    <th className="p-2">Ngày (giờ Việt Nam)</th>
                    <th className="p-2">Giá niêm yết/buổi</th>
                    <th className="p-2">Tình trạng</th>
                  </tr>
                </thead>
                <tbody>
                  {result.rows.map((row) => (
                    <tr key={row.date} className="border-t">
                      <td className="p-2">{row.date}</td>
                      <td className="p-2">{row.price === null ? 'Chưa xác định' : formatVND(row.price)}</td>
                      <td className="p-2">
                        {labels[row.status]}
                        {row.error && <span className="block text-destructive">{row.error}</span>}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <p className="text-sm">
              {"Tổng giá tham khảo: "}
              {result.referenceTotal === null ? 'chưa đủ dữ liệu' : formatVND(result.referenceTotal)}. Chưa áp
              voucher/ưu đãi và chưa quyết định thu theo buổi hay cả chuỗi.
            </p>
            <p className="text-sm font-semibold">
              Đã lưu từ thao tác này: {result.savedCount} buổi. Đây không phải lịch đã đặt.
            </p>
          </div>
        )}
        <Button type="button" disabled>
          Lưu lịch cố định — chưa hỗ trợ
        </Button>
        <p className="text-xs text-muted-foreground">
          F5 sẽ đọc lại bản xem trước theo URL, không khôi phục một đơn đã lưu. Nút “Tiếp tục đặt sân” bên
          dưới chỉ đặt ngày đang chọn trên bảng, không đặt cả chuỗi.
        </p>
      </CardContent>
    </Card>
  );
}
