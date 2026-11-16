export function getSelectedBookingSlots(availability, timeline, selectedIndices) {
  const selected = new Map();
  for (const index of selectedIndices) {
    const cell = timeline[index];
    if (!cell) return [];
    const slot = availability.find(candidate => candidate.isAvailable
      && Number.isInteger(candidate.timeSlotId) && candidate.timeSlotId > 0
      && String(candidate.startTime).slice(0, 5) <= cell.start
      && String(candidate.endTime).slice(0, 5) >= cell.end
      && Number.isFinite(Number(candidate.price)) && Number(candidate.price) >= 0);
    if (!slot) return [];
    selected.set(slot.timeSlotId, {
      id: slot.timeSlotId, start: String(slot.startTime).slice(0, 5), end: String(slot.endTime).slice(0, 5),
      price: Number(slot.price), status: 'available',
    });
  }
  return [...selected.values()].sort((first, second) => first.start.localeCompare(second.start));
}

