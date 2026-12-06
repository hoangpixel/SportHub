import { useEffect, useLayoutEffect, useRef, useState } from 'react';
import { Plus, TicketPercent } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { PageHeader } from '@/components/shared';
import { listAdminVouchers, saveAdminVoucher, setVoucherActive, listVoucherUsages } from '@/services/voucherAdminService';
import { reviewError } from '@/services/reviewService';
import { hasPermission } from '@/services/authz';
import { formatVoucherDate, voucherStatus, formatVoucherNumber, parseVoucherNumber, validVoucherNumber, voucherPageNumbers } from '@/services/voucher-admin.mjs';

const money = value => Number(value).toLocaleString('vi-VN') + ' ₫';
const maxAmount = 9999999999.99;
const voucherPageSize = 12;
const vietnamOffset = '+07:00';
const vietnamNow = () => new Date(Date.now() + 7 * 60 * 60 * 1000).toISOString().slice(0, 16);
const fresh = () => ({ code: '', discountType: 'PERCENT', discountValue: '20', minAmount: '0', expiryDate: '', startDate: '', maxDiscount: '', perUserLimit: '', usageLimit: '10', isActive: true });
const statuses = {
  active: { label: 'Đang áp dụng', style: 'border-green-300 bg-green-50 text-green-800 dark:border-green-700 dark:bg-green-950 dark:text-green-200' },
  exhausted: { label: 'Hết lượt', style: 'border-orange-300 bg-orange-50 text-orange-800 dark:border-orange-700 dark:bg-orange-950 dark:text-orange-200' },
  expired: { label: 'Hết hạn', style: 'border-red-300 bg-red-50 text-red-800 dark:border-red-700 dark:bg-red-950 dark:text-red-200' },
  stopped: { label: 'Đã ngừng', style: 'border-gray-300 bg-gray-100 text-gray-700 dark:border-gray-600 dark:bg-gray-800 dark:text-gray-200' },
};

function VoucherNumberInput({ value, onChange, grouped = true, ...props }) {
  const input = useRef(null);
  const caret = useRef(null);
  useLayoutEffect(() => {
    if (caret.current !== null) {
      input.current?.setSelectionRange(caret.current, caret.current);
      caret.current = null;
    }
  });
  const change = event => {
    const field = event.target;
    const next = parseVoucherNumber(field.value, grouped);
    if (next === null) {
      field.value = formatVoucherNumber(value, grouped);
      return;
    }
    // Keep the caret at the same digit when grouping separators are inserted.
    const before = field.value.slice(0, field.selectionStart).replace(grouped ? /[.\s]/g : /\s/g, '');
    const formatted = formatVoucherNumber(next, grouped);
    let position = 0;
    const contentLength = grouped ? formatted.replace(/\./g, '').length : formatted.length;
    let remaining = Math.min(before.length, contentLength);
    while (position < formatted.length && remaining > 0) {
      if (!grouped || formatted[position] !== '.') remaining--;
      position++;
    }
    field.value = formatted;
    field.setSelectionRange(position, position);
    caret.current = position;
    onChange({ target: { name: props.name, value: next } });
  };
  return <Input
    {...props} ref={input} type="text" inputMode="decimal"
    value={formatVoucherNumber(value, grouped)} onChange={change}
    onFocus={event => { if (String(value) === '0') event.target.select(); }}
    onClick={event => { if (String(value) === '0') event.currentTarget.select(); }}
  />;
}

function VoucherField({ name, label, suffix, hint, error, numeric = false, ...props }) {
  const hintId = hint ? `voucher-${name}-hint` : undefined;
  const errorId = error ? `voucher-${name}-error` : undefined;
  const FieldInput = numeric ? VoucherNumberInput : Input;
  return (
    <div className="space-y-1 text-sm">
      <label htmlFor={`voucher-${name}`}>{label}</label>
      <div className="flex items-center gap-2">
        <FieldInput
          id={`voucher-${name}`}
          name={name}
          required
          aria-invalid={error ? true : undefined}
          aria-describedby={[hintId, errorId].filter(Boolean).join(' ') || undefined}
          {...props}
        />
        {suffix && <span className="shrink-0" aria-hidden="true">{suffix}</span>}
      </div>
      {hint && <p id={hintId} className="text-muted-foreground">{hint}</p>}
      {error && <p id={errorId} role="alert" className="text-destructive">{error}</p>}
    </div>
  );
}

