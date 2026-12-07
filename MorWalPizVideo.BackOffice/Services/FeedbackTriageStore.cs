using System.Security.Cryptography;
using System.Text;
using MongoDB.Driver;
using MorWalPizVideo.Models.Constraints;
using MorWalPizVideo.Models.Models;

namespace MorWalPizVideo.BackOffice.Services;

public sealed class FeedbackTriageStore(IMongoDatabase database)
{
    private readonly IMongoCollection<FeedbackTriageRecord> records =
        database.GetCollection<FeedbackTriageRecord>(DbCollections.FeedbackTriage);
    private readonly IMongoCollection<FeedbackTriageCursor> cursors =
        database.GetCollection<FeedbackTriageCursor>(DbCollections.FeedbackTriageCursors);

    public static string RecordId(string sourceKind, string sourceId) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{sourceKind}:{sourceId}")));

    public async Task EnsureDiscoveredAsync(
        string sourceKind, string sourceId, DateTime createdAtUtc, DateTime? expiresAtUtc,
        DateTime now, CancellationToken cancellationToken)
    {
        var id = RecordId(sourceKind, sourceId);
        var record = new FeedbackTriageRecord
        {
            Id = id,
            SourceKind = sourceKind,
            SourceId = sourceId,
            SourceCreatedAtUtc = createdAtUtc,
            OperationMarker = $"morwalpiz-triage:{id}",
            NextAttemptAtUtc = now,
            UpdatedAtUtc = now
        };
        await records.UpdateOneAsync(
            item => item.Id == id,
            Builders<FeedbackTriageRecord>.Update
                .SetOnInsert(item => item.SourceKind, record.SourceKind)
                .SetOnInsert(item => item.SourceId, record.SourceId)
                .SetOnInsert(item => item.SourceCreatedAtUtc, record.SourceCreatedAtUtc)
                .SetOnInsert(item => item.ExpiresAtUtc, expiresAtUtc)
                .SetOnInsert(item => item.OperationMarker, record.OperationMarker)
                .SetOnInsert(item => item.State, record.State)
                .SetOnInsert(item => item.NextAttemptAtUtc, record.NextAttemptAtUtc)
                .SetOnInsert(item => item.UpdatedAtUtc, record.UpdatedAtUtc),
            new UpdateOptions { IsUpsert = true },
            cancellationToken);
    }

    public async Task<bool> TryClaimAsync(string id, DateTime now, DateTime leaseUntilUtc, CancellationToken cancellationToken)
    {
        var eligible = Builders<FeedbackTriageRecord>.Filter.And(
            Builders<FeedbackTriageRecord>.Filter.Eq(item => item.Id, id),
            Builders<FeedbackTriageRecord>.Filter.Or(
                Builders<FeedbackTriageRecord>.Filter.In(item => item.State,
                    [FeedbackTriageStates.Pending, FeedbackTriageStates.Failed]),
                Builders<FeedbackTriageRecord>.Filter.And(
                    Builders<FeedbackTriageRecord>.Filter.Eq(item => item.State, FeedbackTriageStates.Processing),
                    Builders<FeedbackTriageRecord>.Filter.Lt(item => item.LeaseExpiresAtUtc, now))),
            Builders<FeedbackTriageRecord>.Filter.Lte(item => item.NextAttemptAtUtc, now));
        var result = await records.UpdateOneAsync(eligible,
            Builders<FeedbackTriageRecord>.Update
                .Set(item => item.State, FeedbackTriageStates.Processing)
                .Set(item => item.LeaseExpiresAtUtc, leaseUntilUtc)
                .Set(item => item.UpdatedAtUtc, now),
            cancellationToken: cancellationToken);
        return result.ModifiedCount == 1;
    }

