import { useState } from 'react';
import { api } from '../api/client';
import { useAuth } from '../context/AuthContext';
import { useToast } from '../context/ToastContext';
import { useAsync } from '../components/hooks';
import PermissionMatrix from '../components/PermissionMatrix';
import { ConfirmDialog, ErrorAlert, Modal, PageHeader, Spinner } from '../components/ui';

export default function RolesPage() {
  const { user } = useAuth();
  const toast = useToast();
  const isRoot = user?.isRootAdmin;
  const modules = useAsync(() => api.get('/roles/modules'), []);
  const { data: roles, loading, error, reload } = useAsync(() => api.get('/roles'), []);
  const [editing, setEditing] = useState(null);
  const [form, setForm] = useState({ name: '', description: '', permissions: {} });
  const [busy, setBusy] = useState(false);
  const [deleting, setDeleting] = useState(null);

  const open = (role) => {
    setEditing(role || { id: 0 });
    setForm(role ? { name: role.name, description: role.description || '', permissions: role.permissions } : { name: '', description: '', permissions: {} });
  };
  const save = async () => {
    setBusy(true);
    try {
      if (editing.id) await api.put(`/roles/${editing.id}`, form); else await api.post('/roles', form);
      toast.success('Role saved. Users with this role must sign in again.');
      setEditing(null);
      reload();
    } catch (e) { toast.error(e.message); } finally { setBusy(false); }
  };
  const remove = async () => {
    setBusy(true);
    try { await api.del(`/roles/${deleting.id}`); toast.success('Role deleted.'); setDeleting(null); reload(); }
    catch (e) { toast.error(e.message); } finally { setBusy(false); }
  };

  const summary = (perms) => {
    const n = Object.values(perms).reduce((a, x) => a + x.length, 0);
    return n === 0 ? 'Own tasks only' : `${Object.keys(perms).length} module(s), ${n} right(s)`;
  };

  return (
    <>
      <PageHeader title="Roles & Permissions" icon="bi-shield-lock" subtitle="Module-wise rights: View, Add, Edit, Delete, Approve, Export, Assign">
        {isRoot && <button className="btn btn-primary btn-sm" onClick={() => open(null)}><i className="bi bi-plus-lg me-1" />New role</button>}
      </PageHeader>
      {!isRoot && <div className="alert alert-info small"><i className="bi bi-info-circle me-2" />Only the Root Admin can create or change roles.</div>}
      <div className="alert alert-light border small">
        <i className="bi bi-lightbulb me-2 text-warning" />
        Users without <strong>Tasks → View</strong> see only tasks they created or are assigned to, plus tasks of teams they lead.
        To create an admin, create a role (or use <em>Admin</em>) and assign it to a user. Per-user extra rights can be granted from the Users page.
      </div>
      <ErrorAlert error={error} onRetry={reload} />
      {loading && !roles ? <Spinner /> : (
        <div className="row g-3">
          {roles?.map((r) => (
            <div className="col-md-6 col-xl-4" key={r.id}>
              <div className="card h-100">
                <div className="card-body">
                  <div className="d-flex justify-content-between align-items-start">
                    <h2 className="h6 mb-1">{r.name}</h2>
                    {r.isSystem && <span className="badge text-bg-light">System</span>}
                  </div>
                  <p className="small text-secondary">{r.description || '—'}</p>
                  <div className="small mb-2"><i className="bi bi-people me-1" />{r.userCount} user(s) · {summary(r.permissions)}</div>
                  <div className="d-flex flex-wrap gap-1">
                    {Object.entries(r.permissions).map(([m, a]) => (
                      <span key={m} className="badge badge-soft-primary" title={a.join(', ')}>{m}: {a.length}</span>
                    ))}
                  </div>
                </div>
                <div className="card-footer bg-white d-flex gap-2">
                  <button className="btn btn-sm btn-outline-primary" onClick={() => open(r)}>{isRoot ? 'Edit permissions' : 'View'}</button>
                  {isRoot && !r.isSystem && <button className="btn btn-sm btn-outline-danger ms-auto" onClick={() => setDeleting(r)}>Delete</button>}
                </div>
              </div>
            </div>
          ))}
        </div>
      )}

      <Modal show={!!editing} size="xl" title={editing?.id ? `Role: ${editing.name}` : 'New role'} onClose={() => setEditing(null)}
        footer={isRoot && <><button className="btn btn-light" onClick={() => setEditing(null)}>Cancel</button><button className="btn btn-primary" onClick={save} disabled={busy || !form.name.trim()}>Save role</button></>}>
        <div className="row g-3 mb-3">
          <div className="col-md-5"><label className="form-label" htmlFor="role-name">Name</label>
            <input id="role-name" className="form-control" value={form.name} disabled={!isRoot || editing?.isSystem} onChange={(e) => setForm({ ...form, name: e.target.value })} maxLength={100} /></div>
          <div className="col-md-7"><label className="form-label" htmlFor="role-desc">Description</label>
            <input id="role-desc" className="form-control" value={form.description} disabled={!isRoot} onChange={(e) => setForm({ ...form, description: e.target.value })} maxLength={500} /></div>
        </div>
        {modules.data && <PermissionMatrix modules={modules.data} value={form.permissions} readOnly={!isRoot} onChange={(p) => setForm({ ...form, permissions: p })} />}
      </Modal>
      <ConfirmDialog show={!!deleting} title="Delete role" message={`Delete role "${deleting?.name}"?`} confirmText="Delete" busy={busy} onConfirm={remove} onClose={() => setDeleting(null)} />
    </>
  );
}
