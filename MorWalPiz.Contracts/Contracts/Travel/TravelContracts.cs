using System.ComponentModel.DataAnnotations;
using MorWalPizVideo.Models.Models.Travel;

namespace MorWalPiz.Contracts.Contracts.Travel;

public sealed record TravelRangeContract(TravelRange Range);
public sealed record TravelPlaceContract(TravelPlace Place);
public sealed record TravelMatchContract(TravelMatch Match);

public sealed record CreateTravelRangeRequest
{
    [Required, StringLength(120, MinimumLength=2)] public string Name { get; init; } = string.Empty;
    [StringLength(240)] public string Address { get; init; } = string.Empty;
    [StringLength(120)] public string Region { get; init; } = string.Empty;
    public double? Latitude { get; init; }
    public double? Longitude { get; init; }
}

public sealed record ResolveTravelRangeRequest
{
    [Required, StringLength(120)] public string Name { get; init; } = string.Empty;
    [StringLength(120)] public string Region { get; init; } = string.Empty;
}

public sealed record TravelResolveContract<T>(IReadOnlyList<T> Candidates, T? Advice, bool AiAvailable);

public sealed record CreateTravelTipRequest
{
    [EnumDataType(typeof(TravelTipType))] public TravelTipType Type { get; init; }
    [Required, StringLength(1000)] public string Text { get; init; } = string.Empty;
}

public sealed record CreateTravelPlaceRequest
{
    [EnumDataType(typeof(TravelPlaceType))] public TravelPlaceType Type { get; init; }
    [Required, StringLength(120, MinimumLength=2)] public string Name { get; init; } = string.Empty;
    [StringLength(240)] public string Address { get; init; } = string.Empty;
    [Url, StringLength(500)] public string? WebsiteUrl { get; init; }
    public double? Latitude { get; init; }
    public double? Longitude { get; init; }
    public string[] LinkedRangeIds { get; init; } = [];
}

public sealed record UpsertTravelReviewRequest
{
    [Range(1,5)] public int Rating { get; init; }
    [MaxLength(12)] public string[] Tags { get; init; } = [];
    [Required, StringLength(2000)] public string Comment { get; init; } = string.Empty;
}

public sealed record CreateTravelMatchRequest
{
    [Required] public string RangeId { get; init; } = string.Empty;
    [Required, StringLength(120, MinimumLength=2)] public string Name { get; init; } = string.Empty;
    [Required] public DateTime StartDate { get; init; }
    [Required] public DateTime EndDate { get; init; }
    [StringLength(40)] public string? Discipline { get; init; }
    [StringLength(64)] public string TimeZone { get; init; } = "Europe/Rome";
}

public sealed record ResolveTravelMatchRequest
{
    [Required] public string RangeId { get; init; } = string.Empty;
    [Required, StringLength(120)] public string Name { get; init; } = string.Empty;
    [Required] public DateTime StartDate { get; init; }
}

public sealed record UpsertTravelIntentionRequest
{
    [EnumDataType(typeof(TravelIntentionRole))] public TravelIntentionRole Role { get; init; } = TravelIntentionRole.Either;
    [Required] public DateTime TurnDate { get; init; }
    [RegularExpression(@"^(?:[01]\d|2[0-3]):[0-5]\d$")] public string TurnStart { get; init; } = "09:00";
    [RegularExpression(@"^(?:[01]\d|2[0-3]):[0-5]\d$")] public string TurnEnd { get; init; } = "17:00";
    [RegularExpression(@"^(?:[01]\d|2[0-3]):[0-5]\d$")] public string ArriveBy { get; init; } = "09:00";
    [RegularExpression(@"^(?:[01]\d|2[0-3]):[0-5]\d$")] public string LeaveAfter { get; init; } = "17:00";
    [Required, StringLength(120)] public string StartArea { get; init; } = string.Empty;
    [StringLength(500)] public string Notes { get; init; } = string.Empty;
}

public sealed record TravelBoardIntentionContract(
    TravelIntention Intention,
    bool IsOwner,
    int Compatibility,
    string CompatibilityBucket,
    PublicContactHandleContract[]? ContactHandles);

public sealed record PublicContactHandleContract(string Platform, string Handle);

public sealed record CreateTravelReportRequest
{
    [Required] public TravelReportTargetKind TargetKind { get; init; }
    [Required] public string TargetId { get; init; } = string.Empty;
    [Required, StringLength(1000)] public string Reason { get; init; } = string.Empty;
}

public sealed record TravelReportAdminItemContract(
    string Id,
    TravelReportTargetKind TargetKind,
    string TargetId,
    string Reason,
    DateTime CreatedAt,
    TravelReportReviewStatus ReviewStatus,
    long Revision,
    FeedbackTriageSummaryContract? Triage);

public sealed record TravelReportAdminPageContract(
    IReadOnlyList<TravelReportAdminItemContract> Items,
    int Page,
    int PageSize,
    long Total);

public sealed record TravelDashboardContract
{
    public int RangeCount { get; init; }
    public int PlaceCount { get; init; }
    public int MatchCount { get; init; }
    public int IntentionCount { get; init; }
    public TravelIntention? NextIntention { get; init; }
}
