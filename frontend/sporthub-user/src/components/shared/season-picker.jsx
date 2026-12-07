import { useId } from 'react';
import { Button } from '@/components/ui/button';
import { Select2 } from '@/components/ui/select2';
import { seasonService as api } from '@/services/seasonService';
import { seasonLabels } from '@/services/season-contract';

export function seasonOptionLabel(season) {
  return `Mùa ${season.seasonNumber} — ${season.name} · ${Object.hasOwn(seasonLabels, season.status) ? seasonLabels[season.status] : "Chưa xác định trạng thái"}`;
}

export function SeasonPicker({
  sportId,
  value,
  onChange,
  resetLabel = "Về mùa hiện tại",
  placeholder = "Mùa hiện tại",
  hint,
  loadSeasons,
  includeSportName = false,
}) {
  const id = useId();
  const hintId = useId();
  const optionLabel = (season) =>
    includeSportName
      ? `${season.sportName || `Môn #${season.sportId}`} · ${seasonOptionLabel(season)}`
      : seasonOptionLabel(season);
  async function loadOptions({ search, page, signal }) {
    const request = { search: search || undefined, page, size: 20 };
    const data = await (loadSeasons ? loadSeasons(request, signal) : api.seasons(sportId, request, signal));
    return {
      results: (data?.items ?? []).map((season) => ({
        id: String(season.id),
        text: optionLabel(season),
        season,
      })),
      pagination: { more: page * request.size < (data?.total ?? 0) },
    };
  }

  return (
    <div className="min-w-0 space-y-2">
      <label htmlFor={id} className="text-sm font-semibold">
        Chọn mùa giải
      </label>
      <Select2
        key={sportId}
        id={id}
        aria-label="Chọn mùa giải"
        aria-describedby={hint === false ? undefined : hintId}
        searchLabel="Tìm mùa theo tên hoặc số mùa"
        searchPlaceholder="Tên mùa hoặc số mùa…"
        className="h-12 w-full rounded-lg border border-input bg-background px-3 text-sm"
        value={value ? String(value.id) : ""}
        placeholder={placeholder}
        loadOptions={loadOptions}
        emptyMessage="Không tìm thấy mùa giải phù hợp."
        onSelect={(option) => option.season && onChange(option.season)}
      >
        <option value="" data-select2-option />
        {value && (
          <option value={value.id} data-select2-option>
            {optionLabel(value)}
          </option>
        )}
      </Select2>
      {value && (
        <Button type="button" variant="ghost" size="sm" onClick={() => onChange(null)}>
          {resetLabel}
        </Button>
      )}
      {hint !== false && (
        <p id={hintId} className="text-xs text-muted-foreground">
          {hint ?? "Tìm theo tên hoặc số mùa để xem kết quả của mùa đó."}
        </p>
      )}
    </div>
  );
}
