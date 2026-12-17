namespace MorWalPizVideo.BackOffice.Jobs;

public sealed class HangfireStorageTestJob(ILogger<HangfireStorageTestJob> logger)
{
    public const string JobId = "hangfire-storage-test-job";
    public const string CronSchedule = "*/5 * * * *";

    public void Execute() =>
        logger.LogInformation(
            "Hangfire Mongo storage test job ran at {ExecutedAtUtc}",
            DateTimeOffset.UtcNow);
}