function validateVoucher(form, used, fields) {
  const errors = {};
  const percent = form.discountType === 'PERCENT';
  if (!/^[a-z0-9_-]{3,50}$/i.test(form.code.trim())) {
    errors.code = 'Nhập từ 3 đến 50 chữ cái, chữ số, dấu gạch ngang hoặc dấu gạch dưới.';
  }
  if (!validVoucherNumber(form.discountValue, 0.01, percent ? 100 : maxAmount)) {
    errors.discountValue = percent
      ? 'Nhập mức giảm lớn hơn 0 và tối đa 100%, với tối đa 2 chữ số thập phân.'
      : `Nhập số tiền giảm từ 0,01 đến ${money(maxAmount)}, với tối đa 2 chữ số thập phân.`;
  }
  if (!validVoucherNumber(form.minAmount, 0, maxAmount)) {
    errors.minAmount = `Nhập giá trị đơn tối thiểu từ 0 đến ${money(maxAmount)}, với tối đa 2 chữ số thập phân.`;
  }
  if (!validVoucherNumber(form.usageLimit, used, 2147483647, true)) {
    errors.usageLimit = used > 0
      ? `Nhập số nguyên từ ${used.toLocaleString('vi-VN')} (số lượt đã dùng) đến 2.147.483.647.`
      : 'Nhập số nguyên từ 0 đến 2.147.483.647.';
  }
  if (form.maxDiscount !== '' && !validVoucherNumber(form.maxDiscount, 0, maxAmount)) {
    errors.maxDiscount = 'Nhập số tiền giảm tối đa hợp lệ.';
  }
  if (form.perUserLimit !== '' && !validVoucherNumber(form.perUserLimit, 1, 2147483647, true)) {
    errors.perUserLimit = 'Nhập số nguyên từ 1 hoặc để trống nếu không giới hạn.';
  }
  if (form.startDate && !fields.startDate.validity.valid) errors.startDate = 'Thời điểm bắt đầu không hợp lệ.';
  if (form.startDate && form.expiryDate && Date.parse(form.startDate + vietnamOffset) >= Date.parse(form.expiryDate + vietnamOffset)) {
    errors.startDate = 'Thời điểm bắt đầu phải trước thời điểm hết hạn.';
  }
  if (!form.expiryDate) {
    errors.expiryDate = 'Chọn ngày và giờ hết hiệu lực theo giờ Việt Nam.';
  } else if (!fields.expiryDate.validity.valid || Date.parse(form.expiryDate + vietnamOffset) <= Date.now()) {
    errors.expiryDate = 'Chọn thời điểm trong tương lai theo giờ Việt Nam.';
  }
  return errors;
}

