using MongoDB.Bson;
using MongoDB.Driver;
using MorWalPizVideo.Domain.BlogInteractions;
using MorWalPizVideo.Domain.Workshop;
using MorWalPizVideo.Domain.Travel;
using MorWalPizVideo.Domain.ContentIndexes;
using MorWalPizVideo.Models.Constraints;

namespace MorWalPizVideo.BackOffice.Services;

public sealed record MongoIndexManifestEntry(
    string Key,
    string Collection,
    string Name,
    BsonDocument Keys,
    bool Unique = false,
    BsonDocument? PartialFilter = null,
    Collation? Collation = null,
    TimeSpan? ExpireAfter = null);

public sealed record MongoIndexAuditItem(
    string Key,
    string Collection,
    string Name,
    bool Exists,
    string SpecJson);

public sealed record MongoIndexDiagnosticsResult(
    string AttemptId,
    DateTime CapturedAtUtc,
    IReadOnlyList<MongoIndexCollectionDiagnostic> Collections)
{
    public bool HasInspectionFailures => Collections.Any(collection => collection.Status == "failed");
}

public sealed record MongoIndexCollectionDiagnostic(
    string Collection,
    string Status,
    IReadOnlyList<MongoIndexActualDefinition> ActualIndexes,
    IReadOnlyList<MongoIndexExpectedDefinition> ExpectedIndexes,
    string? ErrorCode);

public sealed record MongoIndexActualDefinition(string Name, string SpecJson);

public sealed record MongoIndexExpectedDefinition(
    string Key,
    string Name,
    string Status,
    string ExpectedSpecJson,
    string? ActualSameNameSpecJson,
    IReadOnlyList<string> Differences,
    IReadOnlyList<string> SameKeyPatternIndexNames,
    IReadOnlyList<string> EquivalentIndexNames);

public sealed record MongoIndexApplyResult(
    string Key,
    string Collection,
    string Name,
    string Action);

public sealed record MongoIndexRemovalEntry(
    string Key,
    string Collection,
    string Name,
    string ReplacementKey);

public sealed record MongoIndexRemovalResult(
    string Key,
    string Collection,
    string Name,
    string Action);

public sealed class MongoIndexOperationValidationException(string message) : Exception(message);

public sealed class MongoIndexOperationException(
    string message,
    Exception innerException,
    MongoIndexManifestEntry? entry = null,
    string phase = "apply",
    string? attemptId = null)
    : Exception(message, innerException)
{
    public MongoIndexManifestEntry? Entry { get; } = entry;
    public string Phase { get; } = phase;
    public string? AttemptId { get; } = attemptId;
}

public interface IMongoIndexOperationsService
{
    Task<MongoIndexDiagnosticsResult> DiagnoseAsync(
        IList<string>? keys = null, CancellationToken cancellationToken = default);
    Task<IList<MongoIndexAuditItem>> AuditAsync(
        IList<string>? keys = null, CancellationToken cancellationToken = default, string? attemptId = null);
    Task<IList<MongoIndexApplyResult>> ApplyAsync(
        IList<string> approvedKeys, CancellationToken cancellationToken = default, string? attemptId = null);
    Task<IList<MongoIndexRemovalResult>> RemoveAsync(IList<string> approvedRemovalKeys, CancellationToken cancellationToken = default);
}

public sealed class MongoIndexOperationsService(IMongoDatabase database) : IMongoIndexOperationsService
{
    private static readonly HashSet<string> DiagnosticIndexFields = new(StringComparer.Ordinal)
    {
        "name",
        "key",
        "unique",
        "sparse",
        "partialFilterExpression",
        "collation",
        "expireAfterSeconds",
        "v",
        "hidden",
        "wildcardProjection",
        "weights",
        "default_language",
        "language_override",
        "textIndexVersion",
        "2dsphereIndexVersion",
        "bits",
        "min",
        "max",
        "bucketSize",
        "storageEngine"
    };

