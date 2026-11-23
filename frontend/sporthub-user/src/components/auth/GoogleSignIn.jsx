import { useEffect, useRef, useState } from 'react';
import { authService } from '@/services/authService';
import { loadGoogleIdentity, googleAuthError } from '@/services/google-identity';

export default function GoogleSignIn({ onSuccess, onBusyChange, linking = false, currentPassword = '', disabled = false }) {
  const target = useRef(null), busyRef = useRef(false);
  const latest = useRef({ onSuccess, onBusyChange, currentPassword, disabled });
  latest.current = { onSuccess, onBusyChange, currentPassword, disabled };
  const [busy, setBusy] = useState(false), [error, setError] = useState('');
  const clientId = import.meta.env.VITE_GOOGLE_CLIENT_ID?.trim();
  useEffect(() => {
    let disposed = false;
    if (!clientId) { setError('Đăng nhập Google chưa được cấu hình.'); return; }
    loadGoogleIdentity().then(google => {
      if (disposed || !target.current) return;
      google.initialize({
        client_id: clientId, auto_select: false,
        callback: async ({ credential } = {}) => {
          if (disposed || busyRef.current || latest.current.disabled) return;
          if (linking && !latest.current.currentPassword.trim()) {
            setError('Nhập mật khẩu SportHub hiện tại để xác nhận liên kết.'); return;
          }
          if (typeof credential !== 'string' || !credential) { setError('Google chưa trả về ID token hợp lệ.'); return; }
          busyRef.current = true; setBusy(true); setError(''); latest.current.onBusyChange?.(true);
          try {
            const response = linking
              ? await authService.linkGoogle(credential, latest.current.currentPassword)
              : await authService.googleLogin(credential);
            if (!disposed) await latest.current.onSuccess?.(response);
          } catch (error) { if (!disposed) setError(googleAuthError(error)); }
          finally { busyRef.current = false; if (!disposed) { setBusy(false); latest.current.onBusyChange?.(false); } }
        },
      });
      google.renderButton(target.current, { type: 'standard', theme: 'outline', size: 'large',
        text: linking ? 'continue_with' : 'signin_with', locale: 'vi', width: Math.min(target.current.clientWidth || 260, 400) });
    }).catch(() => { if (!disposed) setError('Không thể tải Google. Vui lòng tải lại trang và thử lại.'); });
    return () => { disposed = true; target.current?.replaceChildren(); };
  }, [clientId, linking]);
  return <div className="w-full space-y-2" aria-busy={busy}>
    <div ref={target} aria-label={linking ? 'Liên kết Google' : 'Đăng nhập Google'}
      inert={busy || disabled} className={busy || disabled ? 'pointer-events-none opacity-60' : ''}/>
    {busy && <p role="status" className="text-xs text-muted-foreground">Đang xác minh Google…</p>}
    {error && <p role="alert" className="text-xs text-destructive">{error}</p>}
  </div>;
}
