import { useEffect, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { api } from '../api/client';
import { useAuth } from '../context/AuthContext';
import { useToast } from '../context/ToastContext';
import { useAsync } from '../components/hooks';
import FilePicker from '../components/FilePicker';
import { Avatar, ConfirmDialog, ErrorAlert, Modal, PriorityBadge, ProgressBar, Spinner, StatusBadge, SubmitButton } from '../components/ui';
import { dueLabel, fileIcon, formatBytes, formatDate, relativeTime, statusLabel } from '../utils/format';

function AttachmentLink({ taskId, a, onDeleted }) {
  const toast = useToast();
  const [confirm, setConfirm] = useState(false);
  const [busy, setBusy] = useState(false);
  const download = () => api.download(`/tasks/${taskId}/attachments/${a.id}`, null, a.fileName).catch((e) => toast.error(e.message));
  const preview = async () => {
    try {
      const url = await api.blobUrl(`/tasks/${taskId}/attachments/${a.id}`, { inline: true });
      window.open(url, '_blank', 'noopener');
      setTimeout(() => URL.revokeObjectURL(url), 60000);
    } catch (e) { toast.error(e.message); }
  };
  const remove = async () => {
    setBusy(true);
    try { await api.del(`/tasks/${taskId}/attachments/${a.id}`); toast.success('Attachment removed.'); onDeleted(); }
    catch (e) { toast.error(e.message); }
    finally { setBusy(false); setConfirm(false); }
  };
  const previewable = a.contentType.startsWith('image/') || a.contentType === 'application/pdf';
  return (
    <div className="attachment d-flex align-items-center gap-2">
      <i className={`bi ${fileIcon(a.fileName, a.contentType)} fs-5 text-primary`} />
      <div className="min-w-0 flex-grow-1">
        <button type="button" className="btn btn-link p-0 text-start text-truncate d-block mw-100" onClick={download} title={`Download ${a.fileName}`}>{a.fileName}</button>
        <div className="small text-secondary">{formatBytes(a.size)} · {a.uploadedByName} · {relativeTime(a.uploadedAt)}</div>
      </div>
      {previewable && <button type="button" className="btn btn-sm btn-light" onClick={preview} title="Preview" aria-label={`Preview ${a.fileName}`}><i className="bi bi-eye" /></button>}
      <button type="button" className="btn btn-sm btn-light" onClick={download} title="Download" aria-label={`Download ${a.fileName}`}><i className="bi bi-download" /></button>
      {a.canDelete && <button type="button" className="btn btn-sm btn-light text-danger" onClick={() => setConfirm(true)} title="Delete" aria-label={`Delete ${a.fileName}`}><i className="bi bi-trash" /></button>}
      <ConfirmDialog show={confirm} title="Delete attachment" message={`Delete "${a.fileName}"? This cannot be undone.`} confirmText="Delete" busy={busy} onConfirm={remove} onClose={() => setConfirm(false)} />
    </div>
  );
}

function CommentForm({ task, onPosted }) {
  const toast = useToast();
  const { user } = useAuth();
  const isAssignee = task.assigneeId === user.id;
  const [body, setBody] = useState('');
  const [workUpdate, setWorkUpdate] = useState(isAssignee);
  const [progress, setProgress] = useState(task.progress);
  const [files, setFiles] = useState([]);
  const [busy, setBusy] = useState(false);
  useEffect(() => setProgress(task.progress), [task.progress]);

  const submit = async (e) => {
    e.preventDefault();
    if (!body.trim() && files.length === 0) return;
    const fd = new FormData();
    fd.append('body', body);
    fd.append('isWorkUpdate', String(workUpdate));
    if (workUpdate && task.access.canChangeStatus) fd.append('progress', String(progress));
    files.forEach((f) => fd.append('files', f));
    setBusy(true);
    try {
      const updated = await api.post(`/tasks/${task.id}/comments`, fd);
      setBody('');
      setFiles([]);
      toast.success(workUpdate ? 'Work update submitted.' : 'Comment posted.');
      onPosted(updated);
    } catch (err) {
      toast.error(err.message);
    } finally {
      setBusy(false);
    }
  };

  return (
    <form onSubmit={submit} className="card">
      <div className="card-body">
        <div className="d-flex gap-3 mb-2">
          <div className="form-check">
            <input className="form-check-input" type="radio" id="c-type-c" checked={!workUpdate} onChange={() => setWorkUpdate(false)} />
            <label className="form-check-label" htmlFor="c-type-c">Comment</label>
          </div>
          <div className="form-check">
            <input className="form-check-input" type="radio" id="c-type-w" checked={workUpdate} onChange={() => setWorkUpdate(true)} />
            <label className="form-check-label" htmlFor="c-type-w">Work update</label>
          </div>
        </div>
        <label className="visually-hidden" htmlFor="c-body">Message</label>
        <textarea id="c-body" className="form-control mb-2" rows={3} value={body} onChange={(e) => setBody(e.target.value)} maxLength={10000}
          placeholder={workUpdate ? 'What did you work on? Any blockers?' : 'Write a comment…'} />
        {workUpdate && task.access.canChangeStatus && (
          <div className="mb-2">
            <label className="form-label small mb-0" htmlFor="c-progress">Progress: <strong>{progress}%</strong></label>
            <input id="c-progress" type="range" className="form-range" min={0} max={100} step={5} value={progress} onChange={(e) => setProgress(Number(e.target.value))} />
          </div>
        )}
        <FilePicker files={files} onChange={setFiles} />
      </div>
      <div className="card-footer bg-white text-end">
        <SubmitButton busy={busy} disabled={!body.trim() && files.length === 0}>
          <i className="bi bi-send me-1" />{workUpdate ? 'Submit update' : 'Post comment'}
        </SubmitButton>
      </div>
    </form>
  );
}

function StatusModal({ task, show, onClose, onSaved }) {
  const toast = useToast();
  const [status, setStatus] = useState(task.status);
  const [progress, setProgress] = useState(task.progress);
  const [note, setNote] = useState('');
  const [busy, setBusy] = useState(false);
  useEffect(() => { if (show) { setStatus(task.status); setProgress(task.progress); setNote(''); } }, [show, task]);
  const save = async () => {
    setBusy(true);
    try {
      const t = await api.post(`/tasks/${task.id}/status`, { status, progress, note: note || null });
      toast.success('Task updated.');
      onSaved(t);
      onClose();
    } catch (e) { toast.error(e.message); } finally { setBusy(false); }
  };
  return (
    <Modal show={show} title="Update status & progress" onClose={onClose}
      footer={<><button className="btn btn-light" onClick={onClose}>Cancel</button><button className="btn btn-primary" onClick={save} disabled={busy}>{busy && <span className="spinner-border spinner-border-sm me-1" />}Save</button></>}>
      <label className="form-label" htmlFor="m-status">Status</label>
      <div className="d-flex flex-wrap gap-2 mb-3" id="m-status">
        {task.access.allowedStatuses.map((s) => (
          <button key={s} type="button" className={`btn btn-sm ${status === s ? 'btn-primary' : 'btn-outline-secondary'}`} onClick={() => setStatus(s)}>{statusLabel(s)}</button>
        ))}
      </div>
      <label className="form-label" htmlFor="m-progress">Progress: <strong>{status === 'Completed' ? 100 : progress}%</strong></label>
      <input id="m-progress" type="range" className="form-range mb-3" min={0} max={100} step={5} disabled={status === 'Completed'}
        value={status === 'Completed' ? 100 : progress} onChange={(e) => setProgress(Number(e.target.value))} />
      <label className="form-label" htmlFor="m-note">Note <span className="text-secondary">(optional, posted as a work update)</span></label>
      <textarea id="m-note" className="form-control" rows={3} value={note} onChange={(e) => setNote(e.target.value)} maxLength={4000} />
    </Modal>
  );
}

function AssignModal({ task, show, onClose, onSaved }) {
  const toast = useToast();
  const [users, setUsers] = useState([]);
  const [assigneeId, setAssigneeId] = useState(task.assigneeId ?? '');
  const [note, setNote] = useState('');
  const [busy, setBusy] = useState(false);
  useEffect(() => {
    if (!show) return;
    setAssigneeId(task.assigneeId ?? '');
    setNote('');
    api.get('/lookups/users').then(setUsers).catch(() => {});
  }, [show, task]);
  const save = async () => {
    setBusy(true);
    try {
      const t = await api.post(`/tasks/${task.id}/assign`, { assigneeId: assigneeId ? Number(assigneeId) : null, note: note || null });
      toast.success(assigneeId ? 'Task assigned.' : 'Task unassigned.');
      onSaved(t);
      onClose();
    } catch (e) { toast.error(e.message); } finally { setBusy(false); }
  };
  return (
    <Modal show={show} title={task.assigneeId ? 'Reassign task' : 'Assign task'} onClose={onClose}
      footer={<><button className="btn btn-light" onClick={onClose}>Cancel</button><button className="btn btn-primary" onClick={save} disabled={busy}>{busy && <span className="spinner-border spinner-border-sm me-1" />}Save</button></>}>
      <label className="form-label" htmlFor="a-user">Assignee</label>
      <select id="a-user" className="form-select mb-3" value={assigneeId} onChange={(e) => setAssigneeId(e.target.value)}>
        <option value="">— Unassigned —</option>
        {users.map((u) => <option key={u.id} value={u.id}>{u.name} ({u.userName}){u.teamName ? ` · ${u.teamName}` : ''}</option>)}
      </select>
      <label className="form-label" htmlFor="a-note">Note <span className="text-secondary">(optional)</span></label>
      <textarea id="a-note" className="form-control" rows={2} value={note} onChange={(e) => setNote(e.target.value)} />
    </Modal>
  );
}

export default function TaskDetailPage() {
  const { id } = useParams();
  const navigate = useNavigate();
  const toast = useToast();
  const { data: task, loading, error, reload, setData } = useAsync(() => api.get(`/tasks/${id}`), [id]);
  const [statusOpen, setStatusOpen] = useState(false);
  const [assignOpen, setAssignOpen] = useState(false);
  const [confirm, setConfirm] = useState(null);
  const [busy, setBusy] = useState(false);
  const [tab, setTab] = useState('activity');

  if (loading && !task) return <Spinner />;
  if (error && !task) return <ErrorAlert error={error} onRetry={reload} />;
  if (!task) return null;

  const a = task.access;
  const closed = ['Completed', 'Cancelled'].includes(task.status);

  const runConfirm = async () => {
    setBusy(true);
    try {
      if (confirm === 'archive') { await api.post(`/tasks/${id}/archive`); toast.success('Task archived.'); reload(); }
      if (confirm === 'restore') { await api.post(`/tasks/${id}/restore`); toast.success('Task restored.'); reload(); }
      if (confirm === 'delete') { await api.del(`/tasks/${id}`); toast.success('Task deleted.'); navigate('/tasks?archived=true'); }
    } catch (e) { toast.error(e.message); } finally { setBusy(false); setConfirm(null); }
  };

  return (
    <>
      <div className="mb-3"><Link to="/tasks" className="small text-decoration-none"><i className="bi bi-arrow-left me-1" />All tasks</Link></div>
      {task.isArchived && <div className="alert alert-secondary py-2"><i className="bi bi-archive me-2" />This task is archived and read-only.</div>}
      <div className="d-flex flex-wrap justify-content-between align-items-start gap-2 mb-3">
        <div className="min-w-0">
          <div className="text-secondary small">Task #{task.id}</div>
          <h1 className="h4 mb-2 text-break">{task.title}</h1>
          <div className="d-flex flex-wrap gap-2 align-items-center">
            <StatusBadge status={task.status} /><PriorityBadge priority={task.priority} />
            {task.isOverdue && <span className="badge rounded-pill text-bg-danger"><i className="bi bi-exclamation-triangle me-1" />Overdue</span>}
          </div>
        </div>
        <div className="d-flex flex-wrap gap-2">
          {a.canChangeStatus && <button className="btn btn-primary btn-sm" onClick={() => setStatusOpen(true)}><i className="bi bi-arrow-repeat me-1" />Update status</button>}
          {a.canAssign && <button className="btn btn-outline-primary btn-sm" onClick={() => setAssignOpen(true)}><i className="bi bi-person-plus me-1" />{task.assigneeId ? 'Reassign' : 'Assign'}</button>}
          {a.canEdit && <Link to={`/tasks/${id}/edit`} className="btn btn-outline-secondary btn-sm"><i className="bi bi-pencil me-1" />Edit</Link>}
          {a.canArchive && !task.isArchived && <button className="btn btn-outline-secondary btn-sm" onClick={() => setConfirm('archive')}><i className="bi bi-archive me-1" />Archive</button>}
          {a.canArchive && task.isArchived && <button className="btn btn-outline-secondary btn-sm" onClick={() => setConfirm('restore')}><i className="bi bi-arrow-counterclockwise me-1" />Restore</button>}
          {a.canDelete && <button className="btn btn-outline-danger btn-sm" onClick={() => setConfirm('delete')}><i className="bi bi-trash me-1" />Delete</button>}
        </div>
      </div>

      <div className="row g-3">
        <div className="col-lg-8 order-2 order-lg-1">
          <div className="card mb-3">
            <div className="card-header">Description</div>
            <div className="card-body">
              {task.description ? <div className="preserve-lines text-break">{task.description}</div> : <span className="text-secondary">No description.</span>}
            </div>
          </div>

          <ul className="nav nav-tabs mb-3">
            <li className="nav-item"><button className={`nav-link ${tab === 'activity' ? 'active' : ''}`} onClick={() => setTab('activity')}>Comments & updates <span className="badge text-bg-light">{task.comments.length}</span></button></li>
            <li className="nav-item"><button className={`nav-link ${tab === 'history' ? 'active' : ''}`} onClick={() => setTab('history')}>History <span className="badge text-bg-light">{task.history.length}</span></button></li>
          </ul>

          {tab === 'activity' && (
            <>
              <div className="timeline mb-3">
                {task.comments.length === 0 && <div className="text-secondary small mb-3">No comments yet.</div>}
                {task.comments.map((c) => (
                  <div key={c.id} className={`timeline-item ${c.isWorkUpdate ? 'work-update' : ''}`}>
                    <Avatar name={c.userName} size={34} />
                    <div className="timeline-body card">
                      <div className="card-body py-2">
                        <div className="d-flex flex-wrap justify-content-between gap-2 small mb-1">
                          <span><strong>{c.userName}</strong>{c.isWorkUpdate && <span className="badge badge-soft-primary ms-2">Work update{c.progressSnapshot != null ? ` · ${c.progressSnapshot}%` : ''}</span>}</span>
                          <span className="text-secondary" title={formatDate(c.createdAt)}>{relativeTime(c.createdAt)}</span>
                        </div>
                        {c.body && <div className="preserve-lines text-break">{c.body}</div>}
                        {c.attachments.length > 0 && (
                          <div className="mt-2 d-grid gap-1">
                            {c.attachments.map((att) => <AttachmentLink key={att.id} taskId={task.id} a={att} onDeleted={reload} />)}
                          </div>
                        )}
                      </div>
                    </div>
                  </div>
                ))}
              </div>
              {a.canComment && <CommentForm task={task} onPosted={setData} />}
            </>
          )}

          {tab === 'history' && (
            <div className="card">
              <ul className="list-group list-group-flush">
                {task.history.map((h) => (
                  <li key={h.id} className="list-group-item small d-flex justify-content-between gap-2">
                    <span>
                      <strong>{h.userName || 'System'}</strong> · {h.action}
                      {(h.fromValue || h.toValue) && <span className="text-secondary"> {h.fromValue && <><del>{h.fromValue}</del> → </>}{h.toValue}</span>}
                    </span>
                    <span className="text-secondary text-nowrap" title={formatDate(h.createdAt)}>{relativeTime(h.createdAt)}</span>
                  </li>
                ))}
              </ul>
            </div>
          )}
        </div>

        <div className="col-lg-4 order-1 order-lg-2">
          <div className="card mb-3">
            <div className="card-header">Details</div>
            <div className="card-body">
              <div className="mb-3"><div className="small text-secondary mb-1">Progress</div><ProgressBar value={task.progress} height={10} showLabel /></div>
              <dl className="detail-list mb-0">
                <dt>Assignee</dt><dd>{task.assigneeName ? <span className="d-inline-flex align-items-center gap-2"><Avatar name={task.assigneeName} size={24} />{task.assigneeName}</span> : <span className="text-secondary">Unassigned</span>}</dd>
                <dt>Team</dt><dd>{task.teamName ? <Link to={`/teams/${task.teamId}`}>{task.teamName}</Link> : '—'}</dd>
                <dt>Due</dt><dd className={task.isOverdue ? 'text-danger fw-medium' : ''}>{formatDate(task.dueDate)}<div className="small">{dueLabel(task.dueDate, closed)}</div></dd>
                <dt>Start</dt><dd>{formatDate(task.startDate)}</dd>
                {task.completedAt && <><dt>Completed</dt><dd>{formatDate(task.completedAt)}</dd></>}
                <dt>Created by</dt><dd>{task.createdByName}<div className="small text-secondary">{formatDate(task.createdAt)}</div></dd>
                <dt>Updated</dt><dd>{formatDate(task.updatedAt || task.createdAt)}</dd>
              </dl>
            </div>
          </div>
          <div className="card">
            <div className="card-header">Attachments <span className="badge text-bg-light">{task.attachments.length}</span></div>
            <div className="card-body d-grid gap-2">
              {task.attachments.length === 0 && <span className="text-secondary small">No files yet. Attach files with a comment or work update.</span>}
              {task.attachments.map((att) => <AttachmentLink key={att.id} taskId={task.id} a={att} onDeleted={reload} />)}
            </div>
          </div>
        </div>
      </div>

      <StatusModal task={task} show={statusOpen} onClose={() => setStatusOpen(false)} onSaved={setData} />
      <AssignModal task={task} show={assignOpen} onClose={() => setAssignOpen(false)} onSaved={setData} />
      <ConfirmDialog show={!!confirm} busy={busy} onClose={() => setConfirm(null)} onConfirm={runConfirm}
        variant={confirm === 'delete' ? 'danger' : 'primary'}
        title={confirm === 'delete' ? 'Delete task permanently' : confirm === 'archive' ? 'Archive task' : 'Restore task'}
        confirmText={confirm === 'delete' ? 'Delete' : confirm === 'archive' ? 'Archive' : 'Restore'}
        message={confirm === 'delete' ? 'This permanently deletes the task, its comments and files. This cannot be undone.'
          : confirm === 'archive' ? 'Archived tasks are hidden from lists and dashboards but can be restored.' : 'Move this task back to the active list?'} />
    </>
  );
}
