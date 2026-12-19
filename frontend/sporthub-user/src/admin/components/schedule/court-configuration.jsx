import { Select2 } from '@/components/ui/select2';
import { getActiveManagedTimeSlots } from '@/services/timeSlotService';
import { deduplicatePrices, configuredPriceDefaults, slotTime } from '@/services/court-contract.mjs';
import { useState, useMemo, useRef } from 'react';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardHeader, CardTitle, CardDescription } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { TimeSlotManager } from '@/admin/components/schedule/time-slot-manager';
import { RemoteState, useRemote } from '@/components/shared/venue-api';
import {
  apiError,
  apiTime,
  timeText,
  getCourtPrices,
  getCourtSchedule,
  setCourtPrices,
  setCourtSchedule,
  getManagedCourt,
  autoGenerateCourtPrices,
} from '@/services/venueService';
import { showToast } from '@/services/toast';
import {
  Clock,
  DollarSign,
  Plus,
  Trash2,
  CheckCircle2,
  AlertTriangle,
  Info,
  Zap,
  Flame,
  Search,
} from 'lucide-react';
import { cn } from '@/services/utils';

const days = ["Chủ nhật", "Thứ hai", "Thứ ba", "Thứ tư", "Thứ năm", "Thứ sáu", "Thứ bảy"];

function slotDurationMinutes(slot) {
  if (!slot) return 60;
  const s = timeText(slot.startTime);
  const e = timeText(slot.endTime);
  const [sh, sm] = s.split(":").map(Number);
  const [eh, em] = e.split(":").map(Number);
  if (Number.isNaN(sh) || Number.isNaN(eh)) return 60;
  const duration = eh * 60 + (em || 0) - (sh * 60 + (sm || 0));
  return duration > 0 ? duration : 60;
}

function isPeakTimeSlot(slot, peakStartTime, peakEndTime) {
  if (!slot || !peakStartTime || !peakEndTime) return false;
  const s = slotTime(slot.startTime).slice(0, 5);
  return s >= peakStartTime && s < peakEndTime;
}

function normalizeSchedule(savedSchedule) {
  return [1, 2, 3, 4, 5, 6, 0].map((dayOfWeek) => {
    const saved = savedSchedule?.find((item) => item.dayOfWeek === dayOfWeek);
    return {
      dayOfWeek,
      openTime: timeText(saved?.openTime) || "06:00",
      closeTime: timeText(saved?.closeTime) || "23:00",
      isClosed: saved?.isClosed ?? true,
    };
  });
}

function normalizePrices(savedPrices) {
  return (savedPrices || []).map((price) => ({
    ...price,
    dayOfWeek: price.dayOfWeek ?? "",
    effectiveFrom: price.effectiveFrom?.slice(0, 10) || "",
    effectiveTo: price.effectiveTo?.slice(0, 10) || "",
    isActive: price.isActive ?? true,
  }));
}

export function CourtConfiguration({ courtId, onSaved }) {
  const resource = useRemote(
    () =>
      Promise.all([
        getCourtSchedule(courtId),
        getCourtPrices(courtId),
        getActiveManagedTimeSlots(),
        getManagedCourt(courtId),
      ]),
    [courtId]
  );
  if (!resource.data) return <RemoteState resource={resource} />;
  return <ConfigurationForm key={courtId} courtId={courtId} data={resource.data} onSaved={onSaved} />;
}

