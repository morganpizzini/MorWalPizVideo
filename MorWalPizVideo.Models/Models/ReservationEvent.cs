using MongoDB.Bson.Serialization.Attributes;

namespace MorWalPizVideo.Server.Models;

public enum ReservationRequestStatus
{
    Pending,
    Accepted,
    Revoked
}

public sealed record ReservationEvent : BaseEntity
{
    [BsonElement("channelId")]
    public string ChannelId { get; init; } = string.Empty;

    [BsonElement("calendarEventId")]
    public string CalendarEventId { get; init; } = string.Empty;

    [BsonElement("slug")]
    [BsonIgnoreIfNull]
    public string? Slug { get; init; }

    [BsonElement("sourceTitleSnapshot")]
    public string SourceTitleSnapshot { get; init; } = string.Empty;

    [BsonElement("timeZone")]
    public string TimeZone { get; init; } = "Europe/Rome";

    [BsonElement("published")]
    public bool Published { get; init; }

    [BsonElement("revision")]
    public long Revision { get; init; }

    [BsonElement("configurationRevision")]
    public long ConfigurationRevision { get; init; } = 1;

    [BsonElement("maxActiveRequestsPerAccount")]
    public int MaxActiveRequestsPerAccount { get; init; } = 1;

    [BsonElement("withdrawalLimitDays")]
    public int WithdrawalLimitDays { get; init; }

    [BsonElement("formVersion")]
    public int FormVersion { get; init; } = 1;

    [BsonElement("formTitle")]
    public string FormTitle { get; init; } = string.Empty;

    [BsonElement("formDescription")]
    public string FormDescription { get; init; } = string.Empty;

    [BsonElement("questions")]
    public CustomFormQuestion[] Questions { get; init; } = [];

    [BsonElement("usedQuestionIds")]
    public string[] UsedQuestionIds { get; init; } = [];

    [BsonElement("usedOptionIds")]
    public string[] UsedOptionIds { get; init; } = [];

    [BsonElement("slots")]
    public ReservationEventSlot[] Slots { get; init; } = [];

    [BsonElement("requests")]
    public ReservationEventRequest[] Requests { get; init; } = [];

    [BsonElement("lifetimeRequestCount")]
    public int LifetimeRequestCount { get; init; }
}

public sealed record ReservationEventSlot
{
    [BsonElement("id")]
    public string Id { get; init; } = string.Empty;

    [BsonElement("startUtc")]
    public DateTime StartUtc { get; init; }

    [BsonElement("endUtc")]
    public DateTime EndUtc { get; init; }

    [BsonElement("capacity")]
    public int Capacity { get; init; }

    [BsonElement("overbooking")]
    public int Overbooking { get; init; }

    [BsonElement("lifetimeRequestCount")]
    public int LifetimeRequestCount { get; init; }
}

public sealed record ReservationEventRequest
{
    [BsonElement("id")]
    public string Id { get; init; } = string.Empty;

    [BsonElement("accountId")]
    public string AccountId { get; init; } = string.Empty;

    [BsonElement("isManual")]
    public bool IsManual { get; init; }

    [BsonElement("createdByAdminId")]
    [BsonIgnoreIfNull]
    public string? CreatedByAdminId { get; init; }

    [BsonElement("slotId")]
    public string SlotId { get; init; } = string.Empty;

    [BsonElement("slotStartUtc")]
    public DateTime SlotStartUtc { get; init; }

    [BsonElement("slotEndUtc")]
    public DateTime SlotEndUtc { get; init; }

    [BsonElement("status")]
    [BsonRepresentation(MongoDB.Bson.BsonType.String)]
    public ReservationRequestStatus Status { get; init; }

    [BsonElement("revision")]
    public long Revision { get; init; } = 1;

    [BsonElement("answers")]
    public CustomFormAnswer[] Answers { get; init; } = [];

    [BsonElement("createdAtUtc")]
    public DateTime CreatedAtUtc { get; init; }

    [BsonElement("updatedAtUtc")]
    public DateTime UpdatedAtUtc { get; init; }

    [BsonElement("retainedUntilUtc")]
    public DateTime RetainedUntilUtc { get; init; }

    [BsonElement("idempotencyKey")]
    public string IdempotencyKey { get; init; } = string.Empty;

    [BsonElement("requestDigest")]
    public string RequestDigest { get; init; } = string.Empty;
}

public static class ReservationEventLimits
{
    public const int MaximumSlots = 100;
    public const int MaximumLifetimeRequests = 500;
    public const int MaximumAnswerPayloadBytes = 8 * 1024;
    public const int MaximumFormBytes = 256 * 1024;
    public const int MaximumAggregateBytes = 12 * 1024 * 1024;
    public const int MaximumCompareAndSwapAttempts = 3;
}
