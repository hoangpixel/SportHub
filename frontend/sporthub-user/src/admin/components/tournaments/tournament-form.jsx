import { Select2 } from '@/components/ui/select2';
import { useRef, useState } from 'react';
import { CalendarDays, ChevronDown, ImagePlus, Upload } from 'lucide-react';
import { Button } from '@/components/ui/button';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { Field, RemoteState, selectClass, useRemote } from '@/components/shared/venue-api';
import { getSports, getVenues, getCourts, apiError } from '@/services/venueService';
import { tournamentService as api } from '@/services/tournamentService';
import { formatMatchDuration, isMatchDuration } from '@/services/tournament-workflow';

const initial = {
  name: '',
  description: '',
  sportId: '',
  venueId: '',
  startDate: '',
  endDate: '',
  registrationStart: '',
  registrationEnd: '',
  isRanked: false,
  maxTeams: 8,
  entryFee: 0,
  options: { fourTeams: 0, twelveTeams: 0, hasFinal: false, hasThirdPlace: false, tieBreaker: 0 },
};
const formatText = { 0: 'Vòng tròn', 1: 'Loại trực tiếp' };

export function TournamentForm({ tournament, onSaved, onCancel }) {
  const imageOnly = Boolean(tournament && tournament.status !== 'DRAFT');
  const [form, setForm] = useState(() =>
    tournament
      ? {
          ...initial,
          ...tournament,
          options: { ...initial.options, ...(tournament.options || {}) },
          ...Object.fromEntries(
            ['startDate', 'endDate', 'registrationStart', 'registrationEnd'].map((key) => [
              key,
              tournament[key]?.slice(0, 10) ?? '',
            ])
          ),
        }
      : initial
  );
  const [busy, setBusy] = useState(false),
    [error, setError] = useState(''),
    [preview, setPreview] = useState(false);
  const fileInput = useRef(null);
  const [uploading, setUploading] = useState(false);
  const [imageError, setImageError] = useState('');
  const [imageDisplayUrl, setImageDisplayUrl] = useState(tournament?.imageDisplayUrl ?? '');
  const options = useRemote(async () => {
    if (imageOnly) return null;
    const [sports, venues] = await Promise.all([getSports(), getVenues()]);
    return { sports, venues };
  }, [imageOnly]);
  const courts = useRemote(
    async () =>
      !imageOnly && form.venueId && form.sportId
        ? getCourts({ venueId: form.venueId, sportId: form.sportId })
        : [],
    [imageOnly, form.venueId, form.sportId]
  );
  const set = (key) => (value) => setForm((current) => ({ ...current, [key]: value }));
  const option = (key, value) =>
    setForm((current) => ({ ...current, options: { ...current.options, [key]: value } }));
  const selectedSport = options.data?.sports.find((item) => String(item.id) === String(form.sportId));
  const duration = tournament ? form.matchDurationMinutes : selectedSport?.defaultMatchDurationMinutes;
  const editDuration = tournament?.canEditMatchDuration === true;
  const selectedVenue = options.data?.venues.find((item) => String(item.id) === String(form.venueId));
  const uploadImage = async (event) => {
    const file = event.target.files?.[0];
    event.target.value = '';
    if (!file) return;

    setImageError('');
    if (file.size > 5 * 1024 * 1024) {
      setImageError('Ảnh không được vượt quá 5 MB.');
      return;
    }

    setBusy(true);
    setUploading(true);
    try {
      const { url, displayUrl } = await api.uploadImage(file);
      if (!url) throw new Error('Máy chủ không trả về đường dẫn ảnh.');
      set('imageUrl')(url);
      setImageDisplayUrl(displayUrl ?? url);
    } catch (failure) {
      setImageError(apiError(failure));
    } finally {
      setUploading(false);
      setBusy(false);
    }
  };
  const submit = async (event) => {
    event.preventDefault();
    setError('');
    if (imageOnly) {
      setBusy(true);
      try {
        await api.updateImage(tournament.id, form.imageUrl ?? '');
        onSaved(tournament.id);
      } catch (failure) {
        setError(apiError(failure));
      } finally {
        setBusy(false);
      }
      return;
    }
    const min = form.minPlayersPerTeam === '' ? null : Number(form.minPlayersPerTeam);
    const max = form.maxPlayersPerTeam === '' ? null : Number(form.maxPlayersPerTeam);
    const minRank = form.minRatingPoints === '' ? null : Number(form.minRatingPoints);
    const maxRank = form.maxRatingPoints === '' ? null : Number(form.maxRatingPoints);
    if (!form.name.trim()) return setError('Tên giải không được để trống.');
    if (!form.sportId) return setError('Vui lòng chọn môn thể thao.');
    if ((!tournament || editDuration) && !isMatchDuration(duration))
      return setError('Thời lượng trận phải từ 1 đến 1440 phút.');
    if ([form.registrationStart, form.registrationEnd, form.startDate, form.endDate].some((value) => !value))
      return setError('Vui lòng nhập đầy đủ các mốc thời gian.');
    if (
      form.registrationEnd < form.registrationStart ||
      form.startDate < form.registrationEnd ||
      form.endDate < form.startDate
    )
      return setError('Thứ tự ngày đăng ký và ngày thi đấu không hợp lệ.');
    if (
      (min != null && (min < 1 || min > 100)) ||
      (max != null && (max < 1 || max > 100)) ||
      (min != null && max != null && max < min)
    )
      return setError('Số vận động viên mỗi đội không hợp lệ.');
    if (
      form.isRanked &&
      ((minRank != null && (minRank < 0 || minRank > 2147483647)) ||
        (maxRank != null && (maxRank < 0 || maxRank > 2147483647)) ||
        (minRank != null && maxRank != null && maxRank < minRank))
    )
      return setError('Khoảng điểm Rank không hợp lệ.');
    if (form.imageUrl && !/^https?:\/\/[^\s]+$/i.test(form.imageUrl))
      return setError('URL ảnh phải bắt đầu bằng http:// hoặc https://.');
    setBusy(true);
    try {
      const data = {
        ...form,
        sportId: Number(form.sportId),
        venueId: form.venueId ? Number(form.venueId) : null,
        defaultCourtId: form.defaultCourtId ? Number(form.defaultCourtId) : null,
        minPlayersPerTeam: min,
        maxPlayersPerTeam: max,
        minRatingPoints: form.isRanked ? minRank : null,
        maxRatingPoints: form.isRanked ? maxRank : null,
        maxTeams: Number(form.maxTeams),
        entryFee: Number(form.entryFee),
        matchDurationMinutes: editDuration ? Number(duration) : undefined,
        breakDurationMinutes: Number(form.breakDurationMinutes ?? 5),
      };
      const saved = tournament ? await api.update(tournament.id, data) : await api.create(data);
      onSaved(tournament?.id ?? saved.id);
    } catch (failure) {
      setError(apiError(failure));
    } finally {
      setBusy(false);
    }
  };
  return (
    <>
      <Dialog
        open
        onOpenChange={(open) => {
          if (!open && !busy) onCancel();
        }}
      >
        <DialogContent
          className="flex max-h-[92dvh] flex-col gap-0 overflow-hidden p-0 sm:max-w-2xl"
          showCloseButton={!busy}
        >
          <DialogHeader className="shrink-0 border-b p-5 pr-12 sm:p-6">
            <DialogTitle>
              {imageOnly ? 'Sửa ảnh giải đấu' : tournament ? 'Sửa giải đấu' : 'Tạo giải đấu'}
            </DialogTitle>
            <DialogDescription>
              {imageOnly ? tournament.name : 'Máy chủ kiểm tra quyền và trạng thái giải đấu.'}
            </DialogDescription>
          </DialogHeader>
          <form
            onSubmit={(event) => (busy ? event.preventDefault() : submit(event))}
            aria-busy={busy}
            className="flex min-h-0 flex-1 flex-col"
          >
            <div className="tournament-form-scrollbar min-h-0 max-h-[calc(92dvh-150px)] flex-1 space-y-5 overflow-y-scroll overscroll-contain p-5 pr-3 sm:p-6 sm:pr-4">
              {!imageOnly && (
                <>
                  <RemoteState resource={options} />
                  <fieldset disabled={busy} className="grid gap-3 sm:grid-cols-2">
                    <Field
                      label="Tên giải"
                      value={form.name}
                      onChange={set('name')}
                      required
                      maxLength={200}
                    />
                    <label className="grid gap-1.5 text-sm font-medium">
                      Môn thể thao
                      <Select2
                        className={selectClass}
                        value={form.sportId}
                        onChange={(event) => {
                          const sportId = event.target.value;
                          setForm((current) => ({ ...current, sportId, defaultCourtId: '' }));
                        }}
                        disabled={!!tournament}
                        required
                      >
                        <option value="">Chọn môn</option>
                        {options.data?.sports
                          .filter((s) => s.status === 'ACTIVE' || s.id === tournament?.sportId)
                          .map((s) => (
                            <option key={s.id} value={s.id}>
                              {s.name}
                            </option>
                          ))}
                      </Select2>
                    </label>
                    {['registrationStart', 'registrationEnd', 'startDate', 'endDate'].map((key, index) => (
                      <label key={key} className="grid gap-1.5 text-sm font-medium">
                        {['Mở đăng ký', 'Đóng đăng ký', 'Bắt đầu giải', 'Kết thúc giải'][index]}
                        <span className="relative">
                          <CalendarDays className="pointer-events-none absolute right-3 top-2.5 size-4 text-muted-foreground" />
                          <input
                            className="h-10 w-full rounded-lg border border-input bg-background px-3"
                            type="date"
                            value={form[key]}
                            onChange={(event) => set(key)(event.target.value)}
                            required
                          />
                        </span>
                      </label>
                    ))}
                    <label className="grid gap-1.5 text-sm font-medium">
                      Số đội tối đa
                      <Select2
                        className={selectClass}
                        value={form.maxTeams}
                        onChange={(event) => set('maxTeams')(event.target.value)}
                      >
                        {[3, 4, 5, 6, 7, 8, 12, 16, 24, 32].map((value) => (
                          <option key={value}>{value}</option>
                        ))}
                      </Select2>
                    </label>
                    <Field
                      label="Số vận động viên tối thiểu mỗi đội"
                      type="number"
                      min={1}
                      placeholder="Mặc định"
                      value={form.minPlayersPerTeam ?? ''}
                      onChange={set('minPlayersPerTeam')}
                    />
                    <Field
                      label="Số vận động viên tối đa mỗi đội"
                      type="number"
                      min={1}
                      placeholder="Mặc định 100"
                      value={form.maxPlayersPerTeam ?? ''}
                      onChange={set('maxPlayersPerTeam')}
                    />
                    {editDuration && (
                      <Field
                        label="Thời lượng trận (phút)"
                        type="number"
                        min={1}
                        max={1440}
                        required
                        value={duration}
                        onChange={set('matchDurationMinutes')}
                      />
                    )}
                    <Field
                      label="Nghỉ giữa trận (phút)"
                      type="number"
                      min={0}
                      value={form.breakDurationMinutes ?? 5}
                      onChange={set('breakDurationMinutes')}
                    />
                  </fieldset>
                </>
              )}
              <section className="rounded-2xl border border-primary/20 bg-accent/40 p-4" aria-live="polite">
                <h3 className="font-semibold">Chi tiết giải đấu</h3>
                <dl className="mt-3 grid gap-x-4 gap-y-2 text-sm sm:grid-cols-2">
                  <div>
                    <dt className="text-xs text-muted-foreground">Môn thể thao</dt>
                    <dd className="font-medium">
                      {selectedSport?.name || tournament?.sportName || 'Chưa chọn'}
                    </dd>
                  </div>
                  <div>
                    <dt className="text-xs text-muted-foreground">Phân loại</dt>
                    <dd className="font-medium">{form.isRanked ? 'Giải xếp hạng' : 'Giải phong trào'}</dd>
                  </div>
                  <div>
                    <dt className="text-xs text-muted-foreground">Thời gian đăng ký</dt>
                    <dd className="font-medium">
                      {form.registrationStart || '—'} – {form.registrationEnd || '—'}
                    </dd>
                  </div>
                  <div>
                    <dt className="text-xs text-muted-foreground">Thời gian thi đấu</dt>
                    <dd className="font-medium">
                      {form.startDate || '—'} – {form.endDate || '—'}
                    </dd>
                  </div>
                  <div>
                    <dt className="text-xs text-muted-foreground">Cơ sở tổ chức</dt>
                    <dd className="font-medium">
                      {selectedVenue?.name || (imageOnly ? tournament.venueName : '') || 'Chưa chọn cơ sở'}
                    </dd>
                  </div>
                  <div>
                    <dt className="text-xs text-muted-foreground">Quy mô và thời lượng</dt>
                    <dd className="font-medium">
                      {form.maxTeams || '—'} đội · {formatMatchDuration(duration)}
                    </dd>
                  </div>
                </dl>
              </section>
              <fieldset disabled={busy} className="space-y-3 rounded-2xl border p-4">
                <legend className="px-1 font-semibold">Ảnh giải đấu</legend>
                <label className="grid gap-1.5 text-sm">
                  Link ảnh
                  <input
                    className="h-10 rounded-lg border border-input bg-background px-3"
                    placeholder="https://..."
                    maxLength={2048}
                    value={form.imageUrl ?? ''}
                    onChange={(event) => {
                      set('imageUrl')(event.target.value.trim());
                      setImageDisplayUrl('');
                      setImageError('');
                    }}
                  />
                </label>
                <input
                  ref={fileInput}
                  type="file"
                  hidden
                  accept=".jpg,.jpeg,.png,.webp"
                  onChange={uploadImage}
                />
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  disabled={busy}
                  onClick={() => fileInput.current?.click()}
                >
                  <Upload className="size-4" /> {uploading ? 'Đang tải ảnh…' : 'Tải ảnh từ máy'}
                </Button>
                <p className="text-xs text-muted-foreground">JPG, PNG hoặc WEBP, tối đa 5 MB.</p>
                {imageError && (
                  <p role="alert" className="text-sm text-destructive">
                    {imageError}
                  </p>
                )}
                {/^https?:\/\/[^\s]+$/i.test(form.imageUrl ?? '') ? (
                  <img
                    src={imageDisplayUrl || form.imageUrl}
                    alt="Xem trước ảnh giải đấu"
                    className="max-h-40 rounded-xl object-contain"
                    referrerPolicy="no-referrer"
                  />
                ) : (
                  <div className="flex items-center gap-2 rounded-xl border border-dashed p-3 text-xs text-muted-foreground">
                    <ImagePlus className="size-4" /> Chưa có ảnh giải đấu.
                  </div>
                )}
              </fieldset>
              {!imageOnly && (
                <>
                  <fieldset className="space-y-3 rounded-2xl border p-4">
                    <legend className="px-1 font-semibold">Địa điểm tổ chức</legend>
                    <div className="grid gap-3 sm:grid-cols-2">
                      <label className="grid gap-1.5 text-sm">
                        Cơ sở tổ chức
                        <Select2
                          className={selectClass}
                          value={form.venueId}
                          onChange={(event) => {
                            set('venueId')(event.target.value);
                            set('defaultCourtId')('');
                          }}
                        >
                          <option value="">Chưa chọn cơ sở</option>
                          {options.data?.venues.map((venue) => (
                            <option key={venue.id} value={venue.id}>
                              {venue.name}
                            </option>
                          ))}
                        </Select2>
                      </label>
                      <label className="grid gap-1.5 text-sm">
                        Sân thi đấu mặc định
                        <Select2
                          className={selectClass}
                          disabled={!form.sportId || !form.venueId || courts.loading}
                          value={form.defaultCourtId ?? ''}
                          onChange={(event) => set('defaultCourtId')(event.target.value)}
                        >
                          <option value="">
                            {!form.sportId
                              ? 'Chọn môn thể thao trước'
                              : !form.venueId
                                ? 'Chọn cơ sở trước'
                                : courts.loading
                                  ? 'Đang tải sân…'
                                  : 'Chưa chọn sân'}
                          </option>
                          {courts.data
                            ?.filter((court) => court.isActive !== false && court.status !== 'INACTIVE')
                            .map((court) => (
                              <option key={court.id} value={court.id}>
                                {court.name}
                              </option>
                            ))}
                        </Select2>
                      </label>
                    </div>
                    <p className="text-xs text-muted-foreground">
                      {selectedVenue
                        ? `Cơ sở ${selectedVenue.name} được dùng để kiểm tra phạm vi xếp sân.`
                        : 'Địa điểm và sân mặc định sẽ được kiểm tra lại khi xếp lịch.'}
                    </p>
                  </fieldset>
                  <label className="grid gap-1.5 text-sm">
                    Mô tả
                    <textarea
                      className="min-h-24 rounded-lg border border-input bg-background p-3"
                      value={form.description}
                      onChange={(event) => set('description')(event.target.value)}
                    />
                  </label>
                  <label className="flex items-center gap-2 text-sm">
                    <input
                      type="checkbox"
                      checked={form.isRanked}
                      onChange={(event) => set('isRanked')(event.target.checked)}
                    />
                    {" Giải xếp hạng (không tự bật Season/Rank runtime)"}
                  </label>
                  {form.isRanked && (
                    <div className="grid gap-3 sm:grid-cols-2">
                      <Field
                        label="Điểm Rank tối thiểu"
                        type="number"
                        min={0}
                        value={form.minRatingPoints ?? ''}
                        onChange={set('minRatingPoints')}
                      />
                      <Field
                        label="Điểm Rank tối đa"
                        type="number"
                        min={0}
                        value={form.maxRatingPoints ?? ''}
                        onChange={set('maxRatingPoints')}
                      />
                    </div>
                  )}
                  <section className="space-y-3">
                    <div>
                      <h3 className="font-semibold">Cấu hình thể thức theo số đội thực tế</h3>
                      <p className="text-xs text-muted-foreground">
                        Chọn mục để xem hoặc chỉnh. Số đội thực tế quyết định thể thức.
                      </p>
                    </div>
                    <div className="grid gap-2 sm:grid-cols-2">
                      {[3, 4, 5, 6, 7, 8, 12, 16, 24, 32]
                        .filter((count) => count <= Number(form.maxTeams))
                        .map((count) => (
                          <button
                            type="button"
                            key={count}
                            className="flex items-center gap-3 rounded-xl border bg-card p-3 text-left hover:border-primary"
                            onClick={() => {
                              if (count === 4) option('fourTeams', 1);
                              if (count === 12) option('twelveTeams', 1);
                            }}
                          >
                            <span className="grid size-8 place-items-center rounded-lg bg-accent font-bold">
                              {count}
                            </span>
                            <span className="min-w-0 flex-1">
                              <strong>{count} đội</strong>
                              <small className="ml-2 rounded bg-muted px-1.5 py-0.5 text-[10px]">
                                {count === 4
                                  ? formatText[form.options.fourTeams]
                                  : count === 12
                                    ? form.options.twelveTeams
                                      ? '4 bảng'
                                      : '3 bảng'
                                    : count >= 6
                                      ? '2 bảng'
                                      : 'Vòng tròn'}
                              </small>
                              <em className="block text-xs text-muted-foreground">
                                {count === 3
                                  ? '3 trận · Mỗi đội 2 trận'
                                  : count === 4
                                    ? '2 bán kết + chung kết'
                                    : count === 5
                                      ? '10 trận vòng bảng'
                                      : count === 12
                                        ? '3 hoặc 4 bảng theo cấu hình'
                                        : 'Vòng bảng → bán kết, chung kết'}
                              </em>
                            </span>
                            <ChevronDown className="size-4 text-muted-foreground" />
                          </button>
                        ))}
                    </div>
                    <div className="grid gap-3 rounded-xl bg-muted/40 p-3 sm:grid-cols-2">
                      <label className="flex items-center gap-2 text-sm">
                        <input
                          type="checkbox"
                          checked={form.options.hasFinal}
                          onChange={(event) => option('hasFinal', event.target.checked)}
                        />
                        {" Chung kết sau vòng bảng"}
                      </label>
                      <label className="flex items-center gap-2 text-sm">
                        <input
                          type="checkbox"
                          checked={form.options.hasThirdPlace}
                          onChange={(event) => option('hasThirdPlace', event.target.checked)}
                        />
                        {" Tranh hạng ba"}
                      </label>
                    </div>
                    <label className="grid gap-1.5 rounded-xl bg-muted/40 p-3 text-sm">
                      Tiêu chí bảng điểm
                      <Select2
                        className={selectClass}
                        value={form.options.tieBreaker}
                        onChange={(event) => option('tieBreaker', Number(event.target.value))}
                      >
                        <option value={0}>Đối đầu trước hiệu số</option>
                        <option value={1}>Hiệu số chung</option>
                      </Select2>
                    </label>
                  </section>
                </>
              )}
            </div>
            {error && (
              <p
                role="alert"
                className="shrink-0 border-t border-destructive/30 bg-destructive/5 px-4 py-2 text-sm text-destructive"
              >
                {error}
              </p>
            )}
            <DialogFooter className="mx-0 mb-0 shrink-0 flex-wrap border-t bg-muted/20 p-4">
              {!imageOnly && (
                <Button type="button" variant="outline" disabled={busy} onClick={() => setPreview(true)}>
                  Xem trước thể thức
                </Button>
              )}
              <Button type="submit" disabled={busy || (!imageOnly && (options.loading || !!options.error))}>
                {busy ? 'Đang lưu…' : imageOnly ? 'Lưu ảnh' : 'Lưu giải đấu'}
              </Button>
              <Button type="button" variant="outline" disabled={busy} onClick={onCancel}>
                Đóng
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
      {preview && (
        <FormatPreview form={{ ...form, matchDurationMinutes: duration }} onClose={() => setPreview(false)} />
      )}
    </>
  );
}

