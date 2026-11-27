import { useEffect, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { api } from '../api/client';
import { useAuth } from '../context/AuthContext';
import { useToast } from '../context/ToastContext';
import { useAsync } from '../components/hooks';
import { Avatar, ConfirmDialog, EmptyState, ErrorAlert, Modal, PageHeader, ProgressBar, Spinner, StatCard, UserStatusBadge } from '../components/ui';
import { TaskTable } from './TasksPage';

function TeamModal({ show, team, onClose, onSaved }) {
  const toast = useToast();
  const [form, setForm] = useState({ name: '', description: '', leadId: '', isActive: true });
  const [users, setUsers] = useState([]);
  const [busy, setBusy] = useState(false);
  useEffect(() => {
    if (!show) return;
    setForm(team ? { name: team.name, description: team.description || '', leadId: team.leadId ?? '', isActive: team.isActive } : { name: '', description: '', leadId: '', isActive: true });
    api.get('/lookups/users').then(setUsers).catch(() => {});
  }, [show, team]);
  const submit = async (e) => {
    e.preventDefault();
    setBusy(true);
    const body = { ...form, leadId: form.leadId ? Number(form.leadId) : null };
    try {
      const saved = team ? await api.put(`/teams/${team.id}`, body) : await api.post('/teams', body);
      toast.success(team ? 'Team updated.' : 'Team created.');
      onSaved(saved);
      onClose();
    } catch (err) { toast.error(err.message); } finally { setBusy(false); }
  };
  return (
    <Modal show={show} title={team ? 'Edit team' : 'New team'} onClose={onClose}
      footer={<><button className="btn btn-light" onClick={onClose}>Cancel</button><button className="btn btn-primary" type="submit" form="team-form" disabled={busy}>Save</button></>}>
      <form id="team-form" onSubmit={submit}>
        <div className="mb-3"><label className="form-label" htmlFor="tm-name">Name</label>
          <input id="tm-name" className="form-control" value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} required minLength={2} maxLength={100} /></div>
        <div className="mb-3"><label className="form-label" htmlFor="tm-desc">Description</label>
          <textarea id="tm-desc" className="form-control" rows={2} value={form.description} onChange={(e) => setForm({ ...form, description: e.target.value })} maxLength={500} /></div>
        <div className="mb-3"><label className="form-label" htmlFor="tm-lead">Team lead</label>
          <select id="tm-lead" className="form-select" value={form.leadId} onChange={(e) => setForm({ ...form, leadId: e.target.value })}>
            <option value="">— None —</option>
            {users.map((u) => <option key={u.id} value={u.id}>{u.name} ({u.userName})</option>)}
          </select>
          <div className="form-text">Team leads can see and manage their team's tasks.</div></div>
        <div className="form-check form-switch">
          <input className="form-check-input" type="checkbox" id="tm-active" checked={form.isActive} onChange={(e) => setForm({ ...form, isActive: e.target.checked })} />
          <label className="form-check-label" htmlFor="tm-active">Active</label>
        </div>
      </form>
    </Modal>
  );
}

