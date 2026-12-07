import { createContext, useContext, useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import api from '@/config/axiosClient';
import { getAuthClaims } from '@/services/authz';

const Context = createContext(null);
function isOwner() {
  const roles = (getAuthClaims().roles || []).map((role) => role.replace(/^ROLE_/, ''));
  return roles.includes('OWNER') && !roles.includes('ADMIN');
}
export function useOwnerOperations() {
  const state = useContext(Context);
  return isOwner() ? state || { allowed: false, loading: true } : { allowed: true, loading: false };
}
export function OwnerOperationsProvider({ children }) {
  const owner = isOwner();
  const [state, setState] = useState({ allowed: false, loading: true });
  useEffect(() => {
    if (!owner) return;
    let active = true;
    let version = 0;
    let expiry;
    const refresh = async () => {
      const current = ++version;
      try {
        const { data } = await api.get('/owner/entitlement');
        if (!active || current !== version) return;
        clearTimeout(expiry);
        const remaining = Date.parse(data.validUntil) - Date.now();
        const allowed = data.allowed === true && remaining > 0;
        setState({ ...data, allowed, loading: false });
        if (allowed)
          expiry = setTimeout(
            () => {
              if (Date.parse(data.validUntil) <= Date.now())
                setState({
                  allowed: false,
                  loading: false,
                  reason: 'Kỳ phí hoặc hợp đồng đã hết hiệu lực. Vui lòng kiểm tra mục Hợp đồng.',
                });
              refresh();
            },
            Math.min(remaining, 2147483647)
          );
      } catch {
        if (active && current === version)
          setState({
            allowed: false,
            loading: false,
            reason: 'Không kiểm tra được quyền vận hành. Vui lòng tải lại trang để thử lại.',
          });
      }
    };
    refresh();
    const timer = setInterval(refresh, 30000);
    window.addEventListener('focus', refresh);
    window.addEventListener('owner-entitlement-changed', refresh);
    return () => {
      active = false;
      clearInterval(timer);
      clearTimeout(expiry);
      window.removeEventListener('focus', refresh);
      window.removeEventListener('owner-entitlement-changed', refresh);
    };
  }, [owner]);
  return (
    <Context.Provider value={state}>
      {owner && !state.allowed && (
        <div role="status" className="mb-4 rounded-xl border border-warning/40 bg-warning/20 p-3 text-sm">
          {state.loading
            ? 'Đang kiểm tra quyền vận hành…'
            : state.reason || 'Chưa có kỳ phí đã đối soát còn hiệu lực.'}
          {!state.loading && (
            <Link to="/admin/contracts" className="ml-2 font-semibold underline">
              Xem hợp đồng
            </Link>
          )}
        </div>
      )}
      {children}
    </Context.Provider>
  );
}