    internal static readonly IReadOnlyList<MongoIndexManifestEntry> Manifest =
    [
        new(
            Key: "emailhistory.expiresat.ttl",
            Collection: DbCollections.EmailHistory,
            Name: "ix_emailhistory_expiresat_ttl",
            Keys: new BsonDocument("expiresAtUtc", 1),
            ExpireAfter: TimeSpan.Zero),
        new(
            Key: "emailhistory.attemptedat.id",
            Collection: DbCollections.EmailHistory,
            Name: "ix_emailhistory_attemptedat_id",
            Keys: new BsonDocument { { "attemptedAtUtc", -1 }, { "_id", -1 } }),
        new(
            Key: "emailhistory.status.purpose.attemptedat",
            Collection: DbCollections.EmailHistory,
            Name: "ix_emailhistory_status_purpose_attemptedat",
            Keys: new BsonDocument { { "status", 1 }, { "purpose", 1 }, { "attemptedAtUtc", -1 }, { "_id", -1 } }),
        new(
            Key: "shortlinks.code.unique",
            Collection: DbCollections.ShortLinks,
            Name: "ux_shortlinks_code",
            Keys: new BsonDocument("code", 1),
            Unique: true),
        new(
            Key: "shortlinkrequestevents.shortlinkid_timestamp_desc",
            Collection: DbCollections.ShortLinkRequestEvents,
            Name: "ix_shortlinkrequestevents_shortlinkid_timestamp_desc",
            Keys: new BsonDocument { { "shortLinkId", 1 }, { "timestamp", -1 } }),
        new(
            Key: "shortlinkrequestevents.expiresat.ttl",
            Collection: DbCollections.ShortLinkRequestEvents,
            Name: "ix_shortlinkrequestevents_expiresat_ttl",
            Keys: new BsonDocument("expiresAt", 1),
            ExpireAfter: TimeSpan.Zero),
        new(
            Key: "customformresponses.formid_submittedat_desc",
            Collection: DbCollections.CustomFormResponses,
            Name: "ix_customformresponses_formid_submittedat_desc",
            Keys: new BsonDocument { { "formId", 1 }, { "submittedAt", -1 } }),
        new(
            Key: "customformresponses.processingstatus_leaseuntil",
            Collection: DbCollections.CustomFormResponses,
            Name: "ix_customformresponses_processingstatus_leaseuntil",
            Keys: new BsonDocument { { "processingStatus", 1 }, { "processingLeaseUntil", 1 } }),
        new(
            Key: "customformresponses.formid_responseid.unique",
            Collection: DbCollections.CustomFormResponses,
            Name: "ux_customformresponses_formid_responseid",
            Keys: new BsonDocument { { "formId", 1 }, { "responseId", 1 } },
            Unique: true),
        new(
            Key: "youtubecontent_isprivate_creation_desc",
            Collection: DbCollections.YouTubeContent,
            Name: "ix_youtubecontent_isprivate_creation_desc",
            Keys: new BsonDocument { { "isPrivate", 1 }, { "creationDateTime", -1 } }),
        new(
            Key: "blog.channel_slug.unique",
            Collection: DbCollections.BlogPosts,
            Name: "blog_channel_slug_unique",
            Keys: new BsonDocument { { "ChannelId", 1 }, { "Slug", 1 } },
            Unique: true),
        new(
            Key: "blog.channel_publishedat_id",
            Collection: DbCollections.BlogPosts,
            Name: "blog_channel_publishedat_id",
            Keys: new BsonDocument
            {
                { "channelId", 1 },
                { "publishedAt", -1 },
                { "_id", 1 }
            }),
        .. YouTubeContentMongoIndexes.Manifest.Select(index => new MongoIndexManifestEntry(
            index.Key,
            index.Collection,
            index.Name,
            index.Keys,
            index.Unique)),
        new(
            Key: "pages_url.unique",
            Collection: DbCollections.Pages,
            Name: "ux_pages_url_ci",
            Keys: new BsonDocument("url", 1),
            Unique: true),
        new(
            Key: "navigation_channel.unique",
            Collection: DbCollections.ChannelNavigations,
            Name: "ux_navigation_channel",
            Keys: new BsonDocument("channelId", 1),
            Unique: true),
        new(
            Key: "videoimportersettings.channelid.unique",
            Collection: DbCollections.VideoImporterChannelSettings,
            Name: "ux_videoimportersettings_channelid",
            Keys: new BsonDocument("channelId", 1),
            Unique: true),
        new(
            Key: "quickactionpreferences.user_channel.unique",
            Collection: DbCollections.BackOfficeQuickActionPreferences,
            Name: "ux_quickactionpreferences_user_channel",
            Keys: new BsonDocument { { "userId", 1 }, { "channelId", 1 } },
            Unique: true),
        new(
            Key: "compilations_url.unique",
            Collection: DbCollections.Compilations,
            Name: "ux_compilations_url_ci",
            Keys: new BsonDocument("url", 1),
            Unique: true),
        new(
            Key: "quicklinks_url.unique",
            Collection: DbCollections.QuickLinks,
            Name: "ux_quicklinks_url_ci",
            Keys: new BsonDocument("url", 1),
            Unique: true),
        new(
            Key: "customforms_channelid_url.unique",
            Collection: DbCollections.CustomForms,
            Name: "ux_customforms_channelid_url",
            Keys: new BsonDocument { { "channelId", 1 }, { "url", 1 } },
            Unique: true,
            PartialFilter: new BsonDocument("channelId", new BsonDocument("$exists", true))),
        new(
            Key: "surveys_channelid_url.unique",
            Collection: DbCollections.Surveys,
            Name: "ux_surveys_channelid_url",
            Keys: new BsonDocument { { "channelId", 1 }, { "url", 1 } },
            Unique: true),
        new(
            Key: "surveys_channelid_lifecycle_window",
            Collection: DbCollections.Surveys,
            Name: "ix_surveys_channelid_lifecycle_window",
            Keys: new BsonDocument { { "channelId", 1 }, { "lifecycle", 1 }, { "fromUtc", 1 }, { "toUtc", 1 } }),
        new(
            Key: "calendarevents_creation_desc",
            Collection: DbCollections.CalendarEvents,
            Name: "ix_calendarevents_creation_desc",
            Keys: new BsonDocument("creationDateTime", -1)),
        new(
            Key: "reservationevents_channel_calendar.unique",
            Collection: DbCollections.ReservationEvents,
            Name: "ux_reservationevents_channel_calendar",
            Keys: new BsonDocument { { "channelId", 1 }, { "calendarEventId", 1 } },
            Unique: true),
        new(
            Key: "reservationevents_channel_slug.unique",
            Collection: DbCollections.ReservationEvents,
            Name: "ux_reservationevents_channel_slug",
            Keys: new BsonDocument { { "channelId", 1 }, { "slug", 1 } },
            Unique: true,
            PartialFilter: new BsonDocument("slug", new BsonDocument("$type", "string"))),
        new(
            Key: "reservationevents_calendar_id_sort",
            Collection: DbCollections.ReservationEvents,
            Name: "ix_reservationevents_calendar_id_sort",
            Keys: new BsonDocument
            {
                { "calendarEventId", 1 },
                { "_id", 1 }
            }),
        new(
            Key: "reservationevents_channel_published_slotstart",
            Collection: DbCollections.ReservationEvents,
            Name: "ix_reservationevents_channel_published_slotstart",
            Keys: new BsonDocument
            {
                { "channelId", 1 },
                { "published", 1 },
                { "slots.startUtc", 1 }
            }),
        new(
            Key: "reservationevents_account_slotstart_request",
            Collection: DbCollections.ReservationEvents,
            Name: "ix_reservationevents_account_slotstart_request",
            Keys: new BsonDocument
            {
                { "requests.accountId", 1 },
                { "requests.slotStartUtc", 1 },
                { "requests.id", 1 }
            }),
        new(
            Key: "reservationevents_retention_deadline",
            Collection: DbCollections.ReservationEvents,
            Name: "ix_reservationevents_retention_deadline",
            Keys: new BsonDocument("requests.retainedUntilUtc", 1)),
        new(
            Key: "askcampaigns_channelid_slug.unique",
            Collection: DbCollections.AskCampaigns,
            Name: "ux_askcampaigns_channelid_slug",
            Keys: new BsonDocument { { "channelId", 1 }, { "slug", 1 } },
            Unique: true),
        new(
            Key: "asksubmissions_campaignid_submittedat_desc",
            Collection: DbCollections.AskSubmissions,
            Name: "ix_asksubmissions_campaignid_submittedat_desc",
            Keys: new BsonDocument { { "campaignId", 1 }, { "submittedAt", -1 } }),
        new(
            Key: "asksubmissions_retentionuntil",
            Collection: DbCollections.AskSubmissions,
            Name: "ix_asksubmissions_retentionuntil",
            Keys: new BsonDocument("retentionUntil", 1)),
        new(
            Key: "askreactions_submissionid_fingerprint.unique",
            Collection: DbCollections.AskReactions,
            Name: "ux_askreactions_submissionid_fingerprint",
            Keys: new BsonDocument { { "submissionId", 1 }, { "fingerprint", 1 } },
            Unique: true),
        new(
            Key: "faqvotes_answerid_userid.unique",
            Collection: DbCollections.FaqVotes,
            Name: "ux_faqvotes_answerid_userid",
            Keys: new BsonDocument { { "answerId", 1 }, { "userId", 1 } },
            Unique: true),
        new(
            Key: "faqanswers_faqid_channelid.unique",
            Collection: DbCollections.FaqAnswers,
            Name: "ux_faqanswers_faqid_channelid",
            Keys: new BsonDocument { { "faqId", 1 }, { "channelId", 1 } },
            Unique: true),
        new(
            Key: "faqcategories_slug.unique",
            Collection: DbCollections.FaqCategories,
            Name: "ux_faqcategories_slug",
            Keys: new BsonDocument("slug", 1),
            Unique: true),
        new(
            Key: "newsletterusers.channelid_emailhash.unique",
            Collection: DbCollections.NewsletterUsers,
            Name: "ux_newsletterusers_channelid_emailhash",
            Keys: new BsonDocument { { "channelId", 1 }, { "emailHash", 1 } },
            Unique: true),
        new(
            Key: "newsletterusers.channelid_confirmationtokenhash",
            Collection: DbCollections.NewsletterUsers,
            Name: "ix_newsletterusers_channelid_confirmationtokenhash",
            Keys: new BsonDocument { { "channelId", 1 }, { "confirmationTokenHash", 1 } }),
        new(
            Key: "newsletterusers.channelid_unsubscribetokenhash",
            Collection: DbCollections.NewsletterUsers,
            Name: "ix_newsletterusers_channelid_unsubscribetokenhash",
            Keys: new BsonDocument { { "channelId", 1 }, { "unsubscribeTokenHash", 1 } }),
        new(
            Key: "newsletterrecipients.channelid_newsletterid_userid.unique",
            Collection: DbCollections.NewsletterRecipients,
            Name: "ux_newsletterrecipients_channelid_newsletterid_userid",
            Keys: new BsonDocument { { "channelId", 1 }, { "newsletterId", 1 }, { "newsletterUserId", 1 } },
            Unique: true),
        new(
            Key: "newsletters_state_scheduledat",
            Collection: DbCollections.Newsletters,
            Name: "ix_newsletters_state_scheduledat",
            Keys: new BsonDocument { { "state", 1 }, { "scheduledAtUtc", 1 } }),
        new(
            Key: "newsletterevents.channelid_newsletterid_type_occurredat",
            Collection: DbCollections.NewsletterEvents,
            Name: "ix_newsletterevents_channelid_newsletterid_type_occurredat",
            Keys: new BsonDocument { { "channelId", 1 }, { "newsletterId", 1 }, { "type", 1 }, { "occurredAt", -1 } }),
        new(
            Key: "socialassets.channelid_idempotencykey.unique",
            Collection: DbCollections.SocialAssets,
            Name: "ux_socialassets_channelid_idempotencykey",
            Keys: new BsonDocument { { "channelId", 1 }, { "idempotencyKey", 1 } },
            Unique: true),
        new(
            Key: "publicaccounts.normalizedusername.unique",
            Collection: DbCollections.PublicAccounts,
            Name: "ux_publicaccounts_normalizedusername",
            Keys: new BsonDocument("normalizedUsername", 1),
            Unique: true),
        new(
            Key: "publicaccounts.normalizedemail.unique",
            Collection: DbCollections.PublicAccounts,
            Name: "ux_publicaccounts_normalizedemail",
            Keys: new BsonDocument("normalizedEmail", 1),
            Unique: true),
        .. BlogInteractionMongoIndexes.Manifest.Select(index => new MongoIndexManifestEntry(
            index.Key,
            index.Collection,
            index.Name,
            index.Keys,
            index.Unique)),
        new(
            Key: "publicaccountsessions.expiresat.ttl",
            Collection: DbCollections.PublicAccountSessions,
            Name: "ix_publicaccountsessions_expiresat_ttl",
            Keys: new BsonDocument("expiresAt", 1),
            ExpireAfter: TimeSpan.Zero),
        new(
            Key: "publicaccountsessions.tokenhash",
            Collection: DbCollections.PublicAccountSessions,
            Name: "ix_publicaccountsessions_tokenhash",
            Keys: new BsonDocument("tokenHash", 1)),
        new(
            Key: "feedback.requestid.unique",
            Collection: DbCollections.Feedback,
            Name: "ux_feedback_requestid",
            Keys: new BsonDocument("requestId", 1),
            Unique: true),
        new(
            Key: "feedback.diagnostic_deduplication.unique",
            Collection: DbCollections.Feedback,
            Name: "ux_feedback_diagnostic_deduplication",
            Keys: new BsonDocument("diagnosticDeduplicationKey", 1),
            Unique: true,
            PartialFilter: new BsonDocument(
                "diagnosticDeduplicationKey",
                new BsonDocument("$type", "string"))),
        new(
            Key: "feedback.createdat_desc",
            Collection: DbCollections.Feedback,
            Name: "ix_feedback_creationdatetime_desc",
            Keys: new BsonDocument { { "creationDateTime", -1 }, { "_id", -1 } }),
        new(
            Key: "feedback.status_application_created_desc",
            Collection: DbCollections.Feedback,
            Name: "ix_feedback_status_application_creationdatetime_desc",
            Keys: new BsonDocument { { "status", 1 }, { "application", 1 }, { "creationDateTime", -1 }, { "_id", -1 } }),
        new(
            Key: "feedback.status_createdat_id",
            Collection: DbCollections.Feedback,
            Name: "ix_feedback_status_creationdatetime_id",
            Keys: new BsonDocument { { "status", 1 }, { "creationDateTime", 1 }, { "_id", 1 } }),
        new(
            Key: "feedback.reporter_application_created_desc",
            Collection: DbCollections.Feedback,
            Name: "ix_feedback_reporter_application_creationdatetime_desc",
            Keys: new BsonDocument { { "reporterAccountId", 1 }, { "application", 1 }, { "creationDateTime", -1 }, { "_id", -1 } }),
        new(
            Key: "feedback.expiresat.ttl",
            Collection: DbCollections.Feedback,
            Name: "ix_feedback_expiresat_ttl",
            Keys: new BsonDocument("expiresAtUtc", 1),
            ExpireAfter: TimeSpan.Zero),
        new(
            Key: "travelreports.reviewstatus_createdat_id",
            Collection: DbCollections.TravelReports,
            Name: "ix_travelreports_reviewstatus_createdat_id",
            Keys: new BsonDocument { { "reviewStatus", 1 }, { "createdAt", 1 }, { "_id", 1 } }),
        new(
            Key: "feedbacktriage.state_nextattempt_lease",
            Collection: DbCollections.FeedbackTriage,
            Name: "ix_feedbacktriage_state_nextattempt_lease",
            Keys: new BsonDocument { { "state", 1 }, { "nextAttemptAtUtc", 1 }, { "leaseExpiresAtUtc", 1 } }),
        new(
            Key: "feedbacktriage.source_fingerprint_category_created",
            Collection: DbCollections.FeedbackTriage,
            Name: "ix_feedbacktriage_source_fingerprint_category_created",
            Keys: new BsonDocument
            {
                { "sourceKind", 1 },
                { "fingerprint", 1 },
                { "category", 1 },
                { "sourceCreatedAtUtc", 1 }
            }),
        new(
            Key: "feedbacktriage.state_createattempt",
            Collection: DbCollections.FeedbackTriage,
            Name: "ix_feedbacktriage_state_createattempt",
            Keys: new BsonDocument { { "state", 1 }, { "createAttemptAtUtc", 1 } }),
        new(
            Key: "feedbacktriage.expiresat.ttl",
            Collection: DbCollections.FeedbackTriage,
            Name: "ix_feedbacktriage_expiresat_ttl",
            Keys: new BsonDocument("expiresAtUtc", 1),
            ExpireAfter: TimeSpan.Zero),
        .. WorkshopMongoIndexes.Manifest.Select(index => new MongoIndexManifestEntry(
            index.Key,
            index.Collection,
            index.Name,
            index.Keys,
            index.Unique,
            index.PartialFilter)),
        .. TravelMongoIndexes.Manifest.Select(index => new MongoIndexManifestEntry(
            index.Key,
            index.Collection,
            index.Name,
            index.Keys,
            index.Unique,
            ExpireAfter: index.ExpireAfter))
    ];

