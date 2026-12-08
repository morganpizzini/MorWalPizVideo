using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Hangfire;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using MorWalPizVideo.BackOffice.Services.Ai;
using MorWalPizVideo.Models.Constraints;
using MorWalPizVideo.Models.Models;
using MorWalPizVideo.Models.Models.Travel;

namespace MorWalPizVideo.BackOffice.Services;

public sealed class FeedbackTriageOptions
{
    public bool Enabled { get; set; }
    public DateTimeOffset? ActivationCutoffUtc { get; set; }
    public int BatchSize { get; set; } = 100;
    public int IssueLimitPerDay { get; set; } = 10;
    public int ConfidenceThresholdPercent { get; set; } = 85;
    public int RecurrenceCount { get; set; } = 3;
    public int RecurrenceWindowHours { get; set; } = 24;
    public string? AdminOrigin { get; set; }
    public RecurrenceOptions Recurrence { get; set; } = new();
    public FoundryOptions Foundry { get; set; } = new();
    public GitHubOptions GitHub { get; set; } = new();

    public sealed class RecurrenceOptions
    {
        public string? HmacKey { get; set; }
    }

    public sealed class FoundryOptions
    {
        public string? Endpoint { get; set; }
        public string? DeploymentName { get; set; }
        public string? ApiKey { get; set; }
    }

    public sealed class GitHubOptions
    {
        public string? Owner { get; set; }
        public string? Repository { get; set; }
        public string? Token { get; set; }
    }

    public void Validate(bool mockMode)
    {
        if (!Enabled) return;
        if (ActivationCutoffUtc is null || ActivationCutoffUtc.Value.Offset != TimeSpan.Zero)
            throw new InvalidOperationException("FeedbackTriage:ActivationCutoffUtc must be configured as a UTC timestamp.");
        if (BatchSize is < 1 or > 250 || IssueLimitPerDay is < 1 or > 100 ||
            ConfidenceThresholdPercent is < 50 or > 100 ||
            RecurrenceCount is < 2 or > 20 || RecurrenceWindowHours is < 1 or > 168)
            throw new InvalidOperationException("Feedback triage limits are outside their supported bounds.");
        if (!Uri.TryCreate(AdminOrigin, UriKind.Absolute, out var adminOrigin) ||
            adminOrigin.Scheme != Uri.UriSchemeHttps || adminOrigin.AbsolutePath != "/" ||
            !string.IsNullOrEmpty(adminOrigin.UserInfo) ||
            !string.IsNullOrEmpty(adminOrigin.Query) || !string.IsNullOrEmpty(adminOrigin.Fragment))
            throw new InvalidOperationException("FeedbackTriage:AdminOrigin must be an HTTPS origin without a path, query, or fragment.");
        if (string.IsNullOrWhiteSpace(Recurrence.HmacKey) || Encoding.UTF8.GetByteCount(Recurrence.HmacKey) < 32)
            throw new InvalidOperationException("FeedbackTriage:Recurrence:HmacKey must contain at least 32 bytes.");
        if (!mockMode && (string.IsNullOrWhiteSpace(GitHub.Owner) || string.IsNullOrWhiteSpace(GitHub.Repository) ||
            string.IsNullOrWhiteSpace(GitHub.Token)))
            throw new InvalidOperationException("Feedback triage GitHub owner, repository, and token are required when enabled.");
        if (!mockMode && (string.IsNullOrWhiteSpace(Foundry.Endpoint) ||
                          !Uri.TryCreate(Foundry.Endpoint, UriKind.Absolute, out var foundryUri) ||
                          foundryUri.Scheme != Uri.UriSchemeHttps ||
                          !string.IsNullOrEmpty(foundryUri.UserInfo) ||
                          string.IsNullOrWhiteSpace(Foundry.DeploymentName) ||
                          string.IsNullOrWhiteSpace(Foundry.ApiKey)))
            throw new InvalidOperationException("Feedback triage Foundry endpoint, deployment, and API key are required when enabled.");
    }
}

public sealed record FeedbackTriageAdminSummary(
    string State,
    string? Category,
    double? Confidence,
    string? ErrorCode,
    int? IssueNumber,
    string? IssueUrl);

