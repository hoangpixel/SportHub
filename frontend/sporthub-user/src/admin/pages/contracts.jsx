import { Select2 } from '@/components/ui/select2';
import {
  PlanEditor,
  PlatformSubscription,
  ContractChoice,
  useContractList,
  limitLabel,
  contractDate,
} from '@/admin/components/contract-forms';
import { useOwnerOperations } from '@/components/shared/owner-operations';
import SweetNotice from '@/components/shared/sweet-notice';
import CrudFormDialog from '@/components/shared/crud-form-dialog';
import { useCallback, useEffect, useState } from 'react';
import { Building2, Clock3, CreditCard, Layers, Search, Settings2, Wallet } from 'lucide-react';
import { QRCodeSVG } from 'qrcode.react';
import {
  Dialog,
  DialogContent,
  DialogHeader,
  DialogTitle,
  DialogDescription,
  DialogTrigger,
} from '@/components/ui/dialog';
import { showConfirmAlert } from '@/services/toast';
import { payrollDraft, payrollLocalTime } from '@/admin/components/payroll-draft.mjs';
import { Button } from '@/components/ui/button';
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { PageHeader, StatusBadge, paymentStatusMeta } from '@/components/shared';
import api from '@/config/axiosClient';
import { hasRole } from '@/services/authz';
import { Input as UiInput } from '@/components/ui/input';
import { formatVND } from '@/services/venueService';

const field = 'block w-full rounded border bg-background p-2';
const instant = (value) => new Date(value + '+07:00').toISOString();
const valueOf = (event) => Object.fromEntries(new FormData(event.currentTarget));
const receivingBanks = [
  ['970405', 'Agribank'],
  ['970418', 'BIDV'],
  ['970422', 'MB Bank'],
  ['970423', 'TPBank'],
  ['970424', 'Shinhan Bank'],
  ['970425', 'ABBank'],
  ['970426', 'MSB'],
  ['970427', 'VietABank'],
  ['970431', 'Eximbank'],
  ['970432', 'VPBank'],
  ['970433', 'VietBank'],
  ['970434', 'BVBank'],
  ['970436', 'Vietcombank'],
  ['970437', 'HDBank'],
  ['970438', 'BaoViet Bank'],
  ['970440', 'SeABank'],
  ['970441', 'VIB'],
  ['970443', 'SHB'],
  ['970448', 'OCB'],
  ['970449', 'LPBank'],
  ['970403', 'Sacombank'],
  ['970407', 'Techcombank'],
  ['970415', 'VietinBank'],
  ['970416', 'ACB'],
  ['970428', 'Nam A Bank'],
].sort(([, first], [, second]) => first.localeCompare(second, 'vi'));
const receivingBankAliases = {
  '970405': 'VBA VBARD',
  '970422': 'MB MBBank',
  '970423': 'TPB',
  '970407': 'TCB',
  '970415': 'CTG',
  '970436': 'VCB',
};
const defaultStaffTerms = `1. Nhân viên chỉ vận hành cơ sở và sân được phân công trong thời hạn hợp đồng, theo quyền được cấp. Quyền truy cập không được chuyển giao.
2. Nhân viên chỉ liên hệ khách đã đặt sân tại cơ sở được phân công và dùng dữ liệu khách hàng cho công việc.
3. Lương, tiền tệ và thời hạn theo hợp đồng. Hai bên thống nhất ca làm, lịch trả lương và điều chỉnh trước khi ký.
4. Chủ sở hữu ghi nhận kỳ lương và thanh toán trên hệ thống. Hai bên đối chiếu số tiền còn nợ khi kết thúc hợp đồng.
5. Khi hợp đồng kết thúc, quyền vận hành bị thu hồi. Lịch sử hợp đồng và phiếu lương được lưu giữ.
6. Nhân viên đọc và đồng ý với điều khoản trước khi chấp nhận.`;

function Input({ name, label, type = 'text', ...props }) {
  return (
    <label>
      {label}
      <input name={name} type={type} required className={field} {...props} />
    </label>
  );
}

function Section({ title, action, children }) {
  return (
    <section className="space-y-3 rounded-xl border p-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h2 className="font-semibold">{title}</h2>
        {action}
      </div>
      {children}
    </section>
  );
}

