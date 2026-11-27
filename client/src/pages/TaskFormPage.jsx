import { useEffect, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { api } from '../api/client';
import { useAuth } from '../context/AuthContext';
import { useToast } from '../context/ToastContext';
import { ErrorAlert, PageHeader, Spinner, SubmitButton } from '../components/ui';
import { PRIORITIES, fromLocalInput, toLocalInput } from '../utils/format';

export default function TaskFormPage() {
  const { id } = useParams();
  const editing = !!id;
  const { can, user } = useAuth();
  const toast = useToast();
  const navigate = useNavigate();
  const [form, setForm] = useState({ title: '', description: '', priority: 'Medium', startDate: '', dueDate: '', assigneeId: '', teamId: '' });
  const [users, setUsers] = useState([]);
  const [teams, setTeams] = useState([]);
  const [loading, setLoading] = useState(editing);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [canAssign, setCanAssign] = useState(can('Tasks', 'Assign'));
  const set = (k) => (e) => setForm((f) => ({ ...f, [k]: e.target.value }));

  useEffect(() => {
    api.get('/lookups/users').then(setUsers).catch(() => {});
    api.get('/teams', { activeOnly: true }).then(setTeams).catch(() => {});
    if (editing) {
      api.get(`/tasks/${id}`).then((t) => {
        setForm({
          title: t.title, description: t.description || '', priority: t.priority, startDate: toLocalInput(t.startDate),
          dueDate: toLocalInput(t.dueDate), assigneeId: t.assigneeId ?? '', teamId: t.teamId ?? '',
        });
        setCanAssign(t.access.canAssign);
        if (!t.access.canEdit) setError('You are not allowed to edit this task.');
      }).catch((e) => setError(e.message)).finally(() => setLoading(false));
    }
  }, [id, editing]);

  const assignable = canAssign ? users : users.filter((u) => u.id === user.id);
  const filteredUsers = form.teamId ? assignable.filter((u) => String(u.teamId) === String(form.teamId) || String(u.id) === String(form.assigneeId)) : assignable;

  const submit = async (e) => {
    e.preventDefault();
    setError('');
    const body = {
      title: form.title, description: form.description || null, priority: form.priority,
      startDate: fromLocalInput(form.startDate), dueDate: fromLocalInput(form.dueDate),
      assigneeId: form.assigneeId ? Number(form.assigneeId) : null, teamId: form.teamId ? Number(form.teamId) : null,
    };
    if (body.startDate && body.dueDate && body.dueDate < body.startDate) return setError('Due date cannot be before the start date.');
    setBusy(true);
    try {
      const t = editing ? await api.put(`/tasks/${id}`, body) : await api.post('/tasks', body);
      toast.success(editing ? 'Task updated.' : `Task #${t.id} created.`);
      navigate(`/tasks/${t.id}`);
    } catch (err) {
      setError(err.message);
    } finally {
      setBusy(false);
    }
  };

  if (loading) return <Spinner />;

  return (
    <>
      <PageHeader title={editing ? `Edit task #${id}` : 'New task'} icon={editing ? 'bi-pencil-square' : 'bi-plus-square'}>
        <Link to={editing ? `/tasks/${id}` : '/tasks'} className="btn btn-light btn-sm"><i className="bi bi-arrow-left me-1" />Back</Link>
      </PageHeader>
      <ErrorAlert error={error} />
      <form className="card" onSubmit={submit}>
        <div className="card-body">
          <div className="row g-3">
            <div className="col-12">
              <label className="form-label" htmlFor="t-title">Title <span className="text-danger">*</span></label>
              <input id="t-title" className="form-control" value={form.title} onChange={set('title')} required minLength={2} maxLength={200} autoFocus />
            </div>
            <div className="col-12">
              <label className="form-label" htmlFor="t-desc">Description</label>
              <textarea id="t-desc" className="form-control" rows={6} value={form.description} onChange={set('description')} maxLength={20000}
                placeholder="What needs to be done? Acceptance criteria, links, notes…" />
            </div>
            <div className="col-md-4">
              <label className="form-label" htmlFor="t-pri">Priority</label>
              <select id="t-pri" className="form-select" value={form.priority} onChange={set('priority')}>
                {PRIORITIES.map((p) => <option key={p} value={p}>{p}</option>)}
              </select>
            </div>
            <div className="col-md-4">
              <label className="form-label" htmlFor="t-start">Start date</label>
              <input id="t-start" type="datetime-local" className="form-control" value={form.startDate} onChange={set('startDate')} />
            </div>
            <div className="col-md-4">
              <label className="form-label" htmlFor="t-due">Due date</label>
              <input id="t-due" type="datetime-local" className="form-control" value={form.dueDate} onChange={set('dueDate')} />
            </div>
            <div className="col-md-6">
              <label className="form-label" htmlFor="t-team">Team</label>
              <select id="t-team" className="form-select" value={form.teamId} onChange={set('teamId')}>
                <option value="">— No team / assignee's team —</option>
                {teams.map((t) => <option key={t.id} value={t.id}>{t.name}</option>)}
              </select>
            </div>
            <div className="col-md-6">
              <label className="form-label" htmlFor="t-assignee">Assignee</label>
              <select id="t-assignee" className="form-select" value={form.assigneeId} onChange={set('assigneeId')} disabled={editing && !canAssign}>
                <option value="">— Unassigned —</option>
                {filteredUsers.map((u) => <option key={u.id} value={u.id}>{u.name} ({u.userName}){u.teamName ? ` · ${u.teamName}` : ''}</option>)}
              </select>
              {!canAssign && <div className="form-text">You can only assign tasks to yourself.</div>}
            </div>
          </div>
        </div>
        <div className="card-footer bg-white d-flex justify-content-end gap-2">
          <Link to={editing ? `/tasks/${id}` : '/tasks'} className="btn btn-light">Cancel</Link>
          <SubmitButton busy={busy}>{editing ? 'Save changes' : 'Create task'}</SubmitButton>
        </div>
      </form>
    </>
  );
}
