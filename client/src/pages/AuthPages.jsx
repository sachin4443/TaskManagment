import { useEffect, useState } from 'react';
import { Link, Navigate, useLocation, useNavigate, useSearchParams } from 'react-router-dom';
import { api } from '../api/client';
import { useAuth } from '../context/AuthContext';
import { useSite } from '../context/SiteContext';
import { Brand } from '../components/Layout';
import { SubmitButton } from '../components/ui';
import { passwordProblems } from '../utils/format';

export function AuthLayout({ title, subtitle, children, wide = false }) {
  const { site } = useSite();
  return (
    <div className="auth-page">
      <div className={`auth-card card shadow-sm ${wide ? 'wide' : ''}`}>
        <div className="card-body p-4 p-md-5">
          <div className="mb-4"><Brand /></div>
          <h1 className="h4 mb-1">{title}</h1>
          {subtitle && <p className="text-secondary mb-4">{subtitle}</p>}
          {children}
        </div>
      </div>
      <div className="text-center text-secondary small mt-3">{site.footerText || `© ${new Date().getFullYear()} ${site.appName}`}</div>
    </div>
  );
}

export function PasswordInput({ value, onChange, id, autoComplete = 'current-password', showPolicy = false, label = 'Password', ...rest }) {
  const [show, setShow] = useState(false);
  const problems = showPolicy && value ? passwordProblems(value) : [];
  return (
    <div className="mb-3">
      <label className="form-label" htmlFor={id}>{label}</label>
      <div className="input-group">
        <input id={id} type={show ? 'text' : 'password'} className="form-control" value={value}
          onChange={(e) => onChange(e.target.value)} autoComplete={autoComplete} required {...rest} />
        <button type="button" className="btn btn-outline-secondary" onClick={() => setShow((s) => !s)} aria-label={show ? 'Hide password' : 'Show password'}>
          <i className={`bi ${show ? 'bi-eye-slash' : 'bi-eye'}`} />
        </button>
      </div>
      {showPolicy && (
        <div className={`form-text ${problems.length ? 'text-danger' : value ? 'text-success' : ''}`}>
          {value && !problems.length ? <><i className="bi bi-check-circle me-1" />Strong enough</> : `Use at least 8 characters with upper & lower case letters and a digit.`}
        </div>
      )}
    </div>
  );
}

const Alert = ({ error, success }) => (
  <>
    {error && <div className="alert alert-danger py-2" role="alert"><i className="bi bi-exclamation-circle me-2" />{error}</div>}
    {success && <div className="alert alert-success py-2" role="status"><i className="bi bi-check-circle me-2" />{success}</div>}
  </>
);

/** Redirects to /setup when the application has no Root Admin yet. */
export function useSetupStatus() {
  const [status, setStatus] = useState(null);
  useEffect(() => { api.get('/setup/status').then(setStatus).catch(() => setStatus({ needsSetup: false })); }, []);
  return status;
}

export function SetupPage() {
  const status = useSetupStatus();
  const { acceptLogin } = useAuth();
  const navigate = useNavigate();
  const [form, setForm] = useState({ userName: '', name: '', email: '', password: '', confirm: '' });
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const set = (k) => (e) => setForm((f) => ({ ...f, [k]: e.target ? e.target.value : e }));

  if (status && !status.needsSetup) return <Navigate to="/login" replace />;

  const submit = async (e) => {
    e.preventDefault();
    setError('');
    if (passwordProblems(form.password).length) return setError('Password does not meet the policy.');
    if (form.password !== form.confirm) return setError('Passwords do not match.');
    setBusy(true);
    try {
      const res = await api.post('/setup', { userName: form.userName, name: form.name, email: form.email, password: form.password });
      acceptLogin(res);
      navigate('/', { replace: true });
    } catch (err) {
      setError(err.message);
    } finally {
      setBusy(false);
    }
  };

  return (
    <AuthLayout title="Welcome! Let's set things up" subtitle="Create the Root Admin account. This wizard is shown only once." wide>
      <div className="alert alert-info small"><i className="bi bi-shield-check me-2" />The Root Admin has full control, including roles and permissions. Choose a strong password and keep it safe.</div>
      <Alert error={error} />
      <form onSubmit={submit} noValidate={false}>
        <div className="row g-3">
          <div className="col-md-6">
            <label className="form-label" htmlFor="s-user">User ID</label>
            <input id="s-user" className="form-control" value={form.userName} onChange={set('userName')} required minLength={3} maxLength={64}
              pattern="[A-Za-z0-9._\-]{3,64}" title="3-64 letters, digits, dot, underscore or dash" autoComplete="username" />
          </div>
          <div className="col-md-6">
            <label className="form-label" htmlFor="s-name">Full name</label>
            <input id="s-name" className="form-control" value={form.name} onChange={set('name')} required minLength={2} maxLength={150} />
          </div>
          <div className="col-12">
            <label className="form-label" htmlFor="s-email">Email</label>
            <input id="s-email" type="email" className="form-control" value={form.email} onChange={set('email')} required autoComplete="email" />
          </div>
          <div className="col-md-6"><PasswordInput id="s-pw" value={form.password} onChange={set('password')} autoComplete="new-password" showPolicy /></div>
          <div className="col-md-6"><PasswordInput id="s-pw2" label="Confirm password" value={form.confirm} onChange={set('confirm')} autoComplete="new-password" /></div>
        </div>
        <SubmitButton busy={busy} className="btn btn-primary w-100 mt-2">Create Root Admin & continue</SubmitButton>
      </form>
    </AuthLayout>
  );
}