function FormatPreview({ form, onClose }) {
  const count = Number(form.maxTeams) || 3;
  return (
    <Dialog
      open
      onOpenChange={(open) => {
        if (!open) onClose();
      }}
    >
      <DialogContent className="sm:max-w-lg">
        <DialogHeader>
          <DialogTitle>Xem trước thể thức</DialogTitle>
          <DialogDescription>
            Preview giả định từ đội mẫu, không phải đội được duyệt và không lưu fixture.
          </DialogDescription>
        </DialogHeader>
        <label className="grid gap-1.5 text-sm">
          Số đội mẫu
          <Select2 className={selectClass} value={count} readOnly>
            <option>{count}</option>
          </Select2>
        </label>
        <div className="rounded-xl border bg-card p-4">
          <strong>Cấu hình thể thức theo số đội thực tế</strong>
          <p className="mt-1 text-xs text-muted-foreground">
            {count} đội · {count === 4 ? 'Loại trực tiếp' : 'Vòng tròn'}
            {" · "}
            {formatMatchDuration(form.matchDurationMinutes)}.
          </p>
        </div>
        <Button type="button" onClick={onClose}>
          Quay lại biểu mẫu
        </Button>
        <Button type="button" variant="outline" onClick={onClose}>
          Đóng
        </Button>
      </DialogContent>
    </Dialog>
  );
}
