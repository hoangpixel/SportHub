import { useEffect, useMemo, useState } from 'react';
import { hasPermission } from '@/services/authz';
import {
    Check,
    ChevronDown,
    KeyRound,
    Search,
    ShieldCheck,
    Users,
    X,
    Loader2,
} from 'lucide-react';

import Swal from 'sweetalert2';

import { Button } from '@/components/ui/button';
import {
    Card,
    CardContent,
    CardDescription,
    CardHeader,
    CardTitle,
} from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Badge } from '@/components/ui/badge';
import { PageHeader, StatusBadge } from '@/components/shared';
import { cn } from '@/services/utils';

import {
    getRoles,
    getPermissions,
    updateRolePermissions,
} from '@/services/accessControlService';

const roleMeta = {
    ADMIN: {
        label: 'Quản trị viên',
        description: 'Toàn quyền trên hệ thống',
        color: 'bg-primary text-primary-foreground',
    },
    OWNER: {
        label: 'Chủ sân',
        description: 'Quản lý cơ sở và vận hành sân',
        color: 'bg-amber-500 text-white',
    },
    STAFF: {
        label: 'Nhân viên',
        description: 'Hỗ trợ vận hành hệ thống',
        color: 'bg-sky-600 text-white',
    },
    USER: {
        label: 'Khách hàng',
        description: 'Đặt sân, đội và giải đấu',
        color: 'bg-muted text-muted-foreground',
    },
};

const permissionGroups = [
    {
        label: 'Tổng quan',
        tone: 'bg-sky-500/12 text-sky-700',
        match: (code = '') => (code || '').toUpperCase().includes('DASHBOARD'),
    },
    {
        label: 'Người dùng & phân quyền',
        tone: 'bg-violet-500/12 text-violet-700',
        match: (code = '') => {
            const upper = (code || '').toUpperCase();
            return (
                upper.includes('USER') ||
                upper.includes('ROLE') ||
                upper.includes('PERMISSION')
            );
        },
    },
    {
        label: 'Môn thể thao',
        tone: 'bg-cyan-500/12 text-cyan-700',
        match: (code = '') => (code || '').toUpperCase().includes('SPORT'),
    },
    {
        label: 'Cơ sở & sân',
        tone: 'bg-emerald-500/12 text-emerald-700',
        match: (code = '') => {
            const upper = (code || '').toUpperCase();
            return upper.includes('VENUE') || upper.includes('COURT');
        },
    },
    {
        label: 'Đặt sân & thanh toán',
        tone: 'bg-amber-500/15 text-amber-700',
        match: (code = '') => {
            const upper = (code || '').toUpperCase();
            return (
                upper.includes('BOOKING') ||
                upper.includes('PAYMENT') ||
                upper.includes('VOUCHER')
            );
        },
    },
    {
        label: 'Đội & giải đấu',
        tone: 'bg-rose-500/12 text-rose-700',
        match: (code = '') => {
            const upper = (code || '').toUpperCase();
            return (
                upper.includes('TEAM') ||
                upper.includes('TOURNAMENT') ||
                upper.includes('MATCH')
            );
        },
    },
    {
        label: 'Đánh giá',
        tone: 'bg-orange-500/12 text-orange-700',
        match: (code = '') => (code || '').toUpperCase().includes('REVIEW'),
    },
    {
        label: 'Hỗ trợ',
        tone: 'bg-indigo-500/12 text-indigo-700',
        match: (code = '') => (code || '').toUpperCase().includes('SUPPORT'),
    },
];

