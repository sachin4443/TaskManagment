# ToDo Report — Task Management System

A production-ready task management application for teams.

| Layer     | Technology                                                    |
|-----------|---------------------------------------------------------------|
| Backend   | ASP.NET Core Web API (.NET 8), EF Core 8, JWT authentication  |
| Database  | PostgreSQL (Npgsql provider), automatic migrations at startup |
| Frontend  | React 18 + Vite 5 + Bootstrap 5 + Chart.js                    |
| Email     | MailKit (SMTP), editable templates, background delivery queue |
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
| [.NET SDK](https://dotnet.microsoft.com/download) | 8.0 or newer |
| [Node.js](https://nodejs.org/) | 18 or newer (20/22 LTS recommended) |
| [PostgreSQL](https://www.postgresql.org/download/) | 13 or newer |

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

## Production build & deployment (single application)

```bash
npm run publish
```

This runs `dotnet publish -c Release -o publish`, which automatically executes `npm ci && npm run build` in `client/`
and copies the build into `publish/wwwroot`. Deploy the `publish` folder and start it:

```bash
cd publish && ASPNETCORE_URLS=http://0.0.0.0:8080 ConnectionStrings__DefaultConnection="Host=...;Password=..." dotnet TodoReport.Api.dll
```

Production notes:

- Put the app behind HTTPS (IIS, Nginx, Caddy, Azure App Service…). Forwarded headers are honoured.
- Persist the `App_Data` folder (uploads, branding, JWT signing key, data-protection keys) — or point `Storage__Root` to a persistent path.
- Optionally set `Jwt__Key` (≥ 32 bytes) — otherwise a random key is generated once and stored in `App_Data/keys`.
- Set **Email Settings → Application URL** so links in emails point to your public address.
- `appsettings.Local.json` is never copied into the publish output — supply secrets via environment variables or a local file on the server.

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

Any key can be set through environment variables using `__` as separator (e.g. `Storage__Root=/var/todo-data`).

## Useful scripts

| Command | Description |
|---------|-------------|
| `npm run dev` | API + web with hot reload |
| `npm run build` | Build the client and the API (Release) |
| `npm test` | All tests |
| `npm run publish` | Single deployable app in `./publish` |
| `npm run migrations:add -- <Name>` | Create a new EF Core migration |

## Project structure

```
TaskManagment/
├── package.json                  # one-command dev/test/publish scripts
├── TodoReport.sln
├── src/TodoReport.Api/           # ASP.NET Core Web API (+ serves SPA in production)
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

See **[docs/IMPLEMENTATION_GUIDE.md](docs/IMPLEMENTATION_GUIDE.md)** for architecture, security model, data model, API reference and extension guidance.
