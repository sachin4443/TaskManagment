# ToDo Report — Task Management System

A production-ready task management application for teams.

| Layer     | Technology                                                    |
|-----------|---------------------------------------------------------------|
| Backend   | ASP.NET Core Web API (**.NET 10 LTS**), EF Core 10, JWT authentication |
| Database  | PostgreSQL (Npgsql EF Core provider 10), automatic migrations at startup |
| Frontend  | React 18 + Vite 5 + Bootstrap 5 + Chart.js                    |
| Email     | MailKit 5 (SMTP), editable templates, background delivery queue |
| Excel     | ClosedXML (user import, exports)                              |
| Tests     | xUnit + `WebApplicationFactory` (API), Vitest + Testing Library (UI) |

During development **one command** starts the API and the React dev server. In production the React
build is published into the API's `wwwroot`, so ASP.NET Core serves the SPA and the API as **one deployable application**.

---

## Features

- **Authentication** — login (User ID or email), logout / sign-out everywhere, forgot & reset password (single-use, expiring links),
  self-registration with **admin approval** (pending, rejected and deactivated users cannot log in), account lockout after 5 failed attempts,
  rate limiting on credential endpoints.
- **First-run setup wizard** — when no Root Admin exists the app asks for User ID, name, email and password. No default credentials exist anywhere.
- **User management** — create, edit, approve/reject, deactivate/reactivate, set password, email a set-password link, delete (if no history),
  export to Excel, **Excel import with validation preview, per-row errors and a downloadable error report**.
- **Teams** — team leads, members, team-wise open/completed/overdue tracking, add/remove members.
- **Roles & permissions** — module-wise rights **View, Add, Edit, Delete, Approve, Export, Assign** for Users, Teams, Roles, Tasks, Reports,
  Email Settings, Site Settings and Audit Logs. Root Admin creates roles (e.g. admins) and can grant extra per-user rights.
  Privilege escalation is blocked (non-root users can only assign roles whose rights they hold themselves).
- **Tasks** — create, assign, reassign, prioritize (Low/Medium/High/Critical), statuses *New, Assigned, In Progress, On Hold, In Review,
  Completed, Cancelled*, progress %, comments, work updates, history, archive/restore, permanent delete, bulk archive, Excel export.
- **Employee panel** — “My Tasks” with counters, status/progress updates, work updates and **attachments of any common file type**
  (executables and scripts are blocked; files are stored outside the web root and downloaded only through authorized endpoints).
- **Deadlines & reminders** — in-app notifications for upcoming deadlines and overdue tasks plus configurable email reminders
  (lead time, repeat interval, on/off).
- **Email settings** — SMTP host/port/security/credentials (password encrypted at rest), sender, reply-to, admin recipients, default CC,
  per-event templates with placeholders, per-event enable/disable, extra recipients and CC, live preview, test email, delivery log.
- **Performance dashboard** — totals, completed, pending, overdue, completion % and on-time %, status & priority charts, weekly trend,
  team-wise and employee-wise tables, workload (open tasks weighted by priority), Excel export.
- **Site settings** — application name (default **ToDo Report**), logo, favicon, footer text, self-registration switch.
- **Audit logs** — logins, failed logins, user/role/team/task/settings changes, uploads, exports; searchable and exportable.
- Responsive, light, professional UI that works on phones, tablets and desktops.

---

## Prerequisites

