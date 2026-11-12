import { useState, useEffect } from 'react';
import { Link } from 'react-router-dom';
import { Clock, MapPin, Plus, LandPlot, Eye, Edit, Trash2 } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { PageHeader, Stars, StatusBadge, venueStatusMeta, FormModal } from '@/components/shared';
import { courts as mockCourts, facilities, findUser, sports as mockSports, venues as initialVenues, users } from '@/services/mock-data';
import { getOwnerVenues, getVenues, createVenue, updateVenue, findVenuePeople, apiError, getDefaultVenueImage, cleanVenueDescription, packVenueDescriptionWithFacilities, getVenueActiveFacilityNames, syncVenueFacilitiesFromDescription } from '@/services/venueService';
import { showToast, confirmDeleteAlert } from '@/services/toast';

export default function VenuesPage() {
    const [venueList, setVenueList] = useState([]);
    const [isLoading, setIsLoading] = useState(true);
    const [searchQuery, setSearchQuery] = useState('');
    const [sportFilter, setSportFilter] = useState('all');
    const [statusFilter, setStatusFilter] = useState('all');

    const [isFormOpen, setIsFormOpen] = useState(false);
    const [editingVenue, setEditingVenue] = useState(null);
    const [owners, setOwners] = useState([]);

    const loadOwners = () => {
        findVenuePeople('OWNER')
            .then(data => {
                if (Array.isArray(data) && data.length > 0) {
                    setOwners(data.map(u => ({ value: String(u.id), label: `${u.fullName || u.username} (@${u.username})` })));
                } else {
                    const fallbackOwners = users
                        .filter(u => (u.roles && u.roles.includes('owner')) || u.role === 'owner')
                        .map(u => ({ value: String(u.id), label: `${u.fullName} (${u.phone})` }));
                    setOwners(fallbackOwners);
                }
            })
            .catch(() => {
                const fallbackOwners = users
                    .filter(u => (u.roles && u.roles.includes('owner')) || u.role === 'owner')
                    .map(u => ({ value: String(u.id), label: `${u.fullName} (${u.phone})` }));
                setOwners(fallbackOwners);
            });
    };

    const reload = () => {
        setIsLoading(true);
        getOwnerVenues()
            .catch(() => getVenues())
            .then(data => {
                if (Array.isArray(data)) {
                    const mapped = data.map(v => ({
                        ...v,
                        id: v.id,
                        name: v.name,
                        phone: v.phoneNumber || '0901234567',
                        address: v.address || '',
                        province: v.city || '',
                        district: v.district || '',
                        ward: v.ward || '',
                        image: v.imageUrl || getDefaultVenueImage(v.name),
                        openTime: v.openTime ? String(v.openTime).slice(0, 5) : '06:00',
                        closeTime: v.closeTime ? String(v.closeTime).slice(0, 5) : '23:00',
                        courtCount: v.totalCourts ?? 0,
                        status: v.isActive ? 'active' : 'inactive',
                        ownerId: v.ownerId,
                        ownerName: v.ownerName || v.ownerUsername,
                        rawDescription: v.description || '',
                        description: cleanVenueDescription(v.description),
                        facilityIds: syncVenueFacilitiesFromDescription(v.id, v.description),
                        rating: 5.0,
                        reviewCount: 0
                    }));
                    setVenueList(mapped);
                }
            })
            .catch(err => {
                console.error('Lỗi tải danh sách cơ sở:', err);
                setVenueList(initialVenues);
            })
            .finally(() => setIsLoading(false));
    };

    useEffect(() => {
        loadOwners();
        reload();
    }, []);

    const venueFields = [
        { name: 'name', label: 'Tên cơ sở', required: true, placeholder: 'Nhập tên cơ sở...' },
        { name: 'phone', label: 'Số điện thoại', required: true, placeholder: 'Nhập hotline cơ sở...' },
        { name: 'description', label: 'Mô tả chi tiết', type: 'textarea', placeholder: 'Nhập giới thiệu, mô tả về cơ sở vật chất...' },
        { name: 'province', label: 'Tỉnh / Thành phố', type: 'province', required: true, defaultValue: 'Thành phố Hồ Chí Minh' },
        { name: 'district', label: 'Quận / Huyện', type: 'district', required: true, defaultValue: 'Quận 1' },
        { name: 'ward', label: 'Phường / Xã', placeholder: 'VD: Phường Bến Nghé' },
        { name: 'address', label: 'Số nhà, Tên đường', required: true, placeholder: 'VD: 123 Nguyễn Huệ' },
        { name: 'image', label: 'Hình ảnh cơ sở', type: 'image', folder: 'venues', placeholder: 'Nhập link ảnh cơ sở hoặc tải lên (để trống dùng ảnh mặc định)...', defaultImage: (fd) => getDefaultVenueImage(fd.name) },
        { name: 'openTime', label: 'Giờ mở cửa', required: true, placeholder: 'VD: 06:00' },
        { name: 'closeTime', label: 'Giờ đóng cửa', required: true, placeholder: 'VD: 23:00' },
        {
            name: 'ownerId',
            label: 'Chủ sở hữu',
            type: 'select',
            required: true,
            options: owners.length > 0 ? owners : users
                .filter(u => (u.roles && u.roles.includes('owner')) || u.role === 'owner')
                .map(u => ({ value: String(u.id), label: `${u.fullName} (${u.phone})` }))
        },
        {
            name: 'status',
            label: 'Trạng thái',
            type: 'select',
            required: true,
            defaultValue: 'active',
            options: [
                { value: 'active', label: 'Hoạt động' },
                { value: 'inactive', label: 'Tạm ngưng' },
                { value: 'pending', label: 'Chờ duyệt' }
            ]
        }
    ];

    const handleCreateNew = () => {
        setEditingVenue(null);
        setIsFormOpen(true);
    };

    const handleEdit = (v, e) => {
        e.stopPropagation();
        setEditingVenue({
            ...v,
            ownerId: String(v.ownerId)
        });
        setIsFormOpen(true);
    };

    const handleDeleteClick = async (v, e) => {
        e.stopPropagation();
        const isConfirmed = await confirmDeleteAlert('Cơ sở thể thao', v.name);
        if (isConfirmed) {
            setVenueList(prev => prev.filter(item => item.id !== v.id));
            showToast(`Đã xóa cơ sở "${v.name}" thành công!`, 'success');
        }
    };

    const handleFormSubmit = async (formData, isEditMode) => {
        try {
            const activeFacilityNames = isEditMode && editingVenue
                ? getVenueActiveFacilityNames(editingVenue.id, editingVenue.rawDescription)
                : ['Bãi đỗ xe', 'Phòng thay đồ', 'Căng tin', 'Wifi'];
            const payload = {
                name: formData.name,
                phoneNumber: formData.phone,
                description: packVenueDescriptionWithFacilities(formData.description || '', activeFacilityNames),
                city: formData.province,
                district: formData.district,
                ward: formData.ward || '',
                address: formData.address,
                imageUrl: (formData.image || '').trim() || getDefaultVenueImage(formData.name),
                isActive: formData.status !== 'inactive',
                openTime: formData.openTime ? `${formData.openTime}:00` : '06:00:00',
                closeTime: formData.closeTime ? `${formData.closeTime}:00` : '23:00:00',
                ownerId: Number(formData.ownerId) || undefined
            };

            if (isEditMode) {
                await updateVenue(editingVenue.id, payload);
                showToast('Cập nhật cơ sở thành công!', 'success');
            } else {
                await createVenue(payload);
                showToast('Thêm cơ sở thể thao mới thành công!', 'success');
            }
            setIsFormOpen(false);
            reload();
        } catch (err) {
            showToast(apiError(err) || 'Không thể lưu cơ sở. Vui lòng kiểm tra lại!', 'error');
        }
    };

    const filtered = venueList.filter((v) => {
        const matchesSearch =
            v.name.toLowerCase().includes(searchQuery.toLowerCase()) ||
            v.address.toLowerCase().includes(searchQuery.toLowerCase()) ||
            (v.district && v.district.toLowerCase().includes(searchQuery.toLowerCase())) ||
            (v.province && v.province.toLowerCase().includes(searchQuery.toLowerCase()));

        const matchesStatus = statusFilter === 'all' || v.status === statusFilter;

        return matchesSearch && matchesStatus;
    });

    return (
        <div className="flex flex-col gap-6">
            <PageHeader
                title="Quản lý cơ sở thể thao"
                description="Danh sách các chi nhánh, cơ sở thể thao và cụm sân trực thuộc hệ thống."
            >
                <Button className="flex items-center gap-1.5" onClick={handleCreateNew}>
                    <Plus className="size-4" /> Thêm cơ sở
                </Button>
            </PageHeader>

            {/* Filter bar */}
            <Card>
                <CardContent className="flex flex-col gap-4 p-4 sm:flex-row sm:items-center sm:justify-between">
                    <div className="flex flex-1 flex-col gap-3 sm:flex-row sm:items-center">
                        <Input
                            placeholder="Tìm kiếm theo tên cơ sở, địa chỉ..."
                            value={searchQuery}
                            onChange={(e) => setSearchQuery(e.target.value)}
                            className="sm:max-w-xs"
                        />
                        <Select value={sportFilter} onValueChange={setSportFilter}>
                            <SelectTrigger className="sm:w-44">
                                <SelectValue>{sportFilter === 'all' ? 'Tất cả môn' : (mockSports.find(s => String(s.id) === String(sportFilter))?.name || 'Tất cả môn')}</SelectValue>
                            </SelectTrigger>
                            <SelectContent>
                                <SelectItem value="all">Tất cả môn</SelectItem>
                                {mockSports.map((s) => (
                                    <SelectItem key={s.id} value={String(s.id)}>
                                        {s.name}
                                    </SelectItem>
                                ))}
                            </SelectContent>
                        </Select>
                        <Select value={statusFilter} onValueChange={setStatusFilter}>
                            <SelectTrigger className="sm:w-40">
                                <SelectValue>{statusFilter === 'all' ? 'Tất cả trạng thái' : statusFilter === 'active' ? 'Hoạt động' : statusFilter === 'inactive' ? 'Tạm ngưng' : statusFilter === 'pending' ? 'Chờ duyệt' : 'Tất cả trạng thái'}</SelectValue>
                            </SelectTrigger>
                            <SelectContent>
                                <SelectItem value="all">Tất cả trạng thái</SelectItem>
                                <SelectItem value="active">Hoạt động</SelectItem>
                                <SelectItem value="inactive">Tạm ngưng</SelectItem>
                                <SelectItem value="pending">Chờ duyệt</SelectItem>
                            </SelectContent>
                        </Select>
                    </div>
                    <span className="text-xs text-muted-foreground whitespace-nowrap">
                        Hiển thị <strong>{filtered.length}</strong> / {venueList.length} cơ sở
                    </span>
                </CardContent>
            </Card>

            {/* Venue grid */}
            {isLoading ? (
                <div className="text-center py-12 text-sm text-muted-foreground">Đang tải dữ liệu từ máy chủ...</div>
            ) : filtered.length === 0 ? (
                <div className="text-center py-12 text-sm text-muted-foreground">Không tìm thấy cơ sở nào phù hợp.</div>
            ) : (
                <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
                    {filtered.map((v) => {
                        const meta = venueStatusMeta[v.status] || { tone: 'neutral', label: v.status };
                        return (
                            <Card key={v.id} className="overflow-hidden transition-shadow hover:shadow-md flex flex-col justify-between group">
                                <div>
                                    <Link to={`/admin/venues/${v.id}`} className="relative block aspect-[16/9] overflow-hidden bg-muted">
                                        <img
                                            src={v.image}
                                            alt={v.name}
                                            className="size-full object-cover transition-transform duration-300 group-hover:scale-105"
                                            onError={(e) => { e.currentTarget.src = getDefaultVenueImage(v.name); }}
                                        />
                                        <div className="absolute top-2 right-2">
                                            <StatusBadge tone={meta.tone}>{meta.label}</StatusBadge>
                                        </div>
                                    </Link>
                                    <CardContent className="flex flex-col gap-2 p-4">
                                        <Link to={`/admin/venues/${v.id}`} className="text-base font-semibold leading-tight hover:underline">
                                            {v.name}
                                        </Link>
                                        <span className="flex items-start gap-1 text-xs text-muted-foreground">
                                            <MapPin className="mt-0.5 size-3.5 shrink-0" />
                                            {v.address}{v.district ? `, ${v.district}` : ''}{v.province ? `, ${v.province}` : ''}
                                        </span>
                                        <div className="flex items-center gap-3 text-xs text-muted-foreground pt-1">
                                            <span className="flex items-center gap-1">
                                                <Clock className="size-3.5" /> {v.openTime} – {v.closeTime}
                                            </span>
                                            <span className="flex items-center gap-1 font-medium text-foreground">
                                                <LandPlot className="size-3.5 text-primary" /> {v.courtCount ?? 0} sân
                                            </span>
                                        </div>
                                        <div className="flex items-center justify-between pt-2 border-t text-xs">
                                            <Stars value={v.rating || 5} />
                                            <span className="text-muted-foreground">{v.reviewCount || 0} đánh giá</span>
                                        </div>
                                    </CardContent>
                                </div>
                                <div className="px-4 py-3 bg-muted/20 border-t flex items-center justify-between gap-2">
                                    <Button asChild variant="outline" size="sm" className="h-8 text-xs">
                                        <Link to={`/admin/venues/${v.id}`} className="flex items-center gap-1">
                                            <Eye className="size-3.5" /> Xem chi tiết
                                        </Link>
                                    </Button>
                                    <div className="flex items-center gap-1">
                                        <Button
                                            variant="ghost"
                                            size="sm"
                                            className="h-8 px-2 text-muted-foreground hover:text-foreground"
                                            onClick={(e) => handleEdit(v, e)}
                                            title="Chỉnh sửa cơ sở"
                                        >
                                            <Edit className="size-3.5" />
                                        </Button>
                                        <Button
                                            variant="ghost"
                                            size="sm"
                                            className="h-8 px-2 text-destructive hover:bg-destructive/10 hover:text-destructive"
                                            onClick={(e) => handleDeleteClick(v, e)}
                                            title="Xóa cơ sở"
                                        >
                                            <Trash2 className="size-3.5" />
                                        </Button>
                                    </div>
                                </div>
                            </Card>
                        );
                    })}
                </div>
            )}

            <FormModal
                isOpen={isFormOpen}
                onClose={() => setIsFormOpen(false)}
                title={editingVenue ? 'Chỉnh sửa cơ sở thể thao' : 'Thêm cơ sở thể thao mới'}
                initialValues={editingVenue}
                fields={venueFields}
                onSubmit={handleFormSubmit}
            />
        </div>
    );
}
