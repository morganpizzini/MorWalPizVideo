namespace MorWalPiz.Contracts.Contracts;

public sealed record EmailHistorySummaryContract(
    string Id, string Recipient, string Subject, string Purpose, string SourceHost,
    string Status, DateTime AttemptedAtUtc, DateTime CompletedAtUtc);

public sealed record EmailHistoryPageContract(
    IReadOnlyList<EmailHistorySummaryContract> Items, int Page, int PageSize, long Total);

public sealed record EmailHistoryDetailContract(
    string Id, string Sender, string Recipient, string Subject, string Body, string BodyFormat,
    string Purpose, string SourceHost, string Status, DateTime AttemptedAtUtc, DateTime CompletedAtUtc,
    DateTime ExpiresAtUtc, string? FailureCategory, string? ChannelId, string? WorkflowId,
    string? ProviderMessageId, bool ContentRedacted, bool ContentTruncated);
