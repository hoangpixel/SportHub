import { slotTime } from './court-contract.mjs';

export function expandBookingCellGroups(availability, timeline, indices) {
  const expanded = new Set();
  for (const index of indices) {
    const [slot] = getSelectedBookingSlots(availability, timeline, [index]);
    if (!slot) return [];
    timeline.forEach((cell, cellIndex) => {
      if ((cell.id == null || cell.id === slot.id) && cell.start >= slot.start && cell.end <= slot.end) expanded.add(cellIndex);
    });
  }
  return [...expanded].sort((first, second) => first - second);
}

export function getSelectedBookingSlots(availability, timeline, selectedIndices) {
  const selected = new Map();
  for (const index of selectedIndices) {
    const cell = timeline[index];
    if (!cell) return [];
    const slot = availability.find(candidate => candidate.isAvailable && !candidate.isPast && !candidate.isOccupied
      && Number.isInteger(candidate.timeSlotId) && candidate.timeSlotId > 0
      && (cell.id == null || cell.id === candidate.timeSlotId)
      && slotTime(candidate.startTime).slice(0, 5) <= cell.start
      && slotTime(candidate.endTime).slice(0, 5) >= cell.end
      && Number.isFinite(Number(candidate.price)) && Number(candidate.price) >= 0);
    if (!slot) return [];
    selected.set(slot.timeSlotId, {
      id: slot.timeSlotId, start: slotTime(slot.startTime).slice(0, 5), end: slotTime(slot.endTime).slice(0, 5),
      price: Number(slot.price), status: 'available',
    });
  }
  return [...selected.values()].sort((first, second) => first.start.localeCompare(second.start));
}

