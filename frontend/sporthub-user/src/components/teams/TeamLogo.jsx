import ImagePreview from '@/components/shared/image-preview';
import { useEffect, useState } from 'react';

export default function TeamLogo({ team, preview = true, large = false }) {
  const [failed, setFailed] = useState(false);
  // Display URL may be a short-lived, read-only SAS for a private Azure blob.
  const url = team.logoDisplayUrl; // Keep the .NET read-only display URL contract.
  useEffect(() => {
    setFailed(false);
  }, [url]);
  const image =
    url && !failed ? (
      <img
        src={url}
        referrerPolicy="no-referrer"
        alt={`Logo ${team.name}`}
        className={large ? "size-full rounded-2xl object-cover" : "size-16 rounded-2xl object-cover"}
        onError={() => setFailed(true)}
      />
    ) : null;
  if (preview)
    return (
      <ImagePreview
        pixels={230}
        title={team.name}
        label={`Xem logo ${team.name}`}
        preview={<TeamLogo team={team} preview={false} large />}
      >
        {<TeamLogo team={team} preview={false} />}
      </ImagePreview>
    );
  if (image) return image;
  return (
    <div className={large ? "size-full" : "space-y-1"}>
      <div
        className={`flex ${large ? "size-full" : "size-16"} items-center justify-center rounded-2xl bg-primary/10 font-black text-xl text-primary`}
      >
        {team.name.slice(0, 2).toUpperCase()}
      </div>
      {(failed || (team.logoUrl && !url)) && (
        <p className="text-xs text-muted-foreground">Không tải được logo. Thử tải lại trang.</p>
      )}
    </div>
  );
}
