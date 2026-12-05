import { useState } from 'react';
import { Popover } from '@base-ui/react/popover';
import UserAvatar from '@/components/ui/user-avatar';
import { RankBadge } from '@/components/shared/rank-emblem';

export function TournamentPlayerCard({ player, snapshot, sport, profile = false }) {
  const name = player?.name || 'Chưa có thông tin';
  const tier = snapshot ? snapshot.rankTierSnapshot : player?.currentRankTier;
  const elo = snapshot ? snapshot.ratingPointsSnapshot : player?.currentElo;
  return <div className="flex min-w-0 items-start gap-3">
    <UserAvatar src={player?.avatarUrl} name={name} className="size-10 shrink-0 rounded-full object-cover" />
    <div className="min-w-0 space-y-1">
      <p className="truncate font-semibold" title={name}>{name}</p>
      {profile && <>
        <p className="truncate text-muted-foreground" title={player?.username}>{player?.username ? '@' + player.username : 'Chưa có tên tài khoản'}</p>
        {player?.email && <p className="truncate text-muted-foreground" title={player.email}>{player.email}</p>}
      </>}
      <p className="text-xs text-muted-foreground">
        {snapshot ? 'Rank khi duyệt' : 'Rank hiện tại'}{sport && ' · ' + sport}
      </p>
      {tier ? <RankBadge tier={tier} elo={elo} size="sm" /> : <p className="text-xs text-muted-foreground">Chưa có thông tin Rank</p>}
    </div>
  </div>;
}

export function TournamentPlayerPopover({ player, snapshot, sport }) {
  const name = player?.name || 'Chưa có thông tin';
  const [open, setOpen] = useState(false);
  return <Popover.Root open={open} onOpenChange={setOpen} modal={false}>
    <Popover.Trigger openOnHover delay={180} onFocus={event => {
      if (event.currentTarget.matches(':focus-visible')) setOpen(true);
    }} className="block max-w-full truncate rounded-full border bg-card px-3 py-1 text-sm hover:border-primary focus-visible:outline-2 focus-visible:outline-ring" title={name}>
      {name}
    </Popover.Trigger>
    <Popover.Portal>
      <Popover.Positioner sideOffset={8} collisionPadding={12} className="z-[60] max-w-[calc(100vw-1.5rem)]">
        <Popover.Popup initialFocus={false} finalFocus={false} className="w-72 max-w-full rounded-xl border bg-popover p-4 text-sm text-popover-foreground shadow-lg">
          <TournamentPlayerCard player={player} snapshot={snapshot} sport={sport} profile />
        </Popover.Popup>
      </Popover.Positioner>
    </Popover.Portal>
  </Popover.Root>;
}
