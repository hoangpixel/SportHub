import { Select2 } from '@/components/ui/select2';
import { RecurringBookingForm } from '@/user/components/recurring-booking-form';
import { usePendingBooking } from '@/components/shared/use-pending-booking';
import { BookingSummaryBar } from '@/components/shared/booking-summary-bar';
import {
  buildBookingTimelineColumns,
  slotMinutes,
  pricedSelection,
  gridCellState,
  validateAvailability,
  venueDate,
  venueTime,
  shiftVenueDate,
  slotTime,
} from '@/services/court-contract.mjs';
import { useParams, Link, useNavigate, useLocation } from 'react-router-dom';
import { useState, useEffect, useMemo, useRef } from 'react';
import {
  ChevronRight,
  MapPin,
  Clock,
  Users,
  Home,
  AlertCircle,
  Check,
  MousePointerClick,
  X,
  Zap,
  Calendar,
  Repeat2,
  ArrowRight,
  ShieldCheck,
  Phone,
} from 'lucide-react';
import { Card, CardContent } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { openPlayLevels } from '@/services/open-play';
import {
  getCourt,
  getCourts,
  getVenue,
  getAvailability,
  getCourtBaseSlots,
  formatVenueTime,
  formatCourtType,
  getCourtScheduleForDate,
  formatScheduleRange,
  apiError,
  getDefaultCourtImage,
} from '@/services/venueService';
import { cn } from '@/services/utils';
import { showToast } from '@/services/toast';
import {
  expandBookingCellGroups,
  getBookingDurationStarts,
  getSelectedBookingSlots,
} from '@/services/bookingSelection';
import './court-booking.css';

// Sinh danh sách 7 ngày tiếp theo từ hôm nay
function generateUpcomingDays(now) {
  const dayNames = ['CN', 'Thứ 2', 'Thứ 3', 'Thứ 4', 'Thứ 5', 'Thứ 6', 'Thứ 7'];
  const days = [];
  const today = venueDate(now);

  for (let i = 0; i < 7; i++) {
    const isoDate = shiftVenueDate(today, i);
    const d = new Date(`${isoDate}T00:00:00Z`);
    const [yyyy, mm, dd] = isoDate.split('-');
    const displayDate = `${dd}/${mm}/${yyyy}`;

    days.push({
      dateStr: isoDate,
      displayDate,
      dayNumber: d.getUTCDate(),
      dayOfWeek: dayNames[d.getUTCDay()],
      monthYear: `Tháng ${d.getUTCMonth() + 1}, ${yyyy}`,
      isToday: i === 0,
    });
  }
  return days;
}

