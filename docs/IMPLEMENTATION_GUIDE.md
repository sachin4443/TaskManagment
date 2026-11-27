# ToDo Report — Implementation Guide

This guide explains how the application is built, why it is built that way, and how to extend it safely.
For installation and running instructions see the [README](../README.md).

---

## 1. Architecture overview

```
 Browser (React SPA)
   │  fetch /api/*  (Authorization: Bearer <JWT>)
   ▼
 ASP.NET Core 10 (IIS in-process or Kestrel) ─────────────────────────────────
   Middleware: [ForwardedHeaders, opt-in] → ExceptionMiddleware → security headers →
               static files (wwwroot, production) → RateLimiter → JWT auth
   Controllers  ──►  Services (business rules)  ──►  AppDbContext (EF Core)
        │                    │                              │
        │                    ├─ EmailService ─► EmailQueue ─► EmailBackgroundSender ─► SMTP (MailKit)
        │                    ├─ FileStorageService ─► App_Data/uploads, App_Data/branding
        │                    └─ NotificationService (in-app)
   Hosted services: EmailBackgroundSender, ReminderBackgroundService
   Fallback: any non-API route → wwwroot/index.html (client-side routing)
 ────────────────────────────────────────────────────────────────────────────
   ▼
 PostgreSQL (migrations applied automatically at startup)
```

**Development:** `npm run dev` runs `dotnet watch` (API on :5000) and Vite (:5173) with `concurrently`. Vite proxies `/api` to the API,
so the browser only talks to one origin and no CORS configuration is needed.

**Platform:** .NET 10 LTS, EF Core 10, Npgsql EF Core 10, MailKit 5, ClosedXML 0.105. The SDK is pinned by `global.json`.

**Production:** `dotnet publish` triggers the `PublishClientApp` MSBuild target in `TodoReport.Api.csproj`, which runs `npm ci && npm run build`
in `client/` and adds `client/dist/**` to the publish output under `wwwroot/`. `UseStaticFiles` + `MapFallbackToFile("index.html")`
serve the SPA; `/api/**` routes that do not exist return a JSON 404 rather than the SPA.

**IIS hosting:** the publish output contains `web.config` (from `src/TodoReport.Api/web.config`) configuring the ASP.NET Core Module V2
with `hostingModel="inprocess"`. Consequences handled in code/config:

- Request size: under in-process IIS, Kestrel limits do not apply. `IISServerOptions.MaxRequestBodySize` is set in `Program.cs` and
  `requestLimits/maxAllowedContentLength` in `web.config` (IIS default is 30 MB). Per-action `[RequestSizeLimit]` attributes still apply.
- WebDAV is removed in `web.config` so `PUT`/`DELETE` reach the API.
- Background services (email sender, reminder scanner) live in the worker process; the app pool must use *AlwaysRunning*, idle time-out 0
  and *Preload Enabled* so reminders keep firing when nobody is browsing.
- Client IP/scheme come from the ASP.NET Core Module. Forwarded headers are therefore **opt-in** (`ForwardedHeaders:Enabled`) — trusting
  them by default would let any client spoof `X-Forwarded-For` and evade the per-IP login rate limiter.
- `App_Data` (uploads, branding, JWT key, data-protection keys) must be writable by the app pool identity and preserved across deployments.

## 2. Backend structure

| Folder | Responsibility |
|--------|----------------|
| `Domain/` | Entities (`Entities.cs`), enums (`Enums.cs`), permission catalog and system role names (`Permissions.cs`) |
| `Data/` | `AppDbContext` (relationships, indexes, enum-to-string conversions), `DbInitializer` (migrate + seed), `Migrations/` |
| `Infrastructure/` | `CurrentUser` + `PermissionResolver`, `[RequirePermission]` / `[RootAdminOnly]` filters, `AppException` + `ExceptionMiddleware`, options classes |
| `Services/` | `TaskService`, `RoleGuard`, `PasswordService`, `TokenService`, `PasswordResetService`, `AuditService`, `NotificationService`, `FileStorageService`, `UserImportService`, `ReportService`, `ReminderProcessor`, `Email/*` |
| `Contracts/` | Request/response DTOs with DataAnnotations validation |
| `Controllers/` | Thin HTTP layer per module |

Errors: services throw `AppException(message, status)`; the middleware converts it to `{ "message": "...", "code": "..." }`.
Model validation errors use ASP.NET Core's standard `ValidationProblemDetails`. The client (`client/src/api/client.js → errorMessage`) understands both.

## 3. Database & first run

