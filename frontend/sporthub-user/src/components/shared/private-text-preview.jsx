import { useState, useId } from 'react';
import { Popover } from '@base-ui/react/popover';
export default function PrivateTextPreview({ value, label }) {
  const [open, setOpen] = useState(false),
    id = useId();
  return (
    <Popover.Root open={open} onOpenChange={setOpen} triggerId={id} modal={false}>
      <Popover.Trigger
        id={id}
        openOnHover
        delay={150}
        closeDelay={120}
        onFocus={(e) => {
          if (e.currentTarget.matches(":focus-visible")) setOpen(true);
        }}
        aria-label={`${label}: ${value}`}
        className="block w-full min-w-0 truncate rounded text-left text-xs text-muted-foreground focus-visible:outline-2 focus-visible:outline-ring"
      >
        {value}
      </Popover.Trigger>
      <Popover.Portal>
        <Popover.Positioner sideOffset={8} collisionPadding={16} positionMethod="fixed" className="z-[90]">
          <Popover.Popup
            initialFocus={false}
            finalFocus={false}
            className="max-w-[min(24rem,calc(100vw-2rem))] rounded-xl border bg-popover p-4 text-sm text-popover-foreground shadow-xl transition-opacity data-starting-style:opacity-0 data-ending-style:opacity-0"
          >
            <Popover.Title className="mb-1 font-semibold">{label}</Popover.Title>
            <p className="whitespace-normal break-all">{value}</p>
          </Popover.Popup>
        </Popover.Positioner>
      </Popover.Portal>
    </Popover.Root>
  );
}
