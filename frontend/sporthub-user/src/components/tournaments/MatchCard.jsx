import { useState } from 'react';
import { Clock, MapPin, Shield } from 'lucide-react';
import { cn } from '@/services/utils';
import { matchStates } from '@/services/tournament-workflow';
import { scheduledMatch } from './competition-display';

export function TeamLogo({ name, url }) {
  const [failedUrl, setFailedUrl] = useState(null);
  const [loadedUrl, setLoadedUrl] = useState(null);
  const src = typeof url === 'string' ? url.trim() : '';
  const loaded = src && loadedUrl === src && failedUrl !== src;
  return (
    <span className="relative grid size-7 shrink-0 place-items-center overflow-hidden rounded-md bg-muted text-muted-foreground">
      {src && failedUrl !== src && (
        <img src={src} alt={`Logo ${name}`} className={cn('absolute inset-0 size-full object-contain', !loaded && 'invisible')}
          onLoad={() => setLoadedUrl(src)} onError={() => setFailedUrl(src)} />
      )}
      {!loaded && <Shield aria-hidden="true" className="size-3.5" />}
    </span>
  );
}

export function MatchCard({ match, isFinal, onSelect }) {
  const time = scheduledMatch(match.scheduledStartAt);
  const end = scheduledMatch(match.scheduledEndAt);
  const names = ['team1', 'team2'].map((side) => match[side + 'Name'] || match[side + 'Source'] || 'Chờ xác định');
  const showScore = ['IN_PROGRESS', 'COMPLETED'].includes(match.status);
  return (
    <article aria-label={names.join(' – ')} className={cn(
      'relative z-10 min-w-0 rounded-xl border bg-card text-card-foreground shadow-sm',
      isFinal && 'border-warning ring-1 ring-warning',
      onSelect && 'hover:border-primary focus-within:outline-2 focus-within:outline-ring',
    )}>
      {onSelect && <button type="button" className="absolute inset-0 z-10 cursor-pointer rounded-xl"
        aria-label={`Mở trận ${match.matchNumber}: ${names.join(' – ')}`} onClick={onSelect} />}
      <div className="flex flex-wrap items-center justify-between gap-1 border-b bg-muted/35 px-3 py-2 text-xs">
        <span className="font-semibold">{match.label || match.roundName || `Trận ${match.matchNumber}`}</span>
        <span className={cn('text-muted-foreground', match.status === 'IN_PROGRESS' && 'font-bold text-destructive')}>
          {matchStates[match.status] || (match.status === 'WAITING' ? 'Chờ xác định đội' : 'Chưa xếp lịch')}
        </span>
      </div>
      {['team1', 'team2'].map((side, index) => {
        const won = match.status === 'COMPLETED' && match.winnerTeamId != null && match.winnerTeamId === match[side + 'Id'];
        return (
          <div key={side} className={cn('flex min-w-0 items-center gap-2 border-b px-3 py-2', won && 'bg-primary/10 font-bold text-primary')}>
            <TeamLogo name={names[index]} url={match[side + 'LogoUrl']} />
            <span className="min-w-0 flex-1 break-words text-xs">{names[index]}</span>
            <span className="shrink-0 font-mono text-sm font-bold tabular-nums">
              {(showScore ? match[side + 'Score'] : null) ?? '—'}
            </span>
          </div>
        );
      })}
      <div className="grid gap-1 px-3 py-2 text-xs text-muted-foreground">
        <span className="flex items-center gap-1.5"><Clock className="size-3 shrink-0" />
          {time ? time.label + (end && end.date === time.date ? ` – ${end.time}` : '') : 'Chưa xếp lịch'}
        </span>
        <span className="flex items-center gap-1.5"><MapPin className="size-3 shrink-0" />
          {match.courtName || (match.courtId ? `Sân #${match.courtId}` : 'Chưa xếp sân')}
        </span>
      </div>
    </article>
  );
}
