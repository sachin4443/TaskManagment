namespace TodoReport.Api.Infrastructure;

/// <summary>Domain/business error that is surfaced to clients as { message } with the given status.</summary>
public class AppException : Exception
{
    public int StatusCode { get; }
    public string? Code { get; }

    public AppException(string message, int statusCode = StatusCodes.Status400BadRequest, string? code = null) : base(message)
    {
        StatusCode = statusCode;
        Code = code;
    }

    public static AppException NotFound(string what = "Resource") => new($"{what} not found.", StatusCodes.Status404NotFound);
    public static AppException Forbidden(string message = "You do not have permission to perform this action.") => new(message, StatusCodes.Status403Forbidden);
    public static AppException Conflict(string message) => new(message, StatusCodes.Status409Conflict);
}
