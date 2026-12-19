import { Select2 } from '@/components/ui/select2';
import { useEffect, useState } from 'react';
import api from '@/config/axiosClient';
import CrudFormDialog from '@/components/shared/crud-form-dialog';
import SweetNotice from '@/components/shared/sweet-notice';
import { Button } from '@/components/ui/button';
import { Plus } from 'lucide-react';

const field = 'block w-full rounded-lg border bg-background px-3 py-2 text-sm';
const template =
  'Owner chỉ được vận hành cơ sở trong phạm vi được cấp khi hợp đồng và kỳ phí đã đối soát còn hiệu lực. Owner chịu trách nhiệm về thông tin cơ sở, phân công nhân viên và bảo mật dữ liệu khách hàng. Hạn mức cơ sở, nhân viên và mức phí áp dụng theo gói đã đăng ký. Lịch sử hợp đồng và nghĩa vụ đã phát sinh được giữ lại khi hợp đồng kết thúc.';
export const limitLabel = (value) =>
  value == null ? 'Không giới hạn' : Number(value).toLocaleString('vi-VN');
export function contractDate(value) {
  if (!value) return 'Chưa có';
  const text = String(value).replace(' ', 'T');
  const date = new Date(
    typeof value === 'number' ? value : /Z$|[+-]\d\d:\d\d$/.test(text) ? text : text + 'Z'
  );
  return Number.isNaN(date.getTime())
    ? String(value)
    : date.toLocaleString('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh' });
}

export function PlanEditor({ plan, busy, error, onSave }) {
  return (
    <CrudFormDialog
      title={plan ? 'Sửa gói' : 'Tạo gói nền tảng'}
      triggerVariant={plan ? 'outline' : 'default'}
      triggerContent={
        plan ? undefined : (
          <>
            <Plus size={16} />
            Tạo gói nền tảng
          </>
        )
      }
      busy={busy}
      error={error}
      className="grid gap-3 sm:grid-cols-2"
      onSubmit={(event) => {
        event.preventDefault();
        const v = Object.fromEntries(new FormData(event.currentTarget));
        onSave({
          ...v,
          amount: Number(v.amount),
          maxVenues: v.maxVenues === '' ? null : Number(v.maxVenues),
          maxStaff: v.maxStaff === '' ? null : Number(v.maxStaff),
        });
      }}
    >
      <label>
        Tên gói
        <input name="name" required maxLength={150} defaultValue={plan?.name || ''} className={field} />
      </label>
      <label>
        Phí mỗi kỳ
        <input
          name="amount"
          type="number"
          min={0}
          step="0.01"
          required
          defaultValue={plan?.fee_amount ?? ''}
          className={field}
        />
      </label>
      <label>
        Chu kỳ
        <Select2 name="cycle" defaultValue={plan?.billing_cycle || 'MONTHLY'} className={field}>
          <option value="MONTHLY">Tháng</option>
          <option value="YEARLY">Năm</option>
        </Select2>
      </label>
      <label>
        Tiền tệ
        <input
          name="currency"
          required
          pattern="[A-Z]{3}"
          defaultValue={plan?.currency || 'VND'}
          className={field}
        />
      </label>
      <label>
        Phiên bản điều khoản
        <input
          name="termsVersion"
          required
          maxLength={40}
          defaultValue={plan?.terms_version || '1'}
          className={field}
        />
      </label>
      <label>
        Số cơ sở tối đa
        <input
          name="maxVenues"
          type="number"
          min={0}
          step={1}
          defaultValue={plan?.max_venues ?? ''}
          placeholder="Để trống: không giới hạn"
          className={field}
        />
      </label>
      <label>
        Số Staff cùng thời điểm tối đa
        <input
          name="maxStaff"
          type="number"
          min={0}
          step={1}
          defaultValue={plan?.max_staff ?? ''}
          placeholder="Để trống: không giới hạn"
          className={field}
        />
      </label>
      <label className="sm:col-span-2">
        Điều khoản gói
        <textarea
          name="terms"
          required
          maxLength={12000}
          rows={7}
          defaultValue={plan?.terms || template}
          className={field}
        />
      </label>
      <p className="text-xs text-muted-foreground sm:col-span-2">
        Đổi nội dung điều khoản cần đặt phiên bản mới. Thay đổi gói chỉ áp dụng cho đăng ký mới; hợp đồng đã
        ký giữ nguyên nội dung và hạn mức.
      </p>
      <div className="col-span-full flex w-full justify-center pt-2">
        <Button type="submit" className="min-w-40" disabled={busy}>
          {plan ? 'Lưu gói' : 'Tạo gói'}
        </Button>
      </div>
    </CrudFormDialog>
  );
}