function ReceivingAccountPanel({ staff = false }) {
  const url = '/contracts/receiving-account';
  const [account, setAccount] = useState(null);
  const [draft, setDraft] = useState({ bankBin: '', accountNumber: '', accountHolder: '' });
  const [bankSearch, setBankSearch] = useState('');
  const [loadFailed, setLoadFailed] = useState(false);
  const [busy, setBusy] = useState(false);
  const [open, setOpen] = useState(false);
  const [message, setMessage] = useState('');
  const [error, setError] = useState('');

  const loadAccount = useCallback(
    (signal) =>
      api.get(url, signal ? { signal } : undefined).then(({ data }) => {
        const saved = data || null;
        setAccount(saved);
        setDraft({
          bankBin: saved?.bankBin || '',
          accountNumber: saved?.accountNumber || '',
          accountHolder: saved?.accountHolder || '',
        });
        setLoadFailed(false);
      }),
    []
  );

  useEffect(() => {
    const request = new AbortController();
    loadAccount(request.signal).catch(() => {
      if (!request.signal.aborted) setLoadFailed(true);
    });
    return () => request.abort();
  }, [loadAccount]);

  const matchingBanks = receivingBanks.filter(([bin, name]) =>
    `${name} ${bin} ${receivingBankAliases[bin] || ''}`
      .toLocaleLowerCase('vi')
      .includes(bankSearch.trim().toLocaleLowerCase('vi'))
  );
  const knownBank = receivingBanks.find(([bin]) => bin === draft.bankBin);
  const savedBank = receivingBanks.find(([bin]) => bin === account?.bankBin);

  function openForm() {
    setDraft({
      bankBin: account?.bankBin || '',
      accountNumber: account?.accountNumber || '',
      accountHolder: account?.accountHolder || '',
    });
    setBankSearch('');
    setError('');
    setOpen(true);
  }

  async function save(event) {
    event.preventDefault();
    if (busy) return;
    setBusy(true);
    setMessage('');
    setError('');
    try {
      await api.put(url, draft);
      setAccount((previous) => ({ ...previous, ...draft }));
      setOpen(false);
      setMessage(staff ? 'Đã lưu tài khoản nhận lương.' : 'Đã lưu tài khoản nhận phí nền tảng.');
      try {
        await loadAccount();
      } catch {
        setMessage('Đã lưu tài khoản. Không tải lại được trạng thái; hãy tải lại trang để kiểm tra.');
      }
    } catch (failure) {
      setError(failure.response?.data?.message || 'Không lưu được tài khoản nhận tiền.');
    } finally {
      setBusy(false);
    }
  }

  return (
    <>
      <section className="flex flex-wrap items-center justify-between gap-4 rounded-2xl border border-dashed bg-card px-4 py-4 sm:px-5">
        <div className="flex min-w-0 items-center gap-3">
          <span className="grid size-10 shrink-0 place-items-center rounded-xl bg-primary/10 text-primary">
            <CreditCard className="size-5" aria-hidden="true" />
          </span>
          <div className="min-w-0">
            <h2 className="text-sm font-semibold">
              {staff ? 'Tài khoản nhận lương' : 'Tài khoản nhận chuyển khoản'}
            </h2>
            {account ? (
              <p className="mt-1 truncate text-xs text-muted-foreground">
                {savedBank?.[1] || account.bankBin} · {account.accountNumber} · {account.accountHolder}
              </p>
            ) : (
              <p className="mt-1 text-xs text-muted-foreground">
                {loadFailed
                  ? 'Không tải được thông tin tài khoản nhận tiền.'
                  : 'Chưa cấu hình tài khoản nhận tiền'}
              </p>
            )}
            {!staff && account?.bankBin && (
              <p className="mt-1 text-xs text-muted-foreground">
                Đối soát SePay: {account.sePayConfigured ? 'Đã cấu hình' : 'Đang đối soát thủ công'}
              </p>
            )}
          </div>
        </div>
        <Button type="button" variant="outline" className="shrink-0" onClick={openForm}>
          <Settings2 className="size-4" aria-hidden="true" />
          {staff ? 'Cấu hình tài khoản nhận lương' : 'Cấu hình tài khoản nhận'}
        </Button>
        {message && (
          <p role="status" className="w-full text-sm text-success">
            {message}
          </p>
        )}
        {loadFailed && (
          <Button
            type="button"
            variant="link"
            className="h-auto p-0"
            onClick={() => loadAccount().catch(() => setLoadFailed(true))}
          >
            Thử tải lại
          </Button>
        )}
      </section>

      <Dialog
        open={open}
        onOpenChange={(next) => {
          if (!busy) setOpen(next);
        }}
      >
        <DialogContent className="max-h-[90dvh] gap-0 overflow-y-auto p-0 sm:max-w-xl">
          <DialogHeader className="border-b bg-muted/30 px-6 py-5 pr-14">
            <div className="flex items-center gap-3">
              <span className="grid size-10 shrink-0 place-items-center rounded-xl bg-primary/10 text-primary">
                <Building2 className="size-5" aria-hidden="true" />
              </span>
              <div className="space-y-1">
                <DialogTitle>
                  {staff ? 'Cấu hình tài khoản nhận lương' : 'Cấu hình tài khoản nhận'}
                </DialogTitle>
                <DialogDescription>
                  {staff
                    ? 'Nhập tài khoản ngân hàng của bạn để Owner chuyển lương. Kiểm tra kỹ thông tin trước khi lưu.'
                    : 'Chọn ngân hàng và kiểm tra đúng số tài khoản, tên chủ tài khoản trước khi lưu.'}
                </DialogDescription>
              </div>
            </div>
          </DialogHeader>
          <form onSubmit={save} className="grid gap-5 p-6">
            <section className="grid gap-3">
              <div className="border-b pb-2">
                <h3 className="text-sm font-semibold">Ngân hàng nhận {staff ? 'lương' : 'tiền'}</h3>
                <p className="mt-1 text-xs text-muted-foreground">
                  Chọn ngân hàng để hệ thống tự điền đúng mã BIN.
                </p>
              </div>
              <label className="grid gap-1.5 text-sm font-medium">
                Tìm ngân hàng
                <span className="relative">
                  <Search
                    className="pointer-events-none absolute left-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground"
                    aria-hidden="true"
                  />
                  <UiInput
                    value={bankSearch}
                    onChange={(event) => setBankSearch(event.target.value)}
                    placeholder="Tên ngân hàng, tên viết tắt hoặc BIN..."
                    className="pl-9"
                    autoComplete="off"
                  />
                </span>
              </label>
              <label className="grid gap-1.5 text-sm font-medium">
                Ngân hàng
                <Select2
                  required
                  value={draft.bankBin}
                  onChange={(event) => setDraft((value) => ({ ...value, bankBin: event.target.value }))}
                  className="h-10 w-full rounded-lg border border-input bg-background px-3 text-sm"
                >
                  <option value="" disabled>
                    Chọn ngân hàng nhận tiền
                  </option>
                  {draft.bankBin && !matchingBanks.some(([bin]) => bin === draft.bankBin) && (
                    <option value={draft.bankBin}>
                      {knownBank?.[1] || `Ngân hàng đã lưu (${draft.bankBin})`}
                    </option>
                  )}
                  {matchingBanks.map(([bin, name]) => (
                    <option key={bin} value={bin}>
                      {name}
                    </option>
                  ))}
                </Select2>
                {!matchingBanks.length && (
                  <span role="status" className="text-xs text-muted-foreground">
                    Không tìm thấy ngân hàng phù hợp trong danh sách.
                  </span>
                )}
              </label>
              <label className="grid gap-1.5 text-sm font-medium">
                Mã BIN ngân hàng
                <UiInput
                  value={draft.bankBin}
                  placeholder="Tự điền khi chọn ngân hàng"
                  readOnly
                  aria-readonly="true"
                />
              </label>
            </section>

            <section className="grid gap-3">
              <div className="border-b pb-2">
                <h3 className="text-sm font-semibold">Thông tin tài khoản</h3>
                <p className="mt-1 text-xs text-muted-foreground">
                  Nhập đúng tài khoản thuộc ngân hàng đã chọn.
                </p>
              </div>
              <label className="grid gap-1.5 text-sm font-medium">
                Số tài khoản
                <UiInput
                  required
                  inputMode="numeric"
                  autoComplete="off"
                  pattern="[0-9]{1,34}"
                  maxLength={34}
                  value={draft.accountNumber}
                  onChange={(event) => setDraft((value) => ({ ...value, accountNumber: event.target.value }))}
                />
              </label>
              <label className="grid gap-1.5 text-sm font-medium">
                Tên chủ tài khoản
                <UiInput
                  required
                  maxLength={150}
                  placeholder="Ví dụ: LE MINH HUY (in hoa, không dấu)"
                  value={draft.accountHolder}
                  onChange={(event) => setDraft((value) => ({ ...value, accountHolder: event.target.value }))}
                />
              </label>
              <p className="text-xs text-muted-foreground">
                {staff
                  ? 'Owner sử dụng thông tin này để chuyển lương và ghi nhận thanh toán trong kỳ lương.'
                  : 'Hóa đơn đã cấp QR giữ nguyên thông tin nhận tiền ban đầu.'}
              </p>
            </section>
            {error && (
              <p role="alert" className="text-sm text-destructive">
                {error}
              </p>
            )}
            <Button type="submit" className="w-full" disabled={busy || !draft.bankBin}>
              {busy ? 'Đang lưu…' : staff ? 'Lưu tài khoản nhận lương' : 'Lưu tài khoản'}
            </Button>
          </form>
        </DialogContent>
      </Dialog>
    </>
  );
}

