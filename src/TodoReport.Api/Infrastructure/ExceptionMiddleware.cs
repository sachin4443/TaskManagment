using System.Text.Json;

namespace TodoReport.Api.Infrastructure;

public class ExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionMiddleware> _logger;
    private readonly IHostEnvironment _env;

    public ExceptionMiddleware(RequestDelegate next, ILogger<ExceptionMiddleware> logger, IHostEnvironment env)
    {
        _next = next;
        _logger = logger;
        _env = env;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (AppException ex)
        {
            await Write(context, ex.StatusCode, ex.Message, ex.Code);
        }
        catch (BadHttpRequestException ex)
        {
            await Write(context, ex.StatusCode, ex.Message, null);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // client went away
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exception for {Method} {Path}", context.Request.Method, context.Request.Path);
            var msg = _env.IsDevelopment() ? ex.Message : "An unexpected error occurred.";
            await Write(context, StatusCodes.Status500InternalServerError, msg, null);
        }
    }

    private static async Task Write(HttpContext ctx, int status, string message, string? code)
    {
        if (ctx.Response.HasStarted) return;
        ctx.Response.Clear();
        ctx.Response.StatusCode = status;
        ctx.Response.ContentType = "application/json";
        await ctx.Response.WriteAsync(JsonSerializer.Serialize(new { message, code },
            new JsonSerializerOptions(JsonSerializerDefaults.Web)));
    }
}
