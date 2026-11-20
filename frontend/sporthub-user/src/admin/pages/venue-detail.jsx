import { useState, useEffect, useRef } from 'react';
import { useParams, Link, Navigate } from 'react-router-dom';
import { ArrowLeft, Check, Clock, MapPin, Pencil, Plus, Trash2, Edit, CalendarDays, Sliders, ShieldCheck } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import { Avatar, AvatarFallback } from '@/components/ui/avatar';
import { Switch } from '@/components/ui/switch';
import { StatusBadge, Stars, courtStatusMeta, venueStatusMeta, FormModal } from '@/components/shared';
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { CourtConfiguration } from '@/admin/components/schedule/court-configuration';
import { VenueStaffManager, CourtOperations } from '@/admin/components/venue-operations';
import { courts as initialCourts, facilities, findSport, findUser, formatVND, initials, reviews, sports as initialSports, timeSlots as defaultTimeSlots, venues as initialVenues } from '@/services/mock-data';
import { getVenue, updateVenue, getOwnerCourts, getCourts, createCourt, updateCourt, getSports, getTimeSlots, getCourtPrices, setCourtPrices, apiError, getDefaultVenueImage, getDefaultCourtImage, getAllFacilitiesCatalog, addCustomFacilityToCatalog, removeCustomFacilityFromCatalog, getVenueFacilityIds, saveVenueFacilityIds, syncVenueFacilitiesFromDescription, packVenueDescriptionWithFacilities, cleanVenueDescription, updateVenueSafe } from '@/services/venueService';
import { cn } from '@/services/utils';
import { showToast, confirmDeleteAlert } from '@/services/toast';

