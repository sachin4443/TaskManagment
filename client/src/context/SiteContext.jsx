import { createContext, useCallback, useContext, useEffect, useMemo, useState } from 'react';
import { api } from '../api/client';

const SiteContext = createContext(null);

const DEFAULTS = { appName: 'ToDo Report', footerText: '', hasLogo: false, hasFavicon: false, allowSelfRegistration: true };

export function SiteProvider({ children }) {
  const [site, setSite] = useState(DEFAULTS);
  const [version, setVersion] = useState(Date.now());

  const reload = useCallback(async () => {
    try {
      const s = await api.get('/settings/site');
      setSite({ ...DEFAULTS, ...s });
      setVersion(Date.now());
    } catch { /* keep defaults */ }
  }, []);

  useEffect(() => { reload(); }, [reload]);

  useEffect(() => {
    document.title = site.appName || DEFAULTS.appName;
    const link = document.getElementById('app-favicon');
    if (link) link.href = site.hasFavicon ? `/api/settings/site/favicon?v=${version}` : '/favicon.svg';
  }, [site, version]);

  const logoUrl = site.hasLogo ? `/api/settings/site/logo?v=${version}` : null;
  const value = useMemo(() => ({ site, logoUrl, reload }), [site, logoUrl, reload]);
  return <SiteContext.Provider value={value}>{children}</SiteContext.Provider>;
}

export const useSite = () => useContext(SiteContext);