export function LoginPage() {
  const status = useSetupStatus();
  const { login, user } = useAuth();
  const { site } = useSite();
  const navigate = useNavigate();
  const location = useLocation();
  const [form, setForm] = useState({ login: '', password: '' });
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');

  if (status?.needsSetup) return <Navigate to="/setup" replace />;
  if (user) return <Navigate to={location.state?.from?.pathname || '/'} replace />;

  const submit = async (e) => {
    e.preventDefault();
    setBusy(true);
    setError('');
    try {
      await login(form.login, form.password);
      navigate(location.state?.from?.pathname || '/', { replace: true });
    } catch (err) {
      setError(err.message);
    } finally {
      setBusy(false);
    }
  };

  return (
    <AuthLayout title="Sign in" subtitle="Welcome back! Sign in to continue.">
      <Alert error={error} />
      <form onSubmit={submit}>
        <div className="mb-3">
          <label className="form-label" htmlFor="l-login">User ID or email</label>
          <input id="l-login" className="form-control" value={form.login} autoFocus required autoComplete="username"
            onChange={(e) => setForm({ ...form, login: e.target.value })} />
        </div>
        <PasswordInput id="l-pw" value={form.password} onChange={(v) => setForm({ ...form, password: v })} />
        <div className="d-flex justify-content-end mb-3">
          <Link to="/forgot-password" className="small">Forgot password?</Link>
        </div>
        <SubmitButton busy={busy} className="btn btn-primary w-100">Sign in</SubmitButton>
      </form>
      {site.allowSelfRegistration && (
        <p className="text-center small mt-4 mb-0">New here? <Link to="/register">Create an account</Link></p>
      )}
    </AuthLayout>
  );
}

