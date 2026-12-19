import { venueCoordinatePayload } from '@/services/venue-map.mjs';
import { courtStatusOptions, editableCourtStatus } from '@/services/court-contract.mjs';
import { getActiveManagedTimeSlots } from '@/services/timeSlotService';
import { hasPermission, hasRole } from '@/services/authz';
import { useState, useEffect, useRef } from 'react';
import { useParams, Link } from 'react-router-dom';
import {
    ArrowLeft,
    Check,
    Clock,
    MapPin,
    Pencil,
    Plus,
    Trash2,
    Edit,
    CalendarDays,
    Navigation,
} from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import { VenueRating } from '@/components/shared/venue-rating';
import { getManagedVenueReviews } from '@/services/reviewService';
import { Switch } from '@/components/ui/switch';
import { StatusBadge, Stars, courtStatusMeta, venueStatusMeta, FormModal } from '@/components/shared';
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { CourtConfiguration } from '@/admin/components/schedule/court-configuration';
import { VenueStaffManager, CourtOperations } from '@/admin/components/venue-operations';
import {
    apiTime,
    timeText,
    formatVND,
    getManagedVenue,
    getAssignedVenues,
    getAssignedCourts,
    getAssignedCourtPrices,
    getTimeSlots,
    deleteCourt,
    updateVenue,
    getOwnerCourts,
    createCourt,
    updateCourt,
    getSports,
    getCourtPrices,
    apiError,
    getDefaultVenueImage,
    getDefaultCourtImage,
    getAllFacilitiesCatalog,
    addCustomFacilityToCatalog,
    removeCustomFacilityFromCatalog,
    syncVenueFacilitiesFromDescription,
    packVenueDescriptionWithFacilities,
    cleanVenueDescription,
    updateVenueSafe,
} from '@/services/venueService';
import { cn } from '@/services/utils';
import { showToast, confirmDeleteAlert } from '@/services/toast';
import './venue-detail.css';

const REVIEW_PAGE_SIZE = 10;

function VenueReviews({ venueId, total }) {
    const [page, setPage] = useState(0);
    const [reviews, setReviews] = useState(null);
    const [error, setError] = useState('');

    useEffect(() => {
        if (!total) return;
        const controller = new AbortController();
        getManagedVenueReviews(venueId, page * REVIEW_PAGE_SIZE, REVIEW_PAGE_SIZE, controller.signal)
            .then((items) => {
                if (!controller.signal.aborted) setReviews(items);
            })
            .catch((failure) => {
                if (!controller.signal.aborted) setError(apiError(failure));
            });
        return () => controller.abort();
    }, [venueId, page, total]);

    const changePage = (nextPage) => {
        setReviews(null);
        setError('');
        setPage(nextPage);
    };

    return (
        <Card>
            <CardHeader>
                <CardTitle>Đánh giá của khách</CardTitle>
                <CardDescription>{total} lượt nhận xét từ cộng đồng người chơi</CardDescription>
            </CardHeader>
            <CardContent className="space-y-4">
                {!total && (
                    <p className="text-sm text-muted-foreground">Chưa có đánh giá nào cho cơ sở này.</p>
                )}
                {total > 0 && error && (
                    <p role="alert" className="text-sm text-destructive">
                        {error}
                    </p>
                )}
                {total > 0 && !error && !reviews && (
                    <p role="status" className="text-sm text-muted-foreground">
                        Đang tải đánh giá...
                    </p>
                )}
                {total > 0 && reviews && (
                    <div className="divide-y">
                        {reviews.map((review) => (
                            <div key={review.id} className="flex flex-col gap-1 py-3 first:pt-0 last:pb-0">
                                <div className="flex flex-wrap items-center gap-2">
                                    <span className="text-sm font-medium">{review.author}</span>
                                    <span className="text-xs text-muted-foreground">
                                        {review.courtName}
                                        {" · "}
                                        {new Date(review.createdAt).toLocaleDateString('vi-VN')}
                                    </span>
                                    <Stars value={review.rating} className="ml-auto" />
                                </div>
                                {review.comment && <p className="text-sm text-pretty">{review.comment}</p>}
                            </div>
                        ))}
                    </div>
                )}
                {total > REVIEW_PAGE_SIZE && (
                    <div className="flex items-center gap-2">
                        <Button
                            variant="outline"
                            size="sm"
                            disabled={page === 0}
                            onClick={() => changePage(page - 1)}
                        >
                            Trang trước
                        </Button>
                        <Button
                            variant="outline"
                            size="sm"
                            disabled={(page + 1) * REVIEW_PAGE_SIZE >= total}
                            onClick={() => changePage(page + 1)}
                        >
                            Trang sau
                        </Button>
                    </div>
                )}
            </CardContent>
        </Card>
    );
}

