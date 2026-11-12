import { useState, useMemo } from 'react';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardHeader, CardTitle, CardDescription } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { TimeSlotManager } from '@/admin/components/schedule/time-slot-manager';
import { RemoteState, useRemote } from '@/components/shared/venue-api';
import { apiError, apiTime, timeText, getCourtPrices, getCourtSchedule, getTimeSlots, setCourtPrices, setCourtSchedule, getCourt, autoGenerateCourtPrices } from '@/services/venueService';
import { showToast } from '@/services/toast';
import { Clock, DollarSign, Plus, Trash2, CheckCircle2, AlertTriangle, Info, Zap, Flame, Search } from 'lucide-react';
import { cn } from '@/services/utils';

const days = ['Chủ nhật', 'Thứ hai', 'Thứ ba', 'Thứ tư', 'Thứ năm', 'Thứ sáu', 'Thứ bảy'];

function slotDurationMinutes(slot) {
  if (!slot) return 60;
  const s = timeText(slot.startTime);
  const e = timeText(slot.endTime);
  const [sh, sm] = s.split(':').map(Number);
  const [eh, em] = e.split(':').map(Number);
  if (Number.isNaN(sh) || Number.isNaN(eh)) return 60;
  return Math.max(30, (eh * 60 + (em || 0)) - (sh * 60 + (sm || 0)));
}

function isPeakTimeSlot(slot) {
  if (!slot) return false;
  const s = timeText(slot.startTime);
  return s >= '17:00' && s < '21:00';
}

export function CourtConfiguration({ courtId, onSaved }) {
  const resource = useRemote(() => Promise.all([getCourtSchedule(courtId), getCourtPrices(courtId), getTimeSlots(), getCourt(courtId)]), [courtId]);
  if (!resource.data) return <RemoteState resource={resource} />;
  return <ConfigurationForm key={courtId} courtId={courtId} data={resource.data} onSaved={onSaved} />;
}

