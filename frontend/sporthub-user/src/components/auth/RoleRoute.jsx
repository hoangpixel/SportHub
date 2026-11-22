import { Navigate } from 'react-router-dom';
import { getAuthClaims } from '@/services/authz';

export default function RoleRoute({ children, allowedRoles = [] }) {
  const token = localStorage.getItem('accessToken');

  if (!token || token === 'undefined' || token === 'null') {
    return <Navigate to="/login" replace />;
  }

  const { roles } = getAuthClaims();

  const hasRole =
    allowedRoles.length === 0 ||
    allowedRoles.some((role) => roles.includes(role.toUpperCase()));

  if (!hasRole) {
    return <Navigate to="/" replace />;
  }

  return children;
}