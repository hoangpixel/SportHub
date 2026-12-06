import { useRef, useState } from 'react';
import { Combobox } from '@base-ui/react/combobox';
import { Check, ChevronDown, Search } from 'lucide-react';
import { normalizeLocation } from '@/services/venue-location';

export default function SearchableSelect({
  ariaLabel,
  searchLabel,
  value,
  options = [],
  onChange,
  disabled = false,
  placeholder = 'Chọn một mục',
  selectedLabel,
  className = '',
  emptyMessage = 'Không tìm thấy lựa chọn phù hợp.',
}) {
  const trigger = useRef(null);
  const input = useRef(null);
  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState('');
  const normalizedQuery = normalizeLocation(query);
  const filteredOptions = options.filter(option => normalizeLocation(option.label).includes(normalizedQuery));
  const selected = options.find(option => String(option.value) === String(value)) ?? null;

  return (
    <Combobox.Root
      items={filteredOptions}
      value={selected}
      filter={null}
      inputValue={query}
      onInputValueChange={(text, event) => {
        if (['input-change', 'input-clear'].includes(event.reason)) setQuery(text);
      }}
      open={open}
      onOpenChange={next => {
        setOpen(next);
        if (next) setQuery('');
      }}
      itemToStringLabel={option => option.label}
      isItemEqualToValue={(first, second) => first.value === second.value}
      onValueChange={option => {
        if (option) {
          onChange(option.value);
          setOpen(false);
        }
      }}
    >
      <Combobox.Trigger
        ref={trigger}
        disabled={disabled}
        aria-label={ariaLabel}
        className={`flex h-9 w-full min-w-0 items-center justify-between gap-2 rounded-lg border border-input bg-background px-3 text-left text-sm outline-none transition-colors focus-visible:border-ring focus-visible:ring-2 focus-visible:ring-ring/50 disabled:cursor-not-allowed disabled:opacity-50 ${className}`}
      >
        <span className="min-w-0 truncate">{selected?.label ?? selectedLabel ?? placeholder}</span>
        <ChevronDown size={16} className="shrink-0 text-muted-foreground" aria-hidden="true" />
      </Combobox.Trigger>
      <Combobox.Portal>
        <Combobox.Positioner
          align="start"
          sideOffset={4}
          collisionPadding={12}
          positionMethod="fixed"
          className="z-[100] w-[var(--anchor-width)] max-w-[calc(100vw-1.5rem)]"
        >
          <Combobox.Popup
            initialFocus={input}
            finalFocus={trigger}
            className="flex max-h-[min(24rem,calc(100dvh-1.5rem))] flex-col overflow-hidden rounded-xl border bg-popover text-popover-foreground shadow-xl"
          >
            <div className="shrink-0 border-b p-2">
              <div className="flex items-center gap-2 rounded-lg border bg-background px-2.5 focus-within:ring-2 focus-within:ring-ring">
                <Search size={16} className="shrink-0 text-muted-foreground" aria-hidden="true" />
                <Combobox.Input
                  ref={input}
                  aria-label={searchLabel}
                  placeholder="Nhập để tìm..."
                  maxLength={150}
                  className="h-10 w-full min-w-0 bg-transparent text-sm outline-none"
                />
              </div>
            </div>
            {!filteredOptions.length && (
              <p role="status" className="px-3 py-4 text-sm text-muted-foreground">{emptyMessage}</p>
            )}
            <Combobox.List aria-label={`Kết quả ${searchLabel.toLowerCase()}`} className="min-h-0 overflow-y-auto p-1">
              {option => (
                <Combobox.Item
                  key={option.value}
                  value={option}
                  className="flex cursor-pointer items-center gap-2 rounded-lg px-2.5 py-2.5 text-sm outline-none data-highlighted:bg-accent data-highlighted:text-accent-foreground"
                >
                  <span className="w-4 shrink-0">
                    <Combobox.ItemIndicator><Check size={16} aria-hidden="true" /></Combobox.ItemIndicator>
                  </span>
                  <span className="min-w-0 break-words">{option.label}</span>
                </Combobox.Item>
              )}
            </Combobox.List>
          </Combobox.Popup>
        </Combobox.Positioner>
      </Combobox.Portal>
    </Combobox.Root>
  );
}