public interface IFeedbackTriageSummaryProvider
{
    Task<FeedbackTriageAdminSummary?> GetSummaryAsync(
        string sourceKind, string sourceId, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<string, FeedbackTriageAdminSummary>> GetSummariesAsync(
        string sourceKind, IEnumerable<string> sourceIds, CancellationToken cancellationToken);
}

public sealed class DisabledFeedbackTriageSummaryProvider : IFeedbackTriageSummaryProvider
{
    public Task<FeedbackTriageAdminSummary?> GetSummaryAsync(
        string sourceKind, string sourceId, CancellationToken cancellationToken) =>
        Task.FromResult<FeedbackTriageAdminSummary?>(null);

    public Task<IReadOnlyDictionary<string, FeedbackTriageAdminSummary>> GetSummariesAsync(
        string sourceKind, IEnumerable<string> sourceIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<string, FeedbackTriageAdminSummary>>(
            new Dictionary<string, FeedbackTriageAdminSummary>());
}

public sealed class GitHubIssueClient(HttpClient httpClient, IOptions<FeedbackTriageOptions> options)
{
    private readonly FeedbackTriageOptions settings = options.Value;

    public async Task<(int Number, string Url)?> FindByMarkerAsync(string marker, CancellationToken cancellationToken)
    {
        var matches = new List<(int Number, string Url)>();
        for (var page = 1; page <= 20; page++)
        {
            using var request = CreateRequest(HttpMethod.Get,
                $"/repos/{Uri.EscapeDataString(settings.GitHub.Owner!)}/{Uri.EscapeDataString(settings.GitHub.Repository!)}/issues?state=all&per_page=100&page={page}");
            using var response = await httpClient.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();
            var issues = await response.Content.ReadFromJsonAsync<List<GitHubIssue>>(cancellationToken: cancellationToken)
                ?? throw new InvalidOperationException("GitHub returned an invalid issue list.");
            foreach (var issue in issues.Where(issue => issue.Body?.Contains(marker, StringComparison.Ordinal) == true))
                matches.Add(ValidateIssue(issue));
            if (issues.Count < 100)
            {
                if (matches.Count > 1)
                    throw new InvalidOperationException("Multiple GitHub issues match the triage marker.");
                return matches.Count == 1 ? matches[0] : null;
            }
        }

        throw new InvalidOperationException("GitHub issue reconciliation exceeded its bounded search window.");
    }

