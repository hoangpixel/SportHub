import { Select2 } from '@/components/ui/select2';
import { courtStatusOptions, editableCourtStatus } from '@/services/court-contract.mjs';
import { VenueLocationPanel } from '@/components/shared/venue-location-panel';
import { venueCoordinatePayload } from '@/services/venue-map.mjs';
import { venuePinAddressChanged } from '@/services/venue-location-search.mjs';
import { useState, useEffect, useRef } from 'react';
import { Link, useParams } from 'react-router-dom';
import { PageHeader } from '@/components/shared';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';
import { Field, RemoteState, selectClass, useRemote } from '@/components/shared/venue-api';
import { hasRole } from '@/services/authz';
import { showToast } from '@/services/toast';
import {
  apiError,
  apiTime,
  timeText,
  createCourt,
  createVenue,
  getOwnerCourts,
  getOwnerVenues,
  getSports,
  updateCourt,
  updateVenue,
  uploadImage,
  getDefaultVenueImage,
  getDefaultCourtImage,
} from '@/services/venueService';
import { getVietnamProvinces, getVietnamWards } from '@/services/vietnam-address';
import { useAddressData } from '@/components/shared/AddressFilters';
import { sameLocation } from '@/services/venue-location';
import { WardSearch } from '@/components/shared/ward-search';
import { CourtConfiguration } from '@/admin/components/schedule/court-configuration';
import { PeoplePicker, VenueStaffManager, CourtOperations } from '@/admin/components/venue-operations';
import { Upload, MapPin, RefreshCw, X, Plus, Edit2, CalendarDays } from 'lucide-react';

/**
 * Universal Modal Dialog (Cửa sổ nổi popup)
 */
export function Modal({ isOpen, onClose, title, children, busy = false, maxWidth = "max-w-2xl" }) {
  useEffect(() => {
    const handleKeyDown = (e) => {
      if (e.key === "Escape" && !busy) onClose();
    };
    if (isOpen) {
      document.body.style.overflow = "hidden";
      window.addEventListener("keydown", handleKeyDown);
    }
    return () => {
      document.body.style.overflow = "";
      window.removeEventListener("keydown", handleKeyDown);
    };
  }, [isOpen, onClose, busy]);

  if (!isOpen) return null;

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center p-3 sm:p-4">
      {/* Backdrop */}
      <div
        className="fixed inset-0 bg-black/60 backdrop-blur-xs transition-opacity"
        onClick={() => {
          if (!busy) onClose();
        }}
        aria-hidden="true"
      />

      {/* Modal Popup Window */}
      <div
        className={`relative z-10 w-full ${maxWidth} max-h-[92vh] flex flex-col bg-background border rounded-xl shadow-2xl overflow-hidden`}
        role="dialog"
        aria-modal="true"
      >
        {/* Sticky Header */}
        <div className="flex items-center justify-between px-6 py-4 border-b bg-muted/40 shrink-0">
          <h2 className="text-lg font-bold text-foreground truncate pr-4">{title}</h2>
          <button
            type="button"
            onClick={onClose}
            disabled={busy}
            className="rounded-md p-1.5 text-muted-foreground hover:text-foreground hover:bg-muted transition-colors"
            aria-label="Đóng cửa sổ"
          >
            <X className="w-5 h-5" />
          </button>
        </div>

        {/* Scrollable Body */}
        <div className="p-6 overflow-y-auto flex-1">{children}</div>
      </div>
    </div>
  );
}

export function VenueManagement() {
  return hasRole(["STAFF"]) && !hasRole(["ADMIN", "OWNER"]) ? <CourtOperations /> : <OwnerVenueManagement />;
}

