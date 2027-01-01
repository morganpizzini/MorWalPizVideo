using System.Net.Mail;
using System.Text;
using Microsoft.Extensions.Logging;
using MongoDB.Bson;
using MongoDB.Driver;
using MorWalPizVideo.Domain.Scenarios;
using MorWalPizVideo.Models.Constraints;
using EmailHistoryRecord = MorWalPizVideo.Models.Models.EmailHistory;

namespace MorWalPizVideo.Domain.EmailHistory;

public sealed record EmailHistoryMessage(
    string Sender, string Recipient, string Subject, string SafeBody, string BodyFormat,
    string Purpose, string SourceHost, bool ContentRedacted, string? ChannelId = null, string? WorkflowId = null);

public sealed record EmailHistoryFilter(string? Status, string? Purpose, DateTime? FromUtc, DateTime? ToUtc);
public sealed record EmailHistoryHost(string Name);

public interface IEmailHistoryRepository
{
    Task AddAsync(EmailHistoryRecord item, CancellationToken cancellationToken);
    Task<EmailHistoryRecord?> GetAsync(string id, DateTime now, CancellationToken cancellationToken);
    Task<IReadOnlyList<EmailHistoryRecord>> ListAsync(EmailHistoryFilter filter, int page, int pageSize, DateTime now, CancellationToken cancellationToken);
    Task<long> CountAsync(EmailHistoryFilter filter, DateTime now, CancellationToken cancellationToken);
}

public sealed class EmailHistoryRepository(IMongoDatabase database) : IEmailHistoryRepository
{
    private readonly IMongoCollection<EmailHistoryRecord> collection = database.GetCollection<EmailHistoryRecord>(DbCollections.EmailHistory);

    public Task AddAsync(EmailHistoryRecord item, CancellationToken cancellationToken) => collection.InsertOneAsync(item, cancellationToken: cancellationToken);

    public Task<EmailHistoryRecord?> GetAsync(string id, DateTime now, CancellationToken cancellationToken)
    {
        if (!ObjectId.TryParse(id, out _)) return Task.FromResult<EmailHistoryRecord?>(null);
        return collection.Find(item => item.Id == id && item.ExpiresAtUtc > now).FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<EmailHistoryRecord>> ListAsync(EmailHistoryFilter filter, int page, int pageSize, DateTime now, CancellationToken cancellationToken) =>
        await collection.Find(BuildFilter(filter, now)).SortByDescending(item => item.AttemptedAtUtc).ThenByDescending(item => item.Id)
            .Skip((page - 1) * pageSize).Limit(pageSize)
            .Project<EmailHistoryRecord>(Builders<EmailHistoryRecord>.Projection.Exclude(item => item.Body)).ToListAsync(cancellationToken);

    public Task<long> CountAsync(EmailHistoryFilter filter, DateTime now, CancellationToken cancellationToken) =>
        collection.CountDocumentsAsync(BuildFilter(filter, now), cancellationToken: cancellationToken);

    private static FilterDefinition<EmailHistoryRecord> BuildFilter(EmailHistoryFilter query, DateTime now)
    {
        var builder = Builders<EmailHistoryRecord>.Filter;
        var filter = builder.Gt(item => item.ExpiresAtUtc, now);
        if (query.Status is not null) filter &= builder.Eq(item => item.Status, query.Status);
        if (query.Purpose is not null) filter &= builder.Eq(item => item.Purpose, query.Purpose);
        if (query.FromUtc.HasValue) filter &= builder.Gte(item => item.AttemptedAtUtc, query.FromUtc.Value);
        if (query.ToUtc.HasValue) filter &= builder.Lte(item => item.AttemptedAtUtc, query.ToUtc.Value);
        return filter;
    }
}

public sealed class EmailHistoryMockRepository(IMockScenario scenario) : IEmailHistoryRepository
{
    public Task AddAsync(EmailHistoryRecord item, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        scenario.Add(DbCollections.EmailHistory, item);
        return Task.CompletedTask;
    }

    public Task<EmailHistoryRecord?> GetAsync(string id, DateTime now, CancellationToken cancellationToken) =>
        Task.FromResult(scenario.Read<EmailHistoryRecord>(DbCollections.EmailHistory)
            .FirstOrDefault(item => item.Id == id && item.ExpiresAtUtc > now));

