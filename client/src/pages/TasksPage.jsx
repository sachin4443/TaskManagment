import { useEffect, useState } from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router-dom';
import { api } from '../api/client';
import { useAuth } from '../context/AuthContext';
import { useToast } from '../context/ToastContext';
import { useAsync, useDebounced } from '../components/hooks';
import { EmptyState, ErrorAlert, PageHeader, Pagination, PriorityBadge, ProgressBar, Spinner, StatusBadge, ConfirmDialog } from '../components/ui';
import { PRIORITIES, STATUSES, dueLabel, formatDate, statusLabel } from '../utils/format';

export function TaskTable({ items, showAssignee = true }) {
  const navigate = useNavigate();
  return (
    <>
      <div className="table-responsive d-none d-md-block">
        <table className="table table-hover align-middle mb-0">
          <thead>
            <tr><th style={{ width: 70 }}>#</th><th>Task</th><th>Status</th><th>Priority</th>{showAssignee && <th>Assignee</th>}<th>Due</th><th style={{ width: 140 }}>Progress</th></tr>
          </thead>
          <tbody>
            {items.map((t) => (
              <tr key={t.id} className="clickable" onClick={() => navigate(`/tasks/${t.id}`)}>
                <td className="text-secondary">#{t.id}</td>
                <td>
                  <Link to={`/tasks/${t.id}`} className="fw-medium text-body text-decoration-none" onClick={(e) => e.stopPropagation()}>{t.title}</Link>
                  <div className="small text-secondary">
                    {t.teamName && <span className="me-2"><i className="bi bi-people me-1" />{t.teamName}</span>}
                    {t.commentCount > 0 && <span className="me-2"><i className="bi bi-chat me-1" />{t.commentCount}</span>}
                    {t.attachmentCount > 0 && <span><i className="bi bi-paperclip me-1" />{t.attachmentCount}</span>}
                  </div>
                </td>
                <td><StatusBadge status={t.status} /></td>
                <td><PriorityBadge priority={t.priority} /></td>
                {showAssignee && <td>{t.assigneeName || <span className="text-secondary">Unassigned</span>}</td>}
                <td className="text-nowrap">
                  <div className={t.isOverdue ? 'text-danger fw-medium' : ''}>{formatDate(t.dueDate, false)}</div>
                  <div className={`small ${t.isOverdue ? 'text-danger' : 'text-secondary'}`}>{dueLabel(t.dueDate, ['Completed', 'Cancelled'].includes(t.status))}</div>
                </td>
                <td><ProgressBar value={t.progress} showLabel /></td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <div className="d-md-none list-group list-group-flush">
        {items.map((t) => (
          <Link key={t.id} to={`/tasks/${t.id}`} className="list-group-item list-group-item-action py-3">
            <div className="d-flex justify-content-between gap-2 mb-1">
              <span className="fw-medium">#{t.id} {t.title}</span>
              <PriorityBadge priority={t.priority} />
            </div>
            <div className="d-flex flex-wrap gap-2 align-items-center small mb-2">
              <StatusBadge status={t.status} />
              {showAssignee && <span className="text-secondary"><i className="bi bi-person me-1" />{t.assigneeName || 'Unassigned'}</span>}
              {t.dueDate && <span className={t.isOverdue ? 'text-danger' : 'text-secondary'}><i className="bi bi-calendar me-1" />{formatDate(t.dueDate, false)}</span>}
            </div>
            <ProgressBar value={t.progress} showLabel />
          </Link>
        ))}
      </div>
    </>
  );
}

const DEFAULT_FILTERS = { search: '', status: '', priority: '', assigneeId: '', teamId: '', scope: '', overdue: '', archived: '', sort: '' };

export default function TasksPage() {
  const { can } = useAuth();
  const toast = useToast();
  const [params, setParams] = useSearchParams();
  const filters = { ...DEFAULT_FILTERS, ...Object.fromEntries(params.entries()) };
  const page = Number(params.get('page') || 1);
  const [search, setSearch] = useState(filters.search);
  const debounced = useDebounced(search);
  const [archiveDialog, setArchiveDialog] = useState(false);
  const [busy, setBusy] = useState(false);

  const update = (patch) => {
    const next = { ...filters, ...patch };
    if (!('page' in patch)) next.page = '';
    const clean = Object.fromEntries(Object.entries(next).filter(([, v]) => v !== '' && v !== undefined && v !== null && v !== false));
    setParams(clean, { replace: true });
  };

  useEffect(() => { if (debounced !== filters.search) update({ search: debounced }); }, [debounced]); // eslint-disable-line

  const users = useAsync(() => api.get('/lookups/users').catch(() => []), []);
  const teams = useAsync(() => api.get('/teams').catch(() => []), []);
  const query = { ...filters, page, pageSize: 20, archived: filters.archived === 'true' };
  const { data, loading, error, reload } = useAsync(() => api.get('/tasks', query), [params.toString()]);

  const exportTasks = async () => {
    try { await api.download('/tasks/export', query, 'tasks.xlsx'); } catch (e) { toast.error(e.message); }
  };
  const archiveCompleted = async () => {
    setBusy(true);
    try {
      const res = await api.post('/tasks/archive-completed?olderThanDays=30');
      toast.success(`${res.archived} task(s) archived.`);
      setArchiveDialog(false);
      reload();
    } catch (e) { toast.error(e.message); } finally { setBusy(false); }
  };

  const activeFilterCount = ['status', 'priority', 'assigneeId', 'teamId', 'scope', 'overdue'].filter((k) => filters[k]).length;

  return (
    <>
      <PageHeader title={filters.archived === 'true' ? 'Archived tasks' : 'Tasks'} icon="bi-list-task" subtitle="Create, assign, prioritize and track work">
        {can('Tasks', 'Export') && <button className="btn btn-outline-secondary btn-sm" onClick={exportTasks}><i className="bi bi-download me-1" />Export</button>}
        {can('Tasks', 'Delete') && filters.archived !== 'true' && (
          <button className="btn btn-outline-secondary btn-sm" onClick={() => setArchiveDialog(true)}><i className="bi bi-archive me-1" />Archive old</button>
        )}
        {can('Tasks', 'Add') && <Link to="/tasks/new" className="btn btn-primary btn-sm"><i className="bi bi-plus-lg me-1" />New task</Link>}
      </PageHeader>

      <div className="card mb-3">
        <div className="card-body">
          <div className="row g-2 align-items-end">
            <div className="col-12 col-lg-4">
              <div className="input-group">
                <span className="input-group-text bg-white"><i className="bi bi-search" /></span>
                <input className="form-control" placeholder="Search by title, description or #id" value={search} onChange={(e) => setSearch(e.target.value)} aria-label="Search tasks" />
              </div>
            </div>
            <div className="col-6 col-md-4 col-lg-2">
              <select className="form-select" value={filters.status} onChange={(e) => update({ status: e.target.value })} aria-label="Status">
                <option value="">All statuses</option>
                <option value="New,Assigned,InProgress,OnHold,InReview">Open (not closed)</option>
                {STATUSES.map((s) => <option key={s} value={s}>{statusLabel(s)}</option>)}
              </select>
            </div>
            <div className="col-6 col-md-4 col-lg-2">
              <select className="form-select" value={filters.priority} onChange={(e) => update({ priority: e.target.value })} aria-label="Priority">
                <option value="">All priorities</option>
                {PRIORITIES.map((p) => <option key={p} value={p}>{p}</option>)}
              </select>
            </div>
            <div className="col-6 col-md-4 col-lg-2">
              <select className="form-select" value={filters.assigneeId} onChange={(e) => update({ assigneeId: e.target.value })} aria-label="Assignee">
                <option value="">All assignees</option>
                <option value="0">Unassigned</option>
                {(users.data || []).map((u) => <option key={u.id} value={u.id}>{u.name}</option>)}
              </select>
            </div>
            <div className="col-6 col-md-4 col-lg-2">
              <select className="form-select" value={filters.teamId} onChange={(e) => update({ teamId: e.target.value })} aria-label="Team">
                <option value="">All teams</option>
                {(teams.data || []).map((t) => <option key={t.id} value={t.id}>{t.name}</option>)}
              </select>
            </div>
          </div>
          <div className="d-flex flex-wrap gap-2 align-items-center mt-2">
            <div className="btn-group btn-group-sm" role="group" aria-label="Scope">
              {[['', 'All visible'], ['assigned', 'Assigned to me'], ['created', 'Created by me']].map(([k, l]) => (
                <button key={k} className={`btn ${filters.scope === k ? 'btn-primary' : 'btn-outline-primary'}`} onClick={() => update({ scope: k })}>{l}</button>
              ))}
            </div>
            <div className="form-check form-switch ms-2">
              <input className="form-check-input" type="checkbox" id="f-overdue" checked={filters.overdue === 'true'} onChange={(e) => update({ overdue: e.target.checked ? 'true' : '' })} />
              <label className="form-check-label small" htmlFor="f-overdue">Overdue only</label>
            </div>
            <div className="form-check form-switch">
              <input className="form-check-input" type="checkbox" id="f-arch" checked={filters.archived === 'true'} onChange={(e) => update({ archived: e.target.checked ? 'true' : '' })} />
              <label className="form-check-label small" htmlFor="f-arch">Archived</label>
            </div>
            <div className="ms-auto d-flex gap-2 align-items-center">
              <label className="small text-secondary" htmlFor="f-sort">Sort</label>
              <select id="f-sort" className="form-select form-select-sm w-auto" value={filters.sort} onChange={(e) => update({ sort: e.target.value })}>
                <option value="">Newest</option><option value="updated">Recently updated</option><option value="due">Due date</option>
                <option value="-priority">Priority</option><option value="status">Status</option><option value="title">Title</option><option value="progress">Progress</option>
              </select>
              {(activeFilterCount > 0 || filters.search) && (
                <button className="btn btn-link btn-sm" onClick={() => { setSearch(''); setParams({}, { replace: true }); }}>Clear</button>
              )}
            </div>
          </div>
        </div>
      </div>

      <ErrorAlert error={error} onRetry={reload} />
      <div className="card">
        {loading && !data ? <Spinner /> : data?.items.length === 0 ? (
          <EmptyState icon="bi-clipboard-check" title="No tasks found">Try adjusting the filters{can('Tasks', 'Add') ? ' or create a new task' : ''}.</EmptyState>
        ) : data && <TaskTable items={data.items} />}
      </div>
      {data && <Pagination page={page} pageSize={data.pageSize} total={data.total} onChange={(p) => update({ page: String(p) })} />}

      <ConfirmDialog show={archiveDialog} title="Archive old tasks" variant="primary" confirmText="Archive"
        message="Archive all completed or cancelled tasks closed more than 30 days ago? Archived tasks remain searchable under 'Archived'."
        busy={busy} onConfirm={archiveCompleted} onClose={() => setArchiveDialog(false)} />
    </>
  );
}
