using MongoDB.Bson.Serialization.Attributes;
using MorWalPizVideo.Server.Models;

namespace MorWalPizVideo.Models.Models;

public sealed record EmailHistory : BaseEntity
{
    [BsonElement("sender")]
    public string Sender { get; init; } = string.Empty;
    [BsonElement("recipient")]
    public string Recipient { get; init; } = string.Empty;
    [BsonElement("subject")]
    public string Subject { get; init; } = string.Empty;
    [BsonElement("body")]
    public string Body { get; init; } = string.Empty;
    [BsonElement("bodyFormat")]
    public string BodyFormat { get; init; } = string.Empty;
    [BsonElement("purpose")]
    public string Purpose { get; init; } = string.Empty;
    [BsonElement("sourceHost")]
    public string SourceHost { get; init; } = string.Empty;
    [BsonElement("status")]
    public string Status { get; init; } = string.Empty;
    [BsonElement("attemptedAtUtc")]
    public DateTime AttemptedAtUtc { get; init; }
    [BsonElement("completedAtUtc")]
    public DateTime CompletedAtUtc { get; init; }
    [BsonElement("expiresAtUtc")]
    public DateTime ExpiresAtUtc { get; init; }
    [BsonElement("failureCategory")]
    public string? FailureCategory { get; init; }
    [BsonElement("channelId")]
    public string? ChannelId { get; init; }
    [BsonElement("workflowId")]
    public string? WorkflowId { get; init; }
    [BsonElement("providerMessageId")]
    public string? ProviderMessageId { get; init; }
    [BsonElement("contentRedacted")]
    public bool ContentRedacted { get; init; }
    [BsonElement("contentTruncated")]
    public bool ContentTruncated { get; init; }
}
