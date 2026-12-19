import { jwtDecode } from 'jwt-decode';

const anonymous = () => ({
  roles: [],
  permissions: [],
  userId: null,
  username: '',
  email: '',
  isAuthenticated: false,
});

// UI hints only; the API checks current account/permissions on every request.
export function getAuthClaims() {
  const token = localStorage.getItem('accessToken');
  if (!token || token === 'undefined' || token === 'null') return anonymous();
  try {
    const decoded = jwtDecode(token);
    const now = Date.now() / 1000;
    if (
      typeof decoded.exp !== 'number' ||
      !Number.isFinite(decoded.exp) ||
      decoded.exp <= now ||
      (decoded.nbf != null && (typeof decoded.nbf !== 'number' || decoded.nbf > now))
    )
      return anonymous();
    const asList = (value) => (Array.isArray(value) ? value : [value]).filter(Boolean).map(String);
    const rawRoles =
      decoded.roles ||
      decoded.role ||
      decoded.Roles ||
      decoded['http://schemas.microsoft.com/ws/2008/06/identity/claims/role'] ||
      [];
    const roles = new Set();
    for (const role of asList(rawRoles)) {
      const clean = role
        .trim()
        .toUpperCase()
        .replace(/^ROLE_/, '');
      roles.add(clean);
      roles.add(`ROLE_${clean}`);
    }
    return {
      roles: [...roles],
      permissions: asList(decoded.permissions || decoded.permission || decoded.Permissions || []).map((p) =>
        p.trim().toUpperCase()
      ),
      userId:
        decoded.sub ||
        decoded.nameid ||
        decoded.userId ||
        decoded['http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier'] ||
        null,
      username:
        decoded.unique_name ||
        decoded.name ||
        decoded.username ||
        decoded['http://schemas.xmlsoap.org/ws/2005/05/identity/claims/name'] ||
        '',
      email:
        decoded.email || decoded['http://schemas.xmlsoap.org/ws/2005/05/identity/claims/emailaddress'] || '',
      isAuthenticated: true,
    };
  } catch {
    return anonymous();
  }
}

export function isAuthenticated() {
  return getAuthClaims().isAuthenticated;
}

export function hasRole(allowedRoles = []) {
  if (!allowedRoles || allowedRoles.length === 0) return true;
  const { roles } = getAuthClaims();
  return allowedRoles.some((r) => roles.includes(r.toUpperCase()));
}

export function hasPermission(requiredPermissions = [], requireAll = false) {
  if (!requiredPermissions || requiredPermissions.length === 0) return true;
  const { permissions } = getAuthClaims();
  const required = Array.isArray(requiredPermissions) ? requiredPermissions : [requiredPermissions];
  return requireAll
    ? required.every((p) => permissions.includes(p.toUpperCase()))
    : required.some((p) => permissions.includes(p.toUpperCase()));
}

export function getCurrentUser() {
  try {
    const user = localStorage.getItem('user');
    return user ? JSON.parse(user) : null;
  } catch {
    return null;
  }
}