function OwnerVenueManagement() {
  const resource = useRemote(getOwnerVenues);
  const [search, setSearch] = useState("");
  const [editingVenue, setEditingVenue] = useState(null);
  const [isCreatingVenue, setIsCreatingVenue] = useState(false);

  const venues =
    resource.data?.filter((venue) =>
      `${venue.name} ${venue.address} ${venue.city} ${venue.ownerUsername || ""} ${venue.ownerName || ""}`
        .toLocaleLowerCase()
        .includes(search.toLocaleLowerCase())
    ) || [];

  return (
    <div className="space-y-6">
      <PageHeader title="Cơ sở & Sân" description="Dữ liệu thật từ hệ thống, giới hạn theo quyền sở hữu">
        <Button onClick={() => setIsCreatingVenue(true)} className="flex items-center gap-1.5">
          <Plus className="w-4 h-4" /> Thêm cơ sở
        </Button>
      </PageHeader>

      <Field
        label="Tìm cơ sở / chủ sở hữu"
        value={search}
        onChange={setSearch}
        placeholder="Tên cơ sở, địa chỉ hoặc tài khoản Owner"
      />

      {/* Modal popup: Thêm cơ sở */}
      <Modal
        isOpen={isCreatingVenue}
        onClose={() => setIsCreatingVenue(false)}
        title="Thêm cơ sở thể thao mới"
        maxWidth="max-w-2xl"
      >
        <VenueEditor
          key="new"
          initial={{}}
          onCancel={() => setIsCreatingVenue(false)}
          onSaved={() => {
            setIsCreatingVenue(false);
            resource.reload();
          }}
        />
      </Modal>

      {/* Modal popup: Sửa cơ sở */}
      <Modal
        isOpen={Boolean(editingVenue)}
        onClose={() => setEditingVenue(null)}
        title={editingVenue ? `Sửa cơ sở: ${editingVenue.name}` : "Sửa cơ sở"}
        maxWidth="max-w-2xl"
      >
        {editingVenue && (
          <VenueEditor
            key={editingVenue.id}
            initial={editingVenue}
            onCancel={() => setEditingVenue(null)}
            onSaved={() => {
              setEditingVenue(null);
              resource.reload();
            }}
          />
        )}
      </Modal>

      <RemoteState resource={resource} />

      <div className="grid gap-4 md:grid-cols-2 xl:grid-cols-3">
        {venues.map((venue) => (
          <Card key={venue.id}>
            <CardHeader>
              <CardTitle>
                <Link to={`/admin/venues/${venue.id}`}>{venue.name}</Link>
              </CardTitle>
            </CardHeader>
            <CardContent className="space-y-3">
              {venue.imageUrl && (
                <div className="h-36 w-full overflow-hidden rounded-md border bg-muted">
                  <img
                    src={venue.imageUrl}
                    alt={venue.name}
                    className="h-full w-full object-cover"
                    onError={(e) => {
                      e.currentTarget.style.display = "none";
                    }}
                  />
                </div>
              )}
              <p className="text-sm">
                {[venue.address, venue.ward, venue.district, venue.city].filter(Boolean).join(", ")}
              </p>
              <p className="text-xs text-muted-foreground">
                {venue.totalCourts} sân · {venue.isActive ? "Hoạt động" : "Ngừng hoạt động"}
                {" · "}
                {venue.ownerName || venue.ownerUsername || `Chủ sân số ${venue.ownerId}`}
              </p>
              <div className="flex gap-3">
                <Button
                  variant="outline"
                  onClick={() => setEditingVenue(venue)}
                  className="flex items-center gap-1.5"
                >
                  <Edit2 className="w-4 h-4" /> Sửa cơ sở
                </Button>
                <Link className="underline self-center text-sm" to={`/admin/venues/${venue.id}`}>
                  Quản lý sân
                </Link>
              </div>
            </CardContent>
          </Card>
        ))}
      </div>
      {resource.data && !venues.length && (
        <p className="text-muted-foreground text-sm">Không có cơ sở phù hợp.</p>
      )}
    </div>
  );
}

/**
 * Image upload field with direct local file upload & URL preview
 */
