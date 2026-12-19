// Presentation only: original detail IDs and payable amounts remain server-owned.
export function groupPaymentSlots(slots = []) {
  const groups = new Map();
  for (const slot of slots) {
    const key = JSON.stringify([
      slot.courtId ?? slot.courtName,
      slot.venueId ?? slot.venueName,
      slot.date?.slice(0, 10),
    ]);
    if (!groups.has(key)) groups.set(key, []);
    groups.get(key).push(slot);
  }
  return [...groups.values()].flatMap((group) => {
    const merged = [];
    for (const slot of [...group].sort((a, b) => (a.startTime || '').localeCompare(b.startTime || ''))) {
      const previous = merged.at(-1);
      if (
        previous?.endTime &&
        slot.startTime &&
        previous.endTime.slice(0, 8) === slot.startTime.slice(0, 8)
      ) {
        previous.endTime = slot.endTime;
        previous.detailIds.push(slot.detailId);
      } else merged.push({ ...slot, detailIds: [slot.detailId] });
    }
    return merged;
  });
}
