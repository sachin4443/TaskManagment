import { useState } from 'react';
import { Link } from 'react-router-dom';
import { api } from '../api/client';
import { useAsync } from '../components/hooks';
import { EmptyState, ErrorAlert, PageHeader, Pagination, Spinner, StatCard } from '../components/ui';
import { TaskTable } from './TasksPage';

const TABS = [
  { key: 'open', label: 'Open', params: { status: 'New,Assigned,InProgress,OnHold,InReview', sort: 'due' } },
  { key: 'overdue', label: 'Overdue', params: { overdue: true, sort: 'due' } },
  { key: 'review', label: 'In review', params: { status: 'InReview' } },
  { key: 'done', label: 'Completed', params: { status: 'Completed', sort: 'updated' } },
  { key: 'all', label: 'All', params: {} },
];

/** Employee panel: tasks assigned to the current user. */
export default function MyTasksPage() {
  const [tab, setTab] = useState('open');
  const [page, setPage] = useState(1);
  const summary = useAsync(() => api.get('/tasks/my-summary'), []);
  const current = TABS.find((t) => t.key === tab);
  const { data, loading, error, reload } = useAsync(
    () => api.get('/tasks', { scope: 'assigned', page, pageSize: 20, ...current.params }), [tab, page]);
  const s = summary.data;

  return (
    <>
      <PageHeader title="My Tasks" icon="bi-person-check" subtitle="Tasks assigned to you — update status, progress and submit work updates." />
      {s && (
        <div className="row g-3 mb-3">
          <div className="col-6 col-lg-3"><StatCard icon="bi-hourglass-split" label="Open" value={s.open} onClick={() => setTab('open')} /></div>
          <div className="col-6 col-lg-3"><StatCard icon="bi-exclamation-octagon" color="danger" label="Overdue" value={s.overdue} onClick={() => setTab('overdue')} /></div>
          <div className="col-6 col-lg-3"><StatCard icon="bi-alarm" color="warning" label="Due in 3 days" value={s.dueSoon} /></div>
          <div className="col-6 col-lg-3"><StatCard icon="bi-check2-circle" color="success" label="Completed" value={s.completed} onClick={() => setTab('done')} /></div>
        </div>
      )}
      <ul className="nav nav-pills mb-3 flex-nowrap overflow-auto">
        {TABS.map((t) => (
          <li className="nav-item" key={t.key}>
            <button className={`nav-link text-nowrap ${tab === t.key ? 'active' : ''}`} onClick={() => { setTab(t.key); setPage(1); }}>{t.label}</button>
          </li>
        ))}
      </ul>
      <ErrorAlert error={error} onRetry={reload} />
      <div className="card">
        {loading && !data ? <Spinner /> : data?.items.length === 0 ? (
          <EmptyState icon="bi-emoji-smile" title="No tasks here">Nice work! <Link to="/tasks">Browse all tasks</Link></EmptyState>
        ) : data && <TaskTable items={data.items} showAssignee={false} />}
      </div>
      {data && <Pagination page={page} pageSize={data.pageSize} total={data.total} onChange={setPage} />}
    </>
  );
}
