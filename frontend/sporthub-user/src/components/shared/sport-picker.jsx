import { useId } from 'react';
import { Button } from '@/components/ui/button';
import { Select2 } from '@/components/ui/select2';
import { cn } from '@/services/utils';

export const sportSearchText = (text) =>
  String(text ?? '')
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .replace(/đ/gi, 'd')
    .toLocaleLowerCase('vi')
    .trim();

export function SportPicker({
  sports = [],
  value,
  onChange,
  loading = false,
  error,
  retry,
  triggerRef,
  includeAll = false,
  label = 'Môn thể thao',
  showHint = true,
  disabled = false,
  placeholder = 'Chọn môn thể thao',
  searchLabel = 'Tìm môn thể thao',
  hideLabel = false,
  compact = false,
}) {
  const id = useId();
  const options = loading || error ? (value ? [value] : []) : sports;
  const hasEmptyOption = includeAll || options.some((sport) => sport.id === '');
  return (
    <div className={cn('min-w-0', !hideLabel && 'space-y-2')}>
      <label htmlFor={id} className={hideLabel ? 'sr-only' : 'text-sm font-semibold'}>
        {label}
      </label>
      <Select2
        id={id}
        selectionRef={triggerRef}
        aria-label={label}
        searchLabel={searchLabel}
        aria-busy={loading}
        disabled={disabled || loading || Boolean(error)}
        className={cn(
          'w-full rounded-lg border border-input bg-background px-3 text-sm',
          compact ? 'h-11' : 'h-12'
        )}
        placeholder={hasEmptyOption ? undefined : placeholder}
        value={value ? String(value.id) : ''}
        onChange={(event) => {
          const id = event.target.value;
          if (includeAll && !id) onChange(null);
          else {
            const sport = options.find((item) => String(item.id) === id);
            if (sport) onChange(sport);
          }
        }}
      >
        {(includeAll || !hasEmptyOption) && (
          <option value="">{includeAll ? 'Tất cả môn thể thao' : ''}</option>
        )}
        {options.map((sport) => (
          <option key={sport.id} value={sport.id}>
            {sport.name}
          </option>
        ))}
      </Select2>
      {loading && (
        <p role="status" className="text-sm text-muted-foreground">
          Đang tải danh sách môn thể thao…
        </p>
      )}
      {!loading && error && (
        <div role="alert" className="space-y-2 text-sm">
          <p>Không thể tải danh sách môn thể thao.</p>
          <Button type="button" variant="outline" onClick={retry}>
            Thử lại
          </Button>
        </div>
      )}
      {showHint && (
        <p className="text-xs text-muted-foreground">
          Tìm theo tên có dấu hoặc không dấu trong tất cả môn thể thao.
        </p>
      )}
    </div>
  );
}
