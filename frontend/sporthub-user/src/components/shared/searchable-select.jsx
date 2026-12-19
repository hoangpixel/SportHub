import { SportPicker } from './sport-picker';
export default function SearchableSelect({
  options,
  value,
  onChange,
  label,
  disabled = false,
  loading = false,
  hideLabel = false,
  compact = false,
}) {
  const items = options.map((o) => ({ id: String(o.value), name: o.label }));
  return (
    <SportPicker
      sports={items}
      value={items.find((o) => o.id === String(value)) ?? null}
      onChange={(o) => onChange(o.id)}
      label={label}
      searchLabel={`Tìm ${label.toLocaleLowerCase('vi')}`}
      placeholder="Chọn lựa chọn"
      disabled={disabled}
      loading={loading}
      showHint={false}
      hideLabel={hideLabel}
      compact={compact}
    />
  );
}
