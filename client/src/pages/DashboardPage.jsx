import { useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import {
  ArcElement, BarElement, CategoryScale, Chart as ChartJS, Filler, Legend, LinearScale, LineElement, PointElement, Tooltip,
} from 'chart.js';
import { Bar, Doughnut, Line } from 'react-chartjs-2';
import { api } from '../api/client';
import { useAuth } from '../context/AuthContext';
import { useToast } from '../context/ToastContext';
import { useAsync } from '../components/hooks';
import { EmptyState, ErrorAlert, PageHeader, PriorityBadge, ProgressBar, Spinner, StatCard, StatusBadge } from '../components/ui';
import { dueLabel, formatDate, statusLabel } from '../utils/format';

ChartJS.register(ArcElement, BarElement, CategoryScale, LinearScale, PointElement, LineElement, Tooltip, Legend, Filler);

const STATUS_COLORS = {
  New: '#94a3b8', Assigned: '#38bdf8', InProgress: '#2563eb', OnHold: '#f59e0b', InReview: '#8b5cf6', Completed: '#16a34a', Cancelled: '#334155',
};
const PRIORITY_COLORS = { Low: '#94a3b8', Medium: '#38bdf8', High: '#f59e0b', Critical: '#dc2626' };

const RANGES = [
  { key: 'all', label: 'All time' }, { key: '30', label: 'Last 30 days' }, { key: '90', label: 'Last 90 days' }, { key: '365', label: 'Last 12 months' },
];

const rateColor = (r) => (r >= 75 ? 'success' : r >= 40 ? 'warning' : 'danger');

export default function DashboardPage() {
  const { user, can } = useAuth();
  const toast = useToast();
  const navigate = useNavigate();
  const [teamId, setTeamId] = useState('');
  const [range, setRange] = useState('all');
  const [exporting, setExporting] = useState(false);

  const from = range === 'all' ? undefined : new Date(Date.now() - Number(range) * 86400000).toISOString();
  const params = { teamId: teamId || undefined, from };
  const teams = useAsync(() => api.get('/teams', { activeOnly: true }).catch(() => []), []);
  const { data, loading, error, reload } = useAsync(() => api.get('/reports/dashboard', params), [teamId, range]);

  const exportReport = async () => {
    setExporting(true);
    try { await api.download('/reports/export', params, 'performance-report.xlsx'); }
    catch (e) { toast.error(e.message); }
    finally { setExporting(false); }
  };

  const r = data?.report;
  const org = data?.scope === 'organization';
  const greeting = new Date().getHours() < 12 ? 'Good morning' : new Date().getHours() < 17 ? 'Good afternoon' : 'Good evening';
  const chartOpts = { responsive: true, maintainAspectRatio: false, plugins: { legend: { position: 'bottom', labels: { boxWidth: 12 } } } };

  return (
    <>
      <PageHeader title={`${greeting}, ${user?.name?.split(' ')[0]}`}
        subtitle={org ? 'Organization-wide performance overview' : 'Your tasks and the teams you lead'}>
        <select className="form-select form-select-sm w-auto" value={range} onChange={(e) => setRange(e.target.value)} aria-label="Date range">
          {RANGES.map((x) => <option key={x.key} value={x.key}>{x.label}</option>)}
        </select>
        {(teams.data?.length > 0) && (
          <select className="form-select form-select-sm w-auto" value={teamId} onChange={(e) => setTeamId(e.target.value)} aria-label="Team">
            <option value="">All teams</option>
            {teams.data.map((t) => <option key={t.id} value={t.id}>{t.name}</option>)}
          </select>
        )}
        {can('Reports', 'Export') && (
          <button className="btn btn-sm btn-outline-primary" onClick={exportReport} disabled={exporting}>
            {exporting ? <span className="spinner-border spinner-border-sm me-1" /> : <i className="bi bi-file-earmark-excel me-1" />}Export
          </button>
        )}
      </PageHeader>

      <ErrorAlert error={error} onRetry={reload} />
      {loading && !r && <Spinner />}
      {r && (
        <>
          <div className="row g-3 mb-3">
            <div className="col-6 col-md-4 col-xxl-2"><StatCard icon="bi-list-task" label="Total tasks" value={r.summary.total} onClick={() => navigate('/tasks')} /></div>
            <div className="col-6 col-md-4 col-xxl-2"><StatCard icon="bi-check2-circle" color="success" label="Completed" value={r.summary.completed} onClick={() => navigate('/tasks?status=Completed')} /></div>
            <div className="col-6 col-md-4 col-xxl-2"><StatCard icon="bi-hourglass-split" color="info" label="Pending" value={r.summary.pending} hint={`${r.summary.inProgress} in progress`} /></div>
            <div className="col-6 col-md-4 col-xxl-2"><StatCard icon="bi-exclamation-octagon" color="danger" label="Overdue" value={r.summary.overdue} onClick={() => navigate('/tasks?overdue=true')} /></div>
            <div className="col-6 col-md-4 col-xxl-2"><StatCard icon="bi-calendar-week" color="warning" label="Due in 7 days" value={r.summary.dueThisWeek} /></div>
            <div className="col-6 col-md-4 col-xxl-2"><StatCard icon="bi-graph-up-arrow" color={rateColor(r.summary.completionRate)} label="Completion" value={`${r.summary.completionRate}%`} hint={`On-time ${r.summary.onTimeRate}%`} /></div>
          </div>

          <div className="row g-3 mb-3">
            <div className="col-lg-4">
              <div className="card h-100"><div className="card-header">Tasks by status</div>
                <div className="card-body chart-box">
                  {r.summary.total === 0 ? <EmptyState icon="bi-pie-chart" title="No tasks yet" /> : (
                    <Doughnut options={{ ...chartOpts, cutout: '65%' }} data={{
                      labels: r.byStatus.map((s) => statusLabel(s.key)),
                      datasets: [{ data: r.byStatus.map((s) => s.count), backgroundColor: r.byStatus.map((s) => STATUS_COLORS[s.key]), borderWidth: 0 }],
                    }} />
                  )}
                </div>
              </div>
            </div>
            <div className="col-lg-8">
              <div className="card h-100"><div className="card-header">Weekly trend (created vs completed)</div>
                <div className="card-body chart-box">
                  <Line options={{ ...chartOpts, scales: { y: { beginAtZero: true, ticks: { precision: 0 } } } }} data={{
                    labels: r.trend.map((t) => t.week),
                    datasets: [
                      { label: 'Created', data: r.trend.map((t) => t.created), borderColor: '#2563eb', backgroundColor: 'rgba(37,99,235,.08)', fill: true, tension: 0.35 },
                      { label: 'Completed', data: r.trend.map((t) => t.completed), borderColor: '#16a34a', backgroundColor: 'rgba(22,163,74,.08)', fill: true, tension: 0.35 },
                    ],
                  }} />
                </div>
              </div>
            </div>
          </div>

          <div className="row g-3 mb-3">
            <div className="col-lg-7">
              <div className="card h-100"><div className="card-header">Workload by employee <small className="text-secondary">(open tasks weighted by priority)</small></div>
                <div className="card-body chart-box">
                  {r.employees.length === 0 ? <EmptyState icon="bi-bar-chart" title="No assigned tasks" /> : (
                    <Bar options={{ ...chartOpts, indexAxis: 'y', scales: { x: { stacked: true, beginAtZero: true, ticks: { precision: 0 } }, y: { stacked: true } } }} data={{
                      labels: r.employees.slice(0, 12).map((e) => e.name),
                      datasets: [
                        { label: 'Workload', data: r.employees.slice(0, 12).map((e) => e.workload), backgroundColor: '#2563eb', borderRadius: 4, maxBarThickness: 28 },
                        { label: 'Overdue tasks', data: r.employees.slice(0, 12).map((e) => e.overdue), backgroundColor: '#dc2626', borderRadius: 4, maxBarThickness: 28 },
                      ],
                    }} />
                  )}
                </div>
              </div>
            </div>
            <div className="col-lg-5">
              <div className="card h-100"><div className="card-header d-flex justify-content-between"><span>Upcoming & overdue</span><Link to="/tasks?sort=due" className="small">View all</Link></div>
                <div className="list-group list-group-flush">
                  {r.upcoming.length === 0 && <EmptyState icon="bi-calendar-check" title="Nothing due this week" />}
                  {r.upcoming.map((t) => (
                    <Link key={t.id} to={`/tasks/${t.id}`} className="list-group-item list-group-item-action">
                      <div className="d-flex justify-content-between gap-2">
                        <span className="fw-medium text-truncate">#{t.id} {t.title}</span>
                        <PriorityBadge priority={t.priority} />
                      </div>
                      <div className="d-flex justify-content-between small mt-1">
                        <span className="text-secondary text-truncate">{t.assignee || 'Unassigned'} · <StatusBadge status={t.status} /></span>
                        <span className={t.isOverdue ? 'text-danger fw-medium' : 'text-secondary'}>{dueLabel(t.dueDate)}</span>
                      </div>
                    </Link>
                  ))}
                </div>
              </div>
            </div>
          </div>

          {r.teams.length > 0 && (
            <div className="card mb-3"><div className="card-header">Team performance</div>
              <div className="table-responsive">
                <table className="table table-hover align-middle mb-0">
                  <thead><tr><th>Team</th><th className="text-end">Members</th><th className="text-end">Total</th><th className="text-end">Completed</th><th className="text-end">Pending</th><th className="text-end">Overdue</th><th style={{ minWidth: 160 }}>Completion</th></tr></thead>
                  <tbody>
                    {r.teams.map((t) => (
                      <tr key={t.teamId ?? 'none'} className={t.teamId ? 'clickable' : ''} onClick={() => t.teamId && navigate(`/teams/${t.teamId}`)}>
                        <td className="fw-medium">{t.teamName}</td><td className="text-end">{t.members}</td><td className="text-end">{t.total}</td>
                        <td className="text-end text-success">{t.completed}</td><td className="text-end">{t.pending}</td>
                        <td className={`text-end ${t.overdue ? 'text-danger fw-semibold' : ''}`}>{t.overdue}</td>
                        <td><ProgressBar value={t.completionRate} showLabel /></td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          )}

          {r.employees.length > 0 && (
            <div className="card"><div className="card-header">Employee performance</div>
              <div className="table-responsive">
                <table className="table table-hover align-middle mb-0">
                  <thead><tr><th>Employee</th><th>Team</th><th className="text-end">Total</th><th className="text-end">Completed</th><th className="text-end">Pending</th><th className="text-end">Overdue</th><th className="text-end">Workload</th><th style={{ minWidth: 160 }}>Completion</th></tr></thead>
                  <tbody>
                    {r.employees.map((e) => (
                      <tr key={e.userId} className="clickable" onClick={() => navigate(`/tasks?assigneeId=${e.userId}`)}>
                        <td><div className="fw-medium">{e.name}</div><div className="small text-secondary">{e.userName}</div></td>
                        <td>{e.teamName || <span className="text-secondary">—</span>}</td>
                        <td className="text-end">{e.total}</td><td className="text-end text-success">{e.completed}</td><td className="text-end">{e.pending}</td>
                        <td className={`text-end ${e.overdue ? 'text-danger fw-semibold' : ''}`}>{e.overdue}</td>
                        <td className="text-end">{e.workload}</td>
                        <td><ProgressBar value={e.completionRate} showLabel /></td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          )}
          <div className="small text-secondary mt-3">Updated {formatDate(new Date())}</div>
        </>
      )}
    </>
  );
}
