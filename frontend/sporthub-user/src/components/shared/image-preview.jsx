import { useId, useState } from 'react';
import { Popover } from '@base-ui/react/popover';
import { cn } from '@/services/utils';
export const PROFILE_PREVIEW_PIXELS = 175;

export default function ImagePreview({
  children,
  preview,
  title,
  label,
  details,
  className,
  style,
  pixels = PROFILE_PREVIEW_PIXELS,
}) {
  const [open, setOpen] = useState(false),
    id = useId();
  return (
    <Popover.Root open={open} onOpenChange={setOpen} triggerId={id} modal={false}>
      <Popover.Trigger
        id={id}
        type="button"
        openOnHover
        delay={150}
        closeDelay={120}
        onFocus={(e) => {
          if (e.currentTarget.matches(':focus-visible')) setOpen(true);
        }}
        aria-label={label || title}
        style={style}
        className={cn(
          'inline-flex shrink-0 cursor-zoom-in items-center justify-center rounded-lg border-0 bg-transparent p-0 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring',
          className
        )}
      >
        {children}
      </Popover.Trigger>
      <Popover.Portal>
        <Popover.Positioner
          side="top"
          sideOffset={10}
          collisionPadding={12}
          positionMethod="fixed"
          collisionAvoidance={{ side: 'shift', align: 'shift', fallbackAxisSide: 'none' }}
          className="z-[100]"
        >
          <Popover.Popup
            initialFocus={false}
            finalFocus={false}
            className="flex max-w-[calc(100vw-24px)] flex-col items-center gap-3 rounded-2xl border bg-popover p-4 text-center text-popover-foreground shadow-xl outline-none transition duration-150 motion-reduce:transition-none data-starting-style:scale-95 data-starting-style:opacity-0 data-ending-style:opacity-0"
            style={{
              '--image-preview-size': `min(${pixels}px, calc(100vw - 72px), calc(100dvh - 180px))`,
              '--rank-preview-size': 'var(--image-preview-size)',
            }}
          >
            <div
              data-image-preview={pixels}
              className="aspect-square shrink-0"
              style={{ width: 'var(--image-preview-size)', height: 'var(--image-preview-size)' }}
            >
              {preview}
            </div>
            <Popover.Title className="max-w-72 whitespace-normal break-words text-sm font-semibold">
              {title}
            </Popover.Title>
            {details}
          </Popover.Popup>
        </Popover.Positioner>
      </Popover.Portal>
    </Popover.Root>
  );
}
