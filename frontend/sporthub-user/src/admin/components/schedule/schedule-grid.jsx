import { useState, useEffect, useRef, useMemo } from 'react';
import { ChevronLeft, ChevronRight, Lock, Clock, Check, Plus, MousePointerClick, Calendar, Zap, AlertCircle } from 'lucide-react';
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
import { getOwnerVenues, getVenues, getOwnerCourts, getCourts, getTimeSlots, getAvailability, reserveCourt, formatVND } from '@/services/venueService';
import { showToast } from '@/services/toast';
import { cn } from '@/services/utils';

const dayNames = ['CN', 'T2', 'T3', 'T4', 'T5', 'T6', 'T7'];

function formatDateDisplay(d) {
  const dayName = dayNames[d.getDay()];
  const dd = String(d.getDate()).padStart(2, '0');
  const mm = String(d.getMonth() + 1).padStart(2, '0');
  const yyyy = d.getFullYear();
  return `${dayName}, ${dd}/${mm}/${yyyy}`;
}

function formatDateIso(d) {
  const yyyy = d.getFullYear();
  const mm = String(d.getMonth() + 1).padStart(2, '0');
  const dd = String(d.getDate()).padStart(2, '0');
  return `${yyyy}-${mm}-${dd}`;
}

// Sinh dải khung giờ chuẩn liên tục 30 phút, tuyệt đối KHÔNG bị trùng hay lặp mốc giờ (05:00 đến 23:00)
function buildContinuousSlots(apiSlots = [], startHour = 5, endHour = 23) {
  const slots = [];
  for (let h = startHour; h < endHour; h++) {
    const hStr = String(h).padStart(2, '0');
    const hNextStr = String(h + 1).padStart(2, '0');

    // Nửa đầu: :00 - :30
    const start1 = `${hStr}:00`;
    const end1 = `${hStr}:30`;
    const db1 = apiSlots.find(
      (ts) => String(ts.startTime || '').slice(0, 5) === start1 && String(ts.endTime || '').slice(0, 5) === end1
    ) || apiSlots.find((ts) => String(ts.startTime || '').slice(0, 5) === start1);

    slots.push({
      id: db1?.id || slots.length + 1,
      start: start1,
      end: end1,
      label: `${start1} - ${end1}`,
      peak: h >= 17 && h < 21,
    });

    // Nửa sau: :30 - :00
    const start2 = `${hStr}:30`;
    const end2 = `${hNextStr}:00`;
    const db2 = apiSlots.find(
      (ts) => String(ts.startTime || '').slice(0, 5) === start2 && String(ts.endTime || '').slice(0, 5) === end2
    ) || apiSlots.find((ts) => String(ts.startTime || '').slice(0, 5) === start2);

    slots.push({
      id: db2?.id || slots.length + 1,
      start: start2,
      end: end2,
      label: `${start2} - ${end2}`,
      peak: h >= 17 && h < 21,
    });
  }
  return slots;
}

const defaultContinuousSlots = buildContinuousSlots([], 5, 23);

