using MongoDB.Bson.Serialization.Attributes;

namespace MorWalPizVideo.Models.Models;

public static class FeedbackTriageStates
{
    public const string Pending = "Pending";
    public const string Processing = "Processing";
    public const string Classified = "Classified";
    public const string PrivacyHold = "PrivacyHold";
    public const string NotEligible = "NotEligible";
    public const string CreateAttemptStarted = "CreateAttemptStarted";
    public const string Unknown = "Unknown";
    public const string Created = "Created";
    public const string Failed = "Failed";
}

public sealed record FeedbackTriageRecord
{
    [BsonId]
    public string Id { get; init; } = string.Empty;

    [BsonElement("sourceKind")]
    public string SourceKind { get; init; } = string.Empty;

    [BsonElement("sourceId")]
    public string SourceId { get; init; } = string.Empty;

    [BsonElement("sourceCreatedAtUtc")]
    public DateTime SourceCreatedAtUtc { get; init; }

    [BsonElement("expiresAtUtc")]
    public DateTime? ExpiresAtUtc { get; init; }

    [BsonElement("state")]
    public string State { get; init; } = FeedbackTriageStates.Pending;

    [BsonElement("category")]
    public string? Category { get; init; }

    [BsonElement("confidence")]
    public double? Confidence { get; init; }

    [BsonElement("fingerprint")]
    public string? Fingerprint { get; init; }

    [BsonElement("errorCode")]
    public string? ErrorCode { get; init; }

    [BsonElement("attemptCount")]
    public int AttemptCount { get; init; }

    [BsonElement("nextAttemptAtUtc")]
    public DateTime NextAttemptAtUtc { get; init; }

    [BsonElement("leaseExpiresAtUtc")]
    public DateTime? LeaseExpiresAtUtc { get; init; }

    [BsonElement("operationMarker")]
    public string OperationMarker { get; init; } = string.Empty;

    [BsonElement("createAttemptAtUtc")]
    public DateTime? CreateAttemptAtUtc { get; init; }

    [BsonElement("issueNumber")]
    public int? IssueNumber { get; init; }

    [BsonElement("issueUrl")]
    public string? IssueUrl { get; init; }

    [BsonElement("updatedAtUtc")]
    public DateTime UpdatedAtUtc { get; init; }
}

public sealed record FeedbackTriageCursor
{
    [BsonId]
    public string Id { get; init; } = string.Empty;

    [BsonElement("activationCutoffUtc")]
    public DateTime ActivationCutoffUtc { get; init; }

    [BsonElement("lastCreatedAtUtc")]
    public DateTime LastCreatedAtUtc { get; init; }

    [BsonElement("lastSourceId")]
    public string LastSourceId { get; init; } = string.Empty;

    [BsonElement("updatedAtUtc")]
    public DateTime UpdatedAtUtc { get; init; }
}
