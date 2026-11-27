import { Navigate, useLocation } from 'react-router-dom';
import { useAuth } from '../context/AuthContext';
import { Spinner, EmptyState } from './ui';

export function RequireAuth({ children }) {
  const { user, loading, signedOut } = useAuth();
  const location = useLocation();
  if (loading) return <Spinner label="Loading your workspace…" className="min-vh-100" />;
  if (!user) return <Navigate to="/login" replace state={signedOut ? undefined : { from: location }} />;
  return children;
}

/** Shows a friendly message instead of the page when the user lacks the right. */
export function RequirePermission({ module, action = 'View', any = false, children }) {
  const { can, hasAny } = useAuth();
  const ok = any ? hasAny(module) : can(module, action);
  if (!ok) {
    return (
      <div className="card"><div className="card-body">
        <EmptyState icon="bi-shield-lock" title="Access denied">You don't have permission to view this page.</EmptyState>
      </div></div>
    );
  }
  return children;
}
