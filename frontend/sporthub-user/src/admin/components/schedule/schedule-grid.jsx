import { buildCourtTimeline, courtTimelineSlots, slotMinutes, pricedSelection, gridCellState, venueDate, venueTime, shiftVenueDate, isCurrentVenueSlot, timelineFocusIndex, configuredPeakSlotIds } from '@/services/court-contract.mjs';
import { useState, useEffect, useRef, useMemo } from 'react';
import { useSearchParams } from 'react-router-dom';
import { ChevronLeft, ChevronRight, Lock, Clock, Check, } from 'lucide-react';
import { TimeSlotManager } from '@/admin/components/schedule/time-slot-manager';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { StatusBadge, bookingStatusMeta } from '@/components/shared';
import { apiError, getAssignedVenues, getOperationalCourts, getOwnerVenues, getOwnerCourts, getAvailability, getCourtBaseSlots, getCourtSchedule, reserveCourt, formatVND } from '@/services/venueService';
import { showToast } from '@/services/toast';
import { cn } from '@/services/utils';

const dayNames = ['CN', 'T2', 'T3', 'T4', 'T5', 'T6', 'T7'];

function formatDateDisplay(date) {
  const [year, month, day] = date.split('-');
  const weekday = new Date(`${date}T00:00:00Z`).getUTCDay();
  return `${dayNames[weekday]}, ${day}/${month}/${year}`;
}

