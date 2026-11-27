import { createContext, useCallback, useContext, useEffect, useMemo, useState } from 'react';
import { api, onUnauthorized, tokenStore } from '../api/client';

const AuthContext = createContext(null);

export function AuthProvider({ children }) {
  const [user, setUser] = useState(null);
  const [loading, setLoading] = useState(true);
  // True after an explicit sign-out, so the login page does not bounce back to the last visited page.
  const [signedOut, setSignedOut] = useState(false);

  const clear = useCallback(() => {
    tokenStore.set(null);
    setUser(null);
  }, []);

  const refresh = useCallback(async () => {
    if (!tokenStore.get()) { setUser(null); return null; }
    try {
      const me = await api.get('/auth/me');
      setUser(me);
      return me;
    } catch {
      clear();
      return null;
    }
  }, [clear]);

  useEffect(() => {
    onUnauthorized(() => clear());
    refresh().finally(() => setLoading(false));
  }, [refresh, clear]);

  const acceptLogin = useCallback((res) => {
    tokenStore.set(res.token);
    setSignedOut(false);
    setUser(res.user);
  }, []);

  const login = useCallback(async (loginName, password) => {
    const res = await api.post('/auth/login', { login: loginName, password });
    acceptLogin(res);
    return res.user;
  }, [acceptLogin]);

  const logout = useCallback(async () => {
    try { await api.post('/auth/logout'); } catch { /* token may already be invalid */ }
    setSignedOut(true);
    clear();
  }, [clear]);

  /** can('Tasks', 'Add') — Root Admin always passes. */
  const can = useCallback((module, action = 'View') => {
    if (!user) return false;
    if (user.isRootAdmin) return true;
    return (user.permissions?.[module] || []).includes(action);
  }, [user]);

  const hasAny = useCallback((module) => !!user && (user.isRootAdmin || (user.permissions?.[module] || []).length > 0), [user]);

  const value = useMemo(() => ({ user, loading, signedOut, login, logout, refresh, acceptLogin, can, hasAny, setUser }),
    [user, loading, signedOut, login, logout, refresh, acceptLogin, can, hasAny]);
  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export const useAuth = () => useContext(AuthContext);