- Startup calls `DbInitializer.InitializeAsync`: applies pending migrations (`Database.MigrateAsync`), then seeds idempotently:
  - system roles **Admin**, **Team Lead**, **Employee** with default rights (see §5),
  - the singleton `SiteSettings` row (app name **ToDo Report**) and `EmailSettings` row (email disabled),
  - one `EmailTemplate` per email event (missing ones only, so admin edits are preserved).
- **No user is ever seeded.** `GET /api/setup/status` reports `needsSetup = true` while no Root Admin exists; the SPA then routes to `/setup`.
  `POST /api/setup` creates the Root Admin inside a process-wide lock and refuses once a Root Admin exists (HTTP 409).
- Migration history table: `__ef_migrations_history`.
- Enums are stored as strings (`Status`, `Priority`, …) for readable data; permission masks are stored as integers.

### Data model

```
Role 1─* RolePermission(Module, Actions bitmask)
Role 1─* User *─0..1 Team (Team.LeadId → User)
User 1─* UserPermission(Module, Actions)          -- extra per-user grants (Root Admin only)
User 1─* PasswordResetToken(TokenHash, ExpiresAt, UsedAt)
User 1─* Notification
TaskItem *─0..1 User (Assignee), *─1 User (CreatedBy), *─0..1 Team
TaskItem 1─* TaskComment(IsWorkUpdate, ProgressSnapshot) 1─* TaskAttachment
TaskItem 1─* TaskAttachment (StoredName random, FileName original)
TaskItem 1─* TaskHistory(Action, From, To)
AuditLog, EmailLog, EmailTemplate(EventKey unique), EmailSettings(Id=1), SiteSettings(Id=1)
```

Key indexes: unique `Users.UserName`, `Users.Email`, `Roles.Name`, `Teams.Name`; `Tasks(Status, DueDate, AssigneeId, TeamId, IsArchived)`;
`Notifications(UserId, IsRead)`; `AuditLogs(CreatedAt)` and `(EntityType, EntityId)`.

User IDs and emails are normalised to lower case, which makes uniqueness and login case-insensitive.

### Framework upgrades and migrations

The upgrade from EF Core 8 to EF Core 10 required **no migration**: `dotnet ef migrations has-pending-model-changes` reports no changes,
and the generated migration SQL is identical except for the product version stored in `__ef_migrations_history`.
EF Core 9+ throws at startup when the model differs from the latest snapshot (`PendingModelChangesWarning`), so always run that command
after changing entities or upgrading EF and add a migration if it reports changes.

### Adding a migration

```bash
npm run migrations:add -- AddSomething
```

The migration is applied automatically the next time the app starts.

## 4. Authentication & session security

- **Passwords**: ASP.NET Core Identity `PasswordHasher` (PBKDF2, salted, versioned; hashes are upgraded on login when the algorithm changes).
  Policy: ≥ 8 chars, upper, lower, digit (`PasswordService.Validate`, mirrored in the UI).
- **Login** accepts User ID or email. Order of checks: lockout → password → account status. Status (`Pending`, `Rejected`, `Inactive`)
  is revealed only after a correct password, so account state cannot be probed. Unknown users still run a hash verification to equalise timing.
- **Lockout**: 5 consecutive failures → 15 minutes (HTTP 423). Login, registration, forgot/reset password and setup share an IP rate limit.
- **JWT**: HMAC-SHA256, 8 h by default. Claims: user id, user name and a **security stamp**. On every request `OnTokenValidated` checks that the
  user is still `Active` and that the stamp matches. The stamp rotates on password change/reset, deactivation, role change, custom-permission change
  and “sign out everywhere”, so those actions revoke existing tokens immediately.
- **Signing key**: `Jwt:Key` if configured, otherwise 64 random bytes generated once and persisted in `App_Data/keys/jwt-signing.key` (owner-only permissions).
- **Password reset**: 256-bit random token, only its SHA-256 hash is stored, 60 min expiry (72 h for “set your password” links sent to new users),
  single use, previous tokens invalidated. `forgot-password` always returns the same message (no account enumeration).
- **Self-registration** creates a `Pending` user with the Employee role; approvers get an in-app notification and admin recipients an email.
  Admin-created and imported users are `Active` with a random password and receive a set-password link.
- The client stores the token in `localStorage` and attaches it to API calls; protected file downloads are fetched with the header and saved via blob URLs.

## 5. Roles & permissions

Modules: `Users, Teams, Roles, Tasks, Reports, EmailSettings, SiteSettings, AuditLogs`.
Actions (bit flags): `View=1, Add=2, Edit=4, Delete=8, Approve=16, Export=32, Assign=64` (each module declares which actions apply).