export function PlatformSubscription({ plans, busy, error, onSave }) {
  const [planId, setPlanId] = useState('');
  const plan = plans.find((p) => String(p.id) === planId);
  return (
    <CrudFormDialog
      title="Đăng ký hợp đồng nền tảng"
      triggerVariant="default"
      busy={busy}
      error={error}
      className="grid gap-3 sm:grid-cols-2"
      onSubmit={(event) => {
        event.preventDefault();
        const v = Object.fromEntries(new FormData(event.currentTarget));
        onSave({
          planId: Number(v.planId),
          startAt: new Date(v.startAt + '+07:00').toISOString(),
          durationMonths: Number(v.durationMonths),
          termsAccepted: v.termsAccepted === 'on',
          termsHash: v.termsHash,
          selectionHash: v.selectionHash,
        });
      }}
    >
      <label className="sm:col-span-2">
        Gói dịch vụ
        <Select2
          name="planId"
          value={planId}
          required
          onChange={(event) => setPlanId(event.target.value)}
          className={field}
        >
          <option value="">Chọn gói</option>
          {plans.map((p) => (
            <option key={p.id} value={p.id}>
              {p.name} · {Number(p.fee_amount).toLocaleString('vi-VN')} {p.currency}
              {" / "}
              {p.billing_cycle === 'MONTHLY' ? 'tháng' : 'năm'}
            </option>
          ))}
        </Select2>
      </label>
      <label>
        Bắt đầu (giờ Việt Nam)
        <input type="datetime-local" name="startAt" required className={field} />
      </label>
      <label>
        Thời hạn hợp đồng (tháng)
        <input
          type="number"
          name="durationMonths"
          min={1}
          max={120}
          step={1}
          defaultValue={1}
          required
          className={field}
        />
      </label>
      {plan && (
        <div
          key={plan.id + ':' + plan.selection_hash}
          className="space-y-3 rounded-xl border p-3 sm:col-span-2"
        >
          <p className="text-sm">
            Tối đa {limitLabel(plan.max_venues)} cơ sở · {limitLabel(plan.max_staff)} Staff cùng thời điểm
          </p>
          <p className="text-sm font-semibold">Điều khoản phiên bản {plan.terms_version}</p>
          <div
            tabIndex={0}
            aria-label="Nội dung điều khoản gói"
            className="max-h-48 overflow-auto whitespace-pre-wrap text-sm"
          >
            {plan.terms}
          </div>
          <input type="hidden" name="termsHash" value={plan.terms_hash || ''} />
          <input type="hidden" name="selectionHash" value={plan.selection_hash || ''} />
          <label className="flex items-start gap-2 text-sm">
            <input type="checkbox" name="termsAccepted" required className="mt-1" />
            Tôi đã đọc và chấp nhận điều khoản, mức phí và hạn mức của gói này.
          </label>
        </div>
      )}
      <div className="col-span-full flex w-full justify-center pt-2">
        <Button type="submit" className="min-w-40" disabled={busy || !plan?.terms_hash}>
          Chấp nhận và gửi duyệt
        </Button>
      </div>
    </CrudFormDialog>
  );
}

export function ContractChoice({
  name,
  label,
  url,
  disabled = false,
  searchable = true,
  onChange,
  className = 'space-y-2',
}) {
  const [query, setQuery] = useState('');
  const [rows, setRows] = useState([]);
  const [selected, setSelected] = useState(null);
  const [error, setError] = useState('');
  const [loading, setLoading] = useState(false);
  useEffect(() => {
    setSelected(null);
    onChange?.('');
  }, [url]);
  useEffect(() => {
    const controller = new AbortController();
    if (!url || disabled) {
      setRows([]);
      return () => controller.abort();
    }
    setLoading(true);
    setError('');
    const timer = setTimeout(
      () =>
        api
          .get(url, { params: { keyword: query }, signal: controller.signal })
          .then(({ data }) => {
            if (!controller.signal.aborted) setRows(data);
          })
          .catch(() => {
            if (!controller.signal.aborted)
              setError('Không tải được ' + label.toLowerCase() + '. Hãy thử lại.');
          })
          .finally(() => {
            if (!controller.signal.aborted) setLoading(false);
          }),
      250
    );
    return () => {
      clearTimeout(timer);
      controller.abort();
    };
  }, [url, query, disabled, label]);
  const choices = selected && !rows.some((row) => row.id === selected.id) ? [selected, ...rows] : rows;
  return (
    <div className={className}>
      {searchable && (
        <label className="block text-sm">
          Tìm {label.toLowerCase()}
          <input
            value={query}
            disabled={!url || disabled}
            onChange={(e) => setQuery(e.target.value)}
            placeholder="Nhập tên hoặc tài khoản…"
            className={field}
          />
        </label>
      )}
      <label className="block text-sm">
        {label}
        <Select2
          name={name}
          required
          value={selected?.id || ''}
          disabled={!url || disabled || loading || Boolean(error)}
          className={field}
          onChange={(event) => {
            const value = choices.find((row) => String(row.id) === event.target.value) || null;
            setSelected(value);
            onChange?.(value?.id || '');
          }}
        >
          <option value="">{loading ? 'Đang tải…' : 'Chọn ' + label.toLowerCase()}</option>
          {choices.map((row) => (
            <option value={row.id} key={row.id}>
              {row.name || row.full_name || row.username}
              {row.username ? ' (@' + row.username + ')' : ''}
            </option>
          ))}
        </Select2>
      </label>
      {error && (
        <div className="col-span-full">
          <SweetNotice>{error}</SweetNotice>
        </div>
      )}
      {url && !loading && !error && rows.length === 0 && (
        <p className="col-span-full text-xs text-muted-foreground">
          Không có kết quả phù hợp. Bạn có thể đổi từ khóa để tìm lại.
        </p>
      )}
    </div>
  );
}

