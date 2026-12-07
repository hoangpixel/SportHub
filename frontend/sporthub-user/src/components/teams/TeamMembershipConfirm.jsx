import {
  Dialog,
  DialogContent,
  DialogHeader,
  DialogTitle,
  DialogDescription,
  DialogFooter,
} from '@/components/ui/dialog';
import { Button } from '@/components/ui/button';

export default function TeamMembershipConfirm({ action, busy, onCancel, onConfirm }) {
  const leaving = action?.kind === 'leave';
  return (
    <Dialog
      open={Boolean(action)}
      onOpenChange={(open) => {
        if (!open && !busy) onCancel();
      }}
    >
      <DialogContent showCloseButton={!busy}>
        <DialogHeader>
          <DialogTitle>{leaving ? 'Rời đội' : 'Loại thành viên'}</DialogTitle>
          <DialogDescription>
            {leaving
              ? `Bạn có chắc chắn muốn rời đội ${action?.teamName || ''} không?`
              : `Bạn có chắc chắn muốn loại ${action?.member?.fullName || ''} khỏi đội không?`}
          </DialogDescription>
        </DialogHeader>
        <DialogFooter>
          <Button variant="outline" disabled={busy} onClick={onCancel}>
            Hủy
          </Button>
          <Button disabled={busy} onClick={onConfirm}>
            {busy ? 'Đang xử lý…' : leaving ? 'Xác nhận rời đội' : 'Xác nhận loại'}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