    public async Task<FeedbackTriageRecord?> GetAsync(
        string sourceKind, string sourceId, CancellationToken cancellationToken) =>
        await records.Find(item => item.Id == RecordId(sourceKind, sourceId))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<string, FeedbackTriageRecord>> GetManyAsync(
        string sourceKind, IEnumerable<string> sourceIds, CancellationToken cancellationToken)
    {
        var ids = sourceIds.Select(id => RecordId(sourceKind, id)).ToArray();
        if (ids.Length == 0) return new Dictionary<string, FeedbackTriageRecord>();
        var items = await records.Find(Builders<FeedbackTriageRecord>.Filter.In(item => item.Id, ids))
            .ToListAsync(cancellationToken);
        return items.ToDictionary(item => item.SourceId, StringComparer.Ordinal);
    }

    public async Task<FeedbackTriageCursor?> GetCursorAsync(
        string sourceKind, CancellationToken cancellationToken) =>
        await cursors.Find(item => item.Id == sourceKind).FirstOrDefaultAsync(cancellationToken);

    public async Task<FeedbackTriageCursor> GetOrCreateCursorAsync(
        string sourceKind, DateTime activationCutoffUtc, DateTime now, CancellationToken cancellationToken)
    {
        await cursors.UpdateOneAsync(
            item => item.Id == sourceKind,
            Builders<FeedbackTriageCursor>.Update
                .SetOnInsert(item => item.ActivationCutoffUtc, activationCutoffUtc)
                .SetOnInsert(item => item.LastCreatedAtUtc, activationCutoffUtc)
                .SetOnInsert(item => item.LastSourceId, string.Empty)
                .SetOnInsert(item => item.UpdatedAtUtc, now),
            new UpdateOptions { IsUpsert = true },
            cancellationToken);
        return (await GetCursorAsync(sourceKind, cancellationToken)) ??
               throw new InvalidOperationException($"The {sourceKind} triage cursor could not be loaded.");
    }

    public Task SaveCursorAsync(
        FeedbackTriageCursor cursor, DateTime createdAtUtc, string sourceId, DateTime now,
        CancellationToken cancellationToken) =>
        cursors.UpdateOneAsync(
            item => item.Id == cursor.Id,
            Builders<FeedbackTriageCursor>.Update
                .Set(item => item.LastCreatedAtUtc, createdAtUtc)
                .Set(item => item.LastSourceId, sourceId)
                .Set(item => item.UpdatedAtUtc, now),
            cancellationToken: cancellationToken);

    public Task ResetCursorAsync(
        FeedbackTriageCursor cursor, DateTime now, CancellationToken cancellationToken) =>
        SaveCursorAsync(cursor, cursor.ActivationCutoffUtc, string.Empty, now, cancellationToken);

    public async Task<IReadOnlyList<FeedbackTriageRecord>> GetDueAsync(DateTime now, int take, CancellationToken cancellationToken) =>
        await records.Find(item =>
                ((item.State == FeedbackTriageStates.Pending && item.SourceKind != "Group") ||
                 item.State == FeedbackTriageStates.Failed ||
                 (item.State == FeedbackTriageStates.Processing && item.LeaseExpiresAtUtc < now)) &&
                item.NextAttemptAtUtc <= now)
            .SortBy(item => item.NextAttemptAtUtc)
            .Limit(take)
            .ToListAsync(cancellationToken);

    public Task UpdateAsync(
        string id, string expectedState, FeedbackTriageRecord updated, CancellationToken cancellationToken) =>
        records.ReplaceOneAsync(
            item => item.Id == id && item.State == expectedState,
            updated,
            cancellationToken: cancellationToken);

    public Task SaveAsync(FeedbackTriageRecord updated, CancellationToken cancellationToken) =>
        records.ReplaceOneAsync(item => item.Id == updated.Id, updated, cancellationToken: cancellationToken);

    public Task DeleteAsync(FeedbackTriageRecord item, CancellationToken cancellationToken) =>
        records.DeleteOneAsync(record => record.Id == item.Id, cancellationToken);

