import { Component } from 'react';
import { Button } from '@/components/ui/button';

export function RouteLoading() {
  return (
    <p role="status" aria-live="polite" className="p-8 text-muted-foreground">
      Đang tải trang…
    </p>
  );
}
export class RouteLoadBoundary extends Component {
  state = { failed: false };
  static getDerivedStateFromError() {
    return { failed: true };
  }
  render() {
    if (this.state.failed)
      return (
        <div role="alert" className="mx-auto max-w-xl space-y-4 p-8">
          <h1 className="text-xl font-bold">Không thể tải trang</h1>
          <p>Vui lòng kiểm tra kết nối và tải lại trang.</p>
          <Button onClick={() => window.location.reload()}>Tải lại trang</Button>
          <a className="block underline text-primary" href="/">
            Về trang chủ
          </a>
        </div>
      );
    return this.props.children;
  }
}
