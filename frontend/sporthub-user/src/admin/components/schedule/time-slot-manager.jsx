import { useState } from 'react';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { apiError, apiTime, timeText } from '@/services/venueService';
import { showToast } from '@/services/toast';
import {
  createTimeSlot,
  deactivateTimeSlot,
  getManagedTimeSlots,
  updateTimeSlot,
  generateStandardTimeSlots,
} from '@/services/timeSlotService';
import { useRemote, RemoteState } from '@/components/shared/venue-api';
import { Plus, Clock, Edit2, Ban, CheckCircle } from 'lucide-react';
import { cn } from '@/services/utils';

const blank = { id: null, startTime: "", endTime: "" };

export function TimeSlotManager({ onUpdated }) {
  const resource = useRemote(getManagedTimeSlots);
  const [form, setForm] = useState(blank);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");

  const save = async (action) => {
    setSaving(true);
    setError("");
    try {
      await action();
      setForm(blank);
      resource.reload();
      if (onUpdated) await onUpdated();
      showToast("Đã cập nhật khung giờ thành công!", "success");
    } catch (failure) {
      setError(apiError(failure));
    } finally {
      setSaving(false);
    }
  };

  const submit = (event) => {
    event.preventDefault();
    if (!form.startTime || !form.endTime) {
      setError("Vui lòng nhập cả giờ bắt đầu và giờ kết thúc.");
      return;
    }
    if (form.startTime >= form.endTime) {
      setError("Giờ bắt đầu phải trước giờ kết thúc.");
      return;
    }

    const payload = {
      startTime: apiTime(form.startTime),
      endTime: apiTime(form.endTime),
      isActive: true,
    };

    save(() => (form.id ? updateTimeSlot(form.id, payload) : createTimeSlot(payload)));
  };

  // Nút tạo nhanh khung giờ phổ biến
  const handleQuickAdd = (start, end) => {
    setForm({ id: null, startTime: start, endTime: end });
  };

  if (resource.loading || resource.error) return <RemoteState resource={resource} />;

  return (
    <div className="space-y-4 py-1">
      {/* Form thêm / sửa khung giờ */}
      <Card className="border-border shadow-xs bg-muted/40">
        <CardContent className="p-4 space-y-3">
          <div className="flex items-center justify-between">
            <span className="font-bold text-xs text-foreground flex items-center gap-1.5">
              <Clock className="size-4 text-primary" />
              {form.id ? "Chỉnh sửa khung giờ" : "Thêm khung giờ mới"}
            </span>

            <div className="flex items-center gap-1.5 text-[11px] text-muted-foreground">
              <span>Gợi ý:</span>
              <button
                type="button"
                onClick={() => handleQuickAdd("17:00", "18:00")}
                className="px-2 py-0.5 rounded-full border border-border bg-card hover:bg-muted font-mono cursor-pointer"
              >
                1h (17-18h)
              </button>
              <button
                type="button"
                onClick={() => handleQuickAdd("17:00", "18:30")}
                className="px-2 py-0.5 rounded-full border border-border bg-card hover:bg-muted font-mono cursor-pointer"
              >
                1h30 (17-18:30)
              </button>
              <button
                type="button"
                onClick={() => handleQuickAdd("18:00", "20:00")}
                className="px-2 py-0.5 rounded-full border border-border bg-card hover:bg-muted font-mono cursor-pointer"
              >
                2h (18-20h)
              </button>
            </div>
          </div>

          <form onSubmit={submit}>
            <fieldset disabled={saving} className="flex flex-wrap gap-3 items-end">
              <div className="space-y-1">
                <Label className="text-xs font-semibold">Giờ bắt đầu (HH:mm)</Label>
                <Input
                  type="time"
                  required
                  value={form.startTime}
                  onChange={(e) => setForm((c) => ({ ...c, startTime: e.target.value }))}
                  className="bg-card font-mono text-xs w-36"
                />
              </div>

              <div className="space-y-1">
                <Label className="text-xs font-semibold">Giờ kết thúc (HH:mm)</Label>
                <Input
                  type="time"
                  required
                  value={form.endTime}
                  onChange={(e) => setForm((c) => ({ ...c, endTime: e.target.value }))}
                  className="bg-card font-mono text-xs w-36"
                />
              </div>

              <Button
                type="submit"
                size="sm"
                className="bg-primary hover:bg-primary/90 text-primary-foreground font-bold cursor-pointer"
              >
                <Plus className="size-4 mr-1" />
                {form.id ? "Lưu thay đổi" : "Thêm khung giờ"}
              </Button>

              {form.id && (
                <Button type="button" size="sm" variant="outline" onClick={() => setForm(blank)}>
                  Hủy
                </Button>
              )}
            </fieldset>
          </form>

          {error && <p className="text-xs text-destructive font-semibold">{error}</p>}
        </CardContent>
      </Card>

      {/* Danh sách các khung giờ hiện có */}
      <div className="space-y-2">
        <div className="flex flex-wrap items-center justify-between gap-2 text-xs text-muted-foreground">
          <span className="font-semibold text-foreground">
            Danh sách khung giờ ({resource.data?.length || 0})
          </span>
          <Button
            type="button"
            variant="outline"
            size="xs"
            disabled={saving}
            onClick={() =>
              save(async () => {
                const res = await generateStandardTimeSlots();
                showToast(res?.message || "Đã tạo dải khung giờ tiêu chuẩn!", "success");
              })
            }
            className="text-xs text-primary border-primary/30 hover:bg-primary/10 font-semibold cursor-pointer"
          >
            ⚡ Tạo nhanh dải khung giờ chuẩn (30p, 60p, 90p)
          </Button>
        </div>

        <div className="grid gap-2 sm:grid-cols-2 md:grid-cols-3 max-h-60 overflow-y-auto pr-1">
          {resource.data?.length === 0 && <p>Chưa có khung giờ.</p>}
          {resource.data?.map((slot) => {
            const startText = timeText(slot.startTime);
            const endText = timeText(slot.endTime);

            return (
              <div
                key={slot.id}
                className={cn(
                  "rounded-xl border p-2.5 flex items-center justify-between gap-2 transition-all",
                  slot.isActive ? "bg-card border-border shadow-xs" : "bg-muted/50 border-dashed opacity-60"
                )}
              >
                <div className="space-y-0.5">
                  <p
                    className={cn(
                      "font-mono font-bold text-xs",
                      !slot.isActive && "line-through text-muted-foreground"
                    )}
                  >
                    {startText} – {endText}
                  </p>
                  <span className="text-[10px] text-muted-foreground block">
                    {slot.isActive ? "Đang hoạt động" : "Tạm ngưng"}
                  </span>
                </div>

                <div className="flex items-center gap-1">
                  {slot.isActive ? (
                    <>
                      <Button
                        size="icon"
                        variant="ghost"
                        disabled={saving}
                        onClick={() => setForm({ id: slot.id, startTime: startText, endTime: endText })}
                        title="Sửa giờ"
                        className="size-7 hover:bg-warning/10 text-warning-text"
                      >
                        <Edit2 className="size-3.5" />
                      </Button>
                      <Button
                        size="icon"
                        variant="ghost"
                        disabled={saving}
                        onClick={() => save(() => deactivateTimeSlot(slot.id))}
                        title="Ngừng áp dụng"
                        className="size-7 hover:bg-destructive/10 text-destructive"
                      >
                        <Ban className="size-3.5" />
                      </Button>
                    </>
                  ) : (
                    <Button
                      size="xs"
                      variant="outline"
                      disabled={saving}
                      onClick={() =>
                        save(() =>
                          updateTimeSlot(slot.id, {
                            startTime: slot.startTime,
                            endTime: slot.endTime,
                            isActive: true,
                          })
                        )
                      }
                      className="text-primary text-[10px] gap-1 px-2 h-6"
                    >
                      <CheckCircle className="size-3" /> Bật lại
                    </Button>
                  )}
                </div>
              </div>
            );
          })}
        </div>

        {resource.data && resource.data.length === 0 && (
          <p className="text-center py-6 text-xs text-muted-foreground border border-dashed rounded-xl">
            Chưa có khung giờ nào. Vui lòng thêm khung giờ đầu tiên ở trên.
          </p>
        )}
      </div>
    </div>
  );
}
