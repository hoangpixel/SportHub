export const courtStatusOptions = [
  { value: 'AVAILABLE', label: 'Hoạt động' },
  { value: 'MAINTENANCE', label: 'Bảo trì' },
  { value: 'UNAVAILABLE', label: 'Tạm ngưng' },
];

export function editableCourtStatus(value) {
  const status = String(value || 'AVAILABLE')
    .trim()
    .toUpperCase();
  if (status === 'ACTIVE') return 'AVAILABLE';
  if (status === 'INACTIVE' || status === 'CLOSED') return 'UNAVAILABLE';
  return status;
}

export function slotTime(value) {
  if (value === '1.00:00:00') return '24:00:00';
  return typeof value === 'string' ? value : '';
}

export function venueDate(now = Date.now()) {
  return new Date(now + 7 * 60 * 60 * 1000).toISOString().slice(0, 10);
}

export function venueTime(now = Date.now()) {
  return new Date(now + 7 * 60 * 60 * 1000).toISOString().slice(11, 16);
}

export function shiftVenueDate(date, days) {
  const day = new Date(`${date}T00:00:00Z`);
  day.setUTCDate(day.getUTCDate() + days);
  return day.toISOString().slice(0, 10);
}

export function isCurrentVenueSlot(column, date, now = Date.now()) {
  const time = venueTime(now);
  return date === venueDate(now) && column.start <= time && time < column.end;
}

export function timelineFocusIndex(columns, date, now = Date.now()) {
  if (!columns.length || date !== venueDate(now)) return 0;
  const current = columns.findIndex((column) => isCurrentVenueSlot(column, date, now));
  if (current >= 0) return current;
  const next = columns.findIndex((column) => column.start > venueTime(now));
  return next >= 0 ? next : columns.length - 1;
}

export function configuredPeakSlotIds(slots) {
  return new Set(
    (Array.isArray(slots) ? slots : [])
      .filter((slot) => slot.isPeak === true)
      .map((slot) => slot.timeSlotId ?? slot.id)
  );
}

export function configuredPriceDefaults(prices, duration, date = venueDate(), selectedDay) {
  const day = new Date(`${date}T00:00:00Z`).getUTCDay();
  const effective = (prices || [])
    .filter(
      (price) =>
        price.isActive !== false &&
        (selectedDay !== undefined
          ? String(price.dayOfWeek ?? '') === String(selectedDay ?? '')
          : price.dayOfWeek == null || price.dayOfWeek === '' || Number(price.dayOfWeek) === day) &&
        (!price.effectiveFrom || price.effectiveFrom.slice(0, 10) <= date) &&
        (!price.effectiveTo || price.effectiveTo.slice(0, 10) >= date)
    )
    .sort(
      (left, right) =>
        Number(left.dayOfWeek != null && left.dayOfWeek !== '') -
          Number(right.dayOfWeek != null && right.dayOfWeek !== '') ||
        (left.effectiveFrom || '').localeCompare(right.effectiveFrom || '') ||
        (left.id || 0) - (right.id || 0)
    );
  const byId = new Map(effective.map((price) => [price.timeSlotId, price]));
  const slots = [...byId.values()].filter(
    (price) =>
      Number.isFinite(price.price) &&
      price.price >= 0 &&
      slotMinutes({
        start: slotTime(price.startTime).slice(0, 5),
        end: slotTime(price.endTime).slice(0, 5),
      }) === duration
  );
  const normalPrices = [...new Set(slots.filter((slot) => slot.isPeak === false).map((slot) => slot.price))];
  const result = {
    basePrice: normalPrices.length === 1 ? String(normalPrices[0]) : '',
    peakPrice: '',
    peakStartTime: '',
    peakEndTime: '',
  };
  const peaks = configuredPeakSlotIds(slots);
  const peakPrices = slots.filter((slot) => peaks.has(slot.timeSlotId)).map((slot) => slot.price);
  if (peakPrices.length && new Set(peakPrices).size === 1) {
    result.peakPrice = String(peakPrices[0]);
  }
  const ranges = new Set(
    slots
      .filter((slot) => typeof slot.isPeak === 'boolean' && slot.peakStartTime && slot.peakEndTime)
      .map((slot) => `${slotTime(slot.peakStartTime).slice(0, 5)}|${slotTime(slot.peakEndTime).slice(0, 5)}`)
  );
  if (ranges.size === 1) [result.peakStartTime, result.peakEndTime] = [...ranges][0].split('|');
  return result;
}

