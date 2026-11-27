export const STATUSES = ['New', 'Assigned', 'InProgress', 'OnHold', 'InReview', 'Completed', 'Cancelled'];
export const PRIORITIES = ['Low', 'Medium', 'High', 'Critical'];

export const statusLabel = (s) => ({ InProgress: 'In Progress', OnHold: 'On Hold', InReview: 'In Review' }[s] || s);

export const statusColor = (s) => ({
  New: 'secondary', Assigned: 'info', InProgress: 'primary', OnHold: 'warning',
  InReview: 'purple', Completed: 'success', Cancelled: 'dark',
}[s] || 'secondary');

export const priorityColor = (p) => ({ Low: 'secondary', Medium: 'info', High: 'warning', Critical: 'danger' }[p] || 'secondary');

export const userStatusColor = (s) => ({ Pending: 'warning', Active: 'success', Rejected: 'danger', Inactive: 'secondary' }[s] || 'secondary');

export function formatDate(value, withTime = true) {
  if (!value) return '—';
  const d = new Date(value);
  if (Number.isNaN(d.getTime())) return '—';
  return d.toLocaleString(undefined, withTime
    ? { day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit' }
    : { day: '2-digit', month: 'short', year: 'numeric' });
}

export function relativeTime(value) {
  if (!value) return '';
  const diff = (Date.now() - new Date(value).getTime()) / 1000;
  const abs = Math.abs(diff);
  const fmt = new Intl.RelativeTimeFormat(undefined, { numeric: 'auto' });
  const units = [['year', 31536000], ['month', 2592000], ['week', 604800], ['day', 86400], ['hour', 3600], ['minute', 60]];
  for (const [unit, secs] of units) {
    if (abs >= secs) return fmt.format(-Math.round(diff / secs), unit);
  }
  return 'just now';
}

/** Describes time left until a due date: e.g. "in 3 days", "2 hours overdue". */
export function dueLabel(due, closed) {
  if (!due) return '';
  if (closed) return '';
  const ms = new Date(due).getTime() - Date.now();
  const hours = Math.round(Math.abs(ms) / 3600000);
  const text = hours >= 48 ? `${Math.round(hours / 24)} days` : `${hours} hour${hours === 1 ? '' : 's'}`;
  return ms < 0 ? `${text} overdue` : `due in ${text}`;
}

export function formatBytes(bytes) {
  if (!bytes && bytes !== 0) return '';
  const units = ['B', 'KB', 'MB', 'GB'];
  let i = 0;
  let n = bytes;
  while (n >= 1024 && i < units.length - 1) { n /= 1024; i++; }
  return `${n.toFixed(i === 0 ? 0 : 1)} ${units[i]}`;
}

/** Converts an ISO string to the value format of <input type="datetime-local">. */
export function toLocalInput(iso) {
  if (!iso) return '';
  const d = new Date(iso);
  const pad = (n) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

/** Converts a datetime-local value (local time) to an ISO UTC string. */
export function fromLocalInput(value) {
  if (!value) return null;
  const d = new Date(value);
  return Number.isNaN(d.getTime()) ? null : d.toISOString();
}

export function fileIcon(name = '', type = '') {
  const ext = name.split('.').pop().toLowerCase();
  if (type.startsWith('image/')) return 'bi-file-earmark-image';
  if (ext === 'pdf') return 'bi-file-earmark-pdf';
  if (['doc', 'docx', 'odt', 'rtf'].includes(ext)) return 'bi-file-earmark-word';
  if (['xls', 'xlsx', 'csv', 'ods'].includes(ext)) return 'bi-file-earmark-excel';
  if (['ppt', 'pptx', 'odp'].includes(ext)) return 'bi-file-earmark-ppt';
  if (['zip', 'rar', '7z', 'tar', 'gz'].includes(ext)) return 'bi-file-earmark-zip';
  if (['mp4', 'mov', 'avi', 'mkv', 'webm'].includes(ext)) return 'bi-file-earmark-play';
  if (['mp3', 'wav', 'ogg', 'm4a'].includes(ext)) return 'bi-file-earmark-music';
  if (['txt', 'md', 'log', 'json', 'xml'].includes(ext)) return 'bi-file-earmark-text';
  return 'bi-file-earmark';
}

/** Client-side password policy mirror of the server rules. */
export function passwordProblems(pw = '') {
  const p = [];
  if (pw.length < 8) p.push('at least 8 characters');
  if (!/[A-Z]/.test(pw)) p.push('an uppercase letter');
  if (!/[a-z]/.test(pw)) p.push('a lowercase letter');
  if (!/[0-9]/.test(pw)) p.push('a digit');
  return p;
}