| Tool | Version |
|------|---------|
| [.NET SDK](https://dotnet.microsoft.com/download/dotnet/10.0) | 10.0 (LTS) — pinned by `global.json` (10.0.100, latest feature band) |
| [Node.js](https://nodejs.org/) | 18 or newer (20/22 LTS recommended) |
| [PostgreSQL](https://www.postgresql.org/download/) | 13 or newer |
| Production server (IIS) | Windows Server 2016+ with IIS 10 and the **.NET 10 Hosting Bundle** |

## Installation

```bash
git clone https://github.com/sachin4443/TaskManagment.git
```

```bash
cd TaskManagment
```

```bash
npm run setup
```

`npm run setup` installs the root tooling (`concurrently`), the React client packages, the local `dotnet-ef` tool and restores NuGet packages.

### Configure the database connection (never committed)

Create `src/TodoReport.Api/appsettings.Local.json` (it is git-ignored) from the example:

```bash
cp src/TodoReport.Api/appsettings.Local.example.json src/TodoReport.Api/appsettings.Local.json
```

Then edit it and put in your PostgreSQL password:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Host=localhost;Port=5432;Database=TodoReport;Username=postgres;Password=YOUR_PASSWORD;Maximum Pool Size=100;Minimum Pool Size=5;Connection Idle Lifetime=300;Command Timeout=60;Keepalive=30"
  },
  "App": { "DisplayTimeZone": "Asia/Kolkata" }
}
```

Alternatively use an environment variable (takes precedence over the file):

```bash
export ConnectionStrings__DefaultConnection="Host=localhost;Port=5432;Database=TodoReport;Username=postgres;Password=YOUR_PASSWORD"
```

The database itself is created automatically; the PostgreSQL user only needs permission to create databases (or create an empty `TodoReport` database first).

## Running in development (one command)

```bash
npm run dev
```

This starts, side by side:

- **API** — `dotnet watch` on <http://localhost:5000> (applies EF Core migrations on startup, hot reload)
- **Web** — Vite on <http://localhost:5173> (proxies `/api` to the API)

Open **<http://localhost:5173>**. On the very first run you are taken to the **setup wizard** to create the Root Admin.

## Running tests

```bash
npm test
```

Runs the backend integration tests (`dotnet test`, in-memory database — no PostgreSQL needed) and the frontend unit tests (Vitest).

## Production build (single application)

```bash
npm run publish:iis
```

This runs `dotnet publish -p:PublishProfile=IIS` (Release, framework-dependent, `net10.0`). The publish step automatically runs
`npm ci && npm run build` in `client/` and copies the React build into `wwwroot`, so the output folder **`publish/iis`** contains the
whole application: API, SPA and an IIS-ready `web.config`. `appsettings.Local.json` and `App_Data` are never included.

`npm run publish` produces the same application in `publish/app` for non-IIS hosting
(e.g. `dotnet TodoReport.Api.dll` behind Nginx, or a Windows/Linux service).

## Deploying to IIS (production)

The app runs **in-process** inside the IIS worker process using the ASP.NET Core Module V2.

### 1. Prepare the server (once)

1. Enable IIS (Server Manager → *Web Server (IIS)*). Optional but recommended: the *Application Initialization* feature.
2. Install the **ASP.NET Core 10.0 Runtime – Windows Hosting Bundle** from <https://dotnet.microsoft.com/download/dotnet/10.0>,
   then restart IIS (`net stop was /y` and `net start w3svc`), or reboot.
3. Make sure PostgreSQL is reachable from the server.

### 2. Create the site

1. Copy the contents of `publish/iis` to a folder, e.g. `C:\inetpub\TodoReport`.
2. In IIS Manager create an **Application Pool** `TodoReport`:
   - *.NET CLR version*: **No Managed Code**; *Managed pipeline*: Integrated.
   - Advanced settings → *Start Mode*: **AlwaysRunning**, *Idle Time-out*: **0** (keeps deadline reminders and the email queue running).
3. Create a **Website** (or an application under an existing site) pointing to `C:\inetpub\TodoReport`, using the `TodoReport` pool,
   with an **HTTPS binding** and a valid certificate. On the site/application set *Preload Enabled* = **True**.
4. Give the application pool identity **Modify** rights on the `App_Data` folder (it stores uploads, branding, the JWT signing key and
   data-protection keys) and on `logs` if you enable stdout logging:

   ```powershell
   mkdir C:\inetpub\TodoReport\App_Data, C:\inetpub\TodoReport\logs -Force
   icacls C:\inetpub\TodoReport\App_Data /grant "IIS AppPool\TodoReport:(OI)(CI)M"
   icacls C:\inetpub\TodoReport\logs /grant "IIS AppPool\TodoReport:(OI)(CI)M"
   ```

### 3. Configure secrets (never in source control)

Set the connection string on the server, either as a **machine/app-pool environment variable** or in a server-only
`C:\inetpub\TodoReport\appsettings.Local.json` (same format as `appsettings.Local.example.json`, and readable only by administrators and the pool identity).
Environment variable example (applies to the pool after an IIS restart):

```powershell
[Environment]::SetEnvironmentVariable("ConnectionStrings__DefaultConnection", "Host=dbserver;Port=5432;Database=TodoReport;Username=todo_app;Password=***;Maximum Pool Size=100;Minimum Pool Size=5;Connection Idle Lifetime=300;Command Timeout=60;Keepalive=30", "Machine")
```

Alternatively add `<environmentVariable>` entries inside `<aspNetCore>` in the **deployed** `web.config` on the server
(do not commit secrets to the repository copy). `ASPNETCORE_ENVIRONMENT` is already set to `Production` there.

### 4. Start & verify

- Browse to `https://your-host/api/health` → `{"status":"ok"}`, then open the site. On an empty database the setup wizard appears;
  on an existing database migrations are checked and only pending ones are applied — data is preserved.
- Set **Email Settings → Application URL** to the public HTTPS address so email links are correct.
- Troubleshooting a start-up failure (HTTP 500.30/500.31): set `stdoutLogEnabled="true"` in the deployed `web.config`,
  recycle the pool, and read `logs\stdout_*.log`; also check the Windows *Application* event log.

### What the bundled `web.config` does

| Setting | Why |
|---------|-----|
| `hostingModel="inprocess"` | Best performance; ASP.NET Core 10 runs inside `w3wp.exe` |
| `requestLimits maxAllowedContentLength="272629760"` | Allows multi-file attachment uploads (IIS default is 30 MB); the app also sets `IISServerOptions.MaxRequestBodySize` |
| removes `WebDAVModule` / `WebDAV` handler | WebDAV otherwise blocks `PUT`/`DELETE` API calls with HTTP 405 |
| `ASPNETCORE_ENVIRONMENT=Production` | Production error handling, HSTS |
| `removeServerHeader`, removes `X-Powered-By` | Less server fingerprinting |

### Updating a deployed site

1. Copy an `app_offline.htm` file into the site folder (IIS stops the app and releases file locks).
2. Copy the new `publish/iis` contents over the old ones — **keep `App_Data`, `logs` and any server-side `appsettings.Local.json`**.
3. Delete `app_offline.htm`. Pending EF Core migrations are applied automatically on first start.

**Back up the database and `App_Data` before every upgrade.**

### Other hosting

The `publish/app` output runs anywhere ASP.NET Core 10 runs (`ASPNETCORE_URLS=http://0.0.0.0:8080 dotnet TodoReport.Api.dll`).
Behind Nginx/a load balancer that sets `X-Forwarded-*`, enable `ForwardedHeaders__Enabled=true` (and list the proxy IPs in
`ForwardedHeaders:KnownProxies`). Do **not** enable it under IIS — IIS already provides the real client address.

## Upgrading an existing installation from .NET 8

Version 1.1 moves the application to **.NET 10 LTS** (EF Core 10, Npgsql 10, MailKit 5, ClosedXML 0.105). The database schema is
**unchanged** — no new migration was required and the existing `__ef_migrations_history` entry stays as-is; do not drop or recreate
the database. Steps:

1. Install the .NET 10 SDK on build machines and the **.NET 10 Hosting Bundle** on the IIS server (it can coexist with .NET 8).
2. Back up PostgreSQL and the `App_Data` folder.
3. `git pull`, `npm run setup` (restores the `dotnet-ef` 10 tool), `npm run publish:iis`, then deploy as in *Updating a deployed site*.
4. Keep the existing `App_Data/keys` folder so users stay signed in and the stored SMTP password can still be decrypted.

Behaviour change: `X-Forwarded-*` headers are now ignored unless `ForwardedHeaders:Enabled=true`
(previously they were always trusted, which allowed client IP spoofing).

## Configuration reference

| Key | Default | Purpose |
|-----|---------|---------|
| `ConnectionStrings:DefaultConnection` | *(required)* | PostgreSQL connection string |
| `Database:MigrateOnStartup` | `true` | Apply pending EF Core migrations at startup |
| `Jwt:Key` | auto-generated | Token signing key (Base64 or text, ≥ 32 bytes) |
| `Jwt:ExpiryMinutes` | `480` | Session length |
| `Storage:Root` | `App_Data` | Uploads, branding and keys |
| `Storage:MaxUploadBytes` | `26214400` (25 MB) | Per-file upload limit |
| `App:DisplayTimeZone` | `UTC` | Time zone used for dates in emails |
| `Reminders:Enabled` / `Reminders:IntervalMinutes` | `true` / `15` | Background reminder scan |
| `RateLimiting:AuthPermitPerMinute` | `20` | Login/registration attempts per IP per minute |
| `ForwardedHeaders:Enabled` | `false` | Trust `X-Forwarded-For/Proto` (only behind a reverse proxy, not under IIS) |
| `ForwardedHeaders:KnownProxies` | `[]` | Proxy IPs allowed to send forwarded headers (empty = any, when enabled) |

Any key can be set through environment variables using `__` as separator (e.g. `Storage__Root=/var/todo-data`).

## Useful scripts

| Command | Description |
|---------|-------------|
| `npm run dev` | API + web with hot reload |
| `npm run build` | Build the client and the API (Release) |
| `npm test` | All tests |
| `npm run publish:iis` | IIS-ready deployable app (API + SPA + web.config) in `./publish/iis` |
| `npm run publish` | Same application for non-IIS hosting in `./publish/app` |
| `npm run migrations:add -- <Name>` | Create a new EF Core migration |

## Project structure

```
TaskManagment/
├── package.json                  # one-command dev/test/publish scripts
├── TodoReport.sln
├── global.json                   # pins the .NET 10 SDK
├── src/TodoReport.Api/           # ASP.NET Core 10 Web API (+ serves SPA in production)
│   ├── web.config                # IIS (ASP.NET Core Module V2, in-process)
│   ├── Properties/PublishProfiles/IIS.pubxml
│   ├── Controllers/              # REST endpoints per module
│   ├── Contracts/                # request/response DTOs
│   ├── Data/                     # DbContext, seeding, EF Core migrations
│   ├── Domain/                   # entities, enums, permission catalog
│   ├── Infrastructure/           # current user, permission filters, errors, options
│   └── Services/                 # business logic, email, reminders, import, reports, files
├── client/                       # React + Vite + Bootstrap SPA
│   └── src/{api,components,context,pages,utils}
├── tests/TodoReport.Tests/       # xUnit integration tests
└── docs/IMPLEMENTATION_GUIDE.md  # architecture & implementation details
```

An illustrated end-user manual for employees, team leads and administrators is in **[docs/ToDo-Report-User-Guide.pdf](docs/ToDo-Report-User-Guide.pdf)**.

See **[docs/IMPLEMENTATION_GUIDE.md](docs/IMPLEMENTATION_GUIDE.md)** for architecture, security model, data model, API reference and extension guidance.
