import { Select2 } from '@/components/ui/select2';
import { useEffect, useLayoutEffect, useRef, useState } from 'react';
import { Plus, Search, TicketPercent, X } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { PageHeader } from '@/components/shared';
import {
  listAdminVouchers,
  saveAdminVoucher,
  setVoucherActive,
  listVoucherUsages,
} from '@/services/voucherAdminService';
import { reviewError } from '@/services/reviewService';
import { hasPermission } from '@/services/authz';
import {
  formatVoucherDate,
  voucherStatus,
  formatVoucherNumber,
  parseVoucherNumber,
  validVoucherNumber,
  voucherPageNumbers,
} from '@/services/voucher-admin.mjs';

const money = (value) => Number(value).toLocaleString("vi-VN") + " ₫";
const maxAmount = 9999999999.99;
const voucherPageSize = 12;
const vietnamOffset = "+07:00";
const vietnamNow = () => new Date(Date.now() + 7 * 60 * 60 * 1000).toISOString().slice(0, 16);
const fresh = () => ({
  code: "",
  discountType: "PERCENT",
  discountValue: "20",
  minAmount: "0",
  expiryDate: "",
  startDate: "",
  maxDiscount: "",
  perUserLimit: "",
  usageLimit: "10",
  isActive: true,
});
const statuses = {
  active: {
    label: "Đang áp dụng",
    style:
      "border-green-300 bg-green-50 text-green-800 dark:border-green-700 dark:bg-green-950 dark:text-green-200",
  },
  scheduled: {
    label: "Chưa có hiệu lực",
    style:
      "border-blue-200 bg-blue-50 text-blue-800 dark:border-blue-800 dark:bg-blue-950 dark:text-blue-200",
  },
  exhausted: {
    label: "Hết lượt",
    style:
      "border-orange-300 bg-orange-50 text-orange-800 dark:border-orange-700 dark:bg-orange-950 dark:text-orange-200",
  },
  expired: {
    label: "Hết hạn",
    style: "border-red-300 bg-red-50 text-red-800 dark:border-red-700 dark:bg-red-950 dark:text-red-200",
  },
  stopped: {
    label: "Đã ngừng",
    style:
      "border-gray-300 bg-gray-100 text-gray-700 dark:border-gray-600 dark:bg-gray-800 dark:text-gray-200",
  },
};

function VoucherNumberInput({ value, onChange, grouped = true, inputMode = "decimal", ...props }) {
  const input = useRef(null);
  const caret = useRef(null);
  useLayoutEffect(() => {
    if (caret.current !== null) {
      input.current?.setSelectionRange(caret.current, caret.current);
      caret.current = null;
    }
  });
  const change = (event) => {
    const field = event.target;
    const next = parseVoucherNumber(field.value, grouped);
    if (next === null) {
      field.value = formatVoucherNumber(value, grouped);
      return;
    }
    // Keep the caret at the same digit when grouping separators are inserted.
    const before = field.value.slice(0, field.selectionStart).replace(grouped ? /[.\s]/g : /\s/g, "");
    const formatted = formatVoucherNumber(next, grouped);
    let position = 0;
    const contentLength = grouped ? formatted.replace(/\./g, "").length : formatted.length;
    let remaining = Math.min(before.length, contentLength);
    while (position < formatted.length && remaining > 0) {
      if (!grouped || formatted[position] !== ".") remaining--;
      position++;
    }
    field.value = formatted;
    field.setSelectionRange(position, position);
    caret.current = position;
    onChange({ target: { name: props.name, value: next } });
  };
  return (
    <Input
      {...props}
      ref={input}
      type="text"
      inputMode={inputMode}
      value={formatVoucherNumber(value, grouped)}
      onChange={change}
      onFocus={(event) => {
        if (String(value) === "0") event.target.select();
      }}
      onClick={(event) => {
        if (String(value) === "0") event.currentTarget.select();
      }}
    />
  );
}

