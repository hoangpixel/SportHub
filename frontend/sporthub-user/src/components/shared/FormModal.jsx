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

  const isEditMode = Boolean(initialValues && initialValues.id);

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
  }, [initialValues, isOpen, fields]);

  const handleChange = (name, value) => {
    setFormData((prev) => {
      const nextData = { ...prev, [name]: value };
      // If province changes, clear selected district if it no longer belongs to new province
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

  // Helper to compute field options dynamically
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
      <DialogContent className="sm:max-w-[550px] max-h-[90vh] overflow-y-auto">
        <DialogHeader>
          <DialogTitle className="text-xl font-bold text-slate-800">
            {isEditMode ? `Chỉnh sửa ${title}` : `Thêm mới ${title}`}
          </DialogTitle>
        </DialogHeader>

        <form onSubmit={handleSubmit} className="space-y-4 py-2">
          {fields.map((field) => {
            const value = formData[field.name] !== undefined ? formData[field.name] : '';
            const errorMsg = errors[field.name];
            const isSelectType = field.type === 'select' || field.type === 'province' || field.type === 'district' || field.name === 'province' || field.name === 'district';
            const currentOptions = isSelectType ? getFieldOptions(field) : [];
            const selectedOpt = currentOptions.find((opt) => String(opt.value) === String(value));

            return (
              <div key={field.name} className="space-y-1.5">
                <Label htmlFor={field.name} className="text-sm font-semibold text-slate-700">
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
                  <div className="flex items-center gap-3">
                    {value ? (
                      <div className="relative size-10 shrink-0 rounded border border-border overflow-hidden shadow-sm">
                        <img src={value} alt="Preview" className="w-full h-full object-cover" />
                      </div>
                    ) : (
                      <div className="flex size-10 shrink-0 items-center justify-center rounded border border-dashed border-border bg-muted/50 text-muted-foreground text-[9px] text-center uppercase tracking-wider font-semibold">
                        Ảnh
                      </div>
                    )}
                    <div className="relative flex-1">
                      <Input
                        type="text"
                        value={value.startsWith('blob:') ? 'Đã chọn ảnh từ máy...' : value}
                        placeholder="Nhập link ảnh hoặc tải lên..."
                        onChange={(e) => handleChange(field.name, e.target.value)}
                        className="pr-10"
                      />
                      <label 
                        className="absolute right-1.5 top-1/2 -translate-y-1/2 flex h-7 w-8 cursor-pointer items-center justify-center rounded-sm bg-muted/50 text-muted-foreground hover:bg-emerald-100 hover:text-emerald-700 transition-colors"
                        title="Tải ảnh từ máy lên"
                      >
                        <input
                          type="file"
                          accept="image/*"
                          className="hidden"
                          onChange={(e) => {
                            const file = e.target.files?.[0];
                            if (file) {
                              handleChange(field.name, URL.createObjectURL(file));
                            }
                          }}
                        />
                        <svg xmlns="http://www.w3.org/2000/svg" width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.5" strokeLinecap="round" strokeLinejoin="round"><path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4"/><polyline points="17 8 12 3 7 8"/><line x1="12" x2="12" y1="3" y2="15"/></svg>
                      </label>
                    </div>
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

                {errorMsg && <p className="text-xs text-red-500">{errorMsg}</p>}
              </div>
            );
          })}

          <DialogFooter className="pt-4 border-t mt-6">
            <Button type="button" variant="outline" onClick={onClose} disabled={isLoading}>
              Hủy
            </Button>
            <Button type="submit" disabled={isLoading} className="bg-emerald-600 hover:bg-emerald-700 text-white cursor-pointer">
              {isLoading ? 'Đang lưu...' : isEditMode ? 'Cập nhật' : 'Tạo mới'}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
};





