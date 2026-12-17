namespace Rabbent.UI.Models;

public sealed class ApiError
{
    public int Status { get; set; }

    public string? Message { get; set; }

    public string? TraceId { get; set; }

    /// <summary>Field errors from the API's built-in request validation, which has no message of its own.</summary>
    public Dictionary<string, string[]>? Errors { get; set; }
}

public sealed class ApiException : Exception
{
    public ApiException(int statusCode, string message, string? traceId = null)
        : base(message)
    {
        StatusCode = statusCode;
        TraceId = traceId;
    }

    public int StatusCode { get; }

    public string? TraceId { get; }
}
