using Microsoft.Extensions.Logging;
using MorWalPizVideo.Domain.Feedback;

namespace MorWalPizVideo.BackOffice.Services;

public sealed record MongoIndexInitializationItem(
    string Key,
    string Collection,
    string Name,
    string Status,
    string? Action,
    string? Phase,
    string? ErrorCode,
    string? Message,
    string? WarningCode);

public sealed record MongoIndexInitializationResult(
    string AttemptId,
    int VerifiedCount,
    int FailedCount,
    int UnverifiedCount,
    IReadOnlyList<MongoIndexInitializationItem> Items);

public sealed class MongoIndexInitializationService(
    IMongoIndexOperationsService operations,
    ILogger<MongoIndexInitializationService> logger)
{
    public async Task<MongoIndexInitializationResult> InitializeAsync(CancellationToken cancellationToken)
    {
        var attemptId = Guid.NewGuid().ToString("N");
        var items = new List<MongoIndexInitializationItem>(MongoIndexOperationsService.Manifest.Count);

        foreach (var entry in MongoIndexOperationsService.Manifest)
        {
            cancellationToken.ThrowIfCancellationRequested();

            Exception? applyFailure = null;
            string? action = null;
            try
            {
                var applied = await operations.ApplyAsync([entry.Key], cancellationToken, attemptId);
                action = applied.SingleOrDefault()?.Action;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                applyFailure = exception;
            }

            try
            {
                var audit = await operations.AuditAsync([entry.Key], cancellationToken, attemptId);
                var auditedItem = audit.SingleOrDefault();
                if (auditedItem?.Exists == true)
                {
                    if (applyFailure is not null)
                    {
                        logger.LogWarning(
                            "Mongo index {IndexKey} was verified after apply reported {FailureType}",
                            entry.Key,
                            applyFailure.GetType().Name);
                    }

                    items.Add(new MongoIndexInitializationItem(
                        entry.Key,
                        entry.Collection,
                        entry.Name,
                        "verified",
                        applyFailure is null ? action : "verified_after_apply_error",
                        null,
                        null,
                        null,
                        applyFailure is null ? null : "apply_failed_but_verified"));
                    continue;
                }

                var phase = applyFailure is MongoIndexOperationException operationFailure
                    ? operationFailure.Phase
                    : "verification";
                var errorCode = applyFailure is null
                    ? "index_not_verified"
                    : GetSafeErrorCode(applyFailure);
                var message = "Expected index definition was not found after the apply attempt.";

                logger.LogError(
                    "Mongo index {IndexKey} was not verified after initialization; failure phase {FailurePhase}, apply failure type {FailureType}",
                    entry.Key,
                    phase,
                    applyFailure?.GetType().Name);
                items.Add(new MongoIndexInitializationItem(
                    entry.Key,
                    entry.Collection,
                    entry.Name,
                    "failed",
                    action,
                    phase,
                    errorCode,
                    message,
                    null));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception auditFailure)
            {
                var phase = auditFailure is MongoIndexOperationException operationFailure
                    ? operationFailure.Phase
                    : "audit";
                logger.LogError(
                    "Could not audit Mongo index {IndexKey} after initialization; failure phase {FailurePhase}, audit failure type {FailureType}, apply failure type {ApplyFailureType}",
                    entry.Key,
                    phase,
                    auditFailure.GetType().Name,
                    applyFailure?.GetType().Name);
                items.Add(new MongoIndexInitializationItem(
                    entry.Key,
                    entry.Collection,
                    entry.Name,
                    "unverified",
                    action,
                    phase,
                    GetSafeErrorCode(auditFailure),
                    "Could not verify the expected index definition.",
                    null));
            }
        }

        return new MongoIndexInitializationResult(
            attemptId,
            items.Count(item => item.Status == "verified"),
            items.Count(item => item.Status == "failed"),
            items.Count(item => item.Status == "unverified"),
            items);
    }

    private static string GetSafeErrorCode(Exception exception)
    {
        var mongoException = MongoDiagnosticExceptionInfo.Find(exception);
        var code = mongoException is null ? null : MongoDiagnosticExceptionInfo.GetErrorCode(mongoException);
        return code.HasValue ? $"mongo_error_{code.Value}" : "mongo_operation_failed";
    }
}
