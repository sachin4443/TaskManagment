import { useEffect, useRef, useState } from 'react';
import { Link, NavLink, Outlet, useLocation, useNavigate } from 'react-router-dom';
import { useAuth } from '../context/AuthContext';
import { useSite } from '../context/SiteContext';
import { Avatar } from './ui';
import NotificationBell from './NotificationBell';

export function Brand({ light = false }) {
  const { site, logoUrl } = useSite();
  return (
    <span className="brand d-inline-flex align-items-center gap-2">
      {logoUrl
        ? <img src={logoUrl} alt="" className="brand-logo" />
        : <span className="brand-mark"><i className="bi bi-check2-square" /></span>}
      <span className={`fw-semibold text-truncate ${light ? 'text-white' : ''}`}>{site.appName}</span>
    </span>
  );
}

function useOutsideClick(ref, onOutside) {
  useEffect(() => {
    const h = (e) => { if (ref.current && !ref.current.contains(e.target)) onOutside(); };
    document.addEventListener('mousedown', h);
    return () => document.removeEventListener('mousedown', h);
  }, [ref, onOutside]);
}

export default function Layout() {
  const { user, logout, can, hasAny } = useAuth();
  const { site } = useSite();
  const [open, setOpen] = useState(false);
  const [menu, setMenu] = useState(false);
  const menuRef = useRef(null);
  const location = useLocation();
  const navigate = useNavigate();
  useOutsideClick(menuRef, () => setMenu(false));
  useEffect(() => { setOpen(false); setMenu(false); }, [location.pathname]);

  const sections = [
    {
      title: 'Workspace',
      items: [
        { to: '/', icon: 'bi-speedometer2', label: 'Dashboard', end: true },
        { to: '/my-tasks', icon: 'bi-person-check', label: 'My Tasks' },
        { to: '/tasks', icon: 'bi-list-task', label: 'Tasks' },
        { to: '/teams', icon: 'bi-people', label: 'Teams', show: can('Teams', 'View') || user?.isTeamLead || !!user?.teamId },
      ],
    },
    {
      title: 'Administration',
      items: [
        { to: '/users', icon: 'bi-person-gear', label: 'Users', show: can('Users', 'View') },
        { to: '/roles', icon: 'bi-shield-lock', label: 'Roles & Permissions', show: can('Roles', 'View') },
        { to: '/audit-logs', icon: 'bi-journal-text', label: 'Audit Logs', show: can('AuditLogs', 'View') },
      ],
    },
    {
      title: 'Settings',
      items: [
        { to: '/settings/email', icon: 'bi-envelope-at', label: 'Email Settings', show: hasAny('EmailSettings') },
        { to: '/settings/site', icon: 'bi-palette', label: 'Site Settings', show: hasAny('SiteSettings') },
      ],
    },
  ];

  const onLogout = async () => {
    await logout();
    navigate('/login', { replace: true });
  };

  return (
    <div className="app-shell">
      <aside className={`sidebar ${open ? 'open' : ''}`} aria-label="Main navigation">
        <div className="sidebar-header">
          <Link to="/" className="text-decoration-none text-reset"><Brand /></Link>
          <button className="btn btn-sm btn-light d-lg-none" onClick={() => setOpen(false)} aria-label="Close menu"><i className="bi bi-x-lg" /></button>
        </div>
        <nav className="sidebar-nav">
          {sections.map((s) => {
            const items = s.items.filter((i) => i.show !== false);
            if (!items.length) return null;
            return (
              <div key={s.title} className="mb-3">
                <div className="sidebar-section">{s.title}</div>
                {items.map((i) => (
                  <NavLink key={i.to} to={i.to} end={i.end} className="sidebar-link">
                    <i className={`bi ${i.icon}`} /><span>{i.label}</span>
                  </NavLink>
                ))}
              </div>
            );
          })}
        </nav>
        <div className="sidebar-footer small text-secondary">
          <i className="bi bi-person-badge me-1" />{user?.roleName}
        </div>
      </aside>
      {open && <div className="sidebar-backdrop d-lg-none" onClick={() => setOpen(false)} />}

      <div className="main">
        <header className="topbar">
          <button className="btn btn-light d-lg-none me-2" onClick={() => setOpen(true)} aria-label="Open menu"><i className="bi bi-list" /></button>
          <div className="d-lg-none"><Brand /></div>
          <div className="ms-auto d-flex align-items-center gap-2">
            {can('Tasks', 'Add') && (
              <Link to="/tasks/new" className="btn btn-primary btn-sm d-none d-sm-inline-flex align-items-center">
                <i className="bi bi-plus-lg me-1" />New task
              </Link>
            )}
            <NotificationBell />
            <div className="dropdown" ref={menuRef}>
              <button className="btn btn-light d-flex align-items-center gap-2 px-2" onClick={() => setMenu((m) => !m)} aria-expanded={menu}>
                <Avatar name={user?.name} size={30} />
                <span className="d-none d-md-inline text-truncate" style={{ maxWidth: 140 }}>{user?.name}</span>
                <i className="bi bi-chevron-down small" />
              </button>
              {menu && (
                <div className="dropdown-menu dropdown-menu-end show shadow-sm" style={{ right: 0, left: 'auto' }}>
                  <div className="px-3 py-2 small">
                    <div className="fw-semibold">{user?.name}</div>
                    <div className="text-secondary">{user?.email}</div>
                  </div>
                  <div className="dropdown-divider" />
                  <Link className="dropdown-item" to="/profile"><i className="bi bi-person me-2" />My profile</Link>
                  <Link className="dropdown-item" to="/notifications"><i className="bi bi-bell me-2" />Notifications</Link>
                  <div className="dropdown-divider" />
                  <button className="dropdown-item text-danger" onClick={onLogout}><i className="bi bi-box-arrow-right me-2" />Sign out</button>
                </div>
              )}
            </div>
          </div>
        </header>
        <main className="content">
          <Outlet />
        </main>
        <footer className="app-footer">
          {site.footerText || `© ${new Date().getFullYear()} ${site.appName}`}
        </footer>
      </div>
    </div>
  );
}
