const ACTIONS = ['View', 'Add', 'Edit', 'Delete', 'Approve', 'Export', 'Assign'];

/**
 * Module × action checkbox grid. `value` is { Module: ['View', ...] }.
 * `inherited` (optional) shows rights coming from the role as locked checks.
 */
export default function PermissionMatrix({ modules, value, onChange, inherited = {}, readOnly = false }) {
  const has = (m, a) => (value[m] || []).includes(a);
  const toggle = (m, a) => {
    const cur = new Set(value[m] || []);
    if (cur.has(a)) cur.delete(a); else cur.add(a);
    if (a !== 'View' && cur.has(a)) cur.add('View');
    if (a === 'View' && !cur.has('View')) cur.clear();
    onChange({ ...value, [m]: [...cur] });
  };
  const toggleRow = (m, supported) => {
    const all = supported.every((a) => has(m, a) || (inherited[m] || []).includes(a));
    onChange({ ...value, [m]: all ? [] : [...supported] });
  };

  return (
    <div className="table-responsive">
      <table className="table table-sm align-middle permission-matrix mb-0">
        <thead>
          <tr>
            <th>Module</th>
            {ACTIONS.map((a) => <th key={a} className="text-center">{a}</th>)}
            {!readOnly && <th className="text-center">All</th>}
          </tr>
        </thead>
        <tbody>
          {modules.map((m) => (
            <tr key={m.key}>
              <td className="fw-medium text-nowrap">{m.name}</td>
              {ACTIONS.map((a) => {
                const supported = m.actions.includes(a);
                const fromRole = (inherited[m.key] || []).includes(a);
                return (
                  <td key={a} className="text-center">
                    {supported ? (
                      <input type="checkbox" className="form-check-input" aria-label={`${m.name} ${a}`}
                        checked={fromRole || has(m.key, a)} disabled={readOnly || fromRole}
                        title={fromRole ? 'Granted by role' : undefined}
                        onChange={() => toggle(m.key, a)} />
                    ) : <span className="text-body-tertiary">—</span>}
                  </td>
                );
              })}
              {!readOnly && (
                <td className="text-center">
                  <button type="button" className="btn btn-link btn-sm p-0" onClick={() => toggleRow(m.key, m.actions)}>toggle</button>
                </td>
              )}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
