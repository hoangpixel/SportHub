import React, { useState, useEffect } from 'react';
import {
  Dialog,
  DialogContent,
  DialogHeader,
  DialogTitle,
  DialogFooter,
} from '@/components/ui/dialog';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Textarea } from '@/components/ui/textarea';
import { Label } from '@/components/ui/label';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { getVietnamProvinces } from '@/services/vietnam-address';
import { uploadImage, getDefaultSportImage } from '@/services/venueService';

/**
 * Reusable Form Modal for Add and Edit operations across all entities (Venue, Court, User, Sport...)
 * Supports Vietnam Address API (Provinces & Districts) out of the box.
 */
export const FormModal = ({
  isOpen,
  onClose,
  title = '',
  initialValues = null,
  fields = [],
  onSubmit,
  isLoading = false,
}) => {
  const [formData, setFormData] = useState({});
  const [errors, setErrors] = useState({});
  const [provinces, setProvinces] = useState([]);
  const [loadingAddress, setLoadingAddress] = useState(false);
  const [uploadingField, setUploadingField] = useState(null);

  const isEditMode = Boolean(initialValues && initialValues.id);
  const modalHeading = isEditMode ? (title.startsWith('Chỉnh sửa') || title.startsWith('Sửa') ? title : `Chỉnh sửa ${title}`) : (title.startsWith('Thêm') ? title : `Thêm mới ${title}`);

  // Load Vietnam Administrative API data if form contains province/district or address fields
  useEffect(() => {
    let isMounted = true;
    const hasAddressField = fields.some(
      (f) => f.name === 'province' || f.name === 'district' || f.type === 'province' || f.type === 'district'
    );

    if (isOpen && hasAddressField && provinces.length === 0) {
      setLoadingAddress(true);
      getVietnamProvinces()
        .then((data) => {
          if (isMounted) {
            setProvinces(data);
            setLoadingAddress(false);
          }
        })
        .catch(() => {
          if (isMounted) setLoadingAddress(false);
        });
    }

    return () => {
      isMounted = false;
    };
  }, [isOpen, fields, provinces.length]);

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
  }, [initialValues, isOpen]);

  const handleChange = (name, value) => {
    setFormData((prev) => {
      const nextData = { ...prev, [name]: value };
      if (name === 'province' || name === 'provinceCode') {
        nextData.district = '';
        nextData.districtCode = '';
      }
      return nextData;
    });

    if (errors[name]) {
      setErrors((prev) => ({ ...prev, [name]: null }));
    }
  };

  const validate = () => {
    const newErrors = {};
    fields.forEach((field) => {
      if (field.required && (!formData[field.name] || String(formData[field.name]).trim() === '')) {
        newErrors[field.name] = `${field.label} không được để trống`;
      }
    });
    setErrors(newErrors);
    return Object.keys(newErrors).length === 0;
  };

  const handleSubmit = (e) => {
    e.preventDefault();
    if (!validate()) return;
    onSubmit(formData, isEditMode);
  };

  const getFieldOptions = (field) => {
    if (typeof field.options === 'function') {
      return field.options(formData, provinces);
    }

    if (field.name === 'province' || field.type === 'province') {
      return provinces.map((p) => ({ value: p.name, label: p.name, code: p.code }));
    }

    if (field.name === 'district' || field.type === 'district') {
      const selectedProvinceName = formData.province;
      const currentProv = provinces.find((p) => p.name === selectedProvinceName);
      if (!currentProv) {
        return [{ value: '', label: selectedProvinceName ? 'Đang tải quận/huyện...' : 'Chọn Tỉnh/Thành trước' }];
      }
      return currentProv.districts.map((d) => ({ value: d.name, label: d.name }));
    }

    return field.options || [];
  };

  return (
    <Dialog open={isOpen} onOpenChange={onClose}>
      <DialogContent className="sm:max-w-xl max-w-xl w-full max-h-[90vh] flex flex-col p-0 overflow-hidden">
        <div className="p-6 pb-2">
          <DialogHeader>
            <DialogTitle className="text-xl font-bold text-foreground">
              {modalHeading}
            </DialogTitle>
          </DialogHeader>
        </div>
        <form onSubmit={handleSubmit} className="flex flex-col flex-1 min-h-0 overflow-hidden">
          <div className="space-y-4 px-6 py-2 overflow-y-auto flex-1 pr-4 mr-2">
          {fields.map((field) => {
            const value = formData[field.name] !== undefined && formData[field.name] !== null ? String(formData[field.name]) : '';
            const errorMsg = errors[field.name];
            const isSelectType = field.type === 'select' || field.type === 'province' || field.type === 'district' || field.name === 'province' || field.name === 'district';
            const currentOptions = isSelectType ? getFieldOptions(field) : [];
            const selectedOpt = currentOptions.find((opt) => String(opt.value) === String(value));
            const defaultImageUrl =
              typeof field.defaultImage === 'function'
                ? field.defaultImage(formData)
                : field.defaultImage || getDefaultSportImage(formData.name || '', formData.sportId);

            return (
              <div key={field.name} className="space-y-1.5">
                <Label htmlFor={field.name} className="text-sm font-semibold text-foreground">
                  {field.label} {field.required && <span className="text-red-500">*</span>}
                </Label>

                {field.type === 'textarea' ? (
                  <Textarea
                    id={field.name}
                    value={value}
                    onChange={(e) => handleChange(field.name, e.target.value)}
                    placeholder={field.placeholder || `Nhập ${field.label.toLowerCase()}...`}
                    rows={field.rows || 3}
                  />
                ) : isSelectType ? (
                  <Select
                    value={String(value)}
                    onValueChange={(val) => handleChange(field.name, val)}
                    disabled={loadingAddress && (field.name === 'province' || field.name === 'district')}
                  >
                    <SelectTrigger className="w-full">
                      <SelectValue placeholder={field.placeholder || `Chọn ${field.label.toLowerCase()}...`}>
                        {selectedOpt ? selectedOpt.label : undefined}
                      </SelectValue>
                    </SelectTrigger>
                    <SelectContent className="max-h-[260px] overflow-y-auto min-w-[var(--anchor-width)] w-auto max-w-full">
                      {currentOptions.map((opt) => (
                        <SelectItem key={opt.value || opt.label} value={String(opt.value)} label={opt.label}>
                          {opt.label}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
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
                          type="text"
                          value={value.startsWith('blob:') ? 'Đã chọn ảnh từ máy...' : value}
                          placeholder={field.placeholder || 'Nhập link ảnh hoặc tải lên (để trống dùng ảnh mặc định)...'}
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
                          className="absolute right-1.5 top-1/2 -translate-y-1/2 flex h-7 w-8 cursor-pointer items-center justify-center rounded-sm bg-muted text-muted-foreground hover:bg-emerald-100 hover:text-emerald-700 transition-colors"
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
                                  handleChange(field.name, URL.createObjectURL(file));
                                }
                              } catch {
                                handleChange(field.name, URL.createObjectURL(file));
                              } finally {
                                setUploadingField(null);
                                e.target.value = '';
                              }
                            }}
                          />
                          <svg xmlns="http://www.w3.org/2000/svg" width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.5" strokeLinecap="round" strokeLinejoin="round"><path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4"/><polyline points="17 8 12 3 7 8"/><line x1="12" x2="12" y1="3" y2="15"/></svg>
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
                    type={field.type || 'text'}
                    value={value}
                    onChange={(e) => handleChange(field.name, e.target.value)}
                    placeholder={field.placeholder || `Nhập ${field.label.toLowerCase()}...`}
                  />
                )}

                {errorMsg && <p className="text-xs text-red-500 font-medium">{errorMsg}</p>}
              </div>
            );
          })}

          </div>
          <DialogFooter className="p-4 px-6 border-t bg-muted/40 m-0 rounded-b-2xl">
            <Button type="button" variant="outline" onClick={onClose} disabled={isLoading}>
              Hủy
            </Button>
            <Button type="submit" disabled={isLoading} className="bg-emerald-600 hover:bg-emerald-700 text-white cursor-pointer font-bold">
              {isLoading ? 'Đang lưu...' : isEditMode ? 'Cập nhật' : 'Tạo mới'}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
};