export default function VenueDetailPage() {
    const { id } = useParams();
    const staffOnly = hasRole(['STAFF']) && !hasRole(['OWNER', 'ADMIN']);
    const venueIdNum = Number(id);
    const canUpdateVenue = !staffOnly && hasPermission('UPDATE_OWN_VENUE');
    const canOperateCourts = hasPermission('OPERATE_COURTS');
    const showOperations = canOperateCourts || hasPermission('VIEW_COURTS');
    const canManageCourts = !staffOnly && hasPermission('MANAGE_OWN_COURTS');

    const [venue, setVenue] = useState(null);
    const [loadError, setLoadError] = useState('');
    const [courtList, setCourtList] = useState([]);
    const [sportsList, setSportsList] = useState([]);
    const [timeSlotsList, setTimeSlotsList] = useState([]);
    const [isLoading, setIsLoading] = useState(true);

    const [isVenueModalOpen, setIsVenueModalOpen] = useState(false);
    const [isCourtModalOpen, setIsCourtModalOpen] = useState(false);
    const [editingCourt, setEditingCourt] = useState(null);
    const [courtSaving, setCourtSaving] = useState(false);
    const [courtSaveError, setCourtSaveError] = useState('');
    const courtSaveLock = useRef(false);
    const [configuringCourt, setConfiguringCourt] = useState(null);
    const [facilitiesList, setFacilitiesList] = useState(() => getAllFacilitiesCatalog());
    const [newFacilityName, setNewFacilityName] = useState('');
    const facilityLock = useRef(false);
    const [facilitySaving, setFacilitySaving] = useState(false);
    const [facilityError, setFacilityError] = useState('');

    const reloadData = async ({ background = false } = {}) => {
        if (!background) setIsLoading(true);
        setLoadError('');
        try {
            const [venueData, courts, sports, slots] = await Promise.all([
                staffOnly
                    ? getAssignedVenues().then((venues) => {
                          const assigned = venues.find((item) => item.id === venueIdNum);
                          if (!assigned) throw new Error('Cơ sở này chưa được phân công cho bạn.');
                          return assigned;
                      })
                    : getManagedVenue(venueIdNum),
                staffOnly ? getAssignedCourts(venueIdNum) : getOwnerCourts(venueIdNum),
                getSports(),
                staffOnly ? getTimeSlots() : getActiveManagedTimeSlots(),
            ]);
            setVenue({
                ...venueData,
                phone: venueData.phoneNumber || '',
                province: venueData.city || '',
                image: venueData.imageUrl || '',
                openTime: timeText(venueData.openTime),
                closeTime: timeText(venueData.closeTime),
                status: venueData.isActive ? 'active' : 'inactive',
                rawDescription: venueData.description,
                description: cleanVenueDescription(venueData.description),
                facilityIds: syncVenueFacilitiesFromDescription(venueData.id, venueData.description),
            });
            const priceLists = await Promise.all(
                courts.map((court) =>
                    staffOnly ? getAssignedCourtPrices(court.id) : getCourtPrices(court.id)
                )
            );
            setCourtList(
                courts.map((court, index) => ({
                    ...court,
                    image: court.imageUrl || '',
                    priceRows: priceLists[index],
                    status: court.status.toLowerCase(),
                    basePrice: court.basePrice ?? '',
                    peakPrice: court.peakPrice ?? '',
                }))
            );
            setSportsList(sports);
            setTimeSlotsList(
                slots.map((slot) => ({
                    id: slot.id,
                    start: timeText(slot.startTime),
                    end: timeText(slot.endTime),
                }))
            );
        } catch (error) {
            setLoadError(apiError(error));
        } finally {
            setIsLoading(false);
        }
    };

    useEffect(() => {
        reloadData();
    }, [venueIdNum]);

    if (loadError && !venue)
        return (
            <div role="alert">
                {loadError} <Button onClick={() => reloadData()}>Thử lại</Button>
            </div>
        );
    if (!venue)
        return (
            <div className="p-8 text-center text-sm text-muted-foreground">Đang tải thông tin cơ sở...</div>
        );

    const venueCourts = courtList.filter((c) => c.venueId === venue.id);
    const owner = {
        fullName: venue.ownerName || venue.ownerUsername || 'Chưa cập nhật',
        phone: venue.phone || '',
    };
    const meta = venueStatusMeta[venue.status] || { tone: 'neutral', label: venue.status };

    const venueFields = [
        { name: 'name', label: 'Tên cơ sở', required: true },
        { name: 'province', label: 'Tỉnh / Thành phố', type: 'province', required: true },
        { name: 'district', label: 'Quận / Huyện', type: 'district', required: true },
        { name: 'ward', label: 'Phường / Xã', type: 'ward', required: true },
        { name: 'address', label: 'Số nhà, Tên đường', required: true },
        { name: 'location', label: 'Vị trí trên bản đồ', type: 'venue-location' },
        { name: 'phone', label: 'Số điện thoại', required: true },
        {
            name: 'image',
            label: 'Hình ảnh cơ sở',
            type: 'image',
            folder: 'venues',
            placeholder: 'Nhập đường dẫn ảnh cơ sở hoặc tải lên (để trống dùng ảnh mặc định)...',
            defaultImage: getDefaultVenueImage,
        },
        { name: 'openTime', label: 'Giờ mở cửa', required: true },
        { name: 'closeTime', label: 'Giờ đóng cửa', required: true },
        {
            name: 'status',
            label: 'Trạng thái',
            type: 'select',
            required: true,
            options: [
                { value: 'active', label: 'Hoạt động' },
                { value: 'inactive', label: 'Tạm ngưng' },
                { value: 'pending', label: 'Chờ duyệt' },
            ],
        },
    ];

    const courtFields = [
        { name: 'name', label: 'Tên sân', required: true, placeholder: 'VD: Sân A1, Sân Futsal 1' },
        {
            name: 'sportId',
            label: 'Môn thể thao',
            type: 'select',
            required: true,
            options: sportsList
                .filter(
                    (sport) => sport.status === 'ACTIVE' || String(sport.id) === String(editingCourt?.sportId)
                )
                .map((sport) => ({ value: String(sport.id), label: sport.name })),
        },
        {
            name: 'image',
            label: 'Hình ảnh sân',
            type: 'image',
            folder: 'courts',
            placeholder: 'Nhập đường dẫn ảnh sân hoặc tải lên (để trống dùng ảnh mặc định)...',
            defaultImage: getDefaultCourtImage,
        },
        {
            name: 'basePrice',
            label: 'Giá tạo ban đầu (VNĐ/khung giờ)',
            type: 'number',
            required: true,
            placeholder: '150000',
        },
        {
            name: 'peakPrice',
            label: 'Giá cao điểm (VNĐ/khung giờ)',
            type: 'number',
            required: true,
            placeholder: '200000',
        },
        {
            name: 'openPlayEnabled',
            label: 'Open Play · Tìm thêm người',
            type: 'select',
            defaultValue: 'true',
            options: [
                { value: 'true', label: 'Cho phép mở kèo mới' },
                { value: 'false', label: 'Tắt mở kèo mới' },
            ],
        },
        {
            name: 'openPlayMaxCapacity',
            label: 'Sức chứa Open Play (2–100)',
            type: 'number',
            defaultValue: 100,
        },
        {
            name: 'openPlayCloseBeforeMinutes',
            label: 'Đóng đăng ký trước giờ chơi (phút)',
            type: 'number',
            defaultValue: 0,
        },
        { name: 'capacity', label: 'Sức chứa tối đa (người)', type: 'number', placeholder: '10' },
        {
            name: 'status',
            label: 'Trạng thái',
            type: 'select',
            required: true,
            defaultValue: 'AVAILABLE',
            options: courtStatusOptions,
        },
    ];

    const handleUpdateVenueSubmit = async (formData) => {
        if (!canUpdateVenue) return;
        try {
            const resolvedVenueImage = (formData.image || '').trim() || getDefaultVenueImage();
            const activeNames = facilitiesList
                .filter((f) => (venue.facilityIds || []).includes(f.id))
                .map((f) => f.name);
            const payload = {
                ...venueCoordinatePayload(formData),
                name: formData.name,
                phoneNumber: formData.phone || venue.phone,
                city: formData.province,
                district: formData.district || null,
                ward: formData.ward,
                address: formData.address,
                description: packVenueDescriptionWithFacilities(
                    formData.description ?? venue.description,
                    activeNames
                ),
                imageUrl: resolvedVenueImage,
                openTime: formData.openTime ? apiTime(formData.openTime) : apiTime(venue.openTime),
                closeTime: formData.closeTime ? apiTime(formData.closeTime) : apiTime(venue.closeTime),
                isActive: formData.status !== 'inactive',
            };
            await updateVenue(venue.id, payload);
            setVenue((prev) => ({
                ...prev,
                ...formData,
                image: resolvedVenueImage,
                imageUrl: resolvedVenueImage,
            }));
            setIsVenueModalOpen(false);
            showToast('Cập nhật thông tin cơ sở thành công!', 'success');
            reloadData();
        } catch (err) {
            showToast(apiError(err) || 'Không thể cập nhật cơ sở', 'error');
        }
    };

    const persistFacilitiesToBackend = async (nextIds, catalog = facilitiesList) => {
        if (!venue || !canUpdateVenue || facilityLock.current) return false;
        facilityLock.current = true;
        setFacilitySaving(true);
        setFacilityError('');
        const description = packVenueDescriptionWithFacilities(
            venue.description,
            catalog.filter((item) => nextIds.includes(item.id)).map((item) => item.name)
        );
        try {
            await updateVenueSafe(venue.id, {
                name: venue.name,
                phoneNumber: venue.phone,
                city: venue.province,
                district: venue.district,
                ward: venue.ward,
                address: venue.address,
                description,
                imageUrl: venue.imageUrl || null,
                openTime: venue.openTime ? apiTime(venue.openTime) : null,
                closeTime: venue.closeTime ? apiTime(venue.closeTime) : null,
                isActive: venue.status !== 'inactive',
            });
            setVenue((current) =>
                current?.id === venue.id
                    ? { ...current, facilityIds: nextIds, rawDescription: description }
                    : current
            );
            showToast('Đã cập nhật tiện ích cơ sở.', 'success');
            return true;
        } catch (error) {
            setFacilityError(apiError(error));
            showToast(apiError(error), 'error');
            return false;
        } finally {
            facilityLock.current = false;
            setFacilitySaving(false);
        }
    };

    const handleToggleFacility = (facility, checked) => {
        const ids = venue.facilityIds || [];
        const enabled = typeof checked === 'boolean' ? checked : !ids.includes(facility.id);
        return persistFacilitiesToBackend(
            enabled ? [...new Set([...ids, facility.id])] : ids.filter((id) => id !== facility.id)
        );
    };
    const handleToggleAllFacilities = (enabled) =>
        persistFacilitiesToBackend(enabled ? facilitiesList.map((item) => item.id) : []);
    const handleAddCustomFacility = async (event) => {
        event.preventDefault();
        if (!canUpdateVenue || facilityLock.current || !newFacilityName.trim()) return;
        const { catalog, added } = addCustomFacilityToCatalog(newFacilityName.trim());
        setFacilitiesList(catalog);
        if (added && (await persistFacilitiesToBackend([...venue.facilityIds, added.id], catalog)))
            setNewFacilityName('');
    };
    const handleRemoveCustomFacility = async (facility, event) => {
        event.stopPropagation();
        if (await persistFacilitiesToBackend(venue.facilityIds.filter((id) => id !== facility.id))) {
            setFacilitiesList(removeCustomFacilityFromCatalog(facility.id));
        }
    };

    const handleAddCourt = () => {
        if (!canManageCourts) return;
        setCourtSaveError('');
        setEditingCourt(null);
        setIsCourtModalOpen(true);
    };

    const handleEditCourt = (c) => {
        if (!canManageCourts) return;
        setCourtSaveError('');
        setEditingCourt({
            ...c,
            openPlayEnabled: String(c.openPlayEnabled ?? true),
            openPlayMaxCapacity: c.openPlayMaxCapacity ?? 100,
            openPlayCloseBeforeMinutes: c.openPlayCloseBeforeMinutes ?? 0,
            status: editableCourtStatus(c.status),
            sportId: String(c.sportId),
            image: c.imageUrl || c.image || '',
        });
        setIsCourtModalOpen(true);
    };

    const handleDeleteCourtClick = async (c) => {
        if (!canManageCourts) return;
        const isConfirmed = await confirmDeleteAlert('Sân tập', c.name);
        if (isConfirmed) {
            try {
                await deleteCourt(c.id);
                setCourtList((prev) => prev.filter((item) => item.id !== c.id));
                showToast(`Đã xóa sân "${c.name}".`, 'success');
            } catch (error) {
                showToast(apiError(error), 'error');
            }
        }
    };

    const handleCourtSubmit = async (formData, isEditMode) => {
        if (!canManageCourts || courtSaveLock.current) return;
        courtSaveLock.current = true;
        setCourtSaving(true);
        setCourtSaveError('');
        try {
            const resolvedCourtImage = (formData.image || '').trim() || getDefaultCourtImage();
            const inputBasePrice =
                formData.basePrice === '' || formData.basePrice == null ? null : Number(formData.basePrice);
            const inputPeakPrice =
                formData.peakPrice === '' || formData.peakPrice == null ? null : Number(formData.peakPrice);

            const payload = {
                venueId: venue.id,
                name: formData.name,
                description: formData.description ?? null,
                sportId: Number(formData.sportId),
                imageUrl: resolvedCourtImage,
                basePrice: inputBasePrice,
                peakPrice: inputPeakPrice,
                openPlayEnabled:
                    formData.openPlayEnabled == null
                        ? undefined
                        : formData.openPlayEnabled === true || formData.openPlayEnabled === 'true',
                openPlayMaxCapacity: Number(formData.openPlayMaxCapacity ?? 100),
                openPlayCloseBeforeMinutes: Number(formData.openPlayCloseBeforeMinutes ?? 0),
                capacity:
                    formData.capacity === '' || formData.capacity == null ? null : Number(formData.capacity),
                courtType: formData.courtType || null,
                status: editableCourtStatus(formData.status),
            };

            if (
                formData.openPlayCloseBeforeMinutes === '' ||
                !Number.isInteger(payload.openPlayMaxCapacity) ||
                payload.openPlayMaxCapacity < 2 ||
                payload.openPlayMaxCapacity > 100 ||
                !Number.isInteger(payload.openPlayCloseBeforeMinutes) ||
                payload.openPlayCloseBeforeMinutes < 0 ||
                payload.openPlayCloseBeforeMinutes > 10080
            )
                throw new Error(
                    'Sức chứa Open Play phải từ 2 đến 100, số phút đóng đăng ký từ 0 đến 10.080.'
                );

            if (isEditMode) {
                await updateCourt(editingCourt.id, payload);
            } else {
                await createCourt(payload);
            }

            showToast(
                isEditMode ? 'Cập nhật thông tin sân tập thành công!' : 'Thêm sân tập mới thành công!',
                'success'
            );
            setIsCourtModalOpen(false);
            await reloadData({ background: true });
        } catch (err) {
            setCourtSaveError(apiError(err) || 'Không thể lưu sân tập');
        } finally {
            courtSaveLock.current = false;
            setCourtSaving(false);
        }
    };

    return (
        <>
            <div className="venue-detail-page flex min-w-0 flex-col gap-4">
                {loadError && (
                    <p role="alert">
                        {loadError} <Button onClick={() => reloadData({ background: true })}>Thử lại</Button>
                    </p>
                )}
                <Link
                    to="/admin/venues"
                    className="flex w-fit items-center gap-1 text-sm text-muted-foreground hover:text-foreground"
                >
                    <ArrowLeft className="size-4" /> Quay lại danh sách
                </Link>

                {/* Hero Banner & Summary Card */}
                <div className="venue-detail-hero">
                    <div className="venue-detail-photo relative overflow-hidden bg-muted">
                        <img
                            src={venue.image}
                            alt={venue.name}
                            className="size-full object-cover"
                            onError={(e) => {
                                if (!e.currentTarget.src.endsWith(getDefaultVenueImage()))
                                    e.currentTarget.src = getDefaultVenueImage();
                            }}
                        />
                    </div>
                    <Card className="venue-detail-summary">
                        <CardContent className="venue-detail-summary-content">
                            <div className="flex items-start justify-between gap-2">
                                <div className="subpage-heading-accent flex flex-col gap-1">
                                    <h2 className="text-xl font-bold leading-tight text-balance">
                                        {venue.name}
                                    </h2>
                                    <a
                                        className="flex items-start gap-1 text-sm text-muted-foreground hover:text-primary hover:underline"
                                        href={
                                            venue.latitude != null && venue.longitude != null
                                                ? `https://www.google.com/maps/dir/?api=1&destination=${venue.latitude},${venue.longitude}`
                                                : `https://www.google.com/maps/search/?api=1&query=${encodeURIComponent([venue.address, venue.district, venue.province].filter(Boolean).join(', '))}`
                                        }
                                        target="_blank"
                                        rel="noreferrer"
                                    >
                                        <MapPin className="mt-0.5 size-4 shrink-0" /> {venue.address}
                                        {", "}
                                        {venue.district} {venue.province ? `, ${venue.province}` : ''}
                                    </a>
                                    <a
                                        className="inline-flex items-center gap-1.5 text-xs font-bold text-primary hover:underline"
                                        href={
                                            venue.latitude != null && venue.longitude != null
                                                ? `https://www.google.com/maps/dir/?api=1&destination=${venue.latitude},${venue.longitude}`
                                                : `https://www.google.com/maps/search/?api=1&query=${encodeURIComponent([venue.address, venue.district, venue.province].filter(Boolean).join(', '))}`
                                        }
                                        target="_blank"
                                        rel="noreferrer"
                                    >
                                        <Navigation className="size-3.5" /> Chỉ đường
                                    </a>
                                </div>
                                <StatusBadge tone={meta.tone}>{meta.label}</StatusBadge>
                            </div>
                            <dl className="grid grid-cols-2 gap-3 text-sm">
                                <div>
                                    <dt className="text-xs text-muted-foreground">Giờ hoạt động</dt>
                                    <dd className="flex items-center gap-1 font-medium">
                                        <Clock className="size-3.5 text-muted-foreground" /> {venue.openTime}
                                        {" – "}
                                        {venue.closeTime}
                                    </dd>
                                </div>
                                <div>
                                    <dt className="text-xs text-muted-foreground">Đánh giá</dt>
                                    <dd>
                                        <VenueRating
                                            averageRating={venue.averageRating}
                                            publicReviewCount={venue.publicReviewCount}
                                        />
                                    </dd>
                                </div>
                                <div>
                                    <dt className="text-xs text-muted-foreground">Chủ sở hữu</dt>
                                    <dd className="font-medium truncate">
                                        {venue.ownerName || owner?.fullName || 'Chưa gán'}
                                    </dd>
                                </div>
                                <div>
                                    <dt className="text-xs text-muted-foreground">Liên hệ</dt>
                                    <dd className="font-mono text-xs font-medium">
                                        {venue.phone || '0901234567'}
                                    </dd>
                                </div>
                            </dl>
                            <div className="venue-detail-actions mt-auto flex flex-col gap-2 pt-2 border-t">
                                <Button
                                    disabled={!canUpdateVenue}
                                    className="w-full flex items-center justify-center gap-1.5"
                                    onClick={() => setIsVenueModalOpen(true)}
                                >
                                    <Pencil className="size-4" /> Chỉnh sửa cơ sở
                                </Button>
                                <Button asChild variant="outline" className="w-full">
                                    <Link
                                        to={`/admin/schedule?venueId=${venue.id}`}
                                        className="flex items-center justify-center gap-1.5"
                                    >
                                        <CalendarDays className="size-4" /> Xem lịch sân
                                    </Link>
                                </Button>
                            </div>
                        </CardContent>
                    </Card>
                </div>

                {/* System Tabs: Sân, Bảng giá, Nhân viên, Vận hành sân, Tiện ích, Đánh giá */}
                <Tabs defaultValue="courts" className="venue-detail-tabs flex min-w-0 flex-col gap-4">
                    <TabsList className="venue-detail-tab-list" aria-label="Quản lý cơ sở">
                        <TabsTrigger value="courts">Sân ({venueCourts.length})</TabsTrigger>
                        <TabsTrigger value="prices">Bảng giá</TabsTrigger>
                        {!staffOnly && <TabsTrigger value="staff">Nhân viên phụ trách</TabsTrigger>}
                        {showOperations && (
                            <TabsTrigger value="operations">Vận hành sân &amp; Check-in</TabsTrigger>
                        )}
                        <TabsTrigger value="facilities">
                            Tiện ích ({(venue.facilityIds || []).length})
                        </TabsTrigger>
                        <TabsTrigger value="reviews">Đánh giá ({venue.publicReviewCount ?? 0})</TabsTrigger>
                    </TabsList>

                    {/* Tab: Sân */}
                    <TabsContent value="courts" className="venue-detail-courts flex min-w-0 flex-col gap-4">
                        <div className="venue-detail-courts-heading flex items-center justify-between gap-3">
                            <div>
                                <h3 className="text-base font-semibold">Danh sách sân thuộc cơ sở</h3>
                                <p className="text-xs text-muted-foreground">
                                    Quản lý sân, bấm biểu tượng Lịch để cài đặt giờ mở/đóng cửa và bảng giá
                                    từng thứ trong tuần
                                </p>
                            </div>
                            <Button
                                disabled={!canManageCourts}
                                className="flex items-center gap-1.5"
                                onClick={handleAddCourt}
                            >
                                <Plus className="size-4" /> Thêm sân mới
                            </Button>
                        </div>
                        <Card className="venue-detail-court-table">
                            <Table>
                                <TableHeader>
                                    <TableRow>
                                        <TableHead>Tên sân</TableHead>
                                        <TableHead>Môn</TableHead>
                                        <TableHead className="text-right">Giá cơ bản</TableHead>
                                        <TableHead className="text-right">Giá cao điểm</TableHead>
                                        <TableHead>Trạng thái</TableHead>
                                        <TableHead className="w-32 text-right">Thao tác</TableHead>
                                    </TableRow>
                                </TableHeader>
                                <TableBody>
                                    {venueCourts.length === 0 ? (
                                        <TableRow>
                                            <TableCell
                                                colSpan={6}
                                                className="text-center py-6 text-sm text-muted-foreground"
                                            >
                                                Chưa có sân nào thuộc cơ sở này. Bấm "Thêm sân mới" để tạo sân
                                                đầu tiên.
                                            </TableCell>
                                        </TableRow>
                                    ) : (
                                        venueCourts.map((c) => {
                                            const s = sportsList.find((x) => x.id === c.sportId);
                                            const cMeta = courtStatusMeta[c.status] || {
                                                tone: 'neutral',
                                                label: c.status,
                                            };
                                            return (
                                                <TableRow key={c.id}>
                                                    <TableCell className="font-medium">
                                                        <div className="flex items-center gap-3">
                                                            <div className="size-10 shrink-0 rounded-md overflow-hidden border border-border bg-muted">
                                                                <img
                                                                    src={c.image || getDefaultCourtImage()}
                                                                    alt={c.name}
                                                                    className="size-full object-cover"
                                                                    onError={(e) => {
                                                                        e.currentTarget.src =
                                                                            getDefaultCourtImage();
                                                                    }}
                                                                />
                                                            </div>
                                                            <span>{c.name}</span>
                                                        </div>
                                                    </TableCell>
                                                    <TableCell>{s?.name || 'Chưa phân loại'}</TableCell>
                                                    <TableCell className="text-right font-mono text-xs">
                                                        {formatVND(c.basePrice)}
                                                    </TableCell>
                                                    <TableCell className="text-right font-mono text-xs font-semibold">
                                                        {formatVND(c.peakPrice)}
                                                    </TableCell>
                                                    <TableCell>
                                                        <StatusBadge tone={cMeta.tone}>
                                                            {cMeta.label}
                                                        </StatusBadge>
                                                    </TableCell>
                                                    <TableCell className="text-right">
                                                        <div className="flex items-center justify-end gap-1">
                                                            <Button
                                                                variant="ghost"
                                                                size="icon"
                                                                className="size-7 text-primary hover:bg-primary/10"
                                                                disabled={!canManageCourts}
                                                                onClick={() =>
                                                                    canManageCourts && setConfiguringCourt(c)
                                                                }
                                                                title="Cấu hình lịch hoạt động & giá tuần"
                                                            >
                                                                <CalendarDays className="size-3.5" />
                                                            </Button>
                                                            <Button
                                                                variant="ghost"
                                                                size="icon"
                                                                className="size-7"
                                                                disabled={!canManageCourts}
                                                                onClick={() => handleEditCourt(c)}
                                                                title="Sửa sân"
                                                            >
                                                                <Edit className="size-3.5" />
                                                            </Button>
                                                            <Button
                                                                variant="ghost"
                                                                size="icon"
                                                                className="size-7 text-destructive hover:bg-destructive/10"
                                                                disabled={!canManageCourts}
                                                                onClick={() => handleDeleteCourtClick(c)}
                                                                title="Xóa sân"
                                                            >
                                                                <Trash2 className="size-3.5" />
                                                            </Button>
                                                        </div>
                                                    </TableCell>
                                                </TableRow>
                                            );
                                        })
                                    )}
                                </TableBody>
                            </Table>
                        </Card>
                    </TabsContent>

                    {/* Tab: Bảng giá */}
                    <TabsContent value="prices" className="venue-detail-panel venue-detail-prices">
                        <Card>
                            <CardHeader className="flex flex-row items-center justify-between">
                                <div>
                                    <CardTitle>Bảng giá theo khung giờ</CardTitle>
                                    <CardDescription>
                                        Cấu hình khung giờ và bảng giá áp dụng cho từng sân — khung giờ cao
                                        điểm được tô đậm
                                    </CardDescription>
                                </div>
                                <Button asChild variant="outline" size="sm">
                                    <Link
                                        to={`/admin/schedule?venueId=${venue.id}`}
                                        className="flex items-center gap-1.5"
                                    >
                                        <Clock className="size-3.5" /> Quản lý khung giờ
                                    </Link>
                                </Button>
                            </CardHeader>
                            <CardContent className="overflow-x-auto">
                                <table className="w-full min-w-[640px] text-sm">
                                    <thead>
                                        <tr className="text-left text-xs text-muted-foreground border-b pb-2">
                                            <th className="pb-2 pr-3 font-medium">Khung giờ</th>
                                            {venueCourts.map((c) => (
                                                <th key={c.id} className="pb-2 pr-3 text-right font-medium">
                                                    {c.name}
                                                    <Button
                                                        type="button"
                                                        variant="outline"
                                                        size="sm"
                                                        className="ml-2 text-xs"
                                                        disabled={!canManageCourts}
                                                        onClick={() =>
                                                            canManageCourts && setConfiguringCourt(c)
                                                        }
                                                    >
                                                        <Pencil className="mr-1 size-3" /> Sửa giờ cao điểm
                                                    </Button>
                                                </th>
                                            ))}
                                        </tr>
                                    </thead>
                                    <tbody>
                                        {timeSlotsList.map((slot) => (
                                            <tr
                                                key={slot.id}
                                                className={cn('border-t', slot.peak && 'bg-warning/10')}
                                            >
                                                <td className="py-2.5 pr-3 font-mono text-xs">
                                                    {slot.start} – {slot.end}
                                                    {slot.peak && (
                                                        <span className="ml-2 rounded bg-warning px-1.5 py-0.5 text-[10px] font-semibold text-warning-foreground">
                                                            Cao điểm
                                                        </span>
                                                    )}
                                                </td>
                                                {venueCourts.map((c) => (
                                                    <td
                                                        key={c.id}
                                                        className="py-2.5 pr-3 text-right font-mono text-xs"
                                                    >
                                                        {c.priceRows
                                                            ? (() => {
                                                                  const price = c.priceRows.find(
                                                                      (row) =>
                                                                          Number(row.timeSlotId) ===
                                                                              Number(slot.id) &&
                                                                          row.dayOfWeek == null &&
                                                                          !row.effectiveFrom &&
                                                                          !row.effectiveTo
                                                                  );
                                                                  return price ? formatVND(price.price) : '—';
                                                              })()
                                                            : '—'}
                                                    </td>
                                                ))}
                                            </tr>
                                        ))}
                                    </tbody>
                                </table>
                            </CardContent>
                        </Card>
                    </TabsContent>

                    {/* Tab: Nhân viên phân công (Staff) */}
                    {!staffOnly && (
                        <TabsContent value="staff">
                            <VenueStaffManager venue={venue} />
                        </TabsContent>
                    )}

                    {/* Tab: Vận hành sân và đón khách */}
                    {showOperations && (
                        <TabsContent
                            value="operations"
                            className="venue-detail-panel venue-detail-operations"
                        >
                            <CourtOperations key={venue.id} initialVenueId={String(venue.id)} />
                        </TabsContent>
                    )}

                    {/* Tab: Tiện ích */}
                    <TabsContent value="facilities" className="venue-detail-panel venue-detail-facilities">
                        {facilityError && (
                            <p role="alert" className="mb-3 text-destructive">
                                {facilityError}
                            </p>
                        )}
                        <fieldset
                            disabled={facilitySaving || !canUpdateVenue}
                            aria-busy={facilitySaving}
                            className="min-w-0"
                        >
                            <Card>
                                <CardHeader className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-3">
                                    <div>
                                        <CardTitle>
                                            Tiện ích cơ sở ({(venue.facilityIds || []).length}/
                                            {facilitiesList.length} đang bật)
                                        </CardTitle>
                                        <CardDescription>
                                            Các dịch vụ và cơ sở vật chất sẵn sàng phục vụ người chơi tại cơ
                                            sở
                                        </CardDescription>
                                    </div>
                                    <div className="flex flex-wrap items-center gap-2">
                                        <Button
                                            type="button"
                                            variant="outline"
                                            size="sm"
                                            onClick={() => handleToggleAllFacilities(true)}
                                            className="text-xs cursor-pointer"
                                        >
                                            Bật tất cả
                                        </Button>
                                        <Button
                                            type="button"
                                            variant="outline"
                                            size="sm"
                                            onClick={() => handleToggleAllFacilities(false)}
                                            className="text-xs cursor-pointer"
                                        >
                                            Tắt tất cả
                                        </Button>
                                    </div>
                                </CardHeader>
                                <CardContent className="space-y-4">
                                    <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
                                        {facilitiesList.map((f) => {
                                            const has = (venue.facilityIds || []).includes(f.id);
                                            return (
                                                <div
                                                    key={f.id}
                                                    onClick={() => handleToggleFacility(f)}
                                                    className={cn(
                                                        'flex items-center justify-between rounded-xl border px-3.5 py-3 text-sm transition-all cursor-pointer select-none',
                                                        has
                                                            ? 'border-primary/40 bg-primary/10 text-foreground shadow-2xs'
                                                            : 'border-dashed border-border text-muted-foreground hover:bg-muted/40'
                                                    )}
                                                >
                                                    <span className="flex items-center gap-2 font-semibold">
                                                        {has ? (
                                                            <Check className="size-4 text-primary shrink-0" />
                                                        ) : (
                                                            <span className="size-4 rounded-full border border-muted-foreground/40 shrink-0" />
                                                        )}
                                                        <span>{f.name}</span>
                                                    </span>
                                                    <div
                                                        className="flex items-center gap-2"
                                                        onClick={(e) => e.stopPropagation()}
                                                    >
                                                        {f.isCustom && (
                                                            <button
                                                                type="button"
                                                                onClick={(e) =>
                                                                    handleRemoveCustomFacility(f, e)
                                                                }
                                                                title="Xóa tiện ích tùy chỉnh này"
                                                                className="text-muted-foreground hover:text-destructive p-1 cursor-pointer"
                                                            >
                                                                <Trash2 className="size-3.5" />
                                                            </button>
                                                        )}
                                                        <Switch
                                                            checked={has}
                                                            onCheckedChange={(checked) =>
                                                                handleToggleFacility(f, checked)
                                                            }
                                                            aria-label={`Bật tiện ích ${f.name}`}
                                                        />
                                                    </div>
                                                </div>
                                            );
                                        })}
                                    </div>

                                    {/* Form thêm tiện ích mới */}
                                    <form
                                        onSubmit={handleAddCustomFacility}
                                        className="flex flex-col sm:flex-row items-stretch sm:items-center gap-2 pt-2 border-t border-border"
                                    >
                                        <Input
                                            placeholder="Thêm tiện ích khác (VD: Tủ đồ cá nhân, Camera Highlight, Trọng tài...)"
                                            value={newFacilityName}
                                            onChange={(e) => setNewFacilityName(e.target.value)}
                                            className="h-9 text-xs sm:max-w-md"
                                        />
                                        <Button
                                            type="submit"
                                            size="sm"
                                            variant="secondary"
                                            className="h-9 text-xs font-semibold cursor-pointer shrink-0"
                                        >
                                            <Plus className="size-3.5 mr-1" /> Thêm tiện ích
                                        </Button>
                                    </form>
                                </CardContent>
                            </Card>
                        </fieldset>
                    </TabsContent>

                    {/* Tab: Đánh giá */}
                    <TabsContent value="reviews" className="venue-detail-panel venue-detail-reviews">
                        <VenueReviews
                            key={venue.id}
                            venueId={venue.id}
                            total={venue.publicReviewCount ?? 0}
                        />
                    </TabsContent>
                </Tabs>
            </div>

            {/* Form Modal: Chỉnh sửa cơ sở */}
            <FormModal
                isOpen={isVenueModalOpen}
                onClose={() => setIsVenueModalOpen(false)}
                title="Chỉnh sửa thông tin cơ sở thể thao"
                initialValues={venue}
                fields={venueFields}
                onSubmit={handleUpdateVenueSubmit}
            />

            {/* Form Modal: Thêm / Sửa sân */}
            <FormModal
                isOpen={isCourtModalOpen}
                onClose={() => setIsCourtModalOpen(false)}
                title={
                    editingCourt
                        ? `Sửa thông tin sân: ${editingCourt.name}`
                        : `Thêm sân tập mới vào ${venue.name}`
                }
                initialValues={editingCourt}
                fields={
                    editingCourt
                        ? courtFields.filter((field) => !['basePrice', 'peakPrice'].includes(field.name))
                        : courtFields
                }
                onSubmit={handleCourtSubmit}
                isLoading={courtSaving}
                submitError={courtSaveError}
                submitLabel={editingCourt ? 'Lưu thay đổi' : 'Thêm sân'}
            />

            {/* Dialog Modal: Cấu hình lịch & bảng giá tuần cho sân */}
            <Dialog
                open={!!configuringCourt}
                onOpenChange={(open, details) => {
                    if (!open && details.reason === 'close-press') setConfiguringCourt(null);
                    else if (!open) details.cancel();
                }}
            >
                <DialogContent className="sm:max-w-4xl max-w-4xl w-full max-h-[90vh] flex flex-col p-0 overflow-hidden">
                    <div className="p-6 pb-3 border-b">
                        <DialogHeader>
                            <DialogTitle>
                                Cấu hình lịch hoạt động & giá tuần: {configuringCourt?.name}
                            </DialogTitle>
                            <DialogDescription>
                                Cài đặt giờ mở/đóng cửa và bảng giá chi tiết từng thứ trong tuần (Thứ 2 đến
                                CN, cuối tuần) cho sân này.
                            </DialogDescription>
                        </DialogHeader>
                    </div>
                    <div className="flex-1 overflow-y-auto p-6 min-h-0">
                        {configuringCourt && canManageCourts && (
                            <CourtConfiguration
                                courtId={configuringCourt.id}
                                onSaved={() => reloadData({ background: true })}
                            />
                        )}
                    </div>
                </DialogContent>
            </Dialog>
        </>
    );
}
