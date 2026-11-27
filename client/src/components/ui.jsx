import { useEffect } from 'react';
import { priorityColor, statusColor, statusLabel, userStatusColor } from '../utils/format';

export function Spinner({ label = 'Loading…', className = '' }) {
  return (
    <div className={`d-flex align-items-center justify-content-center py-5 text-secondary ${className}`}>
      <div className="spinner-border spinner-border-sm me-2" role="status" aria-hidden="true" />
      <span>{label}</span>
    </div>
  );
}

export function ErrorAlert({ error, onRetry }) {
  if (!error) return null;
  return (
    <div className="alert alert-danger d-flex align-items-center justify-content-between" role="alert">
      <span><i className="bi bi-exclamation-triangle me-2" />{typeof error === 'string' ? error : error.message}</span>
      {onRetry && <button className="btn btn-sm btn-outline-danger" onClick={onRetry}>Retry</button>}
    </div>
  );
}

export function EmptyState({ icon = 'bi-inbox', title = 'Nothing here yet', children }) {
  return (
    <div className="text-center text-secondary py-5">
      <i className={`bi ${icon} fs-1 d-block mb-2 opacity-50`} />
      <div className="fw-semibold">{title}</div>
      {children && <div className="small mt-1">{children}</div>}
    </div>
  );
}

export function PageHeader({ title, subtitle, icon, children }) {
  return (
    <div className="page-header d-flex flex-wrap align-items-center justify-content-between gap-2 mb-4">
      <div>
        <h1 className="h4 mb-0">{icon && <i className={`bi ${icon} me-2 text-primary`} />}{title}</h1>
        {subtitle && <div className="text-secondary small mt-1">{subtitle}</div>}
      </div>
      {children && <div className="d-flex flex-wrap gap-2">{children}</div>}
    </div>
  );
}

export const StatusBadge = ({ status }) => (
  <span className={`badge rounded-pill badge-soft-${statusColor(status)}`}>{statusLabel(status)}</span>
);

export const PriorityBadge = ({ priority }) => (
  <span className={`badge rounded-pill badge-soft-${priorityColor(priority)}`}>
    <i className={`bi bi-flag-fill me-1 ${priority === 'Critical' ? '' : 'opacity-75'}`} />{priority}
  </span>
);

export const UserStatusBadge = ({ status }) => (
  <span className={`badge rounded-pill badge-soft-${userStatusColor(status)}`}>{status}</span>
);

export function ProgressBar({ value = 0, height = 6, showLabel = false }) {
  const color = value >= 100 ? 'bg-success' : value >= 50 ? 'bg-primary' : 'bg-info';
  return (
    <div className="d-flex align-items-center gap-2">
      <div className="progress flex-grow-1" style={{ height }} role="progressbar" aria-valuenow={value} aria-valuemin="0" aria-valuemax="100">
        <div className={`progress-bar ${color}`} style={{ width: `${value}%` }} />
      </div>
      {showLabel && <small className="text-secondary" style={{ minWidth: 34 }}>{value}%</small>}
    </div>
  );
}

export function Avatar({ name = '?', size = 32 }) {
  const initials = name.split(/\s+/).filter(Boolean).slice(0, 2).map((p) => p[0].toUpperCase()).join('');
  let hash = 0;
  for (const c of name) hash = (hash * 31 + c.charCodeAt(0)) % 360;
  return (
    <span className="avatar" title={name}
      style={{ width: size, height: size, fontSize: size * 0.4, background: `hsl(${hash} 65% 92%)`, color: `hsl(${hash} 55% 32%)` }}>
      {initials || '?'}
    </span>
  );
}