    internal static readonly IReadOnlyList<MongoIndexRemovalEntry> RemovalManifest =
    [
        new(
            Key: "shortlinks_code_collation",
            Collection: DbCollections.ShortLinks,
            Name: "ux_shortlinks_code_ci",
            ReplacementKey: "shortlinks.code.unique"),
        new(
            Key: "pages_url",
            Collection: DbCollections.Pages,
            Name: "ix_pages_url",
            ReplacementKey: "pages_url.unique")
    ];

    public async Task<IList<MongoIndexAuditItem>> AuditAsync(
        IList<string>? keys = null,
        CancellationToken cancellationToken = default,
        string? attemptId = null)
    {
        var selected = FilterManifest(keys, rejectUnknownKeys: false);
        var results = new List<MongoIndexAuditItem>(selected.Count);

        foreach (var entry in selected)
        {
            var collection = database.GetCollection<BsonDocument>(entry.Collection);
            List<BsonDocument> indexDocs;
            try
            {
                indexDocs = await ListIndexesAsync(collection, cancellationToken);
            }
            catch (MongoException exception)
            {
                throw CreateOperationException(
                    $"Could not audit Mongo index '{entry.Key}'.",
                    exception,
                    entry,
                    "audit",
                    attemptId);
            }

            var exists = HasExpectedOrApprovedLegacyDefinition(indexDocs, entry);
            results.Add(new MongoIndexAuditItem(entry.Key, entry.Collection, entry.Name, exists, entry.Keys.ToJson()));
        }

        return results;
    }

