import { useState } from 'react';
import GoogleSignIn from './GoogleSignIn';

export default function GoogleAccountLink({ hasPassword, googleLinked }) {
  const [password, setPassword] = useState(""),
    [linked, setLinked] = useState(false);
  return (
    <section
      aria-label="Liên kết tài khoản Google"
      className="space-y-3 rounded-2xl border border-border bg-card p-6"
    >
      <h2 className="text-lg font-bold">Liên kết tài khoản Google</h2>
      {googleLinked || linked ? (
        <p role="status" className="text-sm text-primary">
          Tài khoản đã liên kết Google.
        </p>
      ) : !hasPassword ? (
        <p role="status" className="text-sm text-muted-foreground">
          Tài khoản chưa có mật khẩu SportHub để xác nhận liên kết.
        </p>
      ) : (
        <>
          <p className="text-sm text-muted-foreground">
            Xác nhận bằng mật khẩu SportHub hiện tại, sau đó chọn tài khoản Google muốn liên kết.
          </p>
          <label className="block space-y-2 text-sm">
            Mật khẩu hiện tại
            <input
              type="password"
              autoComplete="current-password"
              maxLength={200}
              value={password}
              onChange={(event) => setPassword(event.target.value)}
              className="block w-full rounded-lg border border-input bg-background p-3"
            />
          </label>
          <GoogleSignIn
            linking
            currentPassword={password}
            disabled={!password.trim()}
            onSuccess={() => {
              setPassword("");
              setLinked(true);
            }}
          />
        </>
      )}
    </section>
  );
}
