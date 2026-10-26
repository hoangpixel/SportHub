import { jwtDecode } from 'jwt-decode';

/**
 * Extract auth claims (roles, permissions, user info) from JWT token & localStorage
 */
export function getAuthClaims() {
  const token = localStorage.getItem('accessToken');
  if (!token || token === 'undefined' || token === 'null') {
    return {
      roles: [],
      permissions: [],
      userId: null,
      username: '',
      email: '',
      isAuthenticated: false
    };
  }

  let roles = [];
  let permissions = [];
  let userId = null;
  let username = '';
  let email = '';

  try {
    const decoded = jwtDecode(token);

    // 1. User ID
    userId =
      decoded.sub ||
      decoded.nameid ||
      decoded.userId ||
      decoded['http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier'] ||
      null;

    // 2. Username
    username =
      decoded.unique_name ||
      decoded.name ||
      decoded.username ||
      decoded['http://schemas.xmlsoap.org/ws/2005/05/identity/claims/name'] ||
      '';

    // 3. Email
    email =
      decoded.email ||
      decoded['http://schemas.xmlsoap.org/ws/2005/05/identity/claims/emailaddress'] ||
      '';

    // 4. Roles (support single string, array, and .NET ClaimTypes.Role URI)
    const rawRoles =
      decoded.roles ||
      decoded.role ||
      decoded.Roles ||
      decoded['http://schemas.microsoft.com/ws/2008/06/identity/claims/role'] ||
      [];

    const roleList = Array.isArray(rawRoles) ? rawRoles : [rawRoles];
    const roleSet = new Set();
    for (const r of roleList) {
      if (!r) continue;
      const cleanRole = String(r).trim().toUpperCase();
      roleSet.add(cleanRole);
      if (cleanRole.startsWith('ROLE_')) {
        roleSet.add(cleanRole.replace(/^ROLE_/, ''));
      } else {
        roleSet.add(`ROLE_${cleanRole}`);
      }
    }
    roles = Array.from(roleSet);

    // 5. Permissions
    const rawPerms =
      decoded.permissions ||
      decoded.permission ||
      decoded.Permissions ||
      [];
    const permList = Array.isArray(rawPerms) ? rawPerms : [rawPerms];
    permissions = permList.filter(Boolean).map((p) => String(p).trim().toUpperCase());
  } catch (error) {
    console.error('Lỗi giải mã token:', error);
  }

  // Fallback / merge with stored user object if needed
  try {
    const storedUserStr = localStorage.getItem('user');
    if (storedUserStr) {
      const storedUser = JSON.parse(storedUserStr);
      if (storedUser.roles && Array.isArray(storedUser.roles)) {
        storedUser.roles.forEach((r) => {
          const cleanRole = String(r).trim().toUpperCase();
          if (!roles.includes(cleanRole)) roles.push(cleanRole);
          const roleWithPrefix = cleanRole.startsWith('ROLE_') ? cleanRole : `ROLE_${cleanRole}`;
          const roleWithoutPrefix = cleanRole.replace(/^ROLE_/, '');
          if (!roles.includes(roleWithPrefix)) roles.push(roleWithPrefix);
          if (!roles.includes(roleWithoutPrefix)) roles.push(roleWithoutPrefix);
        });
      }
      if (storedUser.permissions && Array.isArray(storedUser.permissions)) {
        storedUser.permissions.forEach((p) => {
          const cleanP = String(p).trim().toUpperCase();
          if (!permissions.includes(cleanP)) permissions.push(cleanP);
        });
      }
      if (!username && (storedUser.username || storedUser.fullName)) {
        username = storedUser.username || storedUser.fullName;
      }
      if (!email && storedUser.email) {
        email = storedUser.email;
      }
      if (!userId && (storedUser.userId || storedUser.id)) {
        userId = storedUser.userId || storedUser.id;
      }
    }
  } catch {
    // Ignore JSON parse errors
  }

  return {
    roles,
    permissions,
    userId,
    username,
    email,
    isAuthenticated: true
  };
}

/**
 * Check if current user is logged in
 */
export function isAuthenticated() {
  const token = localStorage.getItem('accessToken');
  return Boolean(token && token !== 'undefined' && token !== 'null');
}

/**
 * Check if current user has any of the specified roles
 */
export function hasRole(allowedRoles = []) {
  if (!allowedRoles || allowedRoles.length === 0) return true;
  const { roles } = getAuthClaims();
  return allowedRoles.some((r) => roles.includes(r.toUpperCase()));
}

/**
 * Check if current user has permission(s)
 */
export function hasPermission(requiredPermissions = [], requireAll = false) {
  if (!requiredPermissions || requiredPermissions.length === 0) return true;
  const { permissions } = getAuthClaims();
  const perms = Array.isArray(requiredPermissions) ? requiredPermissions : [requiredPermissions];
  if (requireAll) {
    return perms.every((p) => permissions.includes(p.toUpperCase()));
  }
  return perms.some((p) => permissions.includes(p.toUpperCase()));
}

/**
 * Get current user object from localStorage
 */
export function getCurrentUser() {
  try {
    const userStr = localStorage.getItem('user');
    return userStr ? JSON.parse(userStr) : null;
  } catch {
    return null;
  }
}
