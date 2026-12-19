const vietnamOffset = 7 * 60 * 60 * 1000;
const dayMs = 24 * 60 * 60 * 1000;

function timestamp(value) {
  const text = String(value).replace(' ', 'T');
  return Date.parse(/Z$|[+-]\d\d:\d\d$/.test(text) ? text : text + 'Z');
}

export function payrollLocalTime(time) {
  return new Date(time + vietnamOffset).toISOString().slice(0, 19);
}

export function payrollDraft(contract, periods, now = Date.now(), mode = 'monthly') {
  if (!contract.staff_signed_at) return null;
  let start = Math.max(timestamp(contract.start_at), timestamp(contract.staff_signed_at));
  const contractEnd = Math.min(
    timestamp(contract.end_at),
    contract.terminated_at ? timestamp(contract.terminated_at) : Infinity
  );
  const monthlyRate = Number(contract.agreed_rate);
  if (!Number.isFinite(start) || !Number.isFinite(contractEnd) || !Number.isFinite(monthlyRate)) return null;
  if (mode === 'final' && contractEnd > now) return null;
  const through = mode === 'today' ? Math.min(now, contractEnd) : contractEnd;
  if (mode !== 'monthly') {
    const local = new Date((mode === 'final' ? contractEnd - 1 : now) + vietnamOffset);
    start = Math.max(start, Date.UTC(local.getUTCFullYear(), local.getUTCMonth(), 1) - vietnamOffset);
  }

  const closed = periods
    .filter((period) => String(period.staff_contract_id) === String(contract.id))
    .map((period) => ({ start: timestamp(period.period_start_at), end: timestamp(period.period_end_at) }))
    .sort((first, second) => first.start - second.start);

  while (start < through) {
    const local = new Date(start + vietnamOffset);
    const year = local.getUTCFullYear();
    const month = local.getUTCMonth();
    const monthStart = Date.UTC(year, month, 1) - vietnamOffset;
    const monthEnd = Date.UTC(year, month + 1, 1) - vietnamOffset;
    const periodEnd = Math.min(monthEnd, through);
    if (periodEnd > now) return null;

    const existing = closed.find((period) => period.end > start && period.start < periodEnd);
    if (existing && existing.start <= start) {
      start = existing.end;
      continue;
    }
    const end = Math.floor((existing?.start ?? periodEnd) / 1000) * 1000;
    start = Math.ceil(start / 1000) * 1000;
    if (end <= start) return null;
    const gross = (monthlyRate * ((end - start) / (monthEnd - monthStart))).toFixed(2);
    return {
      startAt: payrollLocalTime(start),
      endAt: payrollLocalTime(end),
      dueAt: payrollLocalTime(end + 5 * dayMs),
      gross,
    };
  }
  return null;
}
