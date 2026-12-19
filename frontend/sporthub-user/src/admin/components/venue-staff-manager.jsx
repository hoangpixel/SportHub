import { Select2 } from '@/components/ui/select2';
import { OwnerOperationsProvider, useOwnerOperations } from '@/components/shared/owner-operations';
import { getAuthClaims, hasPermission, hasRole } from '@/services/authz';
import SweetNotice from '@/components/shared/sweet-notice';
import CrudFormDialog from '@/components/shared/crud-form-dialog';
import { useCallback, useEffect, useRef, useState } from 'react';
import { Check, RefreshCw, Search, UserCheck } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import {
  apiError,
  findVenuePeople,
  getVenueStaff,
  assignVenueStaff,
  revokeVenueStaff,
} from '@/services/venueService';
import { showToast } from '@/services/toast';
import './venue-staff-manager.css';

function filterVenueStaff(people, keyword, status) {
  const search = keyword.trim().toLocaleLowerCase("vi");
  return people.filter(
    (person) =>
      `${person.username} ${person.fullName || ""}`.toLocaleLowerCase("vi").includes(search) &&
      (!status || String(person.isActive) === status)
  );
}

function operationsError(error) {
  if (error.response?.status === 401) return "Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.";
  if (error.response?.status === 403)
    return error.response.data?.message || "Bạn chưa có quyền thực hiện thao tác này tại cơ sở.";
  if (error.response?.status === 404) return "Không tìm thấy cơ sở, nhân viên hoặc phân công.";
  return apiError(error);
}

function useDebounced(value) {
  const [debounced, setDebounced] = useState(value);
  useEffect(() => {
    const timer = setTimeout(() => setDebounced(value.trim()), 250);
    return () => clearTimeout(timer);
  }, [value]);
  return debounced;
}

function useResource(load) {
  const [revision, setRevision] = useState(0);
  const [resource, setResource] = useState({ data: [], loading: true, error: "" });
  const reload = useCallback(() => setRevision((value) => value + 1), []);
  useEffect(() => {
    const controller = new AbortController();
    setResource({ data: [], loading: true, error: "" });
    load(controller.signal)
      .then((data) => {
        if (!Array.isArray(data)) throw new Error("Invalid API list");
        if (!controller.signal.aborted) setResource({ data, loading: false, error: "" });
      })
      .catch((failure) => {
        if (!controller.signal.aborted)
          setResource({ data: [], loading: false, error: operationsError(failure) });
      });
    return () => controller.abort();
  }, [load, revision]);
  return { ...resource, reload };
}