    public async Task<MongoIndexDiagnosticsResult> DiagnoseAsync(
        IList<string>? keys = null,
        CancellationToken cancellationToken = default)
    {
        var selected = FilterManifest(keys, rejectUnknownKeys: true);
        var collections = new List<MongoIndexCollectionDiagnostic>();

        foreach (var group in selected.GroupBy(entry => entry.Collection, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var collection = database.GetCollection<BsonDocument>(group.Key);

            try
            {
                var cursor = await collection.Indexes.ListAsync(cancellationToken);
                var indexDocuments = await cursor.ToListAsync(cancellationToken);
                var actualIndexes = indexDocuments
                    .Select(index => new MongoIndexActualDefinition(
                        index.GetValue("name", string.Empty).AsString,
                        ToDiagnosticSpec(index).ToJson()))
                    .ToArray();
                var expectedIndexes = group
                    .Select(entry => BuildExpectedDefinitionDiagnostic(entry, indexDocuments))
                    .ToArray();

                collections.Add(new MongoIndexCollectionDiagnostic(
                    group.Key,
                    "inspected",
                    actualIndexes,
                    expectedIndexes,
                    null));
            }
            catch (MongoCommandException exception) when (IsNamespaceNotFound(exception))
            {
                collections.Add(new MongoIndexCollectionDiagnostic(
                    group.Key,
                    "missing_collection",
                    [],
                    group.Select(entry =>
                            BuildExpectedDefinitionDiagnostic(entry, []) with
                            {
                                Status = "missing_collection"
                            })
                        .ToArray(),
                    null));
            }
            catch (MongoException exception)
            {
                collections.Add(new MongoIndexCollectionDiagnostic(
                    group.Key,
                    "failed",
                    [],
                    group.Select(entry => new MongoIndexExpectedDefinition(
                            entry.Key,
                            entry.Name,
                            "inspection_failed",
                            BuildExpectedSpec(entry).ToJson(),
                            null,
                            [],
                            [],
                            []))
                        .ToArray(),
                    GetDiagnosticErrorCode(exception)));
            }
        }

        return new MongoIndexDiagnosticsResult(
            Guid.NewGuid().ToString("N"),
            DateTime.UtcNow,
            collections);
    }

    internal static MongoIndexExpectedDefinition BuildExpectedDefinitionDiagnostic(
        MongoIndexManifestEntry expected,
        IReadOnlyList<BsonDocument> actualIndexes)
    {
        var namedIndex = actualIndexes.FirstOrDefault(index =>
            string.Equals(index.GetValue("name", string.Empty).AsString, expected.Name, StringComparison.Ordinal));
        var differences = namedIndex is null ? [] : GetDefinitionDifferences(namedIndex, expected);
        var matches = namedIndex is not null &&
            differences.Count == 0 &&
            HasExpectedDefinition(namedIndex, expected);
        var matchesApprovedLegacyName = namedIndex is null &&
            HasExpectedOrApprovedLegacyDefinition(actualIndexes, expected);

        return new MongoIndexExpectedDefinition(
            expected.Key,
            expected.Name,
            matches
                ? "exact_match"
                : namedIndex is not null
                    ? "same_name_conflict"
                    : matchesApprovedLegacyName
                        ? "equivalent"
                        : "missing",
            BuildExpectedSpec(expected).ToJson(),
            namedIndex is null ? null : ToDiagnosticSpec(namedIndex).ToJson(),
            differences,
            actualIndexes
                .Where(index =>
                    index.TryGetValue("key", out var keys) &&
                    keys.IsBsonDocument &&
                    keys.AsBsonDocument.Equals(expected.Keys))
                .Select(index => index.GetValue("name", string.Empty).AsString)
                .ToArray(),
            actualIndexes
                .Where(index =>
                    !string.Equals(
                        index.GetValue("name", string.Empty).AsString,
                        expected.Name,
                        StringComparison.Ordinal) &&
                    GetDefinitionDifferences(index, expected).Count == 0 &&
                    HasExpectedDefinition(index, expected))
                .Select(index => index.GetValue("name", string.Empty).AsString)
                .ToArray());
    }

    internal static BsonDocument ToDiagnosticSpec(BsonDocument indexDocument) =>
        new(indexDocument.Elements.Where(element => DiagnosticIndexFields.Contains(element.Name)));

    private static BsonDocument BuildExpectedSpec(MongoIndexManifestEntry entry)
    {
        var spec = new BsonDocument
        {
            { "name", entry.Name },
            { "key", entry.Keys },
            { "unique", entry.Unique },
            { "sparse", false }
        };
        if (entry.PartialFilter is not null)
            spec.Add("partialFilterExpression", entry.PartialFilter);
        if (entry.Collation is not null)
            spec.Add("collation", entry.Collation.ToBsonDocument());
        if (entry.ExpireAfter is not null)
            spec.Add("expireAfterSeconds", (long)entry.ExpireAfter.Value.TotalSeconds);

        return spec;
    }

    private static List<string> GetDefinitionDifferences(
        BsonDocument actual,
        MongoIndexManifestEntry expected)
    {
        var differences = new List<string>();
        if (!actual.TryGetValue("key", out var actualKeys) ||
            !actualKeys.IsBsonDocument ||
            !actualKeys.AsBsonDocument.Equals(expected.Keys))
            differences.Add("key");
        if (actual.GetValue("unique", false).ToBoolean() != expected.Unique)
            differences.Add("unique");
        if (actual.GetValue("sparse", false).ToBoolean())
            differences.Add("sparse");
        if (!OptionalDocumentMatches(actual, "partialFilterExpression", expected.PartialFilter))
            differences.Add("partialFilterExpression");
        if (!OptionalDocumentMatches(
                actual,
                "collation",
                expected.Collation?.ToBsonDocument()))
            differences.Add("collation");
        if (!OptionalExpirationMatches(actual, expected.ExpireAfter))
            differences.Add("expireAfterSeconds");

        return differences;
    }

    private static bool OptionalDocumentMatches(
        BsonDocument actual,
        string field,
        BsonDocument? expected)
    {
        if (expected is null)
            return !actual.Contains(field);

        return actual.TryGetValue(field, out var value) &&
            value.IsBsonDocument &&
            value.AsBsonDocument.Equals(expected);
    }

    private static bool OptionalExpirationMatches(BsonDocument actual, TimeSpan? expected)
    {
        if (expected is null)
            return !actual.Contains("expireAfterSeconds");

        return actual.TryGetValue("expireAfterSeconds", out var value) &&
            value.ToInt64() == (long)expected.Value.TotalSeconds;
    }

    private static string GetDiagnosticErrorCode(MongoException exception) =>
        exception is MongoCommandException commandException
            ? $"mongo_error_{commandException.Code}"
            : exception.GetType().Name;

    public async Task<IList<MongoIndexApplyResult>> ApplyAsync(
        IList<string> approvedKeys,
        CancellationToken cancellationToken = default,
        string? attemptId = null)
    {
        var selected = FilterManifest(approvedKeys, rejectUnknownKeys: true);
        var currentAttemptId = attemptId ?? Guid.NewGuid().ToString("N");
        var audit = await AuditAsync(approvedKeys, cancellationToken, currentAttemptId);
        var auditMap = audit.ToDictionary(x => x.Key, StringComparer.OrdinalIgnoreCase);
        var results = new List<MongoIndexApplyResult>(selected.Count);

        foreach (var entry in selected)
        {
            var collection = database.GetCollection<BsonDocument>(entry.Collection);
            if (auditMap.TryGetValue(entry.Key, out var item) && item.Exists)
            {
                results.Add(new MongoIndexApplyResult(entry.Key, entry.Collection, entry.Name, "skipped_existing"));
                continue;
            }

            var options = new CreateIndexOptions<BsonDocument>
            {
                Name = entry.Name,
                Unique = entry.Unique,
                Collation = entry.Collation,
                ExpireAfter = entry.ExpireAfter,
                PartialFilterExpression = entry.PartialFilter == null
                    ? null
                    : new BsonDocumentFilterDefinition<BsonDocument>(entry.PartialFilter)
            };
            var model = new CreateIndexModel<BsonDocument>(entry.Keys, options);
            try
            {
                await EnsureCollectionExistsAsync(entry.Collection, cancellationToken);
                await collection.Indexes.CreateOneAsync(model, cancellationToken: cancellationToken);
            }
            catch (MongoCommandException exception) when (
                exception.Code is 68 or 85 or 86)
            {
                // Multiple application instances may initialize the same index at
                // startup. Re-audit before treating the concurrent create as a failure.
                List<BsonDocument> currentIndexes;
                try
                {
                    currentIndexes = await ListIndexesAsync(collection, cancellationToken);
                }
                catch (MongoException auditException)
                {
                    throw CreateOperationException(
                        $"Could not verify Mongo index '{entry.Key}' after a concurrent create.",
                        auditException,
                        entry,
                        "audit",
                        currentAttemptId);
                }
                if (HasExpectedOrApprovedLegacyDefinition(currentIndexes, entry))
                {
                    results.Add(new MongoIndexApplyResult(entry.Key, entry.Collection, entry.Name, "skipped_existing"));
                    continue;
                }

                throw CreateOperationException(
                    $"Could not apply Mongo index '{entry.Key}'.",
                    exception,
                    entry,
                    "apply",
                    currentAttemptId);
            }
            catch (MongoException exception)
            {
                throw CreateOperationException(
                    $"Could not apply Mongo index '{entry.Key}'.",
                    exception,
                    entry,
                    "apply",
                    currentAttemptId);
            }

            results.Add(new MongoIndexApplyResult(entry.Key, entry.Collection, entry.Name, "created"));
        }

        return results;
    }

    public async Task<IList<MongoIndexRemovalResult>> RemoveAsync(
        IList<string> approvedRemovalKeys,
        CancellationToken cancellationToken = default)
    {
        var selected = FilterRemovalManifest(approvedRemovalKeys);
        var results = new List<MongoIndexRemovalResult>(selected.Count);

        foreach (var removal in selected)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var replacement = Manifest.Single(entry =>
                string.Equals(entry.Key, removal.ReplacementKey, StringComparison.OrdinalIgnoreCase));
            var collection = database.GetCollection<BsonDocument>(removal.Collection);
            var indexDocs = await ListIndexesAsync(collection, cancellationToken);

            if (!TryGetIndex(indexDocs, replacement.Name, out var replacementIndex) ||
                !HasExpectedDefinition(replacementIndex, replacement))
            {
                throw new MongoIndexOperationValidationException(
                    $"Cannot remove '{removal.Key}': replacement index '{replacement.Key}' must exist as unique {{ url: 1 }}.");
            }

            var removalAction = GetRemovalAction(indexDocs, removal);
            if (removalAction == "skipped_absent")
            {
                results.Add(new MongoIndexRemovalResult(
                    removal.Key,
                    removal.Collection,
                    removal.Name,
                    "skipped_absent"));
                continue;
            }

            try
            {
                await collection.Indexes.DropOneAsync(removal.Name, cancellationToken);
                results.Add(new MongoIndexRemovalResult(
                    removal.Key,
                    removal.Collection,
                    removal.Name,
                    "removed"));
            }
            catch (MongoCommandException exception) when (IsIndexNotFound(exception))
            {
                results.Add(new MongoIndexRemovalResult(
                    removal.Key,
                    removal.Collection,
                    removal.Name,
                    "skipped_absent"));
            }
            catch (MongoException exception)
            {
                throw CreateOperationException($"Could not remove Mongo index '{removal.Key}'.", exception);
            }
        }

        return results;
    }