export function ScheduleGrid({ staffOnly = false }) {
  const [venuesList, setVenuesList] = useState([]);
  const [searchParams, setSearchParams] = useSearchParams();
  const venueId = searchParams.get('venueId') || '';
  const [isLoadingVenues, setIsLoadingVenues] = useState(true);
  const [venueLoadError, setVenueLoadError] = useState(false);
  const [gridErrors, setGridErrors] = useState({});
  const gridError = Object.values(gridErrors).filter(Boolean).join(' ');
  const [loadingCourts, setLoadingCourts] = useState(false);
  const [loadingSlots, setLoadingSlots] = useState(true);
  const [revision, setRevision] = useState(0);
  const setVenueId = (value) => {
    if (value == null || value === '') return;
    setSearchParams(current => {
      const next = new URLSearchParams(current);
      next.set('venueId', String(value));
      return next;
    }, { replace: true });
  };
  const [currentDate, setCurrentDate] = useState(() => venueDate());
  const [courtsList, setCourtsList] = useState([]);
  const [timeSlotsList, setTimeSlotsList] = useState([]);
  const [courtSlotRows, setCourtSlotRows] = useState({});
  const [courtAvailability, setCourtAvailability] = useState({});
  const [courtSchedules, setCourtSchedules] = useState({});
  const [courtPeakSlots, setCourtPeakSlots] = useState({});
  const [courtPeakUnknownSlots, setCourtPeakUnknownSlots] = useState({});
  const [availabilityDate, setAvailabilityDate] = useState('');
  const [bookingsMap, setBookingsMap] = useState({});

  // Chọn khung giờ liên tiếp (Single click hoặc Drag)
  const [selectedCourt, setSelectedCourt] = useState(null);
  const [selectedSlotIndices, setSelectedSlotIndices] = useState([]); // mảng các index trong timeSlotsList
  const [isBookingModalOpen, setIsBookingModalOpen] = useState(false);

  // Kéo thả chuột (Drag-to-select)
  const [isDragging, setIsDragging] = useState(false);
  const [dragCourtId, setDragCourtId] = useState(null);
  const [dragStartIndex, setDragStartIndex] = useState(null);
  const [dragCurrentIndex, setDragCurrentIndex] = useState(null);

  // Form tạo phiếu
  const [customerInfo, setCustomerInfo] = useState('');
  const [voucherCode, setVoucherCode] = useState('');
  const [isSubmitting, setIsSubmitting] = useState(false);
  const [isTimeSlotModalOpen, setIsTimeSlotModalOpen] = useState(false);
  const [colWidth, setColWidth] = useState(100); // 100px mỗi ô 30p để hiển thị trọn vẹn "06:00 - 06:30"
  const timelineScrollRef = useRef(null);
  const timelineScopeRef = useRef('');

  // Thời gian hiện tại theo thời gian thực (cập nhật mỗi 30s)
  const [now, setNow] = useState(() => Date.now());
  const nowTimeStr = venueTime(now);

  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 30000);
    return () => clearInterval(timer);
  }, []);

  const dateIso = currentDate;
  const dateDisplay = formatDateDisplay(dateIso);
  const isToday = dateIso === venueDate(now);
  const courtsWithUnknownPeak = courtsList.filter(court => courtPeakUnknownSlots[court.id]?.size > 0);

  const focusSlotIndex = timelineFocusIndex(timeSlotsList, dateIso, now);

  // Cuộn ngang đưa khung giờ hiện tại ra vị trí đầu tiên
  const scrollToCurrentTime = (smooth = true) => {
    if (!timelineScrollRef.current) return;
    const scrollPos = Math.max(0, focusSlotIndex * colWidth);
    timelineScrollRef.current.scrollTo({
      left: scrollPos,
      behavior: smooth ? 'smooth' : 'auto',
    });
  };

  useEffect(() => {
    const timeline = timelineScrollRef.current;
    if (!timeline || loadingCourts || loadingSlots || availabilityDate !== dateIso || !timeSlotsList.length) return;
    const scope = `${venueId}|${dateIso}|${colWidth}|${timeSlotsList.map(slot => slot.id).join(',')}`;
    const left = focusSlotIndex * colWidth;
    const visibleWidth = Math.max(colWidth, timeline.clientWidth - 160);
    if (timelineScopeRef.current !== scope || (isToday
      && (left < timeline.scrollLeft || left + colWidth > timeline.scrollLeft + visibleWidth))) {
      timeline.scrollTo({ left, behavior: 'auto' });
    }
    timelineScopeRef.current = scope;
  }, [venueId, dateIso, colWidth, loadingCourts, loadingSlots, availabilityDate, timeSlotsList, focusSlotIndex, isToday]);

  const reloadSlots = () => setRevision(value => value + 1);

  // 1. Load danh sách cơ sở từ API thật
  useEffect(() => {
    let active = true;
    setIsLoadingVenues(true);
    setVenueLoadError(false);
    (staffOnly ? getAssignedVenues() : getOwnerVenues())
      .then((data) => {
        if (!active) return;
        if (!Array.isArray(data)) throw new Error('Invalid venue list');
        setVenuesList(data);
      })
      .catch(error => {
        if (!active) return;
        setVenueLoadError(apiError(error));
      })
      .finally(() => {
        if (active) setIsLoadingVenues(false);
      });
    return () => {
      active = false;
    };
  }, [revision, staffOnly]);

  useEffect(() => {
    if (isLoadingVenues || venueId || venuesList.length === 0) return;
    setSearchParams(current => {
      const next = new URLSearchParams(current);
      next.set('venueId', String(venuesList[0].id));
      return next;
    }, { replace: true });
  }, [isLoadingVenues, venueId, venuesList, setSearchParams]);

  // 3. Khi venueId thay đổi, load danh sách sân của cơ sở đó
  useEffect(() => {
    setCourtsList([]);
    setSelectedSlotIndices([]);
    setSelectedCourt(null);
    setCourtAvailability({});
    setCourtSchedules({});
    setCourtPeakSlots({});
    setCourtPeakUnknownSlots({});
    setAvailabilityDate('');
    setBookingsMap({});
    if (isLoadingVenues || !venuesList.some(item => String(item.id) === venueId)
      || !Number.isInteger(Number(venueId)) || Number(venueId) <= 0) return;
    let active = true;

    setLoadingCourts(true);
    setGridErrors(errors => ({ ...errors, courts: '' }));
    (staffOnly ? getOperationalCourts({ venueId: Number(venueId) }) : getOwnerCourts(Number(venueId)))
      .then((courts) => {
        if (!active || !Array.isArray(courts)) return;
        courts.sort((a, b) => a.name.localeCompare(b.name, undefined, { numeric: true }));
        setCourtsList(courts);
        setSelectedSlotIndices([]);
        setSelectedCourt(null);
      })
      .catch(error => { if (active) setGridErrors(errors => ({ ...errors, courts: apiError(error) })); })
      .finally(() => { if (active) setLoadingCourts(false); });

    return () => {
      active = false;
    };
  }, [venueId, isLoadingVenues, venuesList, revision, staffOnly]);

  // 4. Khi courtsList hoặc currentDate thay đổi, load trạng thái phòng trống từng sân từ API
  useEffect(() => {
    setTimeSlotsList([]);
    setCourtSlotRows({});
    setSelectedSlotIndices([]);
    setSelectedCourt(null);
    if (courtsList.length === 0 || !dateIso) {
      setLoadingSlots(false);
      return;
    }
    let active = true;
    setLoadingSlots(true);
    setCourtAvailability({});
    setCourtSchedules({});
    setCourtPeakSlots({});
    setCourtPeakUnknownSlots({});
    setAvailabilityDate('');
    setBookingsMap({});

    setGridErrors(errors => ({ ...errors, availability: '' }));
    const promises = courtsList.map(async (court) => {
      const read = async (request) => {
        try {
          return await request();
        } catch (error) {
          if (active) setGridErrors(errors => ({ ...errors, availability: apiError(error) }));
          return null;
        }
      };
      const [baseSlots, slots, schedule] = await Promise.all([
        read(() => getCourtBaseSlots(court.id, dateIso)),
        read(() => getAvailability(court.id, dateIso)),
        staffOnly ? null : read(async () => {
          const data = await getCourtSchedule(court.id);
          if (!Array.isArray(data)) throw new Error('Dữ liệu lịch hoạt động không hợp lệ.');
          return data;
        })
      ]);
      return { courtId: court.id, baseSlots, slots, schedule };
    });

    Promise.all(promises).then((results) => {
      if (!active) return;
      const availMap = {};
      const scheduleMap = {};
      results.forEach(({ courtId, slots, schedule }) => {
        if (Array.isArray(slots)) {
          availMap[courtId] = slots;
          scheduleMap[courtId] = schedule;
        }
      });
      const peakMap = Object.fromEntries(results.map(row => [row.courtId, configuredPeakSlotIds(row.baseSlots ?? row.slots)]));
      setCourtPeakSlots(peakMap);
      const unknownMap = Object.fromEntries(results.map(row => [row.courtId,
        new Set((row.baseSlots ?? row.slots ?? []).filter(slot => typeof slot.isPeak !== 'boolean').map(slot => slot.timeSlotId))]));
      setCourtPeakUnknownSlots(unknownMap);
      const timeline = buildCourtTimeline(results);
      setTimeSlotsList(timeline);
      setCourtSlotRows(Object.fromEntries(results.map(row => [
        row.courtId, courtTimelineSlots(row, timeline),
      ])));
      setLoadingSlots(false);
      setCourtAvailability(availMap);
      setCourtSchedules(scheduleMap);
      setAvailabilityDate(dateIso);
      setSelectedSlotIndices([]);
      setSelectedCourt(null);
    });

    return () => {
      active = false;
    };
  }, [courtsList, dateIso, revision, staffOnly]);

  const venue = venuesList.find((item) => String(item.id) === venueId);
  const venueLabel = isLoadingVenues
    ? 'Đang tải cơ sở...'
    : venueLoadError
      ? 'Không thể tải cơ sở'
      : venuesList.length === 0
        ? 'Chưa có cơ sở'
        : venue?.name?.trim() || 'Cơ sở không xác định';

  const slotsFor = court => courtSlotRows[court.id] || [];

  // Helper tìm thông tin đặt sân cho 1 ô (court, slot)
  const cellFor = (court, slot) => {
    const key = `${dateIso}_${court.id}_${slot.id}`;
    if (bookingsMap[key]) return bookingsMap[key];

    return gridCellState(slot, availabilityDate === dateIso ? courtAvailability[court.id] : null,
      dateIso, now, courtSchedules[court.id]);
  };

  // Tính tỷ lệ lấp sân
  const activeCourts = courtsList.filter((c) => (c.status || 'AVAILABLE').toUpperCase() !== 'INACTIVE');
  const bookedCount = activeCourts.reduce((sum, c) => {
    return sum + slotsFor(c).filter((s) => ['occupied', 'pending', 'confirmed'].includes(cellFor(c, s)?.status)).length;
  }, 0);
  const totalCapacity = activeCourts.reduce((sum, court) => sum + slotsFor(court).length, 0);
  const occupancy = totalCapacity ? Math.round((bookedCount / totalCapacity) * 100) : 0;

  // Điều hướng ngày
  const handlePrevDay = () => {
    setCurrentDate((prev) => shiftVenueDate(prev, -1));
  };

  const handleNextDay = () => {
    setCurrentDate((prev) => shiftVenueDate(prev, 1));
  };

  const handleToday = () => {
    setCurrentDate(venueDate());
  };

  // Click vào 1 ô: Cho phép chọn dải khung giờ liên tiếp sát nhau
  const handleCellClick = (court, slotIndex) => {
    if (staffOnly) return;
    const slot = slotsFor(court)[slotIndex];
    if (!slot) return;
    const booking = cellFor(court, slot);
    if (booking) return; // Khung giờ đã có người đặt

    // Nếu chưa chọn sân nào hoặc đổi sang sân khác -> Bắt đầu chọn tại ô này
    if (!selectedCourt || selectedCourt.id !== court.id || selectedSlotIndices.length === 0) {
      setSelectedCourt(court);
      setSelectedSlotIndices([slotIndex]);
      return;
    }

    // Đang chọn trên cùng 1 sân:
    // Nếu chỉ có 1 ô và bấm lại chính ô đó -> Bỏ chọn
    if (selectedSlotIndices.length === 1 && selectedSlotIndices[0] === slotIndex) {
      setSelectedSlotIndices([]);
      setSelectedCourt(null);
      return;
    }

    const minIdx = Math.min(...selectedSlotIndices);
    const maxIdx = Math.max(...selectedSlotIndices);

    // Bấm vào ô sát mép sau -> Mở rộng thêm 1 khung giờ liên tiếp
    if (slot.start === slotsFor(court)[maxIdx].end) {
      setSelectedSlotIndices([...selectedSlotIndices, slotIndex].sort((a, b) => a - b));
      return;
    }

    // Bấm vào ô sát mép trước -> Mở rộng thêm 1 khung giờ liên tiếp
    if (slot.end === slotsFor(court)[minIdx].start) {
      setSelectedSlotIndices([slotIndex, ...selectedSlotIndices].sort((a, b) => a - b));
      return;
    }

    // Bấm vào chính mép -> Thu hẹp bớt 1 ô
    if (slotIndex === maxIdx) {
      setSelectedSlotIndices(selectedSlotIndices.filter((i) => i !== slotIndex));
      return;
    }
    if (slotIndex === minIdx) {
      setSelectedSlotIndices(selectedSlotIndices.filter((i) => i !== slotIndex));
      return;
    }

    // Bấm vào một ô khác trên cùng sân -> Chọn trọn vẹn dải liên tiếp từ min/max đến ô đó
    setSelectedSlotIndices([slotIndex]);

  };

  // Kéo thả chuột chọn dải liên tiếp
  const handleMouseDown = (court, slotIndex, e) => {
    if (staffOnly) return;
    if (e.button !== 0) return;
    const slot = slotsFor(court)[slotIndex];
    if (!slot || cellFor(court, slot)) return;

    setIsDragging(true);
    setDragCourtId(court.id);
    setDragStartIndex(slotIndex);
    setDragCurrentIndex(slotIndex);
  };

  const handleMouseEnter = (court, slotIndex) => {
    if (!isDragging || dragCourtId !== court.id) return;
    setDragCurrentIndex(slotIndex);
  };

  const finishDrag = () => {
    if (!isDragging || dragCourtId === null || dragStartIndex === null || dragCurrentIndex === null) {
      setIsDragging(false);
      setDragCourtId(null);
      setDragStartIndex(null);
      setDragCurrentIndex(null);
      return;
    }

    const court = courtsList.find((c) => c.id === dragCourtId);
    if (!court) {
      setIsDragging(false);
      return;
    }

    const start = Math.min(dragStartIndex, dragCurrentIndex);
    const end = Math.max(dragStartIndex, dragCurrentIndex);

    if (start === end) {
      setIsDragging(false);
      setDragCourtId(null);
      setDragStartIndex(null);
      setDragCurrentIndex(null);
      handleCellClick(court, start);
      return;
    }

    // Chọn dải liên tiếp
    const validIndices = [];
    for (let i = start; i <= end; i++) {
      const b = cellFor(court, slotsFor(court)[i]);
      if (b) {
        if (validIndices.length === 0) {
          showToast('Khung giờ bắt đầu không khả dụng!', 'error');
          setIsDragging(false);
          setDragCourtId(null);
          setDragStartIndex(null);
          setDragCurrentIndex(null);
          return;
        }
        showToast(`Đã chọn ${validIndices.length} khung giờ liên tiếp trước ô không khả dụng.`, 'info');
        break;
      }
      validIndices.push(i);
    }

    try {
      pricedSelection(validIndices.map(index => slotsFor(court)[index]), courtAvailability[court.id], dateIso);
      setSelectedCourt(court);
      setSelectedSlotIndices(validIndices);
    } catch (error) {
      showToast(apiError(error), 'error');
    }

    setIsDragging(false);
    setDragCourtId(null);
    setDragStartIndex(null);
    setDragCurrentIndex(null);
  };

  useEffect(() => {
    const onWindowMouseUp = () => {
      if (isDragging) finishDrag();
    };
    window.addEventListener('mouseup', onWindowMouseUp);
    return () => window.removeEventListener('mouseup', onWindowMouseUp);
  }, [isDragging, dragCourtId, dragStartIndex, dragCurrentIndex, courtsList]);

  // Thông tin ca liên tiếp đang chọn
  const selectedSlots = useMemo(() => {
    if (!selectedCourt || selectedSlotIndices.length === 0) return [];
    return selectedSlotIndices.map((idx) => slotsFor(selectedCourt)[idx]).filter(Boolean);
  }, [selectedCourt, selectedSlotIndices, courtSlotRows]);

  const selectedRangeText = useMemo(() => {
    if (selectedSlots.length === 0) return '';
    const first = selectedSlots[0];
    const last = selectedSlots[selectedSlots.length - 1];
    return `${first.start} – ${last.end}`;
  }, [selectedSlots]);

  const totalMinutes = selectedSlots.reduce((sum, slot) => sum + slotMinutes(slot), 0);

  // Tính tiền dự tính cho dải liên tiếp
  const estimatedPrice = selectedSlots.reduce((sum, slot) => sum +
    (courtAvailability[selectedCourt?.id]?.find(item => item.timeSlotId === slot.id)?.price ?? 0), 0);

  // Xử lý tạo phiếu đặt sân & giữ chỗ cho toàn bộ dải khung giờ liên tiếp
  const handleCreateBooking = async () => {
    if (!selectedCourt || selectedSlots.length === 0) return;
    if (selectedSlots.some((slot) => cellFor(selectedCourt, slot))) {
      showToast('Khung giờ không còn khả dụng. Vui lòng chọn lại.', 'error');
      return;
    }
    setIsSubmitting(true);

    const cust = customerInfo.trim() || 'Khách vãng lai';

    try {
      const pricedSlots = pricedSelection(selectedSlots, courtAvailability[selectedCourt.id], dateIso);
      const validSlotIds = pricedSlots.map(slot => slot.id);
      const receipt = await reserveCourt(selectedCourt.id, {
        date: `${dateIso}T00:00:00`,
        timeSlotIds: validSlotIds,
        note: customerInfo ? `Khách: ${customerInfo}` : 'Đặt trực tiếp tại quầy',
        requestId: crypto.randomUUID(),
        expectedTotal: estimatedPrice,
      });

      setBookingsMap((prev) => {
        const next = { ...prev };
        selectedSlots.forEach((slot) => {
          const key = `${dateIso}_${selectedCourt.id}_${slot.id}`;
          next[key] = {
            id: receipt.bookingCode,
            customerName: cust,
            status: receipt.status.toLowerCase(),
            timeRange: selectedRangeText,
          };
        });
        return next;
      });

      showToast(`Đã tạo phiếu đặt sân ${selectedCourt.name} (${selectedRangeText}) thành công!`, 'success');
      setIsBookingModalOpen(false);
      setSelectedSlotIndices([]);
      setSelectedCourt(null);
      setCustomerInfo('');
    } catch (error) {
      showToast(apiError(error), 'error');
    } finally {
      setIsSubmitting(false);
    }
  };

  return (
    <div className="schedule-board flex min-w-0 flex-col gap-4">
      {(loadingCourts || loadingSlots) && <p role="status">Đang tải sân và khung giờ...</p>}
      {(gridError || venueLoadError) && <p role="alert">{gridError || venueLoadError} <Button onClick={reloadSlots}>Thử lại</Button></p>}
      {!loadingCourts && !loadingSlots && courtsWithUnknownPeak.length > 0 && (
        <div role="status" className="rounded-xl border border-warning/30 bg-warning/10 p-3 text-xs text-warning-text">
          <p>Chưa có cấu hình cao điểm đã lưu cho một số khung giờ của: {courtsWithUnknownPeak.map(court => court.name).join(', ')}.</p>
          <p>Mở Cơ sở → Cấu hình lịch &amp; giá, chọn giờ cao điểm rồi bấm Áp dụng bảng giá. Dữ liệu cũ chỉ có giá nên không thể tự xác định giờ cao điểm.</p>
          <Button type="button" variant="outline" size="sm" className="mt-2" onClick={reloadSlots}>Tải lại cấu hình cao điểm</Button>
        </div>
      )}
      {!loadingCourts && !loadingSlots && !gridError && (courtsList.length === 0 || timeSlotsList.length === 0) && <p>Chưa có sân hoặc khung giờ được cấu hình giá cho ngày này.</p>}
      <div className="schedule-toolbar flex flex-wrap items-center justify-between gap-3">
        <div className="schedule-controls flex min-w-0 flex-wrap items-center gap-2">
          {/* Select Cơ sở */}
          <Select value={venueId} onValueChange={setVenueId} disabled={isLoadingVenues || venuesList.length === 0}>
            <SelectTrigger className="w-60 bg-card" aria-label="Chọn cơ sở">
              <SelectValue>{venueLabel}</SelectValue>
            </SelectTrigger>
            <SelectContent>
              {venuesList.map((v) => (
                <SelectItem key={v.id} value={String(v.id)} label={v.name?.trim() || 'Cơ sở không xác định'}>
                  {v.name?.trim() || 'Cơ sở không xác định'}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>

          {/* Dải chọn ngày */}
          <div className="flex items-center rounded-lg border bg-card">
            <Button variant="ghost" size="icon" aria-label="Ngày trước" onClick={handlePrevDay} className="cursor-pointer">
              <ChevronLeft className="size-4" />
            </Button>
            <span className="px-2 font-mono text-sm font-medium">{dateDisplay}</span>
            <Button variant="ghost" size="icon" aria-label="Ngày sau" onClick={handleNextDay} className="cursor-pointer">
              <ChevronRight className="size-4" />
            </Button>
          </div>

          <Button variant="outline" size="sm" className="bg-card cursor-pointer" onClick={handleToday}>
            Hôm nay
          </Button>

          {/* Nút Cuộn nhanh đến Giờ hiện tại */}
          {isToday && (
            <Button
              variant="outline"
              size="sm"
              onClick={() => scrollToCurrentTime(true)}
              className="h-8 px-2.5 rounded-lg border-primary/40 text-primary hover:bg-primary/10 text-xs font-bold flex items-center gap-1.5 cursor-pointer shadow-2xs"
            >
              <span className="size-2 rounded-full bg-destructive animate-ping"></span>
              <span>Bây giờ ({nowTimeStr})</span>
            </Button>
          )}

          {!staffOnly && <Button
            variant="outline"
            size="sm"
            onClick={() => setIsTimeSlotModalOpen(true)}
            className="flex items-center gap-1.5 cursor-pointer bg-card border-border hover:bg-muted"
          >
            <Clock className="size-3.5 text-primary" /> Quản lý khung giờ
          </Button>}

          {/* Phóng to / Thu nhỏ ô lịch để không bị chi chít */}
          <div className="flex items-center gap-1 border border-border rounded-xl p-0.5 bg-card text-xs">
            <span className="text-[11px] font-bold text-muted-foreground px-2">Độ rộng ô:</span>
            <button
              type="button"
              className={cn("px-2.5 py-1 rounded-lg text-xs font-semibold cursor-pointer transition-colors", colWidth === 80 ? "bg-foreground text-background font-bold shadow-xs" : "hover:bg-muted text-foreground")}
              onClick={() => setColWidth(80)}
            >
              Gọn (80px)
            </button>
            <button
              type="button"
              className={cn("px-2.5 py-1 rounded-lg text-xs font-semibold cursor-pointer transition-colors", colWidth === 100 ? "bg-foreground text-background font-bold shadow-xs" : "hover:bg-muted text-foreground")}
              onClick={() => setColWidth(100)}
            >
              Chuẩn (100px)
            </button>
            <button
              type="button"
              className={cn("px-2.5 py-1 rounded-lg text-xs font-semibold cursor-pointer transition-colors", colWidth === 130 ? "bg-foreground text-background font-bold shadow-xs" : "hover:bg-muted text-foreground")}
              onClick={() => setColWidth(130)}
            >
              Rộng (130px)
            </button>
          </div>
        </div>

        {/* Legend & Thống kê */}
        <div className="schedule-legend flex flex-wrap items-center gap-4 text-xs text-muted-foreground">
          <span>
            Lấp sân: <span className="font-mono font-semibold text-foreground">{occupancy}%</span>
          </span>
          <span className="flex items-center gap-1.5">
            <span className="size-2.5 rounded-full bg-primary" /> Đã có lịch (đặt sân / sử dụng)
          </span>
          <span className="flex items-center gap-1.5">
            <span className="size-2.5 rounded-full border border-border" /> Còn trống
          </span>
          <span className="flex items-center gap-1.5">
            <span className="size-2.5 rounded-full bg-muted" /> Đã qua giờ
          </span>
          <span className="flex items-center gap-1.5">
            <span className="size-2.5 rounded-full bg-warning/10" /> Đang trong giờ / ca đã bắt đầu
          </span>
          <span className="flex items-center gap-1.5">
            <span className="size-2.5 rounded-full bg-warning/30" /> Chờ xác nhận
          </span>
          <span className="flex items-center gap-1.5">
            <span className="size-2.5 rounded-full bg-muted" /> Không mở bán / không khả dụng
          </span>
          <span className="flex items-center gap-1.5">
            <span className="size-2.5 rounded-full bg-muted" /> Chưa có giá
          </span>
          <span className="flex items-center gap-1.5">
            <span className="size-2.5 rounded-full bg-muted" /> Không có dữ liệu
          </span>
          <span className="flex items-center gap-1.5">
            <span className="size-2.5 rounded-full bg-primary" /> Đã xác nhận
          </span>
          <span className="flex items-center gap-1.5">
            <span className="size-2.5 rounded-full bg-warning/30" /> Đang chờ
          </span>
          <span className="flex items-center gap-1.5">
            <span className="size-2.5 rounded-full bg-primary" /> Đang chọn
          </span>
          <span className="flex items-center gap-1.5" title="Tiêu đề được đánh dấu khi ít nhất một sân có ca cao điểm.">
            <span className="schedule-peak-swatch size-2.5 rounded-full" /> Cao điểm (đã lưu)
          </span>
          <span className="flex items-center gap-1.5"><span className="size-2.5 rounded-full border border-dashed" /> Cao điểm chưa xác định (dữ liệu cũ)</span>
        </div>
      </div>

      {/* Grid Timeline Matrix */}
      <Card className="schedule-timeline min-w-0 gap-0 overflow-hidden rounded-[20px] border-border py-4 shadow-none">
        <CardContent className="schedule-timeline-scroll min-w-0 overflow-x-auto p-0" ref={timelineScrollRef}>
          <div
            className="schedule-matrix grid min-w-max text-xs"
            style={{ gridTemplateColumns: `160px repeat(${timeSlotsList.length}, ${colWidth}px)` }}
            role="grid"
            aria-label={`Lịch sân ${venue?.name || ''}`}
          >
            <div className="sticky left-0 z-20 border-b border-r bg-card px-3 py-2.5 font-bold text-foreground shadow-[2px_0_5px_-2px_rgba(0,0,0,0.06)]" role="columnheader">
              Sân / Giờ
            </div>
            {timeSlotsList.map((s, idx) => {
              const isCurrent = isCurrentVenueSlot(s, dateIso, now);

              return (
                <div
                  key={s.id}
                  role="columnheader"
                  data-time-slot-id={s.id}
                  data-current={isCurrent || undefined}
                  data-peak={s.peak || undefined}
                  data-peak-unknown={s.peakUnknown && !s.peak || undefined}
                  style={{ minWidth: `${colWidth}px`, width: `${colWidth}px` }}
                  className={cn(
                    'border-b border-r px-1 py-1.5 text-center font-mono whitespace-nowrap overflow-hidden text-xs transition-colors',
                    s.peak
                      ? 'schedule-peak-header font-extrabold'
                      : 'text-muted-foreground border-border/50 font-bold'
                  )}
                  title={isCurrent ? `Bây giờ (${s.label})` : s.label}
                >
                  <div className="flex flex-col items-center justify-center leading-tight">
                    {isCurrent && (
                      <span className="text-[9px] uppercase tracking-wider bg-primary text-primary-foreground font-black px-1.5 py-0.2 rounded-full flex items-center gap-1 mb-0.5">
                        <span className="size-1 rounded-full bg-white"></span>
                        Hiện tại
                      </span>
                    )}
                    <span>{s.label}</span>
                  </div>
                </div>
              );
            })}

            {courtsList.map((court) => (
              <CourtRow
                key={court.id}
                court={court}
                timeSlots={slotsFor(court)}
                peakSlotIds={courtPeakSlots[court.id]}
                unknownPeakSlotIds={courtPeakUnknownSlots[court.id]}
                cellFor={cellFor}
                selectedCourtId={selectedCourt?.id}
                selectedSlotIndices={selectedCourt?.id === court.id ? selectedSlotIndices : []}
                onCellClick={(idx) => handleCellClick(court, idx)}
                onMouseDown={(idx, e) => handleMouseDown(court, idx, e)}
                onMouseEnter={(idx) => handleMouseEnter(court, idx)}
                isDragging={isDragging}
                dragCourtId={dragCourtId}
                dragStartIndex={dragStartIndex}
                dragCurrentIndex={dragCurrentIndex}
                date={dateIso}
                now={now}
              />
            ))}

            {courtsList.length === 0 && (
              <div className="col-span-full py-12 text-center text-xs text-muted-foreground">
                Cơ sở này hiện chưa có sân nào trong CSDL. Vui lòng thêm sân trong trang chi tiết cơ sở.
              </div>
            )}
          </div>
        </CardContent>
      </Card>

      {/* THANH THAO TÁC NỔI KHI CHỌN KHUNG GIỜ LIÊN TIẾP */}
      {selectedCourt && selectedSlots.length > 0 && (
        <div className="sticky bottom-4 z-30 bg-card/95 backdrop-blur-md border border-primary/50 p-4 rounded-2xl shadow-xl flex flex-col sm:flex-row sm:items-center sm:justify-between gap-4 animate-in fade-in slide-in-from-bottom-2">
          <div className="flex items-center gap-3">
            <div className="size-10 rounded-xl bg-primary/15 text-primary flex items-center justify-center font-bold text-lg shrink-0">
              ⚡
            </div>
            <div className="space-y-0.5">
              <div className="flex items-center gap-2">
                <span className="font-extrabold text-sm text-foreground">
                  {selectedCourt.name}
                </span>
                <span className="text-[11px] font-bold px-2 py-0.5 rounded-full bg-primary/10 text-primary">
                  {totalMinutes} phút ({selectedSlots.length} khung giờ liên tiếp)
                </span>
              </div>
              <p className="text-xs text-muted-foreground font-mono">
                📅 {dateDisplay} · ⏰ Ca: <strong className="text-foreground">{selectedRangeText}</strong> · Tạm tính: <strong className="text-primary font-bold">{formatVND(estimatedPrice)}</strong>
              </p>
            </div>
          </div>

          <div className="flex items-center justify-end gap-2 shrink-0">
            <Button
              type="button"
              variant="outline"
              size="sm"
              onClick={() => {
                setSelectedSlotIndices([]);
                setSelectedCourt(null);
              }}
              className="cursor-pointer"
            >
              Hủy chọn
            </Button>
            <Button
              type="button"
              size="sm"
              onClick={() => setIsBookingModalOpen(true)}
              className="bg-primary hover:bg-primary/90 text-primary-foreground font-bold cursor-pointer shadow-xs"
            >
              Tạo phiếu đặt sân ({selectedRangeText})
            </Button>
          </div>
        </div>
      )}

      {/* Dialog: Tạo phiếu đặt sân cho dải khung giờ liên tiếp */}
      <Dialog open={isBookingModalOpen} onOpenChange={setIsBookingModalOpen}>
        <DialogContent className="sm:max-w-lg max-w-lg w-full">
          <DialogHeader>
            <DialogTitle>Tạo phiếu đặt sân</DialogTitle>
            <DialogDescription>
              {selectedCourt?.name} · {venue?.name} · Ca: {selectedRangeText} ({totalMinutes} phút) · {dateIso}
            </DialogDescription>
          </DialogHeader>
          <div className="grid gap-4 py-2">
            <div className="grid gap-2">
              <Label htmlFor="customer">Khách hàng</Label>
              <Input
                id="customer"
                value={customerInfo}
                onChange={(e) => setCustomerInfo(e.target.value)}
                placeholder="Số điện thoại hoặc tên khách..."
                autoFocus
              />
            </div>
            <div className="grid grid-cols-2 gap-3">
              <div className="grid gap-2">
                <Label>Khung giờ liên tiếp</Label>
                <div className="h-9 px-3 rounded-md border border-input bg-muted/50 font-mono text-xs flex items-center text-foreground font-bold">
                  {selectedRangeText} ({totalMinutes}p)
                </div>
              </div>
              <div className="grid gap-2">
                <Label htmlFor="voucher">Mã giảm giá</Label>
                <Input
                  id="voucher"
                  value={voucherCode}
                  onChange={(e) => setVoucherCode(e.target.value)}
                  placeholder="WELCOME10"
                  className="font-mono uppercase"
                />
              </div>
            </div>
            <div className="flex items-center justify-between rounded-md bg-muted px-3 py-2 text-sm">
              <span className="text-muted-foreground">Tạm tính ({selectedSlots.length} ô liên tiếp)</span>
              <span className="font-mono font-semibold text-primary text-base">
                {formatVND(estimatedPrice)}
              </span>
            </div>
          </div>
          <DialogFooter>
            <Button variant="outline" onClick={() => setIsBookingModalOpen(false)}>
              Hủy
            </Button>
            <Button
              onClick={handleCreateBooking}
              disabled={isSubmitting}
              className="bg-primary hover:bg-primary/90 text-primary-foreground cursor-pointer font-bold"
            >
              {isSubmitting ? 'Đang xử lý...' : `Tạo phiếu & giữ sân (${selectedRangeText})`}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      {/* Dialog: Quản lý khung giờ linh hoạt */}
      <Dialog open={isTimeSlotModalOpen} onOpenChange={setIsTimeSlotModalOpen}>
        <DialogContent className="sm:max-w-3xl max-w-3xl w-full max-h-[85vh] overflow-y-auto">
          <DialogHeader>
            <DialogTitle>Quản lý khung giờ sân (Linh hoạt theo môn / cơ sở)</DialogTitle>
            <DialogDescription>
              Thêm, chỉnh sửa hoặc ngừng áp dụng các khung giờ với độ dài tùy ý (1h, 1h30, 2h...) qua API.
            </DialogDescription>
          </DialogHeader>
          <TimeSlotManager onUpdated={reloadSlots} />
        </DialogContent>
      </Dialog>
    </div>
  );
}

function CourtRow({
  court,
  timeSlots,
  peakSlotIds,
  unknownPeakSlotIds,
  cellFor,
  selectedCourtId,
  selectedSlotIndices,
  onCellClick,
  onMouseDown,
  onMouseEnter,
  isDragging,
  dragCourtId,
  dragStartIndex,
  dragCurrentIndex,
  date,
  now,
}) {
  const statusUpper = (court.status || 'AVAILABLE').toUpperCase();
  const disabled = statusUpper === 'MAINTENANCE' || statusUpper === 'UNAVAILABLE' || statusUpper === 'INACTIVE';
  const isThisCourtFocused = selectedCourtId === court.id;

  return (
    <>
      <div className="sticky left-0 z-10 flex flex-col justify-center border-b border-r bg-card px-3 py-2 h-14 whitespace-nowrap shadow-[2px_0_5px_-2px_rgba(0,0,0,0.06)]" role="rowheader" style={{ gridColumn: 1 }}>
        <div className="flex items-center gap-1.5">
          {isThisCourtFocused && <span className="size-2 rounded-full bg-primary animate-pulse"></span>}
          <span className="text-sm font-bold truncate text-foreground">{court.name}</span>
        </div>
        <span className="text-[11px] text-muted-foreground truncate">{court.courtType || court.type || 'Sân tiêu chuẩn'}</span>
      </div>
      {timeSlots.map((slot, idx) => {
        const b = cellFor(court, slot);
        const prev = idx > 0 ? cellFor(court, timeSlots[idx - 1]) : undefined;
        const isStart = b && (!prev || prev.id !== b.id);
        const next = idx < timeSlots.length - 1 ? cellFor(court, timeSlots[idx + 1]) : undefined;
        const isEnd = b && (!next || next.id !== b.id);
        const pending = ['pending', 'waiting'].includes(b?.status);
        const isCurrentSlot = isCurrentVenueSlot(slot, date, now);
        const isPeak = peakSlotIds?.has(slot.id) === true;

        // Trạng thái chọn liên tiếp
        const isSelected = isThisCourtFocused && selectedSlotIndices.includes(idx);

        // Trạng thái kéo thả chuột liên tiếp
        const inDrag =
          isDragging &&
          dragCourtId === court.id &&
          dragStartIndex !== null &&
          dragCurrentIndex !== null &&
          idx >= Math.min(dragStartIndex, dragCurrentIndex) &&
          idx <= Math.max(dragStartIndex, dragCurrentIndex);

        return (
          <div
            key={slot.id}
            role="gridcell"
            data-time-slot-id={slot.id > 0 ? slot.id : undefined}
            style={{ gridColumn: `${slot.columnStart} / span ${slot.columnSpan}` }}
            data-current={isCurrentSlot || undefined}
            data-peak={isPeak || undefined}
            data-peak-unknown={unknownPeakSlotIds?.has(slot.id) || undefined}
            className={cn(
              'border-b border-r border-border/40 p-0.5 h-14 flex items-center justify-center transition-colors relative',
              isPeak && 'schedule-peak-cell'
            )}
          >
            {disabled ? (
              <div
                className="flex h-full w-full items-center justify-center rounded-md bg-muted/70 text-muted-foreground"
                title={statusUpper === 'MAINTENANCE' ? 'Bảo trì' : 'Đóng / Tạm ngưng'}
              >
                <Lock className="size-3.5" />
              </div>
            ) : b && ['past', 'in-progress', 'started', 'unknown', 'unavailable', 'no-price', 'occupied'].includes(b.status) ? (
              <div
                title={`${b.label} · ${slot.start} - ${slot.end}${b.detail ? ` · ${b.detail}` : ''}`}
                aria-label={`${court.name}: ${b.label}, ${slot.start} - ${slot.end}`}
                className={cn(
                  'flex h-full w-full items-center justify-center rounded-md px-1 text-center text-[10px] cursor-not-allowed',
                  isPeak && b.status !== 'occupied'
                    ? 'bg-transparent text-foreground'
                    : b.status === 'occupied'
                    ? 'bg-primary text-primary-foreground'
                    : ['in-progress', 'started'].includes(b.status)
                    ? 'bg-warning/10 text-warning-text'
                    : b.status === 'past'
                    ? 'bg-muted text-muted-foreground'
                    : 'bg-muted/70 text-muted-foreground'
                )}
              >
                {b.label}
              </div>
            ) : b ? (
              <button
                type="button"
                title={`${b.id} · ${b.customerName || 'Khách đặt sân'}`}
                className={cn(
                  'flex h-full w-full flex-col justify-center overflow-hidden px-1.5 text-left leading-tight transition-opacity hover:opacity-90',
                  pending
                    ? 'border border-warning bg-warning/30 text-warning-text'
                    : 'bg-primary text-primary-foreground',
                  isStart && 'rounded-l-md',
                  isEnd && 'rounded-r-md'
                )}
              >
                {isStart && (
                  <>
                    <span className="truncate text-[11px] font-semibold">{b.customerName || 'Khách đặt sân'}</span>
                    <span className="truncate font-mono text-[10px] opacity-80">{b.id}</span>
                  </>
                )}
              </button>
            ) : isSelected ? (
              <button
                type="button"
                onClick={() => onCellClick(idx)}
                title={`Đang chọn: ${court.name} · ${slot.start} - ${slot.end}`}
                className="flex h-full w-full items-center justify-center rounded-md bg-primary text-primary-foreground font-bold transition-all shadow-xs cursor-pointer hover:bg-primary/90"
              >
                <Check className="size-4 text-white" />
              </button>
            ) : inDrag ? (
              <div
                className="flex h-full w-full items-center justify-center rounded-md bg-info text-info-foreground font-bold transition-all shadow-xs scale-[1.02]"
              >
                ✓
              </div>
            ) : (
              <button
                type="button"
                onClick={() => onCellClick(idx)}
                onMouseDown={(e) => onMouseDown(idx, e)}
                onMouseEnter={() => onMouseEnter(idx)}
                aria-label={`Đặt ${court.name} lúc ${slot.label}`}
                title={`Bấm hoặc kéo chuột để chọn ${court.name} lúc ${slot.start} - ${slot.end}`}
                className="flex h-full w-full items-center justify-center rounded-md border border-dashed border-transparent font-mono text-xs text-muted-foreground/30 transition-all hover:border-primary/50 hover:bg-primary/10 hover:text-primary cursor-pointer"
              >
                +
              </button>
            )}
          </div>
        );
      })}
    </>
  );
}

export function SelectedBookingLegend() {
  return (
    <div className="flex flex-wrap gap-2">
      {Object.entries(bookingStatusMeta).map(([k, m]) => (
        <StatusBadge key={k} tone={m.tone}>
          {m.label}
        </StatusBadge>
      ))}
    </div>
  );
}
