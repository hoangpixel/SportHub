import {
  gridCellState,
  pricedSelection,
  slotMinutes,
  slotTime,
  validateAvailability,
} from './court-contract.mjs';

export function getBookingDurationStarts(availability, timeline, duration, date, now = Date.now(), schedule) {
  if (!Number.isInteger(duration) || duration <= 0) return [];
  try {
    validateAvailability(availability);
  } catch {
    return [];
  }
  const realById = new Map();
  for (const column of timeline) {
    const existing = realById.get(column.id);
    if (existing) {
      existing.visualIndices.push(column.index);
      existing.end = column.end;
    } else {
      realById.set(column.id, { ...column, visualIndices: [column.index] });
    }
  }
  const available = [...realById.values()].filter(
    (column) => slotMinutes(column) > 0 && !gridCellState(column, availability, date, now, schedule)
  );
  const byStart = new Map();
  for (const column of available) {
    if (!byStart.has(column.start)) byStart.set(column.start, []);
    byStart.get(column.start).push(column);
  }
  const memo = new Map();
  const complete = (start, remaining) => {
    if (remaining === 0) return [];
    const key = start + '|' + remaining;
    if (memo.has(key)) return memo.get(key);
    for (const column of byStart.get(start) || []) {
      const minutes = slotMinutes(column);
      if (minutes > remaining) continue;
      const rest = complete(column.end, remaining - minutes);
      if (rest && rest.length < 24) {
        const result = [column, ...rest];
        memo.set(key, result);
        return result;
      }
    }
    memo.set(key, null);
    return null;
  };
  return available.flatMap((column) => {
    const minutes = slotMinutes(column);
    if (minutes > duration) return [];
    const rest = complete(column.end, duration - minutes);
    if (!rest || rest.length >= 24) return [];
    try {
      const slots = pricedSelection([column, ...rest], availability, date, now);
      const indices = [column, ...rest]
        .flatMap((item) => item.visualIndices)
        .sort((left, right) => left - right);
      return [
        {
          startIndex: column.visualIndices[0],
          indices,
          slots,
          start: slots[0].start,
          end: slots.at(-1).end,
          totalPrice: slots.reduce((total, slot) => total + slot.price, 0),
        },
      ];
    } catch {
      return [];
    }
  });
}
export function expandBookingCellGroups(availability, timeline, indices) {
  const expanded = new Set();
  for (const index of indices) {
    const [slot] = getSelectedBookingSlots(availability, timeline, [index]);
    if (!slot) return [];
    timeline.forEach((cell, cellIndex) => {
      if ((cell.id == null || cell.id === slot.id) && cell.start >= slot.start && cell.end <= slot.end)
        expanded.add(cellIndex);
    });
  }
  return [...expanded].sort((first, second) => first - second);
}

export function getSelectedBookingSlots(availability, timeline, selectedIndices) {
  const selected = new Map();
  for (const index of selectedIndices) {
    const cell = timeline[index];
    if (!cell) return [];
    const slot = availability.find(
      (candidate) =>
        candidate.isAvailable &&
        !candidate.isPast &&
        !candidate.isOccupied &&
        Number.isInteger(candidate.timeSlotId) &&
        candidate.timeSlotId > 0 &&
        (cell.id == null || cell.id === candidate.timeSlotId) &&
        slotTime(candidate.startTime).slice(0, 5) <= cell.start &&
        slotTime(candidate.endTime).slice(0, 5) >= cell.end &&
        Number.isFinite(Number(candidate.price)) &&
        Number(candidate.price) >= 0
    );
    if (!slot) return [];
    selected.set(slot.timeSlotId, {
      id: slot.timeSlotId,
      start: slotTime(slot.startTime).slice(0, 5),
      end: slotTime(slot.endTime).slice(0, 5),
      price: Number(slot.price),
      status: 'available',
    });
  }
  return [...selected.values()].sort((first, second) => first.start.localeCompare(second.start));
}
