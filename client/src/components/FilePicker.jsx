import { useRef, useState } from 'react';
import { fileIcon, formatBytes } from '../utils/format';

const BLOCKED = ['exe', 'dll', 'bat', 'cmd', 'com', 'msi', 'scr', 'sh', 'ps1', 'vbs', 'js', 'jar', 'html', 'htm', 'svg', 'php', 'py'];
export const MAX_FILE_MB = 25;

/** Drag & drop / click file selector with client-side checks (the server re-validates). */
export default function FilePicker({ files, onChange, maxFiles = 10, accept }) {
  const input = useRef(null);
  const [drag, setDrag] = useState(false);
  const [error, setError] = useState('');

  const add = (list) => {
    setError('');
    const next = [...files];
    for (const f of list) {
      const ext = f.name.split('.').pop().toLowerCase();
      if (BLOCKED.includes(ext)) { setError(`"${f.name}": .${ext} files are not allowed.`); continue; }
      if (f.size > MAX_FILE_MB * 1024 * 1024) { setError(`"${f.name}" is larger than ${MAX_FILE_MB} MB.`); continue; }
      if (next.length >= maxFiles) { setError(`At most ${maxFiles} files.`); break; }
      next.push(f);
    }
    onChange(next);
  };

  return (
    <div>
      <div className={`dropzone ${drag ? 'dragging' : ''}`} role="button" tabIndex={0}
        onClick={() => input.current?.click()}
        onKeyDown={(e) => { if (e.key === 'Enter' || e.key === ' ') input.current?.click(); }}
        onDragOver={(e) => { e.preventDefault(); setDrag(true); }}
        onDragLeave={() => setDrag(false)}
        onDrop={(e) => { e.preventDefault(); setDrag(false); add(e.dataTransfer.files); }}>
        <i className="bi bi-cloud-arrow-up fs-4 text-primary" />
        <div className="small">Drop files here or <span className="text-primary">browse</span></div>
        <div className="small text-secondary">Documents, images, spreadsheets, archives, media… up to {MAX_FILE_MB} MB each</div>
        <input ref={input} type="file" multiple hidden accept={accept}
          onChange={(e) => { add(e.target.files); e.target.value = ''; }} />
      </div>
      {error && <div className="text-danger small mt-1">{error}</div>}
      {files.length > 0 && (
        <ul className="list-unstyled mt-2 mb-0">
          {files.map((f, i) => (
            <li key={`${f.name}-${i}`} className="d-flex align-items-center gap-2 small py-1">
              <i className={`bi ${fileIcon(f.name, f.type)} text-secondary`} />
              <span className="text-truncate">{f.name}</span>
              <span className="text-secondary">{formatBytes(f.size)}</span>
              <button type="button" className="btn btn-link btn-sm text-danger p-0 ms-auto" aria-label={`Remove ${f.name}`}
                onClick={() => onChange(files.filter((_, j) => j !== i))}><i className="bi bi-x-lg" /></button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
