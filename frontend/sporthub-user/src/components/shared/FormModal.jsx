import { VenueLocationPanel } from '@/components/shared/venue-location-panel';
import { venuePinAddressChanged } from '@/services/venue-location-search.mjs';
import { useAddressData } from '@/components/shared/AddressFilters';
import { sameLocation } from '@/services/venue-location';
import { WardSearch } from '@/components/shared/ward-search';
import { showToast } from '@/services/toast';
import React, { useState, useEffect } from 'react';
import { Dialog, DialogContent, DialogHeader, DialogTitle, DialogFooter } from '@/components/ui/dialog';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Textarea } from '@/components/ui/textarea';
import { Label } from '@/components/ui/label';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { getVietnamProvinces, getVietnamWards } from '@/services/vietnam-address';
import { uploadImage, apiError, getDefaultSportImage } from '@/services/venueService';

/**
 * Reusable Form Modal for Add and Edit operations across all entities (Venue, Court, User, Sport...)
 * Supports province, district and ward address selection.
 */
export const FormModal = ({
  isOpen,
  onClose,
  title = '',
  initialValues = null,
  fields = [],
  onSubmit,
  isLoading = false,
  submitLabel,
  submitError,
}) => {
  const [formData, setFormData] = useState({});
  const [errors, setErrors] = useState({});
  const [provinces, setProvinces] = useState([]);
  const [loadingAddress, setLoadingAddress] = useState(false);
  const [addressError, setAddressError] = useState('');
  const [addressRevision, setAddressRevision] = useState(0);
  const [manualAddress, setManualAddress] = useState(false);
  const [uploadingField, setUploadingField] = useState(null);
  const hasAddressFields = fields.some((field) => field.type === 'province');
  const selectedProvince = provinces.find((province) => sameLocation(province.name, formData.province));
  const districts = selectedProvince?.districts || [];
  const selectedDistrict = districts.find((district) => sameLocation(district.name, formData.district));
  const wardOptionsEnabled = isOpen && !manualAddress && fields.some((field) => field.type === 'ward');
  const wards = useAddressData(getVietnamWards, wardOptionsEnabled ? (selectedDistrict?.code ?? null) : null);

  const isEditMode = Boolean(initialValues && initialValues.id);
  const modalHeading = isEditMode
    ? title.startsWith('Chỉnh sửa') || title.startsWith('Sửa')
      ? title
      : `Chỉnh sửa ${title}`
    : title.startsWith('Thêm')
      ? title
      : `Thêm mới ${title}`;

  // Load Vietnam Administrative API data if form contains province fields
  useEffect(() => {
    let isMounted = true;
    if (isOpen && hasAddressFields && provinces.length === 0) {
      setLoadingAddress(true);
      setAddressError('');
      getVietnamProvinces()
        .then((data) => {
          if (isMounted) {
            setProvinces(data);
            setLoadingAddress(false);
          }
        })
        .catch((error) => {
          if (isMounted) setAddressError(apiError(error));
        })
        .finally(() => {
          if (isMounted) setLoadingAddress(false);
        });
    }

    return () => {
      isMounted = false;
    };
  }, [isOpen, hasAddressFields, provinces.length, addressRevision]);

  useEffect(() => {
    if (!isOpen) return;
    if (initialValues) {
      setFormData(initialValues);
    } else {
      const defaultState = {};
      fields.forEach((field) => {
        defaultState[field.name] = field.defaultValue !== undefined ? field.defaultValue : '';
      });
      setFormData(defaultState);
    }
    setErrors({});
    setManualAddress(false);
  }, [initialValues, isOpen]);

  const handleChange = (name, value) => {
    setFormData((prev) => {
      const nextData = { ...prev, [name]: value };
      if (prev[name] !== value && !manualAddress) {
        if (name === 'province') nextData.district = '';
        if (name === 'province' || name === 'district') nextData.ward = '';
      }
      if (venuePinAddressChanged(prev, nextData)) {
        nextData.latitude = null;
        nextData.longitude = null;
      }
      return nextData;
    });

    if (errors[name]) {
      setErrors((prev) => ({ ...prev, [name]: null }));
    }
  };

  const validate = () => {
    const newErrors = {};
    const savedAddress =
      isEditMode &&
      ['province', 'district', 'ward', 'address'].every(
        (name) => (formData[name] || '') === (initialValues[name] || '')
      );
    fields.forEach((field) => {
      if (savedAddress && field.type === 'district') return;
      if (field.required && (!formData[field.name] || String(formData[field.name]).trim() === '')) {
        newErrors[field.name] = `${field.label} không được để trống`;
      }
    });
    if (hasAddressFields && !manualAddress) {
      if (!savedAddress && !selectedDistrict)
        newErrors.district = 'Chọn quận/huyện hợp lệ hoặc chuyển sang nhập tay.';
      if (
        !savedAddress &&
        selectedDistrict &&
        fields.some((field) => field.type === 'ward') &&
        (wards.loading || wards.error || !wards.data.some((ward) => sameLocation(ward.name, formData.ward)))
      )
        newErrors.ward = 'Chọn phường/xã hợp lệ hoặc chuyển sang nhập tay.';
      if (loadingAddress || addressError || (!savedAddress && !selectedProvince))
        newErrors.province = 'Chọn tỉnh/thành hợp lệ hoặc chuyển sang nhập tay.';
    }
    setErrors(newErrors);
    return Object.keys(newErrors).length === 0;
  };

  const handleSubmit = (e) => {
    e.preventDefault();
    if (isLoading || uploadingField || !validate()) return;
    onSubmit(formData, isEditMode);
  };

  const getFieldOptions = (field) => {
    if (typeof field.options === 'function') {
      return field.options(formData, provinces);
    }

    if (field.name === 'province' || field.type === 'province') {
      const options = provinces.map((p) => ({ value: p.name, label: p.name, code: p.code }));
      return valueOptions(options, formData[field.name]);
    }

    if (field.type === 'district') {
      return valueOptions(
        districts.map((district) => ({ value: district.name, label: district.name })),
        formData[field.name]
      );
    }

    if (field.type === 'ward') {
      return valueOptions(
        wards.data.map((ward) => ({ value: ward.name, label: ward.name })),
        formData[field.name]
      );
    }

    return field.options || [];
  };

  const valueOptions = (options, value) =>
    value && !options.some((option) => option.value === value)
      ? [{ value, label: value }, ...options]
      : options;

  return (
    <Dialog
      open={isOpen}
      onOpenChange={() => {
        if (!isLoading) onClose();
      }}
    >
      <DialogContent
        showCloseButton={!isLoading}
        className="sm:max-w-xl max-w-xl w-full max-h-[90vh] flex flex-col p-0 overflow-hidden"
      >
        <div className="p-6 pb-2">
          <DialogHeader>
            <DialogTitle className="text-xl font-bold text-foreground">{modalHeading}</DialogTitle>
          </DialogHeader>
        </div>
        <form
          onSubmit={handleSubmit}
          aria-busy={isLoading}
          className="flex flex-col flex-1 min-h-0 overflow-hidden"
        >
          <div className="space-y-4 px-6 py-2 overflow-y-auto flex-1 pr-4 mr-2">
            <fieldset disabled={isLoading} className="space-y-4 min-w-0">
              {submitError && (
                <p role="alert" className="text-sm text-destructive">
                  {submitError}
                </p>
              )}
              {hasAddressFields && (
                <div className="space-y-2 text-xs">
                  {loadingAddress && <p role="status">Đang tải danh mục địa chỉ...</p>}
                  {addressError && (
                    <div role="alert" className="space-y-2 text-destructive">
                      <p>Không tải được danh mục địa chỉ: {addressError}</p>
                      <Button
                        type="button"
                        variant="outline"
                        disabled={loadingAddress}
                        onClick={() => setAddressRevision((value) => value + 1)}
                      >
                        Thử tải lại địa chỉ
                      </Button>
                    </div>
                  )}
                  <Button type="button" variant="outline" onClick={() => setManualAddress((value) => !value)}>
                    {manualAddress ? 'Dùng danh mục địa chỉ' : 'Nhập địa chỉ thủ công'}
                  </Button>
                  {manualAddress && (
                    <p role="status">
                      Đang nhập tay. Vui lòng kiểm tra tỉnh/thành phố, quận/huyện và phường/xã.
                    </p>
                  )}
                </div>
              )}
              {fields.map((field) => {
                const value =
                  formData[field.name] !== undefined && formData[field.name] !== null
                    ? String(formData[field.name])
                    : '';
                const errorMsg = errors[field.name];
                const isWard = field.type === 'ward';
                const isDistrict = field.type === 'district';
                const addressField = isWard || isDistrict || field.type === 'province';
                const isSelectType =
                  !(manualAddress && addressField) && (field.type === 'select' || addressField);
                const currentOptions = isSelectType ? getFieldOptions(field) : [];
                const selectedOpt = currentOptions.find((opt) => String(opt.value) === String(value));
                const defaultImageUrl =
                  typeof field.defaultImage === 'function'
                    ? field.defaultImage(formData)
                    : field.defaultImage || getDefaultSportImage(formData.name || '', formData.sportId);

                return (
                  <div key={field.name} className="space-y-1.5">
                    {field.type !== 'venue-location' && (
                      <Label htmlFor={field.name} className="text-sm font-semibold text-foreground">
                        {field.label} {field.required && <span className="text-destructive">*</span>}
                      </Label>
                    )}

                    {field.type === 'venue-location' ? (
                      <VenueLocationPanel
                        latitude={formData.latitude}
                        longitude={formData.longitude}
                        address={formData}
                        onChange={(coordinates) => setFormData((current) => ({ ...current, ...coordinates }))}
                      />
                    ) : field.type === 'textarea' ? (
                      <Textarea
                        id={field.name}
                        autoComplete={field.autoComplete}
                        value={value}
                        onChange={(e) => handleChange(field.name, e.target.value)}
                        placeholder={field.placeholder || `Nhập ${field.label.toLowerCase()}...`}
                        rows={field.rows || 3}
                      />
                    ) : isSelectType ? (
                      <>
                        {isWard && (
                          <WardSearch
                            key={selectedDistrict?.code}
                            wards={wards.data}
                            disabled={!selectedDistrict}
                            loading={wards.loading}
                            error={wards.error}
                            onSelect={(name) => handleChange(field.name, name)}
                          />
                        )}
                        <Select
                          value={String(value)}
                          onValueChange={(val) => handleChange(field.name, val)}
                          disabled={
                            isWard
                              ? !selectedDistrict || wards.loading || wards.error
                              : isDistrict
                                ? !selectedProvince
                                : loadingAddress && addressField
                          }
                        >
                          <SelectTrigger id={field.name} className="w-full">
                            <SelectValue
                              placeholder={
                                isWard && !selectedDistrict
                                  ? 'Chọn quận/huyện trước'
                                  : isDistrict && !selectedProvince
                                    ? 'Chọn tỉnh/thành phố trước'
                                    : field.placeholder || `Chọn ${field.label.toLowerCase()}...`
                              }
                            >
                              {selectedOpt ? selectedOpt.label : undefined}
                            </SelectValue>
                          </SelectTrigger>
                          <SelectContent className="max-h-[260px] overflow-y-auto min-w-[var(--anchor-width)] w-auto max-w-full">
                            {currentOptions.map((opt) => (
                              <SelectItem
                                key={opt.value || opt.label}
                                value={String(opt.value)}
                                label={opt.label}
                              >
                                {opt.label}
                              </SelectItem>
                            ))}
                          </SelectContent>
                        </Select>
                        {isWard && wards.loading && (
                          <p role="status" className="text-xs text-muted-foreground">
                            Đang tải phường/xã…
                          </p>
                        )}
                        {isWard && wards.error && (
                          <p role="alert" className="text-xs text-destructive">
                            {"Không tải được phường/xã. "}
                            <button type="button" onClick={wards.retry} className="underline">
                              Thử lại
                            </button>
                          </p>
                        )}
                      </>
                    ) : field.type === 'image' ? (
                      <div className="space-y-1.5">
                        <div className="flex items-center gap-3">
                          <div className="relative size-12 shrink-0 rounded-lg border border-border overflow-hidden shadow-xs bg-muted">
                            <img
                              src={value.trim() || defaultImageUrl}
                              alt="Preview"
                              className="size-full object-cover"
                              onError={(e) => {
                                e.currentTarget.src = defaultImageUrl;
                              }}
                            />
                            {!value.trim() && (
                              <span className="absolute inset-x-0 bottom-0 bg-black/65 text-[8px] font-bold text-white text-center py-0.5 uppercase tracking-tight">
                                Mặc định
                              </span>
                            )}
                          </div>
                          <div className="relative flex-1">
                            <Input
                              id={field.name}
                              autoComplete={field.autoComplete ?? 'off'}
                              type="text"
                              value={value.startsWith('blob:') ? 'Đã chọn ảnh từ máy...' : value}
                              placeholder={
                                field.placeholder ||
                                'Nhập link ảnh hoặc tải lên (để trống dùng ảnh mặc định)...'
                              }
                              onChange={(e) => handleChange(field.name, e.target.value)}
                              className={value ? 'pr-16' : 'pr-10'}
                            />
                            {value && (
                              <button
                                type="button"
                                onClick={() => handleChange(field.name, '')}
                                title="Xóa để dùng ảnh mặc định"
                                className="absolute right-10 top-1/2 -translate-y-1/2 flex h-6 w-6 cursor-pointer items-center justify-center rounded-sm text-muted-foreground hover:text-destructive text-xs font-bold"
                              >
                                ✕
                              </button>
                            )}
                            <label
                              className="absolute right-1.5 top-1/2 -translate-y-1/2 flex h-7 w-8 cursor-pointer items-center justify-center rounded-sm bg-muted text-muted-foreground hover:bg-primary/10 hover:text-primary transition-colors"
                              title="Tải ảnh từ máy lên"
                            >
                              <input
                                type="file"
                                accept="image/*"
                                className="hidden"
                                disabled={uploadingField === field.name}
                                onChange={async (e) => {
                                  const file = e.target.files?.[0];
                                  if (!file) return;
                                  setUploadingField(field.name);
                                  try {
                                    const uploaded = await uploadImage(file, field.folder || 'venues');
                                    if (uploaded?.url) {
                                      handleChange(field.name, uploaded.url);
                                    } else {
                                      throw new Error('Tải ảnh thất bại. Vui lòng thử lại.');
                                    }
                                  } catch (error) {
                                    showToast(apiError(error), 'error');
                                  } finally {
                                    setUploadingField(null);
                                    e.target.value = '';
                                  }
                                }}
                              />
                              <svg
                                xmlns="http://www.w3.org/2000/svg"
                                width="16"
                                height="16"
                                viewBox="0 0 24 24"
                                fill="none"
                                stroke="currentColor"
                                strokeWidth="2.5"
                                strokeLinecap="round"
                                strokeLinejoin="round"
                              >
                                <path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4" />
                                <polyline points="17 8 12 3 7 8" />
                                <line x1="12" x2="12" y1="3" y2="15" />
                              </svg>
                            </label>
                          </div>
                        </div>
                        <p className="text-[11px] text-muted-foreground">
                          {value.trim()
                            ? 'Đang sử dụng ảnh tùy chỉnh. Bấm ✕ nếu muốn quay về ảnh mặc định.'
                            : 'Nếu không nhập link ảnh, hệ thống sẽ tự động sử dụng ảnh mặc định.'}
                        </p>
                      </div>
                    ) : (
                      <Input
                        id={field.name}
                        autoComplete={field.autoComplete}
                        type={addressField ? 'text' : field.type || 'text'}
                        value={value}
                        onChange={(e) => handleChange(field.name, e.target.value)}
                        placeholder={field.placeholder || `Nhập ${field.label.toLowerCase()}...`}
                      />
                    )}

                    {errorMsg && <p className="text-xs text-destructive font-medium">{errorMsg}</p>}
                  </div>
                );
              })}
            </fieldset>
          </div>
          <DialogFooter className="p-4 px-6 border-t bg-muted/40 m-0 rounded-b-2xl">
            <Button type="button" variant="outline" onClick={onClose} disabled={isLoading}>
              Hủy
            </Button>
            <Button
              type="submit"
              disabled={isLoading || Boolean(uploadingField)}
              className="bg-primary hover:bg-primary/90 text-primary-foreground cursor-pointer font-bold"
            >
              {isLoading ? 'Đang lưu...' : submitLabel || (isEditMode ? 'Cập nhật' : 'Tạo mới')}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
};