function ConfigurationForm({ courtId, data: [savedSchedule, savedPrices, initialSlots, courtInfo], onSaved }) {
  const [slots, setSlots] = useState(initialSlots || []);
  const sortedSlots = useMemo(() => {
    return [...slots].sort((a, b) => (a.startTime || '').localeCompare(b.startTime || ''));
  }, [slots]);
  const [isTimeSlotModalOpen, setIsTimeSlotModalOpen] = useState(false);

  const isFootball = courtInfo?.sportId === 1 || courtInfo?.sportName?.toLowerCase().includes('bóng') || courtInfo?.sportName?.toLowerCase().includes('foot');

  const detectedDuration = useMemo(() => {
    if (!sortedSlots.length) return 30;
    if (sortedSlots.some(s => slotDurationMinutes(s) === 30)) return 30;
    if (sortedSlots.some(s => slotDurationMinutes(s) === 60)) return 60;
    return slotDurationMinutes(sortedSlots[0]);
  }, [sortedSlots]);

  const [autoGenForm, setAutoGenForm] = useState(() => {
    const activeSaved = (savedPrices || []).filter(p => p.isActive !== false);
    const normalSaved = activeSaved.find(p => {
      const st = timeText(p.startTime);
      return !(st >= '17:00' && st < '21:00');
    });
    const peakSaved = activeSaved.find(p => {
      const st = timeText(p.startTime);
      return st >= '17:00' && st < '21:00';
    });

    const initialNormal = normalSaved?.price ?? courtInfo?.basePrice ?? courtInfo?.minPrice ?? (detectedDuration === 30 ? (isFootball ? 100000 : 75000) : (isFootball ? 200000 : 150000));
    const initialPeak = peakSaved?.price ?? courtInfo?.peakPrice ?? (detectedDuration === 30 ? (isFootball ? 130000 : 100000) : (isFootball ? 260000 : 200000));

    return {
      durationMinutes: detectedDuration,
      basePrice: String(initialNormal),
      peakPrice: String(initialPeak),
      dayOfWeek: ''
    };
  });
  const [isAutoGenerating, setIsAutoGenerating] = useState(false);

  const reloadSlots = async () => {
    try {
      const fresh = await getTimeSlots();
      if (Array.isArray(fresh)) {
        setSlots(fresh);
        return fresh;
      }
    } catch (e) {
      console.error(e);
    }
    return slots;
  };

  const [schedule, setSchedule] = useState(() => [1, 2, 3, 4, 5, 6, 0].map(dayOfWeek => {
    const saved = savedSchedule?.find(item => item.dayOfWeek === dayOfWeek);
    return {
      dayOfWeek,
      openTime: timeText(saved?.openTime) || '06:00',
      closeTime: timeText(saved?.closeTime) || '23:00',
      isClosed: saved?.isClosed ?? false
    };
  }));

  const [prices, setPrices] = useState(() => (savedPrices || []).map(price => ({
    ...price,
    dayOfWeek: price.dayOfWeek ?? '',
    effectiveFrom: price.effectiveFrom?.slice(0, 10) || '',
    effectiveTo: price.effectiveTo?.slice(0, 10) || '',
    isActive: price.isActive ?? true
  })));

  const [saving, setSaving] = useState(false);
  const [priceFilter, setPriceFilter] = useState({ text: '', day: '', active: '' });
  const [error, setError] = useState('');

  const handleRunAutoGenerate = async () => {
    setIsAutoGenerating(true);
    setError('');
    try {
      const targetDuration = Number(autoGenForm.durationMinutes) || 30;
      const normalPrice = Number(autoGenForm.basePrice) || 0;
      const peakPrice = Number(autoGenForm.peakPrice) || normalPrice;
      const targetDay = autoGenForm.dayOfWeek === '' ? '' : String(autoGenForm.dayOfWeek);

      try {
        await autoGenerateCourtPrices(courtId, {
          durationMinutes: targetDuration,
          basePrice: normalPrice,
          peakPrice,
          dayOfWeek: targetDay === '' ? null : Number(targetDay)
        });
        await reloadSlots();
        const freshPrices = await getCourtPrices(courtId);
        if (Array.isArray(freshPrices)) {
          setPrices(freshPrices.map(price => ({
            ...price,
            dayOfWeek: price.dayOfWeek ?? '',
            effectiveFrom: price.effectiveFrom?.slice(0, 10) || '',
            effectiveTo: price.effectiveTo?.slice(0, 10) || '',
            isActive: price.isActive ?? true
          })));
        }
        showToast('Đã áp dụng nhanh bảng giá theo ca cho toàn bộ khung giờ!', 'success');
        if (onSaved) onSaved();
        return;
      } catch {
        // Fallback trực tiếp trên danh sách khung giờ hiện có
      }

      const currentSlots = await reloadSlots();
      const matchingSlots = currentSlots.filter(s => slotDurationMinutes(s) === targetDuration);
      const slotsToUse = matchingSlots.length > 0 ? matchingSlots : currentSlots;

      if (!slotsToUse.length) {
        showToast('Chưa có khung giờ nào trong hệ thống. Hãy bấm "Quản lý danh mục khung giờ" để tạo trước.', 'error');
        return;
      }

      const remainingRows = prices.filter(p => String(p.dayOfWeek ?? '') !== targetDay);
      const generatedRows = slotsToUse.map(slot => ({
        timeSlotId: slot.id,
        dayOfWeek: targetDay,
        price: String(isPeakTimeSlot(slot) ? peakPrice : normalPrice),
        effectiveFrom: '',
        effectiveTo: '',
        isActive: true
      }));

      const nextPrices = [...remainingRows, ...generatedRows];
      setPrices(nextPrices);

      await setCourtPrices(courtId, nextPrices.map(row => ({
        timeSlotId: Number(row.timeSlotId),
        dayOfWeek: row.dayOfWeek === '' ? null : Number(row.dayOfWeek),
        price: Number(row.price),
        effectiveFrom: row.effectiveFrom || null,
        effectiveTo: row.effectiveTo || null,
        isActive: row.isActive
      })));

      showToast(`Đã tạo và lưu ${generatedRows.length} khung giờ theo mức giá Ca thường / Cao điểm!`, 'success');
      if (onSaved) onSaved();
    } catch (err) {
      showToast(apiError(err) || 'Không thể áp dụng bảng giá nhanh', 'error');
    } finally {
      setIsAutoGenerating(false);
    }
  };
  const conflictingIndices = useMemo(() => {
    const set = new Set();
    for (let i = 0; i < prices.length; i++) {
      for (let j = i + 1; j < prices.length; j++) {
        const p1 = prices[i];
        const p2 = prices[j];
        if (!p1.isActive || !p2.isActive) continue;
        if (!p1.timeSlotId || !p2.timeSlotId) continue;
        if (Number(p1.timeSlotId) !== Number(p2.timeSlotId)) continue;
        if (String(p1.dayOfWeek) !== String(p2.dayOfWeek)) continue;

        const from1 = p1.effectiveFrom || '0000-01-01';
        const to1 = p1.effectiveTo || '9999-12-31';
        const from2 = p2.effectiveFrom || '0000-01-01';
        const to2 = p2.effectiveTo || '9999-12-31';

        if (from1 <= to2 && from2 <= to1) {
          set.add(i);
          set.add(j);
        }
      }
    }
    return set;
  }, [prices]);

  const visiblePrices = prices
    .map((row, index) => ({ row, index }))
    .filter(({ row }) => {
      const slot = slots.find(item => item.id === Number(row.timeSlotId));
      const text = `${timeText(slot?.startTime)} ${timeText(slot?.endTime)} ${row.price}`;
      return text.includes(priceFilter.text.trim())
        && (!priceFilter.day || String(row.dayOfWeek) === (priceFilter.day === 'general' ? '' : priceFilter.day))
        && (!priceFilter.active || String(row.isActive) === priceFilter.active);
    });

  const filterPrices = (key, value) => setPriceFilter(current => ({ ...current, [key]: value }));
  const changeSchedule = (index, key, value) => setSchedule(rows => rows.map((row, position) => position === index ? { ...row, [key]: value } : row));
  const changePrice = (index, key, value) => setPrices(rows => rows.map((row, position) => position === index ? { ...row, [key]: value } : row));

  const handleAddNewPriceRow = () => {
    if (!sortedSlots.length) return;

    let chosenSlotId = sortedSlots[0].id;
    let chosenDayOfWeek = '';

    const usedGeneralSlotIds = new Set(prices.filter(p => p.isActive && p.dayOfWeek === '').map(p => Number(p.timeSlotId)));
    const unusedSlot = sortedSlots.find(s => !usedGeneralSlotIds.has(s.id));

    if (unusedSlot) {
      chosenSlotId = unusedSlot.id;
      chosenDayOfWeek = '';
    } else {
      const usedWeekendSlotIds = new Set(prices.filter(p => p.isActive && String(p.dayOfWeek) === '6').map(p => Number(p.timeSlotId)));
      const unusedWeekendSlot = sortedSlots.find(s => !usedWeekendSlotIds.has(s.id));
      if (unusedWeekendSlot) {
        chosenSlotId = unusedWeekendSlot.id;
        chosenDayOfWeek = '6';
      } else {
        chosenSlotId = sortedSlots[0].id;
        chosenDayOfWeek = '0';
      }
    }

    const chosenSlot = sortedSlots.find(s => s.id === Number(chosenSlotId));
    const defaultRowPrice = isPeakTimeSlot(chosenSlot) ? autoGenForm.peakPrice : autoGenForm.basePrice;

    setPrices(rows => [
      ...rows,
      {
        timeSlotId: chosenSlotId,
        dayOfWeek: chosenDayOfWeek,
        price: defaultRowPrice || '150000',
        effectiveFrom: '',
        effectiveTo: '',
        isActive: true
      }
    ]);
  };

  const handleRemoveDuplicates = () => {
    const seen = new Map();
    const cleaned = [];
    for (let i = prices.length - 1; i >= 0; i--) {
      const p = prices[i];
      const key = `${p.timeSlotId}_${p.dayOfWeek ?? ''}`;
      if (!seen.has(key)) {
        seen.set(key, true);
        cleaned.unshift(p);
      }
    }
    setPrices(cleaned);
    showToast('Đã lọc bỏ các dòng khung giờ bị trùng lặp.', 'info');
  };

  const save = async (event, kind) => {
    event.preventDefault();
    setSaving(true);
    setError('');
    try {
      if (kind === 'prices') {
        if (prices.some(row => !row.timeSlotId || row.price === '' || !Number.isFinite(Number(row.price)) || Number(row.price) < 0)) {
          throw { response: { data: { message: 'Mọi dòng giá phải có khung giờ và đơn giá không được âm.' } } };
        }

        if (conflictingIndices.size > 0) {
          throw {
            response: {
              data: {
                message: 'Có các dòng giá bị trùng lặp khung giờ và thứ áp dụng. Hãy bấm nút "Tự động lọc bỏ dòng trùng" hoặc xóa bớt trước khi lưu.'
              }
            }
          };
        }

        await setCourtPrices(courtId, prices.map(row => ({
          timeSlotId: Number(row.timeSlotId),
          dayOfWeek: row.dayOfWeek === '' ? null : Number(row.dayOfWeek),
          price: Number(row.price),
          effectiveFrom: row.effectiveFrom || null,
          effectiveTo: row.effectiveTo || null,
          isActive: row.isActive
        })));
      } else {
        await setCourtSchedule(courtId, schedule.map(row => ({
          dayOfWeek: row.dayOfWeek,
          openTime: apiTime(row.openTime),
          closeTime: apiTime(row.closeTime),
          isClosed: row.isClosed
        })));
      }
      showToast('Đã lưu cấu hình sân thành công!', 'success');
      if (onSaved) onSaved();
    } catch (failure) {
      const errMsg = apiError(failure);
      setError(errMsg);
      showToast(errMsg, 'error');
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="space-y-6 text-foreground">
      {error && (
        <div className="p-4 rounded-xl border border-red-300 bg-red-50 dark:bg-red-950/40 dark:border-red-800 text-xs text-red-700 dark:text-red-300 font-semibold flex items-start gap-2.5 shadow-xs" role="alert">
          <AlertTriangle className="size-4 shrink-0 mt-0.5 text-red-600" />
          <span>{error}</span>
        </div>
      )}

      {/* 1. LỊCH HOẠT ĐỘNG THEO TUẦN */}
      <Card className="border-border shadow-xs">
        <CardHeader className="pb-3">
          <CardTitle className="text-base flex items-center gap-2">
            <Clock className="size-4 text-primary" /> Lịch hoạt động theo tuần
          </CardTitle>
          <CardDescription className="text-xs">
            Cài đặt giờ mở cửa, đóng cửa chi tiết cho từng thứ trong tuần (Thứ 2 đến Chủ nhật).
          </CardDescription>
        </CardHeader>
        <CardContent>
          <form onSubmit={event => save(event, 'schedule')} className="space-y-4">
            <fieldset disabled={saving} className="space-y-4">
              <div className="overflow-x-auto rounded-xl border border-border">
                <table className="w-full min-w-[560px] text-xs">
                  <thead className="bg-muted/50 border-b border-border text-muted-foreground">
                    <tr>
                      <th className="py-2.5 px-4 text-left font-semibold w-44">Thứ trong tuần</th>
                      <th className="py-2.5 px-4 text-left font-semibold w-36">Trạng thái</th>
                      <th className="py-2.5 px-4 text-left font-semibold">Giờ mở cửa</th>
                      <th className="py-2.5 px-4 text-left font-semibold">Giờ đóng cửa</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-border/50">
                    {schedule.map((row, index) => {
                      const isWeekend = row.dayOfWeek === 0 || row.dayOfWeek === 6;
                      return (
                        <tr key={row.dayOfWeek} className={cn("hover:bg-muted/20 transition-colors", row.isClosed && "bg-muted/30 opacity-70")}>
                          <td className="py-3 px-4 font-semibold text-foreground whitespace-nowrap">
                            <span>{days[row.dayOfWeek]}</span>
                            {isWeekend && (
                              <span className="ml-2 text-[10px] px-2 py-0.5 rounded-full bg-amber-500/15 text-amber-700 dark:text-amber-400 font-semibold border border-amber-500/30">
                                Cuối tuần
                              </span>
                            )}
                          </td>
                          <td className="py-3 px-4 whitespace-nowrap">
                            <label className="inline-flex items-center gap-2 cursor-pointer select-none">
                              <input
                                type="checkbox"
                                checked={!row.isClosed}
                                onChange={event => changeSchedule(index, 'isClosed', !event.target.checked)}
                                className="size-4 rounded accent-primary cursor-pointer"
                              />
                              <span className={cn("font-medium", !row.isClosed ? "text-emerald-600 dark:text-emerald-400" : "text-muted-foreground")}>
                                {!row.isClosed ? "Mở cửa" : "Đóng / Nghỉ"}
                              </span>
                            </label>
                          </td>
                          <td className="py-3 px-4">
                            <Input
                              type="time"
                              value={row.openTime}
                              disabled={row.isClosed}
                              required
                              className="h-9 w-36 font-mono text-xs bg-background disabled:opacity-50"
                              onChange={event => changeSchedule(index, 'openTime', event.target.value)}
                            />
                          </td>
                          <td className="py-3 px-4">
                            <Input
                              type="time"
                              value={row.closeTime}
                              disabled={row.isClosed}
                              required
                              className="h-9 w-36 font-mono text-xs bg-background disabled:opacity-50"
                              onChange={event => changeSchedule(index, 'closeTime', event.target.value)}
                            />
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>

              <div className="flex justify-end pt-1">
                <Button type="submit" size="sm" className="font-bold cursor-pointer bg-primary text-primary-foreground hover:bg-primary/90 px-5">
                  <CheckCircle2 className="size-4 mr-1.5" /> Lưu lịch tuần
                </Button>
              </div>
            </fieldset>
          </form>
        </CardContent>
      </Card>

      {/* 2. BẢNG GIÁ THEO KHUNG GIỜ & NGÀY TRONG TUẦN */}
      <Card className="border-border shadow-xs">
        <CardHeader className="pb-3 flex flex-col sm:flex-row sm:items-center sm:justify-between gap-3">
          <div>
            <CardTitle className="text-base flex items-center gap-2">
              <DollarSign className="size-4 text-emerald-600" /> Bảng giá theo khung giờ & ngày trong tuần
            </CardTitle>
            <CardDescription className="text-xs">
              Môn thi đấu: <span className="font-bold text-foreground">{courtInfo?.sportName || 'Chung'}</span> · Thiết lập nhanh theo ca hoặc tùy chỉnh từng khung giờ bên dưới.
            </CardDescription>
          </div>
          <Button
            type="button"
            variant="outline"
            size="sm"
            onClick={() => setIsTimeSlotModalOpen(true)}
            className="flex items-center gap-1.5 text-xs font-semibold cursor-pointer border-border hover:bg-muted shrink-0 w-fit"
          >
            <Clock className="size-3.5 text-emerald-600" /> Quản lý danh mục khung giờ
          </Button>
        </CardHeader>

        <CardContent className="space-y-5">
          {/* KHỐI 1: THIẾT LẬP NHANH THEO CA (GIỜ THƯỜNG & GIỜ CAO ĐIỂM) */}
          <div className="rounded-xl border border-emerald-500/30 bg-emerald-500/5 p-4 space-y-3">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <div className="flex items-center gap-2">
                <Zap className="size-4 text-emerald-600" />
                <span className="text-xs font-bold text-foreground">Thiết lập nhanh bảng giá theo Ca trong ngày</span>
              </div>
              <span className="text-[11px] text-muted-foreground">
                Tự động chia khung giờ từ giờ mở cửa đến đóng cửa và áp giá đồng loạt
              </span>
            </div>

            <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-5 items-end text-xs">
              <div className="space-y-1">
                <Label className="text-[11px] font-semibold text-muted-foreground">Độ dài mỗi khung giờ</Label>
                <select
                  className="h-9 w-full rounded-md border border-border bg-background px-2.5 text-xs font-medium"
                  value={autoGenForm.durationMinutes}
                  onChange={(e) => {
                    const dur = Number(e.target.value);
                    setAutoGenForm(prev => ({
                      ...prev,
                      durationMinutes: dur,
                      basePrice: dur === 30 ? '75000' : dur === 90 ? '250000' : '150000',
                      peakPrice: dur === 30 ? '100000' : dur === 90 ? '320000' : '200000',
                    }));
                  }}
                >
                  <option value={30}>30 phút / ô (Chuẩn lưới đặt sân)</option>
                  <option value={60}>60 phút / ca (1 giờ)</option>
                  <option value={90}>90 phút / ca (1h30)</option>
                </select>
              </div>

              <div className="space-y-1">
                <Label className="text-[11px] font-semibold text-muted-foreground">Giá Giờ thường (05h–17h, 21h–23h)</Label>
                <div className="relative">
                  <Input
                    type="number"
                    min="0"
                    step="5000"
                    value={autoGenForm.basePrice}
                    onChange={(e) => setAutoGenForm(prev => ({ ...prev, basePrice: e.target.value }))}
                    className="h-9 pr-11 font-mono font-bold text-xs bg-background"
                  />
                  <span className="absolute right-2.5 top-2.5 text-[10px] text-muted-foreground font-semibold">VNĐ</span>
                </div>
              </div>

              <div className="space-y-1">
                <Label className="text-[11px] font-semibold text-amber-700 dark:text-amber-400 flex items-center gap-1">
                  <Flame className="size-3 text-amber-500" /> Giá Cao điểm (17h–21h)
                </Label>
                <div className="relative">
                  <Input
                    type="number"
                    min="0"
                    step="5000"
                    value={autoGenForm.peakPrice}
                    onChange={(e) => setAutoGenForm(prev => ({ ...prev, peakPrice: e.target.value }))}
                    className="h-9 pr-11 font-mono font-bold text-xs bg-background border-amber-500/40"
                  />
                  <span className="absolute right-2.5 top-2.5 text-[10px] text-muted-foreground font-semibold">VNĐ</span>
                </div>
              </div>

              <div className="space-y-1">
                <Label className="text-[11px] font-semibold text-muted-foreground">Áp dụng cho ngày</Label>
                <select
                  className="h-9 w-full rounded-md border border-border bg-background px-2.5 text-xs font-medium"
                  value={autoGenForm.dayOfWeek}
                  onChange={(e) => setAutoGenForm(prev => ({ ...prev, dayOfWeek: e.target.value }))}
                >
                  <option value="">Mọi ngày (Mặc định)</option>
                  <option value="6">Thứ bảy (Cuối tuần)</option>
                  <option value="0">Chủ nhật (Cuối tuần)</option>
                </select>
              </div>

              <Button
                type="button"
                disabled={isAutoGenerating}
                onClick={handleRunAutoGenerate}
                className="h-9 bg-emerald-600 hover:bg-emerald-700 text-white font-bold text-xs cursor-pointer shadow-xs w-full"
              >
                <Zap className="size-3.5 mr-1.5" />
                {isAutoGenerating ? 'Đang áp dụng...' : 'Áp dụng bảng giá'}
              </Button>
            </div>
          </div>

          {/* KHỐI 2: DANH SÁCH CHI TIẾT CÁC KHUNG GIỜ */}
          <form onSubmit={event => save(event, 'prices')} className="space-y-3">
            <fieldset disabled={saving} className="space-y-3">
              {conflictingIndices.size > 0 && (
                <div className="p-3 rounded-xl border border-amber-300 bg-amber-50 dark:bg-amber-950/40 dark:border-amber-800 text-xs text-amber-800 dark:text-amber-300 flex flex-wrap items-center justify-between gap-2 shadow-xs">
                  <div className="flex items-center gap-2">
                    <Info className="size-4 shrink-0 text-amber-600" />
                    <span>
                      <strong>Phát hiện {conflictingIndices.size} dòng bị trùng khung giờ & thứ áp dụng.</strong>
                    </span>
                  </div>
                  <Button
                    type="button"
                    size="xs"
                    variant="outline"
                    onClick={handleRemoveDuplicates}
                    className="border-amber-400 bg-white hover:bg-amber-100 text-amber-900 font-semibold cursor-pointer"
                  >
                    Tự động lọc bỏ dòng trùng
                  </Button>
                </div>
              )}

              {/* Thanh công cụ lọc gọn trên 1 hàng */}
              <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-2 bg-muted/30 p-2.5 rounded-xl border border-border text-xs">
                <div className="flex flex-wrap items-center gap-2 flex-1">
                  <div className="relative w-full sm:w-52">
                    <Search className="size-3.5 text-muted-foreground absolute left-2.5 top-2.5 pointer-events-none" />
                    <Input
                      placeholder="Tìm khung giờ hoặc giá..."
                      value={priceFilter.text}
                      onChange={event => filterPrices('text', event.target.value)}
                      className="h-8 pl-8 text-xs bg-background"
                    />
                  </div>
                  <select
                    className="h-8 rounded-md border border-border bg-background px-2.5 text-xs"
                    value={priceFilter.day}
                    onChange={event => filterPrices('day', event.target.value)}
                  >
                    <option value="">Tất cả các ngày</option>
                    <option value="general">Mọi ngày (Mặc định)</option>
                    {days.map((day, position) => (
                      <option key={day} value={position}>{day}</option>
                    ))}
                  </select>
                  <select
                    className="h-8 rounded-md border border-border bg-background px-2.5 text-xs"
                    value={priceFilter.active}
                    onChange={event => filterPrices('active', event.target.value)}
                  >
                    <option value="">Tất cả trạng thái</option>
                    <option value="true">Đang bật</option>
                    <option value="false">Đang tắt</option>
                  </select>
                </div>

                <div className="flex items-center gap-2 text-[11px] text-muted-foreground font-medium shrink-0">
                  <span>Hiển thị <strong>{visiblePrices.length}</strong> / {prices.length} dòng giá</span>
                  {prices.length > 0 && (
                    <button
                      type="button"
                      onClick={() => setPrices([])}
                      className="text-destructive hover:underline font-semibold ml-2 cursor-pointer"
                    >
                      Xóa hết
                    </button>
                  )}
                </div>
              </div>

              {/* Bảng danh sách dòng giá */}
              <div className="overflow-x-auto max-h-[380px] overflow-y-auto rounded-xl border border-border">
                <table className="w-full min-w-[740px] text-xs">
                  <thead className="bg-muted/70 backdrop-blur-xs border-b border-border text-muted-foreground sticky top-0 z-10">
                    <tr>
                      <th className="py-2.5 px-3 text-left font-semibold min-w-[220px]">Khung giờ (Thời lượng)</th>
                      <th className="py-2.5 px-3 text-left font-semibold w-32 whitespace-nowrap">Phân loại ca</th>
                      <th className="py-2.5 px-3 text-left font-semibold w-44 whitespace-nowrap">Áp dụng thứ</th>
                      <th className="py-2.5 px-3 text-left font-semibold w-40 whitespace-nowrap">Đơn giá (VNĐ)</th>
                      <th className="py-2.5 px-3 text-center font-semibold w-24 whitespace-nowrap">Trạng thái</th>
                      <th className="py-2.5 px-3 text-right font-semibold w-12">Xóa</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-border/50">
                    {visiblePrices.map(({ row, index }) => {
                      const isConflict = conflictingIndices.has(index);
                      const slotObj = slots.find(item => item.id === Number(row.timeSlotId));
                      const isPeak = isPeakTimeSlot(slotObj);

                      return (
                        <tr
                          key={index}
                          className={cn(
                            "transition-colors",
                            isConflict ? "bg-red-500/10 hover:bg-red-500/15" : "hover:bg-muted/20",
                            !row.isActive && "opacity-60 bg-muted/20"
                          )}
                        >
                          <td className="py-2 px-3 min-w-[220px]">
                            <select
                              className={cn(
                                "h-8 w-full min-w-[205px] rounded-md border bg-background px-2.5 font-mono text-xs",
                                isConflict ? "border-red-400 focus:ring-red-400" : "border-border"
                              )}
                              required
                              value={row.timeSlotId}
                              onChange={event => changePrice(index, 'timeSlotId', event.target.value)}
                            >
                              <option value="">Chọn khung giờ</option>
                              {!slots.some(slot => slot.id === Number(row.timeSlotId)) && row.timeSlotId && (
                                <option value={row.timeSlotId}>
                                  {timeText(row.startTime)} - {timeText(row.endTime)} ({slotDurationMinutes(row)} phút)
                                </option>
                              )}
                              {sortedSlots.map(slot => (
                                <option key={slot.id} value={slot.id}>
                                  {timeText(slot.startTime)} - {timeText(slot.endTime)} ({slotDurationMinutes(slot)} phút)
                                </option>
                              ))}
                            </select>
                          </td>

                          <td className="py-2 px-4">
                            {isPeak ? (
                              <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[10px] font-bold bg-amber-500/15 text-amber-700 dark:text-amber-400 border border-amber-500/30">
                                <Flame className="size-3 text-amber-500" /> Giờ cao điểm
                              </span>
                            ) : (
                              <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[10px] font-semibold bg-muted text-muted-foreground border border-border">
                                Giờ thường
                              </span>
                            )}
                          </td>

                          <td className="py-2 px-4">
                            <select
                              className={cn(
                                "h-8 w-full rounded-md border bg-background px-2.5 text-xs font-medium",
                                isConflict ? "border-red-400 focus:ring-red-400" : "border-border"
                              )}
                              value={row.dayOfWeek}
                              onChange={event => changePrice(index, 'dayOfWeek', event.target.value)}
                            >
                              <option value="">Mọi ngày (Mặc định)</option>
                              {days.map((day, position) => (
                                <option key={day} value={position}>
                                  {day} {position === 0 || position === 6 ? '(Cuối tuần)' : ''}
                                </option>
                              ))}
                            </select>
                          </td>

                          <td className="py-2 px-4">
                            <div className="relative">
                              <Input
                                type="number"
                                min="0"
                                step="1000"
                                required
                                value={row.price}
                                onChange={event => changePrice(index, 'price', event.target.value)}
                                className="h-8 pr-11 font-mono font-bold text-xs bg-background"
                              />
                              <span className="absolute right-2.5 top-2 text-[10px] text-muted-foreground font-semibold pointer-events-none">
                                VNĐ
                              </span>
                            </div>
                          </td>

                          <td className="py-2 px-4 text-center">
                            <label className="inline-flex items-center gap-1.5 cursor-pointer text-xs font-medium select-none">
                              <input
                                type="checkbox"
                                checked={row.isActive}
                                onChange={event => changePrice(index, 'isActive', event.target.checked)}
                                className="size-4 rounded accent-primary cursor-pointer"
                              />
                              <span className={row.isActive ? "text-emerald-600 dark:text-emerald-400 font-semibold" : "text-muted-foreground"}>
                                {row.isActive ? 'Bật' : 'Tắt'}
                              </span>
                            </label>
                          </td>

                          <td className="py-2 px-4 text-right">
                            <Button
                              type="button"
                              size="icon"
                              variant="ghost"
                              onClick={() => setPrices(rows => rows.filter((_, position) => position !== index))}
                              className="size-7 text-destructive hover:bg-destructive/10 cursor-pointer"
                              title="Xóa dòng giá này"
                            >
                              <Trash2 className="size-3.5" />
                            </Button>
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>

              {!prices.length && (
                <p className="text-center py-6 text-xs text-muted-foreground border border-dashed rounded-xl">
                  Chưa có dòng giá nào. Hãy bấm nút <strong>"Áp dụng bảng giá"</strong> ở khung màu xanh phía trên để tạo tự động hoặc bấm "+ Thêm dòng giá lẻ".
                </p>
              )}

              <div className="flex flex-wrap items-center justify-between gap-3 pt-1">
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  disabled={!slots.length}
                  onClick={handleAddNewPriceRow}
                  className="flex items-center gap-1.5 text-xs font-semibold cursor-pointer border-border hover:bg-muted"
                >
                  <Plus className="size-3.5" /> Thêm dòng giá lẻ
                </Button>

                <Button type="submit" size="sm" className="font-bold cursor-pointer bg-primary text-primary-foreground hover:bg-primary/90 px-5">
                  <CheckCircle2 className="size-4 mr-1.5" /> Lưu bảng giá
                </Button>
              </div>
            </fieldset>
          </form>
        </CardContent>
      </Card>

      {/* Dialog: Quản lý khung giờ hệ thống */}
      <Dialog open={isTimeSlotModalOpen} onOpenChange={setIsTimeSlotModalOpen}>
        <DialogContent className="sm:max-w-3xl max-w-3xl w-full max-h-[85vh] overflow-y-auto">
          <DialogHeader>
            <DialogTitle>Quản lý danh mục khung giờ</DialogTitle>
            <DialogDescription>
              Thêm mới hoặc tạo nhanh bộ khung giờ chuẩn 30 phút / 60 phút để áp dụng cho các sân.
            </DialogDescription>
          </DialogHeader>
          <TimeSlotManager onUpdated={reloadSlots} />
        </DialogContent>
      </Dialog>
    </div>
  );
}