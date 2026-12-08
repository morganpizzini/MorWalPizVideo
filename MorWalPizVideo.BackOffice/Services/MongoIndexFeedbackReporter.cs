using Microsoft.Extensions.Logging;
using MongoDB.Bson;
using MorWalPizVideo.Domain.Feedback;
using MorWalPizVideo.Models.Models;

namespace MorWalPizVideo.BackOffice.Services;

public sealed class MongoIndexFeedbackReporter(
    FeedbackService feedbackService,
    ILogger<MongoIndexFeedbackReporter> logger)
{
    private static readonly TimeSpan CaptureTimeout = TimeSpan.FromSeconds(2);

    public async Task RecordFailureAsync(
        MongoIndexManifestEntry? entry,
        string phase,
        string outcome,
        string attemptId,
        Exception? exception,
        CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return;

        var mongoException = MongoDiagnosticExceptionInfo.Find(exception);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(CaptureTimeout);

        try
        {
            await feedbackService.RecordSystemDiagnosticAsync(new FeedbackDiagnosticDetails
            {
                Kind = "BackOfficeMongoIndex",
                ExceptionType = mongoException?.GetType().Name,
                ErrorCode = mongoException is null
                    ? null
                    : MongoDiagnosticExceptionInfo.GetErrorCode(mongoException),
                AttemptId = attemptId,
                IndexKey = entry?.Key,
                IndexCollection = entry?.Collection,
                IndexName = entry?.Name,
                IndexDefinition = entry is null
                    ? null
                    : $"{entry.Keys.ToJson()} | unique={entry.Unique}",
                Phase = phase,
                Outcome = outcome
            }, timeout.Token);

            logger.LogWarning(
                "Stored Mongo index failure feedback for {IndexKey} during {Phase} with outcome {Outcome} and attempt {AttemptId}",
                entry?.Key ?? "initialization",
                phase,
                outcome,
                attemptId);
        }
        catch (Exception captureException)
        {
            logger.LogError(
                "Could not store Mongo index failure feedback for {IndexKey} during {Phase} and attempt {AttemptId}; capture failure type {CaptureFailureType}",
                entry?.Key ?? "initialization",
                phase,
                attemptId,
                captureException.GetType().Name);
        }
    }
}
