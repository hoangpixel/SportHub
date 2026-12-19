import { MapPin } from 'lucide-react';

export function VenueLocationRow({ location, distanceLabel }) {
  return (
    <p className="flex min-w-0 items-center gap-1.5 text-xs text-muted-foreground">
      <MapPin className="size-3.5 shrink-0" aria-hidden="true" />
      <span className="min-w-0 truncate" title={location}>
        {location}
      </span>
      {distanceLabel && (
        <strong className="ml-auto inline-flex shrink-0 items-center rounded-full bg-primary px-2.5 py-1 text-sm font-extrabold whitespace-nowrap text-primary-foreground tabular-nums">
          <span className="sr-only">Cách bạn </span>
          {distanceLabel}
        </strong>
      )}
    </p>
  );
}
