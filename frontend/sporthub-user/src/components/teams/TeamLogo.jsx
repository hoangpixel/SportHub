import { useEffect, useState } from 'react';

export default function TeamLogo({ team }) {
  const [failed, setFailed] = useState(false);
  // Display URL may be a short-lived, read-only SAS for a private Azure blob.
  const url = team.logoDisplayUrl;
  useEffect(() => { setFailed(false); }, [url]);
  if (url && !failed) return <img src={url} alt={`Logo ${team.name}`} className="size-16 rounded-2xl object-cover" onError={() => setFailed(true)} />;
  return <div className="space-y-1"><div className="flex size-16 items-center justify-center rounded-2xl bg-primary/10 font-black text-xl text-primary">{team.name.slice(0, 2).toUpperCase()}</div>
    {(failed || (team.logoUrl && !url)) && <p className="text-xs text-muted-foreground">Không tải được logo. Thử tải lại trang.</p>}</div>;
}
