using System.ComponentModel.DataAnnotations;
using MorWalPizVideo.Server.Models;

namespace MorWalPiz.Contracts.Contracts;

public sealed record ReservationSlotContract
{
    public required string Id { get; init; }
    public required DateTime StartUtc { get; init; }
    public required DateTime EndUtc { get; init; }
    public required int Capacity { get; init; }
    public required int Remaining { get; init; }
}

public sealed record ReservationFormContract
{
    public required int Version { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required CustomFormQuestion[] Questions { get; init; }
}

public sealed record PublicReservationEventContract
{
    public required string Id { get; init; }
    public required string Slug { get; init; }
    public required string Title { get; init; }
    public required string TimeZone { get; init; }
    public required int MaxActiveRequestsPerAccount { get; init; }
    public required int FormVersion { get; init; }
    public required ReservationFormContract Form { get; init; }
    public required ReservationSlotContract[] Slots { get; init; }
}

public sealed record ReservationRequestContract
{
    public required string Id { get; init; }
    public required string EventId { get; init; }
    public required string EventTitle { get; init; }
    public required string TimeZone { get; init; }
    public required string SlotId { get; init; }
    public required DateTime SlotStartUtc { get; init; }
    public required DateTime SlotEndUtc { get; init; }
    public required string Status { get; init; }
    public required long Revision { get; init; }
    public required CustomFormAnswer[] Answers { get; init; }
    public required ReservationFormContract Form { get; init; }
    public required DateTime CreatedAtUtc { get; init; }
    public required DateTime UpdatedAtUtc { get; init; }
    public required DateTime RetainedUntilUtc { get; init; }
    public DateTime? WithdrawalDeadlineUtc { get; init; }
}

public sealed record ReservationPageContract<T>
{
    public required T[] Items { get; init; }
    public string? NextCursor { get; init; }
}

public sealed record CreateReservationRequest
{
    [Required]
    public required string SlotId { get; init; }

    [Range(1, int.MaxValue)]
    public required int FormVersion { get; init; }

    public required CustomFormAnswer[] Answers { get; init; }

    [Required]
    [StringLength(100, MinimumLength = 16)]
    public required string IdempotencyKey { get; init; }
}

public sealed record UpdateReservationAnswersRequest
{
    [Range(1, int.MaxValue)]
    public required int FormVersion { get; init; }

    [Range(1, long.MaxValue)]
    public required long Revision { get; init; }

    public required CustomFormAnswer[] Answers { get; init; }
}

public sealed record ReservationSlotConfigurationRequest
{
    public string? Id { get; init; }

    [Required]
    public required string StartLocal { get; init; }

    [Required]
    public required string EndLocal { get; init; }

    [Range(1, int.MaxValue)]
    public required int Capacity { get; init; }

    [Range(0, 500)]
    public int? Overbooking { get; init; }
}

public sealed record SaveReservationConfigurationRequest
{
    [Range(0, long.MaxValue)]
    public required long Revision { get; init; }

    [Range(0, long.MaxValue)]
    public long? ConfigurationRevision { get; init; }

    [StringLength(120)]
    public string? Slug { get; init; }

    public string? SourceFormId { get; init; }

    [Required]
    [StringLength(100)]
    public required string TimeZone { get; init; }

    [Range(1, 100)]
    public required int MaxActiveRequestsPerAccount { get; init; }

    [Range(0, int.MaxValue)]
    public int? WithdrawalLimitDays { get; init; }

    [Required]
    [StringLength(200)]
    public required string FormTitle { get; init; }

    [StringLength(2000)]
    public string FormDescription { get; init; } = string.Empty;

    public required CustomFormQuestion[] Questions { get; init; }

    public required ReservationSlotConfigurationRequest[] Slots { get; init; }
}

public sealed record ReservationRevisionRequest
{
    [Range(1, long.MaxValue)]
    public required long Revision { get; init; }

    [Range(0, long.MaxValue)]
    public long? ConfigurationRevision { get; init; }
}

public sealed record ModerateReservationRequest
{
    [Range(1, long.MaxValue)]
    public required long Revision { get; init; }

    [Required]
    public required string Status { get; init; }
}

public sealed record AdminReservationAttendeeContract
{
    public required ReservationRequestContract Request { get; init; }
    public required string AccountId { get; init; }
    public required string DisplayName { get; init; }
    public required string Email { get; init; }
    public required bool IsManual { get; init; }
    public string? CreatedByAdminId { get; init; }
}

public sealed record AdminReservationSlotContract
{
    public required string Id { get; init; }
    public required DateTime StartUtc { get; init; }
    public required DateTime EndUtc { get; init; }
    public required int Capacity { get; init; }
    public required int Overbooking { get; init; }
    public required int Remaining { get; init; }
    public required int ActiveRequestCount { get; init; }
    public required int AdmissionRemaining { get; init; }
    public required int LifetimeRequestCount { get; init; }
    public required AdminReservationAttendeeContract[] Attendees { get; init; }
}

public sealed record AdminReservationEventContract
{
    public required string Id { get; init; }
    public required string CalendarEventId { get; init; }
    public required string Slug { get; init; }
    public required string EventTitle { get; init; }
    public required bool SourceEventMissing { get; init; }
    public required string TimeZone { get; init; }
    public required bool Published { get; init; }
    public required long Revision { get; init; }
    public required long ConfigurationRevision { get; init; }
    public required int MaxActiveRequestsPerAccount { get; init; }
    public required int WithdrawalLimitDays { get; init; }
    public required ReservationFormContract Form { get; init; }
    public required AdminReservationSlotContract[] Slots { get; init; }
    public required int LifetimeRequestCount { get; init; }
}

public sealed record CreateManualReservationRequest
{
    [Required]
    public required string SlotId { get; init; }

    [Range(1, int.MaxValue)]
    public required int FormVersion { get; init; }

    public required CustomFormAnswer[] Answers { get; init; }

    [Required]
    [StringLength(100, MinimumLength = 16)]
    public required string IdempotencyKey { get; init; }
}

public sealed record AdminReservationEventSummaryContract
{
    public required string Id { get; init; }
    public required string CalendarEventId { get; init; }
    public required string Slug { get; init; }
    public required string EventTitle { get; init; }
    public required bool SourceEventMissing { get; init; }
    public required bool Published { get; init; }
    public required long Revision { get; init; }
    public required string TimeZone { get; init; }
    public required int SlotCount { get; init; }
    public required int ActiveRequestCount { get; init; }
    public required int LifetimeRequestCount { get; init; }
}

public sealed record AdminReservationFormSourceContract
{
    public required string Id { get; init; }
    public required string Title { get; init; }
}
