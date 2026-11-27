using System.Security.Claims;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using TodoReport.Api.Data;
using TodoReport.Api.Domain;
using TodoReport.Api.Infrastructure;
using TodoReport.Api.Services;
using TodoReport.Api.Services.Email;

var builder = WebApplication.CreateBuilder(args);

// Local, untracked configuration (connection strings, secrets). Environment variables override it.
builder.Configuration
    .AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true)
    .AddEnvironmentVariables();

var config = builder.Configuration;

// ---- Storage & keys -------------------------------------------------------
var storage = config.GetSection("Storage").Get<StorageOptions>() ?? new StorageOptions();
storage.ResolvedRoot = Path.IsPathRooted(storage.Root) ? storage.Root : Path.Combine(builder.Environment.ContentRootPath, storage.Root);
Directory.CreateDirectory(storage.ResolvedRoot);
builder.Services.AddSingleton(Options.Create(storage));

var jwt = config.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
jwt.SigningKeyBytes = JwtOptions.ResolveKey(jwt.Key, storage.KeysPath);
builder.Services.AddSingleton(Options.Create(jwt));

builder.Services.AddDataProtection()
    .SetApplicationName("TodoReport")
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(storage.KeysPath, "dataprotection")));

builder.Services.Configure<AppOptions>(config.GetSection("App"));
builder.Services.Configure<ReminderOptions>(config.GetSection("Reminders"));

// ---- Database ------------------------------------------------------------
var provider = config["Database:Provider"] ?? "PostgreSQL";
builder.Services.AddDbContext<AppDbContext>(options =>
{
    if (provider.Equals("InMemory", StringComparison.OrdinalIgnoreCase))
    {
        options.UseInMemoryDatabase(config["Database:Name"] ?? "TodoReport");
    }
    else
    {
        var cs = config.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(cs))
            throw new InvalidOperationException(
                "ConnectionStrings:DefaultConnection is not configured. Create src/TodoReport.Api/appsettings.Local.json " +
                "(see appsettings.Local.example.json) or set the ConnectionStrings__DefaultConnection environment variable.");
        options.UseNpgsql(cs, o => o.MigrationsHistoryTable("__ef_migrations_history"));
    }
});

// ---- Application services -------------------------------------------------
builder.Services.AddHttpContextAccessor();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<CurrentUser>();
builder.Services.AddSingleton<PasswordService>();
builder.Services.AddSingleton<TokenService>();
builder.Services.AddScoped<AuditService>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<PasswordResetService>();
builder.Services.AddSingleton<FileStorageService>();
builder.Services.AddScoped<UserImportService>();
builder.Services.AddScoped<ReportService>();
builder.Services.AddScoped<RoleGuard>();
builder.Services.AddScoped<TaskService>();
builder.Services.AddScoped<ReminderProcessor>();
builder.Services.AddSingleton<EmailQueue>();
builder.Services.AddScoped<EmailService>();
builder.Services.AddSingleton<IEmailTransport, SmtpEmailTransport>();
builder.Services.AddHostedService<EmailBackgroundSender>();
builder.Services.AddHostedService<ReminderBackgroundService>();

// ---- Authentication -------------------------------------------------------
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(jwt.SigningKeyBytes),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1),
            NameClaimType = ClaimTypes.Name
        };
        o.Events = new JwtBearerEvents
        {
            // Reject tokens of users who were deactivated or whose credentials changed since the token was issued.
            OnTokenValidated = async ctx =>
            {
                var db = ctx.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
                var sub = ctx.Principal?.FindFirstValue(ClaimTypes.NameIdentifier) ?? ctx.Principal?.FindFirstValue("sub");
                var stamp = ctx.Principal?.FindFirstValue("sstamp");
                if (!int.TryParse(sub, out var id)) { ctx.Fail("Invalid token."); return; }
                var user = await db.Users.AsNoTracking().Where(u => u.Id == id)
                    .Select(u => new { u.Status, u.SecurityStamp }).FirstOrDefaultAsync();
                if (user is null || user.Status != UserStatus.Active || user.SecurityStamp != stamp)
                    ctx.Fail("Session is no longer valid.");
            }
        };
    });
builder.Services.AddAuthorization();

// ---- Rate limiting for credential endpoints --------------------------------
var authPermit = config.GetValue("RateLimiting:AuthPermitPerMinute", 20);
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("auth", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = authPermit, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

// Request body limits. Kestrel limits apply when self-hosted or behind a reverse proxy; under IIS in-process
// hosting the IIS server options apply instead (plus requestLimits/maxAllowedContentLength in web.config).
var maxRequestBody = storage.MaxUploadBytes * 10;
builder.Services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = maxRequestBody);
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = maxRequestBody);
builder.Services.Configure<IISServerOptions>(o => o.MaxRequestBodySize = maxRequestBody);

builder.Services.AddControllers()
    .AddJsonOptions(o =>
    {
        o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        o.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
    });
builder.Services.AddEndpointsApiExplorer();

// X-Forwarded-* headers are only honoured when explicitly enabled (e.g. behind Nginx, a load balancer or ARR).
// Under IIS the ASP.NET Core Module already supplies the real client IP and scheme, so trusting these headers
// from arbitrary clients would allow IP spoofing (and bypassing the login rate limiter).
var trustForwardedHeaders = config.GetValue("ForwardedHeaders:Enabled", false);
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    var proxies = config.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? Array.Empty<string>();
    if (proxies.Length > 0)
    {
        foreach (var ip in proxies) o.KnownProxies.Add(System.Net.IPAddress.Parse(ip));
    }
    else
    {
        o.KnownIPNetworks.Clear();
        o.KnownProxies.Clear();
    }
});

var app = builder.Build();

// ---- Database migration & seed on startup ----------------------------------
if (config.GetValue("Database:MigrateOnStartup", true))
    await DbInitializer.InitializeAsync(app.Services, app.Logger);

if (trustForwardedHeaders) app.UseForwardedHeaders();
app.UseMiddleware<ExceptionMiddleware>();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.Use(async (ctx, next) =>
{
    var h = ctx.Response.Headers;
    h["X-Content-Type-Options"] = "nosniff";
    h["X-Frame-Options"] = "DENY";
    h["Referrer-Policy"] = "strict-origin-when-cross-origin";
    h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    await next();
});

app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapGet("/api/health", () => Results.Ok(new { status = "ok", time = DateTime.UtcNow }));

// Unknown API routes return 404 JSON rather than the SPA.
app.Map("/api/{**rest}", () => Results.NotFound(new { message = "API endpoint not found." }));

// Production: serve the React build from wwwroot with client-side routing fallback.
app.MapFallbackToFile("index.html");

app.Run();

public partial class Program { }