    internal static bool HasExpectedDefinition(BsonDocument indexDocument, MongoIndexManifestEntry expected)
    {
                var collationMatches = expected.Collation is null
                        ? !indexDocument.Contains("collation")
                        : expected.Collation.Strength is { } expectedStrength &&
                            indexDocument.TryGetValue("collation", out var collationValue) &&
                            collationValue.IsBsonDocument &&
                            collationValue.AsBsonDocument.GetValue("locale", string.Empty).AsString == expected.Collation.Locale &&
                            collationValue.AsBsonDocument.GetValue("strength", 0).ToInt32() == (int)expectedStrength;

        var partialFilterMatches = expected.PartialFilter is null
            ? !indexDocument.Contains("partialFilterExpression")
            : indexDocument.TryGetValue("partialFilterExpression", out var actualPartialFilter) &&
              actualPartialFilter.IsBsonDocument &&
              actualPartialFilter.AsBsonDocument.Equals(expected.PartialFilter);
        var expirationMatches = expected.ExpireAfter is null
            ? !indexDocument.Contains("expireAfterSeconds")
            : indexDocument.TryGetValue("expireAfterSeconds", out var actualExpiration) &&
              actualExpiration.ToInt64() == (long)expected.ExpireAfter.Value.TotalSeconds;

        return indexDocument.GetValue("unique", false).ToBoolean() == expected.Unique &&
            indexDocument.TryGetValue("key", out var actualKeys) &&
            actualKeys.IsBsonDocument &&
            actualKeys.AsBsonDocument.Equals(expected.Keys) &&
            collationMatches &&
            partialFilterMatches &&
            expirationMatches;
    }