**Effective rights** = role rights ∪ the user’s custom grants (`PermissionResolver`). The **Root Admin** (`User.IsRootAdmin`) bypasses all checks.

Enforcement:

- Declarative: `[RequirePermission(AppModules.Users, PermissionAction.Approve)]` and `[RootAdminOnly]` on controller actions.
- Imperative: `CurrentUser.EnsureAsync(...)` / `HasAsync(...)` inside services for rules that depend on data.
- **Escalation guard (`RoleGuard`)**: a non-root user can assign only roles whose rights are a subset of their own and cannot manage the Root Admin
  or any user holding rights they lack. Only the Root Admin can create/edit/delete roles and grant per-user rights.
- The UI hides what a user cannot do (`useAuth().can(module, action)`), but the server is always authoritative.

Default roles:

| Role | Rights |
|------|--------|
| Admin | All rights on all modules except Roles (View only) |
| Team Lead | Tasks: Add, Edit, Assign, Approve, Export · Teams: View |
| Employee | none (works on own tasks only) |

“Creating an admin” = assigning the Admin role (or a custom role) to a user, optionally with extra per-user rights.

## 6. Tasks

**Visibility** (`TaskService.VisibleAsync`): users with `Tasks.View` see all tasks. Everyone else sees tasks they are assigned to, tasks they created,
and tasks of teams they lead (by task team or the assignee’s team). Tasks a user cannot see return **404**, not 403.

**Per-task access** (`TaskService.AccessAsync`, returned to the UI as `access`):

| Capability | Rule |
|-----------|------|
| Edit fields | `Tasks.Edit` or creator (not archived) |
| Assign / reassign | `Tasks.Assign` (non-`Tasks.View` users only to themselves or members of teams they lead) |
| Change status | assignee, editor or `Tasks.Approve` |
| Allowed statuses | editors/approvers: all; assignee only: In Progress, On Hold, In Review, Completed |
| Archive / restore | `Tasks.Delete` |
| Permanent delete | `Tasks.Delete` and task already archived |
| Comment / work update | anyone who can see the task (not archived) |

**State rules**: assigning a `New` task → `Assigned`; unassigning an `Assigned` task → `New`; `Completed` sets progress to 100 % and `CompletedAt`;
reopening clears `CompletedAt`; a work update with progress > 0 on a `New/Assigned` task by its assignee moves it to `In Progress`.
Changing the due date resets reminder timestamps. Every change is recorded in `TaskHistory` and important ones in `AuditLog`.

**Notifications**: assignment → assignee; status change and comments → creator and assignee (except the actor). Each also triggers the matching email event.

## 7. File uploads

`FileStorageService`:

- Files are saved under `App_Data/uploads` (outside `wwwroot`) with random 128-bit hex names; the original (sanitised) name is kept in the database.
- Max size per file `Storage:MaxUploadBytes` (25 MB), at most 10 files per request.
- Blocked extensions: executables and scripts (`.exe .dll .bat .cmd .msi .sh .ps1 .vbs .js .jar .php .py .html .svg …`). Everything else
  (documents, spreadsheets, images, archives, audio/video, text) is accepted.
- Authorization happens before anything touches disk; on failure, already written files are removed.
- Downloads go through `GET /api/tasks/{id}/attachments/{attId}` (visibility checked), are sent as `attachment` with
  `X-Content-Type-Options: nosniff` and a restrictive CSP. Images/PDFs can be previewed via `?inline`.
- Branding images (logo/favicon) must be PNG/JPG/GIF/WEBP/ICO **and** match the file signature (magic bytes); SVG is refused.

## 8. Email

- `EmailSettings` (singleton row): SMTP host/port/security (`None | StartTls | SslOnConnect | Auto`), credentials, sender, reply-to,
  admin recipients, default CC, public base URL, reminder configuration. The SMTP password is encrypted with ASP.NET Core **Data Protection**
  (keys in `App_Data/keys/dataprotection`) and is never returned by the API (`hasPassword` only).
- Events (`Services/Email/EmailEvents.cs`): `UserRegistered, RegistrationAdminAlert, AccountApproved, AccountRejected, AccountCreated,
  PasswordReset, TaskAssigned, TaskStatusChanged, TaskCommented, DeadlineReminder, OverdueAlert`. Each has an editable subject/body,
  enable switch, extra recipients and CC. Placeholders like `{{Name}}`, `{{TaskTitle}}`, `{{TaskUrl}}` are listed per event in the UI.