function ImageUploadField({ label = "Đường dẫn ảnh", value, onChange, folder = "venues", maxLength = 500 }) {
  const [uploading, setUploading] = useState(false);
  const [error, setError] = useState("");
  const [localPreview, setLocalPreview] = useState("");
  const fileInputRef = useRef(null);

  const displayImage = localPreview || value;

  const handleFileChange = async (event) => {
    const file = event.target.files?.[0];
    if (!file) return;

    if (!file.type.startsWith("image/")) {
      setError("Vui lòng chọn file hình ảnh hợp lệ (JPG, PNG, WEBP, SVG).");
      return;
    }

    if (file.size > 5 * 1024 * 1024) {
      setError("Dung lượng ảnh không được vượt quá 5MB.");
      return;
    }

    // Set immediate local preview
    const previewUrl = URL.createObjectURL(file);
    setLocalPreview(previewUrl);

    setUploading(true);
    setError("");
    try {
      const data = await uploadImage(file, folder);
      if (data?.url) {
        onChange(data.url);
        setLocalPreview("");
        showToast("Tải ảnh thành công!", "success");
      } else {
        throw new Error("Máy chủ không trả về đường dẫn ảnh.");
      }
    } catch (err) {
      const msg = err.message || apiError(err) || "Không thể tải ảnh lên.";
      setError(msg);
      showToast(msg, "error");
    } finally {
      setUploading(false);
      event.target.value = "";
    }
  };

  return (
    <div className="space-y-1.5 sm:col-span-2">
      <label className="text-sm font-medium">{label}</label>
      <div className="flex gap-2">
        <Input
          value={value || ""}
          onChange={(e) => {
            onChange(e.target.value);
            setLocalPreview("");
          }}
          maxLength={maxLength}
          placeholder="Dán đường dẫn ảnh hoặc bấm 'Tải ảnh từ máy'"
        />
        <input
          ref={fileInputRef}
          type="file"
          accept="image/*"
          className="hidden"
          onChange={handleFileChange}
        />
        <Button
          type="button"
          variant="outline"
          disabled={uploading}
          onClick={() => fileInputRef.current?.click()}
          className="shrink-0 flex items-center gap-1.5"
        >
          {uploading ? (
            <>
              <RefreshCw className="w-4 h-4 animate-spin" />
              <span>Đang tải...</span>
            </>
          ) : (
            <>
              <Upload className="w-4 h-4" />
              <span>Tải ảnh từ máy</span>
            </>
          )}
        </Button>
      </div>

      {error && (
        <p role="alert" className="text-xs text-destructive">
          {error}
        </p>
      )}

      {displayImage && (
        <div className="flex items-center gap-3 p-2 border rounded-md bg-muted/30">
          <img
            src={displayImage}
            alt="Xem trước ảnh"
            className="h-16 w-24 object-cover rounded border bg-background shrink-0"
            onError={(e) => {
              e.currentTarget.style.display = "none";
            }}
          />
          <div className="min-w-0 flex-1 space-y-1">
            <p className="text-xs text-muted-foreground truncate font-mono">
              {value || "Ảnh vừa chọn từ máy"}
            </p>
            <button
              type="button"
              onClick={() => {
                onChange("");
                setLocalPreview("");
              }}
              className="text-xs text-destructive hover:underline block"
            >
              Gỡ ảnh này
            </button>
          </div>
        </div>
      )}
    </div>
  );
}

/**
 * Cascading Address Selector for Province/City, District, Ward
 */
