import { useEffect, useMemo, useState } from 'react';
import { Combobox } from '@base-ui/react/combobox';
import { Check, ChevronDown, Search, UserRound } from 'lucide-react';
import { searchOpenPlayUsers } from '@/services/openPlayService';

export default function OpenPlayUserCombobox({
  bookingId,
  value,
  onChange,
  excludeUserIds = [],
  disabled = false,
}) {
  const [query, setQuery] = useState('');
  const [users, setUsers] = useState([]);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState('');
  const [open, setOpen] = useState(false);
  const excluded = useMemo(() => new Set(excludeUserIds.map(Number)), [excludeUserIds]);
  const filteredUsers = users.filter(user => !excluded.has(Number(user.id)));

  useEffect(() => {
    const username = query.trim();
    if (!open || username.length < 2) {
      setUsers([]);
      setLoading(false);
      setError('');
      return undefined;
    }

    setUsers([]);
    setError('');
    setLoading(true);
    const controller = new AbortController();
    const timer = setTimeout(() => {
      setError('');
      searchOpenPlayUsers(bookingId, username, controller.signal).then(setUsers).catch(failure => {
        if (!controller.signal.aborted) setError(failure.response?.data?.message || failure.message || 'Không thể tìm người dùng.');
      }).finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });
    }, 250);
    return () => {
      clearTimeout(timer);
      controller.abort();
    };
  }, [bookingId, open, query]);

  function choose(user) {
    if (!user) return;
    onChange(user);
    setQuery('');
    setUsers([]);
    setOpen(false);
  }

  return (
    <Combobox.Root
      items={filteredUsers}
      value={value}
      inputValue={query}
      open={open}
      filter={null}
      itemToStringLabel={user => user?.username || ''}
      isItemEqualToValue={(first, second) => first.id === second.id}
      onInputValueChange={setQuery}
      onOpenChange={next => {
        setOpen(next);
        if (!next) setQuery('');
      }}
      onValueChange={choose}
    >
      <Combobox.Trigger
        disabled={disabled}
        aria-label="Chọn tài khoản theo username"
        className="flex h-10 w-full items-center justify-between gap-2 rounded-lg border border-input bg-background px-3 text-left text-sm outline-none focus-visible:ring-2 focus-visible:ring-ring disabled:cursor-not-allowed disabled:opacity-50"
      >
        <span className="min-w-0 truncate">
          {value ? <><strong>{value.username}</strong>{value.fullName ? ` · ${value.fullName}` : ''}</> : 'Tìm username người chơi'}
        </span>
        <ChevronDown size={16} className="shrink-0 text-muted-foreground" aria-hidden="true" />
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
                  aria-label="Tìm theo username"
                  placeholder="Nhập ít nhất 2 ký tự..."
                  maxLength={50}
                  className="h-10 w-full min-w-0 bg-transparent text-sm outline-none"
                />
              </div>
            </div>
            {!loading && query.trim().length < 2 && (
              <p className="px-3 py-3 text-xs text-muted-foreground">Nhập ít nhất 2 ký tự username để tìm.</p>
            )}
            {loading && <p role="status" className="px-3 py-3 text-xs text-muted-foreground">Đang tìm người chơi…</p>}
            {error && <p role="alert" className="px-3 py-3 text-xs text-destructive">{error}</p>}
            {!loading && !error && query.trim().length >= 2 && !filteredUsers.length && (
              <p role="status" className="px-3 py-3 text-xs text-muted-foreground">Không tìm thấy user phù hợp.</p>
            )}
            <Combobox.List aria-label="Kết quả tìm người chơi" className="min-h-0 overflow-y-auto p-1">
              {user => (
                <Combobox.Item
                  key={user.id}
                  value={user}
                  className="flex cursor-pointer items-center gap-2 rounded-lg px-2.5 py-2.5 text-sm outline-none data-highlighted:bg-accent data-highlighted:text-accent-foreground"
                >
                  {user.avatarUrl
                    ? <img src={user.avatarUrl} alt="" className="size-8 shrink-0 rounded-full object-cover" />
                    : <span className="grid size-8 shrink-0 place-items-center rounded-full bg-muted"><UserRound size={16} /></span>}
                  <span className="min-w-0 flex-1">
                    <span className="block truncate font-semibold">{user.username}</span>
                    {user.fullName && <span className="block truncate text-xs text-muted-foreground">{user.fullName}</span>}
                  </span>
                  <Combobox.ItemIndicator><Check size={16} aria-hidden="true" /></Combobox.ItemIndicator>
                </Combobox.Item>
              )}
            </Combobox.List>
          </Combobox.Popup>
        </Combobox.Positioner>
      </Combobox.Portal>
    </Combobox.Root>
  );
}
