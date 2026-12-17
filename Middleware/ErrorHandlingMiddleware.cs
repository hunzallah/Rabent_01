using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Rabbent.Api.Helpers;

namespace Rabbent.Api.Middleware;

public class ErrorHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ErrorHandlingMiddleware> _logger;

    public ErrorHandlingMiddleware(RequestDelegate next, ILogger<ErrorHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            await HandleExceptionAsync(context, ex);
        }
    }

    private async Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        if (context.Response.HasStarted)
        {
            _logger.LogWarning(exception, "The response has already started.");
            return;
        }

        var statusCode = exception switch
        {
            ApiException api => api.StatusCode,
            BadHttpRequestException badRequest => badRequest.StatusCode,
            _ when SqlErrors.IsDeadlock(exception) => StatusCodes.Status409Conflict,
            UnauthorizedAccessException => StatusCodes.Status401Unauthorized,
            KeyNotFoundException => StatusCodes.Status404NotFound,
            DbUpdateConcurrencyException => StatusCodes.Status409Conflict,
            DbUpdateException dbUpdate when IsConstraintViolation(dbUpdate) => StatusCodes.Status409Conflict,
            DbUpdateException => StatusCodes.Status500InternalServerError,
            ArgumentException => StatusCodes.Status400BadRequest,
            _ => StatusCodes.Status500InternalServerError
        };

        var message = exception switch
        {
            ApiException api => api.Message,
            BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge } => "The upload is too large.",
            BadHttpRequestException => "The request is not valid.",
            _ when SqlErrors.IsDeadlock(exception) => "The store is busy with another change. Please try again.",
            UnauthorizedAccessException => exception.Message,
            KeyNotFoundException => exception.Message,
            DbUpdateConcurrencyException => "The record changed while this request was being processed. Reload and try again.",
            DbUpdateException dbUpdate when IsConstraintViolation(dbUpdate) => "The request conflicts with existing records or data rules.",
            DbUpdateException => "The request could not be saved due to a database error.",
            ArgumentException => exception.Message,
            _ => "An unexpected server error occurred."
        };

        if (statusCode >= 500)
        {
            _logger.LogError(exception, "Unhandled exception on {Method} {Path}", context.Request.Method, context.Request.Path);
        }
        else if (statusCode != StatusCodes.Status401Unauthorized && statusCode != StatusCodes.Status403Forbidden)
        {
            _logger.LogWarning(exception, "Request failed with status {StatusCode}", statusCode);
        }

        context.Response.Clear();
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json";

        var payload = new
        {
            status = statusCode,
            message,
            traceId = context.TraceIdentifier
        };

        await context.Response.WriteAsync(JsonSerializer.Serialize(payload, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        }));
    }

    private static bool IsConstraintViolation(DbUpdateException exception)
    {
        for (var inner = exception.InnerException; inner is not null; inner = inner.InnerException)
        {
            if (inner is SqlException sql && sql.Number is 2601 or 2627 or 547)
                return true;
        }

        return false;
    }
}