export default function VouchersPage() {
  const [page, setPage] = useState({ items: [], total: 0 });
  const [skip, setSkip] = useState(0);
  const [search, setSearch] = useState('');
  const [listLoading, setListLoading] = useState(false);
  const listRequest = useRef(0);
  const historyRequest = useRef(0);
  const [now, setNow] = useState(Date.now);
  const [form, setForm] = useState(null);
  const [formErrors, setFormErrors] = useState({});
  const [editingId, setEditingId] = useState(null);
  const [usage, setUsage] = useState(null);
  const [error, setError] = useState('');
  const [success, setSuccess] = useState('');
  const [busy, setBusy] = useState(false);
  const [saving, setSaving] = useState(false);
  const saveInProgress = useRef(false);
  const canWrite = hasPermission(['MANAGE_VOUCHERS']);
  const load = async () => {
    const request = ++listRequest.current;
    setListLoading(true);
    setError('');
    try {
      const data = await listAdminVouchers(skip, voucherPageSize, search);
      if (request === listRequest.current) {
        const lastSkip = Math.max(0, Math.ceil(data.total / voucherPageSize) - 1) * voucherPageSize;
        if (skip > lastSkip) setSkip(lastSkip);
        else setPage(data);
      }
    } catch (failure) {
      if (request === listRequest.current) setError(reviewError(failure));
    } finally {
      if (request === listRequest.current) setListLoading(false);
    }
  };
  useEffect(() => {
    load();
    return () => { listRequest.current++; };
  }, [skip, search]);
  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 1000);
    return () => { clearInterval(timer); historyRequest.current++; };
  }, []);
  const openHistory = async (voucher, historySkip = 0) => {
    const request = ++historyRequest.current;
    const selected = { id: voucher.id, code: voucher.code, skip: historySkip, take: 20 };
    setUsage({ ...selected, items: [], total: 0, loading: true, error: '' });
    try {
      const data = await listVoucherUsages(voucher.id, historySkip);
      if (request === historyRequest.current) setUsage({ ...selected, ...data, loading: false, error: '' });
    } catch (failure) {
      const status = failure.response?.status;
      const message = status === 404 ? 'Mã giảm giá không còn tồn tại.'
        : status === 403 ? 'Bạn không có quyền xem lịch sử sử dụng.'
        : !failure.response ? 'Không kết nối được máy chủ. Vui lòng thử lại.'
        : reviewError(failure);
      if (request === historyRequest.current) setUsage({ ...selected, items: [], total: 0, loading: false, error: message });
    }
  };
  const closeHistory = () => { historyRequest.current++; setUsage(null); };
  const act = async operation => { if (busy) return; setBusy(true); setError(''); try { await operation(); } catch (failure) { setError(reviewError(failure)); } finally { setBusy(false); } };
  const edit = voucher => {
    setEditingId(voucher?.id ?? null);
    setForm(voucher ? { ...voucher, expiryDate: voucher.expiryDate.slice(0, 16), startDate: voucher.startDate?.slice(0, 16) ?? '', maxDiscount: voucher.maxDiscount ?? '', perUserLimit: voucher.perUserLimit ?? '' } : fresh());
    setFormErrors({});
    setSuccess('');
  };

  const updateField = event => {
    const { name, value } = event.target;
    setForm(current => ({
      ...current,
      [name]: value,
      ...(name === 'discountType' ? { discountValue: '' } : {}),
    }));
    setFormErrors(current => ({
      ...current,
      [name]: undefined,
      ...(name === 'discountType' ? { discountValue: undefined } : {}),
      save: undefined,
    }));
  };

  const save = async event => {
    event.preventDefault();
    if (busy || saveInProgress.current) return;

    const errors = validateVoucher(form, form.used ?? 0, event.currentTarget.elements);
    setFormErrors(errors);
    const firstError = Object.keys(errors)[0];
    if (firstError) {
      event.currentTarget.elements[firstError].focus();
      return;
    }

    saveInProgress.current = true;
    setSaving(true);
    setBusy(true);
    setError('');
    setSuccess('');
    let saved;
    try {
      saved = await saveAdminVoucher(editingId, {
        code: form.code.trim(),
        discountType: form.discountType,
        discountValue: Number(form.discountValue),
        minAmount: Number(form.minAmount),
        expiryDate: form.expiryDate,
        usageLimit: Number(form.usageLimit),
        ...(form.startDate ? { startDate: form.startDate } : {}),
        ...(form.maxDiscount === '' ? {} : { maxDiscount: Number(form.maxDiscount) }),
        ...(form.perUserLimit === '' ? {} : { perUserLimit: Number(form.perUserLimit) }),
        ...(editingId && Number.isInteger(form.revision) ? { expectedRevision: form.revision } : {}),
        isActive: form.isActive,
      });
    } catch (failure) {
      const message = failure.response?.data?.message;
      if (failure.response?.status === 409 && message === 'Ma voucher da ton tai.') {
        setFormErrors({ code: 'Mã giảm giá này đã tồn tại' });
      } else if (failure.response?.status === 409 && message === 'Quota khong duoc nho hon so luot da dung.') {
        setFormErrors({ usageLimit: 'Số lượt tối đa phải bằng hoặc lớn hơn số lượt đã dùng.' });
      } else {
        setFormErrors({ save: reviewError(failure) });
      }
    }

    try {
      if (saved) {
        setForm(null);
        setSuccess(editingId ? 'Đã lưu thay đổi' : 'Đã tạo mã giảm giá');
        setPage(current => editingId
          ? { ...current, items: current.items.map(item => item.id === saved.id ? saved : item) }
          : { ...current, total: current.total + 1, items: skip === 0 ? [saved, ...current.items].slice(0, voucherPageSize) : [saved] });
        if (!editingId && (skip > 0 || search)) { setSkip(0); setSearch(''); }
        else await load();
      }
    } catch (failure) {
      setError(reviewError(failure));
    } finally {
      saveInProgress.current = false;
      setSaving(false);
      setBusy(false);
    }
  };

  const isPercent = form?.discountType === 'PERCENT';
  const currentPage = skip / voucherPageSize + 1;
  const totalPages = Math.max(1, Math.ceil(page.total / voucherPageSize));
  return <>
    <PageHeader title="Mã giảm giá" description="Tạo mã giảm giá và theo dõi số lượt khách đã sử dụng.">
      {canWrite && <Button disabled={busy} onClick={() => edit(null)}><Plus className="size-4" /> Tạo mã giảm giá</Button>}
    </PageHeader>
    {error && <p role="alert" className="text-destructive mb-4">{error}</p>}
    {success && <p role="status" className="mb-4 text-sm font-medium">{success}</p>}
    {form && <Dialog open onOpenChange={open => { if (!open && !busy) setForm(null); }}><DialogContent className="max-h-[90dvh] overflow-y-auto sm:max-w-xl"><DialogHeader><DialogTitle>{editingId ? 'Sửa mã giảm giá #' + editingId : 'Tạo mã giảm giá'}</DialogTitle></DialogHeader>
      <form onSubmit={save} noValidate aria-busy={saving}>
        <fieldset disabled={busy} className="grid gap-4 sm:grid-cols-2">
          <VoucherField name="code" label="Mã (3–50 ký tự)" maxLength={50} value={form.code} error={formErrors.code} onChange={updateField} />
          <div className="space-y-1 text-sm">
            <label htmlFor="voucher-discountType">Hình thức giảm</label>
            <select id="voucher-discountType" name="discountType" className="block h-8 w-full rounded-lg border border-input px-2 bg-background" value={form.discountType} onChange={updateField}>
              <option value="PERCENT">Theo phần trăm</option>
              <option value="FIXED_AMOUNT">Theo số tiền</option>
            </select>
          </div>
          <VoucherField
            name="discountValue" label={isPercent ? 'Mức giảm' : 'Số tiền giảm'} suffix={isPercent ? '%' : '₫'}
            numeric grouped={!isPercent}
            value={form.discountValue} error={formErrors.discountValue} onChange={updateField}
          />
          <VoucherField
            name="minAmount" label="Giá trị đơn tối thiểu (₫)" suffix="₫"
            hint="Nhập 0 để áp dụng cho đơn ở mọi mức giá."
            numeric
            value={form.minAmount} error={formErrors.minAmount} onChange={updateField}
          />
          <VoucherField
            name="usageLimit" label="Số lượt sử dụng tối đa" hint="Nhập 0 nếu muốn mã hết lượt ngay."
            numeric suffix="lượt"
            value={form.usageLimit} error={formErrors.usageLimit} onChange={updateField}
          />
          <VoucherField
            name="expiryDate" label="Có hiệu lực đến (giờ Việt Nam)"
            type="datetime-local" min={vietnamNow()} step={60}
            value={form.expiryDate} error={formErrors.expiryDate} onChange={updateField}
          />
          <VoucherField
            name="startDate" label="Bắt đầu (không bắt buộc, giờ Việt Nam)"
            type="datetime-local" max={form.expiryDate || undefined} step={60} required={false}
            value={form.startDate} error={formErrors.startDate} onChange={updateField}
          />
          <VoucherField
            name="maxDiscount" label="Giảm tối đa (không bắt buộc)" suffix="₫" numeric required={false}
            value={form.maxDiscount} error={formErrors.maxDiscount} onChange={updateField}
          />
          <VoucherField
            name="perUserLimit" label="Số lượt tối đa mỗi người (để trống = không giới hạn)" suffix="lượt" numeric required={false}
            value={form.perUserLimit} error={formErrors.perUserLimit} onChange={updateField}
          />
          {editingId && <p className="sm:col-span-2 text-sm text-muted-foreground">Thay đổi chỉ áp dụng cho các lần dùng mã sau. Số lượt tối đa phải bằng hoặc lớn hơn số lượt đã dùng.</p>}
          <div className="space-y-2 sm:col-span-2">
            <div className="flex gap-2">
              <Button type="submit" disabled={busy}>{saving ? 'Đang lưu…' : editingId ? 'Lưu thay đổi' : 'Lưu mã giảm giá'}</Button>
              <Button type="button" variant="outline" onClick={() => setForm(null)}>Đóng</Button>
            </div>
            {formErrors.save && <p role="alert" className="text-sm text-destructive">{formErrors.save}</p>}
          </div>
        </fieldset>
      </form>
    </DialogContent></Dialog>}
    <div className="mb-4 space-y-1">
      <label htmlFor="voucher-search" className="text-sm">Tìm theo mã giảm giá</label>
      <div className="flex gap-2">
        <Input id="voucher-search" type="search" value={search} disabled={busy} onChange={event => { setSearch(event.target.value); setSkip(0); }} />
        {search && <Button variant="outline" disabled={busy} onClick={() => { setSearch(''); setSkip(0); }}>Xóa tìm kiếm</Button>}
      </div>
    </div>
    {listLoading && <p role="status" className="mb-4 text-sm">Đang tải mã giảm giá…</p>}
    <section className="grid gap-4 md:grid-cols-2 xl:grid-cols-3" aria-label="Danh sách mã giảm giá" aria-busy={listLoading}>
      {page.items.map(voucher => {
        const status = statuses[voucherStatus(voucher, now)];
        return <Card key={voucher.id}><CardHeader><CardTitle className="font-mono flex gap-2"><TicketPercent className="size-5" />{voucher.code}</CardTitle>
        <span className={`mt-2 inline-flex w-fit rounded-md border px-2 py-1 text-xs font-semibold ${status.style}`}>{status.label}</span>
        </CardHeader><CardContent className="space-y-3 text-sm">
        <p>Giảm {voucher.discountType === 'PERCENT' ? voucher.discountValue + ' %' : money(voucher.discountValue)}</p>
        <p>{Number(voucher.minAmount) === 0 ? 'Áp dụng cho mọi giá trị đơn' : `Áp dụng cho đơn từ ${money(voucher.minAmount)}`}</p>
        <p>{voucher.maxDiscount == null ? 'Giảm tối đa: Không giới hạn' : `Giảm tối đa: ${money(voucher.maxDiscount)}`}</p>
        <p>{voucher.perUserLimit == null ? 'Mỗi khách: Không giới hạn' : `Mỗi khách: ${voucher.perUserLimit} lượt`}</p>
        <p>Đã dùng {Number(voucher.used).toLocaleString('vi-VN')}/{Number(voucher.usageLimit).toLocaleString('vi-VN')} lượt</p>
        <p>Hạn: {formatVoucherDate(voucher.expiryDate)} (giờ Việt Nam)</p>
        <div className="flex gap-2 flex-wrap">{canWrite && <><Button size="sm" variant="outline" disabled={busy} onClick={() => edit(voucher)}>Sửa</Button><Button size="sm" variant="outline" disabled={busy} onClick={() => act(async () => { await setVoucherActive(voucher.id, !voucher.isActive); await load(); })}>{voucher.isActive ? 'Ngừng áp dụng' : 'Bật lại'}</Button></>}
        <Button size="sm" variant="ghost" className="text-slate-700 dark:text-slate-100" onClick={() => openHistory(voucher)}>Lịch sử sử dụng</Button></div>
      </CardContent></Card>;
      })}
    </section>
    {!listLoading && !error && !page.items.length && <p className="py-4">Không tìm thấy mã phù hợp</p>}
    <nav aria-label="Phân trang mã giảm giá" className="mt-6 flex flex-col gap-3 pb-6 sm:flex-row sm:items-center sm:justify-between">
      <p className="text-sm" aria-live="polite">
        Hiển thị {page.total ? skip + 1 : 0}–{Math.min(skip + voucherPageSize, page.total)} trong {page.total} mã
      </p>
      {totalPages > 1 && <div className="flex flex-wrap items-center gap-1">
        <Button variant="outline" disabled={currentPage <= 1 || busy || listLoading} onClick={() => setSkip(skip - voucherPageSize)}>Trước</Button>
        {voucherPageNumbers(currentPage, totalPages).map((number, index) => number === '…'
          ? <span key={`ellipsis-${index}`} className="px-1" aria-hidden="true">…</span>
          : <Button
              key={number} variant={number === currentPage ? 'default' : 'outline'}
              aria-label={`Trang ${number}`} aria-current={number === currentPage ? 'page' : undefined}
              disabled={busy || listLoading} onClick={() => setSkip((number - 1) * voucherPageSize)}
            >{number}</Button>)}
        <Button variant="outline" disabled={currentPage >= totalPages || busy || listLoading} onClick={() => setSkip(skip + voucherPageSize)}>Sau</Button>
      </div>}
    </nav>
    <Dialog open={Boolean(usage)} onOpenChange={open => { if (!open) closeHistory(); }}>
      <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-2xl dark:bg-slate-900 dark:text-slate-100">
        <DialogHeader>
          <DialogTitle className="pr-6">Lịch sử sử dụng · {usage?.code}</DialogTitle>
          <DialogDescription className="dark:text-slate-300">Thời điểm sử dụng được hiển thị theo giờ Việt Nam.</DialogDescription>
        </DialogHeader>
        {usage?.loading && <p role="status">Đang tải lịch sử…</p>}
        {usage?.error && <div className="space-y-3"><p role="alert" className="text-destructive">{usage.error}</p><Button variant="outline" onClick={() => openHistory(usage, usage.skip)}>Thử lại</Button></div>}
        {usage && !usage.loading && !usage.error && <>
          {!usage.total ? <p>Mã này chưa được sử dụng</p> : <ul className="space-y-3">
            {usage.items.map(item => <li key={item.id} className="rounded-lg border p-3 space-y-1">
              <p className="font-medium">Đơn {item.bookingCode || '#' + item.bookingId}</p>
              <p>{item.displayName?.trim() ? `Khách hàng: ${item.displayName.trim()} (#${item.userId})` : `Người dùng #${item.userId}`} · Đã giảm {money(item.discount)}</p>
              <p className="text-muted-foreground dark:text-slate-300">{formatVoucherDate(item.usedAt)}</p>
            </li>)}
          </ul>}
          {usage.total > usage.take && <div className="flex items-center gap-3">
            <Button variant="outline" disabled={usage.skip === 0} onClick={() => openHistory(usage, usage.skip - usage.take)}>Trước</Button>
            <span>{Math.floor(usage.skip / usage.take) + 1} / {Math.ceil(usage.total / usage.take)}</span>
            <Button variant="outline" disabled={usage.skip + usage.take >= usage.total} onClick={() => openHistory(usage, usage.skip + usage.take)}>Sau</Button>
          </div>}
        </>}
        <div><Button variant="outline" onClick={closeHistory}>Đóng lịch sử</Button></div>
      </DialogContent>
    </Dialog>
  </>;
}