function useMutation() {
  const active = useRef(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [message, setMessage] = useState("");
  useEffect(() => () => active.current?.abort(), []);
  const run = async (action, onSuccess, successMessage) => {
    if (active.current) return;
    const controller = new AbortController();
    active.current = controller;
    setBusy(true);
    setError("");
    setMessage("");
    try {
      await action(controller.signal);
      if (!controller.signal.aborted) {
        onSuccess();
        setMessage(successMessage);
      }
    } catch (failure) {
      if (!controller.signal.aborted) setError(operationsError(failure));
    } finally {
      active.current = null;
      if (!controller.signal.aborted) setBusy(false);
    }
  };
  return { busy, error, message, run };
}

function RemoteState({ resource, label }) {
  if (resource.loading)
    return (
      <p role="status" className="venue-operations-notice">
        Đang tải {label}...
      </p>
    );
  if (resource.error)
    return (
      <SweetNotice>
        {resource.error}{" "}
        <button type="button" className="underline" onClick={resource.reload}>
          Thử lại
        </button>
      </SweetNotice>
    );
  return null;
}

function PeoplePicker({ venueId, selected, onSelect, disabled }) {
  const [keyword, setKeyword] = useState("");
  const debounced = useDebounced(keyword);
  const load = useCallback(
    (signal) => findVenuePeople("STAFF", debounced, signal, venueId),
    [debounced, venueId]
  );
  const people = useResource(load);
  return (
    <div className="venue-people-picker">
      <label className="grid min-w-0 gap-2 text-sm font-medium">
        Tìm nhân viên
        <span className="relative block">
          <Search
            aria-hidden="true"
            className="pointer-events-none absolute left-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground"
          />
          <Input
            className="h-11 w-full rounded-xl bg-background pl-10 text-sm font-normal"
            value={keyword}
            onChange={(event) => setKeyword(event.target.value)}
            placeholder="Nhập tên hiển thị hoặc tên đăng nhập..."
            disabled={disabled}
          />
        </span>
      </label>
      <RemoteState resource={people} label="tài khoản nhân viên" />
      {!people.loading && !people.error && people.data.length > 0 && (
        <fieldset disabled={disabled} className="min-w-0 space-y-2">
          <legend className="mb-2 text-sm font-medium">
            {"Chọn nhân viên "}
            <span className="ml-1 text-xs font-normal text-muted-foreground">({people.data.length})</span>
          </legend>
          <div className="max-h-64 space-y-2 overflow-y-auto p-1">
            {people.data.map((person) => {
              const checked = String(selected?.id) === String(person.id);
              const name = person.fullName || person.username;
              return (
                <label
                  key={person.id}
                  className={`relative flex cursor-pointer items-center gap-3 rounded-xl border p-3 transition-colors focus-within:ring-2 focus-within:ring-ring focus-within:ring-offset-2 ${checked ? "border-primary bg-primary/5" : "border-border bg-background hover:border-primary/40 hover:bg-accent"} ${disabled ? "pointer-events-none opacity-50" : ""}`}
                >
                  <input
                    type="radio"
                    name="assignedStaff"
                    value={person.id}
                    checked={checked}
                    onChange={() => onSelect(person)}
                    className="sr-only"
                  />
                  <span
                    aria-hidden="true"
                    className={`flex size-10 shrink-0 items-center justify-center rounded-full text-sm font-semibold ${checked ? "bg-primary text-primary-foreground" : "bg-muted text-muted-foreground"}`}
                  >
                    {name.trim().slice(0, 1).toUpperCase()}
                  </span>
                  <span className="min-w-0 flex-1">
                    <span className="block truncate text-sm font-semibold">{name}</span>
                    <span className="block truncate text-xs text-muted-foreground">
                      @{person.username} · ID: {person.id}
                    </span>
                  </span>
                  <span
                    aria-hidden="true"
                    className={`flex size-5 shrink-0 items-center justify-center rounded-full border ${checked ? "border-primary bg-primary text-primary-foreground" : "border-input"}`}
                  >
                    {checked && <Check className="size-3.5" />}
                  </span>
                </label>
              );
            })}
          </div>
        </fieldset>
      )}
      {!people.loading && !people.error && !people.data.length && (
        <p className="venue-operations-notice" role="status">
          Không có nhân viên đang có hợp đồng hiệu lực với chủ cơ sở này.
        </p>
      )}
      {selected && (
        <div className="flex items-center justify-between gap-3 rounded-xl border border-primary/20 bg-primary/5 px-3 py-2 text-sm">
          <span className="min-w-0 truncate">
            Đã chọn: <strong>{selected.fullName || selected.username}</strong>
          </span>
          <Button type="button" variant="ghost" size="sm" disabled={disabled} onClick={() => onSelect(null)}>
            Bỏ chọn
          </Button>
        </div>
      )}
    </div>
  );
}

export function VenueStaffManager({ venue }) {
  return (
    <OwnerOperationsProvider>
      <StaffManager venue={venue} />
    </OwnerOperationsProvider>
  );
}

function StaffManager({ venue }) {
  const { allowed } = useOwnerOperations();
  const venueId = venue.id;
  const venueActive = String(venue.status).toUpperCase() === "ACTIVE" || venue.isActive === true;
  const canManage =
    allowed &&
    hasPermission("UPDATE_OWN_VENUE") &&
    (hasRole(["ADMIN"]) || (hasRole(["OWNER"]) && Number(venue.ownerId) === Number(getAuthClaims().userId)));
  if (!canManage)
    return (
      <div className="venue-detail-panel venue-operations-panel">
        <p role="status">
          Bạn chưa được cấp quyền quản lý phân công nhân viên tại cơ sở này. Nếu cần hỗ trợ, hãy liên hệ chủ
          cơ sở hoặc quản trị viên.
        </p>
      </div>
    );
  return <StaffAssignments key={venueId} venueId={venueId} venueActive={venueActive} />;
}

function StaffAssignments({ venueId, venueActive }) {
  const load = useCallback((signal) => getVenueStaff(venueId, signal), [venueId]);
  const staff = useResource(load);
  const mutation = useMutation();
  const [selected, setSelected] = useState(null);
  const [keyword, setKeyword] = useState("");
  const [status, setStatus] = useState("");
  const visible = filterVenueStaff(staff.data, keyword, status);
  const update = (userId, revoke = false) =>
    mutation.run(
      (signal) => (revoke ? revokeVenueStaff : assignVenueStaff)(venueId, userId, signal),
      () => {
        setSelected(null);
        staff.reload();
        if (!revoke) showToast("Phân công nhân viên thành công");
      },
      revoke ? "Đã thu hồi phân công nhân viên." : "Đã phân công nhân viên."
    );

  return (
    <div className="venue-detail-panel venue-operations-panel">
      <div className="venue-section-heading">
        <div>
          <h2>
            <UserCheck size={17} />
            Phân công nhân viên vận hành cơ sở (Staff)
          </h2>
          <p>Chủ sân phân công nhân viên phụ trách đổi trạng thái sân và tiếp đón khách tại cơ sở.</p>
        </div>
        <Button
          type="button"
          variant="outline"
          size="sm"
          disabled={mutation.busy || staff.loading}
          onClick={staff.reload}
        >
          <RefreshCw size={14} />
          Làm mới
        </Button>
      </div>
      <CrudFormDialog
        title="Phân công nhân viên"
        busy={mutation.busy}
        error={mutation.error}
        onSubmit={(event) => {
          event.preventDefault();
          if (selected && venueActive) update(selected.id);
        }}
      >
        <fieldset disabled={mutation.busy || !venueActive} className="venue-staff-assignment-form">
          <PeoplePicker
            venueId={venueId}
            selected={selected}
            onSelect={setSelected}
            disabled={mutation.busy || !venueActive}
          />
          <Button
            type="submit"
            className="bg-primary text-primary-foreground hover:bg-primary/80"
            disabled={!selected || mutation.busy || !venueActive}
          >
            <UserCheck size={15} />
            {mutation.busy ? "Đang lưu..." : "Phân công nhân viên"}
          </Button>
        </fieldset>
      </CrudFormDialog>
      {!venueActive && (
        <p role="status" className="venue-operations-notice">
          Cơ sở đã ngừng hoạt động, không thể phân công mới. Bạn vẫn có thể thu hồi phân công hiện có.
        </p>
      )}
      {mutation.error && <SweetNotice>{mutation.error}</SweetNotice>}
      {mutation.message && (
        <p role="status" className="venue-operations-success">
          {mutation.message}
        </p>
      )}
      <div className="venue-operations-filters">
        <label>
          Tìm nhân viên đã phân công
          <input
            placeholder="Tìm theo tên, username..."
            value={keyword}
            onChange={(event) => setKeyword(event.target.value)}
          />
        </label>
        <label>
          Trạng thái phân công
          <Select2 value={status} onChange={(event) => setStatus(event.target.value)}>
            <option value="">Tất cả</option>
            <option value="true">Đang phụ trách</option>
            <option value="false">Đã thu hồi</option>
          </Select2>
        </label>
      </div>
      <RemoteState resource={staff} label="nhân viên đã phân công" />
      {!staff.loading && !staff.error && (
        <div className="venue-staff-list">
          {visible.map((person) => (
            <div key={person.userId} className="venue-staff-row">
              <div>
                <strong>
                  {person.fullName || person.username} (@{person.username})
                </strong>
                <p>
                  {!person.isActive
                    ? "Đã thu hồi quyền"
                    : person.canOperate
                      ? "Đang có quyền vận hành cơ sở"
                      : "Chưa có quyền vận hành. Kiểm tra hợp đồng và kỳ phí nền tảng."}
                </p>
              </div>
              <div className="flex flex-wrap gap-2">
                {!person.canOperate && (
                  <Button
                    type="button"
                    size="sm"
                    disabled={mutation.busy || !venueActive}
                    onClick={() => update(person.userId, false)}
                  >
                    Phân công theo hợp đồng hiện tại
                  </Button>
                )}
                {person.isActive && (
                  <Button
                    type="button"
                    size="sm"
                    variant="outline"
                    disabled={mutation.busy}
                    onClick={() => update(person.userId, true)}
                  >
                    Thu hồi quyền
                  </Button>
                )}
              </div>
            </div>
          ))}
        </div>
      )}
      {!staff.loading && !staff.error && !visible.length && (
        <p role="status" className="venue-operations-empty">
          {staff.data.length
            ? "Không có nhân viên phù hợp bộ lọc."
            : "Cơ sở này hiện chưa có nhân viên nào được phân công."}
        </p>
      )}
    </div>
  );
}