function PayrollForm({ contract, periods, busy, error, onSubmit }) {
  const [selection, setSelection] = useState('');
  const now = Date.now();
  const monthly = payrollDraft(contract, periods, now);
  const today = payrollDraft(contract, periods, now, 'today');
  const final = payrollDraft(contract, periods, now, 'final');
  const mode = selection || (monthly ? 'monthly' : final ? 'final' : 'today');
  const draft = { monthly, today, final }[mode];
  const custom = mode === 'custom';
  const canConfirm = custom || Boolean(draft);

  if (!monthly && !today && !final) return null;

  return (
    <CrudFormDialog
      title="Chốt kỳ lương"
      triggerVariant="default"
      busy={busy}
      error={error}
      className="grid gap-2 sm:grid-cols-3"
      onSubmit={onSubmit}
    >
      <label className="col-span-full">
        Kỳ lương
        <Select2 className={field} value={mode} onChange={(event) => setSelection(event.target.value)}>
          <option value="monthly">Tháng đã hoàn tất</option>
          <option value="today">Chốt đến hôm nay</option>
          {(final || mode === 'final') && <option value="final">Kỳ cuối hợp đồng</option>}
          <option value="custom">Tùy chỉnh kỳ</option>
        </Select2>
      </label>
      <p className="col-span-full text-sm text-muted-foreground">
        {custom
          ? 'Nhập khoảng thời gian đã làm việc và hạn trả lương.'
          : draft
            ? 'Hạn trả được đặt sau cuối kỳ 5 ngày. Bạn có thể sửa số tiền và khoản điều chỉnh trước khi chốt.'
            : 'Không còn khoảng thời gian đủ điều kiện trong kỳ đã chọn. Hãy chọn kỳ khác hoặc tùy chỉnh.'}
      </p>
      {canConfirm && (
        <fieldset
          key={mode + (draft?.startAt ?? '')}
          disabled={busy}
          className="col-span-full grid gap-2 sm:grid-cols-3"
        >
          <Input
            name="startAt"
            label="Đầu kỳ (giờ Việt Nam)"
            type="datetime-local"
            step={1}
            readOnly={!custom}
            defaultValue={draft?.startAt}
          />
          <Input
            name="endAt"
            label="Cuối kỳ (giờ Việt Nam)"
            type="datetime-local"
            step={1}
            readOnly={!custom}
            defaultValue={draft?.endAt}
            max={payrollLocalTime(now)}
          />
          <Input
            name="dueAt"
            label="Hạn trả (giờ Việt Nam)"
            type="datetime-local"
            step={1}
            readOnly={!custom}
            defaultValue={draft?.dueAt}
          />
          <Input
            name="gross"
            label="Lương kỳ này"
            type="number"
            min={0}
            step="0.01"
            defaultValue={draft?.gross ?? contract.agreed_rate}
          />
          <Input name="adjustment" label="Điều chỉnh" type="number" step="0.01" defaultValue={0} />
        </fieldset>
      )}
      <div className="col-span-full flex justify-center pt-2">
        <Button type="submit" className="min-w-40" disabled={busy || !canConfirm}>
          Xác nhận chốt lương
        </Button>
      </div>
    </CrudFormDialog>
  );
}

function PayrollPaymentDialog({ period, remaining, onPaid }) {
  const [open, setOpen] = useState(false);
  const [payment, setPayment] = useState(null);
  const [qrLoading, setQrLoading] = useState(false);
  const [qrError, setQrError] = useState('');
  const [paymentError, setPaymentError] = useState('');
  const [amount, setAmount] = useState('');
  const [reference, setReference] = useState('');
  const [saving, setSaving] = useState(false);
  const defaultAmount = period.currency === 'VND' ? Math.round(remaining) : remaining;

  function handleOpenChange(next) {
    setOpen(next);
    if (next) {
      setPayment(null);
      setQrError('');
      setPaymentError('');
      setAmount(String(defaultAmount));
      setReference('');
    }
  }

  useEffect(() => {
    if (!open || period.currency !== 'VND') return undefined;
    const request = new AbortController();
    setPayment(null);
    setQrError('');
    setQrLoading(true);
    api
      .get(`/owner/payroll/${period.id}/vietqr`, { signal: request.signal })
      .then(({ data }) => {
        if (!request.signal.aborted) setPayment(data);
      })
      .catch((failure) => {
        if (!request.signal.aborted) {
          const status = failure.response?.status;
          const message =
            failure.response?.data?.message ||
            failure.response?.data?.detail ||
            (status === 404
              ? 'API chưa nhận diện chức năng VietQR. Hãy khởi động lại backend rồi thử lại.'
              : status === 401 || status === 403
                ? 'Phiên đăng nhập không còn quyền tạo mã QR. Hãy đăng nhập lại bằng tài khoản Owner.'
                : 'Không tạo được mã QR nhận lương.');
          setQrError(message);
        }
      })
      .finally(() => {
        if (!request.signal.aborted) setQrLoading(false);
      });
    return () => request.abort();
  }, [open, period.currency, period.id]);

  async function handleSubmit(event) {
    event.preventDefault();
    setSaving(true);
    setPaymentError('');
    try {
      await api.post(`/owner/payroll/${period.id}/payments`, {
        amount: Number(amount),
        currency: period.currency,
        reference,
      });
      onPaid();
      setOpen(false);
    } catch (failure) {
      setPaymentError(failure.response?.data?.message || 'Không ghi nhận được khoản thanh toán.');
    } finally {
      setSaving(false);
    }
  }

  const bankName = receivingBanks.find(([bin]) => bin === payment?.bankBin)?.[1];
  return (
    <Dialog open={open} onOpenChange={handleOpenChange}>
      <DialogTrigger render={<Button type="button" className="justify-self-start" />}>
        <Wallet aria-hidden="true" /> Thanh toán lương
      </DialogTrigger>
      <DialogContent className="max-h-[90dvh] overflow-y-auto sm:max-w-md">
        <DialogHeader>
          <DialogTitle>Thanh toán lương kỳ #{period.id}</DialogTitle>
          <DialogDescription>
            {period.currency === 'VND'
              ? 'Quét mã bằng ứng dụng ngân hàng, sau đó nhập mã giao dịch để ghi nhận khoản đã chuyển.'
              : 'Nhập số tiền và mã giao dịch sau khi chuyển khoản.'}
          </DialogDescription>
        </DialogHeader>
        {period.currency === 'VND' &&
          (qrLoading ? (
            <p role="status">Đang tạo mã VietQR…</p>
          ) : qrError ? (
            <p role="alert" className="text-destructive">
              {qrError} Bạn vẫn có thể ghi nhận khoản đã chuyển bên dưới.
            </p>
          ) : (
            payment && (
              <>
                <div className="mx-auto max-w-full rounded-xl border bg-white p-3">
                  <QRCodeSVG
                    value={payment.qrPayload}
                    size={240}
                    marginSize={4}
                    className="h-auto max-w-full"
                    title="VietQR thanh toán lương nhân viên"
                  />
                </div>
                <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-2 text-sm">
                  <dt>Ngân hàng</dt>
                  <dd>{bankName || payment.bankBin}</dd>
                  <dt>Số tài khoản</dt>
                  <dd className="break-all font-mono">{payment.accountNumber}</dd>
                  <dt>Chủ tài khoản</dt>
                  <dd className="break-words">{payment.accountHolder}</dd>
                  <dt>Số tiền</dt>
                  <dd className="font-semibold">{money(payment.amount)}</dd>
                  <dt>Nội dung</dt>
                  <dd className="break-all font-mono">{payment.transferContent}</dd>
                </dl>
              </>
            )
          ))}
        <form className="space-y-3 border-t pt-4" onSubmit={handleSubmit}>
          <p className="text-sm text-muted-foreground">
            {payment
              ? 'Sau khi chuyển khoản thành công, nhập mã giao dịch ngân hàng để cập nhật phiếu lương.'
              : 'Nhập số tiền thực tế đã chuyển và mã giao dịch ngân hàng.'}
          </p>
          <Input
            name="amount"
            label="Số tiền đã chuyển"
            type="number"
            min={period.currency === 'VND' ? '1' : '0.01'}
            max={remaining}
            step={period.currency === 'VND' ? '1' : '0.01'}
            value={amount}
            onChange={(event) => setAmount(event.target.value)}
          />
          <Input
            name="reference"
            label="Mã giao dịch ngân hàng"
            maxLength={100}
            value={reference}
            onChange={(event) => setReference(event.target.value)}
          />
          {paymentError && (
            <p role="alert" className="text-sm text-destructive">
              {paymentError}
            </p>
          )}
          <Button type="submit" className="w-full" disabled={saving || !amount || !reference.trim()}>
            {saving ? 'Đang ghi nhận…' : 'Ghi nhận thanh toán'}
          </Button>
        </form>
      </DialogContent>
    </Dialog>
  );
}