export default function VenueDetailPage() {
    const { id } = useParams();
    const venueIdNum = Number(id);

    const [venue, setVenue] = useState(null);
    const [courtList, setCourtList] = useState([]);
    const [sportsList, setSportsList] = useState(initialSports);
    const [timeSlotsList, setTimeSlotsList] = useState(defaultTimeSlots);
    const [isLoading, setIsLoading] = useState(true);

    const [isVenueModalOpen, setIsVenueModalOpen] = useState(false);
    const [isCourtModalOpen, setIsCourtModalOpen] = useState(false);
    const [editingCourt, setEditingCourt] = useState(null);
    const [configuringCourt, setConfiguringCourt] = useState(null);
    const [facilitiesList, setFacilitiesList] = useState(() => getAllFacilitiesCatalog());
    const [newFacilityName, setNewFacilityName] = useState('');
    const facilityLock = useRef(false);
    const [facilitySaving, setFacilitySaving] = useState(false);
    const [facilityError, setFacilityError] = useState('');

    const reloadData = () => {
        setIsLoading(true);
        Promise.allSettled([
            getVenue(venueIdNum),
            getOwnerCourts(venueIdNum).catch(() => getCourts({ venueId: venueIdNum })),
            getSports(),
            getTimeSlots().catch(() => defaultTimeSlots)
        ]).then(([vRes, cRes, sRes, tRes]) => {
            const resolvedSports = (sRes.status === 'fulfilled' && Array.isArray(sRes.value) && sRes.value.length > 0)
                ? sRes.value
                : initialSports;
            setSportsList(resolvedSports);

            if (vRes.status === 'fulfilled' && vRes.value) {
                const v = vRes.value;
                const resolvedFacilityIds = syncVenueFacilitiesFromDescription(v.id, v.description);
                const latestCatalog = getAllFacilitiesCatalog();
                setFacilitiesList(latestCatalog);

                const mappedVenue = {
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
                    status: v.isActive ? 'active' : 'inactive',
                    ownerId: v.ownerId,
                    description: cleanVenueDescription(v.description),
                    facilityIds: resolvedFacilityIds,
                    rating: 5.0,
                    reviewCount: 0
                };
                setVenue(mappedVenue);


            } else {
                const fallback = initialVenues.find((item) => item.id === venueIdNum) || initialVenues[0];
                setVenue(fallback);
            }

            if (cRes.status === 'fulfilled') {
                const courtsRaw = Array.isArray(cRes.value) ? cRes.value : (cRes.value?.items || []);
                const mappedCourts = courtsRaw.map(c => {
                    const initialBase = c.basePrice ?? c.minPrice ?? 150000;
                    const initialPeak = c.peakPrice ?? Math.round(initialBase * 1.3);
                    return {
                        ...c,
                        id: c.id,
                        venueId: c.venueId,
                        sportId: c.sportId,
                        name: c.name,
                        image: c.imageUrl || getDefaultCourtImage(c.sportId, resolvedSports, c.name),
                        basePrice: initialBase,
                        peakPrice: initialPeak,
                        status: (c.status || 'AVAILABLE').toLowerCase(),
                        courtType: c.courtType || 'Sân tiêu chuẩn',
                        capacity: c.capacity || 10
                    };
                });
                setCourtList(mappedCourts);

                // Đồng bộ chính xác Giá cơ bản & Giá cao điểm từ bảng CourtPrices của từng sân
                Promise.all(
                    mappedCourts.map(async (courtItem) => {
                        try {
                            const priceRows = await getCourtPrices(courtItem.id);
                            if (!Array.isArray(priceRows) || priceRows.length === 0) return courtItem;
                            const activeRows = priceRows.filter(p => p.isActive !== false);
                            if (activeRows.length === 0) return courtItem;

                            const normalRows = activeRows.filter(p => {
                                const st = String(p.startTime || '').slice(0, 5);
                                return !(st >= '17:00' && st < '21:00');
                            });
                            const peakRows = activeRows.filter(p => {
                                const st = String(p.startTime || '').slice(0, 5);
                                return st >= '17:00' && st < '21:00';
                            });

                            const exactBase = normalRows.length > 0
                                ? Number(normalRows[0].price)
                                : Math.min(...activeRows.map(p => Number(p.price)));
                            const exactPeak = peakRows.length > 0
                                ? Number(peakRows[0].price)
                                : Math.max(...activeRows.map(p => Number(p.price)));

                            return {
                                ...courtItem,
                                basePrice: exactBase,
                                peakPrice: exactPeak
                            };
                        } catch {
                            return courtItem;
                        }
                    })
                ).then(enrichedCourts => {
                    setCourtList(enrichedCourts);
                });
            } else {
                setCourtList(initialCourts.filter(c => c.venueId === venueIdNum));
            }

            if (tRes.status === 'fulfilled' && Array.isArray(tRes.value) && tRes.value.length > 0) {
                const mappedSlots = tRes.value.map(ts => ({
                    id: ts.id,
                    start: ts.startTime ? String(ts.startTime).slice(0, 5) : '06:00',
                    end: ts.endTime ? String(ts.endTime).slice(0, 5) : '07:30',
                    peak: Boolean(ts.isPeak)
                }));
                setTimeSlotsList(mappedSlots);
            }
        }).catch(err => {
            console.error('Lỗi nạp dữ liệu chi tiết cơ sở:', err);
        }).finally(() => {
            setIsLoading(false);
        });
    };

    useEffect(() => {
        reloadData();
    }, [venueIdNum]);

    if (!isLoading && !venue) return <Navigate to="/admin/venues" replace />;
    if (!venue) return <div className="p-8 text-center text-sm text-muted-foreground">Đang tải thông tin cơ sở...</div>;

    const venueCourts = courtList.filter((c) => c.venueId === venue.id);
    const venueReviews = reviews.filter((r) => r.venueId === venue.id);
    const owner = findUser(venue.ownerId) || { fullName: 'Ban quản trị SportHub', phone: venue.phone || '0901234567' };
    const meta = venueStatusMeta[venue.status] || { tone: 'neutral', label: venue.status };

    const venueFields = [
        { name: 'name', label: 'Tên cơ sở', required: true },
        { name: 'province', label: 'Tỉnh / Thành phố', type: 'province', required: true },
        { name: 'district', label: 'Quận / Huyện', type: 'district', required: true },
        { name: 'address', label: 'Số nhà, Tên đường', required: true },
        { name: 'phone', label: 'Số điện thoại', required: true },
        {
            name: 'image',
            label: 'Hình ảnh cơ sở',
            type: 'image',
            folder: 'venues',
            placeholder: 'Nhập link ảnh cơ sở hoặc tải lên (để trống dùng ảnh mặc định)...',
            defaultImage: (fd) => getDefaultVenueImage(fd.name || venue.name)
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
                { value: 'pending', label: 'Chờ duyệt' }
            ]
        }
    ];

    const courtFields = [
        { name: 'name', label: 'Tên sân', required: true, placeholder: 'VD: Sân A1, Sân Futsal 1' },
        {
            name: 'sportId',
            label: 'Môn thể thao',
            type: 'select',
            required: true,
            options: sportsList.map(s => ({ value: String(s.id), label: s.name }))
        },
        {
            name: 'image',
            label: 'Hình ảnh sân',
            type: 'image',
            folder: 'courts',
            placeholder: 'Nhập link ảnh sân hoặc tải lên (để trống dùng ảnh mặc định)...',
            defaultImage: (fd) => getDefaultCourtImage(fd.sportId, sportsList, fd.name)
        },
        { name: 'basePrice', label: 'Giá cơ bản (VNĐ/giờ)', type: 'number', required: true, placeholder: '150000' },
        { name: 'peakPrice', label: 'Giá cao điểm (VNĐ/giờ)', type: 'number', required: true, placeholder: '200000' },
        { name: 'capacity', label: 'Sức chứa tối đa (người)', type: 'number', placeholder: '10' },
        {
            name: 'status',
            label: 'Trạng thái',
            type: 'select',
            required: true,
            defaultValue: 'available',
            options: [
                { value: 'available', label: 'Khả dụng (AVAILABLE)' },
                { value: 'maintenance', label: 'Bảo trì (MAINTENANCE)' },
                { value: 'reserved', label: 'Đã đặt (RESERVED)' }
            ]
        }
    ];

    const handleUpdateVenueSubmit = async (formData) => {
        try {
            const resolvedVenueImage = (formData.image || '').trim() || getDefaultVenueImage(formData.name || venue.name);
            const activeNames = facilitiesList.filter(f => (venue.facilityIds || []).includes(f.id)).map(f => f.name);
            const payload = {
                name: formData.name,
                phoneNumber: formData.phone || venue.phone,
                city: formData.province,
                district: formData.district,
                ward: formData.ward || venue.ward || '',
                address: formData.address,
                description: packVenueDescriptionWithFacilities(formData.description ?? venue.description, activeNames),
                imageUrl: resolvedVenueImage,
                openTime: formData.openTime ? `${formData.openTime}:00` : `${venue.openTime}:00`,
                closeTime: formData.closeTime ? `${formData.closeTime}:00` : `${venue.closeTime}:00`,
                isActive: formData.status !== 'inactive'
            };
            await updateVenue(venue.id, payload);
            setVenue(prev => ({ ...prev, ...formData, image: resolvedVenueImage, imageUrl: resolvedVenueImage }));
            setIsVenueModalOpen(false);
            showToast('Cập nhật thông tin cơ sở thành công!', 'success');
            reloadData();
        } catch (err) {
            showToast(apiError(err) || 'Không thể cập nhật cơ sở', 'error');
        }
    };

    const persistFacilitiesToBackend = async (venueObj, nextIds, catalogList = facilitiesList, ts = Date.now()) => {
        if (!venueObj) return;
        const activeNames = catalogList.filter(f => nextIds.map(Number).includes(Number(f.id))).map(f => f.name);
        const packedDescription = packVenueDescriptionWithFacilities(venueObj.description, activeNames, ts);
        const rawImg = venueObj.image || venueObj.imageUrl || getDefaultVenueImage(venueObj.name);
        const safeImg = String(rawImg).length <= 500 ? rawImg : getDefaultVenueImage(venueObj.name);
        const fmtTime = (val, fallback) => {
            if (!val) return fallback;
            const hhmm = String(val).trim().slice(0, 5);
            return /^\d{2}:\d{2}$/.test(hhmm) ? hhmm + ':00' : fallback;
        };
        return updateVenueSafe(venueObj.id, {
            name: venueObj.name || 'Cơ sở thể thao',
            phoneNumber: venueObj.phone || venueObj.phoneNumber || '0901234567',
            city: venueObj.province || venueObj.city || '',
            district: venueObj.district || '',
            ward: venueObj.ward || '',
            address: venueObj.address || 'Đang cập nhật',
            description: packedDescription,
            imageUrl: safeImg,
            openTime: fmtTime(venueObj.openTime, '06:00:00'),
            closeTime: fmtTime(venueObj.closeTime, '23:00:00'),
            isActive: venueObj.status !== 'inactive'
        });
    };

    // No background persistence. Only explicit actions write with the current session.
    const saveFacilities = async (nextIds, catalog = facilitiesList) => {
        if (!venue || facilityLock.current) return false;
        facilityLock.current = true;
        setFacilitySaving(true);
        setFacilityError('');
        const ts = Date.now();
        try {
            await persistFacilitiesToBackend(venue, nextIds, catalog, ts);
            saveVenueFacilityIds(venue.id, nextIds, ts);
            setVenue(prev => prev?.id === venue.id ? { ...prev, facilityIds: nextIds } : prev);
            return true;
        } catch (err) {
            const message = err.response?.status === 403
                ? 'Bạn không có quyền cập nhật cơ sở này. Thay đổi chưa được lưu.'
                : err.response?.status === 401
                    ? 'Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.'
                    : 'Chưa xác nhận được thay đổi tiện ích. Hãy tải lại dữ liệu trước khi thử lưu lại.';
            setFacilityError(message);
            return false;
        } finally {
            facilityLock.current = false;
            setFacilitySaving(false);
        }
    };

    const handleToggleFacility = async (facility, nextChecked) => {
        if (!venue || facilityLock.current) return;
        const currentIds = Array.isArray(venue.facilityIds) ? venue.facilityIds : [];
        const shouldEnable = typeof nextChecked === 'boolean' ? nextChecked : !currentIds.includes(facility.id);
        if (shouldEnable === currentIds.includes(facility.id)) return;
        const nextIds = shouldEnable ? [...currentIds, facility.id] : currentIds.filter(id => id !== facility.id);
        if (await saveFacilities(nextIds)) showToast('Đã lưu tiện ích cơ sở.', 'success');
    };

    const handleToggleAllFacilities = async (enableAll) => {
        if (!venue || facilityLock.current) return;
        const nextIds = enableAll ? facilitiesList.map(f => f.id) : [];
        if (await saveFacilities(nextIds)) showToast('Đã lưu tiện ích cơ sở.', 'success');
    };

    const handleAddCustomFacility = async (e) => {
        e.preventDefault();
        if (facilityLock.current) return;
        const trimmed = newFacilityName.trim();
        if (!trimmed) return;
        const { catalog, added } = addCustomFacilityToCatalog(trimmed);
        setFacilitiesList(catalog);
        setNewFacilityName('');
        if (added && venue && await saveFacilities([...new Set([...(venue.facilityIds || []), added.id])], catalog)) {
            showToast('Đã thêm và lưu tiện ích cơ sở.', 'success');
        }
    };

    const handleRemoveCustomFacility = async (facility, e) => {
        e.stopPropagation();
        if (facilityLock.current) return;
        const nextCatalog = facilitiesList.filter(f => f.id !== facility.id);
        if (venue && !await saveFacilities((venue.facilityIds || []).filter(id => id !== facility.id), nextCatalog)) return;
        removeCustomFacilityFromCatalog(facility.id);
        setFacilitiesList(nextCatalog);
        showToast('Đã xóa tiện ích.', 'info');
    };

    const handleAddCourt = () => {
        setEditingCourt(null);
        setIsCourtModalOpen(true);
    };

    const handleEditCourt = (c) => {
        setEditingCourt({
            ...c,
            sportId: String(c.sportId),
            image: c.imageUrl || c.image || ''
        });
        setIsCourtModalOpen(true);
    };

    const handleDeleteCourtClick = async (c) => {
        const isConfirmed = await confirmDeleteAlert('Sân tập', c.name);
        if (isConfirmed) {
            try {
                await updateCourt(c.id, { status: 'INACTIVE' });
            } catch (_) {}
            setCourtList(prev => prev.filter(item => item.id !== c.id));
            showToast(`Đã xóa sân "${c.name}" thành công!`, 'success');
        }
    };

    const handleCourtSubmit = async (formData, isEditMode) => {
        try {
            const resolvedCourtImage = (formData.image || '').trim() || getDefaultCourtImage(formData.sportId, sportsList, formData.name);
            const inputBasePrice = Number(formData.basePrice) || 150000;
            const inputPeakPrice = Number(formData.peakPrice) || inputBasePrice;

            const payload = {
                venueId: venue.id,
                name: formData.name,
                sportId: Number(formData.sportId),
                imageUrl: resolvedCourtImage,
                basePrice: inputBasePrice,
                peakPrice: inputPeakPrice,
                capacity: Number(formData.capacity) || 10,
                courtType: formData.courtType || 'Sân tiêu chuẩn',
                status: (formData.status || 'available').toUpperCase(),
                isActive: (formData.status || 'available').toUpperCase() !== 'INACTIVE'
            };

            let targetCourtId = editingCourt?.id;
            if (isEditMode) {
                await updateCourt(editingCourt.id, payload);
            } else {
                const created = await createCourt(payload);
                targetCourtId = created?.id;
            }

            // Đồng bộ ngay Giá cơ bản & Giá cao điểm vào bảng CourtPrices của sân
            if (targetCourtId) {
                try {
                    const existingPrices = await getCourtPrices(targetCourtId).catch(() => []);
                    if (Array.isArray(existingPrices) && existingPrices.length > 0) {
                        const updatedPrices = existingPrices.map(p => {
                            const st = String(p.startTime || '').slice(0, 5);
                            const isPeakSlot = st >= '17:00' && st < '21:00';
                            return {
                                timeSlotId: Number(p.timeSlotId),
                                dayOfWeek: p.dayOfWeek === '' || p.dayOfWeek == null ? null : Number(p.dayOfWeek),
                                price: isPeakSlot ? inputPeakPrice : inputBasePrice,
                                effectiveFrom: p.effectiveFrom || null,
                                effectiveTo: p.effectiveTo || null,
                                isActive: p.isActive ?? true
                            };
                        });
                        await setCourtPrices(targetCourtId, updatedPrices);
                    } else {
                        const allSlots = await getTimeSlots().catch(() => []);
                        if (Array.isArray(allSlots) && allSlots.length > 0) {
                            const generatedPrices = allSlots.map(s => {
                                const st = String(s.startTime || '').slice(0, 5);
                                const isPeakSlot = st >= '17:00' && st < '21:00';
                                return {
                                    timeSlotId: Number(s.id),
                                    dayOfWeek: null,
                                    price: isPeakSlot ? inputPeakPrice : inputBasePrice,
                                    effectiveFrom: null,
                                    effectiveTo: null,
                                    isActive: true
                                };
                            });
                            await setCourtPrices(targetCourtId, generatedPrices);
                        }
                    }
                } catch (priceErr) {
                    console.error('Lỗi đồng bộ bảng giá sân:', priceErr);
                }
            }

            showToast(isEditMode ? 'Cập nhật thông tin sân tập thành công!' : 'Thêm sân tập mới thành công!', 'success');
            setIsCourtModalOpen(false);
            reloadData();
        } catch (err) {
            showToast(apiError(err) || 'Không thể lưu sân tập', 'error');
        }
    };

    return (
        <>
            <div className="flex flex-col gap-4">
                <Link to="/admin/venues" className="flex w-fit items-center gap-1 text-sm text-muted-foreground hover:text-foreground">
                    <ArrowLeft className="size-4" /> Quay lại danh sách
                </Link>

                {/* Hero Banner & Summary Card */}
                <div className="grid gap-4 lg:grid-cols-3">
                    <div className="relative aspect-[16/9] overflow-hidden rounded-lg lg:col-span-2 lg:aspect-[21/9] bg-muted">
                        <img
                            src={venue.image}
                            alt={venue.name}
                            className="size-full object-cover"
                            onError={(e) => { e.currentTarget.src = '/images/venue-football.png'; }}
                        />
                    </div>
                    <Card>
                        <CardContent className="flex h-full flex-col gap-4 pt-4">
                            <div className="flex items-start justify-between gap-2">
                                <div className="flex flex-col gap-1">
                                    <h2 className="text-xl font-bold leading-tight text-balance">{venue.name}</h2>
                                    <span className="flex items-start gap-1 text-sm text-muted-foreground">
                                        <MapPin className="mt-0.5 size-4 shrink-0" /> {venue.address}, {venue.district} {venue.province ? `, ${venue.province}` : ''}
                                    </span>
                                </div>
                                <StatusBadge tone={meta.tone}>{meta.label}</StatusBadge>
                            </div>
                            <dl className="grid grid-cols-2 gap-3 text-sm">
                                <div>
                                    <dt className="text-xs text-muted-foreground">Giờ hoạt động</dt>
                                    <dd className="flex items-center gap-1 font-medium">
                                        <Clock className="size-3.5 text-muted-foreground" /> {venue.openTime} – {venue.closeTime}
                                    </dd>
                                </div>
                                <div>
                                    <dt className="text-xs text-muted-foreground">Đánh giá</dt>
                                    <dd className="flex items-center gap-1.5 font-medium">
                                        <Stars value={venue.rating || 5} />
                                        <span className="text-xs text-muted-foreground">({venue.reviewCount || 0})</span>
                                    </dd>
                                </div>
                                <div>
                                    <dt className="text-xs text-muted-foreground">Chủ sở hữu</dt>
                                    <dd className="font-medium truncate">{venue.ownerName || owner?.fullName || 'Chưa gán'}</dd>
                                </div>
                                <div>
                                    <dt className="text-xs text-muted-foreground">Liên hệ</dt>
                                    <dd className="font-mono text-xs font-medium">{venue.phone || '0901234567'}</dd>
                                </div>
                            </dl>
                            <div className="mt-auto flex flex-col gap-2 pt-2 border-t">
                                <Button className="w-full flex items-center justify-center gap-1.5" onClick={() => setIsVenueModalOpen(true)}>
                                    <Pencil className="size-4" /> Chỉnh sửa cơ sở
                                </Button>
                                <Button asChild variant="outline" className="w-full">
                                    <Link to={`/admin/schedule?venueId=${venue.id}`} className="flex items-center justify-center gap-1.5">
                                        <CalendarDays className="size-4" /> Xem lịch sân
                                    </Link>
                                </Button>
                            </div>
                        </CardContent>
                    </Card>
                </div>

                {/* System Tabs: Sân, Bảng giá, Nhân viên, Vận hành sân, Tiện ích, Đánh giá */}
                <Tabs defaultValue="courts" className="flex flex-col gap-4">
                    <TabsList className="w-fit flex-wrap">
                        <TabsTrigger value="courts">Sân ({venueCourts.length})</TabsTrigger>
                        <TabsTrigger value="prices">Bảng giá</TabsTrigger>
                        <TabsTrigger value="staff">Nhân viên phụ trách</TabsTrigger>
                        <TabsTrigger value="operations">Vận hành sân & Check-in</TabsTrigger>
                        <TabsTrigger value="facilities">Tiện ích ({(venue.facilityIds || []).length})</TabsTrigger>
                        <TabsTrigger value="reviews">Đánh giá ({venueReviews.length})</TabsTrigger>
                    </TabsList>

                    {/* Tab: Sân */}
                    <TabsContent value="courts" className="flex flex-col gap-4">
                        <div className="flex items-center justify-between">
                            <div>
                                <h3 className="text-base font-semibold">Danh sách sân thuộc cơ sở</h3>
                                <p className="text-xs text-muted-foreground">Quản lý sân, bấm biểu tượng Lịch để cài đặt giờ mở/đóng cửa và bảng giá từng thứ trong tuần</p>
                            </div>
                            <Button className="flex items-center gap-1.5" onClick={handleAddCourt}>
                                <Plus className="size-4" /> Thêm sân mới
                            </Button>
                        </div>
                        <Card>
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
                                            <TableCell colSpan={6} className="text-center py-6 text-sm text-muted-foreground">
                                                Chưa có sân nào thuộc cơ sở này. Bấm "Thêm sân mới" để tạo sân đầu tiên.
                                            </TableCell>
                                        </TableRow>
                                    ) : (
                                        venueCourts.map((c) => {
                                            const s = sportsList.find((x) => x.id === c.sportId) || findSport(c.sportId);
                                            const cMeta = courtStatusMeta[c.status] || { tone: 'neutral', label: c.status };
                                            return (
                                                <TableRow key={c.id}>
                                                    <TableCell className="font-medium">
                                                        <div className="flex items-center gap-3">
                                                            <div className="size-10 shrink-0 rounded-md overflow-hidden border border-border bg-muted">
                                                                <img
                                                                    src={c.image || getDefaultCourtImage(c.sportId, sportsList, c.name)}
                                                                    alt={c.name}
                                                                    className="size-full object-cover"
                                                                    onError={(e) => { e.currentTarget.src = getDefaultCourtImage(c.sportId, sportsList, c.name); }}
                                                                />
                                                            </div>
                                                            <span>{c.name}</span>
                                                        </div>
                                                    </TableCell>
                                                    <TableCell>{s?.name || 'Chưa phân loại'}</TableCell>
                                                    <TableCell className="text-right font-mono text-xs">{formatVND(c.basePrice)}</TableCell>
                                                    <TableCell className="text-right font-mono text-xs font-semibold">{formatVND(c.peakPrice)}</TableCell>
                                                    <TableCell>
                                                        <StatusBadge tone={cMeta.tone}>{cMeta.label}</StatusBadge>
                                                    </TableCell>
                                                    <TableCell className="text-right">
                                                        <div className="flex items-center justify-end gap-1">
                                                            <Button
                                                                variant="ghost"
                                                                size="icon"
                                                                className="size-7 text-primary hover:bg-primary/10"
                                                                onClick={() => setConfiguringCourt(c)}
                                                                title="Cấu hình lịch hoạt động & giá tuần"
                                                            >
                                                                <CalendarDays className="size-3.5" />
                                                            </Button>
                                                            <Button
                                                                variant="ghost"
                                                                size="icon"
                                                                className="size-7"
                                                                onClick={() => handleEditCourt(c)}
                                                                title="Sửa sân"
                                                            >
                                                                <Edit className="size-3.5" />
                                                            </Button>
                                                            <Button
                                                                variant="ghost"
                                                                size="icon"
                                                                className="size-7 text-destructive hover:bg-destructive/10"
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
                    <TabsContent value="prices">
                        <Card>
                            <CardHeader className="flex flex-row items-center justify-between">
                                <div>
                                    <CardTitle>Bảng giá theo khung giờ</CardTitle>
                                    <CardDescription>Cấu hình khung giờ và bảng giá áp dụng cho từng sân — khung giờ cao điểm được tô đậm</CardDescription>
                                </div>
                                <Button asChild variant="outline" size="sm">
                                    <Link to="/admin/schedule" className="flex items-center gap-1.5">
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
                                                </th>
                                            ))}
                                        </tr>
                                    </thead>
                                    <tbody>
                                        {timeSlotsList.map((slot) => (
                                            <tr key={slot.id} className={cn('border-t', slot.peak && 'bg-warning/10')}>
                                                <td className="py-2.5 pr-3 font-mono text-xs">
                                                    {slot.start} – {slot.end}
                                                    {slot.peak && (
                                                        <span className="ml-2 rounded bg-warning px-1.5 py-0.5 text-[10px] font-semibold text-warning-foreground">
                                                            Cao điểm
                                                        </span>
                                                    )}
                                                </td>
                                                {venueCourts.map((c) => (
                                                    <td key={c.id} className="py-2.5 pr-3 text-right font-mono text-xs">
                                                        {formatVND(slot.peak ? c.peakPrice : c.basePrice)}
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
                    <TabsContent value="staff">
                        <VenueStaffManager venueId={venue.id} />
                    </TabsContent>

                    {/* Tab: Vận hành sân & Check-in */}
                    <TabsContent value="operations">
                        <CourtOperations initialVenueId={String(venue.id)} />
                    </TabsContent>

                    {/* Tab: Tiện ích */}
                    <TabsContent value="facilities">
                        {facilityError && <p role="alert" className="mb-3 text-destructive">{facilityError}</p>}
                        <fieldset disabled={facilitySaving} aria-busy={facilitySaving} className="min-w-0">
                        <Card>
                            <CardHeader className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-3">
                                <div>
                                    <CardTitle>Tiện ích cơ sở ({(venue.facilityIds || []).length}/{facilitiesList.length} đang bật)</CardTitle>
                                    <CardDescription>Các dịch vụ và cơ sở vật chất sẵn sàng phục vụ người chơi tại cơ sở</CardDescription>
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
                                                        ? 'border-emerald-500/40 bg-emerald-500/10 text-foreground shadow-2xs'
                                                        : 'border-dashed border-border text-muted-foreground hover:bg-muted/40'
                                                )}
                                            >
                                                <span className="flex items-center gap-2 font-semibold">
                                                    {has ? (
                                                        <Check className="size-4 text-emerald-600 shrink-0" />
                                                    ) : (
                                                        <span className="size-4 rounded-full border border-muted-foreground/40 shrink-0" />
                                                    )}
                                                    <span>{f.name}</span>
                                                </span>
                                                <div className="flex items-center gap-2" onClick={(e) => e.stopPropagation()}>
                                                    {f.isCustom && (
                                                        <button
                                                            type="button"
                                                            onClick={(e) => handleRemoveCustomFacility(f, e)}
                                                            title="Xóa tiện ích tùy chỉnh này"
                                                            className="text-muted-foreground hover:text-destructive p-1 cursor-pointer"
                                                        >
                                                            <Trash2 className="size-3.5" />
                                                        </button>
                                                    )}
                                                    <Switch
                                                        checked={has}
                                                        onCheckedChange={(checked) => handleToggleFacility(f, checked)}
                                                        aria-label={`Bật tiện ích ${f.name}`}
                                                    />
                                                </div>
                                            </div>
                                        );
                                    })}
                                </div>

                                {/* Form thêm tiện ích mới */}
                                <form onSubmit={handleAddCustomFacility} className="flex flex-col sm:flex-row items-stretch sm:items-center gap-2 pt-2 border-t border-border">
                                    <Input
                                        placeholder="Thêm tiện ích khác (VD: Tủ đồ cá nhân, Camera Highlight, Trọng tài...)"
                                        value={newFacilityName}
                                        onChange={(e) => setNewFacilityName(e.target.value)}
                                        className="h-9 text-xs sm:max-w-md"
                                    />
                                    <Button type="submit" size="sm" variant="secondary" className="h-9 text-xs font-semibold cursor-pointer shrink-0">
                                        <Plus className="size-3.5 mr-1" /> Thêm tiện ích
                                    </Button>
                                </form>
                            </CardContent>
                        </Card>
                        </fieldset>
                    </TabsContent>

                    {/* Tab: Đánh giá */}
                    <TabsContent value="reviews">
                        <Card>
                            <CardHeader>
                                <CardTitle>Đánh giá của khách</CardTitle>
                                <CardDescription>{venueReviews.length} lượt nhận xét từ cộng đồng người chơi</CardDescription>
                            </CardHeader>
                            <CardContent className="flex flex-col divide-y">
                                {venueReviews.length === 0 ? (
                                    <p className="text-sm text-muted-foreground py-4">Chưa có đánh giá nào cho cơ sở này.</p>
                                ) : (
                                    venueReviews.map((r) => {
                                        const u = findUser(r.userId);
                                        const c = courtList.find((x) => x.id === r.courtId);
                                        return (
                                            <div key={r.id} className="flex gap-3 py-3 first:pt-0 last:pb-0">
                                                <Avatar className="size-9">
                                                    <AvatarFallback className="bg-accent text-xs font-semibold text-accent-foreground">
                                                        {initials(u?.fullName ?? 'KH')}
                                                    </AvatarFallback>
                                                </Avatar>
                                                <div className="flex flex-1 flex-col gap-1">
                                                    <div className="flex flex-wrap items-center gap-2">
                                                        <span className="text-sm font-medium">{u?.fullName || 'Khách hàng'}</span>
                                                        <span className="text-xs text-muted-foreground">• {c?.name || 'Sân tập'} • {r.createdAt}</span>
                                                        <Stars value={r.rating} className="ml-auto" />
                                                    </div>
                                                    <p className="text-sm text-pretty">{r.comment}</p>
                                                    {r.replied ? (
                                                        <span className="text-xs text-success font-medium">Đã phản hồi</span>
                                                    ) : (
                                                        <Button variant="link" size="xs" className="w-fit px-0 text-xs">
                                                            Phản hồi
                                                        </Button>
                                                    )}
                                                </div>
                                            </div>
                                        );
                                    })
                                )}
                            </CardContent>
                        </Card>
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
                title={editingCourt ? `Sửa thông tin sân: ${editingCourt.name}` : `Thêm sân tập mới vào ${venue.name}`}
                initialValues={editingCourt}
                fields={courtFields}
                onSubmit={handleCourtSubmit}
            />

            {/* Dialog Modal: Cấu hình lịch & bảng giá tuần cho sân */}
            <Dialog open={!!configuringCourt} onOpenChange={(open) => !open && setConfiguringCourt(null)}>
                <DialogContent className="sm:max-w-4xl max-w-4xl w-full max-h-[90vh] flex flex-col p-0 overflow-hidden">
                    <div className="p-6 pb-3 border-b">
                        <DialogHeader>
                            <DialogTitle>Cấu hình lịch hoạt động & giá tuần: {configuringCourt?.name}</DialogTitle>
                            <DialogDescription>
                                Cài đặt giờ mở/đóng cửa và bảng giá chi tiết từng thứ trong tuần (Thứ 2 đến CN, cuối tuần) cho sân này.
                            </DialogDescription>
                        </DialogHeader>
                    </div>
                    <div className="flex-1 overflow-y-auto p-6 min-h-0">
                    {configuringCourt && (
                        <CourtConfiguration
                            courtId={configuringCourt.id}
                            onSaved={() => {
                                reloadData();
                                setConfiguringCourt(null);
                            }}
                        />
                    )}
                    </div>
                </DialogContent>
            </Dialog>
        </>
    );
}
