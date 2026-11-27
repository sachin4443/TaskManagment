import { useCallback, useEffect, useRef, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { api } from '../api/client';
import { relativeTime } from '../utils/format';

const ICONS = {
  TaskAssigned: 'bi-person-plus text-primary', TaskUpdated: 'bi-arrow-repeat text-info', Comment: 'bi-chat-dots text-secondary',
  DeadlineUpcoming: 'bi-alarm text-warning', Overdue: 'bi-exclamation-octagon text-danger', Account: 'bi-person-badge text-success',
  Info: 'bi-info-circle text-secondary',
};
export const notificationIcon = (t) => ICONS[t] || ICONS.Info;

export default function NotificationBell() {
  const [open, setOpen] = useState(false);
  const [unread, setUnread] = useState(0);
  const [items, setItems] = useState([]);
  const ref = useRef(null);
  const navigate = useNavigate();

  const poll = useCallback(async () => {
    try { setUnread((await api.get('/notifications/unread-count')).unread); } catch { /* ignore */ }
  }, []);

  useEffect(() => {
    poll();
    const t = setInterval(poll, 60000);
    const onFocus = () => poll();
    window.addEventListener('focus', onFocus);
    return () => { clearInterval(t); window.removeEventListener('focus', onFocus); };
  }, [poll]);

  useEffect(() => {
    const h = (e) => { if (ref.current && !ref.current.contains(e.target)) setOpen(false); };
    document.addEventListener('mousedown', h);
    return () => document.removeEventListener('mousedown', h);
  }, []);

  const toggle = async () => {
    const next = !open;
    setOpen(next);
    if (next) {
      try {
        const res = await api.get('/notifications', { pageSize: 8 });
        setItems(res.items);
        setUnread(res.unread);
      } catch { /* ignore */ }
    }
  };

  const openItem = async (n) => {
    setOpen(false);
    if (!n.isRead) {
      try { await api.post(`/notifications/${n.id}/read`); } catch { /* ignore */ }
      setUnread((u) => Math.max(0, u - 1));
    }
    if (n.taskId) navigate(`/tasks/${n.taskId}`);
    else navigate('/notifications');
  };

  const readAll = async () => {
    await api.post('/notifications/read-all');
    setUnread(0);
    setItems((list) => list.map((n) => ({ ...n, isRead: true })));
  };

  return (
    <div className="dropdown" ref={ref}>
      <button className="btn btn-light position-relative" onClick={toggle} aria-label={`Notifications (${unread} unread)`}>
        <i className="bi bi-bell" />
        {unread > 0 && (
          <span className="position-absolute top-0 start-100 translate-middle badge rounded-pill bg-danger">{unread > 99 ? '99+' : unread}</span>
        )}
      </button>
      {open && (
        <div className="dropdown-menu dropdown-menu-end show shadow notification-menu p-0" style={{ right: 0, left: 'auto' }}>
          <div className="d-flex align-items-center justify-content-between px-3 py-2 border-bottom">
            <strong className="small">Notifications</strong>
            {unread > 0 && <button className="btn btn-link btn-sm p-0" onClick={readAll}>Mark all read</button>}
          </div>
          <div className="notification-list">
            {items.length === 0 && <div className="text-center text-secondary small py-4">You're all caught up</div>}
            {items.map((n) => (
              <button key={n.id} className={`dropdown-item notification-item ${n.isRead ? '' : 'unread'}`} onClick={() => openItem(n)}>
                <i className={`bi ${notificationIcon(n.type)} me-2`} />
                <div className="min-w-0">
                  <div className="fw-medium text-truncate">{n.title}</div>
                  <div className="small text-secondary text-wrap">{n.message}</div>
                  <div className="small text-body-tertiary">{relativeTime(n.createdAt)}</div>
                </div>
              </button>
            ))}
          </div>
          <button className="dropdown-item text-center small border-top py-2" onClick={() => { setOpen(false); navigate('/notifications'); }}>View all</button>
        </div>
      )}
    </div>
  );
}
