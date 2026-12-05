import { useRef, useState } from 'react';
import axiosClient from '@/config/axiosClient';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/components/ui/dialog';

export default function SportRankCatchUpDialog({ sport, onClose }) {
  const running = useRef(false);
  const [state, setState] = useState({ status: 'ready' });

  async function apply() {
    if (running.current || state.status !== 'ready') return;
    running.current = true;
    setState({ status: 'running' });
    try {
      const { data } = await axiosClient.post('/admin/user-sport-ranks/initialize-missing', null, {
        params: { sportId: sport.id }, timeout: 60000,
      });
      setState({ status: 'done', data });
    } catch (failure) {
      setState({ status: 'failed', denied: [401, 403].includes(failure.response?.status) });
    } finally {
      running.current = false;
    }
  }

  const pending = state.status === 'running';
  return <Dialog open onOpenChange={open => { if (!open && !running.current) onClose(); }}>
    <DialogContent showCloseButton={!pending} className="sm:max-w-lg">
      <DialogTitle>Bổ sung Rank cho {sport.name}</DialogTitle>
      <DialogDescription>Thao tác sẽ tạo Rank còn thiếu cho người chơi đủ điều kiện của môn này. Rank và Elo hiện có được giữ nguyên.</DialogDescription>
      {state.status === 'done' && <div role="status" className="space-y-2 rounded-xl border p-3">
        <p className="font-semibold text-primary">Đã bổ sung {state.data.created} Rank</p>
        <p className="text-muted-foreground">Đã có Rank: {state.data.alreadyPresent}</p>
        {!!state.data.deferredSportIds?.length && <p className="text-warning-text">Môn này chưa đủ điều kiện để bổ sung Rank.</p>}
      </div>}
      {state.status === 'failed' && <p role="alert" className="text-destructive">
        {state.denied ? 'Bạn không có quyền bổ sung Rank.' : 'Chưa xác nhận được kết quả. Hãy kiểm tra danh sách Rank trước khi gửi lại.'}
      </p>}
      <div className="flex flex-wrap justify-end gap-2 border-t pt-4">
        <Button variant="outline" disabled={pending} onClick={onClose}>{state.status === 'ready' ? 'Hủy' : 'Đóng'}</Button>
        {(state.status === 'ready' || pending) &&
          <Button disabled={pending} onClick={apply}>{pending ? 'Đang bổ sung…' : 'Xác nhận bổ sung'}</Button>}
      </div>
    </DialogContent>
  </Dialog>;
}
