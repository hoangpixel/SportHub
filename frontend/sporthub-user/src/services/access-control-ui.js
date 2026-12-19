export const permissionModule = (code) => {
  if (code.includes('RANK_SEASONS')) return 'Mùa xếp hạng';
  if (/ROLE|PERMISSION/.test(code)) return 'Vai trò & phân quyền';
  for (const [part, label] of [
    ['DASHBOARD', 'Tổng quan'],
    ['USER', 'Tài khoản'],
    ['SPORT', 'Môn thể thao'],
    ['VENUE', 'Cơ sở'],
    ['COURT', 'Sân'],
    ['BOOKING', 'Đặt sân'],
    ['PAYMENT', 'Thanh toán'],
    ['VOUCHER', 'Mã giảm giá'],
    ['REVIEW', 'Đánh giá'],
    ['TEAM', 'Đội'],
    ['TOURNAMENT', 'Giải đấu'],
    ['MATCH', 'Trận đấu'],
    ['SUPPORT', 'Hỗ trợ'],
  ])
    if (code.includes(part)) return label;
  return 'Khác';
};
export const sensitivePermission = (code) =>
  /FINALIZE|MANAGE_|UPDATE_USER_ROLES|UPDATE_USER_STATUS|DELETE_USER|REFUND|CREATE_USER/.test(code);
export const sameAssignments = (a = [], b = []) =>
  JSON.stringify([...new Set(a)].sort()) === JSON.stringify([...new Set(b)].sort());
export function permissionGroups(permissions, query = '', module = '') {
  const groups = new Map(),
    term = query.trim().toLocaleLowerCase('vi');
  for (const p of permissions) {
    const name = p.name || p.code;
    if (!name) continue;
    const group = permissionModule(name);
    if (module && module !== group) continue;
    if (term && !`${name} ${p.description ?? ''} ${group}`.toLocaleLowerCase('vi').includes(term)) continue;
    if (!groups.has(group)) groups.set(group, []);
    groups.get(group).push({ ...p, name });
  }
  return [...groups].map(([label, items]) => ({ label, items }));
}
// PUT is full replacement: filtering the screen must never filter this payload.
// A fresh GET detects old edits; expectedPermissions also guards the atomic server write.
export async function saveRolePermissions(api, id, baseline, desired) {
  const fresh = await api.getRoleById(id);
  if (sameAssignments(fresh.data.permissions, desired)) return fresh;
  if (!sameAssignments(fresh.data.permissions, baseline))
    throw Object.assign(new Error('Quyền của vai trò đã thay đổi. Hãy tải lại trước khi lưu.'), {
      code: 'ROLE_CHANGED',
    });
  return api.updateRolePermissions(id, [...new Set(desired)], fresh.data.permissions);
}
