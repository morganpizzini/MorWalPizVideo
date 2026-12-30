using MorWalPizVideo.Server.Models;

namespace MorWalPizVideo.Server.Services.Interfaces;

public interface IReservationEventRepository
{
    Task<IReadOnlyList<string>> GetCalendarEventIdsWithReservationsAsync(
        string channelId,
        IReadOnlyList<string> calendarEventIds);

    Task<ReservationEvent?> GetByCalendarEventIdAsync(
        string channelId,
        string calendarEventId);

    Task<ReservationEvent?> GetByChannelIdAndSlugAsync(
        string channelId,
        string slug);

    Task<IList<ReservationEvent>> GetByChannelIdAsync(string channelId, int limit = 100);

    Task<IList<ReservationEvent>> GetAvailablePublishedEventsAsync(
        string channelId,
        DateTime nowUtc,
        int limit);

    Task<IList<ReservationEvent>> GetChannelPageAsync(
        string channelId,
        string? afterCalendarEventId,
        string? afterId,
        int limit);

    Task<ReservationEvent?> GetByEventAndAccountAsync(
        string channelId,
        string calendarEventId,
        string accountId);

    Task<IList<ReservationHistoryCandidate>> GetHistoryPageAsync(
        string accountId,
        DateTime retainedAfterUtc,
        DateTime? afterStartUtc,
        string? afterRequestId,
        int limit);

    Task<ReservationEvent?> GetByRequestAsync(string accountId, string requestId);

    Task<IList<ReservationEvent>> GetExpiredCandidatesAsync(DateTime nowUtc, int limit = 100);

    Task<bool> TryInsertAsync(ReservationEvent reservationEvent);

    Task<bool> TryReplaceAsync(ReservationEvent reservationEvent, long expectedRevision);
}

public sealed record ReservationHistoryCandidate(
    ReservationEvent Event,
    ReservationEventRequest Request,
    ReservationEventSlot Slot);