export function useContractList(rows, textFor, statusFor = (row) => row.status, defaultFilter) {
  const [query, setQuery] = useState('');
  const [status, setStatus] = useState('');
  const [page, setPage] = useState(0);
  const filtered = rows.filter(
    (row) =>
      (status === 'all' || (status ? statusFor(row) === status : !defaultFilter || defaultFilter(row))) &&
      textFor(row).toLocaleLowerCase('vi').includes(query.trim().toLocaleLowerCase('vi'))
  );
  const pages = Math.max(1, Math.ceil(filtered.length / 10));
  const current = Math.min(page, pages - 1);
  const statuses = [...new Set(rows.map(statusFor).filter(Boolean))];
  return {
    items: filtered.slice(current * 10, current * 10 + 10),
    controls: (
      <div className="flex flex-wrap items-center gap-2">
        <input
          aria-label="Tìm trong danh sách"
          value={query}
          onChange={(e) => {
            setQuery(e.target.value);
            setPage(0);
          }}
          placeholder="Tìm mã, tên hoặc tài khoản…"
          className={field + ' sm:w-64'}
        />
        <Select2
          aria-label="Lọc trạng thái danh sách"
          value={status}
          onChange={(e) => {
            setStatus(e.target.value);
            setPage(0);
          }}
          className={field + ' sm:w-auto'}
        >
          <option value="">{defaultFilter ? 'Hợp đồng chưa đóng' : 'Tất cả trạng thái'}</option>
          {defaultFilter && <option value="all">Tất cả trạng thái</option>}
          {statuses.map((value) => (
            <option key={value} value={value}>
              {{
                ACTIVE: 'Đang hoạt động',
                PENDING_APPROVAL: 'Chờ duyệt',
                PENDING_PAYMENT: 'Chờ thanh toán',
                PAST_DUE: 'Kỳ phí chưa có hiệu lực',
                OFFERED: 'Chờ ký',
                SCHEDULED: 'Chờ bắt đầu',
                ENDED: 'Đã hết hạn',
                EXPIRED: 'Đã hết hạn',
                REJECTED: 'Đã từ chối',
                DECLINED: 'Đã từ chối',
                TERMINATED: 'Đã kết thúc',
                WITHDRAWN: 'Đã thu hồi lời mời',
                PAID: 'Đã trả đủ',
                PARTIAL: 'Đã trả một phần',
                UNPAID: 'Chưa trả',
              }[value] || value}
            </option>
          ))}
        </Select2>
        {filtered.length === 0 && (
          <p className="w-full text-sm text-muted-foreground">Không có kết quả phù hợp.</p>
        )}
      </div>
    ),
    pagination: filtered.length > 0 && (
      <nav aria-label="Phân trang" className="flex flex-wrap items-center justify-end gap-2 border-t pt-3">
        <span className="text-xs text-muted-foreground">
          {filtered.length} kết quả · Trang {current + 1}/{pages}
        </span>
        <Button size="sm" variant="outline" disabled={current === 0} onClick={() => setPage(current - 1)}>
          Trước
        </Button>
        <Button
          size="sm"
          variant="outline"
          disabled={current + 1 >= pages}
          onClick={() => setPage(current + 1)}
        >
          Sau
        </Button>
      </nav>
    ),
  };
}