export function gridCellState(column, availability, date, now = Date.now(), schedule) {
  const unknown = { status: 'unknown', label: 'Không có dữ liệu' };
  if (!Array.isArray(availability)) return unknown;
  const match = availability.find((item) => item.timeSlotId === column.id);
  if (!match) {
    if (!Array.isArray(schedule)) return unknown;
    const day = new Date(`${date}T00:00:00Z`).getUTCDay();
    const opening = schedule.find((item) => item.dayOfWeek === day);
    if (
      !opening ||
      opening.isClosed ||
      column.start < slotTime(opening.openTime).slice(0, 5) ||
      column.end > slotTime(opening.closeTime).slice(0, 5)
    ) {
      return { status: 'unavailable', label: 'Không mở bán' };
    }
    return { status: 'no-price', label: 'Chưa có giá' };
  }
  try {
    validateAvailability([match]);
  } catch {
    return unknown;
  }
  const matchStart = slotTime(match.startTime).slice(0, 5);
  const matchEnd = slotTime(match.endTime).slice(0, 5);
  if (column.start < matchStart || column.end > matchEnd) return unknown;
  if (match.isAvailable && (match.isPast || match.isOccupied)) return unknown;
  if (match.isOccupied) return { status: 'occupied', label: 'Đã có lịch' };
  const start = Date.parse(`${date}T${match.startTime}+07:00`);
  const end = Date.parse(`${date}T${slotTime(match.endTime)}+07:00`);
  if (!Number.isFinite(start) || !Number.isFinite(end) || !Number.isFinite(now)) return unknown;
  if (end <= now) return { status: 'past', label: 'Đã qua giờ' };
  if (start <= now) return { status: 'in-progress', label: 'Đang trong giờ' };
  if (match.isPast) return unknown;
  if (!match.isAvailable) return { status: 'unavailable', label: 'Không khả dụng' };
  return undefined;
}
export function validateAvailability(slots) {
  if (Array.isArray(slots))
    slots = slots.map(
      (slot) => slot && { ...slot, startTime: slotTime(slot.startTime), endTime: slotTime(slot.endTime) }
    );
  if (
    !Array.isArray(slots) ||
    slots.some(
      (slot) =>
        !slot ||
        !Number.isInteger(slot.timeSlotId) ||
        slot.timeSlotId <= 0 ||
        typeof slot.price !== 'number' ||
        !Number.isFinite(slot.price) ||
        slot.price < 0 ||
        typeof slot.isAvailable !== 'boolean' ||
        typeof slot.isPast !== 'boolean' ||
        typeof slot.isOccupied !== 'boolean' ||
        !/^(?:[01]\d|2[0-3]):[0-5]\d:[0-5]\d$/.test(slot.startTime) ||
        !/^(?:(?:[01]\d|2[0-3]):[0-5]\d:[0-5]\d|24:00:00)$/.test(slot.endTime) ||
        slot.startTime >= slot.endTime
    ) ||
    new Set(slots.map((slot) => slot.timeSlotId)).size !== slots.length
  ) {
    throw new Error('Dữ liệu lịch sân không hợp lệ. Không thể đặt sân.');
  }
  return slots;
}

function timelineMinutes(value) {
  const [hour, minute] = value.split(':').map(Number);
  return hour * 60 + minute;
}

function timelineTime(minutes) {
  if (minutes === 1440) return '24:00';
  const hour = Math.floor(minutes / 60);
  const minute = minutes % 60;
  return `${String(hour).padStart(2, '0')}:${String(minute).padStart(2, '0')}`;
}

export function buildCourtSlotColumns(courts) {
  return buildSlotColumns(courts.flatMap((court) => court.baseSlots ?? court.slots ?? []));
}

function splitTimelineColumns(columns) {
  return columns
    .flatMap((slot) => {
      const start = timelineMinutes(slot.start);
      const end = timelineMinutes(slot.end);
      const cells = [];
      for (let cursor = start; cursor < end; cursor += 30) {
        const cellEnd = Math.min(cursor + 30, end);
        const cellStart = timelineTime(cursor);
        const cellFinish = timelineTime(cellEnd);
        cells.push({ ...slot, start: cellStart, end: cellFinish, label: `${cellStart} - ${cellFinish}` });
      }
      return cells;
    })
    .map((slot, index) => ({ ...slot, index }));
}