export function RegisterPage() {
  const { site } = useSite();
  const [teams, setTeams] = useState([]);
  const [form, setForm] = useState({ userName: '', name: '', email: '', mobile: '', teamId: '', password: '', confirm: '' });
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [done, setDone] = useState('');
  const set = (k) => (e) => setForm((f) => ({ ...f, [k]: e.target ? e.target.value : e }));

  useEffect(() => { api.get('/teams/public').then(setTeams).catch(() => {}); }, []);

  if (!site.allowSelfRegistration) {
    return <AuthLayout title="Registration closed" subtitle="Self-registration is disabled. Please contact your administrator."><Link to="/login">Back to sign in</Link></AuthLayout>;
  }

  const submit = async (e) => {
    e.preventDefault();
    setError('');
    if (passwordProblems(form.password).length) return setError('Password does not meet the policy.');
    if (form.password !== form.confirm) return setError('Passwords do not match.');
    setBusy(true);
    try {
      const res = await api.post('/auth/register', {
        userName: form.userName, name: form.name, email: form.email, mobile: form.mobile || null,
        teamId: form.teamId ? Number(form.teamId) : null, password: form.password,
      });
      setDone(res.message);
    } catch (err) {
      setError(err.message);
    } finally {
      setBusy(false);
    }
  };

  if (done) {
    return (
      <AuthLayout title="Registration submitted">
        <div className="text-center py-3">
          <i className="bi bi-hourglass-split display-5 text-warning" />
          <p className="mt-3">{done}</p>
          <Link to="/login" className="btn btn-primary">Back to sign in</Link>
        </div>
      </AuthLayout>
    );
  }

  return (
    <AuthLayout title="Create your account" subtitle="An administrator will review and approve your registration." wide>
      <Alert error={error} />
      <form onSubmit={submit}>
        <div className="row g-3">
          <div className="col-md-6">
            <label className="form-label" htmlFor="r-name">Full name</label>
            <input id="r-name" className="form-control" value={form.name} onChange={set('name')} required minLength={2} maxLength={150} />
          </div>
          <div className="col-md-6">
            <label className="form-label" htmlFor="r-user">User ID</label>
            <input id="r-user" className="form-control" value={form.userName} onChange={set('userName')} required
              pattern="[A-Za-z0-9._\-]{3,64}" title="3-64 letters, digits, dot, underscore or dash" autoComplete="username" />
          </div>
          <div className="col-md-6">
            <label className="form-label" htmlFor="r-email">Email</label>
            <input id="r-email" type="email" className="form-control" value={form.email} onChange={set('email')} required autoComplete="email" />
          </div>
          <div className="col-md-6">
            <label className="form-label" htmlFor="r-mobile">Mobile <span className="text-secondary">(optional)</span></label>
            <input id="r-mobile" type="tel" className="form-control" value={form.mobile} onChange={set('mobile')} pattern="\+?[0-9][0-9 \-]{6,19}" autoComplete="tel" />
          </div>
          <div className="col-12">
            <label className="form-label" htmlFor="r-team">Team <span className="text-secondary">(optional)</span></label>
            <select id="r-team" className="form-select" value={form.teamId} onChange={set('teamId')}>
              <option value="">— Select team —</option>
              {teams.map((t) => <option key={t.id} value={t.id}>{t.name}</option>)}
            </select>
          </div>
          <div className="col-md-6"><PasswordInput id="r-pw" value={form.password} onChange={set('password')} autoComplete="new-password" showPolicy /></div>
          <div className="col-md-6"><PasswordInput id="r-pw2" label="Confirm password" value={form.confirm} onChange={set('confirm')} autoComplete="new-password" /></div>
        </div>
        <SubmitButton busy={busy} className="btn btn-primary w-100 mt-2">Register</SubmitButton>
      </form>
      <p className="text-center small mt-4 mb-0">Already have an account? <Link to="/login">Sign in</Link></p>
    </AuthLayout>
  );
}

export function ForgotPasswordPage() {
  const [login, setLogin] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [done, setDone] = useState('');
  const submit = async (e) => {
    e.preventDefault();
    setBusy(true);
    setError('');
    try { setDone((await api.post('/auth/forgot-password', { login })).message); }
    catch (err) { setError(err.message); }
    finally { setBusy(false); }
  };
  return (
    <AuthLayout title="Forgot password" subtitle="Enter your User ID or email and we'll send you a reset link.">
      <Alert error={error} success={done} />
      {!done && (
        <form onSubmit={submit}>
          <div className="mb-3">
            <label className="form-label" htmlFor="f-login">User ID or email</label>
            <input id="f-login" className="form-control" value={login} onChange={(e) => setLogin(e.target.value)} required autoFocus />
          </div>
          <SubmitButton busy={busy} className="btn btn-primary w-100">Send reset link</SubmitButton>
        </form>
      )}
      <p className="text-center small mt-4 mb-0"><Link to="/login"><i className="bi bi-arrow-left me-1" />Back to sign in</Link></p>
    </AuthLayout>
  );
}

export function ResetPasswordPage() {
  const [params] = useSearchParams();
  const token = params.get('token') || '';
  const [pw, setPw] = useState('');
  const [confirm, setConfirm] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [done, setDone] = useState('');
  const submit = async (e) => {
    e.preventDefault();
    setError('');
    if (passwordProblems(pw).length) return setError('Password does not meet the policy.');
    if (pw !== confirm) return setError('Passwords do not match.');
    setBusy(true);
    try { setDone((await api.post('/auth/reset-password', { token, password: pw })).message); }
    catch (err) { setError(err.message); }
    finally { setBusy(false); }
  };
  if (!token) return <AuthLayout title="Invalid link" subtitle="This password link is missing its token."><Link to="/forgot-password">Request a new link</Link></AuthLayout>;
  return (
    <AuthLayout title="Choose a new password">
      <Alert error={error} success={done} />
      {done ? <Link to="/login" className="btn btn-primary w-100">Sign in</Link> : (
        <form onSubmit={submit}>
          <PasswordInput id="rp-pw" label="New password" value={pw} onChange={setPw} autoComplete="new-password" showPolicy />
          <PasswordInput id="rp-pw2" label="Confirm new password" value={confirm} onChange={setConfirm} autoComplete="new-password" />
          <SubmitButton busy={busy} className="btn btn-primary w-100">Save password</SubmitButton>
        </form>
      )}
    </AuthLayout>
  );
}