export default function TeamsPage() {
  const { can } = useAuth();
  const navigate = useNavigate();
  const { data, loading, error, reload } = useAsync(() => api.get('/teams'), []);
  const [modal, setModal] = useState(false);

  return (
    <>
      <PageHeader title="Teams" icon="bi-people" subtitle="Team-wise employee management and tracking">
        {can('Teams', 'Add') && <button className="btn btn-primary btn-sm" onClick={() => setModal(true)}><i className="bi bi-plus-lg me-1" />New team</button>}
      </PageHeader>
      <ErrorAlert error={error} onRetry={reload} />
      {loading && !data ? <Spinner /> : data?.length === 0 ? <div className="card"><EmptyState icon="bi-people" title="No teams yet" /></div> : (
        <div className="row g-3">
          {data?.map((t) => {
            const total = t.openTasks + t.completedTasks;
            return (
              <div className="col-md-6 col-xl-4" key={t.id}>
                <div className="card h-100 clickable team-card" onClick={() => navigate(`/teams/${t.id}`)} role="button">
                  <div className="card-body">
                    <div className="d-flex justify-content-between align-items-start mb-2">
                      <h2 className="h6 mb-0">{t.name}</h2>
                      {!t.isActive && <span className="badge text-bg-secondary">Inactive</span>}
                    </div>
                    <p className="small text-secondary mb-3 text-truncate-2">{t.description || 'No description'}</p>
                    <div className="d-flex gap-3 small mb-3">
                      <span><i className="bi bi-person me-1" />{t.memberCount} members</span>
                      <span><i className="bi bi-hourglass-split me-1" />{t.openTasks} open</span>
                      {t.overdueTasks > 0 && <span className="text-danger"><i className="bi bi-exclamation-octagon me-1" />{t.overdueTasks} overdue</span>}
                    </div>
                    <ProgressBar value={total ? Math.round((t.completedTasks * 100) / total) : 0} showLabel />
                    <div className="small text-secondary mt-2">Lead: {t.leadName || '—'}</div>
                  </div>
                </div>
              </div>
            );
          })}
        </div>
      )}
      <TeamModal show={modal} onClose={() => setModal(false)} onSaved={reload} />
    </>
  );
}

