import { Select2 } from '@/components/ui/select2';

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
  emptyMessage,
}) {
  const selected = options.find((option) => String(option.value) === String(value));
  const hasEmptyOption = options.some((option) => String(option.value) === '');

  return (
    <Select2
      aria-label={ariaLabel}
      searchLabel={searchLabel}
      disabled={disabled}
      className={`h-9 w-full rounded-lg border border-input bg-background px-3 text-sm ${className}`}
      placeholder={hasEmptyOption ? undefined : (selectedLabel ?? placeholder)}
      emptyMessage={emptyMessage}
      value={selected ? String(selected.value) : ''}
      onChange={(event) => {
        const option = options.find((item) => String(item.value) === event.target.value);
        if (option) onChange(option.value);
      }}
    >
      {!hasEmptyOption && <option value="" />}
      {options.map((option) => (
        <option key={option.value} value={option.value}>
          {option.label}
        </option>
      ))}
    </Select2>
  );
}
