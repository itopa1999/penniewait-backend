
using System.Data.Common;
using System.Net;
using Microsoft.EntityFrameworkCore;
using PennieWait.Shared.Common;
using PennieWait.Shared.Logging;
using PennieWait.Shared.Common.Results;

namespace PennieWait.Api.Middlewares;

public class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(
        RequestDelegate next,
        ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var requestId = context.TraceIdentifier;
        context.Items["RequestId"] = requestId;

        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            await HandleExceptionAsync(context, ex, requestId);
        }
    }

    private async Task HandleExceptionAsync(
        HttpContext context,
        Exception exception,
        string requestId)
    {
        using var op = OperationLogger.Start(
            _logger,
            "ExceptionHandling",
            ("RequestId", requestId),
            ("Path", context.Request.Path.ToString()),
            ("Method", context.Request.Method));

        // Handle actual client disconnections.
        if (exception is OperationCanceledException
            && context.RequestAborted.IsCancellationRequested)
        {
            op.Warning("Request was cancelled by the client.");
            return;
        }

        // Do not attempt to modify a response that has already started.
        if (context.Response.HasStarted)
        {
            op.Warning("Response already started — cannot write error response.");
            return;
        }

        var (statusCode, message) = GetExceptionDetails(exception);

        // Log the complete exception, including its message and stack trace.
        _logger.LogError(
            exception,
            "Exception occurred. Type: {ExceptionType}, RequestId: {RequestId}, Path: {Path}, Method: {Method}, StatusCode: {StatusCode}",
            exception.GetType().Name,
            requestId,
            context.Request.Path,
            context.Request.Method,
            (int)statusCode);

        if ((int)statusCode >= 500)
        {
            op.Error("Unhandled system exception.", exception);
        }
        else
        {
            op.Warning(
                $"Handled {statusCode}: {exception.GetType().Name}");
        }

        context.Response.Clear();
        context.Response.ContentType = "application/json";
        context.Response.StatusCode = (int)statusCode;
        context.Response.Headers["X-Request-Id"] = requestId;

        var result = new BaseResult(
            statusCode: statusCode,
            message: message,
            requestId: requestId
        );

        await context.Response.WriteAsJsonAsync(result);
    }

    private (HttpStatusCode statusCode, string message)
        GetExceptionDetails(Exception exception)
    {
        // Infrastructure failures must remain server errors.
        if (ContainsException<InfrastructureException>(exception))
        {
            return (
                HttpStatusCode.InternalServerError,
                "An error occurred while completing your request. Please try again later.");
        }

        if (ContainsException<DbUpdateException>(exception))
        {
            return (
                HttpStatusCode.Conflict,
                "We couldn't save your changes right now. Please try again.");
        }

        if (ContainsException<DbException>(exception))
        {
            return (
                HttpStatusCode.ServiceUnavailable,
                "The service is temporarily unavailable. Please try again shortly.");
        }

        if (ContainsException<ArgumentException>(exception))
        {
            return (
                HttpStatusCode.BadRequest,
                "Please check the submitted information and try again.");
        }

        if (ContainsException<UnauthorizedAccessException>(exception))
        {
            return (
                HttpStatusCode.Unauthorized,
                "You are not authorized to perform this action.");
        }

        if (ContainsException<KeyNotFoundException>(exception))
        {
            return (
                HttpStatusCode.NotFound,
                "The requested resource was not found.");
        }

        if (ContainsException<TimeoutException>(exception)
            || ContainsException<TaskCanceledException>(exception))
        {
            return (
                HttpStatusCode.GatewayTimeout,
                "The upstream service took too long to respond. Please try again.");
        }

        if (ContainsException<NotImplementedException>(exception))
        {
            return (
                HttpStatusCode.NotImplemented,
                "This feature is not available right now.");
        }

        if (ContainsException<InvalidOperationException>(exception))
        {
            return (
                HttpStatusCode.InternalServerError,
                "An unexpected error occurred while processing your request.");
        }

        if (exception.GetType().Name == "ValidationException")
        {
            return (
                HttpStatusCode.BadRequest,
                "Please check the submitted information and try again.");
        }

        return (
            HttpStatusCode.InternalServerError,
            "An error occurred. Please try again later."
        );
    }

    private static bool ContainsException<TException>(Exception exception)
        where TException : Exception
    {
        for (
            Exception? current = exception;
            current is not null;
            current = current.InnerException)
        {
            if (current is TException)
            {
                return true;
            }
        }

        return false;
    }
}