- Rendering HTML-encodes all values in bodies (no template injection from user data); subjects strip new lines.
- `EmailService.SendEventAsync` writes an `EmailLog` row (`Queued` or `Skipped` with reason) and enqueues the message on a bounded channel;
  `EmailBackgroundSender` delivers it with MailKit and marks it `Sent` or `Failed`. HTTP requests never wait for SMTP.
- In Development, skipped emails (e.g. delivery disabled) are written to the console log — handy for copying reset links locally.
- “Send test” uses the saved settings synchronously and reports the SMTP error, if any.

## 9. Deadlines & reminders

`ReminderBackgroundService` runs `ReminderProcessor.RunAsync` every `Reminders:IntervalMinutes` (default 15):

- **Upcoming**: open, assigned tasks due within `ReminderDaysBefore` days and not reminded in the last `ReminderRepeatHours` → in-app
  notification + `DeadlineReminder` email to the assignee.
- **Overdue**: open tasks past due and not alerted in the last `OverdueRepeatHours` → in-app notification + `OverdueAlert` email to assignee and creator.
- Completed, cancelled and archived tasks are skipped. `LastReminderAt` / `LastOverdueAlertAt` prevent duplicates across restarts.
- The UI polls `/api/notifications/unread-count` every 60 s and on window focus.

## 10. Excel import

`UserImportService` (ClosedXML):

1. `GET /api/users/import/template` — workbook with the expected columns and a sheet listing valid teams and roles.
2. `POST /api/users/import/preview` (multipart `file`, `createMissingTeams`) — parses the first sheet (header row detected by name, tolerant
   aliases such as `UserId`, `Phone`), validates every row and returns rows with `errors` / `warnings`:
   required fields, User ID format, email format, mobile format, duplicates **inside the file** and **against the database**,
   team existence (or “will be created”), role existence and whether the importer may assign that role.
3. `POST /api/users/import/error-report` — same validation returned as an `.xlsx` with a result column, invalid rows highlighted.
4. `POST /api/users/import/commit` — re-validates server-side (never trusts the preview) and creates valid rows in one transaction,
   optionally creating missing teams and emailing set-password links. Max 5 000 rows per file.

## 11. Reports

`ReportService.BuildAsync` loads a lightweight projection of non-archived tasks (filtered by date range, team, user) and aggregates in memory:
summary (total, completed, pending, in progress, overdue, cancelled, due in 7 days, completion % = completed / (total − cancelled), on-time %),
counts by status and priority, team rows (task team or the assignee’s team), employee rows with **workload = Σ priority weight of open tasks**
(Low 1, Medium 2, High 3, Critical 4) and average progress, an 8-week created/completed trend and the next 10 due/overdue tasks.
Users with `Reports.View` get the organisation-wide scope; others get their own tasks plus the teams they lead. `Reports.Export` downloads Excel.

## 12. Audit logging

`AuditService.LogAsync(action, entityType, entityId, details)` records actor (id + display name), IP address and timestamp.
Logged: setup, login / failed login / logout, registration, password reset/change, user create/update/approve/reject/activate/deactivate/delete/import/export,
custom permissions, role and team changes, task create/update/assign/status/archive/restore/delete, attachment upload/delete,
email and site settings changes, report exports. The Audit Logs page filters by text, entity and date and exports to Excel.

## 13. Frontend

```
client/src/
├── api/client.js        fetch wrapper: token header, JSON/FormData, error normalisation, protected downloads
├── context/             AuthContext (user, can()), SiteContext (branding, title, favicon), ToastContext
├── components/          Layout (sidebar/topbar/footer), NotificationBell, Guards, PermissionMatrix, FilePicker, ui.jsx (Modal, badges, …), hooks.js
├── pages/               one file per screen (AuthPages, Dashboard, Tasks, TaskDetail, MyTasks, Users, UserImport, Teams, Roles, Settings, Misc)
└── utils/format.js      labels, colours, dates, sizes, password policy
```

- Routing with React Router 6; `RequireAuth` protects the app shell, `RequirePermission` shows an access-denied card for missing rights.
- Bootstrap 5 styles with a custom light theme in `styles.css`; no Bootstrap JS — modals and dropdowns are React-controlled.
- Responsive: off-canvas sidebar below 992 px, card lists instead of tables on phones, full-screen modals on small screens.
- Task list filters live in the URL query string, so filtered views can be bookmarked and shared.

## 14. API reference (summary)

