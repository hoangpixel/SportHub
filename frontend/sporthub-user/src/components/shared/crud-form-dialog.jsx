import SweetNotice from '@/components/shared/sweet-notice';
import { useEffect, useRef, useState } from 'react';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogHeader, DialogTitle } from '@/components/ui/dialog';

export default function CrudFormDialog({
  title,
  children,
  busy = false,
  disabled = false,
  error,
  defaultOpen = false,
  openKey,
  triggerVariant = 'outline',
  triggerContent,
  triggerClassName,
  onDismiss,
  className = 'space-y-4',
  contentClassName = '',
  ...formProps
}) {
  const [open, setOpen] = useState(defaultOpen);
  const wasBusy = useRef(false);

  useEffect(() => {
    if (openKey != null) setOpen(true);
  }, [openKey]);

  useEffect(() => {
    if (open && wasBusy.current && !busy && !error) {
      setOpen(false);
      onDismiss?.();
    }
    wasBusy.current = busy;
  }, [busy, error, onDismiss, open]);

  function changeOpen(next) {
    if (busy) return;
    setOpen(next);
    if (!next) onDismiss?.();
  }

  return (
    <>
      <Button
        type="button"
        variant={triggerVariant}
        className={triggerClassName}
        disabled={busy || disabled}
        onClick={() => setOpen(true)}
      >
        {triggerContent || title}
      </Button>
      <Dialog open={open} onOpenChange={changeOpen}>
        <DialogContent
          className={`max-h-[90dvh] overflow-y-auto sm:max-w-2xl ${contentClassName}`}
          showCloseButton={!busy}
        >
          <DialogHeader>
            <DialogTitle>{title}</DialogTitle>
          </DialogHeader>
          {error && <SweetNotice>{error}</SweetNotice>}
          <form
            {...formProps}
            className={className}
            aria-busy={busy}
            onSubmit={(event) => {
              if (disabled) event.preventDefault();
              else formProps.onSubmit?.(event);
            }}
          >
            <fieldset disabled={disabled} className="contents">
              {children}
            </fieldset>
          </form>
        </DialogContent>
      </Dialog>
    </>
  );
}