export function ScheduleGrid() {
  const [venuesList, setVenuesList] = useState([]);
  const [venueId, setVenueId] = useState('');
  const [currentDate, setCurrentDate] = useState(() => new Date());
  const [courtsList, setCourtsList] = useState([]);
  const [timeSlotsList, setTimeSlotsList] = useState(defaultContinuousSlots);
  const [courtAvailability, setCourtAvailability] = useState({});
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

  // Thời gian hiện tại theo thời gian thực (cập nhật mỗi 30s)
  const [nowTimeStr, setNowTimeStr] = useState(() => {
    const now = new Date();
    return `${String(now.getHours()).padStart(2, '0')}:${String(now.getMinutes()).padStart(2, '0')}`;
  });

  useEffect(() => {
    const timer = setInterval(() => {
      const now = new Date();
      setNowTimeStr(`${String(now.getHours()).padStart(2, '0')}:${String(now.getMinutes()).padStart(2, '0')}`);
    }, 30000);
    return () => clearInterval(timer);
  }, []);

  const dateIso = formatDateIso(currentDate);
  const dateDisplay = formatDateDisplay(currentDate);
  const isToday = dateIso === formatDateIso(new Date());

  // Tìm index của khung giờ trùng với giờ hiện tại trong timeSlotsList
  const currentSlotIndex = useMemo(() => {
    return timeSlotsList.findIndex((s) => nowTimeStr >= s.start && nowTimeStr < s.end);
  }, [timeSlotsList, nowTimeStr]);

  // Cuộn ngang đưa khung giờ hiện tại ra vị trí đầu tiên
  const scrollToCurrentTime = (smooth = true) => {
    if (!timelineScrollRef.current) return;
    let targetIdx = currentSlotIndex;
    if (targetIdx === -1) {
      if (nowTimeStr < (timeSlotsList[0]?.start || '05:00')) targetIdx = 0;
      else targetIdx = Math.max(0, timeSlotsList.length - 1);
    }
    const scrollPos = Math.max(0, targetIdx * colWidth);
    timelineScrollRef.current.scrollTo({
      left: scrollPos,
      behavior: smooth ? 'smooth' : 'auto',
    });
  };

  // Tự động cuộn đến khung giờ hiện tại khi mở ngày hôm nay
  useEffect(() => {
    if (timelineScrollRef.current) {
      const timer = setTimeout(() => {
        if (isToday) {
          scrollToCurrentTime(true);
        } else {
          timelineScrollRef.current?.scrollTo({ left: 0, behavior: 'smooth' });
        }
      }, 150);
      return () => clearTimeout(timer);
    }
  }, [currentDate, isToday, colWidth, timeSlotsList]);

  // Nạp TimeSlots chuẩn không trùng lặp
  const reloadSlots = () => {
    getTimeSlots()
      .then((data) => {
        if (!Array.isArray(data)) return;
        const continuous = buildContinuousSlots(data, 5, 23);
        setTimeSlotsList(continuous);
      })
      .catch(() => {});
  };

  // 1. Load danh sách cơ sở từ API thật
  useEffect(() => {
    let active = true;
    getOwnerVenues()
      .catch(() => getVenues())
      .then((data) => {
        if (!active || !Array.isArray(data)) return;
        setVenuesList(data);
        if (data.length > 0 && !venueId) {
          setVenueId(String(data[0].id));
        }
      });
    return () => {
      active = false;
    };
  }, []);

  // 2. Load TimeSlots từ Backend API
  useEffect(() => {
    reloadSlots();
  }, []);

  // 3. Khi venueId thay đổi, load danh sách sân của cơ sở đó
  useEffect(() => {
    if (!venueId) return;
    let active = true;

    getOwnerCourts(Number(venueId))
      .catch(() => getCourts({ venueId: Number(venueId) }))
      .then((courts) => {
        if (!active || !Array.isArray(courts)) return;
        courts.sort((a, b) => a.name.localeCompare(b.name, undefined, { numeric: true }));
        setCourtsList(courts);
        setSelectedSlotIndices([]);
        setSelectedCourt(null);
      });

    return () => {
      active = false;
    };
  }, [venueId]);

  // 4. Khi courtsList hoặc currentDate thay đổi, load trạng thái phòng trống từng sân từ API
  useEffect(() => {
    if (courtsList.length === 0 || !dateIso) return;
    let active = true;

    const promises = courtsList.map((c) =>
      getAvailability(c.id, dateIso)
        .then((slots) => ({ courtId: c.id, slots }))
        .catch(() => ({ courtId: c.id, slots: [] }))
    );

    Promise.all(promises).then((results) => {
      if (!active) return;
      const availMap = {};
      results.forEach(({ courtId, slots }) => {
        if (Array.isArray(slots)) {
          availMap[courtId] = slots;
        }
      });
      setCourtAvailability(availMap);
      setSelectedSlotIndices([]);
      setSelectedCourt(null);
    });

    return () => {
      active = false;
    };
  }, [courtsList, dateIso]);

  const venue = venuesList.find((v) => String(v.id) === String(venueId)) || venuesList[0];

  // Helper tìm thông tin đặt sân cho 1 ô (court, slot)
  const cellFor = (court, slot) => {
    const key = `${court.id}_${slot.id}`;
    if (bookingsMap[key]) return bookingsMap[key];

    // Kiểm tra availability từ backend
    const courtSlots = courtAvailability[court.id] || [];
    const match = courtSlots.find((s) => {
      const sStart = String(s.startTime || '').slice(0, 5);
      const sEnd = String(s.endTime || '').slice(0, 5);
      if (sStart && sEnd) {
        return sStart <= slot.start && sEnd >= slot.end;
      }
      return (s.timeSlotId || s.id) === slot.id;
    });

    if (match && !match.isAvailable) {
      return {
        id: `BK${court.id}_${match.timeSlotId || match.id || slot.start}`,
        customerName: match.note || 'Khách đặt sân',
        status: 'confirmed',
      };
    }
    return undefined;
  };

  // Tính tỷ lệ lấp sân
  const activeCourts = courtsList.filter((c) => (c.status || 'AVAILABLE').toUpperCase() !== 'INACTIVE');
  const bookedCount = activeCourts.reduce((sum, c) => {
    return sum + timeSlotsList.filter((s) => cellFor(c, s)).length;
  }, 0);
  const totalCapacity = activeCourts.length * timeSlotsList.length;
  const occupancy = totalCapacity ? Math.round((bookedCount / totalCapacity) * 100) : 0;

  // Điều hướng ngày
  const handlePrevDay = () => {
    setCurrentDate((prev) => new Date(prev.getTime() - 86400000));
  };

  const handleNextDay = () => {
    setCurrentDate((prev) => new Date(prev.getTime() + 86400000));
  };

  const handleToday = () => {
    setCurrentDate(new Date());
  };

  // Click vào 1 ô: Cho phép chọn dải khung giờ liên tiếp sát nhau
  const handleCellClick = (court, slotIndex) => {
    const slot = timeSlotsList[slotIndex];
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
    if (slotIndex === maxIdx + 1) {
      setSelectedSlotIndices([...selectedSlotIndices, slotIndex].sort((a, b) => a - b));
      return;
    }

    // Bấm vào ô sát mép trước -> Mở rộng thêm 1 khung giờ liên tiếp
    if (slotIndex === minIdx - 1) {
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
    const startRange = Math.min(minIdx, slotIndex);
    const endRange = Math.max(maxIdx, slotIndex);
    const newRange = [];
    for (let i = startRange; i <= endRange; i++) {
      const b = cellFor(court, timeSlotsList[i]);
      if (b) {
        showToast('Không thể chọn dải này vì có khung giờ ở giữa đã có người đặt trước!', 'error');
        return;
      }
      newRange.push(i);
    }
    setSelectedSlotIndices(newRange);
  };

  // Kéo thả chuột chọn dải liên tiếp
  const handleMouseDown = (court, slotIndex, e) => {
    if (e.button !== 0) return;
    const slot = timeSlotsList[slotIndex];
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
      const b = cellFor(court, timeSlotsList[i]);
      if (b) {
        if (validIndices.length === 0) {
          showToast('Khung giờ bắt đầu không khả dụng!', 'error');
          setIsDragging(false);
          setDragCourtId(null);
          setDragStartIndex(null);
          setDragCurrentIndex(null);
          return;
        }
        showToast(`Đã chọn ${validIndices.length} khung giờ liên tiếp trước ô đã đặt.`, 'info');
        break;
      }
      validIndices.push(i);
    }

    setSelectedCourt(court);
    setSelectedSlotIndices(validIndices);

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
    return selectedSlotIndices.map((idx) => timeSlotsList[idx]).filter(Boolean);
  }, [selectedCourt, selectedSlotIndices, timeSlotsList]);

  const selectedRangeText = useMemo(() => {
    if (selectedSlots.length === 0) return '';
    const first = selectedSlots[0];
    const last = selectedSlots[selectedSlots.length - 1];
    return `${first.start} – ${last.end}`;
  }, [selectedSlots]);

  const totalMinutes = selectedSlots.length * 30;

  // Tính tiền dự tính cho dải liên tiếp
  const estimatedPrice = useMemo(() => {
    if (!selectedCourt || selectedSlots.length === 0) return 0;
    const baseHourPrice = selectedCourt.basePrice || selectedCourt.minPrice || 150000;
    const peakHourPrice = selectedCourt.peakPrice || Math.round(baseHourPrice * 1.3);
    return selectedSlots.reduce((sum, slot) => {
      const pricePerHalfHour = (slot.peak ? peakHourPrice : baseHourPrice) / 2;
      return sum + Math.round(pricePerHalfHour);
    }, 0);
  }, [selectedCourt, selectedSlots]);

  // Xử lý tạo phiếu đặt sân & giữ chỗ cho toàn bộ dải khung giờ liên tiếp
  const handleCreateBooking = async () => {
    if (!selectedCourt || selectedSlots.length === 0) return;
    setIsSubmitting(true);

    const bookingId = `BK${Date.now().toString().slice(-4)}`;
    const cust = customerInfo.trim() || 'Khách vãng lai';

    try {
      const validSlotIds = selectedSlots
        .map((s) => s.id)
        .filter((id) => typeof id === 'number');

      if (validSlotIds.length > 0) {
        await reserveCourt(selectedCourt.id, {
          date: `${dateIso}T00:00:00`,
          timeSlotIds: validSlotIds,
          note: customerInfo ? `Khách: ${customerInfo}` : 'Đặt trực tiếp tại quầy',
          requestId: crypto.randomUUID ? crypto.randomUUID() : '11111111-1111-1111-1111-111111111111',
          expectedTotal: estimatedPrice,
        }).catch(() => {});
      }

      setBookingsMap((prev) => {
        const next = { ...prev };
        selectedSlots.forEach((slot) => {
          const key = `${selectedCourt.id}_${slot.id}`;
          next[key] = {
            id: bookingId,
            customerName: cust,
            status: 'confirmed',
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
    } catch {
      showToast('Có lỗi xảy ra khi tạo phiếu đặt sân!', 'error');
    } finally {
      setIsSubmitting(false);
    }
  };

  return (
    <div className="flex flex-col gap-4">
      <div className="flex flex-col gap-3 md:flex-row md:items-center md:justify-between">
        <div className="flex flex-wrap items-center gap-2">
          {/* Select Cơ sở */}
          <Select value={String(venueId)} onValueChange={(v) => setVenueId(v)}>
            <SelectTrigger className="w-60 bg-card" aria-label="Chọn cơ sở">
              <SelectValue placeholder="Chọn cơ sở..." />
            </SelectTrigger>
            <SelectContent>
              {venuesList.map((v) => (
                <SelectItem key={v.id} value={String(v.id)}>
                  {v.name}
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
              className="h-8 px-2.5 rounded-lg border-emerald-500/40 text-emerald-700 dark:text-emerald-300 hover:bg-emerald-50 dark:hover:bg-emerald-950/40 text-xs font-bold flex items-center gap-1.5 cursor-pointer shadow-2xs"
            >
              <span className="size-2 rounded-full bg-red-500 animate-ping"></span>
              <span>Bây giờ ({nowTimeStr})</span>
            </Button>
          )}

          {/* Nút Quản lý khung giờ linh hoạt */}
          <Button
            variant="outline"
            size="sm"
            onClick={() => setIsTimeSlotModalOpen(true)}
            className="flex items-center gap-1.5 cursor-pointer bg-card border-border hover:bg-muted"
          >
            <Clock className="size-3.5 text-emerald-600" /> Quản lý khung giờ
          </Button>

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
        <div className="flex items-center gap-4 text-xs text-muted-foreground">
          <span>
            Lấp sân: <span className="font-mono font-semibold text-foreground">{occupancy}%</span>
          </span>
          <span className="flex items-center gap-1.5">
            <span className="size-2.5 rounded-sm bg-primary" /> Đã đặt
          </span>
          <span className="flex items-center gap-1.5">
            <span className="size-2.5 rounded-sm bg-emerald-600" /> Đang chọn
          </span>
          <span className="flex items-center gap-1.5">
            <span className="size-2.5 rounded-sm bg-warning/15" /> Cao điểm
          </span>
        </div>
      </div>

      {/* Grid Timeline Matrix */}
      <Card className="border-border shadow-xs overflow-hidden">
        <CardContent className="overflow-x-auto p-0 scroll-smooth" ref={timelineScrollRef}>
          <div
            className="grid min-w-max text-xs"
            style={{ gridTemplateColumns: `160px repeat(${timeSlotsList.length}, ${colWidth}px)` }}
            role="grid"
            aria-label={`Lịch sân ${venue?.name || ''}`}
          >
            <div className="sticky left-0 z-20 border-b border-r bg-card px-3 py-2.5 font-bold text-foreground shadow-[2px_0_5px_-2px_rgba(0,0,0,0.06)]" role="columnheader">
              Sân / Giờ
            </div>
            {timeSlotsList.map((s, idx) => {
              const isCurrent = isToday && idx === currentSlotIndex;

              return (
                <div
                  key={idx}
                  role="columnheader"
                  style={{ minWidth: `${colWidth}px`, width: `${colWidth}px` }}
                  className={cn(
                    'border-b border-r px-1 py-1.5 text-center font-mono whitespace-nowrap overflow-hidden text-xs transition-colors',
                    isCurrent
                      ? 'bg-emerald-600 text-white font-black border-r-emerald-500 shadow-sm ring-1 ring-emerald-400 ring-inset'
                      : s.peak
                      ? 'bg-amber-500/15 text-amber-900 dark:text-amber-300 font-extrabold border-border/50'
                      : 'text-muted-foreground border-border/50 font-bold'
                  )}
                  title={isCurrent ? `Bây giờ (${s.label})` : s.label}
                >
                  <div className="flex flex-col items-center justify-center leading-tight">
                    {isCurrent && (
                      <span className="text-[9px] uppercase tracking-wider bg-white text-emerald-800 font-black px-1.5 py-0.2 rounded-full flex items-center gap-1 mb-0.5">
                        <span className="size-1 rounded-full bg-red-500"></span>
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
                timeSlots={timeSlotsList}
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
                isToday={isToday}
                currentSlotIndex={currentSlotIndex}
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
        <div className="sticky bottom-4 z-30 bg-card/95 backdrop-blur-md border border-emerald-500/50 p-4 rounded-2xl shadow-xl flex flex-col sm:flex-row sm:items-center sm:justify-between gap-4 animate-in fade-in slide-in-from-bottom-2">
          <div className="flex items-center gap-3">
            <div className="size-10 rounded-xl bg-emerald-500/15 text-emerald-600 flex items-center justify-center font-bold text-lg shrink-0">
              ⚡
            </div>
            <div className="space-y-0.5">
              <div className="flex items-center gap-2">
                <span className="font-extrabold text-sm text-foreground">
                  {selectedCourt.name}
                </span>
                <span className="text-[11px] font-bold px-2 py-0.5 rounded-full bg-emerald-100 text-emerald-800 dark:bg-emerald-950/60 dark:text-emerald-300">
                  {totalMinutes} phút ({selectedSlots.length} khung giờ liên tiếp)
                </span>
              </div>
              <p className="text-xs text-muted-foreground font-mono">
                📅 {dateDisplay} · ⏰ Ca: <strong className="text-foreground">{selectedRangeText}</strong> · Tạm tính: <strong className="text-emerald-600 font-bold">{formatVND(estimatedPrice)}</strong>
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
              className="bg-emerald-600 hover:bg-emerald-700 text-white font-bold cursor-pointer shadow-xs"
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
              <span className="font-mono font-semibold text-emerald-600 text-base">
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
              className="bg-emerald-600 hover:bg-emerald-700 text-white cursor-pointer font-bold"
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
  isToday,
  currentSlotIndex,
}) {
  const statusUpper = (court.status || 'AVAILABLE').toUpperCase();
  const disabled = statusUpper === 'MAINTENANCE' || statusUpper === 'UNAVAILABLE' || statusUpper === 'INACTIVE';
  const isThisCourtFocused = selectedCourtId === court.id;

  return (
    <>
      <div className="sticky left-0 z-10 flex flex-col justify-center border-b border-r bg-card px-3 py-2 h-14 whitespace-nowrap shadow-[2px_0_5px_-2px_rgba(0,0,0,0.06)]" role="rowheader">
        <div className="flex items-center gap-1.5">
          {isThisCourtFocused && <span className="size-2 rounded-full bg-emerald-500 animate-pulse"></span>}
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
        const pending = b?.status === 'pending';
        const isCurrentSlot = isToday && idx === currentSlotIndex;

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
            key={idx}
            role="gridcell"
            className={cn(
              'border-b border-r border-border/40 p-0.5 h-14 flex items-center justify-center transition-colors relative',
              isCurrentSlot && !b && !isSelected && !inDrag && 'bg-emerald-500/10 dark:bg-emerald-500/15',
              slot.peak && !b && !isCurrentSlot && !isSelected && !inDrag && 'bg-amber-500/10 dark:bg-amber-500/5'
            )}
          >
            {disabled ? (
              <div
                className="flex h-full w-full items-center justify-center rounded-md bg-muted/70 text-muted-foreground"
                title={statusUpper === 'MAINTENANCE' ? 'Bảo trì' : 'Đóng / Tạm ngưng'}
              >
                <Lock className="size-3.5" />
              </div>
            ) : b ? (
              <button
                type="button"
                title={`${b.id} · ${b.customerName || 'Khách đặt sân'}`}
                className={cn(
                  'flex h-full w-full flex-col justify-center overflow-hidden px-1.5 text-left leading-tight transition-opacity hover:opacity-90',
                  pending
                    ? 'border border-warning bg-warning/30 text-warning-foreground'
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
                className="flex h-full w-full items-center justify-center rounded-md bg-emerald-600 text-white font-bold transition-all shadow-xs cursor-pointer hover:bg-emerald-700"
              >
                <Check className="size-4 text-white" />
              </button>
            ) : inDrag ? (
              <div
                className="flex h-full w-full items-center justify-center rounded-md bg-blue-600 text-white font-bold transition-all shadow-xs scale-[1.02]"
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
