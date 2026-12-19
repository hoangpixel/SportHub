import UserAvatar from '@/components/ui/user-avatar';
import ImagePreview from './image-preview';
export default function AvatarPreview({ src, name, username, className, pixels }) {
  return (
    <ImagePreview
      pixels={pixels}
      label={`Xem ảnh ${name}`}
      title={name}
      details={
        username ? <p className="max-w-72 break-all text-sm text-muted-foreground">@{username}</p> : null
      }
      preview={<UserAvatar src={src} name={name} className="size-full text-5xl" />}
    >
      <UserAvatar src={src} name={name} className={className} />
    </ImagePreview>
  );
}