function VoucherField({ name, label, suffix, hint, error, numeric = false, ...props }) {
  const hintId = hint ? `voucher-${name}-hint` : undefined;
  const errorId = error ? `voucher-${name}-error` : undefined;
  const FieldInput = numeric ? VoucherNumberInput : Input;
  return (
    <div className="min-w-0 space-y-1.5 text-sm">
      <label htmlFor={`voucher-${name}`} className="block font-medium">
        {label}
      </label>
      <div className="relative">
        <FieldInput
          id={`voucher-${name}`}
          name={name}
          required
          aria-invalid={error ? true : undefined}
          aria-describedby={[hintId, errorId].filter(Boolean).join(" ") || undefined}
          className={`h-10 rounded-lg px-3 ${suffix ? "pr-14" : ""}`}
          {...props}
        />
        {suffix && (
          <span
            className="pointer-events-none absolute inset-y-0 right-3 flex items-center text-xs text-muted-foreground"
            aria-hidden="true"
          >
            {suffix}
          </span>
        )}
      </div>
      {hint && (
        <p id={hintId} className="text-xs leading-relaxed text-muted-foreground">
          {hint}
        </p>
      )}
      {error && (
        <p id={errorId} role="alert" className="text-xs leading-relaxed text-destructive">
          {error}
        </p>
      )}
    </div>
  );
}

function validateVoucher(form, used, fields) {
  const errors = {};
  const percent = form.discountType === "PERCENT";
  if (!/^[a-z0-9_-]{3,50}$/i.test(form.code.trim())) {
    errors.code = "Nhập từ 3 đến 50 chữ cái, chữ số, dấu gạch ngang hoặc dấu gạch dưới.";
  }
  if (!validVoucherNumber(form.discountValue, 0.01, percent ? 100 : maxAmount)) {
    errors.discountValue = percent
      ? "Nhập mức giảm lớn hơn 0 và tối đa 100%, với tối đa 2 chữ số thập phân."
      : `Nhập số tiền giảm từ 0,01 đến ${money(maxAmount)}, với tối đa 2 chữ số thập phân.`;
  }
  if (!validVoucherNumber(form.minAmount, 0, maxAmount)) {
    errors.minAmount = `Nhập giá trị đơn tối thiểu từ 0 đến ${money(maxAmount)}, với tối đa 2 chữ số thập phân.`;
  }
  if (!validVoucherNumber(form.usageLimit, used, 2147483647, true)) {
    errors.usageLimit =
      used > 0
        ? `Nhập số nguyên từ ${used.toLocaleString("vi-VN")} (số lượt đã dùng) đến 2.147.483.647.`
        : "Nhập số nguyên từ 0 đến 2.147.483.647.";
  }
  if (form.maxDiscount !== "" && !validVoucherNumber(form.maxDiscount, 0, maxAmount)) {
    errors.maxDiscount = "Nhập số tiền giảm tối đa hợp lệ.";
  }
  if (form.perUserLimit !== "" && !validVoucherNumber(form.perUserLimit, 1, 2147483647, true)) {
    errors.perUserLimit = "Nhập số nguyên từ 1 hoặc để trống nếu không giới hạn.";
  }
  if (form.startDate && !fields.startDate.validity.valid)
    errors.startDate = "Thời điểm bắt đầu không hợp lệ.";
  if (
    form.startDate &&
    form.expiryDate &&
    Date.parse(form.startDate + vietnamOffset) >= Date.parse(form.expiryDate + vietnamOffset)
  ) {
    errors.startDate = "Thời điểm bắt đầu phải trước thời điểm hết hạn.";
  }
  if (!form.expiryDate) {
    errors.expiryDate = "Chọn ngày và giờ hết hiệu lực theo giờ Việt Nam.";
  } else if (!fields.expiryDate.validity.valid || Date.parse(form.expiryDate + vietnamOffset) <= Date.now()) {
    errors.expiryDate = "Chọn thời điểm trong tương lai theo giờ Việt Nam.";
  }
  return errors;
}

