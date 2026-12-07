import { useEffect, useRef, useState } from 'react';
import { ArrowLeft, Loader2, Mail, ShieldCheck } from 'lucide-react';
import { authService } from '@/services/authService';

const genericError = 'Không thể hoàn tất yêu cầu. Mã hoặc quyền đặt lại có thể đã hết hạn. Vui lòng thử lại.';

export default function ForgotPassword({ initialEmail = '', onBack }) {
  const [email, setEmail] = useState(initialEmail);
  const [step, setStep] = useState('email');
  const [otp, setOtp] = useState('');
  const [challengeId, setChallengeId] = useState('');
  const [grant, setGrant] = useState('');
  const [password, setPassword] = useState('');
  const [confirm, setConfirm] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [message, setMessage] = useState('');
  const [cooldown, setCooldown] = useState(0);
  const [deadline, setDeadline] = useState(0);
  const [now, setNow] = useState(Date.now());
  const alive = useRef(true);
  const pending = useRef(false);
  const input = useRef(null);
  const heading = useRef(null);
  const alert = useRef(null);
  useEffect(() => {
    alive.current = true;
    const timer = setInterval(() => setNow(Date.now()), 1000);
    return () => {
      alive.current = false;
      clearInterval(timer);
    };
  }, []);
  const remaining = Math.max(0, Math.ceil((deadline - now) / 1000));
  const resendAfter = Math.max(0, Math.ceil((cooldown - now) / 1000));
  useEffect(() => {
    if (step === 'success') heading.current?.focus();
    else input.current?.focus();
  }, [step, challengeId]);
  useEffect(() => {
    if (error) alert.current?.focus();
  }, [error]);
  useEffect(() => {
    if (deadline && !remaining) {
      setOtp('');
      setGrant('');
      setPassword('');
      setConfirm('');
    }
  }, [deadline, remaining]);
  const restart = () => {
    setStep('email');
    setOtp('');
    setChallengeId('');
    setGrant('');
    setPassword('');
    setConfirm('');
    setError('');
    setMessage('');
  };
  async function perform(action) {
    // State alone does not guard two submit events in the same render turn.
    if (pending.current) return;
    pending.current = true;
    setBusy(true);
    setError('');
    try {
      await action();
    } catch (failure) {
      if (alive.current)
        setError(
          !failure?.response
            ? 'Không thể kết nối đến SportHub. Vui lòng kiểm tra mạng và thử lại.'
            : failure.response.status === 429
              ? 'Có quá nhiều yêu cầu. Vui lòng thử lại sau.'
              : failure.response.status === 503
                ? 'Chức năng tạm thời chưa sẵn sàng. Vui lòng thử lại sau.'
                : genericError
        );
    } finally {
      pending.current = false;
      if (alive.current) setBusy(false);
    }
  }
  const request = (event) => {
    event.preventDefault();
    if (Date.now() < cooldown) return;
    perform(async () => {
      const result = await authService.requestPasswordOtp(email.trim());
      if (!alive.current) return;
      const time = Date.now();
      setNow(time);
      setDeadline(time + result.expiresInSeconds * 1000);
      setCooldown(time + result.resendAfterSeconds * 1000);
      setChallengeId(result.challengeId);
      setOtp('');
      setGrant('');
      setPassword('');
      setConfirm('');
      setStep('otp');
      setMessage('Nếu địa chỉ đủ điều kiện, SportHub sẽ gửi mã. Hãy kiểm tra cả thư mục Spam.');
    });
  };
  const verify = (event) => {
    event.preventDefault();
    if (Date.now() >= deadline) {
      setNow(Date.now());
      setError('Mã đã hết hạn. Vui lòng yêu cầu mã mới.');
      return;
    }
    if (!/^[0-9]{6}$/.test(otp)) {
      setError('Vui lòng nhập mã gồm 6 chữ số.');
      return;
    }
    perform(async () => {
      const result = await authService.verifyPasswordOtp(email.trim(), otp, challengeId);
      if (!alive.current) return;
      setGrant(result.resetToken);
      setOtp('');
      setStep('password');
      setMessage('Mã đã được xác thực. Hãy tạo mật khẩu mới.');
      const time = Date.now();
      setNow(time);
      setDeadline(time + result.expiresInSeconds * 1000);
    });
  };
  const reset = (event) => {
    event.preventDefault();
    if (Date.now() >= deadline) {
      setNow(Date.now());
      setError('Quyền đặt lại đã hết hạn. Hãy yêu cầu mã mới.');
      return;
    }
    if (password.length < 8 || !password.trim()) {
      setError('Mật khẩu cần ít nhất 8 ký tự và không được chỉ chứa khoảng trắng.');
      return;
    }
    if (password !== confirm) {
      setError('Xác nhận mật khẩu không khớp.');
      return;
    }
    if (password.length > 100) {
      setError('Mật khẩu quá dài. Vui lòng chọn mật khẩu ngắn hơn.');
      return;
    }
    perform(async () => {
      await authService.resetPassword(email.trim(), grant, password, confirm);
      if (!alive.current) return;
      setGrant('');
      setOtp('');
      setChallengeId('');
      setPassword('');
      setConfirm('');
      setStep('success');
      setMessage('');
    });
  };
  const inputClass =
    'w-full rounded-xl border border-border bg-background px-4 py-3 text-sm text-foreground focus:outline-none focus:ring-2 focus:ring-ring disabled:opacity-60';
  const buttonClass =
    'flex w-full items-center justify-center gap-2 rounded-xl bg-primary px-4 py-3 text-sm font-semibold text-primary-foreground disabled:opacity-50';
  return (
    <main className="min-h-screen bg-background px-4 py-10 text-foreground sm:py-20">
      <section
        aria-labelledby="reset-title"
        aria-busy={busy}
        className="mx-auto w-full max-w-md rounded-2xl border border-border bg-card p-6 shadow-sm sm:p-8"
      >
        <button
          type="button"
          onClick={onBack}
          className="mb-6 inline-flex items-center gap-2 text-sm text-muted-foreground hover:text-foreground"
        >
          <ArrowLeft size={16} />
          Quay lại đăng nhập
        </button>
        <div className="mb-4 inline-flex rounded-xl bg-muted p-3" aria-hidden="true">
          {step === 'success' ? <ShieldCheck /> : <Mail />}
        </div>
        <h1 ref={heading} tabIndex={-1} id="reset-title" className="text-2xl font-bold tracking-tight">
          {step === 'success' ? 'Mật khẩu đã được cập nhật' : 'Quên mật khẩu?'}
        </h1>
        <p className="mb-6 mt-2 text-sm text-muted-foreground">
          Khôi phục mật khẩu tài khoản SportHub bằng mã xác thực gửi qua email. Tài khoản chỉ dùng Google hãy
          tiếp tục đăng nhập bằng Google.
        </p>
        {message && (
          <p role="status" className="mb-4 rounded-xl bg-muted p-3 text-sm">
            {message}
          </p>
        )}
        {error && (
          <p ref={alert} tabIndex={-1} role="alert" className="mb-4 text-sm text-destructive">
            {error}
          </p>
        )}
        {step === 'email' && (
          <form onSubmit={request} className="space-y-4">
            <label className="block space-y-2 text-sm font-medium">
              <span>Email đã đăng ký</span>
              <input
                ref={input}
                className={inputClass}
                type="email"
                autoComplete="email"
                required
                maxLength={150}
                value={email}
                onChange={(e) => setEmail(e.target.value)}
                disabled={busy}
              />
            </label>
            {resendAfter > 0 && (
              <p className="text-sm text-muted-foreground">
                Bạn có thể yêu cầu mã mới sau {resendAfter} giây.
              </p>
            )}
            <button className={buttonClass} disabled={busy || resendAfter > 0}>
              {busy && <Loader2 size={16} className="animate-spin" aria-hidden="true" />}Gửi mã xác thực
            </button>
          </form>
        )}
        {step === 'otp' && (
          <form onSubmit={verify} className="space-y-4">
            <p className="break-all text-sm text-muted-foreground">Email nhận mã: {email.trim()}</p>
            <label className="block space-y-2 text-sm font-medium">
              <span>Mã xác thực 6 chữ số</span>
              <input
                ref={input}
                className={`${inputClass} tracking-[0.35em]`}
                inputMode="numeric"
                autoComplete="one-time-code"
                required
                pattern="[0-9]{6}"
                maxLength={6}
                value={otp}
                onChange={(e) => setOtp(e.target.value.replace(/[^0-9]/g, ''))}
                disabled={busy}
              />
            </label>
            <p className="text-sm text-muted-foreground">
              {remaining ? `Mã còn hiệu lực ${remaining} giây` : 'Mã đã hết hạn. Vui lòng yêu cầu mã mới.'}
            </p>
            <button className={buttonClass} disabled={busy || otp.length !== 6 || !remaining}>
              {busy && <Loader2 size={16} className="animate-spin" aria-hidden="true" />}Xác thực mã
            </button>
            <button
              type="button"
              className="w-full text-sm underline disabled:opacity-50"
              onClick={request}
              disabled={busy || resendAfter > 0}
            >
              {resendAfter ? `Gửi lại sau ${resendAfter} giây` : 'Gửi lại mã'}
            </button>
            <button
              type="button"
              className="w-full text-sm text-muted-foreground"
              onClick={restart}
              disabled={busy}
            >
              Sửa địa chỉ email
            </button>
          </form>
        )}
        {step === 'password' && (
          <form onSubmit={reset} className="space-y-4">
            <label className="block space-y-2 text-sm font-medium">
              <span>Mật khẩu mới</span>
              <input
                ref={input}
                className={inputClass}
                type="password"
                autoComplete="new-password"
                minLength={8}
                maxLength={100}
                required
                value={password}
                onChange={(e) => setPassword(e.target.value)}
                disabled={busy}
              />
            </label>
            <label className="block space-y-2 text-sm font-medium">
              <span>Xác nhận mật khẩu mới</span>
              <input
                className={inputClass}
                type="password"
                autoComplete="new-password"
                minLength={8}
                maxLength={100}
                required
                value={confirm}
                onChange={(e) => setConfirm(e.target.value)}
                disabled={busy}
              />
            </label>
            <p className="text-sm text-muted-foreground">
              {remaining
                ? `Quyền đặt lại còn ${remaining} giây. Mật khẩu cần ít nhất 8 ký tự.`
                : 'Quyền đặt lại đã hết hạn. Hãy yêu cầu mã mới.'}
            </p>
            <button className={buttonClass} disabled={busy || !remaining}>
              {busy && <Loader2 size={16} className="animate-spin" aria-hidden="true" />}Đặt lại mật khẩu
            </button>
            <button type="button" className="w-full text-sm underline" onClick={restart} disabled={busy}>
              Yêu cầu mã mới
            </button>
          </form>
        )}
        {step === 'success' && (
          <div className="space-y-5">
            <p className="text-sm">
              Vui lòng đăng nhập lại bằng mật khẩu mới. SportHub không tự đăng nhập sau khi đặt lại.
            </p>
            <button type="button" className={buttonClass} onClick={onBack}>
              Về trang đăng nhập
            </button>
          </div>
        )}
      </section>
    </main>
  );
}