export function Modal({ show, title, onClose, children, footer, size = '', static: isStatic = false }) {
  useEffect(() => {
    if (!show) return undefined;
    document.body.classList.add('modal-open');
    const onKey = (e) => { if (e.key === 'Escape' && !isStatic) onClose?.(); };
    window.addEventListener('keydown', onKey);
    return () => { document.body.classList.remove('modal-open'); window.removeEventListener('keydown', onKey); };
  }, [show, onClose, isStatic]);
  if (!show) return null;
  return (
    <>
      <div className="modal fade show d-block" tabIndex="-1" role="dialog" aria-modal="true"
        onMouseDown={(e) => { if (e.target === e.currentTarget && !isStatic) onClose?.(); }}>
        <div className={`modal-dialog modal-dialog-centered modal-dialog-scrollable ${size ? `modal-${size}` : ''} modal-fullscreen-sm-down`}>
          <div className="modal-content">
            <div className="modal-header">
              <h5 className="modal-title">{title}</h5>
              <button type="button" className="btn-close" aria-label="Close" onClick={onClose} />
            </div>
            <div className="modal-body">{children}</div>
            {footer && <div className="modal-footer">{footer}</div>}
          </div>
        </div>
      </div>
      <div className="modal-backdrop fade show" />
    </>
  );
}

export function ConfirmDialog({ show, title = 'Are you sure?', message, confirmText = 'Confirm', variant = 'danger', busy, onConfirm, onClose, children }) {
  return (
    <Modal show={show} title={title} onClose={onClose}
      footer={(
        <>
          <button className="btn btn-light" onClick={onClose} disabled={busy}>Cancel</button>
          <button className={`btn btn-${variant}`} onClick={onConfirm} disabled={busy}>
            {busy && <span className="spinner-border spinner-border-sm me-1" />}{confirmText}
          </button>
        </>
      )}>
      {message && <p className="mb-2">{message}</p>}
      {children}
    </Modal>
  );
}

export function Pagination({ page, pageSize, total, onChange }) {
  const pages = Math.max(1, Math.ceil(total / pageSize));
  if (total === 0) return null;
  const from = (page - 1) * pageSize + 1;
  const to = Math.min(total, page * pageSize);
  const nums = [];
  for (let p = Math.max(1, page - 2); p <= Math.min(pages, page + 2); p++) nums.push(p);
  return (
    <div className="d-flex flex-wrap align-items-center justify-content-between gap-2 mt-3">
      <small className="text-secondary">Showing {from}–{to} of {total}</small>
      <nav aria-label="Pagination">
        <ul className="pagination pagination-sm mb-0">
          <li className={`page-item ${page <= 1 ? 'disabled' : ''}`}>
            <button className="page-link" onClick={() => onChange(page - 1)} aria-label="Previous"><i className="bi bi-chevron-left" /></button>
          </li>
          {nums.map((n) => (
            <li key={n} className={`page-item ${n === page ? 'active' : ''}`}>
              <button className="page-link" onClick={() => onChange(n)}>{n}</button>
            </li>
          ))}
          <li className={`page-item ${page >= pages ? 'disabled' : ''}`}>
            <button className="page-link" onClick={() => onChange(page + 1)} aria-label="Next"><i className="bi bi-chevron-right" /></button>
          </li>
        </ul>
      </nav>
    </div>
  );
}

export function StatCard({ icon, label, value, color = 'primary', hint, onClick }) {
  return (
    <div className={`card stat-card h-100 ${onClick ? 'clickable' : ''}`} onClick={onClick} role={onClick ? 'button' : undefined}>
      <div className="card-body d-flex align-items-center gap-3">
        <div className={`stat-icon bg-${color}-subtle text-${color}`}><i className={`bi ${icon}`} /></div>
        <div className="min-w-0">
          <div className="text-secondary small lh-sm">{label}</div>
          <div className="fs-4 fw-semibold lh-sm">{value}</div>
          {hint && <div className="small text-secondary lh-sm">{hint}</div>}
        </div>
      </div>
    </div>
  );
}

export function SubmitButton({ busy, children, className = 'btn btn-primary', ...props }) {
  return (
    <button type="submit" className={className} disabled={busy || props.disabled} {...props}>
      {busy && <span className="spinner-border spinner-border-sm me-2" aria-hidden="true" />}
      {children}
    </button>
  );
}