export default function PermissionsPage() {
    const canManagePermissions = hasPermission('MANAGE_ROLE_PERMISSIONS');
    const [roles, setRoles] = useState([]);
    const [permissions, setPermissions] = useState([]);

    const [selectedRoleId, setSelectedRoleId] = useState(null);
    const [selected, setSelected] = useState([]);

    const [query, setQuery] = useState('');
    const [expanded, setExpanded] = useState(
        permissionGroups.map((group) => group.label)
    );

    const [loading, setLoading] = useState(true);
    const [saving, setSaving] = useState(false);
    const [error, setError] = useState('');

    useEffect(() => {
        const loadData = async () => {
            try {
                setLoading(true);
                setError('');

                const [rolesRes, permissionsRes] = await Promise.all([
                    getRoles(),
                    getPermissions(),
                ]);

                const roleList = rolesRes.data || [];
                const permissionList = permissionsRes.data || [];

                setRoles(roleList);
                setPermissions(permissionList);

                if (roleList.length > 0) {
                    const firstRole = roleList[0];

                    setSelectedRoleId(firstRole.id);
                    setSelected(firstRole.permissions || []);
                }
            } catch (error) {
                console.error('Lỗi tải dữ liệu phân quyền:', { status: error.response?.status, code: error.code });

                setError(
                    error.response?.data?.message ||
                    'Không thể tải dữ liệu phân quyền.'
                );
            } finally {
                setLoading(false);
            }
        };

        loadData();
    }, []);

    const activeRole = roles.find(
        (role) => role.id === selectedRoleId
    );

    const isAdmin = activeRole?.name === 'ADMIN';
    const canEditPermissions = canManagePermissions && !isAdmin;

    const groupedPermissions = useMemo(() => {
        return permissionGroups
            .map((group) => ({
                ...group,
                permissions: permissions.filter((permission) =>
                    group.match(permission.name || permission.code)
                ),
            }))
            .filter((group) => group.permissions.length > 0);
    }, [permissions]);

    const visibleGroups = useMemo(() => {
        const keyword = query.trim().toLowerCase();

        if (!keyword) {
            return groupedPermissions;
        }

        return groupedPermissions
            .map((group) => ({
                ...group,
                permissions: group.permissions.filter((permission) =>
                    `${permission.name || permission.code || ''} ${permission.description || ''}`
                        .toLowerCase()
                        .includes(keyword)
                ),
            }))
            .filter((group) => group.permissions.length > 0);
    }, [groupedPermissions, query]);

    const totalAssignments = roles.reduce(
        (sum, role) => sum + (role.userCount || 0),
        0
    );

    const selectRole = (role) => {
        setSelectedRoleId(role.id);
        setSelected(role.permissions || []);
    };

    const togglePermission = (code) => {
        if (!canEditPermissions) {
            return;
        }

        setSelected((current) =>
            current.includes(code)
                ? current.filter((item) => item !== code)
                : [...current, code]
        );
    };

    const handleCancel = () => {
        setSelected(activeRole?.permissions || []);
    };

    const handleSave = async () => {
        if (!selectedRoleId || !canEditPermissions) {
            return;
        }

        try {
            setSaving(true);
            setError('');

            const response = await updateRolePermissions(
                selectedRoleId,
                selected
            );

            const updatedRole = response.data;

            setRoles((current) =>
                current.map((role) =>
                    role.id === updatedRole.id
                        ? updatedRole
                        : role
                )
            );

            setSelected(updatedRole.permissions || []);

            Swal.fire({
                icon: 'success',
                title: 'Thành công!',
                text: `Đã cập nhật quyền cho ${roleMeta[activeRole?.name]?.label || activeRole?.name}.`,
                timer: 1800,
                showConfirmButton: false,
            });

        } catch (error) {
            console.error('Lỗi cập nhật phân quyền:', { status: error.response?.status, code: error.code });

            const message =
                error.response?.data?.message ||
                'Không thể cập nhật phân quyền.';

            setError(message);

            Swal.fire({
                icon: 'error',
                title: 'Thất bại',
                text: message,
                confirmButtonColor: '#ef4444',
            });

        } finally {
            setSaving(false);
        }
    };

    if (loading) {
        return (
            <div className="flex min-h-96 items-center justify-center gap-2 text-muted-foreground">
                <Loader2 className="size-6 animate-spin text-primary" />
                <span className="text-sm font-medium">
                    Đang tải dữ liệu phân quyền...
                </span>
            </div>
        );
    }

    return (
        <>
            <PageHeader
                title="Phân quyền"
                description="roles · permissions · user_roles · role_permissions"
            />

            {error && (
                <div className="rounded-xl border border-destructive/20 bg-destructive/5 px-4 py-3 text-sm text-destructive">
                    {error}
                </div>
            )}

            <section
                className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4"
                aria-label="Tổng quan phân quyền"
            >
                <Card>
                    <CardContent className="flex items-center gap-3">
                        <span className="flex size-10 items-center justify-center rounded-lg bg-sky-500/12 text-sky-700">
                            <ShieldCheck className="size-5" />
                        </span>

                        <div>
                            <p className="text-sm font-semibold">
                                {roles.length} vai trò
                            </p>

                            <p className="text-xs text-muted-foreground">
                                Theo cấu hình hệ thống
                            </p>
                        </div>
                    </CardContent>
                </Card>

                <Card>
                    <CardContent className="flex items-center gap-3">
                        <span className="flex size-10 items-center justify-center rounded-lg bg-violet-500/12 text-violet-700">
                            <KeyRound className="size-5" />
                        </span>

                        <div>
                            <p className="text-sm font-semibold">
                                {permissions.length} quyền
                            </p>

                            <p className="text-xs text-muted-foreground">
                                Policy-based authorization
                            </p>
                        </div>
                    </CardContent>
                </Card>

                <Card>
                    <CardContent className="flex items-center gap-3">
                        <span className="flex size-10 items-center justify-center rounded-lg bg-emerald-500/12 text-emerald-700">
                            <Users className="size-5" />
                        </span>

                        <div>
                            <p className="text-sm font-semibold">
                                {totalAssignments} lượt gán vai trò
                            </p>

                            <p className="text-xs text-muted-foreground">
                                Trong user_roles
                            </p>
                        </div>
                    </CardContent>
                </Card>

                <Card>
                    <CardContent className="flex items-center gap-3">
                        <span className="flex size-10 items-center justify-center rounded-lg bg-amber-500/15 text-amber-700">
                            <Check className="size-5" />
                        </span>

                        <div>
                            <p className="text-sm font-semibold">
                                Đã đồng bộ
                            </p>

                            <p className="text-xs text-muted-foreground">
                                Role permissions hoạt động
                            </p>
                        </div>
                    </CardContent>
                </Card>
            </section>

            <div className="grid gap-4 xl:grid-cols-[280px_minmax(0,1fr)]">
                <Card className="h-fit">
                    <CardHeader>
                        <CardTitle>Vai trò hệ thống</CardTitle>

                        <CardDescription>
                            Chọn role để cấu hình quyền
                        </CardDescription>
                    </CardHeader>

                    <CardContent className="grid gap-2">
                        {roles.map((role) => {
                            const meta = roleMeta[role.name] || {
                                label: role.name,
                                description: 'Vai trò hệ thống',
                                color: 'bg-muted text-muted-foreground',
                            };

                            return (
                                <button
                                    key={role.id}
                                    type="button"
                                    onClick={() => selectRole(role)}
                                    className={cn(
                                        'flex items-start gap-3 rounded-xl border p-3 text-left transition-colors hover:bg-muted',
                                        selectedRoleId === role.id &&
                                        'border-primary bg-primary/5'
                                    )}
                                    aria-pressed={selectedRoleId === role.id}
                                >
                                    <span
                                        className={cn(
                                            'mt-0.5 flex size-8 shrink-0 items-center justify-center rounded-lg text-xs font-bold',
                                            meta.color
                                        )}
                                    >
                                        {meta.label.slice(0, 1)}
                                    </span>

                                    <span className="min-w-0 flex-1">
                                        <span className="flex items-center justify-between gap-2">
                                            <span className="text-sm font-semibold">
                                                {meta.label}
                                            </span>

                                            <Badge
                                                variant="outline"
                                                className="text-[10px]"
                                            >
                                                {role.userCount}
                                            </Badge>
                                        </span>

                                        <span className="mt-1 block text-xs leading-4 text-muted-foreground">
                                            {meta.description}
                                        </span>
                                    </span>
                                </button>
                            );
                        })}
                    </CardContent>
                </Card>

                <Card>
                    <CardHeader className="gap-4 border-b md:flex-row md:items-center md:justify-between">
                        <div>
                            <CardTitle>
                                Quyền của{' '}
                                {roleMeta[activeRole?.name]?.label ||
                                    activeRole?.name ||
                                    ''}
                            </CardTitle>

                            <CardDescription>
                                {selected.length}/{permissions.length} quyền đang được cấp
                                {isAdmin && ' · ADMIN được khóa toàn quyền'}
                            </CardDescription>
                        </div>

                        <div className="relative w-full md:w-64">
                            <Search className="pointer-events-none absolute left-2.5 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" />

                            <Input
                                value={query}
                                onChange={(event) =>
                                    setQuery(event.target.value)
                                }
                                placeholder="Tìm quyền..."
                                className="pl-8"
                                aria-label="Tìm quyền"
                            />
                        </div>
                    </CardHeader>

                    <CardContent className="space-y-3 pt-5">
                        {visibleGroups.map((group) => {
                            const isOpen = expanded.includes(group.label);

                            return (
                                <div
                                    key={group.label}
                                    className="overflow-hidden rounded-xl border"
                                >
                                    <button
                                        type="button"
                                        className="flex w-full items-center gap-3 bg-muted/40 px-4 py-3 text-left"
                                        onClick={() =>
                                            setExpanded((current) =>
                                                isOpen
                                                    ? current.filter(
                                                        (item) => item !== group.label
                                                    )
                                                    : [...current, group.label]
                                            )
                                        }
                                        aria-expanded={isOpen}
                                    >
                                        <span
                                            className={cn(
                                                'rounded-md px-2 py-1 text-[11px] font-semibold',
                                                group.tone
                                            )}
                                        >
                                            {group.label}
                                        </span>

                                        <span className="text-xs text-muted-foreground">
                                            {group.permissions.length} quyền
                                        </span>

                                        <ChevronDown
                                            className={cn(
                                                'ml-auto size-4 transition-transform',
                                                isOpen && 'rotate-180'
                                            )}
                                        />
                                    </button>

                                    {isOpen && (
                                        <div className="divide-y">
                                            {group.permissions.map((permission) => {
                                                const permCode =
                                                    permission.name || permission.code;
                                                const granted =
                                                    selected.includes(permCode);

                                                return (
                                                    <div
                                                        key={permission.id}
                                                        className="flex items-center gap-3 px-4 py-3"
                                                    >
                                                        <button
                                                            type="button"
                                                            disabled={!canEditPermissions}
                                                            onClick={() =>
                                                                togglePermission(permCode)
                                                            }
                                                            className={cn(
                                                                'flex size-5 shrink-0 items-center justify-center rounded border transition-colors',
                                                                granted
                                                                    ? 'border-primary bg-primary text-primary-foreground'
                                                                    : 'border-border bg-background',
                                                                !canEditPermissions &&
                                                                'cursor-not-allowed opacity-70'
                                                            )}
                                                            aria-label={`${granted ? 'Thu hồi' : 'Cấp'} quyền ${permCode}`}
                                                            aria-pressed={granted}
                                                        >
                                                            {granted && (
                                                                <Check className="size-3.5" />
                                                            )}
                                                        </button>

                                                        <span className="min-w-0 flex-1">
                                                            <span className="block font-mono text-xs font-semibold">
                                                                {permCode}
                                                            </span>

                                                            <span className="block text-xs text-muted-foreground">
                                                                {permission.description}
                                                            </span>
                                                        </span>

                                                        <StatusBadge
                                                            tone={
                                                                granted
                                                                    ? 'success'
                                                                    : 'neutral'
                                                            }
                                                            dot={false}
                                                            className="hidden sm:inline-flex"
                                                        >
                                                            {granted
                                                                ? 'Được cấp'
                                                                : 'Chưa cấp'}
                                                        </StatusBadge>
                                                    </div>
                                                );
                                            })}
                                        </div>
                                    )}
                                </div>
                            );
                        })}

                        {visibleGroups.length === 0 && (
                            <div className="py-12 text-center text-sm text-muted-foreground">
                                Không tìm thấy quyền phù hợp.
                            </div>
                        )}

                        <div className="flex flex-wrap items-center justify-between gap-3 border-t pt-4">
                            <p className="text-xs text-muted-foreground">
                                {isAdmin
                                    ? 'ADMIN luôn có toàn bộ quyền và không thể chỉnh sửa.'
                                    : !canManagePermissions
                                        ? 'Bạn chỉ có quyền xem cấu hình phân quyền.'
                                        : 'Thay đổi sẽ áp dụng cho người dùng đang gán vai trò này.'}
                            </p>

                            {canEditPermissions && (
                                <div className="flex gap-2">
                                    <Button
                                        variant="outline"
                                        onClick={handleCancel}
                                        disabled={saving}
                                    >
                                        <X className="size-4" />
                                        Hủy thay đổi
                                    </Button>

                                    <Button
                                        onClick={handleSave}
                                        disabled={saving}
                                    >
                                        {saving ? (
                                            <>
                                                <Loader2 className="size-4 animate-spin" />
                                                Đang lưu...
                                            </>
                                        ) : (
                                            <>
                                                <Check className="size-4" />
                                                Lưu phân quyền
                                            </>
                                        )}
                                    </Button>
                                </div>
                            )}
                        </div>
                    </CardContent>
                </Card>
            </div>
        </>
    );
}