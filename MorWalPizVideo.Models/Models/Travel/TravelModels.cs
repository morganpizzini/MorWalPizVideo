using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver.GeoJsonObjectModel;
using MorWalPizVideo.Server.Models;

namespace MorWalPizVideo.Models.Models.Travel;

public sealed record TravelRange : BaseEntity
{
    [BsonElement("name")] public string Name { get; init; } = string.Empty;
    [BsonElement("normalizedName")] public string NormalizedName { get; init; } = string.Empty;
    [BsonElement("address")] public string Address { get; init; } = string.Empty;
    [BsonElement("location")] public GeoJsonPoint<GeoJson2DGeographicCoordinates>? Location { get; init; }
    [BsonElement("region")] public string Region { get; init; } = string.Empty;
    [BsonElement("aliases")] public IReadOnlyList<string> Aliases { get; init; } = Array.Empty<string>();
    [BsonElement("createdByAccountId")] public string CreatedByAccountId { get; init; } = string.Empty;
    [BsonElement("revision")] public long Revision { get; init; }
    [BsonElement("mergedIntoId")] public string? MergedIntoId { get; init; }
    [BsonElement("isHidden")] public bool IsHidden { get; init; }
}

public enum TravelTipType { Improve, Bring, GoodToKnow, Positive }

public sealed record TravelRangeTip : BaseEntity
{
    [BsonElement("rangeId")] public string RangeId { get; init; } = string.Empty;
    [BsonElement("accountId")] public string AccountId { get; init; } = string.Empty;
    [BsonElement("type")] public TravelTipType Type { get; init; }
    [BsonElement("text")] public string Text { get; init; } = string.Empty;
    [BsonElement("createdAt")] public DateTime CreatedAt { get; init; }
    [BsonElement("updatedAt")] public DateTime UpdatedAt { get; init; }
    [BsonElement("reportCount")] public int ReportCount { get; init; }
    [BsonElement("isHidden")] public bool IsHidden { get; init; }
    [BsonElement("revision")] public long Revision { get; init; }
}

public enum TravelPlaceType { Lodging, Food }

public sealed record TravelPlace : BaseEntity
{
    [BsonElement("type")] public TravelPlaceType Type { get; init; }
    [BsonElement("name")] public string Name { get; init; } = string.Empty;
    [BsonElement("normalizedName")] public string NormalizedName { get; init; } = string.Empty;
    [BsonElement("address")] public string Address { get; init; } = string.Empty;
    [BsonElement("location")] public GeoJsonPoint<GeoJson2DGeographicCoordinates>? Location { get; init; }
    [BsonElement("linkedRangeIds")] public IReadOnlyList<string> LinkedRangeIds { get; init; } = Array.Empty<string>();
    [BsonElement("websiteUrl")] public string? WebsiteUrl { get; init; }
    [BsonElement("averageRating")] public double AverageRating { get; init; }
    [BsonElement("reviewCount")] public int ReviewCount { get; init; }
    [BsonElement("tagCounts")] public IReadOnlyDictionary<string, int> TagCounts { get; init; } =
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    [BsonElement("createdByAccountId")] public string CreatedByAccountId { get; init; } = string.Empty;
    [BsonElement("revision")] public long Revision { get; init; }
    [BsonElement("isHidden")] public bool IsHidden { get; init; }
}

public sealed record TravelPlaceReview : BaseEntity
{
    [BsonElement("placeId")] public string PlaceId { get; init; } = string.Empty;
    [BsonElement("accountId")] public string AccountId { get; init; } = string.Empty;
    [BsonElement("rating")] public int Rating { get; init; }
    [BsonElement("tags")] public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();
    [BsonElement("comment")] public string Comment { get; init; } = string.Empty;
    [BsonElement("createdAt")] public DateTime CreatedAt { get; init; }
    [BsonElement("updatedAt")] public DateTime UpdatedAt { get; init; }
    [BsonElement("reportCount")] public int ReportCount { get; init; }
    [BsonElement("isHidden")] public bool IsHidden { get; init; }
    [BsonElement("revision")] public long Revision { get; init; }
}

public sealed record TravelMatch : BaseEntity
{
    [BsonElement("rangeId")] public string RangeId { get; init; } = string.Empty;
    [BsonElement("name")] public string Name { get; init; } = string.Empty;
    [BsonElement("normalizedName")] public string NormalizedName { get; init; } = string.Empty;
    [BsonElement("startDate")] public DateTime StartDate { get; init; }
    [BsonElement("endDate")] public DateTime EndDate { get; init; }
    [BsonElement("discipline")] public string? Discipline { get; init; }
    [BsonElement("timeZone")] public string TimeZone { get; init; } = "Europe/Rome";
    [BsonElement("dedupeKey")] public string DedupeKey { get; init; } = string.Empty;
    [BsonElement("createdByAccountId")] public string CreatedByAccountId { get; init; } = string.Empty;
    [BsonElement("competitionId")] public string? CompetitionId { get; init; }
    [BsonElement("isHidden")] public bool IsHidden { get; init; }
    [BsonElement("revision")] public long Revision { get; init; }
}

public enum TravelIntentionRole { Drive, Ride, Either }
public enum TravelIntentionStatus { Active, Organized }

public sealed record TravelIntention : BaseEntity
{
    [BsonElement("matchId")] public string MatchId { get; init; } = string.Empty;
    [BsonElement("accountId")] public string AccountId { get; init; } = string.Empty;
    [BsonElement("role")] public TravelIntentionRole Role { get; init; } = TravelIntentionRole.Either;
    [BsonElement("turnDate")] public DateTime TurnDate { get; init; }
    [BsonElement("turnStart")] public string TurnStart { get; init; } = "09:00";
    [BsonElement("turnEnd")] public string TurnEnd { get; init; } = "17:00";
    [BsonElement("arriveBy")] public string ArriveBy { get; init; } = "09:00";
    [BsonElement("leaveAfter")] public string LeaveAfter { get; init; } = "17:00";
    [BsonElement("startArea")] public string StartArea { get; init; } = string.Empty;
    [BsonElement("normalizedStartArea")] public string NormalizedStartArea { get; init; } = string.Empty;
    [BsonElement("notes")] public string Notes { get; init; } = string.Empty;
    [BsonElement("status")] public TravelIntentionStatus Status { get; init; } = TravelIntentionStatus.Active;
    [BsonElement("expiresAt")] public DateTime ExpiresAt { get; init; }
    [BsonElement("revision")] public long Revision { get; init; }
    [BsonElement("isHidden")] public bool IsHidden { get; init; }
}

public enum TravelReportTargetKind { Range, Tip, Place, Review, Match, Intention }
public enum TravelReportReviewStatus { Open, Dismissed, Reviewed }

public sealed record TravelReport : BaseEntity
{
    [BsonElement("targetKind")] public TravelReportTargetKind TargetKind { get; init; }
    [BsonElement("targetId")] public string TargetId { get; init; } = string.Empty;
    [BsonElement("reporterAccountId")] public string ReporterAccountId { get; init; } = string.Empty;
    [BsonElement("reason")] public string Reason { get; init; } = string.Empty;
    [BsonElement("createdAt")] public DateTime CreatedAt { get; init; }
    [BsonElement("reviewStatus")] public TravelReportReviewStatus ReviewStatus { get; init; } = TravelReportReviewStatus.Open;
    [BsonElement("revision")] public long Revision { get; init; }
    [BsonElement("moderatorId")] public string? ModeratorId { get; init; }
    [BsonElement("moderatedAt")] public DateTime? ModeratedAt { get; init; }
}