    internal static bool HasExpectedOrApprovedLegacyDefinition(
        IReadOnlyList<BsonDocument> indexDocuments,
        MongoIndexManifestEntry expected)
    {
        var expectedNameIndex = indexDocuments.FirstOrDefault(index =>
            string.Equals(
                index.GetValue("name", string.Empty).AsString,
                expected.Name,
                StringComparison.Ordinal));
        if (expectedNameIndex is not null)
            return HasExpectedDefinition(expectedNameIndex, expected);

        return indexDocuments.Any(index =>
            RemovalManifest.Any(removal =>
                string.Equals(removal.ReplacementKey, expected.Key, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(
                    removal.Name,
                    index.GetValue("name", string.Empty).AsString,
                    StringComparison.Ordinal)) &&
            HasExpectedDefinition(index, expected));
    }

    private async Task<List<BsonDocument>> ListIndexesAsync(
        IMongoCollection<BsonDocument> collection,
        CancellationToken cancellationToken)
    {
        try
        {
            var cursor = await collection.Indexes.ListAsync(cancellationToken);
            return await cursor.ToListAsync(cancellationToken);
        }
        catch (MongoCommandException exception) when (
            exception.Code == 26 ||
            string.Equals(exception.CodeName, "NamespaceNotFound", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }
    }

    private async Task EnsureCollectionExistsAsync(string collectionName, CancellationToken cancellationToken)
    {
        var cursor = await database.ListCollectionsAsync(
            new ListCollectionsOptions { Filter = new BsonDocument("name", collectionName) },
            cancellationToken);
        if (await cursor.AnyAsync(cancellationToken))
            return;

        try
        {
            await database.CreateCollectionAsync(collectionName, cancellationToken: cancellationToken);
        }
        catch (MongoCommandException exception) when (exception.Code == 48)
        {
            // Another index operation created the collection concurrently.
        }
    }

    internal static string GetRemovalAction(
        IEnumerable<BsonDocument> indexDocuments,
        MongoIndexRemovalEntry removal)
    {
        return TryGetIndex(indexDocuments, removal.Name, out _)
            ? "removed"
            : "skipped_absent";
    }

    private static List<MongoIndexManifestEntry> FilterManifest(IList<string>? keys, bool rejectUnknownKeys)
    {
        if (keys == null || keys.Count == 0)
        {
            return [.. Manifest];
        }

        var keySet = keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (rejectUnknownKeys)
        {
            var unknownKeys = keySet
                .Where(key => Manifest.All(entry => !string.Equals(entry.Key, key, StringComparison.OrdinalIgnoreCase)))
                .OrderBy(key => key, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (unknownKeys.Length > 0)
            {
                throw new MongoIndexOperationValidationException(
                    $"Unknown Mongo index key(s): {string.Join(", ", unknownKeys)}.");
            }
        }

        return Manifest.Where(x => keySet.Contains(x.Key)).ToList();
    }

    private static List<MongoIndexRemovalEntry> FilterRemovalManifest(IList<string>? keys)
    {
        if (keys == null || keys.Count == 0)
        {
            throw new MongoIndexOperationValidationException("At least one approved removal key is required.");
        }

        var keySet = keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var unknownKeys = keySet
            .Where(key => RemovalManifest.All(entry => !string.Equals(entry.Key, key, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(key => key, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (unknownKeys.Length > 0)
        {
            throw new MongoIndexOperationValidationException(
                $"Unknown Mongo index removal key(s): {string.Join(", ", unknownKeys)}.");
        }

        return RemovalManifest.Where(x => keySet.Contains(x.Key)).ToList();
    }

    private static bool TryGetIndex(
        IEnumerable<BsonDocument> indexDocuments,
        string name,
        out BsonDocument indexDocument)
    {
        indexDocument = indexDocuments.FirstOrDefault(document =>
            document.GetValue("name", string.Empty).AsString == name)!;
        return indexDocument is not null;
    }

    private static bool IsIndexNotFound(MongoCommandException exception) =>
        exception.Code == 27 || string.Equals(exception.CodeName, "IndexNotFound", StringComparison.OrdinalIgnoreCase);

    private static bool IsNamespaceNotFound(MongoCommandException exception) =>
        exception.Code == 26 ||
        string.Equals(exception.CodeName, "NamespaceNotFound", StringComparison.OrdinalIgnoreCase);

    private static MongoIndexOperationException CreateOperationException(
        string message,
        MongoException exception,
        MongoIndexManifestEntry? entry = null,
        string phase = "apply",
        string? attemptId = null) =>
        new($"{message} MongoDB rejected the operation: {exception.Message}", exception, entry, phase, attemptId);
}
