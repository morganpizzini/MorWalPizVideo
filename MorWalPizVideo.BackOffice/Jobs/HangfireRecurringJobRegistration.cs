using Hangfire;
using MorWalPizVideo.BackOffice.Services;

namespace MorWalPizVideo.BackOffice.Jobs;

public static class HangfireRecurringJobRegistration
{
    public static void Register(
        IRecurringJobManager recurringJobManager,
        IConfiguration configuration,
        bool testMode,
        bool enableFeedbackTriage)
    {
        if (testMode)
        {
            foreach (var recurringJobId in new[]
            {
                "news-job",
                "youtube-sync-job",
                GalleryCleanupJob.JobId,
                AskRetentionJob.JobId,
                ReservationRetentionJob.JobId,
                ScriptStudioAuditRetentionJob.JobId,
                FaqVoteReconciliationJob.JobId,
                "newsletter-scheduled-reconciliation",
                "push-dispatch-reconciliation",
                CustomFormResponseEmailJob.JobId,
                PublicAccountDeletionJob.JobId,
                "feedback-report-ai-triage"
            })
            {
                recurringJobManager.RemoveIfExists(recurringJobId);
            }

            recurringJobManager.AddOrUpdate<HangfireStorageTestJob>(
                HangfireStorageTestJob.JobId,
                job => job.Execute(),
                HangfireStorageTestJob.CronSchedule);
            return;
        }

        recurringJobManager.RemoveIfExists(HangfireStorageTestJob.JobId);

        recurringJobManager.AddOrUpdate<NewsJobs>(
            "news-job",
            job => job.ExecuteAsync(),
            "0 18 * * 0");

        recurringJobManager.AddOrUpdate<YouTubeSyncJob>(
            "youtube-sync-job",
            job => job.ExecuteAsync(),
            configuration["YouTubeSyncCron"] ?? "0 3 * * *");

        recurringJobManager.AddOrUpdate<GalleryCleanupJob>(
            GalleryCleanupJob.JobId,
            job => job.ExecuteAsync(),
            Cron.Daily);

        recurringJobManager.AddOrUpdate<AskRetentionJob>(
            AskRetentionJob.JobId,
            job => job.ExecuteAsync(),
            configuration["Ask:RetentionCron"] ?? "0 2 * * *");

        recurringJobManager.AddOrUpdate<ReservationRetentionJob>(
            ReservationRetentionJob.JobId,
            job => job.ExecuteAsync(),
            Cron.Daily);

        recurringJobManager.AddOrUpdate<ScriptStudioAuditRetentionJob>(
            ScriptStudioAuditRetentionJob.JobId,
            job => job.ExecuteAsync(),
            configuration["ScriptStudio:AuditRetentionCron"] ?? "0 2 * * *");

        recurringJobManager.AddOrUpdate<FaqVoteReconciliationJob>(
            FaqVoteReconciliationJob.JobId,
            job => job.ExecuteAsync(),
            configuration["Faq:VoteReconciliationCron"] ?? "*/15 * * * *");

        recurringJobManager.AddOrUpdate<NewsletterDispatchService>(
            "newsletter-scheduled-reconciliation",
            service => service.ReconcileScheduledAsync(CancellationToken.None),
            configuration["Newsletter:ReconciliationCron"] ?? "*/5 * * * *");

        recurringJobManager.AddOrUpdate<PushDispatchService>(
            "push-dispatch-reconciliation",
            service => service.ReconcileAsync(CancellationToken.None),
            configuration["WebPush:ReconciliationCron"] ?? "*/10 * * * *");

        recurringJobManager.AddOrUpdate<CustomFormResponseEmailJob>(
            CustomFormResponseEmailJob.JobId,
            job => job.ExecuteAsync(CancellationToken.None),
            configuration[CustomFormResponseEmailJob.CronConfigurationKey]
                ?? CustomFormResponseEmailJob.DefaultCronSchedule);

        if (enableFeedbackTriage)
            recurringJobManager.AddOrUpdate<FeedbackTriageJob>(
                "feedback-report-ai-triage",
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Hourly);
        else
            recurringJobManager.RemoveIfExists("feedback-report-ai-triage");

        if (configuration.GetValue<bool>("PublicAccount:Deletion:Enabled"))
            recurringJobManager.AddOrUpdate<PublicAccountDeletionJob>(
                PublicAccountDeletionJob.JobId,
                job => job.ExecuteAsync(CancellationToken.None),
                configuration["PublicAccount:Deletion:ReconciliationCron"]
                    ?? PublicAccountDeletionJob.DefaultCronSchedule);
        else
            recurringJobManager.RemoveIfExists(PublicAccountDeletionJob.JobId);
    }
}