export default function ContractsPage() {
  const { allowed } = useOwnerOperations();
  const admin = hasRole(['ROLE_ADMIN']);
  const owner = !admin && hasRole(['ROLE_OWNER']);
  const canConfigureReceivingAccount = admin || hasRole(['ROLE_STAFF']);
  const [data, setData] = useState({ plans: [], billing: [], staff: [], payroll: [] });
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [revision, setRevision] = useState(0);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    const refresh = () => setRevision((value) => value + 1);
    const timer = setInterval(refresh, 30000);
    window.addEventListener('focus', refresh);
    return () => {
      clearInterval(timer);
      window.removeEventListener('focus', refresh);
    };
  }, []);

  useEffect(() => {
    const request = new AbortController();
    setLoading(true);
    const get = (url) => api.get(url, { signal: request.signal }).then((response) => response.data);
    Promise.all([
      admin || owner ? get('/platform-plans') : [],
      admin ? get('/admin/platform-contracts') : owner ? get('/owner/billing') : [],
      owner ? get('/owner/staff-contracts') : admin ? [] : get('/staff/contracts'),
      owner ? get('/owner/payroll') : admin ? [] : get('/staff/payslips'),
    ])
      .then(([plans, billing, staff, payroll]) => {
        if (!request.signal.aborted) setData({ plans, billing, staff, payroll });
      })
      .catch((failure) => {
        if (!request.signal.aborted) setError(failure.response?.data?.message || 'Không tải được hợp đồng.');
      })
      .finally(() => {
        if (!request.signal.aborted) setLoading(false);
      });
    return () => request.abort();
  }, [admin, owner, revision]);

  async function run(url, body, method = 'post') {
    setBusy(true);
    setError('');
    try {
      await api[method](url, body);
      setRevision((previous) => previous + 1);
      window.dispatchEvent(new Event('owner-entitlement-changed'));
    } catch (failure) {
      setError(failure.response?.data?.message || 'Không lưu được thay đổi.');
    } finally {
      setBusy(false);
    }
  }

  const refreshAfterPayment = useCallback(() => {
    setRevision((previous) => previous + 1);
    window.dispatchEvent(new Event('owner-entitlement-changed'));
  }, []);

  const submit = (handler) => (event) => {
    event.preventDefault();
    handler(valueOf(event));
  };

  const staffList = useContractList(
    data.staff,
    (c) => [c.id, c.staff_username, c.owner_username].join(' '),
    undefined,
    (contract) => ['OFFERED', 'SCHEDULED', 'ACTIVE'].includes(contract.status)
  );
  const payrollList = useContractList(
    data.payroll,
    (p) => [p.id, p.staff_username, p.owner_username].join(' '),
    (p) =>
      Number(p.paid_amount) >= Number(p.net_amount)
        ? 'PAID'
        : Number(p.paid_amount) > 0
          ? 'PARTIAL'
          : 'UNPAID'
  );
  const pendingApprovalCount = new Set(
    data.billing.filter((row) => row.status === 'PENDING_APPROVAL').map((row) => row.id)
  ).size;
  const unpaidInvoiceCount = new Set(
    data.billing
      .filter((row) => row.invoice_id != null && row.invoice_status === 'UNPAID')
      .map((row) => row.invoice_id)
  ).size;
  const activeStaffContracts = data.staff.filter((contract) =>
    ['ACTIVE', 'SCHEDULED'].includes(contract.status)
  ).length;
  const awaitingStaffContracts = data.staff.filter((contract) => contract.status === 'OFFERED').length;
  const unpaidPayrollPeriods = data.payroll.filter(
    (period) => Number(period.paid_amount) < Number(period.net_amount)
  ).length;

  return (
    <div className="space-y-4">
      <PageHeader title="Hợp đồng" />
      <div className="grid gap-3 sm:grid-cols-3">
        {admin ? (
          <>
            <ContractMetric
              icon={Layers}
              label="Gói đang mở"
              value={data.plans.length}
              loading={loading}
              tone="success"
            />
            <ContractMetric
              icon={Clock3}
              label="Yêu cầu chờ duyệt"
              value={pendingApprovalCount}
              loading={loading}
              tone="warning"
            />
            <ContractMetric
              icon={CreditCard}
              label="Hóa đơn chưa thanh toán"
              value={unpaidInvoiceCount}
              loading={loading}
              tone="info"
            />
          </>
        ) : owner ? (
          <>
            <ContractMetric
              icon={Layers}
              label="Hợp đồng nhân viên đang quản lý"
              value={activeStaffContracts}
              loading={loading}
              tone="success"
            />
            <ContractMetric
              icon={Clock3}
              label="Lời mời chờ nhân viên phản hồi"
              value={awaitingStaffContracts}
              loading={loading}
              tone="warning"
            />
            <ContractMetric
              icon={CreditCard}
              label="Kỳ lương còn cần thanh toán"
              value={unpaidPayrollPeriods}
              loading={loading}
              tone="info"
            />
          </>
        ) : (
          <>
            <ContractMetric
              icon={Layers}
              label="Hợp đồng đang hiệu lực"
              value={data.staff.filter((contract) => contract.status === 'ACTIVE').length}
              loading={loading}
              tone="success"
            />
            <ContractMetric
              icon={Clock3}
              label="Hợp đồng chờ xác nhận"
              value={awaitingStaffContracts}
              loading={loading}
              tone="warning"
            />
            <ContractMetric
              icon={CreditCard}
              label="Phiếu lương chưa thanh toán đủ"
              value={unpaidPayrollPeriods}
              loading={loading}
              tone="info"
            />
          </>
        )}
      </div>
      {canConfigureReceivingAccount && <ReceivingAccountPanel staff={!admin} />}
      {owner && (
        <section className="flex items-start gap-3 rounded-xl border border-dashed bg-card px-4 py-3.5">
          <Wallet className="mt-0.5 size-5 shrink-0 text-primary" aria-hidden="true" />
          <div>
            <h2 className="text-sm font-semibold">Thanh toán lương nhân viên</h2>
            <p className="mt-1 text-xs leading-relaxed text-muted-foreground">
              Nhân viên tự cấu hình tài khoản nhận lương trong trang Hợp đồng. Owner ghi nhận khoản đã chuyển
              tại tab Kỳ lương.
            </p>
          </div>
        </section>
      )}
      {error && <SweetNotice>{error}</SweetNotice>}
      <Tabs
        defaultValue={admin ? 'plans' : owner ? 'platform' : 'staff'}
        className="space-y-2"
        onValueChange={() => setError('')}
      >
        <TabsList aria-label="Danh mục hợp đồng" className="h-auto max-w-full flex-wrap justify-start gap-1">
          {admin && (
            <TabsTrigger value="plans" className="px-3 py-1.5">
              Gói nền tảng
            </TabsTrigger>
          )}
          {(admin || owner) && (
            <TabsTrigger value="platform" className="px-3 py-1.5">
              Hợp đồng nền tảng
            </TabsTrigger>
          )}
          {!admin && (
            <TabsTrigger value="staff" className="px-3 py-1.5">
              {owner ? 'Hợp đồng nhân viên' : 'Hợp đồng của tôi'}
            </TabsTrigger>
          )}
          {!admin && (
            <TabsTrigger value="payroll" className="px-3 py-1.5">
              {owner ? 'Kỳ lương' : 'Phiếu lương'}
            </TabsTrigger>
          )}
        </TabsList>
        {admin && (
          <TabsContent value="plans">
            <Section
              title="Danh sách gói nền tảng"
              action={
                <PlanEditor busy={busy} error={error} onSave={(v) => run('/admin/platform-plans', v)} />
              }
            >
              {loading && data.plans.length === 0 ? (
                <p role="status">Đang tải danh sách gói…</p>
              ) : data.plans.length === 0 ? (
                <p>Chưa có gói nền tảng.</p>
              ) : (
                <div className="overflow-x-auto">
                  <table className="w-full text-left text-sm">
                    <thead>
                      <tr>
                        <th className="p-2">Mã gói</th>
                        <th className="p-2">Tên gói</th>
                        <th className="p-2">Phí mỗi kỳ</th>
                        <th className="p-2">Chu kỳ</th>
                        <th className="p-2">Hạn mức</th>
                        <th className="p-2">Thao tác</th>
                      </tr>
                    </thead>
                    <tbody>
                      {data.plans.map((plan) => (
                        <tr key={plan.id} className="border-t">
                          <td className="p-2">{plan.code}</td>
                          <td className="p-2">{plan.name}</td>
                          <td className="p-2">
                            {Number(plan.fee_amount).toLocaleString('vi-VN')} {plan.currency}
                          </td>
                          <td className="p-2">{plan.billing_cycle === 'MONTHLY' ? 'Tháng' : 'Năm'}</td>
                          <td className="p-2 text-xs">
                            Cơ sở: {limitLabel(plan.max_venues)}
                            <br />
                            Staff: {limitLabel(plan.max_staff)}
                          </td>
                          <td className="p-2">
                            <PlanEditor
                              key={plan.terms_hash}
                              plan={plan}
                              busy={busy}
                              error={error}
                              onSave={(v) => run('/admin/platform-plans/' + plan.id, v, 'put')}
                            />
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
            </Section>
          </TabsContent>
        )}
        {(admin || owner) && (
          <TabsContent value="platform">
            <Section
              title="Hợp đồng và kỳ phí nền tảng"
              action={
                owner && (
                  <PlatformSubscription
                    plans={data.plans}
                    busy={busy}
                    error={error}
                    onSave={(v) => run('/owner/platform-contracts', v)}
                  />
                )
              }
            >
              {loading ? (
                <p role="status">Đang tải hợp đồng…</p>
              ) : (
                data.billing.length === 0 && <p>Chưa có hợp đồng.</p>
              )}
              {data.billing.length > 0 && (
                <PlatformContractList
                  rows={data.billing}
                  admin={admin}
                  busy={busy}
                  error={error}
                  run={run}
                  submit={submit}
                  onPaymentConfirmed={refreshAfterPayment}
                />
              )}
            </Section>
          </TabsContent>
        )}
        {!admin && (
          <TabsContent value="staff">
            <Section
              title={owner ? 'Hợp đồng nhân viên' : 'Hợp đồng của tôi'}
              action={
                owner && (
                  <CrudFormDialog
                    title="Mời nhân viên ký hợp đồng"
                    triggerVariant="default"
                    disabled={!allowed}
                    busy={busy}
                    error={error}
                    contentClassName="overflow-y-clip sm:max-w-3xl"
                    className="grid gap-x-3 gap-y-2 sm:grid-cols-2"
                    onSubmit={submit((v) =>
                      run('/owner/staff-contracts', {
                        ...v,
                        staffId: Number(v.staffId),
                        rate: Number(v.rate),
                        startAt: instant(v.startAt),
                        durationMonths: Number(v.durationMonths),
                      })
                    )}
                  >
                    <div className="col-span-full">
                      <ContractChoice
                        name="staffId"
                        label="Nhân viên nhận lời mời"
                        url="/owner/contracts/staff-options"
                        disabled={!allowed}
                        className="grid items-end gap-x-3 gap-y-2 sm:grid-cols-2"
                      />
                    </div>
                    <Input name="startAt" label="Bắt đầu (giờ Việt Nam)" type="datetime-local" />
                    <Input
                      name="durationMonths"
                      label="Thời hạn hợp đồng (tháng)"
                      type="number"
                      min={1}
                      max={120}
                      step={1}
                      defaultValue={1}
                    />
                    <Input name="rate" label="Lương theo tháng" type="number" min={0} step="0.01" />
                    <Input name="currency" label="Tiền tệ" defaultValue="VND" pattern="[A-Z]{3}" />
                    <label className="col-span-full space-y-1">
                      Điều khoản hợp đồng
                      <textarea
                        name="terms"
                        required
                        maxLength={2000}
                        rows={6}
                        defaultValue={defaultStaffTerms}
                        className={`${field} resize-none overflow-clip text-sm leading-snug [field-sizing:content]`}
                      />
                      <span className="block text-xs text-muted-foreground">
                        Có thể sửa điều khoản trước khi gửi.
                      </span>
                    </label>
                    <div className="col-span-full flex w-full justify-center pt-2">
                      <Button type="submit" className="min-w-40" disabled={busy}>
                        Gửi hợp đồng
                      </Button>
                    </div>
                  </CrudFormDialog>
                )
              }
            >
              {data.staff.length === 0 && <p>Chưa có hợp đồng.</p>}
              {staffList.controls}
              {staffList.items.map((contract) => (
                <article className="space-y-2 border-b pb-3" key={contract.id}>
                  <div className="flex flex-wrap items-center gap-2">
                    <h3 className="font-medium">
                      {owner ? contract.staff_username : contract.owner_username}
                    </h3>
                    <ContractStatus status={contract.status} />
                  </div>
                  <p>
                    {Number(contract.agreed_rate).toLocaleString('vi-VN')} {contract.currency}
                    {" / tháng · "}
                    {contractDate(contract.start_at)} – {contractDate(contract.end_at)}
                  </p>
                  <div className="flex flex-wrap items-center gap-2">
                    <Dialog>
                      <DialogTrigger
                        render={<Button className="bg-info text-info-foreground hover:bg-info/90" />}
                      >
                        Chi tiết hợp đồng #{contract.id}
                      </DialogTrigger>
                      <DialogContent className="max-h-[90dvh] overflow-y-auto sm:max-w-2xl">
                        <DialogHeader>
                          <DialogTitle>Hợp đồng nhân viên #{contract.id}</DialogTitle>
                          <DialogDescription>
                            {contract.owner_username} · {contract.staff_username}
                          </DialogDescription>
                        </DialogHeader>
                        <ContractStatus status={contract.status} />
                        <dl className="grid gap-3 text-sm sm:grid-cols-2">
                          <div>Owner ký: {contractDate(contract.owner_signed_at)}</div>
                          <div>Staff ký: {contractDate(contract.staff_signed_at)}</div>
                          <div>Bắt đầu: {contractDate(contract.start_at)}</div>
                          <div>Kết thúc: {contractDate(contract.end_at)}</div>
                          <div>Chấm dứt: {contractDate(contract.terminated_at)}</div>
                          <div>Lương tháng: {money(contract.agreed_rate, contract.currency)}</div>
                        </dl>
                        <p className="whitespace-pre-wrap rounded-lg border p-3 text-sm">{contract.terms}</p>
                      </DialogContent>
                    </Dialog>
                    {!owner && contract.status === 'OFFERED' && (
                      <Button
                        disabled={busy}
                        onClick={() => run('/staff/contracts/' + contract.id + '/accept')}
                      >
                        Chấp nhận hợp đồng
                      </Button>
                    )}
                    {!owner && contract.status === 'OFFERED' && (
                      <Button
                        disabled={busy}
                        variant="outline"
                        onClick={() => run('/staff/contracts/' + contract.id + '/decline')}
                      >
                        Từ chối lời mời
                      </Button>
                    )}
                    {owner && contract.status === 'SCHEDULED' && (
                      <Button
                        disabled={busy || !allowed}
                        onClick={() => run('/owner/staff-contracts/' + contract.id + '/activate')}
                      >
                        Kích hoạt
                      </Button>
                    )}
                    {owner && contract.status === 'OFFERED' && (
                      <Button
                        disabled={busy}
                        variant="destructive"
                        onClick={async () => {
                          if (await showConfirmAlert('Thu hồi lời mời ký hợp đồng #' + contract.id + '?')) {
                            run('/owner/staff-contracts/' + contract.id + '/withdraw');
                          }
                        }}
                      >
                        Thu hồi lời mời
                      </Button>
                    )}
                    {owner && ['ACTIVE', 'SCHEDULED'].includes(contract.status) && (
                      <Button
                        disabled={busy}
                        variant="destructive"
                        onClick={async () => {
                          const details = document.createElement('div');
                          const identity = document.createElement('strong');
                          identity.className = 'block rounded-lg bg-muted px-4 py-3 text-foreground';
                          identity.textContent = `Hợp đồng #${contract.id} · ${contract.staff_username}`;
                          const warning = document.createElement('p');
                          warning.className = 'mt-3 font-medium text-destructive';
                          warning.textContent = 'Quyền vận hành theo hợp đồng này sẽ bị thu hồi.';
                          details.append(identity, warning);
                          const confirmed = await showConfirmAlert(undefined, undefined, {
                            title: 'Kết thúc hợp đồng?',
                            html: details,
                            confirmButtonText: 'Kết thúc hợp đồng',
                            customClass: { confirmButton: 'swal2-destructive-action' },
                            focusCancel: true,
                          });
                          if (confirmed) await run('/owner/staff-contracts/' + contract.id + '/terminate');
                        }}
                      >
                        Kết thúc hợp đồng
                      </Button>
                    )}
                    {owner &&
                      contract.staff_signed_at &&
                      ['ACTIVE', 'ENDED', 'TERMINATED'].includes(contract.status) && (
                        <PayrollForm
                          contract={contract}
                          periods={data.payroll}
                          busy={busy}
                          error={error}
                          onSubmit={submit((v) =>
                            run('/owner/staff-contracts/' + contract.id + '/payroll', {
                              startAt: instant(v.startAt),
                              endAt: instant(v.endAt),
                              dueAt: instant(v.dueAt),
                              gross: Number(v.gross),
                              adjustment: Number(v.adjustment),
                            })
                          )}
                        />
                      )}
                  </div>
                </article>
              ))}
              {staffList.pagination}
            </Section>
          </TabsContent>
        )}
        {!admin && (
          <TabsContent value="payroll">
            <Section title={owner ? 'Kỳ lương đã chốt' : 'Phiếu lương của tôi'}>
              {data.payroll.length === 0 && <p>Chưa có kỳ lương.</p>}
              {payrollList.controls}
              {payrollList.items.map((period) => (
                <article
                  key={period.id}
                  className={`grid items-center gap-x-4 gap-y-2 border-b py-3 ${owner ? 'xl:grid-cols-[minmax(0,1fr)_minmax(0,1.65fr)_minmax(0,1.75fr)_10rem]' : 'xl:grid-cols-[minmax(0,1fr)_minmax(0,1.65fr)_minmax(0,1.75fr)]'}`}
                >
                  <h3 className="min-w-0 font-medium [overflow-wrap:anywhere]">
                    {owner ? period.staff_username : period.owner_username} · Kỳ #{period.id}
                  </h3>
                  <p className="text-sm text-muted-foreground">
                    {contractDate(period.period_start_at)} – {contractDate(period.period_end_at)}
                  </p>
                  <dl className="grid grid-cols-2 gap-2">
                    <div className="rounded-lg border bg-muted/50 px-3 py-2">
                      <dt className="text-xs text-muted-foreground">Thực nhận</dt>
                      <dd className="text-base font-semibold tabular-nums [overflow-wrap:anywhere]">
                        {money(period.net_amount, period.currency)}
                      </dd>
                    </div>
                    <div className="rounded-lg border border-primary/25 bg-primary/10 px-3 py-2">
                      <dt className="text-xs text-primary">Đã trả</dt>
                      <dd className="text-base font-semibold tabular-nums text-primary [overflow-wrap:anywhere]">
                        {money(period.paid_amount, period.currency)}
                      </dd>
                    </div>
                  </dl>
                  {owner && Number(period.paid_amount) < Number(period.net_amount) && (
                    <PayrollPaymentDialog
                      period={period}
                      remaining={Number(period.net_amount) - Number(period.paid_amount)}
                      onPaid={refreshAfterPayment}
                    />
                  )}
                </article>
              ))}
              {payrollList.pagination}
            </Section>
          </TabsContent>
        )}
      </Tabs>
    </div>
  );
}

function ContractMetric({ icon: Icon, label, value, loading, tone }) {
  const toneClass = {
    success: 'bg-success/10 text-success',
    warning: 'bg-warning/10 text-warning',
    info: 'bg-info/10 text-info',
  }[tone];
  return (
    <section className="flex items-center gap-3 rounded-xl border bg-card px-4 py-3.5">
      <span className={`grid size-10 shrink-0 place-items-center rounded-xl ${toneClass}`}>
        <Icon className="size-5" aria-hidden="true" />
      </span>
      <div className="min-w-0">
        <p className="text-xs text-muted-foreground">{label}</p>
        <p className="mt-0.5 text-2xl font-bold leading-none tabular-nums">{loading ? '—' : value}</p>
      </div>
    </section>
  );
}

const contractLabels = {
  PAST_DUE: 'Kỳ phí chưa có hiệu lực',
  ACTIVE: 'Đang hoạt động',
  PENDING_APPROVAL: 'Chờ duyệt',
  PENDING_PAYMENT: 'Chờ thanh toán',
  REJECTED: 'Đã từ chối',
  TERMINATED: 'Đã kết thúc',
  ENDED: 'Đã hết hạn',
  EXPIRED: 'Đã hết hạn',
  OFFERED: 'Chờ nhân viên ký',
  SCHEDULED: 'Chờ bắt đầu',
  DECLINED: 'Đã từ chối',
  WITHDRAWN: 'Đã thu hồi lời mời',
};
const contractStatusTones = {
  ACTIVE: 'success',
  PAST_DUE: 'warning',
  PENDING_APPROVAL: 'warning',
  PENDING_PAYMENT: 'warning',
  OFFERED: 'warning',
  SCHEDULED: 'info',
  REJECTED: 'destructive',
  DECLINED: 'destructive',
  WITHDRAWN: 'neutral',
  TERMINATED: 'neutral',
  ENDED: 'neutral',
  EXPIRED: 'neutral',
};
function ContractStatus({ status }) {
  return (
    <StatusBadge tone={contractStatusTones[status] || 'neutral'}>
      {contractLabels[status] || status}
    </StatusBadge>
  );
}
function InvoiceStatus({ status }) {
  const meta =
    paymentStatusMeta[status?.toLowerCase()] ||
    (['VOID', 'CANCELLED'].includes(status)
      ? { label: 'Đã hủy', tone: 'destructive' }
      : { label: status, tone: 'neutral' });
  return <StatusBadge tone={meta.tone}>{meta.label}</StatusBadge>;
}
const money = (amount, currency = 'VND') => {
  if (!currency || currency === 'VND') return formatVND(Number(amount ?? 0));
  const value = Number(amount ?? 0).toLocaleString('vi-VN', { maximumFractionDigits: 2 });
  return value + ' ' + currency;
};

function PlatformInvoiceQr({ invoiceId, canPay, paid, onPaymentConfirmed }) {
  const [open, setOpen] = useState(false);
  const [payment, setPayment] = useState(null);
  const [error, setError] = useState('');
  const [confirmed, setConfirmed] = useState(false);
  const [statusError, setStatusError] = useState(false);

  useEffect(() => {
    if (!open) return;
    const request = new AbortController();
    api
      .post('/owner/platform-invoices/' + invoiceId + '/vietqr', undefined, { signal: request.signal })
      .then(({ data }) => {
        if (!request.signal.aborted) setPayment(data);
      })
      .catch((failure) => {
        if (!request.signal.aborted) setError(failure.response?.data?.message || 'Không tải được mã VietQR.');
      });
    return () => request.abort();
  }, [invoiceId, open]);

  useEffect(() => {
    if (!open || !payment || paid || confirmed) return;
    const request = new AbortController();
    let timer;
    async function checkStatus() {
      try {
        const { data } = await api.get('/owner/platform-invoices/' + invoiceId + '/status', {
          signal: request.signal,
        });
        if (request.signal.aborted) return;
        setStatusError(false);
        if (data.status === 'PAID') {
          setConfirmed(true);
          return;
        }
      } catch {
        if (request.signal.aborted) return;
        setStatusError(true);
      }
      timer = setTimeout(checkStatus, 3000);
    }
    timer = setTimeout(checkStatus, 3000);
    return () => {
      request.abort();
      clearTimeout(timer);
    };
  }, [invoiceId, open, payment, paid, confirmed]);

  useEffect(() => {
    if (confirmed) onPaymentConfirmed();
  }, [confirmed, onPaymentConfirmed]);

  const bankName = receivingBanks.find(([bin]) => bin === payment?.bankBin)?.[1];
  return (
    <Dialog
      open={open}
      onOpenChange={(next) => {
        setPayment(null);
        setError('');
        setConfirmed(false);
        setStatusError(false);
        setOpen(next);
      }}
    >
      {canPay && !confirmed && (
        <DialogTrigger render={<Button size="sm" />}>Thanh toán bằng VietQR</DialogTrigger>
      )}
      <DialogContent className="max-h-[90dvh] overflow-y-auto sm:max-w-md">
        <DialogHeader>
          <DialogTitle>Thanh toán phí nền tảng</DialogTitle>
          <DialogDescription>Hóa đơn #{invoiceId} · Quét mã bằng ứng dụng ngân hàng.</DialogDescription>
        </DialogHeader>
        {confirmed || paid ? (
          <div role="status" className="rounded-lg bg-primary/10 p-4 text-primary">
            <p className="font-semibold">Thanh toán thành công</p>
            <p className="text-sm">SportHub đã xác nhận khoản phí của hóa đơn #{invoiceId}.</p>
          </div>
        ) : error ? (
          <p role="alert" className="text-destructive">
            {error}
          </p>
        ) : !payment ? (
          <p role="status">Đang tải mã VietQR…</p>
        ) : (
          <>
            <div className="mx-auto max-w-full rounded-lg bg-white p-2">
              <QRCodeSVG
                value={payment.qrPayload}
                size={224}
                marginSize={4}
                className="h-auto max-w-full"
                title="VietQR thanh toán phí nền tảng"
              />
            </div>
            <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-2 text-sm">
              <dt>Ngân hàng</dt>
              <dd>{bankName || payment.bankBin}</dd>
              <dt>Số tài khoản</dt>
              <dd className="break-all font-mono">{payment.accountNumber}</dd>
              <dt>Chủ tài khoản</dt>
              <dd className="break-words">{payment.accountHolder}</dd>
              <dt>Số tiền</dt>
              <dd className="font-semibold">{money(payment.amount)}</dd>
              <dt>Nội dung</dt>
              <dd className="break-all font-mono">{payment.transferContent}</dd>
            </dl>
            <p className="text-sm text-muted-foreground">
              Kiểm tra người nhận, số tiền và giữ nguyên nội dung chuyển khoản.
            </p>
            <p role="status" className="text-sm font-medium">
              {statusError
                ? 'Tạm thời chưa kiểm tra được trạng thái. SportHub sẽ thử lại.'
                : 'Đang chờ xác nhận đã nhận tiền…'}
            </p>
          </>
        )}
      </DialogContent>
    </Dialog>
  );
}

function PlatformContractList({ rows, admin, busy, error, run, submit, onPaymentConfirmed }) {
  const [expanded, setExpanded] = useState(null);
  const grouped = new Map();
  rows.forEach((row) => {
    if (!grouped.has(row.id)) grouped.set(row.id, { ...row, invoices: [] });
    const invoices = grouped.get(row.id).invoices;
    if (row.invoice_id != null && !invoices.some((invoice) => invoice.invoice_id === row.invoice_id))
      invoices.push(row);
  });
  const list = useContractList(Array.from(grouped.values()), (c) =>
    [c.id, c.owner_username, c.plan_name].join(' ')
  );
  const contracts = list.items;
  return (
    <div className="space-y-3">
      {list.controls}
      <div className="overflow-x-auto rounded-xl border">
        <table className="w-full text-left text-sm">
          <thead className="bg-muted/50 text-muted-foreground">
            <tr>
              <th className="px-4 py-3 font-medium">Hợp đồng</th>
              <th className="px-4 py-3 font-medium">Chủ sở hữu</th>
              <th className="px-4 py-3 font-medium">Gói dịch vụ</th>
              <th className="px-4 py-3 font-medium">Trạng thái</th>
              <th className="px-4 py-3 font-medium">Kỳ phí</th>
              <th className="px-4 py-3 text-right font-medium">Thao tác</th>
            </tr>
          </thead>
          <tbody>
            {contracts.map((contract) => (
              <Dialog
                key={contract.id}
                open={expanded === contract.id}
                onOpenChange={(open) => {
                  if (!busy) setExpanded(open ? contract.id : null);
                }}
              >
                <tr className="border-t hover:bg-muted/20">
                  <td className="px-4 py-3">
                    <strong className="font-bold text-black dark:text-white">#{contract.id}</strong>
                  </td>
                  <td className="px-4 py-3">{contract.owner_username}</td>
                  <td className="px-4 py-3">{contract.plan_name}</td>
                  <td className="px-4 py-3">
                    <ContractStatus status={contract.status} />
                  </td>
                  <td className="px-4 py-3">
                    <span className="whitespace-nowrap">{contract.invoices.length} kỳ</span>
                    {contract.invoices.some((invoice) => invoice.invoice_status === 'UNPAID') && (
                      <div className="mt-1">
                        <StatusBadge tone="warning">Có kỳ chưa thanh toán</StatusBadge>
                      </div>
                    )}
                  </td>
                  <td className="px-4 py-3 text-right">
                    <DialogTrigger render={<Button size="sm" variant="outline" />}>Chi tiết</DialogTrigger>
                  </td>
                </tr>
                <DialogContent className="max-h-[90dvh] overflow-y-auto sm:max-w-3xl" showCloseButton={!busy}>
                  <DialogHeader>
                    <DialogTitle>
                      {"Chi tiết hợp đồng "}
                      <strong className="font-bold text-black dark:text-white">#{contract.id}</strong>
                    </DialogTitle>
                    <DialogDescription>
                      {contract.owner_username} · {contract.plan_name}
                    </DialogDescription>
                  </DialogHeader>
                  <div>
                    <ContractStatus status={contract.status} />
                  </div>
                  <dl className="grid gap-3 rounded-lg border p-3 text-sm sm:grid-cols-2">
                    <div>Bắt đầu: {contractDate(contract.term_start_at)}</div>
                    <div>Kết thúc: {contractDate(contract.term_end_at)}</div>
                    <div>Owner chấp nhận: {contractDate(contract.owner_accepted_at)}</div>
                    <div>
                      Admin duyệt: {contractDate(contract.admin_approved_at)}
                      {contract.approved_by_username ? ' · ' + contract.approved_by_username : ''}
                    </div>
                    <div>
                      Mức phí đã ký: {money(contract.agreed_fee, contract.currency)}
                      {" / "}
                      {contract.billing_cycle === 'YEARLY' ? 'năm' : 'tháng'}
                    </div>
                    <div>
                      Hạn mức: {limitLabel(contract.max_venues)} cơ sở · {limitLabel(contract.max_staff)}
                      {" Staff"}
                    </div>
                  </dl>
                  {contract.terms_snapshot ? (
                    <div className="space-y-2">
                      <p className="text-sm font-semibold">
                        Điều khoản đã ký · phiên bản {contract.terms_version}
                      </p>
                      <p className="text-xs text-muted-foreground">
                        Chấp nhận lúc {contractDate(contract.terms_accepted_at)}
                      </p>
                      <div className="max-h-48 overflow-auto whitespace-pre-wrap rounded-lg border p-3 text-sm">
                        {contract.terms_snapshot}
                      </div>
                    </div>
                  ) : (
                    <p className="text-sm text-muted-foreground">
                      Hợp đồng cũ chưa lưu bản điều khoản điện tử; hệ thống giữ nguyên lịch sử hiện có.
                    </p>
                  )}
                  <div className="space-y-4">
                    {admin && (
                      <div className="flex flex-wrap gap-2">
                        {contract.status === 'PENDING_APPROVAL' && (
                          <>
                            <Button
                              size="sm"
                              disabled={busy}
                              onClick={() => run('/admin/platform-contracts/' + contract.id + '/approve')}
                            >
                              Duyệt hợp đồng
                            </Button>
                            <Button
                              size="sm"
                              disabled={busy}
                              variant="outline"
                              onClick={() => run('/admin/platform-contracts/' + contract.id + '/reject')}
                            >
                              Từ chối
                            </Button>
                          </>
                        )}
                        {(contract.stored_status || contract.status) === 'ACTIVE' && (
                          <Button
                            size="sm"
                            disabled={busy}
                            variant="outline"
                            onClick={() => run('/admin/platform-contracts/' + contract.id + '/invoices')}
                          >
                            Tạo kỳ phí tiếp theo
                          </Button>
                        )}
                        {['PENDING_PAYMENT', 'ACTIVE'].includes(
                          contract.stored_status || contract.status
                        ) && (
                          <Button
                            size="sm"
                            disabled={busy}
                            variant="destructive"
                            onClick={async () => {
                              if (
                                await showConfirmAlert(
                                  'Kết thúc hợp đồng #' +
                                    contract.id +
                                    ' của ' +
                                    contract.owner_username +
                                    '?'
                                )
                              )
                                run('/admin/platform-contracts/' + contract.id + '/terminate');
                            }}
                          >
                            Kết thúc hợp đồng
                          </Button>
                        )}
                        {Number(contract.can_delete) === 1 && (
                          <Button
                            size="sm"
                            disabled={busy}
                            variant="destructive"
                            onClick={async () => {
                              if (
                                await showConfirmAlert(
                                  'Xóa vĩnh viễn hợp đồng #' +
                                    contract.id +
                                    ' của ' +
                                    contract.owner_username +
                                    ' và các kỳ phí chưa thanh toán? Thao tác này không thể hoàn tác.'
                                )
                              ) {
                                run('/admin/platform-contracts/' + contract.id, undefined, 'delete');
                              }
                            }}
                          >
                            Xóa hợp đồng
                          </Button>
                        )}
                      </div>
                    )}
                    {!contract.invoices.length ? (
                      <p className="text-muted-foreground">Chưa có kỳ phí.</p>
                    ) : (
                      <div className="divide-y rounded-lg border bg-background">
                        {contract.invoices.map((invoice) => (
                          <div
                            key={invoice.invoice_id}
                            className="flex flex-wrap items-center justify-between gap-3 px-4 py-3"
                          >
                            <div className="space-y-1">
                              <div>
                                <span className="font-medium">Hóa đơn #{invoice.invoice_id}</span>
                                <span className="ml-3">{money(invoice.amount_due, invoice.currency)}</span>
                              </div>
                              <p className="text-xs text-muted-foreground">
                                Kỳ: {contractDate(invoice.period_start_at)}
                                {" – "}
                                {contractDate(invoice.period_end_at)}
                              </p>
                              {invoice.verified_at && (
                                <p className="text-xs text-muted-foreground">
                                  Xác nhận: {contractDate(invoice.verified_at)}
                                  {" · "}
                                  {invoice.verified_by_username || 'Admin'}
                                  {" · Mã đối soát: "}
                                  {invoice.provider_ref}
                                </p>
                              )}
                            </div>
                            <div className="flex flex-wrap items-center gap-3">
                              <InvoiceStatus status={invoice.invoice_status} />
                              {!admin && (
                                <PlatformInvoiceQr
                                  invoiceId={invoice.invoice_id}
                                  paid={invoice.invoice_status === 'PAID'}
                                  onPaymentConfirmed={onPaymentConfirmed}
                                  canPay={
                                    invoice.invoice_status === 'UNPAID' &&
                                    ['PENDING_PAYMENT', 'ACTIVE', 'SCHEDULED', 'PAST_DUE'].includes(
                                      contract.status
                                    ) &&
                                    invoice.currency === 'VND' &&
                                    Number(invoice.amount_due) > 0 &&
                                    Number.isInteger(Number(invoice.amount_due))
                                  }
                                />
                              )}
                              {admin && invoice.invoice_status === 'UNPAID' && (
                                <CrudFormDialog
                                  title="Đối soát phí nền tảng"
                                  triggerVariant="default"
                                  busy={busy}
                                  error={error}
                                  className="grid gap-3"
                                  onSubmit={submit((v) =>
                                    run('/admin/platform-invoices/' + invoice.invoice_id + '/verify', {
                                      amount: v.amount,
                                      currency: invoice.currency,
                                      reference: v.reference,
                                    })
                                  )}
                                >
                                  <Input
                                    name="amount"
                                    label="Số tiền đã nhận"
                                    type="number"
                                    min={0}
                                    step="0.01"
                                    defaultValue={invoice.amount_due}
                                  />
                                  <Input name="reference" label="Mã đối soát" maxLength={100} />
                                  <div className="col-span-full flex w-full justify-center pt-2">
                                    <Button type="submit" className="min-w-40" disabled={busy}>
                                      Xác nhận tiền đã nhận
                                    </Button>
                                  </div>
                                </CrudFormDialog>
                              )}
                            </div>
                          </div>
                        ))}
                      </div>
                    )}
                  </div>
                  <div className="flex justify-end">
                    <Button variant="outline" disabled={busy} onClick={() => setExpanded(null)}>
                      Đóng
                    </Button>
                  </div>
                </DialogContent>
              </Dialog>
            ))}
          </tbody>
        </table>
      </div>
      {list.pagination}
    </div>
  );
}
