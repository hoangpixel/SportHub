import { useEffect, useRef, useState } from 'react';
import { authService } from '@/services/authService';
import { loadGoogleIdentity, googleAuthError } from '@/services/google-identity';

export default function GoogleSignIn({
  onSuccess,
  onBusyChange,
  linking = false,
  currentPassword = '',
  disabled = false,
}) {
  const target = useRef(null),
    busyRef = useRef(false);
  const latest = useRef({ onSuccess, onBusyChange, currentPassword, disabled });
  latest.current = { onSuccess, onBusyChange, currentPassword, disabled };
  const [busy, setBusy] = useState(false),
    [error, setError] = useState('');
  const clientId = import.meta.env.VITE_GOOGLE_CLIENT_ID?.trim();
  useEffect(() => {
    let disposed = false;
    let resizeObserver;
    if (!clientId) {
      setError('Đăng nhập Google chưa được cấu hình.');
      return;
    }
    loadGoogleIdentity()
      .then((google) => {
        const container = target.current;
        if (disposed || !container) return;
        google.initialize({
          client_id: clientId,
          auto_select: false,
          callback: async ({ credential } = {}) => {
            if (disposed || busyRef.current || latest.current.disabled) return;
            if (linking && !latest.current.currentPassword.trim()) {
              setError('Nhập mật khẩu SportHub hiện tại để xác nhận liên kết.');
              return;
            }
            if (typeof credential !== 'string' || !credential) {
              setError('Google chưa trả về ID token hợp lệ.');
              return;
            }
            busyRef.current = true;
            setBusy(true);
            setError('');
            latest.current.onBusyChange?.(true);
            try {
              const response = linking
                ? await authService.linkGoogle(credential, latest.current.currentPassword)
                : await authService.googleLogin(credential);
              if (!disposed) await latest.current.onSuccess?.(response);
            } catch (error) {
              if (!disposed) setError(googleAuthError(error));
            } finally {
              busyRef.current = false;
              if (!disposed) {
                setBusy(false);
                latest.current.onBusyChange?.(false);
              }
            }
          },
        });
        let renderedWidth;
        const renderButton = () => {
          const width = Math.min(Math.floor(container.getBoundingClientRect().width) || 260, 400);
          if (disposed || width === renderedWidth) return;
          renderedWidth = width;
          container.replaceChildren();
          google.renderButton(
            container,
            width < 200
              ? { type: 'icon', theme: 'outline', size: 'large', locale: 'vi' }
              : {
                  type: 'standard',
                  theme: 'outline',
                  size: 'large',
                  locale: 'vi',
                  width,
                  text: linking ? 'continue_with' : 'signin_with',
                }
          );
        };
        renderButton();
        if (typeof ResizeObserver !== 'undefined') {
          resizeObserver = new ResizeObserver(renderButton);
          resizeObserver.observe(container);
        }
      })
      .catch(() => {
        if (!disposed) setError('Không thể tải Google. Vui lòng tải lại trang và thử lại.');
      });
    return () => {
      disposed = true;
      resizeObserver?.disconnect();
      target.current?.replaceChildren();
    };
  }, [clientId, linking]);
  return (
    <div className="w-full min-w-0 space-y-2" aria-busy={busy}>
      <div
        ref={target}
        aria-label={linking ? 'Liên kết Google' : 'Đăng nhập Google'}
        inert={busy || disabled}
        className={`w-full min-w-0 ${busy || disabled ? 'pointer-events-none opacity-60' : ''}`}
      />
      {busy && (
        <p role="status" className="text-xs text-muted-foreground">
          Đang xác minh Google…
        </p>
      )}
      {error && (
        <p role="alert" className="text-xs text-destructive">
          {error}
        </p>
      )}
    </div>
  );
}
