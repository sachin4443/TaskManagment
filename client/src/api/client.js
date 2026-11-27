const TOKEN_KEY = 'todo-report.token';

export const tokenStore = {
  get: () => {
    try { return localStorage.getItem(TOKEN_KEY); } catch { return null; }
  },
  set: (t) => {
    try { t ? localStorage.setItem(TOKEN_KEY, t) : localStorage.removeItem(TOKEN_KEY); } catch { /* ignore */ }
  },
};

export class ApiError extends Error {
  constructor(message, status, data) {
    super(message);
    this.status = status;
    this.data = data;
  }
}

let unauthorizedHandler = null;
export const onUnauthorized = (fn) => { unauthorizedHandler = fn; };

/** Extracts a friendly message from ASP.NET Core error payloads (custom { message } or ValidationProblemDetails). */
export function errorMessage(data, fallback) {
  if (!data) return fallback;
  if (typeof data === 'string') return data || fallback;
  if (data.errors && typeof data.errors === 'object') {
    const msgs = Object.values(data.errors).flat().filter(Boolean);
    if (msgs.length) return msgs.join(' ');
  }
  return data.message || data.title || fallback;
}

function buildUrl(path, params) {
  const url = path.startsWith('/api') ? path : `/api${path}`;
  if (!params) return url;
  const qs = new URLSearchParams();
  Object.entries(params).forEach(([k, v]) => {
    if (v === undefined || v === null || v === '') return;
    qs.append(k, v);
  });
  const s = qs.toString();
  return s ? `${url}?${s}` : url;
}

async function request(method, path, { body, params, raw = false, signal } = {}) {
  const headers = {};
  const token = tokenStore.get();
  if (token) headers.Authorization = `Bearer ${token}`;
  let payload;
  if (body instanceof FormData) payload = body;
  else if (body !== undefined) {
    headers['Content-Type'] = 'application/json';
    payload = JSON.stringify(body);
  }

  const res = await fetch(buildUrl(path, params), { method, headers, body: payload, signal });
  if (raw && res.ok) return res;

  const text = res.status === 204 ? '' : await res.text();
  let data = null;
  if (text) {
    try { data = JSON.parse(text); } catch { data = text; }
  }
  if (!res.ok) {
    if (res.status === 401 && token && unauthorizedHandler) unauthorizedHandler();
    const fallback = res.status === 403 ? 'You do not have permission to perform this action.'
      : res.status === 429 ? 'Too many requests. Please wait a moment and try again.'
      : `Request failed (${res.status}).`;
    throw new ApiError(errorMessage(data, fallback), res.status, data);
  }
  return data;
}

export const api = {
  get: (path, params, opts) => request('GET', path, { params, ...opts }),
  post: (path, body, opts) => request('POST', path, { body, ...opts }),
  put: (path, body, opts) => request('PUT', path, { body, ...opts }),
  del: (path, opts) => request('DELETE', path, opts),

  /** Downloads a protected file (sends the bearer token) and saves it with the server-provided name. */
  async download(path, params, fallbackName = 'download', method = 'GET', body) {
    const res = await request(method, path, { params, raw: true, body });
    const blob = await res.blob();
    const cd = res.headers.get('Content-Disposition') || '';
    const match = /filename\*=UTF-8''([^;]+)/i.exec(cd) || /filename="?([^";]+)"?/i.exec(cd);
    const name = match ? decodeURIComponent(match[1]) : fallbackName;
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = name;
    document.body.appendChild(a);
    a.click();
    a.remove();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
  },

  /** Fetches a protected file as an object URL (e.g. image preview). Caller must revoke it. */
  async blobUrl(path, params) {
    const res = await request('GET', path, { params, raw: true });
    return URL.createObjectURL(await res.blob());
  },
};