export function TeamDetailPage() {
  const { id } = useParams();
  const { can } = useAuth();
  const toast = useToast();
  const navigate = useNavigate();
  const { data, loading, error, reload } = useAsync(() => api.get(`/teams/${id}`), [id]);
  const tasks = useAsync(() => api.get('/tasks', { teamId: id, status: 'New,Assigned,InProgress,OnHold,InReview', sort: 'due', pageSize: 10 }), [id]);
  const [edit, setEdit] = useState(false);
  const [addOpen, setAddOpen] = useState(false);
  const [confirm, setConfirm] = useState(null);
  const [users, setUsers] = useState([]);
  const [selected, setSelected] = useState([]);
  const [busy, setBusy] = useState(false);

  const openAdd = async () => {
    setSelected([]);
    setAddOpen(true);
    try { setUsers((await api.get('/lookups/users')).filter((u) => String(u.teamId) !== String(id))); } catch (e) { toast.error(e.message); }
  };
  const addMembers = async () => {
    setBusy(true);
    try { await api.post(`/teams/${id}/members`, { userIds: selected }); toast.success('Members added.'); setAddOpen(false); reload(); }
    catch (e) { toast.error(e.message); } finally { setBusy(false); }
  };
  const runConfirm = async () => {
    setBusy(true);
    try {
      if (confirm.type === 'remove') { await api.del(`/teams/${id}/members/${confirm.member.id}`); toast.success('Member removed.'); reload(); }
      if (confirm.type === 'delete') { await api.del(`/teams/${id}`); toast.success('Team deleted.'); navigate('/teams'); }
    } catch (e) { toast.error(e.message); } finally { setBusy(false); setConfirm(null); }
  };

  if (loading && !data) return <Spinner />;
  if (error) return <ErrorAlert error={error} onRetry={reload} />;
  const { team, members } = data;

  return (
    <>
      <div className="mb-3"><Link to="/teams" className="small text-decoration-none"><i className="bi bi-arrow-left me-1" />Teams</Link></div>
      <PageHeader title={team.name} icon="bi-people" subtitle={team.description}>
        {can('Teams', 'Assign') && <button className="btn btn-outline-primary btn-sm" onClick={openAdd}><i className="bi bi-person-plus me-1" />Add members</button>}
        {can('Teams', 'Edit') && <button className="btn btn-outline-secondary btn-sm" onClick={() => setEdit(true)}><i className="bi bi-pencil me-1" />Edit</button>}
        {can('Teams', 'Delete') && <button className="btn btn-outline-danger btn-sm" onClick={() => setConfirm({ type: 'delete' })}><i className="bi bi-trash me-1" />Delete</button>}
      </PageHeader>
      <div className="row g-3 mb-3">
        <div className="col-6 col-lg-3"><StatCard icon="bi-person" label="Members" value={team.memberCount} hint={`Lead: ${team.leadName || '—'}`} /></div>
        <div className="col-6 col-lg-3"><StatCard icon="bi-hourglass-split" color="info" label="Open tasks" value={team.openTasks} /></div>
        <div className="col-6 col-lg-3"><StatCard icon="bi-check2-circle" color="success" label="Completed" value={team.completedTasks} /></div>
        <div className="col-6 col-lg-3"><StatCard icon="bi-exclamation-octagon" color="danger" label="Overdue" value={team.overdueTasks} /></div>
      </div>
      <div className="card mb-3">
        <div className="card-header">Members</div>
        {members.length === 0 ? <EmptyState icon="bi-person" title="No members yet" /> : (
          <div className="table-responsive">
            <table className="table table-hover align-middle mb-0">
              <thead><tr><th>Employee</th><th>Role</th><th>Status</th><th className="text-end">Open</th><th className="text-end">Completed</th><th className="text-end">Overdue</th><th /></tr></thead>
              <tbody>
                {members.map((m) => (
                  <tr key={m.id}>
                    <td><div className="d-flex align-items-center gap-2"><Avatar name={m.name} /><div><div className="fw-medium">{m.name}{team.leadId === m.id && <span className="badge badge-soft-primary ms-2">Lead</span>}</div><div className="small text-secondary">{m.email}</div></div></div></td>
                    <td>{m.roleName}</td><td><UserStatusBadge status={m.status} /></td>
                    <td className="text-end"><Link to={`/tasks?assigneeId=${m.id}&status=New,Assigned,InProgress,OnHold,InReview`}>{m.openTasks}</Link></td>
                    <td className="text-end text-success">{m.completedTasks}</td>
                    <td className={`text-end ${m.overdueTasks ? 'text-danger fw-semibold' : ''}`}>{m.overdueTasks}</td>
                    <td className="text-end">{can('Teams', 'Assign') && <button className="btn btn-sm btn-light text-danger" title="Remove from team" aria-label={`Remove ${m.name}`} onClick={() => setConfirm({ type: 'remove', member: m })}><i className="bi bi-person-dash" /></button>}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>
      <div className="card">
        <div className="card-header d-flex justify-content-between"><span>Open team tasks</span><Link className="small" to={`/tasks?teamId=${id}`}>View all</Link></div>
        {tasks.data?.items.length ? <TaskTable items={tasks.data.items} /> : <EmptyState icon="bi-clipboard-check" title="No open tasks" />}
      </div>

      <TeamModal show={edit} team={team} onClose={() => setEdit(false)} onSaved={reload} />
      <Modal show={addOpen} title="Add members" onClose={() => setAddOpen(false)}
        footer={<><button className="btn btn-light" onClick={() => setAddOpen(false)}>Cancel</button><button className="btn btn-primary" disabled={!selected.length || busy} onClick={addMembers}>Add {selected.length || ''}</button></>}>
        <p className="small text-secondary">Users in another team will be moved to this team.</p>
        <div className="list-group" style={{ maxHeight: 360, overflow: 'auto' }}>
          {users.map((u) => (
            <label key={u.id} className="list-group-item d-flex gap-2 align-items-center">
              <input type="checkbox" className="form-check-input" checked={selected.includes(u.id)}
                onChange={(e) => setSelected((s) => (e.target.checked ? [...s, u.id] : s.filter((x) => x !== u.id)))} />
              <span>{u.name} <span className="text-secondary small">({u.userName}){u.teamName ? ` · ${u.teamName}` : ''}</span></span>
            </label>
          ))}
          {users.length === 0 && <div className="text-secondary small p-2">No other active users.</div>}
        </div>
      </Modal>
      <ConfirmDialog show={!!confirm} busy={busy} onClose={() => setConfirm(null)} onConfirm={runConfirm}
        title={confirm?.type === 'delete' ? 'Delete team' : 'Remove member'} confirmText={confirm?.type === 'delete' ? 'Delete' : 'Remove'}
        message={confirm?.type === 'delete' ? 'Members and tasks stay, but lose their team association.' : `Remove ${confirm?.member?.name} from ${team.name}?`} />
    </>
  );
}