| Area | Endpoints |
|------|-----------|
| Setup | `GET /api/setup/status`, `POST /api/setup` |
| Auth | `POST /api/auth/login`, `logout`, `logout-all`, `register`, `forgot-password`, `reset-password`, `change-password`; `GET/PUT /api/auth/me` |
| Users | `GET/POST /api/users`, `GET/PUT/DELETE /api/users/{id}`, `GET /api/users/counts`, `POST /api/users/{id}/approve|reject|activate|deactivate|set-password|send-reset-link`, `GET/PUT /api/users/{id}/permissions`, `GET /api/users/export`, `GET /api/users/import/template`, `POST /api/users/import/preview|error-report|commit` |
| Teams | `GET/POST /api/teams`, `GET /api/teams/public`, `GET/PUT/DELETE /api/teams/{id}`, `POST /api/teams/{id}/members`, `DELETE /api/teams/{id}/members/{userId}` |
| Roles | `GET /api/roles/modules`, `GET/POST /api/roles`, `PUT/DELETE /api/roles/{id}` |
| Tasks | `GET/POST /api/tasks`, `GET /api/tasks/my-summary`, `GET /api/tasks/export`, `GET/PUT/DELETE /api/tasks/{id}`, `POST /api/tasks/{id}/assign|status|comments|attachments|archive|restore`, `POST /api/tasks/archive-completed`, `GET/DELETE /api/tasks/{id}/attachments/{attId}` |
| Lookups | `GET /api/lookups/users` |
| Notifications | `GET /api/notifications`, `GET /api/notifications/unread-count`, `POST /api/notifications/{id}/read`, `POST /api/notifications/read-all` |
| Reports | `GET /api/reports/dashboard`, `GET /api/reports/export` |
| Email settings | `GET/PUT /api/settings/email`, `POST /api/settings/email/test`, `GET /api/settings/email/templates`, `PUT /api/settings/email/templates/{event}`, `POST /api/settings/email/templates/{event}/reset`, `GET /api/settings/email/logs` |
| Site settings | `GET/PUT /api/settings/site`, `GET/POST/DELETE /api/settings/site/logo`, `GET/POST/DELETE /api/settings/site/favicon` |
| Audit | `GET /api/audit-logs`, `GET /api/audit-logs/entity-types`, `GET /api/audit-logs/export` |
| Health | `GET /api/health` |

Enums are serialised as strings (e.g. `"InProgress"`, `"High"`). Dates are UTC ISO-8601.

## 15. Testing

- `tests/TodoReport.Tests` — xUnit integration tests running the real HTTP pipeline through `WebApplicationFactory<Program>`, with the
  EF Core in-memory provider (`Database:Provider=InMemory`), a temp storage folder and a fake email transport. Covered: setup wizard,
  registration/approval, lockout, token revocation, password reset, permission enforcement and escalation guard, custom permissions,
  task visibility/transitions/attachments, team-lead scope, dashboard maths, Excel import validation, reminders, email event switches,
  SMTP password encryption, branding validation, template encoding, file-name sanitising.
- `client/src/**/*.test.*` — Vitest + Testing Library for utilities and UI components.

```bash
npm test
```

## 16. Extending the system

**New permission module**: add a constant and a `ModuleDefinition` in `Domain/Permissions.cs`; protect endpoints with
`[RequirePermission(AppModules.NewModule, PermissionAction.View)]`; it automatically appears in the role and user permission matrices.
Grant it to the seeded Admin role in `DbInitializer` if appropriate (existing databases: edit the role in the UI).

**New email event**: add an `EmailEventDefinition` in `EmailEvents.All` (key, name, placeholders, default subject/body) and call
`EmailService.SendEventAsync(key, recipients, model)`. The template is seeded on next start and becomes editable in the UI.

**New entity**: add it to `Domain/Entities.cs` and `AppDbContext`, configure relationships in `OnModelCreating`, run
`npm run migrations:add -- Name`, add DTOs/controller/service, then a page in `client/src/pages` and a route in `App.jsx`.

## 17. Operations & troubleshooting

| Symptom | Check |
|---------|-------|
| App fails at start with “ConnectionStrings:DefaultConnection is not configured” | Create `appsettings.Local.json` or set the environment variable |
| `password authentication failed` | PostgreSQL credentials in the connection string |
| Users are signed out after deploy | `App_Data/keys` was not persisted (JWT key regenerated) — persist it or set `Jwt__Key` |
| Emails not arriving | Email Settings → enable delivery, check the event switch, use “Send test”, see Email log for errors |
| Links in emails point to localhost | Set Email Settings → Application URL |
| Upload rejected | File type blocked or larger than `Storage:MaxUploadBytes` |
| Forgot Root Admin password | Use “Forgot password” (requires working email). Otherwise reset the hash directly in the `Users` table from a trusted machine |

Backups: back up the PostgreSQL database **and** the `App_Data` folder (attachments, branding, keys) together.
