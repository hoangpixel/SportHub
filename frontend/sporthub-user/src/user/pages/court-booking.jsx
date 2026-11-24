import { buildCourtSlotColumns, slotMinutes, pricedSelection, gridCellState, venueDate, venueTime, shiftVenueDate, slotTime } from '@/services/court-contract.mjs';
import { useParams, Link, useNavigate } from 'react-router-dom';
import { useState, useEffect, useMemo, useRef } from 'react';
import { ChevronRight, MapPin, Clock, Users, Home, AlertCircle, Check, MousePointerClick, X, Zap, Calendar, ArrowRight, ShieldCheck, Phone } from 'lucide-react';
import { Card, CardContent } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { getCourt, getCourts, getVenue, getAvailability, getCourtBaseSlots, apiError, getDefaultCourtImage } from '@/services/venueService';
import { cn } from '@/services/utils';
import { showToast } from '@/services/toast';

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

  const [now, setNow] = useState(() => Date.now());
  const daysList = generateUpcomingDays(now);
  const [selectedDayIndex, setSelectedDayIndex] = useState(0);
  const currentDay = daysList[selectedDayIndex] || daysList[0];

  const [currentCourt, setCurrentCourt] = useState(null);
  const [venue, setVenue] = useState(null);
  const [allCourts, setAllCourts] = useState([]);
  const [courtsAvailabilityMap, setCourtsAvailabilityMap] = useState({});
  const [availabilityDate, setAvailabilityDate] = useState('');
  const [availabilityError, setAvailabilityError] = useState('');
  const [revision, setRevision] = useState(0);
  const [courtSlotRows, setCourtSlotRows] = useState([]);
  const masterTimelineSlots = useMemo(() => buildCourtSlotColumns(courtSlotRows), [courtSlotRows]);
  const [isLoadingCourt, setIsLoadingCourt] = useState(true);
  const [isLoadingAvail, setIsLoadingAvail] = useState(false);
  const [error, setError] = useState(null);

  // Lựa chọn hiện tại của người dùng
  const [selectedCourt, setSelectedCourt] = useState(null);
  const [selectedCellIndices, setSelectedCellIndices] = useState([]); // mảng các index trong masterTimelineSlots

  // Kéo thả chuột (Drag-to-select) states
  const [isDragging, setIsDragging] = useState(false);
  const [dragCourtId, setDragCourtId] = useState(null);
  const [dragStartIndex, setDragStartIndex] = useState(null);
  const [dragCurrentIndex, setDragCurrentIndex] = useState(null);
  const [colWidth, setColWidth] = useState(100); // 100px mỗi ô 30p để hiển thị trọn vẹn "06:00 - 06:30"
  const timelineScrollRef = useRef(null);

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
  const isFootball = currentCourt?.sportId === 1 || sportName.toLowerCase().includes('bóng đá') || sportName.toLowerCase().includes('football');
  const isBadminton = sportName.toLowerCase().includes('cầu lông') || sportName.toLowerCase().includes('badminton');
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
      { id: 60, label: 'Trận 60p (Tiêu chuẩn)', desc: 'Chọn ca thực tế 60 phút', icon: isBadminton ? '🏸' : isTennis ? '🎾' : '🏓' },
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
            courtType: res.courtType || 'Sân tiêu chuẩn',
            capacity: res.capacity ? `${res.capacity} người` : 'Chưa cập nhật',
            description: res.description || 'Chưa cập nhật mô tả.',
            address: res.venueAddress || 'Chưa cập nhật địa chỉ',
            sportName: res.sportName || (res.sportId === 1 ? 'Bóng đá' : 'Thể thao'),
            defaultMatchDurationMinutes: res.defaultMatchDurationMinutes || (res.sportId === 1 ? 90 : 60),
            basePrice: res.minPrice,
          };
          setCurrentCourt(cData);
          setSelectedCourt(cData);

          const venueData = await getVenue(res.venueId);
          if (!active) return;
          setVenue({ ...venueData, phone: venueData.phoneNumber || '',
            openTime: venueData.openTime?.slice(0, 5), closeTime: venueData.closeTime?.slice(0, 5) });

          // Lấy danh sách toàn bộ các sân thuộc cơ sở này để xếp theo hàng ngang (Sân 1, Sân 2...)
          const targetVenueId = res.venueId || res.venue?.id;
          if (targetVenueId) {
            getCourts({ venueId: targetVenueId })
              .then((courtsRes) => {
                if (!active) return;
                const list = Array.isArray(courtsRes) ? courtsRes : (courtsRes?.items || []);
                if (!list.some((item) => item.id === cData.id)) {
                  list.unshift(cData);
                }
                // Sắp xếp sân theo thứ tự tên (Sân 1, Sân 2...)
                list.sort((a, b) => a.name.localeCompare(b.name, undefined, { numeric: true }));
                setAllCourts(list);
              })
              .catch(error => {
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

    const promises = allCourts.map(async court => {
      const reads = await Promise.allSettled([
        getCourtBaseSlots(court.id, currentDay.dateStr),
        getAvailability(court.id, currentDay.dateStr),
        court.id === currentCourt?.id ? Promise.resolve(currentCourt) : getCourt(court.id)
      ]);
      return { courtId: court.id,
        baseSlots: reads[0].status === 'fulfilled' ? reads[0].value : null,
        slots: reads[1].status === 'fulfilled' ? reads[1].value : null,
        schedule: reads[2].status === 'fulfilled' ? reads[2].value.schedules : null,
        errors: reads.filter(read => read.status === 'rejected').map(read => apiError(read.reason)) };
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
        setAvailabilityError([...new Set(results.flatMap(result => result.errors))].join(' '));
        setAvailabilityDate(currentDay.dateStr);
        setSelectedCellIndices([]); // Reset lựa chọn khi đổi ngày
      })
      .catch(error => { if (active) setAvailabilityError(apiError(error)); })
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
    const state = gridCellState(slot, availability, currentDay.dateStr, now,
      courtSlotRows.find(row => row.courtId === court.id)?.schedule);
    const match = Array.isArray(availability) ? availability.find(item => item.timeSlotId === slot.id) : null;
    const baseSlots = availabilityDate === currentDay.dateStr
      ? courtSlotRows.find(row => row.courtId === court.id)?.baseSlots : null;
    const metadata = match && Object.hasOwn(match, 'isPeak') ? match
      : Array.isArray(baseSlots) ? baseSlots.find(item => item.timeSlotId === slot.id) : null;
    return { ...(state || { status: 'available', label: 'Còn trống' }),
      price: match?.price, timeSlotId: match?.timeSlotId, slot,
      isPeak: typeof metadata?.isPeak === 'boolean' ? metadata.isPeak : null,
      peakStartTime: metadata?.peakStartTime, peakEndTime: metadata?.peakEndTime };
  };

  // Click 1 ô: Nếu có preset ca chuẩn thì tự chọn đủ số ô liên tục, hoặc chọn các khung giờ liên tiếp sát nhau
  const handleCellClick = (court, slotIndex) => {
    const cell = getCellData(court, slotIndex);
    if (cell.status !== 'available') return;

    // Nếu đang chọn trên cùng sân và click vào ô sát cạnh liền kề (ngay sau hoặc ngay trước) -> Mở rộng thêm khung giờ liên tiếp
    if (selectedCourt?.id === court.id && selectedCellIndices.length > 0) {
      const minIdx = Math.min(...selectedCellIndices);
      const maxIdx = Math.max(...selectedCellIndices);

      if (masterTimelineSlots[slotIndex].start === masterTimelineSlots[maxIdx].end) {
        const nextIndices = [...selectedCellIndices, slotIndex].sort((a, b) => a - b);
        setSelectedCellIndices(nextIndices);
        const first = masterTimelineSlots[minIdx];
        const last = masterTimelineSlots[slotIndex];
        showToast(`Đã chọn thêm: ${first.start} – ${last.end} (${nextIndices.reduce((sum, index) => sum + slotMinutes(masterTimelineSlots[index]), 0)} phút)`, 'info');
        return;
      }

      if (masterTimelineSlots[slotIndex].end === masterTimelineSlots[minIdx].start) {
        const nextIndices = [slotIndex, ...selectedCellIndices].sort((a, b) => a - b);
        setSelectedCellIndices(nextIndices);
        const first = masterTimelineSlots[slotIndex];
        const last = masterTimelineSlots[maxIdx];
        showToast(`Đã chọn thêm: ${first.start} – ${last.end} (${nextIndices.reduce((sum, index) => sum + slotMinutes(masterTimelineSlots[index]), 0)} phút)`, 'info');
        return;
      }

      // Nếu bấm vào chính ô biên (đầu hoặc cuối) -> Thu hẹp bớt 1 ô
      if (selectedCellIndices.length > 1) {
        if (slotIndex === maxIdx) {
          setSelectedCellIndices(selectedCellIndices.filter((idx) => idx !== slotIndex));
          return;
        }
        if (slotIndex === minIdx) {
          setSelectedCellIndices(selectedCellIndices.filter((idx) => idx !== slotIndex));
          return;
        }
      }
    }

    // Chế độ tự do: Toggle 1 ô đơn lẻ
    if (selectedDuration === 0) {
      if (selectedCourt?.id === court.id && selectedCellIndices.includes(slotIndex)) {
        const next = selectedCellIndices.filter((idx) => idx !== slotIndex);
        setSelectedCellIndices(next);
        if (next.length === 0) setSelectedCourt(null);
      } else {
        setSelectedCourt(court);
        setSelectedCellIndices([slotIndex]);
      }
      return;
    }

    // Chế độ ca chuẩn (ví dụ 90 phút = 3 ô, 60 phút = 2 ô)
    let remaining = selectedDuration;
    let cursor = masterTimelineSlots[slotIndex].start;
    const targetIndices = [];
    while (remaining > 0) {
      const next = targetIndices.length === 0 ? masterTimelineSlots[slotIndex] : masterTimelineSlots.find(column =>
        column.start === cursor && slotMinutes(column) <= remaining && getCellData(court, column.index).status === 'available');
      if (!next || slotMinutes(next) > remaining || getCellData(court, next.index).status !== 'available') {
        showToast('Không có các ca thực tế liền nhau đúng thời lượng đã chọn.', 'error');
        return;
      }
      targetIndices.push(next.index);
      remaining -= slotMinutes(next);
      cursor = next.end;
    }

    // Nếu đang chọn đúng dải này trên sân này thì bỏ chọn
    const isSame =
      selectedCourt?.id === court.id &&
      selectedCellIndices.length === targetIndices.length &&
      selectedCellIndices.every((val, idx) => val === targetIndices[idx]);

    if (isSame) {
      setSelectedCellIndices([]);
      setSelectedCourt(null);
    } else {
      setSelectedCourt(court);
      setSelectedCellIndices(targetIndices);
      const startStr = masterTimelineSlots[targetIndices[0]].start;
      const endStr = masterTimelineSlots[targetIndices[targetIndices.length - 1]].end;
      showToast(`Đã chọn ${court.name}: ${startStr} – ${endStr} (${selectedDuration} phút)`, 'success');
    }
  };

  // Kéo thả chuột (Drag-to-select)
  const handleMouseDown = (court, slotIndex, e) => {
    if (e.button !== 0) return; // Chỉ nhận chuột trái
    const cell = getCellData(court, slotIndex);
    if (cell.status !== 'available') return;

    setIsDragging(true);
    setDragCourtId(court.id);
    setDragStartIndex(slotIndex);
    setDragCurrentIndex(slotIndex);
  };

  const handleMouseEnter = (court, slotIndex) => {
    if (!isDragging) return;
    if (dragCourtId === court.id) {
      setDragCurrentIndex(slotIndex);
    }
  };

  const finishDrag = () => {
    if (!isDragging || dragCourtId === null || dragStartIndex === null || dragCurrentIndex === null) {
      setIsDragging(false);
      setDragCourtId(null);
      setDragStartIndex(null);
      setDragCurrentIndex(null);
      return;
    }

    const court = allCourts.find((c) => c.id === dragCourtId);
    if (!court) {
      setIsDragging(false);
      return;
    }

    const start = Math.min(dragStartIndex, dragCurrentIndex);
    const end = Math.max(dragStartIndex, dragCurrentIndex);

    // Nếu chỉ click tại 1 ô
    if (start === end) {
      setIsDragging(false);
      setDragCourtId(null);
      setDragStartIndex(null);
      setDragCurrentIndex(null);
      handleCellClick(court, start);
      return;
    }

    // Kéo qua dải nhiều ô liên tục
    const validIndices = [];
    for (let i = start; i <= end; i++) {
      const cData = getCellData(court, i);
      if (cData.status !== 'available') {
        if (validIndices.length === 0) {
          showToast('Khung giờ bắt đầu không khả dụng!', 'error');
          setIsDragging(false);
          setDragCourtId(null);
          setDragStartIndex(null);
          setDragCurrentIndex(null);
          return;
        }
        showToast(`Đã chọn ${validIndices.length} ô liên tục trước khung giờ không khả dụng.`, 'info');
        break;
      }
      validIndices.push(i);
    }

    try {
      pricedSelection(validIndices.map(index => masterTimelineSlots[index]), courtsAvailabilityMap[court.id], currentDay.dateStr);
    } catch (error) {
      showToast(apiError(error), 'error');
      setIsDragging(false);
      return;
    }
    setSelectedCourt(court);
    setSelectedCellIndices(validIndices);

    const firstSlot = masterTimelineSlots[validIndices[0]];
    const lastSlot = masterTimelineSlots[validIndices[validIndices.length - 1]];
    showToast(`Đã kéo chọn ${court.name}: ${firstSlot.start} – ${lastSlot.end} (${validIndices.reduce((sum, index) => sum + slotMinutes(masterTimelineSlots[index]), 0)} phút)`, 'success');

    setIsDragging(false);
    setDragCourtId(null);
    setDragStartIndex(null);
    setDragCurrentIndex(null);
  };

  // Window global mouseup để không bị kẹt drag
  useEffect(() => {
    const onWindowMouseUp = () => {
      if (isDragging) finishDrag();
    };
    window.addEventListener('mouseup', onWindowMouseUp);
    return () => window.removeEventListener('mouseup', onWindowMouseUp);
  }, [isDragging, dragCourtId, dragStartIndex, dragCurrentIndex, allCourts]);

  // Touch handlers cho vuốt chọn trên điện thoại
  const handleTouchStart = (court, slotIndex) => {
    const cell = getCellData(court, slotIndex);
    if (cell.status !== 'available') return;
    setIsDragging(true);
    setDragCourtId(court.id);
    setDragStartIndex(slotIndex);
    setDragCurrentIndex(slotIndex);
  };

  const handleTouchMove = (e) => {
    if (!isDragging) return;
    const touch = e.touches[0];
    const targetElement = document.elementFromPoint(touch.clientX, touch.clientY);
    const cellBtn = targetElement?.closest('[data-timeline-cell]');
    if (cellBtn) {
      const cId = Number(cellBtn.getAttribute('data-court-id'));
      const sIdx = Number(cellBtn.getAttribute('data-slot-index'));
      if (cId === dragCourtId && !isNaN(sIdx)) {
        setDragCurrentIndex(sIdx);
      }
    }
  };

  const handleTouchEnd = () => {
    if (isDragging) finishDrag();
  };

  // Danh sách các khung giờ được chọn để tính tiền & truyền sang trang Xác nhận
  const selectedSlotsData = useMemo(() => {
    if (!selectedCourt || selectedCellIndices.length === 0) return [];
    return selectedCellIndices.map((idx) => {
      const slot = masterTimelineSlots[idx];
      const cell = getCellData(selectedCourt, idx);
      return {
        id: cell.timeSlotId,
        start: slot.start,
        end: slot.end,
        price: cell.price,
        status: 'available',
      };
    });
  }, [selectedCourt, selectedCellIndices, courtsAvailabilityMap]);

  const totalPrice = useMemo(() => {
    return selectedSlotsData.reduce((sum, s) => sum + s.price, 0);
  }, [selectedSlotsData]);

  const totalMinutes = selectedSlotsData.reduce((sum, slot) => sum + slotMinutes(slot), 0);

  const formattedRange = useMemo(() => {
    if (selectedCellIndices.length === 0) return 'Chưa chọn';
    const first = masterTimelineSlots[selectedCellIndices[0]];
    const last = masterTimelineSlots[selectedCellIndices[selectedCellIndices.length - 1]];
    return `${first.start} – ${last.end}`;
  }, [selectedCellIndices]);

  const handleContinue = () => {
    if (!selectedCourt || selectedSlotsData.length === 0) return;
    try {
      pricedSelection(selectedSlotsData, courtsAvailabilityMap[selectedCourt.id], currentDay.dateStr);
      if (availabilityDate !== currentDay.dateStr) throw new Error('Vui lòng tải lại lịch sân.');
    } catch (error) {
      showToast(apiError(error), 'error');
      return;
    }
    navigate('/booking-confirm', {
      state: {
        court: selectedCourt,
        venue,
        dateText: currentDay.displayDate,
        selectedSlots: selectedSlotsData,
        totalPrice,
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
        <p className="text-xs text-muted-foreground">Sân thể thao không tồn tại hoặc đã tạm dừng hoạt động.</p>
        <Button asChild className="rounded-full font-bold px-6 bg-foreground text-background hover:bg-foreground/90">
          <Link to="/venues">Quay lại danh sách cơ sở</Link>
        </Button>
      </div>
    );
  }

  return (
    <div className="py-6 bg-background select-none min-h-[85vh]">
      {availabilityError && <p role="alert" className="p-4 text-destructive">{availabilityError} <Button onClick={() => setRevision(value => value + 1)}>Thử lại</Button></p>}
      {!isLoadingAvail && !availabilityError && masterTimelineSlots.length === 0 && <p role="status" className="p-4">Chưa có khung giờ mở bán.</p>}
      <div className="mx-auto max-w-[1440px] px-4 sm:px-6 lg:px-8 space-y-5">
        {/* Breadcrumb */}
        <div className="flex items-center gap-2 text-xs text-muted-foreground">
          <Link to="/" className="hover:text-foreground">Sân thể thao</Link>
          <ChevronRight className="size-3" />
          <Link to={`/venues/${venue?.id || ''}`} className="hover:text-foreground">{venue?.name || 'Cơ sở'}</Link>
          <ChevronRight className="size-3" />
          <span className="font-semibold text-foreground">{currentCourt.name}</span>
        </div>

        {/* Thông tin cơ sở & Sân */}
        <div className="flex flex-col md:flex-row md:items-center md:justify-between gap-4 bg-card border border-border p-5 rounded-2xl shadow-xs">
          <div className="space-y-1.5">
            <div className="flex items-center gap-2">
              <span className="px-2.5 py-0.5 rounded-full text-[11px] font-bold uppercase tracking-wider bg-primary/10 text-primary border border-primary/20">
                {isFootball ? '⚽ Bóng đá' : isBadminton ? '🏸 Cầu lông' : '🏅 Sân thể thao'}
              </span>
              <span className="text-xs font-semibold text-muted-foreground">• Mở cửa: {venue?.openTime || '05:00'} – {venue?.closeTime || '23:00'}</span>
            </div>
            <h1 className="text-2xl font-black tracking-tight text-foreground">{venue?.name}</h1>
            <p className="text-xs text-muted-foreground flex items-center gap-1.5">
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
          <div className="flex flex-col sm:flex-row sm:items-center gap-3 shrink-0">
            <div className="flex flex-col gap-1.5">
              <span className="text-[11px] font-bold text-muted-foreground uppercase tracking-wider flex items-center gap-1">
                <Zap className="size-3.5 text-emerald-600" /> Chọn quy cách ca thi đấu:
              </span>
              <div className="flex flex-wrap gap-1.5">
                {durationPresets.map((preset) => {
                  const isActive = selectedDuration === preset.id;
                  return (
                    <button
                      key={preset.id}
                      type="button"
                      onClick={() => {
                        setSelectedDuration(preset.id);
                        setSelectedCellIndices([]);
                      }}
                      className={cn(
                        'px-3 py-1.5 rounded-xl border text-xs font-bold transition-all cursor-pointer flex items-center gap-1.5',
                        isActive
                          ? 'bg-foreground text-background border-foreground shadow-xs'
                          : 'bg-muted/40 hover:bg-muted text-foreground border-border'
                      )}
                    >
                      <span>{preset.icon}</span>
                      <span>{preset.id === 0 ? 'Tự do (Kéo thả)' : `${preset.id} phút`}</span>
                    </button>
                  );
                })}
              </div>
            </div>

            {/* Phóng to / Thu nhỏ ô lịch để không bị chi chít & Nút đưa giờ hiện tại lên trước */}
            <div className="flex flex-col gap-1.5 sm:border-l sm:pl-3 border-border">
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
                    className="h-8 px-2.5 rounded-lg border-emerald-500/40 text-emerald-700 dark:text-emerald-300 hover:bg-emerald-50 dark:hover:bg-emerald-950/40 text-xs font-bold flex items-center gap-1.5 cursor-pointer shadow-2xs"
                  >
                    <span className="size-2 rounded-full bg-red-500 animate-ping"></span>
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
                        ? 'bg-emerald-600 text-white border-emerald-600 shadow-xs'
                        : 'bg-card text-foreground border-border hover:bg-muted'
                    )}
                    title={onlyFromCurrentTime ? 'Đang chỉ hiện từ giờ hiện tại. Bấm để xem toàn bộ ngày' : 'Bấm để đưa giờ hiện tại lên đầu và ẩn các giờ đã qua'}
                  >
                    <Clock className="size-3" />
                    <span>{onlyFromCurrentTime ? 'Từ giờ này' : 'Cả ngày'}</span>
                  </button>
                )}

                <div className="flex items-center gap-1 border border-border rounded-xl p-0.5 bg-card text-xs">
                  <button
                    type="button"
                    className={cn("px-2 py-1 rounded-lg text-xs font-semibold cursor-pointer transition-colors", colWidth === 80 ? "bg-foreground text-background font-bold shadow-xs" : "hover:bg-muted text-foreground")}
                    onClick={() => setColWidth(80)}
                  >
                    Gọn (80px)
                  </button>
                  <button
                    type="button"
                    className={cn("px-2 py-1 rounded-lg text-xs font-semibold cursor-pointer transition-colors", colWidth === 100 ? "bg-foreground text-background font-bold shadow-xs" : "hover:bg-muted text-foreground")}
                    onClick={() => setColWidth(100)}
                  >
                    Chuẩn (100px)
                  </button>
                  <button
                    type="button"
                    className={cn("px-2 py-1 rounded-lg text-xs font-semibold cursor-pointer transition-colors", colWidth === 130 ? "bg-foreground text-background font-bold shadow-xs" : "hover:bg-muted text-foreground")}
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
                <span className={cn('text-[10px] font-bold uppercase tracking-wider', isSelected ? 'text-background/80' : 'text-muted-foreground')}>
                  {d.isToday ? 'Hôm nay' : d.dayOfWeek}
                </span>
                <span className="text-sm font-extrabold font-mono">{d.displayDate.slice(0, 5)}</span>
              </button>
            );
          })}
        </div>

        {/* THÔNG BÁO LƯU Ý MÀU ĐỎ (Khớp chính xác ảnh người dùng gửi) */}
        <div className="text-red-600 text-xs font-semibold flex items-center gap-1.5 bg-red-50/60 dark:bg-red-950/20 border border-red-200 dark:border-red-900/40 px-3.5 py-2 rounded-xl">
          <span className="size-2 rounded-full bg-red-600 shrink-0"></span>
          <span>
            <strong className="text-red-700 underline font-bold">Lưu ý:</strong> Khách hàng muốn đặt sân cố định vui lòng liên hệ trực tiếp với sân.
          </span>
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
                <table className="schedule-matrix border-collapse min-w-max text-xs">
                  {/* Trục thời gian Header (5:00, 5:30, 6:00, 6:30, 7:00...) */}
                  <thead>
                    <tr className="bg-[#eaf6f7] dark:bg-[#132c30] border-b border-border/80">
                      {/* Cột Tên sân Sticky bên trái */}
                      <th className="sticky left-0 z-20 bg-[#eaf6f7] dark:bg-[#132c30] px-4 py-3 text-left font-bold text-foreground w-36 min-w-[140px] border-r border-border/80 shadow-[2px_0_5px_-2px_rgba(0,0,0,0.1)]">
                        Sân / Giờ
                      </th>

                      {/* Các cột mốc thời gian 30 phút - Độ rộng cố định rõ ràng */}
                      {displayedSlots.map((slot) => {
                        const isCurrentSlot = currentDay.isToday && nowTimeStr >= slot.start && nowTimeStr < slot.end;
                        const isPeak = allCourts.some(court => getCellData(court, slot.index).isPeak === true);

                        return (
                          <th
                            key={slot.index}
                            data-time-slot-id={slot.id}
                            data-current={isCurrentSlot || undefined}
                            data-peak={isPeak || undefined}
                            style={{ minWidth: `${colWidth}px`, width: `${colWidth}px` }}
                            className={cn(
                              "px-1 py-1.5 text-center font-mono text-xs border-r border-border/50 whitespace-nowrap overflow-hidden transition-colors",
                              isPeak
                                ? "schedule-peak-header font-extrabold"
                                : "text-muted-foreground font-bold"
                            )}
                            title={isCurrentSlot ? `Bây giờ (${slot.label})` : slot.label}
                          >
                            <div className="flex flex-col items-center justify-center leading-tight">
                              {isCurrentSlot && (
                                <span className="text-[9px] uppercase tracking-wider bg-emerald-600 text-white font-black px-1.5 py-0.2 rounded-full flex items-center gap-1 mb-0.5">
                                  <span className="size-1 rounded-full bg-white"></span>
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

                      return (
                        <tr key={court.id} className="hover:bg-muted/10 transition-colors">
                          {/* Tên sân bên trái (Sân 1, Sân 2...) Sticky */}
                          <td className="sticky left-0 z-10 bg-card px-4 py-3 font-bold text-foreground border-r border-border/80 whitespace-nowrap shadow-[2px_0_5px_-2px_rgba(0,0,0,0.06)] h-14">
                            <div className="flex items-center gap-1.5">
                              {isCourtFocused && <span className="size-2 rounded-full bg-emerald-500 animate-pulse"></span>}
                              <span className="font-extrabold">{court.name}</span>
                            </div>
                            <span className="text-[10px] text-muted-foreground font-normal block">
                              {court.courtType || 'Tiêu chuẩn'}
                            </span>
                          </td>

                          {/* Các ô 30 phút theo trục thời gian */}
                          {displayedSlots.map((slot) => {
                            const sIdx = slot.index;
                            const cell = getCellData(court, sIdx);
                            const isPeak = cell.isPeak === true;
                            const peakLabel = isPeak
                              ? cell.peakStartTime && cell.peakEndTime
                                ? `Cao điểm (${slotTime(cell.peakStartTime).slice(0, 5)} - ${slotTime(cell.peakEndTime).slice(0, 5)})` : 'Cao điểm'
                              : cell.isPeak === false ? 'Giờ thường' : 'Chưa có cấu hình cao điểm';
                            const isCurrentSlot = currentDay.isToday && nowTimeStr >= slot.start && nowTimeStr < slot.end;

                            // Kiểm tra xem ô này có đang được chọn không
                            const isSelected = isCourtFocused && selectedCellIndices.includes(sIdx);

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
                                  "p-0 border-r border-border/40 text-center relative h-14",
                                  isPeak ? 'schedule-peak-cell'
                                    : isCurrentSlot && !isSelected && !inDragRange && "bg-emerald-500/5 dark:bg-emerald-500/10"
                                )}
                              >
                                {cell.status !== 'available' ? (
                                  <div
                                    data-slot-status={cell.status}
                                    className={cn(
                                      "h-14 w-full flex flex-col gap-1 items-center justify-center font-bold text-[10px] cursor-not-allowed border-dashed",
                                      isPeak && cell.status !== 'occupied' ? 'bg-transparent text-foreground' : 'bg-muted/80 text-muted-foreground/60'
                                    )}
                                    title={cell.label}
                                  >
                                    {cell.label}
                                  </div>
                                ) : (
                                  <button
                                    type="button"
                                    data-timeline-cell="true"
                                    data-slot-status="available"
                                    data-court-id={court.id}
                                    data-slot-index={sIdx}
                                    onMouseDown={(e) => handleMouseDown(court, sIdx, e)}
                                    onMouseEnter={() => handleMouseEnter(court, sIdx)}
                                    onTouchStart={() => handleTouchStart(court, sIdx)}
                                    title={`${court.name} · ${slot.start} - ${slot.end} (${cell.price.toLocaleString('vi-VN')}đ) · ${peakLabel}`}
                                    className={cn(
                                      'h-14 w-full transition-all flex flex-col gap-1 items-center justify-center cursor-pointer relative',
                                      isSelected
                                        ? 'bg-emerald-600 text-white font-bold shadow-xs'
                                        : inDragRange
                                        ? 'bg-blue-600 text-white font-bold shadow-xs scale-[1.02]'
                                        : isPeak
                                        ? 'bg-transparent hover:bg-primary/10'
                                        : 'bg-card hover:bg-emerald-50 dark:hover:bg-emerald-950/30'
                                    )}
                                  >
                                    {isSelected ? (
                                      <Check className="size-4 text-white" />
                                    ) : inDragRange ? (
                                      <span className="text-[11px]">✓</span>
                                    ) : (
                                      <span className="text-xs text-muted-foreground/20 hover:text-muted-foreground/80 font-mono font-bold">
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
            <span className="flex items-center gap-1.5" title="Giờ cao điểm do cơ sở cấu hình; giá hiển thị đã là giá của khung giờ, không cộng thêm phụ phí.">
              <span className="schedule-peak-swatch size-2.5 rounded-full"></span> Cao điểm (đã lưu)
            </span>
            <span className="flex items-center gap-1.5">
              <span className="size-3 rounded-sm bg-emerald-600"></span> Đang chọn
            </span>
            <span className="flex items-center gap-1.5">
              <span className="size-3 rounded-sm bg-blue-600"></span> Đang kéo chuột
            </span>
            <span className="flex items-center gap-1.5">
              <span className="size-3 rounded-sm bg-muted/80"></span> Đã có lịch
            </span>
            <span className="flex items-center gap-1.5">
              <span className="size-3 rounded-sm bg-muted/30 border border-border text-[9px] flex items-center justify-center text-muted-foreground/60 font-bold">✕</span> Đã qua giờ
            </span>
            <span>Đang trong giờ</span>
            <span>Không khả dụng / Không mở bán</span>
            <span>Chưa có giá</span>
            <span>Không có dữ liệu</span>
            <span className="flex items-center gap-1.5">
              <span className="size-3 rounded-sm bg-emerald-600 text-[8px] text-white flex items-center justify-center font-bold">●</span> Giờ hiện tại
            </span>
          </div>
          <div className="flex items-center gap-1 text-[11px] text-muted-foreground">
            <MousePointerClick className="size-3.5 text-primary" />
            <span>Kéo chuột hoặc bấm vào ô để chọn ca thi đấu liên tục 30p, 60p, 90p, 120p...</span>
          </div>
        </div>

        {/* THANH TỔNG KẾT ĐẶT SÂN & TIẾP TỤC (STICKY BOTTOM BAR) */}
        <div className="sticky bottom-4 z-30 bg-card/95 backdrop-blur-md border border-border p-4 rounded-2xl shadow-xl flex flex-col sm:flex-row sm:items-center sm:justify-between gap-4">
          <div className="flex items-center gap-4">
            <div className="size-11 rounded-xl bg-primary/10 text-primary flex items-center justify-center font-bold text-lg shrink-0">
              {isFootball ? '⚽' : isBadminton ? '🏸' : '🏅'}
            </div>
            <div className="space-y-0.5">
              <div className="flex items-center gap-2">
                <span className="font-extrabold text-sm text-foreground">
                  {selectedCourt ? selectedCourt.name : 'Vui lòng chọn khung giờ trên bảng'}
                </span>
                {selectedCellIndices.length > 0 && (
                  <span className="text-[11px] font-bold px-2 py-0.5 rounded-full bg-emerald-100 text-emerald-800 dark:bg-emerald-950/60 dark:text-emerald-300">
                    {totalMinutes} phút ({selectedCellIndices.length} ô)
                  </span>
                )}
              </div>
              <p className="text-xs text-muted-foreground font-mono">
                📅 {currentDay.displayDate} · 🕒 Ca: <strong className="text-foreground">{formattedRange}</strong>
              </p>
            </div>
          </div>

          <div className="flex items-center justify-between sm:justify-end gap-4 border-t sm:border-t-0 pt-3 sm:pt-0">
            <div className="text-right">
              <span className="text-[10px] text-muted-foreground uppercase font-bold block">Tổng thanh toán</span>
              <span className="text-xl font-black font-mono text-foreground">
                {totalPrice.toLocaleString('vi-VN')}đ
              </span>
            </div>

            {selectedCellIndices.length > 0 && (
              <Button
                variant="ghost"
                size="sm"
                onClick={() => {
                  setSelectedCellIndices([]);
                  setSelectedCourt(null);
                }}
                className="text-xs text-muted-foreground hover:text-destructive cursor-pointer"
              >
                Bỏ chọn
              </Button>
            )}

            <Button
              onClick={handleContinue}
              disabled={selectedCellIndices.length === 0}
              className="font-bold h-11 px-6 text-sm rounded-full bg-foreground text-background hover:bg-foreground/90 cursor-pointer shadow-md transition-all hover:scale-[1.02] active:scale-[0.98] disabled:opacity-40"
            >
              Tiếp tục đặt sân <ArrowRight className="size-4 ml-1.5" />
            </Button>
          </div>
        </div>

      </div>
    </div>
  );
}
