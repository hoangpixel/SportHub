import ImagePreview from './image-preview';
import UserAvatar from '@/components/ui/user-avatar';
import { Badge } from '@/components/ui/badge';
export default function PlayerPreview({ player, current }) {
  const name = player.fullName || player.username || "Chưa có tên";
  return (
    <ImagePreview
      label={`Xem người chơi ${name}`}
      title={name}
      className="flex w-full max-w-full min-w-0 items-center justify-center gap-2.5 text-left"
      preview={
        <UserAvatar
          src={player.avatarUrl}
          name={name}
          className="size-full rounded-full object-cover text-5xl"
        />
      }
      details={
        <>
          {player.username && (
            <p className="max-w-72 break-all text-sm text-muted-foreground">@{player.username}</p>
          )}
          {current && <Badge>Bạn</Badge>}
        </>
      }
    >
      <UserAvatar
        src={player.avatarUrl}
        name={name}
        className="size-8 shrink-0 rounded-full object-cover text-xs sm:size-10"
      />
      <span className="min-w-0 max-w-fit flex-1 truncate font-medium" title={name}>
        {name}
      </span>
      {current && (
        <Badge variant="outline" className="h-5 shrink-0 px-1.5 text-[10px]">
          Bạn
        </Badge>
      )}
    </ImagePreview>
  );
}