function VenueAddressSelector({ city, district, ward, onChange }) {
  const [provinces, setProvinces] = useState([]);
  const [loadingProvinces, setLoadingProvinces] = useState(false);
  const [addressError, setAddressError] = useState("");
  const [manualMode, setManualMode] = useState(false);

  useEffect(() => {
    let active = true;
    setLoadingProvinces(true);
    getVietnamProvinces()
      .then((data) => {
        if (active) {
          setProvinces(data || []);
          setAddressError("");
        }
      })
      .catch(() => {
        if (active) {
          setAddressError("Không thể tải danh sách địa chỉ. Bạn có thể chuyển sang nhập tay.");
        }
      })
      .finally(() => {
        if (active) setLoadingProvinces(false);
      });
    return () => {
      active = false;
    };
  }, []);

  const selectedProvince = provinces.find((p) => sameLocation(p.name, city));
  const districts = selectedProvince?.districts || [];
  const selectedDistrict = districts.find((item) => sameLocation(item.name, district));
  const {
    data: wards,
    loading: loadingWards,
    error: wardsError,
    retry: retryWards,
  } = useAddressData(getVietnamWards, manualMode ? null : (selectedDistrict?.code ?? null));

  const handleCityChange = (newCity) => {
    onChange("city", newCity);
    onChange("district", "");
    onChange("ward", "");
  };

  const handleDistrictChange = (value) => {
    onChange("district", value);
    onChange("ward", "");
  };

  if (manualMode) {
    return (
      <div className="sm:col-span-2 space-y-3 p-3 bg-muted/20 border rounded-lg">
        <div className="flex items-center justify-between">
          <span className="text-xs font-semibold text-muted-foreground uppercase flex items-center gap-1">
            <MapPin className="w-3.5 h-3.5" /> Địa chỉ hành chính (Nhập thủ công)
          </span>
          <button
            type="button"
            onClick={() => setManualMode(false)}
            className="text-xs text-primary hover:underline"
          >
            Chọn từ danh mục hành chính
          </button>
        </div>
        <div className="grid gap-3 sm:grid-cols-2">
          <Field
            label="Tỉnh / thành phố"
            value={city}
            onChange={(val) => onChange("city", val)}
            maxLength={100}
          />
          <Field
            label="Quận / huyện"
            value={district}
            onChange={(value) => onChange("district", value)}
            maxLength={100}
          />
          <Field
            label="Phường / xã"
            value={ward}
            onChange={(value) => onChange("ward", value)}
            maxLength={100}
          />
        </div>
      </div>
    );
  }

  return (
    <div className="sm:col-span-2 space-y-3 p-3 bg-muted/20 border rounded-lg">
      <div className="flex items-center justify-between">
        <span className="text-xs font-semibold text-muted-foreground uppercase flex items-center gap-1">
          <MapPin className="w-3.5 h-3.5" /> Chọn địa chỉ cơ sở
        </span>
        <button
          type="button"
          onClick={() => setManualMode(true)}
          className="text-xs text-muted-foreground hover:text-foreground hover:underline"
        >
          Nhập địa chỉ tùy ý
        </button>
      </div>

      <div className="grid gap-3 sm:grid-cols-2">
        {/* Tỉnh / Thành phố */}
        <label className="grid gap-1 text-sm font-medium">
          <span>Tỉnh / thành phố</span>
          <Select2
            className={selectClass}
            value={selectedProvince ? selectedProvince.name : city || ""}
            onChange={(e) => handleCityChange(e.target.value)}
            disabled={loadingProvinces}
          >
            <option value="">{loadingProvinces ? "Đang tải tỉnh/thành..." : "-- Chọn Tỉnh / TP --"}</option>
            {city && !selectedProvince && <option value={city}>{city} (hiện tại)</option>}
            {provinces.map((p) => (
              <option key={p.code} value={p.name}>
                {p.name}
              </option>
            ))}
          </Select2>
        </label>

        <label className="grid gap-1 text-sm font-medium">
          <span>Quận / huyện</span>
          <Select2
            className={selectClass}
            value={selectedDistrict?.name || district || ""}
            disabled={!selectedProvince}
            onChange={(event) => handleDistrictChange(event.target.value)}
          >
            <option value="">{selectedProvince ? "-- Chọn Quận / Huyện --" : "Chọn Tỉnh/TP trước"}</option>
            {district && !selectedDistrict && <option value={district}>{district} (hiện tại)</option>}
            {districts.map((item) => (
              <option key={item.code} value={item.name}>
                {item.name}
              </option>
            ))}
          </Select2>
        </label>

        {/* Phường / Xã */}
        <div className="grid gap-1 text-sm font-medium">
          <label htmlFor="venue-management-ward">Phường / xã</label>
          <WardSearch
            key={selectedDistrict?.code}
            wards={wards}
            disabled={!selectedDistrict}
            loading={loadingWards}
            error={wardsError}
            onSelect={(value) => onChange("ward", value)}
          />
          <Select2
            id="venue-management-ward"
            className={selectClass}
            value={ward || ""}
            onChange={(event) => onChange("ward", event.target.value)}
            disabled={!selectedDistrict || loadingWards || wardsError}
          >
            <option value="">
              {loadingWards
                ? "Đang tải phường/xã..."
                : !selectedDistrict
                  ? "Chọn Quận/Huyện trước"
                  : "-- Chọn Phường / Xã --"}
            </option>
            {ward && !wards.some((w) => w.name === ward) && <option value={ward}>{ward} (hiện tại)</option>}
            {wards.map((w) => (
              <option key={w.code} value={w.name}>
                {w.name}
              </option>
            ))}
          </Select2>
        </div>
      </div>

      {wardsError && (
        <p role="alert" className="text-xs text-destructive">
          {"Không tải được phường/xã. "}
          <button type="button" onClick={retryWards} className="underline">
            Thử lại
          </button>
        </p>
      )}
      {addressError && (
        <p className="text-xs text-destructive">
          {addressError}{" "}
          <button type="button" onClick={() => setManualMode(true)} className="underline ml-1">
            Nhập tay
          </button>
        </p>
      )}
    </div>
  );
}

