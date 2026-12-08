using Microsoft.AspNetCore.Routing;
using MorWalPizVideo.Domain.Feedback;
using MorWalPizVideo.Models.Models;
using MongoDB.Driver;

namespace MorWalPizVideo.ServerAPI.Services;

public sealed class MongoFeedbackCaptureLimiter(TimeProvider timeProvider)
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);
    private const int MaximumReportsPerWindow = 5;
    private readonly object sync = new();
    private DateTimeOffset windowStartedAt = timeProvider.GetUtcNow();
    private int reportsInWindow;
    private int droppedInWindow;

    public bool TryAcquire(out int droppedInPreviousWindow)
    {
        lock (sync)
        {
            var now = timeProvider.GetUtcNow();
            droppedInPreviousWindow = 0;
            if (now - windowStartedAt >= Window)
            {
                windowStartedAt = now;
                reportsInWindow = 0;
                droppedInPreviousWindow = droppedInWindow;
                droppedInWindow = 0;
            }

            if (reportsInWindow >= MaximumReportsPerWindow)
            {
                droppedInWindow++;
                return false;
            }

            reportsInWindow++;
            return true;
        }
    }
}

public sealed class ServerApiMongoFeedbackMiddleware(
    RequestDelegate next,
    MongoFeedbackCaptureLimiter captureLimiter,
    ILogger<ServerApiMongoFeedbackMiddleware> logger)
{
    private static readonly TimeSpan CaptureTimeout = TimeSpan.FromSeconds(2);

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception exception)
        {
            await CaptureIfMongoFailureAsync(context, exception);
            throw;
        }
    }

    private async Task CaptureIfMongoFailureAsync(HttpContext context, Exception exception)
    {
        if (context.RequestAborted.IsCancellationRequested ||
            MongoDiagnosticExceptionInfo.Find(exception) is not { } mongoException)
            return;

        if (!captureLimiter.TryAcquire(out var previousWindowDrops))
            return;

        if (previousWindowDrops > 0)
        {
            logger.LogWarning(
                "ServerAPI Mongo diagnostic feedback rate limit dropped {DroppedCount} reports in the previous window",
                previousWindowDrops);
        }

        var routeTemplate = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
        using var timeout = new CancellationTokenSource(CaptureTimeout);
        try
        {
            await context.RequestServices.GetRequiredService<FeedbackService>()
                .RecordSystemDiagnosticAsync(new FeedbackDiagnosticDetails
                {
                    Kind = "ServerApiMongo",
                    ExceptionType = mongoException.GetType().Name,
                    ErrorCode = MongoDiagnosticExceptionInfo.GetErrorCode(mongoException),
                    HttpMethod = context.Request.Method,
                    RouteTemplate = routeTemplate,
                    TraceId = context.TraceIdentifier
                }, timeout.Token);

            logger.LogWarning(
                "Stored ServerAPI Mongo failure feedback for {HttpMethod} {RouteTemplate} with trace {TraceId}, exception {ExceptionType}, and code {ErrorCode}",
                context.Request.Method,
                routeTemplate,
                context.TraceIdentifier,
                mongoException.GetType().Name,
                MongoDiagnosticExceptionInfo.GetErrorCode(mongoException));
        }
        catch (Exception captureException)
        {
            logger.LogError(
                "Could not store ServerAPI Mongo failure feedback for trace {TraceId}; capture failure type {CaptureFailureType}",
                context.TraceIdentifier,
                captureException.GetType().Name);
        }
    }
}