export default function UserCourtBookingPage() {
  const { courtId } = useParams();
  const navigate = useNavigate();
  const location = useLocation();
  const recovery = usePendingBooking();
  const bookingRequest = useRef(null);

  const [now, setNow] = useState(() => Date.now());
  const daysList = generateUpcomingDays(now);
  const [selectedDayIndex, setSelectedDayIndex] = useState(() =>
    Math.max(
      0,
      daysList.findIndex(
        (day) => day.dateStr === (new URLSearchParams(location.search).get('date') || location.state?.date)
      )
    )
  );
  const currentDay = daysList[selectedDayIndex] || daysList[0];

  const [currentCourt, setCurrentCourt] = useState(null);
  const [venue, setVenue] = useState(null);
  const [allCourts, setAllCourts] = useState([]);
  const [courtsAvailabilityMap, setCourtsAvailabilityMap] = useState({});
  const [availabilityDate, setAvailabilityDate] = useState('');
  const [availabilityError, setAvailabilityError] = useState('');
  const [revision, setRevision] = useState(0);
  const [courtSlotRows, setCourtSlotRows] = useState([]);
  const masterTimelineSlots = useMemo(() => buildBookingTimelineColumns(courtSlotRows), [courtSlotRows]);
  const [isLoadingCourt, setIsLoadingCourt] = useState(true);
  const [isLoadingAvail, setIsLoadingAvail] = useState(false);
  const [error, setError] = useState(null);

  // Lựa chọn hiện tại của người dùng
  const [selectedCourt, setSelectedCourt] = useState(null);
  const [activeCourtId, setActiveCourtId] = useState(null);
  const [selectedCellIndices, setSelectedCellIndices] = useState([]); // mảng các index trong masterTimelineSlots

  // Kéo thả chuột (Drag-to-select) states
  const [isDragging, setIsDragging] = useState(false);
  const [dragCourtId, setDragCourtId] = useState(null);
  const [dragStartIndex, setDragStartIndex] = useState(null);
  const [dragCurrentIndex, setDragCurrentIndex] = useState(null);
  const [colWidth, setColWidth] = useState(100); // 100px mỗi ô 30p để hiển thị trọn vẹn "06:00 - 06:30"
  const timelineScrollRef = useRef(null);
  const selectionRef = useRef(null);
  selectionRef.current = { court: selectedCourt, indices: selectedCellIndices };
  const dragRef = useRef(null);
  const finishDragRef = useRef(null);

  // Thời gian hiện tại theo thời gian thực (cập nhật mỗi 30s)
  const nowTimeStr = venueTime(now);

  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 30000);
    return () => clearInterval(timer);
  }, []);

  // Chế độ xem: lọc từ giờ hiện tại lên trước hay xem toàn bộ ngày
  const [onlyFromCurrentTime, setOnlyFromCurrentTime] = useState(false);

  // Tìm index của khung giờ trùng với giờ hiện tại trong masterTimelineSlots
  const currentSlotIndex = useMemo(() => {
    return masterTimelineSlots.findIndex((s) => nowTimeStr >= s.start && nowTimeStr < s.end);
  }, [nowTimeStr, masterTimelineSlots]);

  // Cuộn ngang đưa khung giờ hiện tại ra vị trí đầu tiên
  const scrollToCurrentTime = (smooth = true) => {
    if (!timelineScrollRef.current) return;
    let targetIdx = currentSlotIndex;
    if (targetIdx === -1) {
      if (nowTimeStr < (masterTimelineSlots[0]?.start || '')) targetIdx = 0;
      else targetIdx = Math.max(0, masterTimelineSlots.length - 1);
    }
    const scrollPos = Math.max(0, targetIdx * colWidth);
    timelineScrollRef.current.scrollTo({
      left: scrollPos,
      behavior: smooth ? 'smooth' : 'auto',
    });
  };

  // Tự động cuộn đến khung giờ hiện tại lên trước khi mở ngày hôm nay hoặc khi đổi ngày / tải xong
  useEffect(() => {
    if (!isLoadingAvail && timelineScrollRef.current) {
      const timer = setTimeout(() => {
        if (currentDay.isToday && !onlyFromCurrentTime) {
          scrollToCurrentTime(true);
        } else if (!currentDay.isToday) {
          timelineScrollRef.current?.scrollTo({ left: 0, behavior: 'smooth' });
        }
      }, 150);
      return () => clearTimeout(timer);
    }
  }, [selectedDayIndex, isLoadingAvail, colWidth, onlyFromCurrentTime]);

  // Danh sách khung giờ hiển thị (nếu bật chế độ lọc từ giờ hiện tại cho ngày hôm nay)
  const displayedSlots = useMemo(() => {
    if (currentDay.isToday && onlyFromCurrentTime) {
      const filtered = masterTimelineSlots.filter((s) => s.end > nowTimeStr);
      return filtered.length > 0 ? filtered : masterTimelineSlots.slice(-1);
    }
    return masterTimelineSlots;
  }, [currentDay.isToday, onlyFromCurrentTime, nowTimeStr, masterTimelineSlots]);

  // Phân tích môn thể thao và thời lượng chuẩn
  const sportName = currentCourt?.sportName || '';
  const isFootball =
    currentCourt?.sportId === 1 ||
    sportName.toLowerCase().includes('bóng đá') ||
    sportName.toLowerCase().includes('football');
  const isBadminton =
    sportName.toLowerCase().includes('cầu lông') || sportName.toLowerCase().includes('badminton');
  const isTennis = sportName.toLowerCase().includes('tennis') || sportName.toLowerCase().includes('quần vợt');
  const isPickleball = sportName.toLowerCase().includes('pickleball');

  // Mặc định vào trang đặt khung giờ là chế độ Tự do (Kéo thả / chọn từng ô)
  const [selectedDuration, setSelectedDuration] = useState(0);

  // Preset ca thi đấu linh hoạt theo môn
  const durationPresets = useMemo(() => {
    if (isFootball) {
      return [
        { id: 90, label: 'Trận 90p (Tiêu chuẩn)', desc: 'Chọn ca thực tế 90 phút', icon: '⚽' },
        { id: 60, label: 'Trận 60p (1 giờ)', desc: 'Chọn ca thực tế 60 phút', icon: '⏱️' },
        { id: 120, label: 'Trận 120p (2 giờ)', desc: 'Chọn ca thực tế 120 phút', icon: '🏆' },
        { id: 0, label: 'Tự do / Kéo thả', desc: 'Kéo thả chuột tùy ý', icon: '✋' },
      ];
    }
    return [
      {
        id: 60,
        label: 'Trận 60p (Tiêu chuẩn)',
        desc: 'Chọn ca thực tế 60 phút',
        icon: isBadminton ? '🏸' : isTennis ? '🎾' : '🏓',
      },
      { id: 90, label: 'Trận 90p (1h30)', desc: 'Chọn ca thực tế 90 phút', icon: '⏱️' },
      { id: 120, label: 'Trận 120p (2 giờ)', desc: 'Chọn ca thực tế 120 phút', icon: '🏆' },
      { id: 0, label: 'Tự do / Kéo thả', desc: 'Kéo thả chuột tùy ý', icon: '✋' },
    ];
  }, [isFootball, isBadminton, isTennis]);

  // 1. Tải thông tin sân và toàn bộ các sân trong cùng cơ sở
  useEffect(() => {
    let active = true;
    setIsLoadingCourt(true);
    setAllCourts([]);
    setCourtsAvailabilityMap({});
    setCourtSlotRows([]);
    setSelectedCellIndices([]);
    setError(null);

    getCourt(courtId)
      .then(async (res) => {
        if (!active) return;
        if (res) {
          const cData = {
            ...res,
            id: res.id,
            name: res.name,
            image: res.imageUrl || res.image || getDefaultCourtImage(),
            courtType: formatCourtType(res.courtType),
            capacity: res.capacity ? `${res.capacity} người` : 'Chưa cập nhật',
            description: res.description || 'Chưa cập nhật mô tả.',
            address: res.venueAddress || 'Chưa cập nhật địa chỉ',
            sportName: res.sportName || (res.sportId === 1 ? 'Bóng đá' : 'Thể thao'),
            defaultMatchDurationMinutes: res.defaultMatchDurationMinutes || (res.sportId === 1 ? 90 : 60),
            basePrice: res.minPrice,
          };
          setCurrentCourt(cData);
          setSelectedCourt(cData);
          setActiveCourtId(cData.id);

          const venueData = await getVenue(res.venueId);
          if (!active) return;
          setVenue({
            ...venueData,
            phone: venueData.phoneNumber || '',
            openTime: formatVenueTime(venueData.openTime),
            closeTime: formatVenueTime(venueData.closeTime),
          });

          // Lấy danh sách toàn bộ các sân thuộc cơ sở này để xếp theo hàng ngang (Sân 1, Sân 2...)
          const targetVenueId = res.venueId || res.venue?.id;
          if (targetVenueId) {
            getCourts({ venueId: targetVenueId })
              .then((courtsRes) => {
                if (!active) return;
                const list = Array.isArray(courtsRes) ? courtsRes : courtsRes?.items || [];
                if (!list.some((item) => item.id === cData.id)) {
                  list.unshift(cData);
                }
                // Sắp xếp sân theo thứ tự tên (Sân 1, Sân 2...)
                list.sort((a, b) => a.name.localeCompare(b.name, undefined, { numeric: true }));
                setAllCourts(list);
              })
              .catch((error) => {
                if (active) setError(apiError(error));
              });
          } else {
            setAllCourts([cData]);
          }
        } else {
          setError('Không tìm thấy thông tin sân tập này.');
        }
      })
      .catch(() => {
        if (active) setError('Không thể tải thông tin sân thể thao. Vui lòng thử lại sau.');
      })
      .finally(() => {
        if (active) setIsLoadingCourt(false);
      });

    return () => {
      active = false;
    };
  }, [courtId]);

  // 2. Tải tình trạng phòng trống (Availability) của tất cả các sân cho ngày được chọn
  useEffect(() => {
    if (allCourts.length === 0 || !currentDay?.dateStr) return;
    let active = true;
    setIsLoadingAvail(true);
    setCourtsAvailabilityMap({});
    setCourtSlotRows([]);
    setAvailabilityDate('');
    setAvailabilityError('');
    setSelectedCellIndices([]);

    const promises = allCourts.map(async (court) => {
      const reads = await Promise.allSettled([
        getCourtBaseSlots(court.id, currentDay.dateStr),
        getAvailability(court.id, currentDay.dateStr),
        court.id === currentCourt?.id ? Promise.resolve(currentCourt) : getCourt(court.id),
      ]);
      return {
        courtId: court.id,
        baseSlots: reads[0].status === 'fulfilled' ? reads[0].value : null,
        slots: reads[1].status === 'fulfilled' ? reads[1].value : null,
        schedule: reads[2].status === 'fulfilled' ? reads[2].value.schedules : null,
        errors: reads.filter((read) => read.status === 'rejected').map((read) => apiError(read.reason)),
      };
    });

    Promise.all(promises)
      .then((results) => {
        if (!active) return;
        const map = {};
        results.forEach(({ courtId, slots }) => {
          map[courtId] = slots;
        });
        setCourtsAvailabilityMap(map);
        setCourtSlotRows(results);
        setAvailabilityError([...new Set(results.flatMap((result) => result.errors))].join(' '));
        setAvailabilityDate(currentDay.dateStr);
        setSelectedCellIndices([]); // Reset lựa chọn khi đổi ngày
        setSelectedCourt(null);
        selectionRef.current = { court: null, indices: [] };
      })
      .catch((error) => {
        if (active) setAvailabilityError(apiError(error));
      })
      .finally(() => {
        if (active) setIsLoadingAvail(false);
      });

    return () => {
      active = false;
    };
  }, [allCourts, currentCourt, currentDay.dateStr, revision]);

  // Helper tính trạng thái và giá của 1 ô (court, slotIndex)
  const getCellData = (court, slotIndex) => {
    const slot = masterTimelineSlots[slotIndex];
    if (!slot) return { status: 'unknown', label: 'Không có dữ liệu' };
    const availability = availabilityDate === currentDay.dateStr ? courtsAvailabilityMap[court.id] : null;
    const state = gridCellState(
      slot,
      availability,
      currentDay.dateStr,
      now,
      courtSlotRows.find((row) => row.courtId === court.id)?.schedule
    );
    const match = Array.isArray(availability)
      ? availability.find((item) => item.timeSlotId === slot.id)
      : null;
    const baseSlots =
      availabilityDate === currentDay.dateStr
        ? courtSlotRows.find((row) => row.courtId === court.id)?.baseSlots
        : null;
    const metadata =
      match && Object.hasOwn(match, 'isPeak')
        ? match
        : Array.isArray(baseSlots)
          ? baseSlots.find((item) => item.timeSlotId === slot.id)
          : null;
    return {
      ...(state || { status: 'available', label: 'Còn trống' }),
      price: match?.price,
      timeSlotId: match?.timeSlotId,
      slot,
      isPeak: typeof metadata?.isPeak === 'boolean' ? metadata.isPeak : null,
      peakStartTime: metadata?.peakStartTime,
      peakEndTime: metadata?.peakEndTime,
    };
  };

  const applySelection = (court, indices) => {
    selectionRef.current = { court, indices };
    setSelectedCourt(court);
    setSelectedCellIndices(indices);
  };

  const durationOptionsByCourt = useMemo(
    () =>
      new Map(
        allCourts.map((court) => {
          const row = courtSlotRows.find((item) => item.courtId === court.id);
          let ready =
            !isLoadingAvail &&
            availabilityDate === currentDay.dateStr &&
            row?.errors.length === 0 &&
            Array.isArray(row.baseSlots) &&
            Array.isArray(row.schedule);
          try {
            validateAvailability(courtsAvailabilityMap[court.id]);
          } catch {
            ready = false;
          }
          return [
            court.id,
            {
              ready,
              starts: Object.fromEntries(
                [60, 90, 120].map((duration) => [
                  duration,
                  ready
                    ? getBookingDurationStarts(
                        courtsAvailabilityMap[court.id],
                        masterTimelineSlots,
                        duration,
                        currentDay.dateStr,
                        now,
                        row.schedule
                      )
                    : [],
                ])
              ),
            },
          ];
        })
      ),
    [
      allCourts,
      courtSlotRows,
      courtsAvailabilityMap,
      masterTimelineSlots,
      isLoadingAvail,
      availabilityDate,
      currentDay.dateStr,
      now,
    ]
  );
  const activeCourt = allCourts.find((court) => court.id === activeCourtId) || currentCourt;
  const activeCourtSchedule = useMemo(() => {
    const row = courtSlotRows.find((item) => item.courtId === activeCourt?.id);
    return getCourtScheduleForDate(row?.schedule || activeCourt?.schedules, currentDay.dateStr);
  }, [activeCourt, courtSlotRows, currentDay.dateStr]);
  const activeCourtHours = formatScheduleRange(activeCourtSchedule);
  const activeOptions = durationOptionsByCourt.get(activeCourt?.id);
  const suggestedStarts = activeOptions?.starts[selectedDuration] || [];
  const selectionInstruction =
    selectedDuration > 0
      ? 'Chọn giờ bắt đầu cho ca ' + selectedDuration + ' phút'
      : 'Bấm hoặc kéo để chọn các khung giờ liên tiếp';

  const changeDuration = (duration) => {
    const options = durationOptionsByCourt.get(activeCourt?.id);
    if (duration > 0 && (!options?.ready || !options.starts[duration]?.length)) return;
    resetDrag();
    setSelectedDuration(duration);
    const previous = selectionRef.current;
    if (!previous.indices.length || !previous.court || duration === 0) return;
    const plan = durationOptionsByCourt
      .get(previous.court.id)
      ?.starts[duration].find((item) => item.startIndex === previous.indices[0]);
    applySelection(plan ? previous.court : null, plan?.indices || []);
  };

  const changeCourt = (courtId) => {
    resetDrag();
    setActiveCourtId(courtId);
    applySelection(null, []);
  };

  const handleCellClick = (court, slotIndex) => {
    if (
      isLoadingAvail ||
      availabilityDate !== currentDay.dateStr ||
      getCellData(court, slotIndex).status !== 'available'
    )
      return;
    const previous = selectionRef.current;
    const sameCourt = previous.court?.id === court.id;
    if (selectedDuration > 0) {
      const plan = durationOptionsByCourt
        .get(court.id)
        ?.starts[selectedDuration].find((item) => item.startIndex === slotIndex);
      if (!plan) return;
      setActiveCourtId(court.id);
      const removing = sameCourt && previous.indices[0] === plan.startIndex;
      applySelection(removing ? null : court, removing ? [] : plan.indices);
      return;
    }
    const availability = courtsAvailabilityMap[court.id] || [];
    const group = expandBookingCellGroups(availability, masterTimelineSlots, [slotIndex]);
    if (!group.length || group.some((index) => getCellData(court, index).status !== 'available')) return;
    const removing = sameCourt && group.some((index) => previous.indices.includes(index));
    let target = sameCourt
      ? removing
        ? previous.indices.filter((index) => !group.includes(index))
        : [...new Set([...previous.indices, ...group])].sort((first, second) => first - second)
      : group;
    try {
      pricedSelection(
        target.map((index) => masterTimelineSlots[index]),
        availability,
        currentDay.dateStr,
        now
      );
    } catch {
      target = removing ? [] : group;
    }
    setActiveCourtId(court.id);
    applySelection(target.length ? court : null, target);
  };

  const startDrag = (court, slotIndex) => {
    if (isLoadingAvail || getCellData(court, slotIndex).status !== 'available') return;
    if (
      selectedDuration > 0 &&
      !durationOptionsByCourt
        .get(court.id)
        ?.starts[selectedDuration]?.some((plan) => plan.startIndex === slotIndex)
    )
      return;
    dragRef.current = { courtId: court.id, start: slotIndex, end: slotIndex };
    setIsDragging(true);
    setDragCourtId(court.id);
    setDragStartIndex(slotIndex);
    setDragCurrentIndex(slotIndex);
  };

  const handleMouseDown = (court, slotIndex, event) => {
    if (event.button !== 0) return;
    startDrag(court, slotIndex);
  };

  const handleMouseEnter = (court, slotIndex) => {
    if (selectedDuration > 0) return;
    if (dragRef.current?.courtId !== court.id) return;
    dragRef.current.end = slotIndex;
    setDragCurrentIndex(slotIndex);
  };

  const resetDrag = () => {
    dragRef.current = null;
    setIsDragging(false);
    setDragCourtId(null);
    setDragStartIndex(null);
    setDragCurrentIndex(null);
  };

  const finishDrag = () => {
    const drag = dragRef.current;
    resetDrag();
    if (!drag) return;
    const court = allCourts.find((candidate) => candidate.id === drag.courtId);
    if (!court) return;
    if (selectedDuration > 0 || drag.start === drag.end) {
      handleCellClick(court, drag.start);
      return;
    }
    const validIndices = [];
    for (let index = Math.min(drag.start, drag.end); index <= Math.max(drag.start, drag.end); index++) {
      if (getCellData(court, index).status !== 'available') break;
      validIndices.push(index);
    }
    const expanded = expandBookingCellGroups(
      courtsAvailabilityMap[court.id] || [],
      masterTimelineSlots,
      validIndices
    );
    if (!expanded.length || expanded.some((index) => getCellData(court, index).status !== 'available'))
      return;
    try {
      pricedSelection(
        expanded.map((index) => masterTimelineSlots[index]),
        courtsAvailabilityMap[court.id],
        currentDay.dateStr,
        now
      );
    } catch (error) {
      showToast(apiError(error), 'error');
      return;
    }
    setActiveCourtId(court.id);
    applySelection(court, expanded);
  };
  finishDragRef.current = finishDrag;

  useEffect(() => {
    const onWindowMouseUp = () => finishDragRef.current();
    window.addEventListener('mouseup', onWindowMouseUp);
    return () => window.removeEventListener('mouseup', onWindowMouseUp);
  }, []);

  const handleTouchStart = (court, slotIndex) => startDrag(court, slotIndex);
  const handleTouchMove = (event) => {
    if (!dragRef.current) return;
    const touch = event.touches[0];
    const cell = document.elementFromPoint(touch.clientX, touch.clientY)?.closest('[data-timeline-cell]');
    if (cell) {
      const court = allCourts.find(
        (candidate) => candidate.id === Number(cell.getAttribute('data-court-id'))
      );
      const index = Number(cell.getAttribute('data-slot-index'));
      if (court && Number.isInteger(index)) handleMouseEnter(court, index);
    }
  };
  const handleTouchEnd = () => finishDragRef.current();

  // Danh sách các khung giờ được chọn để tính tiền & truyền sang trang Xác nhận
  const selectedSlotsData = useMemo(() => {
    if (
      !selectedCourt ||
      selectedCellIndices.length === 0 ||
      isLoadingAvail ||
      availabilityDate !== currentDay.dateStr
    )
      return [];
    try {
      const slots = getSelectedBookingSlots(
        courtsAvailabilityMap[selectedCourt.id] || [],
        masterTimelineSlots,
        selectedCellIndices
      );
      if (
        slots.length === 0 ||
        (selectedDuration > 0 &&
          slots.reduce((total, slot) => total + slotMinutes(slot), 0) !== selectedDuration)
      )
        return [];
      return pricedSelection(slots, courtsAvailabilityMap[selectedCourt.id], currentDay.dateStr, now);
    } catch {
      return [];
    }
  }, [
    selectedCourt,
    selectedCellIndices,
    courtsAvailabilityMap,
    masterTimelineSlots,
    selectedDuration,
    isLoadingAvail,
    availabilityDate,
    currentDay.dateStr,
    now,
  ]);

  useEffect(() => {
    if (selectedCellIndices.length > 0 && selectedSlotsData.length === 0) {
      selectionRef.current = { court: null, indices: [] };
      setSelectedCourt(null);
      setSelectedCellIndices([]);
    }
  }, [selectedCellIndices, selectedSlotsData]);

  const wasPending = useRef(false);
  useEffect(() => {
    if (recovery.loading || recovery.error) return;
    if (wasPending.current && !recovery.pending) {
      setSelectedCellIndices([]);
      setSelectedCourt(null);
      setIsDragging(false);
      bookingRequest.current = null;
      setRevision((value) => value + 1);
    }
    wasPending.current = recovery.pending;
  }, [recovery.pending, recovery.loading, recovery.error]);

  const totalPrice = useMemo(() => {
    return selectedSlotsData.reduce((sum, s) => sum + s.price, 0);
  }, [selectedSlotsData]);

  const totalMinutes = selectedSlotsData.reduce((sum, slot) => sum + slotMinutes(slot), 0);

  const formattedRange = useMemo(
    () =>
      selectedSlotsData.length
        ? selectedSlotsData[0].start + '–' + selectedSlotsData.at(-1).end
        : 'Chưa chọn',
    [selectedSlotsData]
  );

  const [isOpenPlay, setIsOpenPlay] = useState(
    () => new URLSearchParams(location.search).get('mode') === 'open-play'
  );
  const [openPlayTitle, setOpenPlayTitle] = useState('');
  const [openPlayLevel, setOpenPlayLevel] = useState('Mọi trình độ');
  const [openPlayMinPlayers, setOpenPlayMinPlayers] = useState('2');
  const [openPlayMaxPlayers, setOpenPlayMaxPlayers] = useState('6');
  const [openPlayInitialPlayers, setOpenPlayInitialPlayers] = useState('1');
  const [openPlayDeadline, setOpenPlayDeadline] = useState('');
  const [openPlayDescription, setOpenPlayDescription] = useState('');

  const earliestStartStr = selectedSlotsData.length ? selectedSlotsData[0].start : '';
  const maxJoinDeadlineLocal = useMemo(() => {
    if (!currentDay?.dateStr || !earliestStartStr) return '';
    const startMs = Date.parse(`${currentDay.dateStr}T${earliestStartStr}:00+07:00`);
    if (!Number.isFinite(startMs)) return '';
    const latest = new Date(startMs - 3600000);
    const parts = new Intl.DateTimeFormat('en-CA', {
      timeZone: 'Asia/Ho_Chi_Minh',
      year: 'numeric',
      month: '2-digit',
      day: '2-digit',
      hour: '2-digit',
      minute: '2-digit',
      hour12: false,
    }).formatToParts(latest);
    const get = (type) => parts.find((p) => p.type === type)?.value || '00';
    return `${get('year')}-${get('month')}-${get('day')}T${get('hour')}:${get('minute')}`;
  }, [currentDay?.dateStr, earliestStartStr]);

  useEffect(() => {
    if (
      isOpenPlay &&
      maxJoinDeadlineLocal &&
      (!openPlayDeadline || openPlayDeadline > maxJoinDeadlineLocal)
    ) {
      setOpenPlayDeadline(maxJoinDeadlineLocal);
    }
  }, [isOpenPlay, maxJoinDeadlineLocal]);

  const handleContinue = () => {
    if (
      recovery.pending ||
      recovery.loading ||
      recovery.error ||
      !selectedCourt ||
      selectedSlotsData.length === 0 ||
      isLoadingAvail
    )
      return;
    try {
      pricedSelection(selectedSlotsData, courtsAvailabilityMap[selectedCourt.id], currentDay.dateStr);
      if (availabilityDate !== currentDay.dateStr) throw new Error('Vui lòng tải lại lịch sân.');
    } catch (error) {
      showToast(apiError(error), 'error');
      return;
    }

    let openPlayPayload = null;
    if (isOpenPlay) {
      const title = openPlayTitle.trim();
      const minP = Number(openPlayMinPlayers);
      const maxP = Number(openPlayMaxPlayers);
      const initP = Number(openPlayInitialPlayers);
      if (title.length < 3 || title.length > 100) {
        showToast('Tên buổi Open Play phải từ 3 đến 100 ký tự.', 'error');
        return;
      }
      if (!Number.isInteger(minP) || minP < 2 || !Number.isInteger(maxP) || maxP < minP || maxP > 100) {
        showToast('Số người tối thiểu (≥ 2) và tối đa không hợp lệ.', 'error');
        return;
      }
      if (!Number.isInteger(initP) || initP < 1 || initP > maxP) {
        showToast('Số người có sẵn phải từ 1 đến sức chứa tối đa.', 'error');
        return;
      }
      if (!openPlayDeadline) {
        showToast('Vui lòng chọn thời hạn chốt tham gia.', 'error');
        return;
      }
      const deadlineMs = Date.parse(`${openPlayDeadline}:00+07:00`);
      const maxDeadlineMs = maxJoinDeadlineLocal ? Date.parse(`${maxJoinDeadlineLocal}:00+07:00`) : NaN;
      if (!Number.isFinite(deadlineMs) || deadlineMs <= Date.now()) {
        showToast('Hạn tham gia phải ở thời điểm trong tương lai.', 'error');
        return;
      }
      if (Number.isFinite(maxDeadlineMs) && deadlineMs > maxDeadlineMs) {
        showToast('Hạn tham gia phải trước giờ bắt đầu ít nhất 1 tiếng.', 'error');
        return;
      }
      openPlayPayload = {
        title,
        level: openPlayLevel,
        minPlayers: minP,
        maxPlayers: maxP,
        initialPlayers: initP,
        joinDeadline: `${openPlayDeadline}:00`,
        description: openPlayDescription.trim() || null,
      };
    }

    const signature = JSON.stringify([
      selectedCourt.id,
      currentDay.dateStr,
      selectedSlotsData.map((slot) => slot.id),
      totalPrice,
      openPlayPayload,
    ]);
    if (bookingRequest.current?.signature !== signature)
      bookingRequest.current = { signature, requestId: crypto.randomUUID() };
    navigate('/booking-confirm', {
      state: {
        court: selectedCourt,
        venue,
        dateText: currentDay.displayDate,
        date: currentDay.dateStr,
        requestId: bookingRequest.current.requestId,
        selectedSlots: selectedSlotsData,
        totalPrice,
        openPlay: openPlayPayload,
      },
    });
  };

  if (isLoadingCourt) {
    return (
      <div className="py-28 flex flex-col items-center justify-center gap-3 text-muted-foreground">
        <div className="size-8 border-2 border-foreground border-t-transparent rounded-full animate-spin"></div>
        <p className="text-xs font-semibold">Đang tải lịch đặt sân...</p>
      </div>
    );
  }

  if (error || !currentCourt) {
    return (
      <div className="py-24 max-w-md mx-auto text-center space-y-4 px-4">
        <AlertCircle className="size-10 mx-auto text-muted-foreground/60" />
        <h2 className="text-xl font-bold text-foreground">{error || 'Không tìm thấy sân'}</h2>
        <p className="text-xs text-muted-foreground">
          Sân thể thao không tồn tại hoặc đã tạm dừng hoạt động.
        </p>
        <Button
          asChild
          className="rounded-full font-bold px-6 bg-foreground text-background hover:bg-foreground/90"
        >
          <Link to="/venues">Quay lại danh sách cơ sở</Link>
        </Button>
      </div>
    );
  }

  const recurringMode =
    currentCourt.recurringEnabled && new URLSearchParams(location.search).get('mode') === 'recurring';
  const bookingNavigation = (
    <div className="flex flex-wrap items-center justify-between gap-3">
      <nav
        aria-label="Đường dẫn sân"
        className="flex min-w-0 flex-wrap items-center gap-2 text-xs text-muted-foreground"
      >
        <Link to="/" className="hover:text-foreground">
          Sân thể thao
        </Link>
        <ChevronRight className="size-3" aria-hidden="true" />
        <Link to={`/venues/${venue?.id || ''}`} className="hover:text-foreground">
          {venue?.name || 'Cơ sở'}
        </Link>
        <ChevronRight className="size-3" aria-hidden="true" />
        <span className="font-semibold text-foreground">{currentCourt.name}</span>
      </nav>
      {currentCourt.recurringEnabled && (
        <nav
          aria-label="Hình thức đặt sân"
          className="inline-grid max-w-full grid-cols-2 gap-1 rounded-xl border border-border bg-card p-1 shadow-xs"
        >
          <Link
            to={'/court-booking/' + courtId + '?date=' + currentDay.dateStr}
            aria-current={!recurringMode ? 'page' : undefined}
            className={cn(
              'inline-flex min-h-9 items-center justify-center gap-2 rounded-lg px-3 text-sm font-semibold transition-colors sm:px-4',
              !recurringMode
                ? 'bg-primary text-primary-foreground shadow-xs'
                : 'text-muted-foreground hover:bg-muted hover:text-foreground'
            )}
          >
            <Calendar className="size-4" aria-hidden="true" />
            Đặt sân lẻ
          </Link>
          <Link
            to={'/court-booking/' + courtId + '?mode=recurring&date=' + currentDay.dateStr}
            aria-current={recurringMode ? 'page' : undefined}
            className={cn(
              'inline-flex min-h-9 items-center justify-center gap-2 rounded-lg px-3 text-sm font-semibold transition-colors sm:px-4',
              recurringMode
                ? 'bg-primary text-primary-foreground shadow-xs'
                : 'text-muted-foreground hover:bg-muted hover:text-foreground'
            )}
          >
            <Repeat2 className="size-4" aria-hidden="true" />
            Đặt sân cố định
          </Link>
        </nav>
      )}
    </div>
  );

  if (recurringMode) {
    return (
      <div className="mx-auto w-full max-w-[1440px] space-y-5 px-4 py-6 sm:px-6 lg:px-8">
        {bookingNavigation}
        <RecurringBookingForm
          key={currentCourt.id}
          court={currentCourt}
          venue={venue || {}}
          initialDate={currentDay.dateStr}
        />
      </div>
    );
  }

  return (
    <div className="court-booking-page py-6 bg-background select-none min-h-[85vh]">
      {availabilityError && (
        <p role="alert" className="p-4 text-destructive">
          {availabilityError} <Button onClick={() => setRevision((value) => value + 1)}>Thử lại</Button>
        </p>
      )}
      {!isLoadingAvail && !availabilityError && masterTimelineSlots.length === 0 && (
        <p role="status" className="p-4">
          Chưa có khung giờ mở bán.
        </p>
      )}
      <div className="mx-auto max-w-[1440px] px-4 sm:px-6 lg:px-8 space-y-5">
        {bookingNavigation}

        {/* Thông tin cơ sở & Sân */}
        <div className="court-booking-header bg-card border border-border p-5 rounded-2xl shadow-xs">
          <div className="court-booking-venue-info space-y-1.5 min-w-0">
            <div className="flex items-center gap-2">
              <span className="px-2.5 py-0.5 rounded-full text-[11px] font-bold uppercase tracking-wider bg-primary/10 text-primary border border-primary/20">
                {isFootball ? '⚽ Bóng đá' : isBadminton ? '🏸 Cầu lông' : '🏅 Sân thể thao'}
              </span>
              <span className="text-xs font-semibold text-muted-foreground">
                • Giờ chơi: {activeCourtHours}
              </span>
            </div>
            <h1 className="court-booking-venue-title text-2xl font-black tracking-tight text-foreground">
              {venue?.name}
            </h1>
            <p className="court-booking-venue-address text-xs text-muted-foreground flex flex-wrap items-start gap-1.5">
              <MapPin className="size-3.5 text-muted-foreground shrink-0" /> {venue?.address}
              {venue?.phone && (
                <>
                  <span className="text-muted-foreground/60">•</span>
                  <Phone className="size-3.5 text-muted-foreground shrink-0" />
                  <span className="font-mono">{venue.phone}</span>
                </>
              )}
            </p>
          </div>

          {/* Quick presets quy cách ca theo môn & Nút Phóng to / Thu nhỏ ô */}
          <div className="court-booking-controls min-w-0">
            <div className="court-booking-control-section flex flex-col gap-1.5 min-w-0">
              <span className="text-[11px] font-bold text-muted-foreground uppercase tracking-wider flex items-center gap-1">
                <Zap className="size-3.5 text-primary" /> Chọn quy cách ca thi đấu:
              </span>
              <div className="flex flex-wrap gap-1.5">
                {durationPresets.map((preset) => {
                  const isActive = selectedDuration === preset.id;
                  const presetReady = preset.id === 0 || activeOptions?.ready;
                  const presetStarts = preset.id === 0 ? [] : activeOptions?.starts[preset.id] || [];
                  const presetAvailable = preset.id === 0 || presetStarts.length > 0;
                  const presetDisabled = !isLoadingAvail && activeOptions?.ready && !presetAvailable;
                  return (
                    <button
                      key={preset.id}
                      type="button"
                      disabled={isLoadingAvail || (preset.id > 0 && (!presetReady || presetDisabled))}
                      onClick={() => changeDuration(preset.id)}
                      title={presetDisabled ? 'Ngày này chưa có khung ' + preset.id + ' phút' : undefined}
                      className={cn(
                        'px-3 py-1.5 rounded-xl border text-xs font-bold transition-all cursor-pointer flex items-center gap-1.5',
                        isActive
                          ? 'bg-foreground text-background border-foreground shadow-xs'
                          : presetDisabled
                            ? 'bg-muted/30 text-muted-foreground/50 border-border/50 cursor-not-allowed'
                            : 'bg-muted/40 hover:bg-muted text-foreground border-border'
                      )}
                    >
                      <span>{preset.icon}</span>
                      <span>{preset.id === 0 ? 'Tự do (Kéo thả)' : preset.id + ' phút'}</span>
                      {presetDisabled && (
                        <span className="font-normal">(Ngày này chưa có khung {preset.id} phút)</span>
                      )}
                    </button>
                  );
                })}
                <p className="text-[11px] text-muted-foreground max-w-full basis-full" role="status">
                  {selectionInstruction}
                </p>
                {selectedDuration > 0 && activeOptions?.ready && suggestedStarts.length > 0 && (
                  <div
                    className="flex flex-wrap gap-1 basis-full"
                    aria-label={'Giờ bắt đầu hợp lệ cho ca ' + selectedDuration + ' phút'}
                  >
                    {suggestedStarts.map((plan) => (
                      <button
                        key={plan.startIndex}
                        type="button"
                        className={cn(
                          'booking-start-suggestion',
                          selectedCellIndices[0] === plan.startIndex && 'is-selected'
                        )}
                        aria-pressed={selectedCellIndices[0] === plan.startIndex}
                        onClick={() => handleCellClick(activeCourt, plan.startIndex)}
                      >
                        {plan.start}
                      </button>
                    ))}
                  </div>
                )}
              </div>
            </div>

            {/* Phóng to / Thu nhỏ ô lịch để không bị chi chít & Nút đưa giờ hiện tại lên trước */}
            <div className="court-booking-control-section court-booking-navigation flex flex-col gap-1.5 min-w-0">
              <span className="text-[11px] font-bold text-muted-foreground uppercase tracking-wider block">
                Độ rộng & Điều hướng:
              </span>
              <div className="flex flex-wrap items-center gap-1.5">
                {/* Nút Cuộn nhanh đưa Giờ hiện tại lên trước */}
                {currentDay.isToday && (
                  <Button
                    type="button"
                    variant="outline"
                    size="sm"
                    onClick={() => {
                      setOnlyFromCurrentTime(false);
                      scrollToCurrentTime(true);
                    }}
                    className="h-8 px-2.5 rounded-lg border-primary/40 text-primary hover:bg-primary/10 text-xs font-bold flex items-center gap-1.5 cursor-pointer shadow-2xs"
                  >
                    <span className="size-2 rounded-full bg-destructive animate-ping"></span>
                    <span>Bây giờ ({nowTimeStr})</span>
                  </Button>
                )}

                {/* Toggle Lọc từ giờ hiện tại lên đầu */}
                {currentDay.isToday && (
                  <button
                    type="button"
                    onClick={() => setOnlyFromCurrentTime((prev) => !prev)}
                    className={cn(
                      'h-8 px-2.5 rounded-lg text-xs font-bold border transition-colors cursor-pointer flex items-center gap-1',
                      onlyFromCurrentTime
                        ? 'bg-primary text-primary-foreground border-primary/30 shadow-xs'
                        : 'bg-card text-foreground border-border hover:bg-muted'
                    )}
                    title={
                      onlyFromCurrentTime
                        ? 'Đang chỉ hiện từ giờ hiện tại. Bấm để xem toàn bộ ngày'
                        : 'Bấm để đưa giờ hiện tại lên đầu và ẩn các giờ đã qua'
                    }
                  >
                    <Clock className="size-3" />
                    <span>{onlyFromCurrentTime ? 'Từ giờ này' : 'Cả ngày'}</span>
                  </button>
                )}

                <div className="court-booking-width-switcher flex items-center gap-1 border border-border rounded-xl p-0.5 bg-card text-xs">
                  <button
                    type="button"
                    className={cn(
                      'px-2 py-1 rounded-lg text-xs font-semibold cursor-pointer transition-colors',
                      colWidth === 80
                        ? 'bg-foreground text-background font-bold shadow-xs'
                        : 'hover:bg-muted text-foreground'
                    )}
                    onClick={() => setColWidth(80)}
                  >
                    Gọn (80px)
                  </button>
                  <button
                    type="button"
                    className={cn(
                      'px-2 py-1 rounded-lg text-xs font-semibold cursor-pointer transition-colors',
                      colWidth === 100
                        ? 'bg-foreground text-background font-bold shadow-xs'
                        : 'hover:bg-muted text-foreground'
                    )}
                    onClick={() => setColWidth(100)}
                  >
                    Chuẩn (100px)
                  </button>
                  <button
                    type="button"
                    className={cn(
                      'px-2 py-1 rounded-lg text-xs font-semibold cursor-pointer transition-colors',
                      colWidth === 130
                        ? 'bg-foreground text-background font-bold shadow-xs'
                        : 'hover:bg-muted text-foreground'
                    )}
                    onClick={() => setColWidth(130)}
                  >
                    Rộng (130px)
                  </button>
                </div>
              </div>
            </div>
          </div>
        </div>

        {/* Dải chọn 7 ngày liên tiếp */}
        <div className="flex items-center gap-2 overflow-x-auto pb-1">
          {daysList.map((d, index) => {
            const isSelected = selectedDayIndex === index;
            return (
              <button
                key={d.dateStr}
                onClick={() => setSelectedDayIndex(index)}
                className={cn(
                  'px-4 py-2 rounded-xl border text-left transition-all cursor-pointer shrink-0 min-w-[110px] flex flex-col',
                  isSelected
                    ? 'bg-foreground text-background border-foreground shadow-sm'
                    : 'bg-card hover:bg-muted/50 border-border text-foreground'
                )}
              >
                <span
                  className={cn(
                    'text-[10px] font-bold uppercase tracking-wider',
                    isSelected ? 'text-background/80' : 'text-muted-foreground'
                  )}
                >
                  {d.isToday ? 'Hôm nay' : d.dayOfWeek}
                </span>
                <span className="text-sm font-extrabold font-mono">{d.displayDate.slice(0, 5)}</span>
              </button>
            );
          })}
        </div>

        <div className="flex items-start gap-2 rounded-xl border border-border bg-muted/40 px-3.5 py-2 text-xs text-muted-foreground">
          <Calendar className="mt-0.5 size-3.5 shrink-0" />
          <p>
            {currentCourt.recurringEnabled
              ? 'Sân hỗ trợ lịch cố định theo tuần. Chọn “Đặt sân cố định” để gửi nhu cầu cho chủ sân.'
              : 'Sân chưa mở đặt lịch cố định trực tuyến. Vui lòng liên hệ trực tiếp với sân để được hỗ trợ.'}
          </p>
        </div>

        {/* KHUNG GIỜ DÀI TIMELINE MATRIX (Khớp chính xác hình ảnh người dùng tải lên) */}
        <Card className="rounded-2xl border-border bg-card shadow-xs overflow-hidden">
          <CardContent className="p-0">
            {isLoadingAvail ? (
              <div className="py-16 text-center text-xs text-muted-foreground flex items-center justify-center gap-2">
                <div className="size-4 border-2 border-foreground border-t-transparent rounded-full animate-spin"></div>
                <span>Đang tra cứu tình trạng các sân ngày {currentDay?.displayDate}...</span>
              </div>
            ) : (
              <div
                ref={timelineScrollRef}
                className="overflow-x-auto relative scroll-smooth"
                onTouchMove={handleTouchMove}
                onTouchEnd={handleTouchEnd}
              >
                <table className="border-collapse min-w-max text-xs">
                  {/* Trục thời gian Header (5:00, 5:30, 6:00, 6:30, 7:00...) */}
                  <thead>
                    <tr className="bg-[#eaf6f7] dark:bg-[#132c30] border-b border-border/80">
                      {/* Cột Tên sân Sticky bên trái */}
                      <th className="sticky left-0 z-20 bg-[#eaf6f7] dark:bg-[#132c30] px-4 py-3 text-left font-bold text-foreground w-[220px] min-w-[220px] max-w-[240px] border-r border-border/80 shadow-[2px_0_5px_-2px_rgba(0,0,0,0.1)]">
                        Sân / Giờ
                      </th>

                      {/* Các cột mốc thời gian 30 phút - Độ rộng cố định rõ ràng */}
                      {displayedSlots.map((slot) => {
                        const isCurrentSlot =
                          currentDay.isToday && nowTimeStr >= slot.start && nowTimeStr < slot.end;

                        return (
                          <th
                            key={slot.index}
                            data-time-slot-id={slot.id}
                            data-current={isCurrentSlot || undefined}
                            style={{ minWidth: `${colWidth}px`, width: `${colWidth}px` }}
                            className={cn(
                              'px-1 py-2 text-center font-mono text-xs border-r whitespace-nowrap overflow-hidden transition-all',
                              isCurrentSlot
                                ? 'bg-emerald-600 text-white font-black border-r-emerald-500 shadow-sm'
                                : 'text-emerald-950 dark:text-emerald-200 border-border/50 font-bold'
                            )}
                            title={isCurrentSlot ? `Bây giờ (${slot.label})` : slot.label}
                          >
                            <div className="flex flex-col items-center justify-center leading-tight">
                              {isCurrentSlot && (
                                <span className="text-[9px] uppercase tracking-wider bg-white text-emerald-800 font-black px-1.5 py-0.5 rounded-full flex items-center gap-1 mb-0.5 shadow-2xs animate-pulse">
                                  <span className="size-1.5 rounded-full bg-red-500"></span>
                                  Hiện tại
                                </span>
                              )}
                              <span>{slot.label}</span>
                            </div>
                          </th>
                        );
                      })}
                    </tr>
                  </thead>

                  {/* Danh sách các sân (Sân 1, Sân 2, Sân 3...) */}
                  <tbody className="divide-y divide-border/60">
                    {allCourts.map((court) => {
                      const isCourtFocused = selectedCourt?.id === court.id;
                      const courtSchedule = getCourtScheduleForDate(
                        courtSlotRows.find((row) => row.courtId === court.id)?.schedule,
                        currentDay.dateStr
                      );

                      return (
                        <tr key={court.id} className="hover:bg-muted/10 transition-colors">
                          {/* Tên sân bên trái (Sân 1, Sân 2...) Sticky */}
                          <td className="sticky left-0 z-10 bg-card px-4 py-3 font-bold text-foreground border-r border-border/80 whitespace-normal shadow-[2px_0_5px_-2px_rgba(0,0,0,0.06)] h-14 w-[220px] min-w-[220px] max-w-[240px]">
                            <div className="flex items-center gap-1.5">
                              {isCourtFocused && (
                                <span className="size-2 rounded-full bg-emerald-500 animate-pulse"></span>
                              )}
                              <span className="font-extrabold break-words">{court.name}</span>
                            </div>
                            <span className="text-[10px] text-muted-foreground font-normal block">
                              {court.courtType || 'Tiêu chuẩn'}
                            </span>
                            <span className="text-[10px] text-muted-foreground font-normal block">
                              Giờ chơi: {formatScheduleRange(courtSchedule)}
                            </span>
                          </td>

                          {/* Các ô 30 phút theo trục thời gian */}
                          {displayedSlots.map((slot) => {
                            const sIdx = slot.index;
                            const cell = getCellData(court, sIdx);
                            const isPeak = cell.isPeak === true;
                            const peakLabel = isPeak
                              ? cell.peakStartTime && cell.peakEndTime
                                ? `Cao điểm (${slotTime(cell.peakStartTime).slice(0, 5)} - ${slotTime(cell.peakEndTime).slice(0, 5)})`
                                : 'Cao điểm'
                              : cell.isPeak === false
                                ? 'Giờ thường'
                                : 'Chưa có cấu hình cao điểm';
                            const isCurrentSlot =
                              currentDay.isToday && nowTimeStr >= slot.start && nowTimeStr < slot.end;

                            // Kiểm tra xem ô này có đang được chọn không
                            const isSelected = isCourtFocused && selectedCellIndices.includes(sIdx);
                            const isSuggestedStart =
                              selectedDuration > 0 &&
                              (durationOptionsByCourt.get(court.id)?.starts[selectedDuration] || []).some(
                                (plan) => plan.startIndex === sIdx
                              );

                            // Kiểm tra xem ô này có đang nằm trong dải kéo chuột không
                            const inDragRange =
                              isDragging &&
                              dragCourtId === court.id &&
                              dragStartIndex !== null &&
                              dragCurrentIndex !== null &&
                              sIdx >= Math.min(dragStartIndex, dragCurrentIndex) &&
                              sIdx <= Math.max(dragStartIndex, dragCurrentIndex);

                            return (
                              <td
                                key={sIdx}
                                data-time-slot-id={slot.id}
                                data-court-id={court.id}
                                data-peak={isPeak || undefined}
                                data-peak-unknown={cell.isPeak == null || undefined}
                                title={peakLabel}
                                style={{ minWidth: `${colWidth}px`, width: `${colWidth}px` }}
                                className={cn(
                                  'p-0 border-r border-border/40 text-center relative h-14',
                                  isCurrentSlot &&
                                    !isSelected &&
                                    !inDragRange &&
                                    'bg-emerald-500/5 dark:bg-emerald-500/10'
                                )}
                              >
                                {cell.status !== 'available' ? (
                                  <div
                                    data-slot-status={cell.status}
                                    data-state="unavailable"
                                    className="booking-timeline-cell"
                                    title={cell.label}
                                  >
                                    {cell.label}
                                  </div>
                                ) : (
                                  <button
                                    type="button"
                                    data-timeline-cell="true"
                                    data-slot-status="available"
                                    data-peak={isPeak || undefined}
                                    data-court-id={court.id}
                                    data-slot-index={sIdx}
                                    data-state={
                                      isSelected ? 'selected' : inDragRange ? 'preview' : 'available'
                                    }
                                    data-start-option={isSuggestedStart || undefined}
                                    aria-pressed={isSelected}
                                    aria-label={`${court.name} · ${slot.start} - ${slot.end}`}
                                    disabled={isLoadingAvail}
                                    onClick={(event) => {
                                      if (event.detail === 0) handleCellClick(court, sIdx);
                                    }}
                                    onMouseDown={(e) => handleMouseDown(court, sIdx, e)}
                                    onMouseEnter={() => handleMouseEnter(court, sIdx)}
                                    onTouchStart={() => handleTouchStart(court, sIdx)}
                                    title={`${court.name} · ${slot.start} - ${slot.end} (${cell.price.toLocaleString('vi-VN')}đ) · ${peakLabel}`}
                                    className={cn(
                                      'booking-timeline-cell',
                                      isSuggestedStart && 'booking-timeline-cell--start-option'
                                    )}
                                  >
                                    {isLoadingAvail ? null : isSelected ? (
                                      <Check className="size-4 text-white" />
                                    ) : inDragRange ? (
                                      <span className="text-[11px]">✓</span>
                                    ) : (
                                      <span aria-hidden="true" className="booking-timeline-cell__plus">
                                        +
                                      </span>
                                    )}
                                  </button>
                                )}
                              </td>
                            );
                          })}
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>
            )}
          </CardContent>
        </Card>

        {/* Chú thích trạng thái màu sắc */}
        <div className="flex flex-wrap items-center justify-between gap-4 text-xs text-muted-foreground pt-1">
          <div className="flex items-center gap-4 flex-wrap">
            <span className="flex items-center gap-1.5">
              <span className="size-3 rounded-sm border border-border bg-card"></span> Còn trống
            </span>
            <span className="flex items-center gap-1.5">
              <span className="size-3 rounded-sm bg-primary"></span> Đang chọn
            </span>
            <span className="flex items-center gap-1.5">
              <span className="size-3 rounded-sm bg-info"></span> Đang kéo chuột
            </span>
            <span className="flex items-center gap-1.5">
              <span className="size-3 rounded-sm bg-muted/80"></span> Đã đặt
            </span>
            <span className="flex items-center gap-1.5">
              <span className="size-3 rounded-sm bg-muted/30 border border-border text-[9px] flex items-center justify-center text-muted-foreground/60 font-bold">
                ✕
              </span>
              {" Đã qua"}
            </span>
            <span className="flex items-center gap-1.5">
              <span className="size-3 rounded-sm bg-primary text-[8px] text-primary-foreground flex items-center justify-center font-bold">
                ●
              </span>
              {" Giờ hiện tại"}
            </span>
          </div>
          <div className="flex items-center gap-1 text-[11px] text-muted-foreground">
            <MousePointerClick className="size-3.5 text-primary" />
            <span>Kéo chuột hoặc bấm vào ô để chọn ca thi đấu liên tục 30p, 60p, 90p, 120p...</span>
          </div>
        </div>

        {/* Tùy chọn loại đặt sân: Private Booking hoặc Tạo kèo Open Play (Q1) */}
        <Card className="rounded-2xl border-border bg-card shadow-xs">
          <CardContent className="space-y-4 p-4 sm:p-5">
            <div className="flex flex-wrap items-center justify-between gap-3">
              <div>
                <h2 className="text-sm font-bold text-foreground">Hình thức đặt sân</h2>
                <p className="text-xs text-muted-foreground">
                  {isOpenPlay
                    ? 'Tạo kèo Open Play công khai sau khi thanh toán. Bạn sẽ xác nhận SĐT ở bước tiếp theo.'
                    : 'Đặt sân riêng cho nhóm quen của bạn.'}
                </p>
              </div>
              <div className="inline-flex rounded-full border border-border bg-muted p-1">
                <button
                  type="button"
                  onClick={() => setIsOpenPlay(false)}
                  className={cn(
                    'cursor-pointer rounded-full px-3.5 py-1.5 text-xs font-bold transition-all',
                    !isOpenPlay
                      ? 'bg-foreground text-background shadow-xs'
                      : 'text-muted-foreground hover:text-foreground'
                  )}
                >
                  Đặt sân riêng
                </button>
                <button
                  type="button"
                  disabled={selectedCourt?.openPlayEnabled === false}
                  onClick={() => setIsOpenPlay(true)}
                  className={cn(
                    'cursor-pointer rounded-full px-3.5 py-1.5 text-xs font-bold transition-all disabled:cursor-not-allowed disabled:opacity-50',
                    isOpenPlay
                      ? 'bg-foreground text-background shadow-xs'
                      : 'text-muted-foreground hover:text-foreground'
                  )}
                >
                  Tạo kèo Open Play
                </button>
              </div>
            </div>

            {isOpenPlay && (
              <div className="grid gap-3 border-t border-border pt-4 sm:grid-cols-2 lg:grid-cols-3">
                <label className="grid gap-1 text-xs font-semibold sm:col-span-2">
                  Tên buổi Open Play <span className="text-destructive">*</span>
                  <Input
                    required
                    minLength={3}
                    maxLength={100}
                    placeholder="Ví dụ: Giao lưu Cầu lông tối thứ 6"
                    value={openPlayTitle}
                    onChange={(e) => setOpenPlayTitle(e.target.value)}
                  />
                </label>
                <label className="grid gap-1 text-xs font-semibold">
                  Trình độ
                  <Select2
                    value={openPlayLevel}
                    onChange={(e) => setOpenPlayLevel(e.target.value)}
                    className="h-9 rounded-md border border-input bg-background px-2 text-xs"
                  >
                    {openPlayLevels.map((item) => (
                      <option key={item} value={item}>
                        {item}
                      </option>
                    ))}
                  </Select2>
                </label>
                <label className="grid gap-1 text-xs font-semibold">
                  Số người tối thiểu (≥ 2)
                  <Input
                    type="number"
                    min="2"
                    max={openPlayMaxPlayers || '100'}
                    value={openPlayMinPlayers}
                    onChange={(e) => setOpenPlayMinPlayers(e.target.value)}
                  />
                </label>
                <label className="grid gap-1 text-xs font-semibold">
                  Sức chứa tối đa
                  <Input
                    type="number"
                    min={openPlayMinPlayers || '2'}
                    max="100"
                    value={openPlayMaxPlayers}
                    onChange={(e) => setOpenPlayMaxPlayers(e.target.value)}
                  />
                </label>
                <label className="grid gap-1 text-xs font-semibold">
                  Số người có sẵn (gồm bạn)
                  <Input
                    type="number"
                    min="1"
                    max={openPlayMaxPlayers || '100'}
                    value={openPlayInitialPlayers}
                    onChange={(e) => setOpenPlayInitialPlayers(e.target.value)}
                  />
                </label>
                <label className="grid gap-1 text-xs font-semibold sm:col-span-2">
                  Hạn chốt tham gia (trước giờ chơi ít nhất 1 tiếng · UTC+7)
                  <Input
                    type="datetime-local"
                    value={openPlayDeadline}
                    max={maxJoinDeadlineLocal || undefined}
                    onChange={(e) => setOpenPlayDeadline(e.target.value)}
                  />
                </label>
                <label className="grid gap-1 text-xs font-semibold sm:col-span-2 lg:col-span-3">
                  Mô tả buổi chơi (tùy chọn)
                  <textarea
                    rows={2}
                    maxLength={500}
                    placeholder="Ghi chú về trình độ, phí chia sân thu tại sân..."
                    value={openPlayDescription}
                    onChange={(e) => setOpenPlayDescription(e.target.value)}
                    className="rounded-md border border-input bg-background p-2 text-xs"
                  />
                </label>
              </div>
            )}
          </CardContent>
        </Card>

        {/* THANH TỔNG KẾT ĐẶT SÂN & TIẾP TỤC (STICKY BOTTOM BAR) */}
        <BookingSummaryBar
          recovery={recovery}
          courtName={selectedCourt?.name}
          dateText={currentDay.displayDate}
          timeText={formattedRange}
          total={totalPrice}
          icon={
            isFootball
              ? String.fromCodePoint(0x26bd)
              : isBadminton
                ? String.fromCodePoint(0x1f3f8)
                : String.fromCodePoint(0x1f3c5)
          }
          selectionLabel={
            selectedCellIndices.length > 0
              ? `${totalMinutes} phút (${selectedSlotsData.length} khung giờ)`
              : ''
          }
          canContinue={selectedSlotsData.length > 0 && !isLoadingAvail}
          onContinue={handleContinue}
          onClear={
            selectedCellIndices.length > 0
              ? () => {
                  setSelectedCellIndices([]);
                  setSelectedCourt(null);
                }
              : undefined
          }
        />
      </div>
    </div>
  );
}
