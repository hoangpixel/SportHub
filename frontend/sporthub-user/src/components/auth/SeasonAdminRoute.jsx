import { Navigate } from 'react-router-dom';
import { getAuthClaims } from '@/services/authz';
import { canManageSeasons } from '@/services/season-contract';

export default function SeasonAdminRoute({ children }) {
  const claims = getAuthClaims();
  if (!claims.isAuthenticated) return <Navigate to="/login" replace />;
  if (!canManageSeasons(claims))
    return (
      <div role="alert" className="p-8">
        Bạn không có quyền quản lý mùa. <a href="/">Về trang chủ</a>
      </div>
    );
  return children;
}
