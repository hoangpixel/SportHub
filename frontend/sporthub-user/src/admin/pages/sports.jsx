import { useEffect, useState } from 'react';
import { hasPermission } from '@/services/authz';
import {
    ChevronLeft,
    ChevronRight,
    Loader2,
    Pencil,
    Plus,
    Search,
    Power,
    PowerOff,
    Volleyball,
} from 'lucide-react';

import { Button } from '@/components/ui/button';
import {
    Card,
    CardContent,
    CardDescription,
    CardHeader,
    CardTitle,
} from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import {
    Table,
    TableBody,
    TableCell,
    TableHead,
    TableHeader,
    TableRow,
} from '@/components/ui/table';

import {
    createSport,
    getSports,
    updateSport,
    updateSportIcon,
    updateSportStatus,
} from '@/services/sportService';

import {
    showErrorAlert,
    showToast,
} from '@/services/toast';

import {
    Dialog,
    DialogContent,
    DialogDescription,
    DialogFooter,
    DialogHeader,
    DialogTitle,
} from '@/components/ui/dialog';

import { Label } from '@/components/ui/label';
import { Textarea } from '@/components/ui/textarea';

import {
    PageHeader,
    StatusBadge,
} from '@/components/shared';

function showSportSuccess(message, sport, iconUploadFailed = false) {
    const ranks = sport?.rankInitialization;
    if (sport?.status === 'ACTIVE' && Number.isInteger(ranks?.created)) {
        message += ranks.deferred
            ? ' Việc bổ sung Rank đang được hoãn do trạng thái mùa giải.'
            : ` Đã bổ sung Rank mặc định cho ${ranks.created} người chơi.`;
    }
    if (iconUploadFailed) {
        message += ' Chưa tải được ảnh. Bạn có thể thử lại khi sửa môn.';
    }
    showToast(message, iconUploadFailed || ranks?.deferred ? 'warning' : 'success');
}

