// Existing own-history API has sport/page filters, not a seasonId filter.
// Read bounded server pages; never substitute a live rank for an absent snapshot.
const size = 100;
async function* historyPages(api, sportId) {
  for (let page = 1; ; page++) {
    const result = await api.mine({ ...(sportId ? { sportId: Number(sportId) } : {}), page, size });
    if (!Array.isArray(result.items) || !Number.isSafeInteger(result.total) || result.total < 0)
      throw new Error('Dữ liệu lịch sử mùa chưa hợp lệ.');
    yield result.items;
    if (page * size >= result.total) return;
    if (!result.items.length) throw new Error('Danh sách lịch sử mùa chưa đầy đủ. Vui lòng tải lại.');
  }
}
export function personalStanding(entry) {
  if (entry?.season.status === 'CLOSED') return entry.dataStatus === 'FINAL' ? entry.final : null;
  return ['ACTIVE', 'CLOSING'].includes(entry?.season.status) &&
    ['CURRENT', 'PROVISIONAL_CLOSING'].includes(entry.dataStatus)
    ? entry.current
    : null;
}
export async function defaultProfileSeason(api, sportId) {
  const current = await api.current(sportId, { page: 1, size: 1 });
  if (current.dataStatus === 'AMBIGUOUS_CURRENT_SEASON')
    throw new Error('Chưa xác định được một mùa hiện tại duy nhất. Hãy chọn mùa cụ thể.');
  if (current.season) return current.season;
  // Mine is ordered by SeasonNumber DESC inside this Sport; do not stop at page 1.
  for await (const items of historyPages(api, sportId)) {
    const found = items.find((e) => Number(e.season.sportId) === Number(sportId) && personalStanding(e));
    if (found) return found.season;
  }
  const latest = await api.seasons(sportId, { page: 1, size: 1 });
  return latest.items[0] ?? null; // can select a real season even without own achievement
}
export async function ownSelectedSeason(api, sportId, seasonId) {
  for await (const items of historyPages(api, sportId)) {
    const entry = items.find(
      (e) =>
        (!sportId || Number(e.season.sportId) === Number(sportId)) && Number(e.season.id) === Number(seasonId)
    );
    if (entry) return entry;
  }
  return null; // no fabricated zero rating or position
}

// Mine also includes seasons without participation: show only verified personal standings.
export async function participatingSeasons(api, sportId) {
  const entries = [];
  for await (const items of historyPages(api, sportId))
    entries.push(
      ...items.filter(
        (e) => (!sportId || Number(e.season.sportId) === Number(sportId)) && personalStanding(e)
      )
    );
  return entries;
}
// The public season list is per sport. Across sports use only real verified personal history.
export async function personalSeasonOptions(api, { search = '', page = 1, size = 20 } = {}) {
  const normalize = (text) =>
    String(text)
      .normalize('NFD')
      .replace(/[\u0300-\u036f]/g, '')
      .replace(/đ/gi, 'd')
      .toLocaleLowerCase('vi')
      .trim();
  const query = normalize(search);
  const seasons = (await participatingSeasons(api))
    .map((e) => e.season)
    .filter((s) => !query || normalize(s.name).includes(query) || String(s.seasonNumber) === query);
  return { total: seasons.length, page, size, items: seasons.slice((page - 1) * size, page * size) };
}
export function seasonWinRate(standing) {
  const { rankedMatches: matches, wins, losses, draws } = standing ?? {};
  return [matches, wins, losses, draws].every((n) => Number.isSafeInteger(n) && n >= 0) &&
    matches > 0 &&
    wins + losses + draws === matches
    ? `${((wins / matches) * 100).toLocaleString('vi-VN', { maximumFractionDigits: 1 })}%`
    : '—';
}
