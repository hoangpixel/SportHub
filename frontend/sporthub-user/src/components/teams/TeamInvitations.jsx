import { useEffect, useState } from 'react';
import { Card, CardContent } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import teamService from '@/services/teamService';
import { showToast } from '@/services/toast';
import AvatarPreview from '@/components/shared/avatar-preview';
import UserAvatar from '@/components/ui/user-avatar';
import PrivateTextPreview from '@/components/shared/private-text-preview';
import { Badge } from '@/components/ui/badge';
import {
  Dialog,
  DialogContent,
  DialogHeader,
  DialogTitle,
  DialogDescription,
  DialogFooter,
} from '@/components/ui/dialog';

export default function TeamInvitations({ teamId, revision, onChanged }) {
  const [page, setPage] = useState(1);
  const [result, setResult] = useState({ items: [], totalItems: 0, totalPages: 0 });
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [refresh, setRefresh] = useState(0);
  const [confirmation, setConfirmation] = useState(null);
  useEffect(() => {
    setPage(1);
    setConfirmation(null);
  }, [teamId]);
  useEffect(() => {
    let active = true;
    setLoading(true);
    (teamId
      ? teamService.pendingInvitations(teamId, { page, size: 10 })
      : teamService.myInvitations({ page, size: 10 })
    )
      .then((r) => {
        if (active) {
          if (page > 1 && !r.data.items.length) setPage(1);
          else setResult(r.data);
        }
      })
      .catch((e) => {
        if (active) setError(e.response?.data?.message || 'Không tải được lời mời.');
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
    };
  }, [teamId, page, revision, refresh]);
  const respond = async (invitation, operation) => {
    setBusy(true);
    setError('');
    try {
      await operation(invitation.id);
      if (!teamId) window.dispatchEvent(new Event('team-invitations-changed'));
      showToast(
        teamId
          ? 'Đã hủy lời mời.'
          : operation === teamService.acceptInvitation
            ? 'Đã tham gia đội.'
            : 'Đã từ chối lời mời.'
      );
      setConfirmation(null);
      onChanged();
    } catch (e) {
      setError(e.response?.data?.message || 'Không xử lý được lời mời.');
    } finally {
      setBusy(false);
      setRefresh((v) => v + 1);
    }
  };
  return (
    <Card className="rounded-2xl">
      <CardContent className="p-5 sm:p-6 space-y-4">
        <h2 className="font-bold">
          {teamId ? 'Lời mời đang chờ' : 'Lời mời tham gia đội'}{' '}
          <span aria-label="Số lời mời đang chờ" className="rounded-full bg-primary/10 px-2 text-primary">
            {result.totalItems}
          </span>
        </h2>
        {error && (
          <p role="alert" className="text-sm text-destructive">
            {error}{' '}
            <Button
              variant="ghost"
              disabled={busy}
              onClick={() => {
                setError('');
                setRefresh((v) => v + 1);
              }}
            >
              Thử lại
            </Button>
          </p>
        )}
        {loading ? (
          <p role="status">Đang tải lời mời…</p>
        ) : (
          <>
            {!result.items.length && !error && (
              <p className="text-sm text-muted-foreground">Không có lời mời đang chờ.</p>
            )}
            <ul className="space-y-3">
              {result.items.map((invitation) => (
                <li
                  key={invitation.id}
                  className="grid min-w-0 grid-cols-[auto_minmax(0,1fr)] items-center gap-x-3 gap-y-3 rounded-xl border bg-card p-3 sm:grid-cols-[auto_minmax(0,1fr)_auto] sm:gap-x-4 sm:p-4"
                >
                  {invitation.inviteeAvatarUrl ? (
                    <AvatarPreview
                      src={invitation.inviteeAvatarUrl}
                      name={invitation.inviteeName || 'Người được mời'}
                      className="size-11 shrink-0 rounded-full object-cover"
                    />
                  ) : (
                    <UserAvatar
                      name={invitation.inviteeName || 'Người được mời'}
                      className="size-11 rounded-full text-sm"
                    />
                  )}
                  <div className="min-w-0 space-y-1.5">
                    <div className="min-w-0 [&_button]:text-sm [&_button]:font-semibold [&_button]:text-foreground">
                      <PrivateTextPreview
                        value={invitation.inviteeName || `Người nhận #${invitation.inviteeUserId}`}
                        label="Người được mời"
                      />
                    </div>
                    {!teamId && (
                      <p className="truncate text-sm">
                        Đội {invitation.teamName} · {invitation.sportName}
                      </p>
                    )}
                    <div className="flex min-w-0 flex-wrap items-center gap-x-2 gap-y-1 text-xs text-muted-foreground">
                      <span className="min-w-0 max-w-full truncate">Người gửi: {invitation.inviterName}</span>
                      <time className="shrink-0" dateTime={invitation.createdAt}>
                        {invitation.createdAt
                          ? new Date(
                              invitation.createdAt +
                                (/[zZ]|[+-]\d\d:\d\d$/.test(invitation.createdAt) ? '' : 'Z')
                            ).toLocaleString('vi-VN', {
                              day: '2-digit',
                              month: '2-digit',
                              year: 'numeric',
                              hour: '2-digit',
                              minute: '2-digit',
                            })
                          : 'Chưa rõ thời gian'}
                      </time>
                    </div>
                    <Badge variant="outline" className="bg-primary/10 text-xs text-primary">
                      Đang chờ phản hồi
                    </Badge>
                    {!teamId && !invitation.canAccept && (
                      <p className="text-xs text-muted-foreground">
                        Đội không hoạt động hoặc người gửi không còn quyền mời.
                      </p>
                    )}
                  </div>
                  {teamId ? (
                    <Button
                      className="col-start-2 justify-self-end sm:col-start-3 sm:row-start-1"
                      variant="outline"
                      disabled={busy}
                      onClick={() => setConfirmation({ invitation, kind: 'cancel' })}
                    >
                      Hủy lời mời
                    </Button>
                  ) : (
                    <div className="col-start-2 flex flex-wrap justify-end gap-2 sm:col-start-3 sm:row-start-1">
                      <Button
                        disabled={busy || !invitation.canAccept}
                        onClick={() => setConfirmation({ invitation, kind: 'accept' })}
                      >
                        Chấp nhận
                      </Button>
                      <Button
                        variant="outline"
                        disabled={busy}
                        onClick={() => setConfirmation({ invitation, kind: 'decline' })}
                      >
                        Từ chối
                      </Button>
                    </div>
                  )}
                </li>
              ))}
            </ul>
            {result.totalPages > 1 && (
              <nav className="flex items-center gap-3" aria-label="Phân trang lời mời">
                <Button variant="outline" disabled={busy || page <= 1} onClick={() => setPage((v) => v - 1)}>
                  Trước
                </Button>
                <span>
                  {page}/{result.totalPages}
                </span>
                <Button
                  variant="outline"
                  disabled={busy || page >= result.totalPages}
                  onClick={() => setPage((v) => v + 1)}
                >
                  Sau
                </Button>
              </nav>
            )}
          </>
        )}
        <Dialog
          open={Boolean(confirmation)}
          onOpenChange={(open) => {
            if (!open && !busy) setConfirmation(null);
          }}
        >
          <DialogContent showCloseButton={!busy}>
            <DialogHeader>
              <DialogTitle>
                {confirmation?.kind === 'accept'
                  ? 'Chấp nhận lời mời'
                  : confirmation?.kind === 'cancel'
                    ? 'Hủy lời mời'
                    : 'Từ chối lời mời'}
              </DialogTitle>
              <DialogDescription>
                Xác nhận thao tác với lời mời của đội {confirmation?.invitation.teamName}. Người nhận cần tự
                chấp nhận để tham gia đội.
              </DialogDescription>
            </DialogHeader>
            <DialogFooter>
              <Button variant="outline" disabled={busy} onClick={() => setConfirmation(null)}>
                Hủy
              </Button>
              <Button
                disabled={
                  busy ||
                  !confirmation ||
                  (confirmation.kind === 'accept' && !confirmation.invitation.canAccept)
                }
                onClick={() => {
                  if (!confirmation || busy) return;
                  const operation =
                    confirmation.kind === 'accept'
                      ? teamService.acceptInvitation
                      : confirmation.kind === 'decline'
                        ? teamService.declineInvitation
                        : teamService.cancelInvitation;
                  respond(confirmation.invitation, operation);
                }}
              >
                {busy ? 'Đang xử lý…' : 'Xác nhận'}
              </Button>
            </DialogFooter>
          </DialogContent>
        </Dialog>
      </CardContent>
    </Card>
  );
}