function VenueEditor({ initial, onCancel, onSaved }) {
  const [form, setForm] = useState({
    name: "",
    address: "",
    ward: "",
    district: "",
    city: "",
    phoneNumber: "",
    imageUrl: "",
    description: "",
    ownerId: "",
    ...initial,
    isActive: initial.isActive ?? true,
    openTime: timeText(initial.openTime),
    closeTime: timeText(initial.closeTime),
  });
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");

  const change = (key, value) =>
    setForm((current) => {
      const next = { ...current, [key]: value };
      return venuePinAddressChanged(current, next) ? { ...next, latitude: null, longitude: null } : next;
    });

  const submit = async (event) => {
    event.preventDefault();
    setSaving(true);
    setError("");
    try {
      const payload = {
        ...form,
        ...venueCoordinatePayload(form),
        imageUrl: (form.imageUrl || "").trim() || getDefaultVenueImage(),
        ownerId: Number(form.ownerId || 0),
        openTime: form.openTime ? apiTime(form.openTime) : null,
        closeTime: form.closeTime ? apiTime(form.closeTime) : null,
      };
      if (initial.id) await updateVenue(initial.id, payload);
      else await createVenue(payload);

      showToast("Đã lưu cơ sở.", "success");
      onSaved();
    } catch (failure) {
      setError(apiError(failure));
    } finally {
      setSaving(false);
    }
  };

  return (
    <form onSubmit={submit}>
      <fieldset disabled={saving} className="grid gap-4 sm:grid-cols-2">
        <Field
          label="Tên cơ sở"
          value={form.name}
          onChange={(value) => change("name", value)}
          maxLength={200}
          required
          placeholder="VD: Sân Bóng SportHub Cầu Giấy"
        />
        <Field
          label="Số điện thoại liên hệ"
          value={form.phoneNumber}
          onChange={(value) => change("phoneNumber", value)}
          maxLength={20}
          placeholder="VD: 0987654321"
        />

        {/* Cascading Vietnam Address Selector */}
        <VenueAddressSelector city={form.city} district={form.district} ward={form.ward} onChange={change} />

        {/* Detailed Street Address */}
        <div className="sm:col-span-2">
          <Field
            label="Số nhà, tên đường"
            value={form.address}
            onChange={(value) => change("address", value)}
            maxLength={255}
            required
            placeholder="VD: 123 Đường Cầu Giấy"
          />
          <VenueLocationPanel
            latitude={form.latitude}
            longitude={form.longitude}
            address={form}
            disabled={saving}
            onChange={(coordinates) => setForm((current) => ({ ...current, ...coordinates }))}
          />
        </div>

        {/* Image upload field */}
        <ImageUploadField
          label="Đường dẫn ảnh cơ sở"
          value={form.imageUrl}
          onChange={(value) => change("imageUrl", value)}
          folder="venues"
          maxLength={500}
        />

        <Field
          label="Giờ mở cửa (HH:mm)"
          value={form.openTime}
          onChange={(value) => change("openTime", value)}
          pattern="([01][0-9]|2[0-3]):[0-5][0-9]"
          placeholder="06:00"
        />
        <Field
          label="Giờ đóng cửa (HH:mm)"
          value={form.closeTime}
          onChange={(value) => change("closeTime", value)}
          pattern="(([01][0-9]|2[0-3]):[0-5][0-9]|24:00)"
          placeholder="23:00"
        />

        <div className="sm:col-span-2">
          <Field
            label="Mô tả cơ sở"
            value={form.description}
            onChange={(value) => change("description", value)}
            maxLength={4000}
            placeholder="Mô tả cơ sở vật chất, tiện ích, bãi xe..."
          />
        </div>

        {/* Owner account picker for Admin when creating */}
        {!initial.id && hasRole(["ADMIN"]) && (
          <PeoplePicker
            role="OWNER"
            value={form.ownerId}
            onChange={(value) => change("ownerId", value)}
            label="Tài khoản OWNER sở hữu cơ sở"
          />
        )}

        {/* Display owner when editing */}
        {initial.id && (
          <div className="sm:col-span-2 p-3 bg-muted/20 border rounded-lg text-sm flex items-center justify-between">
            <div>
              <span className="text-muted-foreground">Chủ sở hữu cơ sở: </span>
              <span className="font-semibold text-foreground">
                {initial.ownerName || initial.ownerUsername || `Mã tài khoản ${initial.ownerId}`}
              </span>
              {initial.ownerUsername && (
                <span className="text-muted-foreground font-mono ml-1.5">(@{initial.ownerUsername})</span>
              )}
            </div>
            <label className="flex gap-2 items-center text-sm font-medium cursor-pointer">
              <input
                type="checkbox"
                checked={form.isActive}
                onChange={(event) => change("isActive", event.target.checked)}
                className="h-4 w-4 rounded border-gray-300"
              />
              Đang hoạt động
            </label>
          </div>
        )}

        {error && (
          <p role="alert" className="text-destructive sm:col-span-2 text-sm">
            {error}
          </p>
        )}

        <div className="flex justify-end gap-3 sm:col-span-2 pt-4 border-t mt-2">
          <Button type="button" variant="outline" onClick={onCancel}>
            Hủy
          </Button>
          <Button type="submit">
            {saving ? "Đang lưu..." : initial.id ? "Cập nhật cơ sở" : "Tạo mới cơ sở"}
          </Button>
        </div>
      </fieldset>
    </form>
  );
}

