import { useEffect, useMemo, useRef, useState } from 'react';
import { Combobox } from '@base-ui/react/combobox';
import { Check, ChevronDown, Search, UserRound, X } from 'lucide-react';

export default function UserCombobox({
  searchFn,
  value,
  onChange,
  onClear,
  excludeUserIds = [],
  disabled = false,
  clearable = true,
  minChars = 2,
  debounceMs = 250,
  placeholder = 'Tìm tài khoản (username, tên, SĐT, email)',
  inputPlaceholder = 'Nhập ít nhất 2 ký tự...',
  ariaLabel = 'Chọn tài khoản người dùng',
  resetKey,
}) {
  const [query, setQuery] = useState('');
  const [users, setUsers] = useState([]);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState('');
  const [open, setOpen] = useState(false);
  const searchFnRef = useRef(searchFn);
  searchFnRef.current = searchFn;

  const excludeKey = excludeUserIds.join(',');
  const excluded = useMemo(() => new Set(excludeUserIds.map(Number)), [excludeKey]);
  const filteredUsers = useMemo(
    () => users.filter(user => !excluded.has(Number(user.id))),
    [users, excluded],
  );

  useEffect(() => {
    setQuery('');
    setUsers([]);
    setError('');
    setOpen(false);
  }, [resetKey]);

  useEffect(() => {
    const trimmed = query.trim();
    if (!open || trimmed.length < minChars) {
      setLoading(false);
      setError('');
      if (trimmed.length < minChars) setUsers([]);
      return undefined;
    }

    setError('');
    setLoading(true);
    const controller = new AbortController();
    const timer = setTimeout(() => {
      searchFnRef.current(trimmed, controller.signal)
        .then(result => {
          if (!controller.signal.aborted) setUsers(Array.isArray(result) ? result : []);
        })
        .catch(failure => {
          if (!controller.signal.aborted) {
            setError(failure.response?.data?.message || failure.message || 'Không thể tìm người dùng.');
          }
        })
        .finally(() => {
          if (!controller.signal.aborted) setLoading(false);
        });
    }, debounceMs);

    return () => {
      clearTimeout(timer);
      controller.abort();
    };
  }, [open, query, minChars, debounceMs]);

  function choose(user) {
    if (!user) return;
    onChange?.(user);
    setQuery('');
    setOpen(false);
  }

  function handleClear(event) {
    event.stopPropagation();
    event.preventDefault();
    setQuery('');
    setUsers([]);
    setError('');
    onChange?.(null);
    onClear?.();
  }

  const secondaryInfo = user => [user.fullName, user.phone, user.email].filter(Boolean).join(' · ');

  return (
    <div className="relative flex w-full items-center">
      <Combobox.Root
        items={filteredUsers}
        value={value}
        inputValue={query}
        open={open}
        filter={null}
        itemToStringLabel={user => user?.username || ''}
        isItemEqualToValue={(first, second) => first?.id === second?.id}
        onInputValueChange={setQuery}
        onOpenChange={next => {
          setOpen(next);
          if (!next) setQuery('');
        }}
        onValueChange={choose}
      >
        <Combobox.Trigger
          disabled={disabled}
          aria-label={ariaLabel}
          className="flex h-10 w-full items-center justify-between gap-2 rounded-lg border border-input bg-background px-3 text-left text-sm outline-none focus-visible:ring-2 focus-visible:ring-ring disabled:cursor-not-allowed disabled:opacity-50"
        >
          <span className="min-w-0 flex-1 truncate">
            {value ? (
              <>
                <strong>{value.username}</strong>
                {secondaryInfo(value) ? ` · ${secondaryInfo(value)}` : ''}
              </>
            ) : (
              <span className="text-muted-foreground">{placeholder}</span>
            )}
          </span>
          <span className="flex shrink-0 items-center gap-1">
            {clearable && value && !disabled && (
              <span
                role="button"
                tabIndex={0}
                aria-label="Xóa tài khoản đã chọn"
                onClick={handleClear}
                onKeyDown={e => { if (e.key === 'Enter' || e.key === ' ') handleClear(e); }}
                className="rounded p-0.5 text-muted-foreground hover:bg-muted hover:text-foreground"
              >
                <X size={14} aria-hidden="true" />
              </span>
            )}
            <ChevronDown size={16} className="text-muted-foreground" aria-hidden="true" />
          </span>
        </Combobox.Trigger>
        <Combobox.Portal>
          <Combobox.Positioner
            align="start"
            sideOffset={4}
            collisionPadding={12}
            positionMethod="fixed"
            className="z-[110] w-[var(--anchor-width)] max-w-[calc(100vw-1.5rem)]"
          >
            <Combobox.Popup className="flex max-h-[min(24rem,calc(100dvh-1.5rem))] flex-col overflow-hidden rounded-xl border bg-popover text-popover-foreground shadow-xl">
              <div className="shrink-0 border-b p-2">
                <div className="flex items-center gap-2 rounded-lg border bg-background px-2.5 focus-within:ring-2 focus-within:ring-ring">
                  <Search size={16} className="shrink-0 text-muted-foreground" aria-hidden="true" />
                  <Combobox.Input
                    aria-label={ariaLabel}
                    placeholder={inputPlaceholder}
                    maxLength={100}
                    className="h-10 w-full min-w-0 bg-transparent text-sm outline-none"
                  />
                </div>
              </div>
              <div aria-live="polite">
                {!loading && query.trim().length < minChars && (
                  <p className="px-3 py-3 text-xs text-muted-foreground">Nhập ít nhất {minChars} ký tự để tìm kiếm.</p>
                )}
                {loading && <p role="status" className="px-3 py-3 text-xs text-muted-foreground">Đang tìm người dùng…</p>}
                {error && <p role="alert" className="px-3 py-3 text-xs text-destructive">{error}</p>}
                {!loading && !error && query.trim().length >= minChars && !filteredUsers.length && (
                  <p role="status" className="px-3 py-3 text-xs text-muted-foreground">Không tìm thấy tài khoản phù hợp.</p>
                )}
              </div>
              <Combobox.List aria-label="Kết quả tìm tài khoản" className="min-h-0 overflow-y-auto p-1">
                {user => (
                  <Combobox.Item
                    key={user.id}
                    value={user}
                    className="flex cursor-pointer items-center gap-2 rounded-lg px-2.5 py-2.5 text-sm outline-none data-highlighted:bg-accent data-highlighted:text-accent-foreground"
                  >
                    {user.avatarUrl ? (
                      <img src={user.avatarUrl} alt="" className="size-8 shrink-0 rounded-full object-cover" />
                    ) : (
                      <span className="grid size-8 shrink-0 place-items-center rounded-full bg-muted">
                        <UserRound size={16} />
                      </span>
                    )}
                    <span className="min-w-0 flex-1">
                      <span className="block truncate font-semibold">{user.username}</span>
                      {secondaryInfo(user) && (
                        <span className="block truncate text-xs text-muted-foreground">{secondaryInfo(user)}</span>
                      )}
                    </span>
                    <Combobox.ItemIndicator><Check size={16} aria-hidden="true" /></Combobox.ItemIndicator>
                  </Combobox.Item>
                )}
              </Combobox.List>
            </Combobox.Popup>
          </Combobox.Positioner>
        </Combobox.Portal>
      </Combobox.Root>
    </div>
  );
}
