import { useEffect, useState } from 'react';
import SearchableSelect from '@/components/shared/SearchableSelect';
import { getVietnamProvinces, getVietnamWards } from '@/services/vietnam-address';
import { sameLocation } from '@/services/venue-location';

export function useAddressData(load, key) {
  const [state, setState] = useState({ key: null, data: [], loading: false, error: false });
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    let active = true;
    if (key === null) return;
    setState({ key, data: [], loading: true, error: false });
    load(key)
      .then((data) => {
        if (active) setState({ key, data, loading: false, error: false });
      })
      .catch(() => {
        if (active) setState({ key, data: [], loading: false, error: true });
      });
    return () => {
      active = false;
    };
  }, [load, key, attempt]);

  return {
    ...(key === null
      ? { data: [], loading: false, error: false }
      : state.key === key
        ? state
        : { data: [], loading: true, error: false }),
    retry: () => setAttempt((previous) => previous + 1),
  };
}

function AddressField({
  label,
  value,
  options,
  onChange,
  disabled,
  loading,
  error,
  onRetry,
  hint,
  controlClassName,
  labelClassName,
}) {
  const selected = options.find((option) => sameLocation(option.name, value));
  const displayValue = selected?.name || value;
  const allLabel = 'Tất cả ' + label.toLowerCase();
  const choices =
    loading || error
      ? []
      : [
          { value: 'all', label: allLabel },
          ...options.map((option) => ({ value: option.name, label: option.name })),
        ];
  return (
    <div className="space-y-1.5 min-w-0">
      <span className={labelClassName || 'text-[10px] font-semibold text-muted-foreground block uppercase'}>
        {label}
      </span>
      <SearchableSelect
        ariaLabel={label}
        searchLabel={`Tìm ${label.toLowerCase()}`}
        value={displayValue}
        selectedLabel={loading ? 'Đang tải...' : displayValue === 'all' ? allLabel : displayValue}
        options={choices}
        onChange={onChange}
        disabled={disabled || loading || error}
        placeholder={allLabel}
        className={controlClassName || 'text-xs font-bold'}
      />
      {error ? (
        <p role="alert" className="text-xs text-destructive">
          {"Không tải được địa chỉ. "}
          <button type="button" onClick={onRetry} className="underline">
            Thử lại
          </button>
        </p>
      ) : hint ? (
        <p className="text-[11px] text-muted-foreground">{hint}</p>
      ) : null}
    </div>
  );
}

export default function AddressFilters({
  city,
  district,
  ward,
  onCityChange,
  onDistrictChange,
  onWardChange,
  controlClassName,
  labelClassName,
}) {
  const provinces = useAddressData(getVietnamProvinces, 'all');
  const province = provinces.data.find((item) => sameLocation(item.name, city));
  const districts = province?.districts || [];
  const selectedDistrict = districts.find((item) => sameLocation(item.name, district));
  const wards = useAddressData(getVietnamWards, selectedDistrict?.code ?? null);
  const fieldStyles = { controlClassName, labelClassName };

  return (
    <>
      <AddressField
        {...fieldStyles}
        label="Tỉnh / thành phố"
        value={city}
        options={provinces.data}
        loading={provinces.loading}
        error={provinces.error}
        onRetry={provinces.retry}
        onChange={(value) => {
          onCityChange(value);
          onDistrictChange('all');
          onWardChange('all');
        }}
      />
      <AddressField
        {...fieldStyles}
        label="Quận / huyện"
        value={district}
        options={districts}
        disabled={!province}
        hint={!province ? 'Chọn tỉnh/thành phố trước' : ''}
        onChange={(value) => {
          onDistrictChange(value);
          onWardChange('all');
        }}
      />
      <AddressField
        {...fieldStyles}
        label="Phường / xã"
        value={ward}
        options={wards.data}
        disabled={!selectedDistrict}
        loading={wards.loading}
        error={wards.error}
        onRetry={wards.retry}
        hint={!selectedDistrict ? 'Chọn quận/huyện trước' : ''}
        onChange={onWardChange}
      />
    </>
  );
}