export function ManagedVenueDetail() {
  const { id } = useParams();
  return hasRole(["STAFF"]) && !hasRole(["ADMIN", "OWNER"]) ? (
    <CourtOperations initialVenueId={id} />
  ) : (
    <OwnerVenueDetail />
  );
}

function OwnerVenueDetail() {
  const { id } = useParams();
  const resource = useRemote(() => Promise.all([getOwnerVenues(), getOwnerCourts(id), getSports()]), [id]);
  if (!resource.data) return <RemoteState resource={resource} />;
  const venue = resource.data[0].find((item) => item.id === Number(id));
  if (!venue)
    return (
      <p>
        Không tìm thấy cơ sở trong phạm vi quản lý. <Link to="/admin/venues">Quay lại</Link>
      </p>
    );
  return (
    <ManagedCourts
      key={id}
      venue={venue}
      courts={resource.data[1]}
      sports={resource.data[2]}
      reload={resource.reload}
    />
  );
}

function ManagedCourts({ venue, courts, sports, reload }) {
  const [editingCourt, setEditingCourt] = useState(null);
  const [isAddingCourt, setIsAddingCourt] = useState(false);
  const [courtSaving, setCourtSaving] = useState(false);
  const [selectedCourt, setSelectedCourt] = useState("");
  const [search, setSearch] = useState("");
  const [status, setStatus] = useState("");
  const [sportId, setSportId] = useState("");

  const visible = courts.filter(
    (court) =>
      court.name.toLocaleLowerCase().includes(search.toLocaleLowerCase()) &&
      (!status || court.status === status) &&
      (!sportId || court.sportId === Number(sportId))
  );

  const selectedCourtData = courts.find((c) => c.id === Number(selectedCourt));

  return (
    <div className="space-y-6">
      <Link className="underline text-sm" to="/admin/venues">
        Quay lại cơ sở
      </Link>
      <PageHeader
        title={venue.name}
        description={[venue.address, venue.ward, venue.district, venue.city].filter(Boolean).join(", ")}
      >
        <Button
          disabled={!venue.isActive}
          onClick={() => setIsAddingCourt(true)}
          className="flex items-center gap-1.5"
        >
          <Plus className="w-4 h-4" /> Thêm sân
        </Button>
      </PageHeader>

      <div className="grid gap-3 sm:grid-cols-2">
        <Field label="Tìm sân" value={search} onChange={setSearch} />
        <label className="grid gap-1.5 text-sm font-medium">
          Trạng thái
          <Select2 className={selectClass} value={status} onChange={(event) => setStatus(event.target.value)}>
            <option value="">Tất cả</option>
            {courtStatusOptions.map((option) => (
              <option key={option.value} value={option.value}>
                {option.label}
              </option>
            ))}
          </Select2>
        </label>
      </div>

      <label className="grid gap-1 text-sm font-medium">
        Lọc môn thể thao
        <Select2 className={selectClass} value={sportId} onChange={(event) => setSportId(event.target.value)}>
          <option value="">Tất cả</option>
          {sports.map((sport) => (
            <option key={sport.id} value={sport.id}>
              {sport.name}
            </option>
          ))}
        </Select2>
      </label>

      {/* Modal popup: Thêm sân */}
      <Modal
        isOpen={isAddingCourt}
        busy={courtSaving}
        onClose={() => setIsAddingCourt(false)}
        title={`Thêm sân mới vào ${venue.name}`}
        maxWidth="max-w-2xl"
      >
        <CourtEditor
          key="new"
          initial={{}}
          onSavingChange={setCourtSaving}
          venueId={venue.id}
          sports={sports}
          onCancel={() => setIsAddingCourt(false)}
          onSaved={() => {
            setIsAddingCourt(false);
            reload();
          }}
        />
      </Modal>

      {/* Modal popup: Sửa sân */}
      <Modal
        isOpen={Boolean(editingCourt)}
        busy={courtSaving}
        onClose={() => setEditingCourt(null)}
        title={editingCourt ? `Sửa thông tin sân: ${editingCourt.name}` : "Sửa sân"}
        maxWidth="max-w-2xl"
      >
        {editingCourt && (
          <CourtEditor
            key={editingCourt.id}
            initial={editingCourt}
            onSavingChange={setCourtSaving}
            venueId={venue.id}
            sports={sports}
            onCancel={() => setEditingCourt(null)}
            onSaved={() => {
              setEditingCourt(null);
              reload();
            }}
          />
        )}
      </Modal>

      {/* Modal popup: Lịch & Bảng giá */}
      <Modal
        isOpen={Boolean(selectedCourt)}
        onClose={() => setSelectedCourt("")}
        title={selectedCourtData ? `Lịch & Bảng giá — Sân: ${selectedCourtData.name}` : "Lịch & Bảng giá"}
        maxWidth="max-w-4xl"
      >
        {selectedCourt && <CourtConfiguration key={selectedCourt} courtId={Number(selectedCourt)} />}
      </Modal>

      <div className="grid gap-4 md:grid-cols-2">
        {visible.map((court) => (
          <Card key={court.id}>
            <CardHeader>
              <CardTitle>{court.name}</CardTitle>
            </CardHeader>
            <CardContent className="space-y-3">
              {court.imageUrl && (
                <div className="h-32 w-full overflow-hidden rounded-md border bg-muted">
                  <img
                    src={court.imageUrl}
                    alt={court.name}
                    className="h-full w-full object-cover"
                    onError={(e) => {
                      e.currentTarget.style.display = "none";
                    }}
                  />
                </div>
              )}
              <p className="text-sm">
                {sports.find((sport) => sport.id === court.sportId)?.name}
                {" · "}
                {court.courtType || "Chưa có loại sân"} · {court.capacity ?? "—"} người · {court.status}
              </p>
              <div className="flex flex-wrap gap-2">
                <Button
                  variant="outline"
                  onClick={() => setEditingCourt(court)}
                  className="flex items-center gap-1.5"
                >
                  <Edit2 className="w-4 h-4" /> Sửa sân
                </Button>
                <Button
                  onClick={() => setSelectedCourt(String(court.id))}
                  className="flex items-center gap-1.5"
                >
                  <CalendarDays className="w-4 h-4" /> Lịch & bảng giá
                </Button>
              </div>
            </CardContent>
          </Card>
        ))}
      </div>
      {!visible.length && <p className="text-muted-foreground text-sm">Chưa có sân phù hợp.</p>}

      <VenueStaffManager venue={venue} />
      <CourtOperations initialVenueId={venue.id} />
    </div>
  );
}

