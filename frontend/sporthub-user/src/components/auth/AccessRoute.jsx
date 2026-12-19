import { Navigate } from 'react-router-dom';
import { getAuthClaims } from '@/services/authz';

export default function AccessRoute({
  children,
  allowedRoles = [],
  allowedPermissions = [],
  requireAllPermissions = false,
}) {
  const token = localStorage.getItem('accessToken');

  if (!token || token === 'undefined' || token === 'null') {
    return <Navigate to="/login" replace />;
  }

  const { roles, permissions } = getAuthClaims();

  const hasRequiredRole = allowedRoles.length === 0 || allowedRoles.some((role) => roles.includes(role));

  const hasRequiredPermission =
    allowedPermissions.length === 0 ||
    (requireAllPermissions
      ? allowedPermissions.every((permission) => permissions.includes(permission))
      : allowedPermissions.some((permission) => permissions.includes(permission)));

  if (!hasRequiredRole || !hasRequiredPermission) {
    return <Navigate to="/" replace />;
  }

  return children;
}
