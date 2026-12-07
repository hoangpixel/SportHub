import { Select2 } from '@/components/ui/select2';
import { useEffect, useRef, useState } from 'react';
import Swal from 'sweetalert2';
import { hasPermission } from '@/services/authz';
import * as api from '@/services/accessControlService';
import {
  permissionGroups,
  permissionModule,
  sensitivePermission,
  sameAssignments,
  saveRolePermissions,
} from '@/services/access-control-ui';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { ShieldCheck, Search, LoaderCircle } from 'lucide-react';

export function PermissionList({ groups, selected, onToggle, disabled }) {
  return (
    <div className="space-y-4">
      {groups.map((group) => (
        <fieldset key={group.label} className="rounded-xl border" disabled={disabled}>
          <legend className="mx-3 px-2 text-sm font-semibold">
            {group.label} · {group.items.length}
          </legend>
          <div className="divide-y">
            {group.items.map((p) => (
              <label
                key={p.name}
                className="flex cursor-pointer items-start gap-3 p-4 has-disabled:cursor-default"
              >
                <input
                  type="checkbox"
                  className="mt-1 size-4 shrink-0 accent-primary focus-visible:outline-2 focus-visible:outline-ring"
                  checked={selected.includes(p.name)}
                  onChange={() => onToggle(p.name)}
                  disabled={disabled}
                />
                <span className="min-w-0 space-y-1">
                  <span className="block break-words text-sm font-semibold [overflow-wrap:anywhere]">
                    {p.name}
                  </span>
                  <span className="block text-xs leading-relaxed text-muted-foreground">
                    {p.description || "Quyền do hệ thống cung cấp."}
                  </span>
                  {sensitivePermission(p.name) && (
                    <span className="block text-xs font-medium text-foreground">Thay đổi cần xác nhận</span>
                  )}
                </span>
              </label>
            ))}
          </div>
        </fieldset>
      ))}
      {!groups.length && (
        <p role="status" className="rounded-xl border p-5 text-sm text-muted-foreground">
          Không có quyền phù hợp bộ lọc.
        </p>
      )}
    </div>
  );
}
export default function PermissionsPage() {
  const canEdit = hasPermission("MANAGE_ROLE_PERMISSIONS");
  const [roles, setRoles] = useState([]),
    [permissions, setPermissions] = useState([]),
    [roleId, setRoleId] = useState(null),
    [selected, setSelected] = useState([]);
  const [query, setQuery] = useState(""),
    [module, setModule] = useState(""),
    [loading, setLoading] = useState(true),
    [saving, setSaving] = useState(false),
    [error, setError] = useState(""),
    [message, setMessage] = useState(""),
    [reload, setReload] = useState(0),
    [denied, setDenied] = useState(false);
  const lock = useRef(false);
  const role = roles.find((r) => r.id === roleId),
    dirty = !!role && !sameAssignments(role.permissions, selected);
  useEffect(() => {
    let active = true;
    setLoading(true);
    setError("");
    setRoles([]);
    setPermissions([]);
    setSelected([]);
    Promise.all([api.getRoles(), api.getPermissions()])
      .then(
        ([r, p]) => {
          if (!active) return;
          if (!Array.isArray(r.data) || !Array.isArray(p.data))
            throw new Error("Danh mục phân quyền chưa hợp lệ.");
          setRoles(r.data);
          setPermissions(p.data);
          setRoleId(r.data[0]?.id ?? null);
          setSelected(r.data[0]?.permissions ?? []);
          setDenied(false);
        },
        (e) => {
          if (active) {
            setError(e.response?.data?.message || "Không thể tải dữ liệu phân quyền.");
            if ([401, 403].includes(e.response?.status)) setDenied(true);
          }
        }
      )
      .catch((e) => {
        if (active) setError(e.message);
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
    };
  }, [reload]);
  function selectRole(next) {
    if (lock.current) return;
    setRoleId(next.id);
    setSelected([...(next.permissions ?? [])]);
    setError("");
    setMessage("");
  }
  async function save() {
    if (lock.current || !canEdit || !dirty || !role || denied) return;
    lock.current = true;
    setSaving(true);
    setError("");
    setMessage("");
    const original = role,
      desired = [...selected],
      before = role.permissions ?? [];
    try {
      const changed = [...new Set([...before, ...desired])].filter(
        (p) => before.includes(p) !== desired.includes(p)
      );
      if (changed.some(sensitivePermission)) {
        const answer = await Swal.fire({
          icon: "warning",
          title: "Xác nhận thay đổi quyền nhạy cảm",
          text: `Vai trò ${role.name}. Cấp: ${desired.filter((p) => !before.includes(p)).join(", ") || "không"}. Thu hồi: ${before.filter((p) => !desired.includes(p)).join(", ") || "không"}. Thay đổi tác động tới các tài khoản giữ vai trò này.`,
          showCancelButton: true,
          confirmButtonText: "Xác nhận lưu",
          cancelButtonText: "Hủy",
        });
        if (!answer.isConfirmed) return;
      }
      const result = await saveRolePermissions(api, original.id, before, desired);
      const verified = await api.getRoleById(original.id);
      setRoles((current) => current.map((r) => (r.id === verified.data.id ? verified.data : r)));
      setSelected([...(verified.data.permissions ?? result.data.permissions ?? [])]);
      setMessage(
        "Đã cập nhật quyền. Tài khoản bị thay đổi quyền cần đăng xuất và đăng nhập lại để nhận JWT mới."
      );
    } catch (e) {
      setError(e.response?.data?.message || e.message || "Không thể cập nhật quyền.");
      if ([401, 403].includes(e.response?.status)) {
        setDenied(true);
        setRoles([]);
        setPermissions([]);
        setSelected([]);
        setRoleId(null);
      }
    } finally {
      lock.current = false;
      setSaving(false);
    }
  }
  if (loading)
    return (
      <p role="status" className="p-6 text-muted-foreground">
        Đang tải danh mục vai trò và quyền…
      </p>
    );
  return (
    <div className="space-y-6">
      <header className="subpage-heading-accent">
        <p className="flex items-center gap-2 text-sm font-semibold text-primary">
          <ShieldCheck size={18} aria-hidden="true" />
          Quản trị truy cập
        </p>
        <h1 className="mt-2 text-3xl font-bold">Vai trò & quyền hạn</h1>
        <p className="mt-2 text-sm text-muted-foreground">
          Quyền lấy đầy đủ từ backend. ADMIN được cấp đầy đủ quyền mặc định, bao gồm quyền chốt mùa.
        </p>
      </header>
      {error && (
        <div role="alert" className="space-y-3 rounded-xl border border-destructive/30 p-4">
          <p>{error}</p>
          <Button variant="outline" disabled={saving} onClick={() => setReload((n) => n + 1)}>
            Tải lại danh mục
          </Button>
        </div>
      )}
      {message && (
        <p role="status" className="rounded-xl border bg-primary/5 p-4 text-sm">
          {message}
        </p>
      )}
      {!denied && (
        <div className="grid items-start gap-5 xl:grid-cols-[240px_minmax(0,1fr)]">
          <Card>
            <CardContent className="space-y-3">
              <h2 className="font-semibold">Vai trò · {roles.length}</h2>
              {roles.map((r) => (
                <Button
                  key={r.id}
                  variant={r.id === roleId ? "default" : "outline"}
                  disabled={saving}
                  aria-pressed={r.id === roleId}
                  className="h-auto w-full justify-start whitespace-normal break-words p-3 text-left"
                  onClick={() => selectRole(r)}
                >
                  {r.name}
                </Button>
              ))}
              {!roles.length && <p role="status">Chưa có vai trò.</p>}
            </CardContent>
          </Card>
          <Card>
            <CardContent className="space-y-5">
              <div>
                <h2 className="text-lg font-semibold">Quyền của {role?.name ?? "vai trò"}</h2>
                <p className="mt-1 text-xs text-muted-foreground">
                  {selected.length} quyền được gán · {permissions.length} quyền trong danh mục. Không tự bổ
                  sung quyền cho vai trò của chính mình; backend kiểm tra quyền hiện tại.
                </p>
              </div>
              <div className="grid gap-3 sm:grid-cols-2">
                <label className="space-y-2 text-sm">
                  <span className="flex items-center gap-2">
                    <Search size={15} aria-hidden="true" />
                    Tìm quyền
                  </span>
                  <Input
                    aria-label="Tìm quyền"
                    value={query}
                    onChange={(e) => setQuery(e.target.value)}
                    placeholder="Tên, mô tả hoặc module…"
                  />
                </label>
                <label className="space-y-2 text-sm">
                  <span className="block">Module</span>
                  <Select2
                    aria-label="Lọc module quyền"
                    className="h-10 w-full rounded-lg border bg-background px-3"
                    value={module}
                    onChange={(e) => setModule(e.target.value)}
                  >
                    <option value="">Tất cả module</option>
                    {[...new Set(permissions.map((p) => permissionModule(p.name || p.code || "")))].map(
                      (label) => (
                        <option key={label}>{label}</option>
                      )
                    )}
                  </Select2>
                </label>
              </div>
              <PermissionList
                groups={permissionGroups(permissions, query, module)}
                selected={selected}
                disabled={!canEdit || saving || !role}
                onToggle={(name) =>
                  setSelected((current) =>
                    current.includes(name) ? current.filter((p) => p !== name) : [...current, name]
                  )
                }
              />
              <footer className="flex flex-wrap items-center justify-between gap-3 border-t pt-4">
                <p className="text-xs text-muted-foreground">
                  {canEdit
                    ? "Lưu thay thế toàn bộ danh sách quyền, bao gồm các quyền đang bị ẩn bởi bộ lọc."
                    : "Bạn chỉ có quyền xem."}
                </p>
                {canEdit && (
                  <div className="flex gap-2">
                    <Button
                      variant="outline"
                      disabled={saving || !dirty}
                      onClick={() => setSelected([...(role?.permissions ?? [])])}
                    >
                      Hủy thay đổi
                    </Button>
                    <Button disabled={saving || !dirty} onClick={save}>
                      {saving && (
                        <LoaderCircle
                          className="size-4 animate-spin motion-reduce:animate-none"
                          aria-hidden="true"
                        />
                      )}
                      {saving ? "Đang lưu…" : "Lưu phân quyền"}
                    </Button>
                  </div>
                )}
              </footer>
            </CardContent>
          </Card>
        </div>
      )}
    </div>
  );
}