    public Task<IReadOnlyList<EmailHistoryRecord>> ListAsync(EmailHistoryFilter filter, int page, int pageSize, DateTime now, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EmailHistoryRecord>>(Query(filter, now).OrderByDescending(item => item.AttemptedAtUtc)
            .ThenByDescending(item => item.Id, StringComparer.Ordinal).Skip((page - 1) * pageSize).Take(pageSize).ToArray());

    public Task<long> CountAsync(EmailHistoryFilter filter, DateTime now, CancellationToken cancellationToken) =>
        Task.FromResult((long)Query(filter, now).Count());

    private IEnumerable<EmailHistoryRecord> Query(EmailHistoryFilter filter, DateTime now) =>
        scenario.Read<EmailHistoryRecord>(DbCollections.EmailHistory).Where(item => item.ExpiresAtUtc > now &&
            (filter.Status is null || item.Status == filter.Status) &&
            (filter.Purpose is null || item.Purpose == filter.Purpose) &&
            (!filter.FromUtc.HasValue || item.AttemptedAtUtc >= filter.FromUtc) &&
            (!filter.ToUtc.HasValue || item.AttemptedAtUtc <= filter.ToUtc));
}

public sealed class EmailHistoryService(Func<IEmailHistoryRepository> repositoryFactory, TimeProvider timeProvider, ILogger<EmailHistoryService> logger)
{
    public const int BodyByteLimit = 768 * 1024;
    public const int DocumentByteLimit = 1024 * 1024;
    public const string RedactedLink = "[credential link removed]";
    public static readonly string[] Statuses = ["AcceptedByProvider", "Failed", "Unknown"];
    public static readonly string[] Purposes = ["AccountPasswordReset", "AccountConfirmation", "AccountDeletionRecovery", "NewsletterConfirmation", "NewsletterCampaign", "FormResponse"];

    public async Task<T> SendAsync<T>(EmailHistoryMessage message, Func<Task<T>> send, Func<T, string?> providerMessageId)
    {
        var started = timeProvider.GetUtcNow().UtcDateTime;
        T result;
        try
        {
            result = await send();
        }
        catch (Exception exception)
        {
            var status = exception is SmtpException smtp && (int)smtp.StatusCode is >= 500 and < 600 ? "Failed" : "Unknown";
            await RecordAsync(message, started, status, exception.GetType().Name, null);
            throw;
        }
        await RecordAsync(message, started, "AcceptedByProvider", null, providerMessageId(result));
        return result;
    }

    private async Task RecordAsync(EmailHistoryMessage message, DateTime started, string status, string? failureCategory, string? providerMessageId)
    {
        var id = ObjectId.GenerateNewId().ToString();
        try
        {
            var completed = timeProvider.GetUtcNow().UtcDateTime;
            var (body, truncated) = TruncateUtf8(message.SafeBody);
            var item = new EmailHistoryRecord
            {
                Id = id, CreationDateTime = started, AttemptedAtUtc = started, CompletedAtUtc = completed,
                ExpiresAtUtc = completed.AddDays(90), Sender = Bounded(message.Sender), Recipient = Bounded(message.Recipient),
                Subject = Bounded(message.Subject), Body = body, BodyFormat = message.BodyFormat,
                Purpose = message.Purpose, SourceHost = message.SourceHost, Status = status,
                FailureCategory = failureCategory, ChannelId = BoundedOptional(message.ChannelId),
                WorkflowId = BoundedOptional(message.WorkflowId), ProviderMessageId = BoundedOptional(providerMessageId),
                ContentRedacted = message.ContentRedacted, ContentTruncated = truncated
            };
            if (item.ToBson().Length > DocumentByteLimit) throw new InvalidOperationException("Email history record exceeds its size limit.");
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await repositoryFactory().AddAsync(item, timeout.Token);
        }
        catch (Exception exception)
        {
            logger.LogError("Email history write failed for attempt {AttemptId} with {FailureType}", id, exception.GetType().Name);
        }
    }

    private static string Bounded(string value) =>
        value.Length <= 2048 ? value : throw new InvalidOperationException("Email history metadata exceeds its size limit.");
    private static string? BoundedOptional(string? value) => value is null ? null : Bounded(value);

    private static (string Body, bool Truncated) TruncateUtf8(string body)
    {
        if (Encoding.UTF8.GetByteCount(body) <= BodyByteLimit) return (body, false);
        var builder = new StringBuilder();
        var byteCount = 0;
        foreach (var rune in body.EnumerateRunes())
        {
            if (byteCount + rune.Utf8SequenceLength > BodyByteLimit) break;
            builder.Append(rune.ToString());
            byteCount += rune.Utf8SequenceLength;
        }
        return (builder.ToString(), true);
    }
}