    public async Task<(int Number, string Url)> CreateAsync(
        string title, string body, string marker, CancellationToken cancellationToken)
    {
        var found = await FindByMarkerAsync(marker, cancellationToken);
        if (found.HasValue) return found.Value;

        using var request = CreateRequest(HttpMethod.Post,
            $"/repos/{Uri.EscapeDataString(settings.GitHub.Owner!)}/{Uri.EscapeDataString(settings.GitHub.Repository!)}/issues");
        request.Content = JsonContent.Create(new { title, body });
        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var issue = await response.Content.ReadFromJsonAsync<GitHubIssue>(cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException("GitHub returned an invalid issue response.");
        return ValidateIssue(issue);
    }

    private (int Number, string Url) ValidateIssue(GitHubIssue issue)
    {
        if (issue.Number < 1 || !Uri.TryCreate(issue.HtmlUrl, UriKind.Absolute, out var issueUri) ||
            issueUri.Scheme != Uri.UriSchemeHttps || issueUri.Host != "github.com")
            throw new InvalidOperationException("GitHub returned an invalid issue identity.");
        var path = issueUri.AbsolutePath.Trim('/').Split('/');
        if (path.Length != 4 ||
            !string.Equals(path[0], settings.GitHub.Owner, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(path[1], settings.GitHub.Repository, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(path[2], "issues", StringComparison.Ordinal) ||
            !int.TryParse(path[3], out var urlNumber) || urlNumber != issue.Number)
            throw new InvalidOperationException("GitHub returned an issue outside the configured repository.");
        return (issue.Number, issue.HtmlUrl);
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.GitHub.Token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.UserAgent.ParseAdd("MorWalPizVideo-Feedback-Triage/1.0");
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        return request;
    }

    private sealed class GitHubIssue
    {
        public int Number { get; init; }

        [JsonPropertyName("html_url")]
        public string HtmlUrl { get; init; } = string.Empty;

        public string? Body { get; init; }
    }
}

public sealed class FeedbackTriageJob(
    IMongoDatabase database,
    FeedbackTriageStore store,
    IFeedbackTriageWorkflow workflow,
    GitHubIssueClient github,
    IOptions<FeedbackTriageOptions> options,
    TimeProvider timeProvider,
    ILogger<FeedbackTriageJob> logger) : IFeedbackTriageSummaryProvider
{
    private readonly FeedbackTriageOptions settings = options.Value;

    [DisableConcurrentExecution(timeoutInSeconds: 1800)]
    public async Task ExecuteAsync(CancellationToken cancellationToken = default)
    {
        if (!settings.Enabled) return;
        if (settings.Recurrence.HmacKey is null || Encoding.UTF8.GetByteCount(settings.Recurrence.HmacKey) < 32)
            throw new InvalidOperationException("FeedbackTriage:Recurrence:HmacKey is required for triage.");
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var cutoff = settings.ActivationCutoffUtc!.Value.UtcDateTime;

        await DiscoverFeedbackAsync(cutoff, now, cancellationToken);
        await DiscoverTravelReportsAsync(cutoff, now, cancellationToken);
        await ReconcileUnknownAsync(cancellationToken);

        var due = await store.GetDueAsync(now, settings.BatchSize, cancellationToken);
        foreach (var item in due)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!await store.TryClaimAsync(item.Id, now, now.AddMinutes(10), cancellationToken))
                continue;
            if (item.SourceKind == "Group")
            {
                await RetryGroupIssueAsync(item with { State = FeedbackTriageStates.Processing }, cancellationToken);
                continue;
            }
            await ProcessAsync(item, now, cancellationToken);
        }
    }

    public async Task<FeedbackTriageAdminSummary?> GetSummaryAsync(
        string sourceKind, string sourceId, CancellationToken cancellationToken)
    {
        if (!settings.Enabled) return null;
        var item = await store.GetAsync(sourceKind, sourceId, cancellationToken);
        return item is null ? null : ToSummary(item);
    }

    public async Task<IReadOnlyDictionary<string, FeedbackTriageAdminSummary>> GetSummariesAsync(
        string sourceKind, IEnumerable<string> sourceIds, CancellationToken cancellationToken)
    {
        if (!settings.Enabled) return new Dictionary<string, FeedbackTriageAdminSummary>();
        var items = await store.GetManyAsync(sourceKind, sourceIds, cancellationToken);
        return items.ToDictionary(pair => pair.Key, pair => ToSummary(pair.Value), StringComparer.Ordinal);
    }

    private async Task DiscoverFeedbackAsync(DateTime cutoff, DateTime now, CancellationToken cancellationToken)
    {
        var collection = database.GetCollection<Feedback>(DbCollections.Feedback);
        var cursor = await store.GetOrCreateCursorAsync("Feedback", cutoff, now, cancellationToken);
        var filter = BuildFeedbackDiscoveryFilter(cursor, now);
        var items = await collection.Find(filter).SortBy(item => item.CreationDateTime).ThenBy(item => item.Id)
            .Limit(settings.BatchSize).ToListAsync(cancellationToken);
        if (items.Count == 0)
        {
            await store.ResetCursorAsync(cursor, now, cancellationToken);
            return;
        }

        foreach (var item in items)
        {
            await store.EnsureDiscoveredAsync(
                "Feedback", item.Id, item.CreationDateTime, item.ExpiresAtUtc, now, cancellationToken);
            await store.SaveCursorAsync(cursor, item.CreationDateTime, item.Id, now, cancellationToken);
        }
    }

    internal static FilterDefinition<Feedback> BuildFeedbackDiscoveryFilter(
        FeedbackTriageCursor cursor,
        DateTime now) =>
        Builders<Feedback>.Filter.And(
            Builders<Feedback>.Filter.Gte(item => item.CreationDateTime, cursor.ActivationCutoffUtc),
            Builders<Feedback>.Filter.Eq(item => item.Status, FeedbackStatus.New),
            Builders<Feedback>.Filter.Gt(item => item.ExpiresAtUtc, now),
            Builders<Feedback>.Filter.Ne(item => item.Source, FeedbackSources.System),
            Builders<Feedback>.Filter.Or(
                Builders<Feedback>.Filter.Gt(item => item.CreationDateTime, cursor.LastCreatedAtUtc),
                Builders<Feedback>.Filter.And(
                    Builders<Feedback>.Filter.Eq(item => item.CreationDateTime, cursor.LastCreatedAtUtc),
                    Builders<Feedback>.Filter.Gt(item => item.Id, cursor.LastSourceId))));

    private async Task DiscoverTravelReportsAsync(DateTime cutoff, DateTime now, CancellationToken cancellationToken)
    {
        var collection = database.GetCollection<TravelReport>(DbCollections.TravelReports);
        var cursor = await store.GetOrCreateCursorAsync("TravelReport", cutoff, now, cancellationToken);
        var lastAt = cursor.LastCreatedAtUtc;
        var filter = Builders<TravelReport>.Filter.And(
            Builders<TravelReport>.Filter.Gte(item => item.CreatedAt, cursor.ActivationCutoffUtc),
            Builders<TravelReport>.Filter.Eq(item => item.ReviewStatus, TravelReportReviewStatus.Open),
            Builders<TravelReport>.Filter.Or(
                Builders<TravelReport>.Filter.Gt(item => item.CreatedAt, lastAt),
                Builders<TravelReport>.Filter.And(
                    Builders<TravelReport>.Filter.Eq(item => item.CreatedAt, lastAt),
                    Builders<TravelReport>.Filter.Gt(item => item.Id, cursor.LastSourceId))));
        var items = await collection.Find(filter).SortBy(item => item.CreatedAt).ThenBy(item => item.Id)
            .Limit(settings.BatchSize).ToListAsync(cancellationToken);
        if (items.Count == 0)
        {
            await store.ResetCursorAsync(cursor, now, cancellationToken);
            return;
        }

        foreach (var item in items)
        {
            await store.EnsureDiscoveredAsync("TravelReport", item.Id, item.CreatedAt, null, now, cancellationToken);
            await store.SaveCursorAsync(cursor, item.CreatedAt, item.Id, now, cancellationToken);
        }
    }

    private async Task ProcessAsync(FeedbackTriageRecord item, DateTime now, CancellationToken cancellationToken)
    {
        var current = item with
        {
            State = FeedbackTriageStates.Processing,
            AttemptCount = item.AttemptCount + 1,
            UpdatedAtUtc = now
        };
        try
        {
            var text = await GetSourceTextAsync(item, cancellationToken);
            if (text is null)
            {
                await store.DeleteAsync(item, cancellationToken);
                return;
            }

            var filtered = FeedbackTriagePrivacyFilter.Filter(text);
            if (!filtered.CanAnalyze)
            {
                await store.SaveAsync(current with
                {
                    State = FeedbackTriageStates.PrivacyHold,
                    ErrorCode = filtered.HoldReason,
                    LeaseExpiresAtUtc = null,
                    UpdatedAtUtc = now
                }, cancellationToken);
                return;
            }

            var classification = await workflow.ClassifyAsync(item.SourceKind, filtered.Text!, cancellationToken);
            if (classification.Classification is null || !classification.Classification.IsValid())
            {
                await store.SaveAsync(current with
                {
                    State = FeedbackTriageStates.PrivacyHold,
                    ErrorCode = classification.HoldReason ?? "invalid_classification",
                    LeaseExpiresAtUtc = null,
                    UpdatedAtUtc = now
                }, cancellationToken);
                return;
            }

            var category = classification.Classification.Category;
            var confidence = classification.Classification.Confidence;
            var fingerprint = category == "TemporaryError" &&
                              confidence >= settings.ConfidenceThresholdPercent / 100d
                ? Fingerprint(item.SourceKind, filtered.Text!)
                : null;
            var classified = current with
            {
                State = FeedbackTriageStates.Classified,
                Category = category,
                Confidence = confidence,
                Fingerprint = fingerprint,
                ErrorCode = null,
                LeaseExpiresAtUtc = null,
                UpdatedAtUtc = now
            };
            await store.SaveAsync(classified, cancellationToken);

            if (!await IsSourceEligibleAsync(classified, cancellationToken))
            {
                await SaveStateAsync(classified, FeedbackTriageStates.NotEligible, "source_no_longer_eligible",
                    timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
                return;
            }

            if (classified.Confidence < settings.ConfidenceThresholdPercent / 100d)
                return;
            if (classified.Category == "CodeIssue")
                await CreateIssueAsync(classified, "code-issue", cancellationToken);
            else if (classified.Category == "TemporaryError")
                await HandleRecurringErrorAsync(classified, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            var persisted = await store.GetAsync(current.SourceKind, current.SourceId, cancellationToken);
            if (persisted?.State is FeedbackTriageStates.CreateAttemptStarted or FeedbackTriageStates.Unknown or FeedbackTriageStates.Created)
            {
                logger.LogWarning("Feedback triage external outcome remains unresolved for {SourceKind} {SourceId}",
                    current.SourceKind, current.SourceId);
                return;
            }
            var backoff = TimeSpan.FromMinutes(Math.Min(60, Math.Pow(2, Math.Min(current.AttemptCount, 6))));
            await store.SaveAsync(current with
            {
                State = FeedbackTriageStates.Failed,
                ErrorCode = SafeErrorCode(exception),
                NextAttemptAtUtc = now.Add(backoff),
                LeaseExpiresAtUtc = null,
                UpdatedAtUtc = now
            }, cancellationToken);
            logger.LogWarning("Feedback triage failed for {SourceKind} {SourceId} with {ErrorCode}",
                current.SourceKind, current.SourceId, SafeErrorCode(exception));
        }
    }

    private async Task HandleRecurringErrorAsync(FeedbackTriageRecord item, CancellationToken cancellationToken)
    {
        var windowStart = timeProvider.GetUtcNow().UtcDateTime.AddHours(-settings.RecurrenceWindowHours);
        var count = await store.CountMatchingReportsAsync(
            item.SourceKind, item.Fingerprint!, windowStart,
            settings.ConfidenceThresholdPercent / 100d, cancellationToken);
        var groupMarker = $"morwalpiz-triage-group:{item.SourceKind}:{item.Fingerprint}";
        await store.EnsureGroupAsync(item.SourceKind, item.Fingerprint!, groupMarker,
            timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        var group = await store.GetGroupAsync(item.SourceKind, item.Fingerprint!, cancellationToken);
        if (group is null) throw new InvalidOperationException("The triage group could not be loaded.");

        if (group.State == FeedbackTriageStates.Created)
        {
            await store.UpdateMatchingReportsWithIssueAsync(
                item.SourceKind, item.Fingerprint!, settings.ConfidenceThresholdPercent / 100d,
                group.IssueNumber!.Value, group.IssueUrl!,
                timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
            await store.SaveAsync(item with
            {
                State = FeedbackTriageStates.Created,
                IssueNumber = group.IssueNumber,
                IssueUrl = group.IssueUrl,
                UpdatedAtUtc = timeProvider.GetUtcNow().UtcDateTime
            }, cancellationToken);
            return;
        }

        if (count < settings.RecurrenceCount || group.State is FeedbackTriageStates.Unknown or FeedbackTriageStates.CreateAttemptStarted)
            return;

        await CreateIssueAsync(group with
        {
            Category = "TemporaryError",
            Confidence = item.Confidence
        }, "repeated-temporary-error", cancellationToken);
        group = await store.GetGroupAsync(item.SourceKind, item.Fingerprint!, cancellationToken);
        if (group?.State == FeedbackTriageStates.Created)
        {
            await store.UpdateMatchingReportsWithIssueAsync(
                item.SourceKind, item.Fingerprint!, settings.ConfidenceThresholdPercent / 100d,
                group.IssueNumber!.Value, group.IssueUrl!,
                timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
            await store.SaveAsync(item with
            {
                State = FeedbackTriageStates.Created,
                IssueNumber = group.IssueNumber,
                IssueUrl = group.IssueUrl,
                UpdatedAtUtc = timeProvider.GetUtcNow().UtcDateTime
            }, cancellationToken);
        }
    }

    private async Task RetryGroupIssueAsync(FeedbackTriageRecord group, CancellationToken cancellationToken)
    {
        var sourceKind = group.OperationMarker.Split(':').ElementAtOrDefault(2);
        if (group.Fingerprint is null || sourceKind is not ("Feedback" or "TravelReport"))
        {
            await store.SaveAsync(group with
            {
                State = FeedbackTriageStates.Failed,
                ErrorCode = "group_metadata_invalid",
                NextAttemptAtUtc = timeProvider.GetUtcNow().UtcDateTime.AddHours(24),
                LeaseExpiresAtUtc = null,
                UpdatedAtUtc = timeProvider.GetUtcNow().UtcDateTime
            }, cancellationToken);
            return;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var count = await store.CountMatchingReportsAsync(
            sourceKind, group.Fingerprint, now.AddHours(-settings.RecurrenceWindowHours),
            settings.ConfidenceThresholdPercent / 100d, cancellationToken);
        if (count < settings.RecurrenceCount)
        {
            await store.SaveAsync(group with
            {
                State = FeedbackTriageStates.Failed,
                ErrorCode = "recurrence_window_elapsed",
                NextAttemptAtUtc = now.AddHours(24),
                LeaseExpiresAtUtc = null,
                UpdatedAtUtc = now
            }, cancellationToken);
            return;
        }

        await CreateIssueAsync(group with
        {
            Category = "TemporaryError",
            Confidence = 1,
            LeaseExpiresAtUtc = null
        }, "repeated-temporary-error", cancellationToken);
        var updatedGroup = await store.GetGroupAsync(sourceKind, group.Fingerprint, cancellationToken);
        if (updatedGroup?.State == FeedbackTriageStates.Created)
        {
            await store.UpdateMatchingReportsWithIssueAsync(
                sourceKind, group.Fingerprint, settings.ConfidenceThresholdPercent / 100d,
                updatedGroup.IssueNumber!.Value, updatedGroup.IssueUrl!,
                timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        }
    }

    private async Task CreateIssueAsync(
        FeedbackTriageRecord item, string titleKind, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var createdToday = await store.GetCreatedIssuesSinceAsync(now.AddDays(-1), cancellationToken);
        if (createdToday.Select(created => created.IssueNumber).Distinct().Count() >= settings.IssueLimitPerDay)
        {
            await store.SaveAsync(item with
            {
                State = FeedbackTriageStates.Failed,
                ErrorCode = "daily_issue_limit",
                NextAttemptAtUtc = now.AddHours(1),
                UpdatedAtUtc = now
            }, cancellationToken);
            return;
        }

        if ((item.SourceKind is "Feedback" or "TravelReport") &&
            !await IsSourceEligibleAsync(item, cancellationToken))
        {
            await SaveStateAsync(item, FeedbackTriageStates.NotEligible, "source_no_longer_eligible",
                timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
            return;
        }

        if (!await store.TryStartIssueCreationAsync(item, now, cancellationToken))
            return;

        var marker = item.OperationMarker;
        var sourceLink = item.SourceKind switch
        {
            "Feedback" => $"{settings.AdminOrigin!.TrimEnd('/')}/feedback/{Uri.EscapeDataString(item.SourceId)}",
            "TravelReport" => $"{settings.AdminOrigin!.TrimEnd('/')}/travel-reports",
            "Group" => $"{settings.AdminOrigin!.TrimEnd('/')}/travel-reports",
            _ => settings.AdminOrigin!
        };
        var title = titleKind == "repeated-temporary-error"
            ? "Repeated temporary error reported"
            : $"Reported code issue ({item.SourceKind})";
        var body = $"Automated triage identified a report requiring code review.\n\n" +
                   $"Source: {item.SourceKind}\n" +
                   $"Reference: {item.SourceId}\n" +
                   $"Classification: {item.Category}\n" +
                   $"Confidence: {item.Confidence:0.00}\n\n" +
                   $"Review report in BackOffice: {sourceLink}\n\n<!-- {marker} -->";

        try
        {
            var issue = await github.CreateAsync(title, body, marker, cancellationToken);
            await store.SaveAsync(item with
            {
                State = FeedbackTriageStates.Created,
                IssueNumber = issue.Number,
                IssueUrl = issue.Url,
                ErrorCode = null,
                UpdatedAtUtc = timeProvider.GetUtcNow().UtcDateTime
            }, cancellationToken);
        }
        catch
        {
            await store.SaveAsync(item with
            {
                State = FeedbackTriageStates.Unknown,
                ErrorCode = "github_outcome_unknown",
                UpdatedAtUtc = timeProvider.GetUtcNow().UtcDateTime
            }, cancellationToken);
        }
    }

    private async Task ReconcileUnknownAsync(CancellationToken cancellationToken)
    {
        var candidates = await database.GetCollection<FeedbackTriageRecord>(DbCollections.FeedbackTriage)
            .Find(item => item.State == FeedbackTriageStates.Unknown ||
                          item.State == FeedbackTriageStates.CreateAttemptStarted)
            .Limit(settings.BatchSize)
            .ToListAsync(cancellationToken);
        foreach (var item in candidates)
        {
            try
            {
                if (item.SourceKind == "Feedback" && await IsSystemDiagnosticAsync(item.SourceId, cancellationToken))
                {
                    await store.DeleteAsync(item, cancellationToken);
                    continue;
                }

                var match = await github.FindByMarkerAsync(item.OperationMarker, cancellationToken);
                if (!match.HasValue) continue;
                await store.SaveAsync(item with
                {
                    State = FeedbackTriageStates.Created,
                    IssueNumber = match.Value.Number,
                    IssueUrl = match.Value.Url,
                    ErrorCode = null,
                    UpdatedAtUtc = timeProvider.GetUtcNow().UtcDateTime
                }, cancellationToken);
                if (item.SourceKind == "Group" && item.Fingerprint is not null)
                {
                    var sourceKind = item.OperationMarker.Split(':').ElementAtOrDefault(2);
                    if (sourceKind is "Feedback" or "TravelReport")
                    {
                        await store.UpdateMatchingReportsWithIssueAsync(
                            sourceKind, item.Fingerprint, settings.ConfidenceThresholdPercent / 100d,
                            match.Value.Number, match.Value.Url,
                            timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
                    }
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning("GitHub issue reconciliation failed for triage record {RecordId} with {ErrorCode}",
                    item.Id, SafeErrorCode(exception));
            }
        }
    }

    private async Task<bool> IsSystemDiagnosticAsync(string feedbackId, CancellationToken cancellationToken) =>
        await database.GetCollection<Feedback>(DbCollections.Feedback)
            .Find(source => source.Id == feedbackId && source.Source == FeedbackSources.System)
            .AnyAsync(cancellationToken);

    private async Task<string?> GetSourceTextAsync(FeedbackTriageRecord item, CancellationToken cancellationToken)
    {
        if (item.SourceKind == "Feedback")
        {
            var feedback = await database.GetCollection<Feedback>(DbCollections.Feedback)
                .Find(source => source.Id == item.SourceId &&
                                source.Source != FeedbackSources.System &&
                                source.ExpiresAtUtc > timeProvider.GetUtcNow().UtcDateTime)
                .FirstOrDefaultAsync(cancellationToken);
            return feedback?.Description;
        }

        if (item.SourceKind == "TravelReport")
        {
            var report = await database.GetCollection<TravelReport>(DbCollections.TravelReports)
                .Find(source => source.Id == item.SourceId)
                .FirstOrDefaultAsync(cancellationToken);
            return report?.Reason;
        }

        return null;
    }

    private async Task<bool> IsSourceEligibleAsync(FeedbackTriageRecord item, CancellationToken cancellationToken)
    {
        if (item.SourceKind == "Feedback")
            return await database.GetCollection<Feedback>(DbCollections.Feedback)
                .Find(source => source.Id == item.SourceId && source.Source != FeedbackSources.System &&
                                source.Status == FeedbackStatus.New &&
                                source.ExpiresAtUtc > timeProvider.GetUtcNow().UtcDateTime)
                .AnyAsync(cancellationToken);

        if (item.SourceKind == "TravelReport")
            return await database.GetCollection<TravelReport>(DbCollections.TravelReports)
                .Find(source => source.Id == item.SourceId && source.ReviewStatus == TravelReportReviewStatus.Open)
                .AnyAsync(cancellationToken);

        return false;
    }

    private string Fingerprint(string sourceKind, string text)
    {
        var normalized = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .ToUpperInvariant();
        var key = Encoding.UTF8.GetBytes(settings.Recurrence.HmacKey!);
        var digest = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes($"{sourceKind}:{normalized}"));
        return Convert.ToHexString(digest);
    }

    private async Task SaveStateAsync(
        FeedbackTriageRecord item, string state, string errorCode, DateTime now, CancellationToken cancellationToken) =>
        await store.SaveAsync(item with
        {
            State = state,
            ErrorCode = errorCode,
            LeaseExpiresAtUtc = null,
            UpdatedAtUtc = now
        }, cancellationToken);

    private static string SafeErrorCode(Exception exception) => exception switch
    {
        TimeoutException => "provider_timeout",
        HttpRequestException http when http.StatusCode == HttpStatusCode.TooManyRequests => "provider_rate_limited",
        HttpRequestException => "external_service_error",
        _ => "triage_processing_error"
    };

    private static FeedbackTriageAdminSummary ToSummary(FeedbackTriageRecord item) =>
        new(item.State, item.Category, item.Confidence, item.ErrorCode, item.IssueNumber, item.IssueUrl);
}
