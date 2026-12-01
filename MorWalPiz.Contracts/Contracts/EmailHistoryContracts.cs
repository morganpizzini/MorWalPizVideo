using System.ComponentModel.DataAnnotations;

namespace MorWalPiz.Contracts.Contracts;

public sealed record SendTestEmailRequestContract
{
    [Required, EmailAddress, StringLength(254)]
    public string Recipient { get; init; } = string.Empty;

    [Required, StringLength(200, MinimumLength = 1)]
    public string Subject { get; init; } = string.Empty;

    [Required, StringLength(10000, MinimumLength = 1)]
    public string Content { get; init; } = string.Empty;
}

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
