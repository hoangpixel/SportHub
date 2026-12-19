import { Select2 } from '@/components/ui/select2';

const userLabel = (user) =>
  [user.username, user.fullName, user.phone, user.email].filter(Boolean).join(' · ');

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
  async function loadOptions({ search, signal }) {
    if (search.length < minChars) return { results: [] };
    const users = await searchFn(search, signal);
    const excluded = new Set(excludeUserIds.map(Number));
    return {
      results: (Array.isArray(users) ? users : [])
        .filter((user) => !excluded.has(Number(user.id)))
        .map((user) => ({ id: String(user.id), text: userLabel(user), user })),
    };
  }

  return (
    <Select2
      key={resetKey}
      aria-label={ariaLabel}
      searchLabel={ariaLabel}
      searchPlaceholder={inputPlaceholder}
      className="h-10 w-full rounded-lg border border-input bg-background px-3 text-sm"
      placeholder={placeholder}
      emptyMessage="Không tìm thấy tài khoản phù hợp."
      disabled={disabled}
      value={value ? String(value.id) : ''}
      loadOptions={loadOptions}
      minChars={minChars}
      debounceMs={debounceMs}
      onSelect={(item) => item.user && onChange?.(item.user)}
      onClear={
        clearable
          ? () => {
              onChange?.(null);
              onClear?.();
            }
          : undefined
      }
    >
      <option value="" data-select2-option />
      {value && (
        <option value={value.id} data-select2-option>
          {userLabel(value)}
        </option>
      )}
    </Select2>
  );
}