    public async Task<bool> TryStartIssueCreationAsync(
        FeedbackTriageRecord item, DateTime now, CancellationToken cancellationToken)
    {
        if (item.State is not (FeedbackTriageStates.Classified or FeedbackTriageStates.Processing or
            FeedbackTriageStates.Pending or FeedbackTriageStates.Failed))
            return false;
        var result = await records.ReplaceOneAsync(
            Builders<FeedbackTriageRecord>.Filter.And(
                Builders<FeedbackTriageRecord>.Filter.Eq(record => record.Id, item.Id),
                Builders<FeedbackTriageRecord>.Filter.Eq(record => record.State, item.State)),
            item with
            {
                State = FeedbackTriageStates.CreateAttemptStarted,
                CreateAttemptAtUtc = now,
                UpdatedAtUtc = now
            },
            cancellationToken: cancellationToken);
        return result.ModifiedCount == 1;
    }

    public async Task<FeedbackTriageRecord?> GetGroupAsync(
        string sourceKind, string fingerprint, CancellationToken cancellationToken) =>
        await records.Find(item => item.Id == RecordId("Group", $"{sourceKind}:{fingerprint}"))
            .FirstOrDefaultAsync(cancellationToken);

    public Task EnsureGroupAsync(
        string sourceKind, string fingerprint, string operationMarker, DateTime now, CancellationToken cancellationToken)
    {
        var id = RecordId("Group", $"{sourceKind}:{fingerprint}");
        return records.UpdateOneAsync(item => item.Id == id,
            Builders<FeedbackTriageRecord>.Update
                .SetOnInsert(item => item.SourceKind, "Group")
                .SetOnInsert(item => item.SourceId, fingerprint)
                .SetOnInsert(item => item.SourceCreatedAtUtc, now)
                .SetOnInsert(item => item.Fingerprint, fingerprint)
                .SetOnInsert(item => item.OperationMarker, operationMarker)
                .SetOnInsert(item => item.State, FeedbackTriageStates.Pending)
                .SetOnInsert(item => item.NextAttemptAtUtc, now)
                .SetOnInsert(item => item.UpdatedAtUtc, now),
            new UpdateOptions { IsUpsert = true }, cancellationToken);
    }

    public Task<long> CountMatchingReportsAsync(
        string sourceKind, string fingerprint, DateTime sinceUtc, double minimumConfidence, CancellationToken cancellationToken) =>
        records.CountDocumentsAsync(item =>
            item.SourceKind == sourceKind && item.Fingerprint == fingerprint &&
            item.Category == "TemporaryError" && item.Confidence >= minimumConfidence &&
            item.SourceCreatedAtUtc >= sinceUtc,
            cancellationToken: cancellationToken);

    public Task UpdateMatchingReportsWithIssueAsync(
        string sourceKind, string fingerprint, double minimumConfidence,
        int issueNumber, string issueUrl, DateTime now, CancellationToken cancellationToken) =>
        records.UpdateManyAsync(
            Builders<FeedbackTriageRecord>.Filter.And(
                Builders<FeedbackTriageRecord>.Filter.Eq(item => item.SourceKind, sourceKind),
                Builders<FeedbackTriageRecord>.Filter.Eq(item => item.Fingerprint, fingerprint),
                Builders<FeedbackTriageRecord>.Filter.Eq(item => item.Category, "TemporaryError"),
                Builders<FeedbackTriageRecord>.Filter.Gte(item => item.Confidence, minimumConfidence),
                Builders<FeedbackTriageRecord>.Filter.Eq(item => item.State, FeedbackTriageStates.Classified)),
            Builders<FeedbackTriageRecord>.Update
                .Set(item => item.State, FeedbackTriageStates.Created)
                .Set(item => item.IssueNumber, issueNumber)
                .Set(item => item.IssueUrl, issueUrl)
                .Set(item => item.UpdatedAtUtc, now),
            cancellationToken: cancellationToken);

    public async Task<IReadOnlyList<FeedbackTriageRecord>> GetCreatedIssuesSinceAsync(DateTime sinceUtc, CancellationToken cancellationToken) =>
        await records.Find(item => item.State == FeedbackTriageStates.Created && item.CreateAttemptAtUtc >= sinceUtc)
            .ToListAsync(cancellationToken);
}