export default function VouchersPage() {
  const [page, setPage] = useState({ items: [], total: 0 });
  const [skip, setSkip] = useState(0);
  const [search, setSearch] = useState("");
  const [statusFilter, setStatusFilter] = useState("all");
  const [discountTypeFilter, setDiscountTypeFilter] = useState("all");
  const [listLoading, setListLoading] = useState(false);
  const listRequest = useRef(0);
  const historyRequest = useRef(0);
  const [now, setNow] = useState(Date.now);
  const [form, setForm] = useState(null);
  const [formErrors, setFormErrors] = useState({});
  const [editingId, setEditingId] = useState(null);
  const [usage, setUsage] = useState(null);
  const [error, setError] = useState("");
  const [success, setSuccess] = useState("");
  const [busy, setBusy] = useState(false);
  const [saving, setSaving] = useState(false);
  const saveInProgress = useRef(false);
  const canWrite = hasPermission(["MANAGE_VOUCHERS"]);
  const load = async () => {
    const request = ++listRequest.current;
    setListLoading(true);
    setError("");
    try {
      const data = await listAdminVouchers(skip, voucherPageSize, search, {
        status: statusFilter,
        discountType: discountTypeFilter,
      });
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
    return () => {
      listRequest.current++;
    };
  }, [skip, search, statusFilter, discountTypeFilter]);
  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 1000);
    return () => {
      clearInterval(timer);
      historyRequest.current++;
    };
  }, []);
  const openHistory = async (voucher, historySkip = 0) => {
    const request = ++historyRequest.current;
    const selected = { id: voucher.id, code: voucher.code, skip: historySkip, take: 20 };
    setUsage({ ...selected, items: [], total: 0, loading: true, error: "" });
    try {
      const data = await listVoucherUsages(voucher.id, historySkip);
      if (request === historyRequest.current) setUsage({ ...selected, ...data, loading: false, error: "" });
    } catch (failure) {
      const status = failure.response?.status;
      const message =
        status === 404
          ? "Mã giảm giá không còn tồn tại."
          : status === 403
            ? "Bạn không có quyền xem lịch sử sử dụng."
            : !failure.response
              ? "Không kết nối được máy chủ. Vui lòng thử lại."
              : reviewError(failure);
      if (request === historyRequest.current)
        setUsage({ ...selected, items: [], total: 0, loading: false, error: message });
    }
  };
  const closeHistory = () => {
    historyRequest.current++;
    setUsage(null);
  };
  const act = async (operation) => {
    if (busy) return;
    setBusy(true);
    setError("");
    try {
      await operation();
    } catch (failure) {
      setError(reviewError(failure));
    } finally {
      setBusy(false);
    }
  };
  const edit = (voucher) => {
    setEditingId(voucher?.id ?? null);
    setForm(
      voucher
        ? {
            ...voucher,
            expiryDate: voucher.expiryDate.slice(0, 16),
            startDate: voucher.startDate?.slice(0, 16) ?? "",
            maxDiscount: voucher.maxDiscount ?? "",
            perUserLimit: voucher.perUserLimit ?? "",
          }
        : fresh()
    );
    setFormErrors({});
    setSuccess("");
  };

  const updateField = (event) => {
    const { name, value } = event.target;
    setForm((current) => ({
      ...current,
      [name]: value,
      ...(name === "discountType" ? { discountValue: "" } : {}),
    }));
    setFormErrors((current) => ({
      ...current,
      [name]: undefined,
      ...(name === "discountType" ? { discountValue: undefined } : {}),
      save: undefined,
    }));
  };

  const save = async (event) => {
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
    setError("");
    setSuccess("");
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
        ...(form.maxDiscount === "" ? {} : { maxDiscount: Number(form.maxDiscount) }),
        ...(form.perUserLimit === "" ? {} : { perUserLimit: Number(form.perUserLimit) }),
        ...(editingId && Number.isInteger(form.revision) ? { expectedRevision: form.revision } : {}),
        isActive: form.isActive,
      });
    } catch (failure) {
      const message = failure.response?.data?.message;
      if (failure.response?.status === 409 && message === "Ma voucher da ton tai.") {
        setFormErrors({ code: "Mã giảm giá này đã tồn tại" });
      } else if (
        failure.response?.status === 409 &&
        message === "Quota khong duoc nho hon so luot da dung."
      ) {
        setFormErrors({ usageLimit: "Số lượt tối đa phải bằng hoặc lớn hơn số lượt đã dùng." });
      } else {
        setFormErrors({ save: reviewError(failure) });
      }
    }

    try {
      if (saved) {
        setForm(null);
        setSuccess(editingId ? "Đã lưu thay đổi" : "Đã tạo mã giảm giá");
        setPage((current) =>
          editingId
            ? { ...current, items: current.items.map((item) => (item.id === saved.id ? saved : item)) }
            : {
                ...current,
                total: current.total + 1,
                items: skip === 0 ? [saved, ...current.items].slice(0, voucherPageSize) : [saved],
              }
        );
        if (!editingId && (skip > 0 || search)) {
          setSkip(0);
          setSearch("");
        } else await load();
      }
    } catch (failure) {
      setError(reviewError(failure));
    } finally {
      saveInProgress.current = false;
      setSaving(false);
      setBusy(false);
    }
  };

  const isPercent = form?.discountType === "PERCENT";
  const currentPage = skip / voucherPageSize + 1;
  const totalPages = Math.max(1, Math.ceil(page.total / voucherPageSize));
  const hasFilters = Boolean(search || statusFilter !== "all" || discountTypeFilter !== "all");
  return (
    <>
      <PageHeader title="Mã giảm giá" description="Quản lý ưu đãi cho đơn đặt sân và theo dõi lượt sử dụng.">
        {canWrite && (
          <Button disabled={busy} onClick={() => edit(null)}>
            <Plus className="size-4" /> Tạo mã giảm giá
          </Button>
        )}
      </PageHeader>
      {error && (
        <p role="alert" className="text-destructive mb-4">
          {error}
        </p>
      )}
      {success && (
        <p role="status" className="mb-4 text-sm font-medium">
          {success}
        </p>
      )}
      {form && (
        <Dialog
          open
          onOpenChange={(open) => {
            if (!open && !busy) setForm(null);
          }}
        >
          <DialogContent className="flex max-h-[90dvh] flex-col gap-0 overflow-hidden p-0 sm:max-w-2xl">
            <DialogHeader className="shrink-0 border-b px-5 py-5 pr-14 sm:px-6 sm:pr-14">
              <DialogTitle>{editingId ? "Chỉnh sửa mã giảm giá" : "Tạo mã giảm giá"}</DialogTitle>
              <DialogDescription>Thiết lập ưu đãi áp dụng cho đơn đặt sân.</DialogDescription>
            </DialogHeader>
            <form onSubmit={save} noValidate aria-busy={saving} className="flex min-h-0 flex-col">
              <div className="min-h-0 overflow-y-auto px-5 py-4 sm:px-6">
                <fieldset disabled={busy} className="min-w-0 space-y-4">
                  <div className="grid items-start gap-x-5 gap-y-3 sm:grid-cols-2">
                    <VoucherField
                      name="code"
                      label="Mã giảm giá"
                      maxLength={50}
                      placeholder="VD. GIAM30K"
                      hint="3–50 ký tự, gồm chữ, số, dấu - hoặc _."
                      autoComplete="off"
                      spellCheck={false}
                      value={form.code}
                      error={formErrors.code}
                      onChange={updateField}
                    />
                    <div className="min-w-0 space-y-1.5 text-sm">
                      <label htmlFor="voucher-discountType" className="block font-medium">
                        Hình thức giảm
                      </label>
                      <Select2
                        id="voucher-discountType"
                        name="discountType"
                        className="block h-10 w-full rounded-lg border border-input bg-background px-3 text-sm outline-none focus-visible:border-ring focus-visible:ring-3 focus-visible:ring-ring/50"
                        value={form.discountType}
                        onChange={updateField}
                      >
                        <option value="PERCENT">Theo phần trăm</option>
                        <option value="FIXED_AMOUNT">Theo số tiền</option>
                      </Select2>
                    </div>
                    <VoucherField
                      name="discountValue"
                      label={isPercent ? "Phần trăm giảm" : "Số tiền giảm"}
                      suffix={isPercent ? "%" : "₫"}
                      numeric
                      grouped={!isPercent}
                      placeholder={isPercent ? "VD. 20" : "VD. 30.000"}
                      value={form.discountValue}
                      error={formErrors.discountValue}
                      onChange={updateField}
                    />
                    <VoucherField
                      name="maxDiscount"
                      label="Mức giảm tối đa mỗi đơn"
                      suffix="₫"
                      numeric
                      required={false}
                      placeholder="Không giới hạn"
                      value={form.maxDiscount}
                      error={formErrors.maxDiscount}
                      onChange={updateField}
                    />
                  </div>
                  <div className="space-y-3 border-t pt-4">
                    <h3 className="text-sm font-semibold">Điều kiện sử dụng</h3>
                    <div className="grid items-start gap-x-4 gap-y-4 sm:grid-cols-3">
                      <VoucherField
                        name="minAmount"
                        label="Đơn tối thiểu"
                        suffix="₫"
                        hint="Nhập 0 để áp dụng cho mọi giá trị đơn."
                        numeric
                        value={form.minAmount}
                        error={formErrors.minAmount}
                        onChange={updateField}
                      />
                      <VoucherField
                        name="usageLimit"
                        label="Tổng lượt tối đa"
                        hint={
                          Number(form.usageLimit) === 0
                            ? "Mã có 0 lượt sẽ ở trạng thái hết lượt."
                            : "Dùng chung cho tất cả khách hàng."
                        }
                        numeric
                        suffix="lượt"
                        inputMode="numeric"
                        value={form.usageLimit}
                        error={formErrors.usageLimit}
                        onChange={updateField}
                      />
                      <VoucherField
                        name="perUserLimit"
                        label="Lượt dùng mỗi khách"
                        suffix="lượt"
                        numeric
                        required={false}
                        inputMode="numeric"
                        placeholder="Không giới hạn"
                        hint="Tính riêng cho từng tài khoản."
                        value={form.perUserLimit}
                        error={formErrors.perUserLimit}
                        onChange={updateField}
                      />
                    </div>
                  </div>
                  <div className="space-y-3 border-t pt-4">
                    <div className="flex flex-wrap items-center justify-between gap-1">
                      <h3 className="text-sm font-semibold">Thời gian áp dụng</h3>
                      <span className="text-xs text-muted-foreground">Giờ Việt Nam (UTC+7)</span>
                    </div>
                    <div className="grid items-start gap-x-5 gap-y-4 sm:grid-cols-2">
                      <VoucherField
                        name="startDate"
                        label="Bắt đầu"
                        hint="Để trống nếu không hẹn giờ bắt đầu."
                        type="datetime-local"
                        max={form.expiryDate || undefined}
                        step={60}
                        required={false}
                        value={form.startDate}
                        error={formErrors.startDate}
                        onChange={updateField}
                      />
                      <VoucherField
                        name="expiryDate"
                        label="Hết hạn"
                        type="datetime-local"
                        min={vietnamNow()}
                        step={60}
                        value={form.expiryDate}
                        error={formErrors.expiryDate}
                        onChange={updateField}
                      />
                    </div>
                  </div>
                  {editingId && (
                    <p className="rounded-lg bg-muted/50 p-3 text-xs leading-relaxed text-muted-foreground">
                      {"Thay đổi áp dụng cho những lần sử dụng tiếp theo. Tổng lượt sử dụng phải từ "}
                      {Number(form.used ?? 0).toLocaleString("vi-VN")} lượt trở lên, tương ứng với số lượt
                      khách đã dùng.
                    </p>
                  )}
                </fieldset>
              </div>
              <div className="shrink-0 space-y-3 border-t bg-muted/20 px-5 py-4 sm:px-6">
                {formErrors.save && (
                  <p role="alert" className="text-sm text-destructive">
                    {formErrors.save}
                  </p>
                )}
                <div className="flex justify-end gap-2">
                  <Button
                    type="button"
                    variant="outline"
                    className="h-10 px-4"
                    disabled={busy}
                    onClick={() => setForm(null)}
                  >
                    Hủy
                  </Button>
                  <Button type="submit" className="h-10 px-4" disabled={busy}>
                    {saving ? "Đang lưu…" : editingId ? "Lưu thay đổi" : "Lưu mã giảm giá"}
                  </Button>
                </div>
              </div>
            </form>
          </DialogContent>
        </Dialog>
      )}
      <div className="overflow-hidden rounded-xl border bg-card text-card-foreground">
        <div className="flex flex-wrap items-center gap-2 border-b p-3 sm:px-4">
          <div className="relative w-full sm:w-64">
            <label htmlFor="voucher-search" className="sr-only">
              Tìm theo mã giảm giá
            </label>
            <Search
              className="pointer-events-none absolute left-2.5 top-2 size-4 text-muted-foreground"
              aria-hidden="true"
            />
            <Input
              id="voucher-search"
              type="search"
              placeholder="Tìm mã, ví dụ GIAM30K"
              className="pl-8 pr-8 [&::-webkit-search-cancel-button]:hidden"
              value={search}
              disabled={busy}
              onChange={(event) => {
                setSearch(event.target.value);
                setSkip(0);
              }}
            />
            {search && (
              <Button
                variant="ghost"
                size="icon-xs"
                className="absolute right-1 top-1"
                disabled={busy}
                onClick={() => {
                  setSearch("");
                  setSkip(0);
                }}
              >
                <X className="size-3.5" />
                <span className="sr-only">Xóa tìm kiếm</span>
              </Button>
            )}
          </div>
          <label htmlFor="voucher-status-filter" className="sr-only">
            Lọc theo trạng thái
          </label>
          <Select2
            id="voucher-status-filter"
            className="h-8 w-[calc(50%-0.25rem)] min-w-0 rounded-lg border border-input bg-background px-2 text-xs outline-none focus-visible:ring-2 focus-visible:ring-ring sm:w-40"
            disabled={busy}
            value={statusFilter}
            onChange={(event) => {
              setStatusFilter(event.target.value);
              setSkip(0);
            }}
          >
            <option value="all">Tất cả trạng thái</option>
            {Object.entries(statuses).map(([value, status]) => (
              <option key={value} value={value}>
                {status.label}
              </option>
            ))}
          </Select2>
          <label htmlFor="voucher-type-filter" className="sr-only">
            Lọc theo hình thức giảm
          </label>
          <Select2
            id="voucher-type-filter"
            className="h-8 w-[calc(50%-0.25rem)] min-w-0 rounded-lg border border-input bg-background px-2 text-xs outline-none focus-visible:ring-2 focus-visible:ring-ring sm:w-40"
            disabled={busy}
            value={discountTypeFilter}
            onChange={(event) => {
              setDiscountTypeFilter(event.target.value);
              setSkip(0);
            }}
          >
            <option value="all">Tất cả hình thức</option>
            <option value="PERCENT">Theo phần trăm</option>
            <option value="FIXED_AMOUNT">Theo số tiền</option>
          </Select2>
          {hasFilters && (
            <Button
              size="sm"
              variant="ghost"
              disabled={busy}
              onClick={() => {
                setSearch("");
                setStatusFilter("all");
                setDiscountTypeFilter("all");
                setSkip(0);
              }}
            >
              Xóa bộ lọc
            </Button>
          )}
          {listLoading && (
            <p className="text-xs text-muted-foreground sm:ml-auto" role="status">
              Đang tải…
            </p>
          )}
        </div>
        <section className="divide-y" aria-label="Danh sách mã giảm giá" aria-busy={listLoading}>
          {page.items.map((voucher) => {
            const status = statuses[voucherStatus(voucher, now)];
            const usagePercent =
              voucher.usageLimit > 0 ? Math.min(100, (voucher.used / voucher.usageLimit) * 100) : 0;
            return (
              <article
                key={voucher.id}
                className="grid min-w-0 items-start gap-x-4 gap-y-3 px-3 py-3 text-sm sm:grid-cols-2 sm:px-4 xl:grid-cols-[minmax(0,1.2fr)_minmax(0,1.1fr)_minmax(0,1fr)_auto]"
              >
                <div className="min-w-0 space-y-1.5">
                  <div className="flex items-start gap-2">
                    <TicketPercent
                      className="mt-0.5 size-4 shrink-0 text-muted-foreground"
                      aria-hidden="true"
                    />
                    <h2 className="min-w-0 break-all font-mono text-sm font-bold leading-snug">
                      {voucher.code}
                    </h2>
                  </div>
                  <span
                    className={`inline-flex rounded-md border px-2 py-0.5 text-xs font-medium ${status.style}`}
                  >
                    {status.label}
                  </span>
                  <div className="space-y-1 text-xs leading-relaxed text-muted-foreground">
                    {voucher.startDate && <p>Bắt đầu {formatVoucherDate(voucher.startDate)}</p>}
                    <p>Hết hạn {formatVoucherDate(voucher.expiryDate)}</p>
                  </div>
                </div>
                <div className="min-w-0 space-y-1">
                  <p className="break-words text-lg font-bold tracking-tight">
                    {"Giảm "}
                    {voucher.discountType === "PERCENT"
                      ? Number(voucher.discountValue).toLocaleString("vi-VN") + "%"
                      : money(voucher.discountValue)}
                  </p>
                  <p className="text-xs leading-relaxed text-muted-foreground">
                    {Number(voucher.minAmount) === 0
                      ? "Không yêu cầu đơn tối thiểu"
                      : `Đơn từ ${money(voucher.minAmount)}`}
                  </p>
                  {voucher.maxDiscount != null && (
                    <p className="text-xs leading-relaxed text-muted-foreground">
                      Tối đa {money(voucher.maxDiscount)}/đơn
                    </p>
                  )}
                </div>
                <div className="min-w-0 space-y-1.5">
                  <p className="text-xs leading-relaxed">
                    {"Đã dùng "}
                    <span className="font-semibold tabular-nums">
                      {Number(voucher.used).toLocaleString("vi-VN")}/
                      {Number(voucher.usageLimit).toLocaleString("vi-VN")}
                    </span>
                    {" lượt"}
                  </p>
                  <div className="h-1.5 overflow-hidden rounded-full bg-muted" aria-hidden="true">
                    <div className="h-full rounded-full bg-primary" style={{ width: `${usagePercent}%` }} />
                  </div>
                  <p className="text-xs leading-relaxed text-muted-foreground">
                    {voucher.perUserLimit == null
                      ? "Không giới hạn lượt mỗi khách"
                      : `Tối đa ${Number(voucher.perUserLimit).toLocaleString("vi-VN")} lượt/khách`}
                  </p>
                </div>
                <div className="flex flex-wrap items-center gap-1.5 border-t pt-2 sm:border-t-0 sm:pt-0 xl:w-44 xl:justify-end">
                  {canWrite && (
                    <>
                      <Button size="sm" variant="outline" disabled={busy} onClick={() => edit(voucher)}>
                        Sửa
                      </Button>
                      <Button
                        size="sm"
                        variant="outline"
                        disabled={busy}
                        onClick={() =>
                          act(async () => {
                            await setVoucherActive(voucher.id, !voucher.isActive);
                            await load();
                          })
                        }
                      >
                        {voucher.isActive ? "Ngừng áp dụng" : "Bật lại"}
                      </Button>
                    </>
                  )}
                  <Button
                    size="sm"
                    variant="ghost"
                    className="text-muted-foreground xl:ml-auto"
                    onClick={() => openHistory(voucher)}
                  >
                    Lịch sử sử dụng
                  </Button>
                </div>
              </article>
            );
          })}
        </section>
        {!listLoading && !error && !page.items.length && (
          <div className="flex flex-col items-center gap-2 px-5 py-14 text-center">
            <TicketPercent className="mb-1 size-8 text-muted-foreground" aria-hidden="true" />
            <p className="text-sm font-medium">
              {hasFilters ? "Không tìm thấy mã phù hợp" : "Chưa có mã giảm giá"}
            </p>
            <p className="text-xs text-muted-foreground">
              {hasFilters
                ? "Thử đổi điều kiện hoặc xóa bộ lọc."
                : "Các mã ưu đãi cho đơn đặt sân sẽ hiển thị tại đây."}
            </p>
          </div>
        )}
        <nav
          aria-label="Phân trang mã giảm giá"
          className="flex flex-col gap-2 border-t bg-muted/20 px-3 py-2.5 sm:flex-row sm:items-center sm:justify-between sm:px-4"
        >
          <div className="flex flex-wrap gap-x-3 gap-y-1">
            <p className="text-xs text-muted-foreground" aria-live="polite">
              Hiển thị {page.total ? skip + 1 : 0}–{Math.min(skip + voucherPageSize, page.total)}
              {" trong "}
              {page.total} mã
            </p>
            <p className="text-xs text-muted-foreground">Giờ Việt Nam (UTC+7)</p>
          </div>
          {totalPages > 1 && (
            <div className="flex flex-wrap items-center gap-1">
              <Button
                variant="outline"
                disabled={currentPage <= 1 || busy || listLoading}
                onClick={() => setSkip(skip - voucherPageSize)}
              >
                Trước
              </Button>
              {voucherPageNumbers(currentPage, totalPages).map((number, index) =>
                number === "…" ? (
                  <span key={`ellipsis-${index}`} className="px-1 text-muted-foreground" aria-hidden="true">
                    …
                  </span>
                ) : (
                  <Button
                    key={number}
                    variant={number === currentPage ? "default" : "ghost"}
                    className="min-w-8"
                    aria-label={`Trang ${number}`}
                    aria-current={number === currentPage ? "page" : undefined}
                    disabled={busy || listLoading}
                    onClick={() => setSkip((number - 1) * voucherPageSize)}
                  >
                    {number}
                  </Button>
                )
              )}
              <Button
                variant="outline"
                disabled={currentPage >= totalPages || busy || listLoading}
                onClick={() => setSkip(skip + voucherPageSize)}
              >
                Sau
              </Button>
            </div>
          )}
        </nav>
      </div>
      <Dialog
        open={Boolean(usage)}
        onOpenChange={(open) => {
          if (!open) closeHistory();
        }}
      >
        <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-2xl dark:bg-slate-900 dark:text-slate-100">
          <DialogHeader>
            <DialogTitle className="pr-6">Lịch sử sử dụng · {usage?.code}</DialogTitle>
            <DialogDescription className="dark:text-slate-300">
              Thời điểm sử dụng được hiển thị theo giờ Việt Nam.
            </DialogDescription>
          </DialogHeader>
          {usage?.loading && <p role="status">Đang tải lịch sử…</p>}
          {usage?.error && (
            <div className="space-y-3">
              <p role="alert" className="text-destructive">
                {usage.error}
              </p>
              <Button variant="outline" onClick={() => openHistory(usage, usage.skip)}>
                Thử lại
              </Button>
            </div>
          )}
          {usage && !usage.loading && !usage.error && (
            <>
              {!usage.total ? (
                <p>Mã này chưa được sử dụng</p>
              ) : (
                <ul className="space-y-3">
                  {usage.items.map((item) => (
                    <li key={item.id} className="rounded-lg border p-3 space-y-1">
                      <p className="font-medium">Đơn {item.bookingCode || "#" + item.bookingId}</p>
                      <p>
                        {item.displayName?.trim()
                          ? `Khách hàng: ${item.displayName.trim()} (#${item.userId})`
                          : `Người dùng #${item.userId}`}
                        {" · Đã giảm "}
                        {money(item.discount)}
                      </p>
                      <p className="text-muted-foreground dark:text-slate-300">
                        {formatVoucherDate(item.usedAt)}
                      </p>
                    </li>
                  ))}
                </ul>
              )}
              {usage.total > usage.take && (
                <div className="flex items-center gap-3">
                  <Button
                    variant="outline"
                    disabled={usage.skip === 0}
                    onClick={() => openHistory(usage, usage.skip - usage.take)}
                  >
                    Trước
                  </Button>
                  <span>
                    {Math.floor(usage.skip / usage.take) + 1} / {Math.ceil(usage.total / usage.take)}
                  </span>
                  <Button
                    variant="outline"
                    disabled={usage.skip + usage.take >= usage.total}
                    onClick={() => openHistory(usage, usage.skip + usage.take)}
                  >
                    Sau
                  </Button>
                </div>
              )}
            </>
          )}
          <div>
            <Button variant="outline" onClick={closeHistory}>
              Đóng lịch sử
            </Button>
          </div>
        </DialogContent>
      </Dialog>
    </>
  );
}
