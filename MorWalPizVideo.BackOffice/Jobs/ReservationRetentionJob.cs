using MorWalPizVideo.Server.Services;

namespace MorWalPizVideo.BackOffice.Jobs;

public sealed class ReservationRetentionJob(
    IReservationEventService reservationService,
    ILogger<ReservationRetentionJob> logger)
{
    public const string JobId = "reservation-retention-job";

    public async Task ExecuteAsync()
    {
        var removed = await reservationService.CleanupExpiredAsync();
        logger.LogInformation(
            "Reservation retention completed. Removed {RemovedRequestCount} expired requests",
            removed);
    }
}