export default function SportsPage() {
    const emptySportForm = {
        name: '',
        description: '',
        defaultMatchDurationMinutes: '',
        status: 'ACTIVE',
    };

    const [sportForm, setSportForm] = useState(emptySportForm);
    const [iconFile, setIconFile] = useState(null);
    const [iconPreview, setIconPreview] = useState('');

    const [sports, setSports] = useState([]);

    const [search, setSearch] = useState('');
    const [keyword, setKeyword] = useState('');
    const [statusFilter, setStatusFilter] = useState('ACTIVE');

    const [page, setPage] = useState(0);
    const [totalPages, setTotalPages] = useState(0);
    const [totalElements, setTotalElements] = useState(0);

    const [loading, setLoading] = useState(true);
    const [saving, setSaving] = useState(false);

    const [formOpen, setFormOpen] = useState(false);
    const [editingSport, setEditingSport] = useState(null);

    const [statusTarget, setStatusTarget] = useState(null);
    const [changingStatus, setChangingStatus] = useState(false);
    const [statusError, setStatusError] = useState('');
    const activating = statusTarget?.status === 'INACTIVE';

    const pageSize = 10;

    const canCreateSport = hasPermission('CREATE_SPORT');
    const canUpdateSport = hasPermission('UPDATE_SPORT');

    // ==========================================
    // LOAD SPORTS
    // ==========================================
    const loadSports = async () => {
        try {
            setLoading(true);

            const response = await getSports(
                keyword,
                page,
                pageSize,
                statusFilter
            );

            const data = response.data;

            setSports(data.content || []);
            setTotalPages(data.totalPages || 0);
            setTotalElements(data.totalElements || 0);

        } catch (error) {
            console.error(
                'Lỗi tải môn thể thao:',
                { status: error.response?.status, code: error.code }
            );

            showErrorAlert(
                'Không thể tải môn thể thao',
                error.response?.data?.message ||
                'Đã xảy ra lỗi khi tải dữ liệu.'
            );

        } finally {
            setLoading(false);
        }
    };

    useEffect(() => {
        loadSports();
    }, [keyword, page, statusFilter]);

    // ==========================================
    // SEARCH DEBOUNCE
    // ==========================================
    useEffect(() => {
        const timer = setTimeout(() => {
            setPage(0);
            setKeyword(search.trim());
        }, 400);

        return () => clearTimeout(timer);
    }, [search]);

    // ==========================================
    // OPEN CREATE
    // ==========================================
    const openCreate = () => {
        setEditingSport(null);
        setSportForm(emptySportForm);
        setIconFile(null);
        setIconPreview('');
        setFormOpen(true);
    };

    // ==========================================
    // OPEN EDIT
    // ==========================================
    const openEdit = (sport) => {
        setEditingSport(sport);

        setSportForm({
            name: sport.name || '',
            description: sport.description || '',
            defaultMatchDurationMinutes:
                sport.defaultMatchDurationMinutes || '',
        });

        setIconFile(null);
        setIconPreview(sport.iconUrl || '');

        setFormOpen(true);
    };

    const handleSelectIcon = (event) => {
        const file = event.target.files?.[0];

        if (!file) {
            return;
        }

        if (!['image/jpeg', 'image/png', 'image/webp'].includes(file.type) || file.size > 5 * 1024 * 1024) {
            showErrorAlert(
                'File không hợp lệ',
                'Chọn ảnh JPG, PNG hoặc WEBP không quá 5MB.'
            );

            event.target.value = '';
            return;
        }

        setIconFile(file);

        const previewUrl = URL.createObjectURL(file);
        setIconPreview(previewUrl);
    };

    // ==========================================
    // CREATE / UPDATE
    // ==========================================
    const handleSubmit = async (event) => {
        event.preventDefault();

        if (!sportForm.name.trim()) {
            showErrorAlert(
                'Thiếu thông tin',
                'Tên môn thể thao không được để trống.'
            );
            return;
        }

        const duration = Number(
            sportForm.defaultMatchDurationMinutes
        );

        if (!Number.isInteger(duration) || duration <= 0 || duration > 2147483647) {
            showErrorAlert(
                'Thời lượng không hợp lệ',
                'Thời lượng trận phải lớn hơn 0 phút.'
            );
            return;
        }

        try {
            setSaving(true);

            const payload = {
                name: sportForm.name.trim(),
                description:
                    sportForm.description?.trim() || null,

                // Nếu sửa thì giữ icon hiện tại.
                // Nếu thêm mới thì để null, file sẽ upload sau.
                iconUrl: editingSport?.iconUrl || null,

                defaultMatchDurationMinutes: duration,
                ...(!editingSport && { status: sportForm.status }),
            };

            let savedSport;

            if (editingSport) {
                const response = await updateSport(
                    editingSport.id,
                    payload
                );

                savedSport = response.data;
            } else {
                const response = await createSport(payload);
                savedSport = response.data;
            }

            const sportId = editingSport?.id || savedSport?.id || savedSport?.data?.id;

            let iconUploadFailed = false;
            if (iconFile && sportId) {
                try {
                    await updateSportIcon(sportId, iconFile);
                } catch {
                    iconUploadFailed = true;
                }
            }

            showSportSuccess(
                editingSport ? 'Cập nhật môn thể thao thành công.' : 'Tạo môn thể thao thành công.',
                savedSport,
                iconUploadFailed
            );

            setFormOpen(false);
            setEditingSport(null);
            setSportForm(emptySportForm);
            setIconFile(null);
            setIconPreview('');

            await loadSports();
        } catch (error) {
            console.error(
                'Lỗi lưu môn thể thao:',
                { status: error.response?.status, code: error.code }
            );

            showErrorAlert(
                'Không thể lưu môn thể thao',
                error.response?.data?.message ||
                'Đã xảy ra lỗi khi lưu dữ liệu.'
            );
        } finally {
            setSaving(false);
        }
    };

    const handleStatusChange = async () => {
        if (!statusTarget || changingStatus) return;
        setStatusError('');

        try {
            setChangingStatus(true);
            const { data } = await updateSportStatus(statusTarget.id, activating ? 'ACTIVE' : 'INACTIVE');
            showSportSuccess(
                data.status === 'ACTIVE' ? 'Đã kích hoạt môn thể thao.' : 'Đã ngừng hoạt động môn thể thao.',
                data
            );
            setStatusTarget(null);

            if (statusFilter !== 'all' && sports.length === 1 && page > 0 && data.status !== statusFilter) {
                setPage(current => current - 1);
            } else {
                await loadSports();
            }
        } catch (error) {
            setStatusError(error.response?.data?.message || 'Đã xảy ra lỗi khi cập nhật trạng thái môn.');
        } finally {
            setChangingStatus(false);
        }
    };

    return (
        <>
            <PageHeader
                title="Môn thể thao"
                description="Quản lý danh mục môn thể thao của SportHub"
            >
                {canCreateSport && (
                    <Button onClick={openCreate}>
                        <Plus className="size-4" />
                        Thêm môn thể thao
                    </Button>
                )}
            </PageHeader>

            {/* SUMMARY */}
            <section className="grid gap-4 sm:grid-cols-2">
                <Card>
                    <CardContent className="flex items-center gap-3">
                        <span className="flex size-10 items-center justify-center rounded-lg bg-primary/10 text-primary">
                            <Volleyball className="size-5" />
                        </span>

                        <div>
                            <p className="text-sm font-semibold">
                                {totalElements} môn thể thao
                            </p>

                            <p className="text-xs text-muted-foreground">
                                Khớp bộ lọc hiện tại
                            </p>
                        </div>
                    </CardContent>
                </Card>

                <Card>
                    <CardContent className="flex items-center gap-3">
                        <span className="flex size-10 items-center justify-center rounded-lg bg-primary/10 text-primary">
                            <Volleyball className="size-5" />
                        </span>

                        <div>
                            <p className="text-sm font-semibold">
                                {sports.length} đang hiển thị
                            </p>

                            <p className="text-xs text-muted-foreground">
                                Trên trang hiện tại
                            </p>
                        </div>
                    </CardContent>
                </Card>
            </section>

            {/* TABLE */}
            <Card>
                <CardHeader className="flex-col gap-3 md:flex-row md:items-center md:justify-between">
                    <div>
                        <CardTitle>
                            Danh sách môn thể thao
                        </CardTitle>

                        <CardDescription>
                            {totalElements} môn thể thao
                        </CardDescription>
                    </div>

                    <div className="flex flex-wrap gap-2">
                        <select
                            aria-label="Lọc theo trạng thái"
                            className="h-9 rounded-md border border-input bg-background px-3 text-sm"
                            value={statusFilter}
                            onChange={(event) => {
                                setPage(0);
                                setStatusFilter(event.target.value);
                            }}
                        >
                            <option value="all">Tất cả</option>
                            <option value="ACTIVE">Hoạt động</option>
                            <option value="INACTIVE">Ngừng hoạt động</option>
                        </select>
                        <div className="relative">
                            <Search className="pointer-events-none absolute left-2.5 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" />

                            <Input
                                value={search}
                                onChange={(event) => setSearch(event.target.value)}
                                placeholder="Tìm tên môn thể thao..."
                                className="h-9 w-full pl-8 sm:w-64"
                            />
                        </div>
                    </div>
                </CardHeader>

                <CardContent className="p-0">
                    {loading ? (
                        <div className="flex min-h-64 items-center justify-center gap-2 text-muted-foreground">
                            <Loader2 className="size-5 animate-spin text-primary" />

                            <span className="text-sm">
                                Đang tải môn thể thao...
                            </span>
                        </div>
                    ) : sports.length === 0 ? (
                        <div className="py-14 text-center text-sm text-muted-foreground">
                            Không tìm thấy môn thể thao.
                        </div>
                    ) : (
                        <Table>
                            <TableHeader>
                                <TableRow>
                                    <TableHead className="pl-4">
                                        Icon
                                    </TableHead>

                                    <TableHead>
                                        Môn thể thao
                                    </TableHead>

                                    <TableHead>
                                        Mô tả
                                    </TableHead>

                                    <TableHead className="text-center">
                                        Thời lượng
                                    </TableHead>

                                    <TableHead>
                                        Trạng thái
                                    </TableHead>

                                    <TableHead className="text-center">
                                        Hành động
                                    </TableHead>
                                </TableRow>
                            </TableHeader>

                            <TableBody>
                                {sports.map((sport) => (
                                    <TableRow key={sport.id}>
                                        {/* ICON */}
                                        <TableCell className="pl-4">
                                            {sport.iconUrl ? (
                                                <img
                                                    src={sport.iconUrl}
                                                    alt={sport.name}
                                                    className="size-10 rounded-lg border object-cover"
                                                />
                                            ) : (
                                                <div className="flex size-10 items-center justify-center rounded-lg border bg-muted">
                                                    <Volleyball className="size-5 text-muted-foreground" />
                                                </div>
                                            )}
                                        </TableCell>

                                        {/* NAME */}
                                        <TableCell>
                                            <div className="flex flex-col">
                                                <span className="text-sm font-semibold">
                                                    {sport.name}
                                                </span>

                                                <span className="font-mono text-[11px] text-muted-foreground">
                                                    #{String(
                                                        sport.id
                                                    ).padStart(4, '0')}
                                                </span>
                                            </div>
                                        </TableCell>

                                        {/* DESCRIPTION */}
                                        <TableCell>
                                            <p className="max-w-xs truncate text-sm text-muted-foreground">
                                                {sport.description ||
                                                    'Chưa có mô tả'}
                                            </p>
                                        </TableCell>

                                        {/* DURATION */}
                                        <TableCell className="text-center">
                                            <span className="font-mono text-sm">
                                                {
                                                    sport.defaultMatchDurationMinutes
                                                }{' '}
                                                phút
                                            </span>
                                        </TableCell>

                                        {/* STATUS */}
                                        <TableCell>
                                            {sport.status ===
                                                'ACTIVE' ? (
                                                <StatusBadge tone="success">
                                                    Hoạt động
                                                </StatusBadge>
                                            ) : (
                                                <StatusBadge tone="neutral">
                                                    Ngừng hoạt động
                                                </StatusBadge>
                                            )}
                                        </TableCell>

                                        {/* ACTION */}
                                        <TableCell>
                                            <div className="flex flex-wrap items-center justify-center gap-2">
                                                {canUpdateSport && (
                                                    <Button size="sm" variant="outline" onClick={() => openEdit(sport)}>
                                                        <Pencil className="size-4" />
                                                        Sửa
                                                    </Button>
                                                )}

                                                {canUpdateSport && (
                                                    <Button
                                                        size="sm"
                                                        variant="outline"
                                                        onClick={() => {
                                                            setStatusError('');
                                                            setStatusTarget(sport);
                                                        }}
                                                    >
                                                        {sport.status === 'ACTIVE' ? (
                                                            <><PowerOff className="size-4" /> Ngừng hoạt động</>
                                                        ) : (
                                                            <><Power className="size-4" /> Kích hoạt</>
                                                        )}
                                                    </Button>
                                                )}

                                                {!canUpdateSport && (
                                                    <span className="text-xs text-muted-foreground">Chỉ xem</span>
                                                )}
                                            </div>
                                        </TableCell>
                                    </TableRow>
                                ))}
                            </TableBody>
                        </Table>
                    )}

                    {/* PAGINATION */}
                    {totalPages > 1 && (
                        <div className="flex items-center justify-center gap-3 border-t p-4">
                            <Button
                                variant="outline"
                                size="icon-sm"
                                disabled={page === 0}
                                onClick={() =>
                                    setPage((current) =>
                                        Math.max(
                                            current - 1,
                                            0
                                        )
                                    )
                                }
                            >
                                <ChevronLeft className="size-4" />
                            </Button>

                            <span className="text-xs font-semibold text-muted-foreground">
                                Trang {page + 1} /{' '}
                                {totalPages}
                            </span>

                            <Button
                                variant="outline"
                                size="icon-sm"
                                disabled={
                                    page >= totalPages - 1
                                }
                                onClick={() =>
                                    setPage(
                                        (current) =>
                                            current + 1
                                    )
                                }
                            >
                                <ChevronRight className="size-4" />
                            </Button>
                        </div>
                    )}
                </CardContent>
            </Card>

            {/* CREATE / EDIT MODAL */}
            <Dialog
                open={formOpen}
                onOpenChange={(open) => {
                    if (!saving) {
                        setFormOpen(open);

                        if (!open) {
                            setEditingSport(null);
                            setIconFile(null);
                            setIconPreview('');
                        }
                    }
                }}
            >
                <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-[550px]">
                    <DialogHeader>
                        <DialogTitle className="text-xl font-bold">
                            {editingSport
                                ? 'Chỉnh sửa môn thể thao'
                                : 'Thêm mới môn thể thao'}
                        </DialogTitle>

                        <DialogDescription>
                            Nhập thông tin và chọn biểu tượng cho môn thể thao.
                        </DialogDescription>
                    </DialogHeader>

                    <form
                        onSubmit={handleSubmit}
                        className="space-y-5 py-2"
                    >
                        {/* NAME */}
                        <div className="space-y-1.5">
                            <Label htmlFor="sport-name">
                                Tên môn thể thao
                                <span className="ml-1 text-destructive">*</span>
                            </Label>

                            <Input
                                id="sport-name"
                                value={sportForm.name}
                                onChange={(event) =>
                                    setSportForm((current) => ({
                                        ...current,
                                        name: event.target.value,
                                    }))
                                }
                                placeholder="VD: Bóng đá"
                            />
                        </div>

                        {/* DESCRIPTION */}
                        <div className="space-y-1.5">
                            <Label htmlFor="sport-description">
                                Mô tả
                            </Label>

                            <Textarea
                                id="sport-description"
                                value={sportForm.description}
                                onChange={(event) =>
                                    setSportForm((current) => ({
                                        ...current,
                                        description: event.target.value,
                                    }))
                                }
                                placeholder="Nhập mô tả môn thể thao..."
                                rows={3}
                            />
                        </div>

                        {/* DURATION */}
                        <div className="space-y-1.5">
                            <Label htmlFor="sport-duration">
                                Thời lượng trận mặc định (phút)
                                <span className="ml-1 text-destructive">*</span>
                            </Label>

                            <Input
                                id="sport-duration"
                                type="number"
                                min="1"
                                value={
                                    sportForm.defaultMatchDurationMinutes
                                }
                                onChange={(event) =>
                                    setSportForm((current) => ({
                                        ...current,
                                        defaultMatchDurationMinutes:
                                            event.target.value,
                                    }))
                                }
                                placeholder="VD: 90"
                            />
                        </div>

                        {!editingSport && (
                            <div className="space-y-1.5">
                                <Label htmlFor="sport-status">Trạng thái</Label>
                                <select
                                    id="sport-status"
                                    className="h-9 w-full rounded-md border border-input bg-background px-3 text-sm"
                                    value={sportForm.status}
                                    onChange={(event) => setSportForm((current) => ({
                                        ...current,
                                        status: event.target.value,
                                    }))}
                                >
                                    <option value="ACTIVE">Hoạt động</option>
                                    <option value="INACTIVE">Ngừng hoạt động</option>
                                </select>
                            </div>
                        )}

                        {/* ICON */}
                        {canUpdateSport && (
                            <div className="space-y-2">
                                <Label htmlFor="sport-icon">Icon môn thể thao</Label>

                                <div className="rounded-xl border bg-muted/20 p-4">
                                    <div className="flex items-center gap-4">
                                        <div className="flex size-24 shrink-0 items-center justify-center overflow-hidden rounded-xl border bg-background">
                                            {iconPreview ? (
                                                <img src={iconPreview} alt="Xem trước icon" className="size-full object-cover" />
                                            ) : (
                                                <Volleyball className="size-10 text-muted-foreground" />
                                            )}
                                        </div>

                                        <div className="space-y-2">
                                            <Input id="sport-icon" type="file" accept="image/jpeg,image/png,image/webp" onChange={handleSelectIcon} />

                                            <p className="text-xs text-muted-foreground">Chọn hình ảnh để xem trước trước khi lưu.</p>

                                            {iconFile && (
                                                <p className="max-w-[300px] truncate text-xs font-medium">{iconFile.name}</p>
                                            )}
                                        </div>
                                    </div>
                                </div>
                            </div>
                        )}

                        <DialogFooter className="pt-4">
                            <Button
                                type="button"
                                variant="outline"
                                disabled={saving}
                                onClick={() =>
                                    setFormOpen(false)
                                }
                            >
                                Hủy
                            </Button>

                            <Button
                                type="submit"
                                disabled={saving}
                            >
                                {saving ? (
                                    <>
                                        <Loader2 className="size-4 animate-spin" />
                                        Đang lưu...
                                    </>
                                ) : editingSport ? (
                                    <>
                                        <Pencil className="size-4" />
                                        Cập nhật
                                    </>
                                ) : (
                                    <>
                                        <Plus className="size-4" />
                                        Tạo mới
                                    </>
                                )}
                            </Button>
                        </DialogFooter>
                    </form>
                </DialogContent>
            </Dialog>

            <Dialog
                open={Boolean(statusTarget)}
                onOpenChange={(open) => {
                    if (!open && !changingStatus) setStatusTarget(null);
                }}
            >
                <DialogContent>
                    <DialogHeader>
                        <DialogTitle>
                            {activating ? 'Kích hoạt' : 'Ngừng hoạt động'} môn {statusTarget?.name}
                        </DialogTitle>
                        <DialogDescription>
                            {activating
                                ? 'Môn thể thao sẽ được hiển thị trở lại. Hệ thống sẽ bổ sung Rank còn thiếu cho người chơi đủ điều kiện.'
                                : 'Bạn có chắc muốn ngừng hoạt động môn thể thao này? Môn sẽ không còn xuất hiện trong các chức năng tạo mới. Toàn bộ Rank, Elo và lịch sử vẫn được giữ nguyên.'}
                        </DialogDescription>
                    </DialogHeader>
                    {statusError && <p role="alert" className="text-sm text-destructive">{statusError}</p>}
                    <DialogFooter>
                        <Button variant="outline" disabled={changingStatus} onClick={() => setStatusTarget(null)}>
                            Hủy
                        </Button>
                        <Button
                            variant={activating ? 'default' : 'destructive'}
                            disabled={changingStatus}
                            onClick={handleStatusChange}
                        >
                            {changingStatus && <Loader2 className="size-4 animate-spin" />}
                            {activating ? 'Kích hoạt' : 'Ngừng hoạt động'}
                        </Button>
                    </DialogFooter>
                </DialogContent>
            </Dialog>
        </>
    );
}