export function buildBookingTimelineColumns(courts) {
  return splitTimelineColumns(
    buildSlotColumns(courts.flatMap((court) => court.baseSlots ?? court.slots ?? []))
  );
}

export function buildCourtTimeline(courts) {
  const slots = buildCourtSlotColumns(courts);
  const boundaries = [...new Set(slots.flatMap((slot) => [slot.start, slot.end]))].sort();
  const source = courts.flatMap((court) => court.baseSlots ?? court.slots ?? []);
  return boundaries.slice(0, -1).map((start, index) => {
    const end = boundaries[index + 1];
    const exact = slots.find((slot) => slot.start === start && slot.end === end);
    const covering = source.filter(
      (slot) => slotTime(slot.startTime).slice(0, 5) <= start && slotTime(slot.endTime).slice(0, 5) >= end
    );
    return {
      id: exact?.id ?? -(index + 1),
      start,
      end,
      label: `${start} - ${end}`,
      index,
      peak: covering.some((slot) => slot.isPeak === true),
      peakUnknown: covering.some((slot) => typeof slot.isPeak !== 'boolean'),
    };
  });
}

export function courtTimelineSlots(court, timeline) {
  const slots = buildSlotColumns(court.baseSlots ?? court.slots ?? []);
  const result = [];
  let index = 0;
  while (index < timeline.length) {
    const column = timeline[index];
    const slot = slots.find((item) => item.start === column.start);
    const endIndex = slot ? timeline.findIndex((item) => item.end === slot.end) : -1;
    const span = endIndex >= index ? endIndex - index + 1 : 1;
    result.push({ ...(slot ?? column), columnStart: index + 2, columnSpan: span });
    index += span;
  }
  return result;
}

export function buildSlotColumns(slots) {
  const unique = new Map();
  for (const slot of slots) {
    const id = slot.timeSlotId ?? slot.id;
    if (!Number.isInteger(id) || id <= 0 || !slot.startTime || !slot.endTime) continue;
    const start = slotTime(slot.startTime).slice(0, 5);
    const end = slotTime(slot.endTime).slice(0, 5);
    unique.set(id, { id, start, end, label: `${start} - ${end}` });
  }
  return [...unique.values()]
    .sort((left, right) => left.start.localeCompare(right.start) || left.end.localeCompare(right.end))
    .map((slot, index) => ({ ...slot, index }));
}
export function slotMinutes(slot) {
  const minutes = (value) => {
    const [hour, minute] = value.split(':').map(Number);
    return hour * 60 + minute;
  };
  return minutes(slot.end) - minutes(slot.start);
}

export function pricedSelection(columns, availability, date, now = Date.now()) {
  availability = validateAvailability(availability);
  const selected = new Map();
  for (const column of columns) {
    const match = availability.find((item) => item.timeSlotId === column.id);
    if (
      !match ||
      match.isAvailable !== true ||
      match.isPast ||
      match.isOccupied ||
      new Date(`${date}T${match.startTime}+07:00`).getTime() <= now
    ) {
      throw new Error('Khung giờ chưa xác định hoặc không còn khả dụng. Vui lòng tải lại lịch.');
    }
    const start = slotTime(match.startTime).slice(0, 5);
    const end = slotTime(match.endTime).slice(0, 5);
    if (column.start < start || column.end > end) {
      throw new Error('Khung giờ không thuộc TimeSlot thật.');
    }
    selected.set(match.timeSlotId, {
      id: match.timeSlotId,
      start,
      end,
      price: Number(match.price),
      status: 'available',
    });
  }
  const result = [...selected.values()].sort((left, right) => left.start.localeCompare(right.start));
  if (result.some((slot, index) => index > 0 && result[index - 1].end !== slot.start)) {
    throw new Error('Vui lòng chọn các khung giờ liền nhau, không chồng lấn.');
  }
  return result;
}
export function deduplicatePrices(prices) {
  const seen = new Set();
  return prices.filter((price) => {
    const key = JSON.stringify([
      Number(price.timeSlotId),
      price.dayOfWeek === '' || price.dayOfWeek == null ? null : Number(price.dayOfWeek),
      price.effectiveFrom || null,
      price.effectiveTo || null,
      Number(price.price),
      price.isActive,
      price.isPeak ?? null,
      price.peakStartTime ?? null,
      price.peakEndTime ?? null,
    ]);
    if (seen.has(key)) return false;
    seen.add(key);
    return true;
  });
}