function ConfigurationForm({
  courtId,
  data: [savedSchedule, savedPrices, initialSlots, courtInfo],
  onSaved,
}) {
  const [slots, setSlots] = useState(initialSlots || []);
  const sortedSlots = useMemo(() => {
    return [...slots].sort((a, b) => (a.startTime || "").localeCompare(b.startTime || ""));
  }, [slots]);
  const [isTimeSlotModalOpen, setIsTimeSlotModalOpen] = useState(false);

  const detectedDuration = useMemo(() => {
    const savedSlot = savedPrices.find((price) => price.isActive !== false);
    if (savedSlot) return slotDurationMinutes(savedSlot);
    if (!sortedSlots.length) return 30;
    if (sortedSlots.some((s) => slotDurationMinutes(s) === 30)) return 30;
    if (sortedSlots.some((s) => slotDurationMinutes(s) === 60)) return 60;
    return slotDurationMinutes(sortedSlots[0]);
  }, [sortedSlots, savedPrices]);

  const [autoGenForm, setAutoGenForm] = useState(() => {
    const activePrices = savedPrices.filter((price) => price.isActive !== false);
    const dayOfWeek = activePrices.some((price) => price.dayOfWeek == null)
      ? ""
      : String(activePrices[0]?.dayOfWeek ?? "");
    return {
      durationMinutes: detectedDuration,
      ...configuredPriceDefaults(savedPrices, detectedDuration, undefined, dayOfWeek),
      dayOfWeek,
    };
  });
  const [isAutoGenerating, setIsAutoGenerating] = useState(false);

  const reloadSlots = async () => {
    try {
      const fresh = await getActiveManagedTimeSlots();
      if (Array.isArray(fresh)) {
        setSlots(fresh);
        return fresh;
      }
    } catch (failure) {
      setError(apiError(failure));
      showToast(apiError(failure), "error");
    }
  };

  const [schedule, setSchedule] = useState(() => normalizeSchedule(savedSchedule));
  const [hasSavedSchedule, setHasSavedSchedule] = useState(() => savedSchedule.length > 0);
  const [prices, setPrices] = useState(() => normalizePrices(savedPrices));

  const [saving, setSaving] = useState(false);
  const [priceFilter, setPriceFilter] = useState({ text: "", day: "", active: "" });
  const [error, setError] = useState("");
  const pendingSave = useRef(false);
  const isBusy = saving || isAutoGenerating;

  const refreshAfterSave = async (kind, successMessage) => {
    try {
      if (kind === "schedule") {
        const rows = await getCourtSchedule(courtId);
        setSchedule(normalizeSchedule(rows));
        setHasSavedSchedule(rows.length > 0);
      } else {
        const [freshPrices, freshSlots] = await Promise.all([
          getCourtPrices(courtId),
          getActiveManagedTimeSlots(),
        ]);
        setPrices(normalizePrices(freshPrices));
        setSlots(freshSlots);
        setAutoGenForm((current) => ({
          ...current,
          ...configuredPriceDefaults(freshPrices, current.durationMinutes, undefined, current.dayOfWeek),
        }));
      }
      await onSaved?.();
      showToast(successMessage, "success");
    } catch (failure) {
      const message = `Dữ liệu đã được lưu, nhưng không thể tải lại dữ liệu mới nhất: ${apiError(failure)}`;
      setError(message);
      showToast(message, "warning");
    }
  };

  const handleRunAutoGenerate = async () => {
    if (pendingSave.current) return;
    const hasPeak = autoGenForm.peakPrice !== "" || autoGenForm.peakStartTime || autoGenForm.peakEndTime;
    if (
      hasPeak &&
      (!/^(?:[01]\d|2[0-3]):[0-5]\d$/.test(autoGenForm.peakStartTime) ||
        !/^(?:(?:[01]\d|2[0-3]):[0-5]\d|24:00)$/.test(autoGenForm.peakEndTime) ||
        autoGenForm.peakStartTime >= autoGenForm.peakEndTime)
    ) {
      const message = "Giờ kết thúc cao điểm phải sau giờ bắt đầu.";
      setError(message);
      showToast(message, "error");
      return;
    }
    pendingSave.current = true;
    setIsAutoGenerating(true);
    setError("");
    try {
      const normalPrice = Number(autoGenForm.basePrice);
      if (
        !autoGenForm.basePrice ||
        !Number.isFinite(normalPrice) ||
        normalPrice < 0 ||
        !Number.isInteger(Number(autoGenForm.durationMinutes)) ||
        Number(autoGenForm.durationMinutes) < 1 ||
        Number(autoGenForm.durationMinutes) > 1440 ||
        (autoGenForm.peakPrice !== "" &&
          (!Number.isFinite(Number(autoGenForm.peakPrice)) || Number(autoGenForm.peakPrice) < 0))
      ) {
        throw new Error("Thời lượng hoặc giá không hợp lệ.");
      }
      await autoGenerateCourtPrices(courtId, {
        durationMinutes: Number(autoGenForm.durationMinutes),
        basePrice: normalPrice,
        peakPrice: autoGenForm.peakPrice === "" ? null : Number(autoGenForm.peakPrice),
        peakStartTime: autoGenForm.peakStartTime ? apiTime(autoGenForm.peakStartTime) : null,
        peakEndTime: autoGenForm.peakEndTime ? apiTime(autoGenForm.peakEndTime) : null,
        dayOfWeek: autoGenForm.dayOfWeek === "" ? null : Number(autoGenForm.dayOfWeek),
      });
      await refreshAfterSave("prices", "Đã áp dụng bảng giá thành công");
    } catch (failure) {
      const message = apiError(failure) || "Không thể áp dụng bảng giá";
      setError(message);
      showToast(message, "error");
    } finally {
      pendingSave.current = false;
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

        const from1 = p1.effectiveFrom || "0000-01-01";
        const to1 = p1.effectiveTo || "9999-12-31";
        const from2 = p2.effectiveFrom || "0000-01-01";
        const to2 = p2.effectiveTo || "9999-12-31";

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
      const slot = slots.find((item) => item.id === Number(row.timeSlotId));
      const text = `${timeText(slot?.startTime)} ${timeText(slot?.endTime)} ${row.price}`;
      return (
        text.includes(priceFilter.text.trim()) &&
        (!priceFilter.day ||
          String(row.dayOfWeek) === (priceFilter.day === "general" ? "" : priceFilter.day)) &&
        (!priceFilter.active || String(row.isActive) === priceFilter.active)
      );
    });

  const filterPrices = (key, value) => setPriceFilter((current) => ({ ...current, [key]: value }));
  const changeGenerationScope = (key, value) =>
    setAutoGenForm((current) => {
      const next = { ...current, [key]: value };
      return {
        ...next,
        ...configuredPriceDefaults(prices, Number(next.durationMinutes), undefined, next.dayOfWeek),
      };
    });
  const changeSchedule = (index, key, value) =>
    setSchedule((rows) => rows.map((row, position) => (position === index ? { ...row, [key]: value } : row)));
  const changePrice = (index, key, value) =>
    setPrices((rows) =>
      rows.map((row, position) => {
        if (position !== index) return row;
        const next = { ...row, [key]: value };
        if (key === "timeSlotId" && row.peakStartTime && row.peakEndTime) {
          next.isPeak = isPeakTimeSlot(
            slots.find((slot) => slot.id === Number(value)),
            slotTime(row.peakStartTime).slice(0, 5),
            slotTime(row.peakEndTime).slice(0, 5)
          );
        }
        return next;
      })
    );

  const handleAddNewPriceRow = () => {
    if (!sortedSlots.length) return;

    let chosenSlotId = sortedSlots[0].id;
    let chosenDayOfWeek = "";

    const usedGeneralSlotIds = new Set(
      prices.filter((p) => p.isActive && p.dayOfWeek === "").map((p) => Number(p.timeSlotId))
    );
    const unusedSlot = sortedSlots.find((s) => !usedGeneralSlotIds.has(s.id));

    if (unusedSlot) {
      chosenSlotId = unusedSlot.id;
      chosenDayOfWeek = "";
    } else {
      const usedWeekendSlotIds = new Set(
        prices.filter((p) => p.isActive && String(p.dayOfWeek) === "6").map((p) => Number(p.timeSlotId))
      );
      const unusedWeekendSlot = sortedSlots.find((s) => !usedWeekendSlotIds.has(s.id));
      if (unusedWeekendSlot) {
        chosenSlotId = unusedWeekendSlot.id;
        chosenDayOfWeek = "6";
      } else {
        chosenSlotId = sortedSlots[0].id;
        chosenDayOfWeek = "0";
      }
    }

    const chosenSlot = sortedSlots.find((s) => s.id === Number(chosenSlotId));
    const defaultRowPrice = isPeakTimeSlot(chosenSlot, autoGenForm.peakStartTime, autoGenForm.peakEndTime)
      ? autoGenForm.peakPrice
      : autoGenForm.basePrice;

    setPrices((rows) => [
      ...rows,
      {
        timeSlotId: chosenSlotId,
        dayOfWeek: chosenDayOfWeek,
        price: defaultRowPrice ?? "",
        isPeak:
          autoGenForm.peakStartTime && autoGenForm.peakEndTime
            ? isPeakTimeSlot(chosenSlot, autoGenForm.peakStartTime, autoGenForm.peakEndTime)
            : null,
        peakStartTime: autoGenForm.peakStartTime ? apiTime(autoGenForm.peakStartTime) : null,
        peakEndTime: autoGenForm.peakEndTime ? apiTime(autoGenForm.peakEndTime) : null,
        effectiveFrom: "",
        effectiveTo: "",
        isActive: true,
      },
    ]);
  };

  const handleRemoveDuplicates = () => {
    setPrices(deduplicatePrices(prices));
    showToast("Đã bỏ các dòng giống hệt nhau. Các khoảng hiệu lực khác nhau được giữ nguyên.", "info");
  };

  const save = async (event, kind) => {
    event.preventDefault();
    if (pendingSave.current) return;
    pendingSave.current = true;
    setSaving(true);
    setError("");
    try {
      if (kind === "prices") {
        if (
          prices.some(
            (row) =>
              (row.dayOfWeek !== "" &&
                (!Number.isInteger(Number(row.dayOfWeek)) ||
                  Number(row.dayOfWeek) < 0 ||
                  Number(row.dayOfWeek) > 6)) ||
              (row.effectiveFrom && row.effectiveTo && row.effectiveFrom > row.effectiveTo)
          )
        ) {
          throw new Error("Thứ hoặc khoảng ngày hiệu lực không hợp lệ.");
        }
        if (
          prices.some(
            (row) =>
              !row.timeSlotId ||
              row.price === "" ||
              !Number.isFinite(Number(row.price)) ||
              Number(row.price) < 0
          )
        ) {
          throw {
            response: { data: { message: "Mọi dòng giá phải có khung giờ và đơn giá không được âm." } },
          };
        }

        if (conflictingIndices.size > 0) {
          throw {
            response: {
              data: {
                message:
                  'Có các dòng giá bị trùng lặp khung giờ và thứ áp dụng. Hãy bấm nút "Tự động lọc bỏ dòng trùng" hoặc xóa bớt trước khi lưu.',
              },
            },
          };
        }

        await setCourtPrices(
          courtId,
          prices.map((row) => ({
            timeSlotId: Number(row.timeSlotId),
            dayOfWeek: row.dayOfWeek === "" ? null : Number(row.dayOfWeek),
            price: Number(row.price),
            isPeak: row.isPeak ?? null,
            peakStartTime: row.peakStartTime || null,
            peakEndTime: row.peakEndTime || null,
            effectiveFrom: row.effectiveFrom || null,
            effectiveTo: row.effectiveTo || null,
            isActive: row.isActive,
          }))
        );
      } else if (kind === "initialize-schedule") {
        await setCourtSchedule(courtId, [], { initializeFromVenue: true });
        setHasSavedSchedule(true);
      } else {
        await setCourtSchedule(
          courtId,
          schedule.map((row) => ({
            dayOfWeek: row.dayOfWeek,
            openTime: apiTime(row.openTime),
            closeTime: apiTime(row.closeTime),
            isClosed: row.isClosed,
          }))
        );
      }
      await refreshAfterSave(
        kind === "prices" ? "prices" : "schedule",
        kind === "prices" ? "Đã lưu bảng giá thành công" : "Đã lưu lịch hoạt động thành công"
      );
    } catch (failure) {
      const errMsg = apiError(failure);
      setError(errMsg);
      showToast(errMsg, "error");
    } finally {
      pendingSave.current = false;
      setSaving(false);
    }
  };

  return (
    <div className="space-y-6 text-foreground">
      {error && (
        <div
          className="p-4 rounded-xl border border-destructive/30 bg-destructive/10 text-xs text-destructive font-semibold flex items-start gap-2.5 shadow-xs"
          role="alert"
        >
          <AlertTriangle className="size-4 shrink-0 mt-0.5 text-destructive" />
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
          {!hasSavedSchedule && (
            <div className="mb-4 space-y-2">
              <p className="text-xs text-muted-foreground">
                Sân chưa có dòng lịch đã lưu. Chỉ khởi tạo nếu sân chưa từng được cấu hình và bạn muốn mở cả 7
                ngày theo giờ cơ sở.
              </p>
              <Button
                type="button"
                variant="outline"
                size="sm"
                disabled={isBusy}
                onClick={(event) => save(event, "initialize-schedule")}
              >
                Khởi tạo 7 ngày theo giờ cơ sở
              </Button>
            </div>
          )}
          <form onSubmit={(event) => save(event, "schedule")} className="space-y-4">
            <fieldset disabled={isBusy} className="space-y-4">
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
                        <tr
                          key={row.dayOfWeek}
                          className={cn(
                            "hover:bg-muted/20 transition-colors",
                            row.isClosed && "bg-muted/30 opacity-70"
                          )}
                        >
                          <td className="py-3 px-4 font-semibold text-foreground whitespace-nowrap">
                            <span>{days[row.dayOfWeek]}</span>
                            {isWeekend && (
                              <span className="ml-2 text-[10px] px-2 py-0.5 rounded-full bg-warning/15 text-warning-text font-semibold border border-warning/30">
                                Cuối tuần
                              </span>
                            )}
                          </td>
                          <td className="py-3 px-4 whitespace-nowrap">
                            <label className="inline-flex items-center gap-2 cursor-pointer select-none">
                              <input
                                type="checkbox"
                                checked={!row.isClosed}
                                onChange={(event) => changeSchedule(index, "isClosed", !event.target.checked)}
                                className="size-4 rounded accent-primary cursor-pointer"
                              />
                              <span
                                className={cn(
                                  "font-medium",
                                  !row.isClosed ? "text-primary" : "text-muted-foreground"
                                )}
                              >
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
                              onChange={(event) => changeSchedule(index, "openTime", event.target.value)}
                            />
                          </td>
                          <td className="py-3 px-4">
                            <Input
                              type="time"
                              value={row.closeTime === "24:00" ? "00:00" : row.closeTime}
                              disabled={row.isClosed}
                              required
                              className="h-9 w-36 font-mono text-xs bg-background disabled:opacity-50"
                              onChange={(event) =>
                                changeSchedule(
                                  index,
                                  "closeTime",
                                  event.target.value === "00:00" ? "24:00" : event.target.value
                                )
                              }
                            />
                            {row.closeTime === "24:00" && (
                              <p className="mt-1 text-[10px] text-muted-foreground">
                                00:00 ngày hôm sau (24:00)
                              </p>
                            )}
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>

              <div className="flex justify-end pt-1">
                <Button
                  type="submit"
                  size="sm"
                  className="font-bold cursor-pointer bg-primary text-primary-foreground hover:bg-primary/90 px-5"
                >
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
              <DollarSign className="size-4 text-primary" /> Bảng giá theo khung giờ & ngày trong tuần
            </CardTitle>
            <CardDescription className="text-xs">
              {"Môn thi đấu: "}
              <span className="font-bold text-foreground">{courtInfo?.sportName || "Chung"}</span> · Thiết lập
              nhanh theo ca hoặc tùy chỉnh từng khung giờ bên dưới.
            </CardDescription>
          </div>
          <Button
            type="button"
            variant="outline"
            size="sm"
            disabled={isBusy}
            onClick={() => setIsTimeSlotModalOpen(true)}
            className="flex items-center gap-1.5 text-xs font-semibold cursor-pointer border-border hover:bg-muted shrink-0 w-fit"
          >
            <Clock className="size-3.5 text-primary" /> Quản lý danh mục khung giờ
          </Button>
        </CardHeader>

        <CardContent className="space-y-5">
          {/* KHỐI 1: THIẾT LẬP NHANH THEO CA (GIỜ THƯỜNG & GIỜ CAO ĐIỂM) */}
          <fieldset
            disabled={isBusy}
            className="rounded-xl border border-primary/30 bg-primary/5 p-4 space-y-3"
          >
            <div className="flex flex-wrap items-center justify-between gap-2">
              <div className="flex items-center gap-2">
                <Zap className="size-4 text-primary" />
                <span className="text-xs font-bold text-foreground">
                  Thiết lập nhanh bảng giá theo Ca trong ngày
                </span>
              </div>
              <span className="text-[11px] text-muted-foreground">
                Tự động chia khung giờ từ giờ mở cửa đến đóng cửa và áp giá đồng loạt
              </span>
            </div>

            <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-5 items-end text-xs">
              <div className="space-y-1">
                <Label className="text-[11px] font-semibold text-muted-foreground">
                  Độ dài mỗi khung giờ
                </Label>
                <Select2
                  className="h-9 w-full rounded-md border border-border bg-background px-2.5 text-xs font-medium"
                  value={autoGenForm.durationMinutes}
                  onChange={(event) => changeGenerationScope("durationMinutes", Number(event.target.value))}
                >
                  <option value={30}>30 phút / ô (Chuẩn lưới đặt sân)</option>
                  <option value={60}>60 phút / ca (1 giờ)</option>
                  <option value={90}>90 phút / ca (1h30)</option>
                  {![30, 60, 90].includes(autoGenForm.durationMinutes) && (
                    <option value={autoGenForm.durationMinutes}>
                      {autoGenForm.durationMinutes} phút / ca (Đã lưu)
                    </option>
                  )}
                </Select2>
              </div>

              <div className="space-y-1">
                <Label className="text-[11px] font-semibold text-muted-foreground">
                  Giá thường (VNĐ / toàn bộ khung giờ)
                </Label>
                <div className="relative">
                  <Input
                    type="number"
                    min="0"
                    step="5000"
                    value={autoGenForm.basePrice}
                    onChange={(e) => setAutoGenForm((prev) => ({ ...prev, basePrice: e.target.value }))}
                    className="h-9 pr-11 font-mono font-bold text-xs bg-background"
                  />
                  <span className="absolute right-2.5 top-2.5 text-[10px] text-muted-foreground font-semibold">
                    VNĐ
                  </span>
                </div>
              </div>

              <div className="space-y-1">
                <Label className="text-[11px] font-semibold text-warning-text flex items-center gap-1">
                  <Flame className="size-3 text-warning-text" /> Giá cao điểm (VNĐ / khung giờ)
                </Label>
                <div className="relative">
                  <Input
                    type="number"
                    min="0"
                    step="5000"
                    value={autoGenForm.peakPrice}
                    onChange={(e) => setAutoGenForm((prev) => ({ ...prev, peakPrice: e.target.value }))}
                    className="h-9 pr-11 font-mono font-bold text-xs bg-background border-warning/40"
                  />
                  <span className="absolute right-2.5 top-2.5 text-[10px] text-muted-foreground font-semibold">
                    VNĐ
                  </span>
                </div>
              </div>

              <div className="space-y-1">
                <Label className="text-[11px] font-semibold text-muted-foreground">Áp dụng cho ngày</Label>
                <Select2
                  className="h-9 w-full rounded-md border border-border bg-background px-2.5 text-xs font-medium"
                  value={autoGenForm.dayOfWeek}
                  onChange={(event) => changeGenerationScope("dayOfWeek", event.target.value)}
                >
                  <option value="">Mọi ngày (Mặc định)</option>
                  {days.map((day, index) => (
                    <option key={index} value={index}>
                      {day}
                    </option>
                  ))}
                </Select2>
              </div>

              <div className="space-y-1">
                <Label htmlFor={`peak-start-${courtId}`}>Bắt đầu cao điểm</Label>
                <Input
                  id={`peak-start-${courtId}`}
                  type="time"
                  value={autoGenForm.peakStartTime}
                  disabled={isBusy}
                  onChange={(event) =>
                    setAutoGenForm((prev) => ({ ...prev, peakStartTime: event.target.value }))
                  }
                  className="h-9 bg-background font-mono text-xs"
                />
              </div>
              <div className="space-y-1">
                <Label htmlFor={`peak-end-${courtId}`}>Kết thúc cao điểm</Label>
                <Input
                  id={`peak-end-${courtId}`}
                  type="time"
                  value={autoGenForm.peakEndTime === "24:00" ? "00:00" : autoGenForm.peakEndTime}
                  disabled={isBusy}
                  onChange={(event) =>
                    setAutoGenForm((prev) => ({
                      ...prev,
                      peakEndTime: event.target.value === "00:00" ? "24:00" : event.target.value,
                    }))
                  }
                  className="h-9 bg-background font-mono text-xs"
                />
                {autoGenForm.peakEndTime === "24:00" && (
                  <p className="text-[10px] text-muted-foreground">00:00 ngày hôm sau (24:00)</p>
                )}
              </div>
              <Button
                type="button"
                disabled={isBusy}
                onClick={handleRunAutoGenerate}
                className="h-9 bg-primary hover:bg-primary/90 text-primary-foreground font-bold text-xs cursor-pointer shadow-xs w-full"
              >
                <Zap className="size-3.5 mr-1.5" />
                {isAutoGenerating ? "Đang áp dụng..." : "Áp dụng bảng giá"}
              </Button>
            </div>
          </fieldset>

          {/* KHỐI 2: DANH SÁCH CHI TIẾT CÁC KHUNG GIỜ */}
          <form onSubmit={(event) => save(event, "prices")} className="space-y-3">
            <fieldset disabled={isBusy} className="space-y-3">
              {conflictingIndices.size > 0 && (
                <div className="p-3 rounded-xl border border-warning/30 bg-warning/10 text-xs text-warning-text flex flex-wrap items-center justify-between gap-2 shadow-xs">
                  <div className="flex items-center gap-2">
                    <Info className="size-4 shrink-0 text-warning-text" />
                    <span>
                      <strong>
                        Phát hiện {conflictingIndices.size} dòng bị trùng khung giờ & thứ áp dụng.
                      </strong>
                    </span>
                  </div>
                  <Button
                    type="button"
                    size="xs"
                    variant="outline"
                    onClick={handleRemoveDuplicates}
                    className="border-warning/30 bg-card hover:bg-warning/10 text-warning-text font-semibold cursor-pointer"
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
                      onChange={(event) => filterPrices("text", event.target.value)}
                      className="h-8 pl-8 text-xs bg-background"
                    />
                  </div>
                  <Select2
                    className="h-8 rounded-md border border-border bg-background px-2.5 text-xs"
                    value={priceFilter.day}
                    onChange={(event) => filterPrices("day", event.target.value)}
                  >
                    <option value="">Tất cả các ngày</option>
                    <option value="general">Mọi ngày (Mặc định)</option>
                    {days.map((day, position) => (
                      <option key={day} value={position}>
                        {day}
                      </option>
                    ))}
                  </Select2>
                  <Select2
                    className="h-8 rounded-md border border-border bg-background px-2.5 text-xs"
                    value={priceFilter.active}
                    onChange={(event) => filterPrices("active", event.target.value)}
                  >
                    <option value="">Tất cả trạng thái</option>
                    <option value="true">Đang bật</option>
                    <option value="false">Đang tắt</option>
                  </Select2>
                </div>

                <div className="flex items-center gap-2 text-[11px] text-muted-foreground font-medium shrink-0">
                  <span>
                    Hiển thị <strong>{visiblePrices.length}</strong> / {prices.length} dòng giá
                  </span>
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
                      <th className="py-2.5 px-3 text-left font-semibold min-w-[220px]">
                        Khung giờ (Thời lượng)
                      </th>
                      <th className="py-2.5 px-3 text-left font-semibold w-32 whitespace-nowrap">
                        Phân loại ca
                      </th>
                      <th className="py-2.5 px-3 text-left font-semibold w-44 whitespace-nowrap">
                        Áp dụng thứ
                      </th>
                      <th className="py-2.5 px-3 text-left font-semibold w-40 whitespace-nowrap">
                        Đơn giá (VNĐ)
                      </th>
                      <th className="py-2.5 px-3 text-center font-semibold w-24 whitespace-nowrap">
                        Trạng thái
                      </th>
                      <th className="py-2.5 px-3 text-right font-semibold w-12">Xóa</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-border/50">
                    {visiblePrices.map(({ row, index }) => {
                      const isConflict = conflictingIndices.has(index);
                      const isPeak = row.isPeak === true;

                      return (
                        <tr
                          key={index}
                          className={cn(
                            "transition-colors",
                            isConflict ? "bg-destructive/10 hover:bg-destructive/15" : "hover:bg-muted/20",
                            !row.isActive && "opacity-60 bg-muted/20"
                          )}
                        >
                          <td className="py-2 px-3 min-w-[220px]">
                            <Select2
                              className={cn(
                                "h-8 w-full min-w-[205px] rounded-md border bg-background px-2.5 font-mono text-xs",
                                isConflict ? "border-destructive/30 focus:ring-destructive" : "border-border"
                              )}
                              required
                              value={row.timeSlotId}
                              onChange={(event) => changePrice(index, "timeSlotId", event.target.value)}
                            >
                              <option value="">Chọn khung giờ</option>
                              {!slots.some((slot) => slot.id === Number(row.timeSlotId)) &&
                                row.timeSlotId && (
                                  <option value={row.timeSlotId}>
                                    {timeText(row.startTime)} - {timeText(row.endTime)} (
                                    {slotDurationMinutes(row)} phút)
                                  </option>
                                )}
                              {sortedSlots.map((slot) => (
                                <option key={slot.id} value={slot.id}>
                                  {timeText(slot.startTime)} - {timeText(slot.endTime)} (
                                  {slotDurationMinutes(slot)} phút)
                                </option>
                              ))}
                            </Select2>
                          </td>

                          <td className="py-2 px-4">
                            {isPeak ? (
                              <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[10px] font-bold bg-warning/15 text-warning-text border border-warning/30">
                                <Flame className="size-3 text-warning-text" /> Giờ cao điểm
                              </span>
                            ) : row.isPeak === false ? (
                              <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[10px] font-semibold bg-muted text-muted-foreground border border-border">
                                Giờ thường
                              </span>
                            ) : (
                              <span className="text-xs text-muted-foreground">
                                Chưa xác định (dữ liệu cũ)
                              </span>
                            )}
                            {!row.peakStartTime && (
                              <Select2
                                aria-label={`Cao điểm dòng ${index + 1}`}
                                className="mt-1 h-7 rounded border bg-background text-xs"
                                value={row.isPeak == null ? "" : String(row.isPeak)}
                                onChange={(event) =>
                                  changePrice(
                                    index,
                                    "isPeak",
                                    event.target.value === "" ? null : event.target.value === "true"
                                  )
                                }
                              >
                                <option value="">Chưa xác định</option>
                                <option value="false">Giờ thường</option>
                                <option value="true">Cao điểm</option>
                              </Select2>
                            )}
                          </td>

                          <td className="py-2 px-4">
                            <Select2
                              className={cn(
                                "h-8 w-full rounded-md border bg-background px-2.5 text-xs font-medium",
                                isConflict ? "border-destructive/30 focus:ring-destructive" : "border-border"
                              )}
                              value={row.dayOfWeek}
                              onChange={(event) => changePrice(index, "dayOfWeek", event.target.value)}
                            >
                              <option value="">Mọi ngày (Mặc định)</option>
                              {days.map((day, position) => (
                                <option key={day} value={position}>
                                  {day} {position === 0 || position === 6 ? "(Cuối tuần)" : ""}
                                </option>
                              ))}
                            </Select2>
                          </td>

                          <td className="py-2 px-4">
                            <div className="relative">
                              <Input
                                type="number"
                                min="0"
                                step="1000"
                                required
                                value={row.price}
                                onChange={(event) => changePrice(index, "price", event.target.value)}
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
                                onChange={(event) => changePrice(index, "isActive", event.target.checked)}
                                className="size-4 rounded accent-primary cursor-pointer"
                              />
                              <span
                                className={
                                  row.isActive ? "text-primary font-semibold" : "text-muted-foreground"
                                }
                              >
                                {row.isActive ? "Bật" : "Tắt"}
                              </span>
                            </label>
                          </td>

                          <td className="py-2 px-4 text-right">
                            <Button
                              type="button"
                              size="icon"
                              variant="ghost"
                              onClick={() =>
                                setPrices((rows) => rows.filter((_, position) => position !== index))
                              }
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
                  Chưa có dòng giá nào. Hãy bấm nút <strong>"Áp dụng bảng giá"</strong> ở khung màu xanh phía
                  trên để tạo tự động hoặc bấm "+ Thêm dòng giá lẻ".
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

                <Button
                  type="submit"
                  size="sm"
                  className="font-bold cursor-pointer bg-primary text-primary-foreground hover:bg-primary/90 px-5"
                >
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
