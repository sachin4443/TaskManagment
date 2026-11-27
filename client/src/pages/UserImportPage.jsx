import { useState } from 'react';
import { Link } from 'react-router-dom';
import { api } from '../api/client';
import { useToast } from '../context/ToastContext';
import { ErrorAlert, PageHeader } from '../components/ui';

export default function UserImportPage() {
  const toast = useToast();
  const [file, setFile] = useState(null);
  const [createTeams, setCreateTeams] = useState(false);
  const [sendEmails, setSendEmails] = useState(true);
  const [preview, setPreview] = useState(null);
  const [result, setResult] = useState(null);
  const [busy, setBusy] = useState('');
  const [error, setError] = useState('');
  const [filter, setFilter] = useState('all');

  const form = () => {
    const fd = new FormData();
    fd.append('file', file);
    fd.append('createMissingTeams', String(createTeams));
    fd.append('sendWelcomeEmails', String(sendEmails));
    return fd;
  };

  const runPreview = async (f = file) => {
    if (!f) return;
    setBusy('preview'); setError(''); setResult(null);
    try {
      const fd = new FormData();
      fd.append('file', f);
      fd.append('createMissingTeams', String(createTeams));
      setPreview(await api.post('/users/import/preview', fd));
    } catch (e) { setError(e.message); setPreview(null); } finally { setBusy(''); }
  };

  const commit = async () => {
    setBusy('commit'); setError('');
    try {
      const res = await api.post('/users/import/commit', form());
      setResult(res);
      setPreview(null);
      toast.success(`${res.created} user(s) imported.`);
    } catch (e) { setError(e.message); } finally { setBusy(''); }
  };

  const downloadReport = () => api.download('/users/import/error-report', null, 'user-import-report.xlsx', 'POST', form()).catch((e) => toast.error(e.message));
  const downloadTemplate = () => api.download('/users/import/template', null, 'user-import-template.xlsx').catch((e) => toast.error(e.message));
  const rows = preview?.rows.filter((r) => filter === 'all' || (filter === 'invalid' ? r.errors.length : !r.errors.length)) || [];

  return (
    <>
      <PageHeader title="Import users from Excel" icon="bi-file-earmark-excel" subtitle="Upload, preview & validate, then import">
        <Link to="/users" className="btn btn-light btn-sm"><i className="bi bi-arrow-left me-1" />Users</Link>
      </PageHeader>

      <div className="row g-3">
        <div className="col-lg-4">
          <div className="card mb-3">
            <div className="card-header">1. Prepare your file</div>
            <div className="card-body small">
              <p>Use an <strong>.xlsx</strong> workbook whose first sheet has the columns:</p>
              <p><code>User ID*</code>, <code>Name*</code>, <code>Email*</code>, <code>Mobile</code>, <code>Team</code>, <code>Role</code></p>
              <p className="text-secondary">Role defaults to <em>Employee</em>. Team and Role must match existing names (case-insensitive).</p>
              <button className="btn btn-outline-primary btn-sm" onClick={downloadTemplate}><i className="bi bi-download me-1" />Download template</button>
            </div>
          </div>
          <div className="card">
            <div className="card-header">2. Upload & preview</div>
            <div className="card-body">
              <input type="file" className="form-control mb-3" accept=".xlsx" aria-label="Excel file"
                onChange={(e) => { const f = e.target.files[0] || null; setFile(f); setPreview(null); setResult(null); if (f) runPreview(f); }} />
              <div className="form-check mb-1">
                <input className="form-check-input" type="checkbox" id="imp-teams" checked={createTeams} onChange={(e) => setCreateTeams(e.target.checked)} />
                <label className="form-check-label small" htmlFor="imp-teams">Create teams that don't exist</label>
              </div>
              <div className="form-check mb-3">
                <input className="form-check-input" type="checkbox" id="imp-mail" checked={sendEmails} onChange={(e) => setSendEmails(e.target.checked)} />
                <label className="form-check-label small" htmlFor="imp-mail">Email users a link to set their password</label>
              </div>
              <button className="btn btn-secondary btn-sm w-100" disabled={!file || !!busy} onClick={() => runPreview()}>
                {busy === 'preview' && <span className="spinner-border spinner-border-sm me-1" />}Re-validate
              </button>
            </div>
          </div>
        </div>

        <div className="col-lg-8">
          <ErrorAlert error={error} />
          {result && (
            <div className="alert alert-success">
              <h5 className="alert-heading"><i className="bi bi-check-circle me-2" />Import complete</h5>
              <p className="mb-1">{result.created} user(s) created, {result.skipped} invalid row(s) skipped.</p>
              {result.createdUserNames.length > 0 && <div className="small text-break">Created: {result.createdUserNames.join(', ')}</div>}
              <Link to="/users" className="btn btn-success btn-sm mt-2">Go to users</Link>
            </div>
          )}
          {!preview && !result && (
            <div className="card"><div className="card-body text-center text-secondary py-5">
              <i className="bi bi-table fs-1 d-block mb-2 opacity-50" />Choose a file to see a validation preview here.
            </div></div>
          )}
          {preview && (
            <div className="card">
              <div className="card-header d-flex flex-wrap gap-2 align-items-center">
                <span>3. Review</span>
                <span className="badge text-bg-light">{preview.totalRows} rows</span>
                <span className="badge text-bg-success">{preview.validRows} valid</span>
                <span className={`badge ${preview.invalidRows ? 'text-bg-danger' : 'text-bg-light'}`}>{preview.invalidRows} with errors</span>
                <select className="form-select form-select-sm w-auto ms-auto" value={filter} onChange={(e) => setFilter(e.target.value)} aria-label="Row filter">
                  <option value="all">All rows</option><option value="invalid">Errors only</option><option value="valid">Valid only</option>
                </select>
              </div>
              {preview.fileErrors.length > 0 && (
                <div className="alert alert-warning m-3 mb-0">{preview.fileErrors.map((e) => <div key={e}>{e}</div>)}</div>
              )}
              <div className="table-responsive" style={{ maxHeight: 480 }}>
                <table className="table table-sm align-middle mb-0">
                  <thead className="sticky-top bg-white"><tr><th>Row</th><th>User ID</th><th>Name</th><th>Email</th><th>Mobile</th><th>Team</th><th>Role</th><th>Result</th></tr></thead>
                  <tbody>
                    {rows.map((r) => (
                      <tr key={r.rowNumber} className={r.errors.length ? 'table-danger' : ''}>
                        <td>{r.rowNumber}</td><td>{r.userName}</td><td>{r.name}</td><td className="text-break">{r.email}</td><td>{r.mobile}</td><td>{r.team}</td><td>{r.role}</td>
                        <td className="small">
                          {r.errors.length === 0 ? <span className="text-success"><i className="bi bi-check-circle me-1" />Valid</span>
                            : r.errors.map((e) => <div key={e} className="text-danger">{e}</div>)}
                          {r.warnings.map((w) => <div key={w} className="text-warning-emphasis">{w}</div>)}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              <div className="card-footer bg-white d-flex flex-wrap gap-2 justify-content-end">
                {preview.invalidRows > 0 && <button className="btn btn-outline-danger btn-sm" onClick={downloadReport}><i className="bi bi-file-earmark-arrow-down me-1" />Download error report</button>}
                <button className="btn btn-primary btn-sm" disabled={!preview.validRows || !!busy} onClick={commit}>
                  {busy === 'commit' && <span className="spinner-border spinner-border-sm me-1" />}Import {preview.validRows} valid user(s)
                </button>
              </div>
            </div>
          )}
        </div>
      </div>
    </>
  );
}