function CourtEditor({ initial, venueId, sports, onCancel, onSaved, onSavingChange }) {
  const [form, setForm] = useState({
    name: "",
    courtType: "",
    capacity: "",
    openPlayEnabled: true,
    openPlayMaxCapacity: 100,
    openPlayCloseBeforeMinutes: 0,
    imageUrl: "",
    description: "",
    ...initial,
    sportId: initial.sportId || "",
    status: editableCourtStatus(initial.status),
  });
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");
  const saveLock = useRef(false);

  const change = (key, value) => setForm((current) => ({ ...current, [key]: value }));

  const submit = async (event) => {
    event.preventDefault();
    if (saveLock.current) return;
    saveLock.current = true;
    setSaving(true);
    onSavingChange?.(true);
    setError("");
    try {
      const payload = {
        ...form,
        imageUrl: (form.imageUrl || "").trim() || getDefaultCourtImage(),
        venueId,
        sportId: Number(form.sportId),
        capacity: form.capacity ? Number(form.capacity) : null,
        openPlayMaxCapacity: Number(form.openPlayMaxCapacity),
        openPlayCloseBeforeMinutes: Number(form.openPlayCloseBeforeMinutes),
        status: editableCourtStatus(form.status),
      };
      if (initial.id) await updateCourt(initial.id, payload);
      else await createCourt(payload);

      showToast("Đã lưu sân.", "success");
      onSaved();
    } catch (failure) {
      setError(apiError(failure));
    } finally {
      saveLock.current = false;
      setSaving(false);
      onSavingChange?.(false);
    }
  };

  return (
    <form onSubmit={submit}>
      <fieldset disabled={saving} className="grid gap-4 sm:grid-cols-2">
        <Field
          label="Tên sân"
          value={form.name}
          onChange={(value) => change("name", value)}
          maxLength="150"
          required
          placeholder="VD: Sân số 1 (Trong nhà)"
        />
        <label className="grid gap-1.5 text-sm font-medium">
          Môn thể thao
          <Select2
            className={selectClass}
            required
            value={form.sportId}
            onChange={(event) => change("sportId", event.target.value)}
          >
            <option value="">Chọn môn</option>
            {initial?.sportId && !sports.some((sport) => sport.id === initial.sportId) && (
              <option value={initial.sportId}>Môn #{initial.sportId} (ngừng hoạt động)</option>
            )}
            {sports
              .filter((sport) => sport.status === "ACTIVE" || sport.id === initial?.sportId)
              .map((sport) => (
                <option key={sport.id} value={sport.id}>
                  {sport.name}
                </option>
              ))}
          </Select2>
        </label>
        <Field
          label="Loại sân"
          value={form.courtType}
          onChange={(value) => change("courtType", value)}
          maxLength="100"
          placeholder="VD: Sân cỏ nhân tạo, Sân đất nện"
        />
        <Field
          label="Sức chứa"
          type="number"
          min="1"
          max="10000"
          value={form.capacity}
          onChange={(value) => change("capacity", value)}
          placeholder="VD: 10"
        />

        <fieldset className="grid gap-3 rounded-lg border border-border p-3 sm:col-span-2 sm:grid-cols-2">
          <legend className="px-1 text-sm font-semibold">Open Play · Tìm thêm người</legend>
          <label className="flex items-center gap-2 text-sm sm:col-span-2">
            <input
              type="checkbox"
              checked={form.openPlayEnabled}
              onChange={(event) => change("openPlayEnabled", event.target.checked)}
            />
            {" Cho phép mở kèo mới"}
          </label>
          <Field
            label="Sức chứa Open Play"
            type="number"
            min={2}
            max={100}
            required
            value={form.openPlayMaxCapacity}
            onChange={(value) => change("openPlayMaxCapacity", value)}
          />
          <Field
            label="Đóng đăng ký trước giờ chơi (phút)"
            type="number"
            min={0}
            max={10080}
            required
            value={form.openPlayCloseBeforeMinutes}
            onChange={(value) => change("openPlayCloseBeforeMinutes", value)}
          />
        </fieldset>

        {/* Image upload field for Court */}
        <ImageUploadField
          label="Đường dẫn ảnh sân"
          value={form.imageUrl}
          onChange={(value) => change("imageUrl", value)}
          folder="courts"
          maxLength={500}
        />

        <div className="sm:col-span-2">
          <Field
            label="Mô tả sân"
            value={form.description}
            onChange={(value) => change("description", value)}
            placeholder="Mô tả đặc điểm sân, kích thước..."
          />
        </div>

        <label className="grid gap-1.5 text-sm font-medium">
          Trạng thái
          <Select2
            className={selectClass}
            value={form.status}
            onChange={(event) => change("status", event.target.value)}
          >
            {courtStatusOptions.map((option) => (
              <option key={option.value} value={option.value}>
                {option.label}
              </option>
            ))}
          </Select2>
        </label>

        {error && (
          <p role="alert" className="text-destructive sm:col-span-2 text-sm">
            {error}
          </p>
        )}

        <div className="flex justify-end gap-3 sm:col-span-2 pt-4 border-t mt-2">
          <Button type="button" variant="outline" onClick={onCancel}>
            Hủy
          </Button>
          <Button type="submit">
            {saving ? "Đang lưu..." : initial.id ? "Lưu thay đổi" : "Tạo mới sân"}
          </Button>
        </div>
      </fieldset>
    </form>
  );
}
