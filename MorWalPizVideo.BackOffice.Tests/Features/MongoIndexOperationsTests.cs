using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using MongoDB.Bson;
using MongoDB.Driver;
using MorWalPizVideo.BackOffice.Authentication;
using MorWalPizVideo.BackOffice.Controllers;
using MorWalPizVideo.BackOffice.Services;
using MorWalPizVideo.Domain.BlogInteractions;
using MorWalPizVideo.Domain.Feedback;
using MorWalPizVideo.Domain.Interfaces;
using MorWalPizVideo.Domain.Scenarios;
using MorWalPizVideo.Domain.Workshop;
using MorWalPizVideo.Models.Models;
using MorWalPizVideo.Server.Services.Interfaces;

namespace MorWalPizVideo.BackOffice.Tests.Features;

[Trait("Category", "TestGroup:Shared")]
public sealed class MongoIndexOperationsTests
{
    [Fact]
    public async Task Removal_rejects_unknown_keys_before_accessing_database()
    {
        var service = new MongoIndexOperationsService(null!);

        var exception = await Assert.ThrowsAsync<MongoIndexOperationValidationException>(() =>
            service.RemoveAsync(["pages_url", "not-allowlisted"]));

        Assert.Contains("Unknown Mongo index removal key(s): not-allowlisted.", exception.Message);
    }

    [Fact]
    public void Removal_manifest_maps_only_the_legacy_page_index()
    {
        var entry = MongoIndexOperationsService.RemovalManifest.Single(item => item.Key == "pages_url");

        Assert.Equal("pages_url", entry.Key);
        Assert.Equal("pages", entry.Collection);
        Assert.Equal("ix_pages_url", entry.Name);
        Assert.Equal("pages_url.unique", entry.ReplacementKey);
    }

    [Fact]
    public void Blog_interaction_startup_manifest_contains_only_feature_owned_indexes()
    {
        Assert.Equal([
            "blogcomments.channel_account_request.unique",
            "blogcomments.channel_post_status_created",
            "blogcomments.channel_status_created",
            "blogcomments.channel_account_created",
            "blogreactions.channel_post_account.unique",
            "blogreactions.channel_account_created",
            "blogportalaccess.channel_account.unique"
        ], BlogInteractionMongoIndexes.Manifest.Select(index => index.Key));
        Assert.All(BlogInteractionMongoIndexes.Manifest, index =>
            Assert.Contains(MongoIndexOperationsService.Manifest, manifestEntry =>
                manifestEntry.Key == index.Key &&
                manifestEntry.Name == index.Name &&
                manifestEntry.Collection == index.Collection &&
                manifestEntry.Keys.Equals(index.Keys) &&
                manifestEntry.Unique == index.Unique));
    }

    [Fact]
    public void Workshop_causal_source_index_uniquely_guards_corrections_per_account()
    {
        var index = WorkshopMongoIndexes.Manifest.Single(item =>
            item.Key == "operations.account_causal_source.unique");

        Assert.True(index.Unique);
        Assert.Equal(
            new BsonDocument { { "accountId", 1 }, { "originalOperationId", 1 } },
            index.Keys);
        Assert.Equal(new BsonDocument("originalOperationId", new BsonDocument("$type", "string")),
            index.PartialFilter);
    }

    [Theory]
    [InlineData(26, "NamespaceNotFound", true)]
    [InlineData(26, null, true)]
    [InlineData(48, "NamespaceExists", false)]
    [InlineData(2, "BadValue", false)]
    public void Missing_collection_detection_is_limited_to_namespace_not_found(
        int code,
        string? codeName,
        bool expected)
    {
        Assert.Equal(expected, BlogInteractionMongoIndexes.IsNamespaceNotFound(code, codeName));
    }

    [Fact]
    public void Public_account_manifest_contains_required_unique_and_ttl_indexes()
    {
        var username = MongoIndexOperationsService.Manifest.Single(item => item.Key == "publicaccounts.normalizedusername.unique");
        var email = MongoIndexOperationsService.Manifest.Single(item => item.Key == "publicaccounts.normalizedemail.unique");
        var sessions = MongoIndexOperationsService.Manifest.Single(item => item.Key == "publicaccountsessions.expiresat.ttl");
        var sessionTokens = MongoIndexOperationsService.Manifest.Single(item => item.Key == "publicaccountsessions.tokenhash");

        Assert.True(username.Unique);
        Assert.Equal("normalizedUsername", username.Keys.GetElement(0).Name);
        Assert.True(email.Unique);
        Assert.Equal("normalizedEmail", email.Keys.GetElement(0).Name);
        Assert.Equal("expiresAt", sessions.Keys.GetElement(0).Name);
        Assert.Equal(TimeSpan.Zero, sessions.ExpireAfter);
        Assert.Equal("tokenHash", sessionTokens.Keys.GetElement(0).Name);
        Assert.Null(sessionTokens.ExpireAfter);
        Assert.False(sessionTokens.Unique);
    }

    [Fact]
    public void Feedback_owner_listing_has_an_additive_reporter_query_index()
    {
        var index = MongoIndexOperationsService.Manifest
            .Single(item => item.Key == "feedback.reporter_application_created_desc");

        Assert.Equal("feedback", index.Collection);
        Assert.Equal("ix_feedback_reporter_application_creationdatetime_desc", index.Name);
        Assert.Equal(new BsonDocument
        {
            { "reporterAccountId", 1 },
            { "application", 1 },
            { "creationDateTime", -1 },
            { "_id", -1 }
        }, index.Keys);
        Assert.False(index.Unique);
    }

    [Fact]
    public void Feedback_triage_manifest_covers_discovery_due_and_recurrence_queries()
    {
        Assert.Equal(
            new BsonDocument { { "status", 1 }, { "creationDateTime", 1 }, { "_id", 1 } },
            MongoIndexOperationsService.Manifest.Single(item => item.Key == "feedback.status_createdat_id").Keys);
        Assert.Equal(
            new BsonDocument { { "reviewStatus", 1 }, { "createdAt", 1 }, { "_id", 1 } },
            MongoIndexOperationsService.Manifest.Single(item => item.Key == "travelreports.reviewstatus_createdat_id").Keys);
        Assert.Equal(
            new BsonDocument { { "state", 1 }, { "nextAttemptAtUtc", 1 }, { "leaseExpiresAtUtc", 1 } },
            MongoIndexOperationsService.Manifest.Single(item => item.Key == "feedbacktriage.state_nextattempt_lease").Keys);
        Assert.Equal(
            new BsonDocument
            {
                { "sourceKind", 1 },
                { "fingerprint", 1 },
                { "category", 1 },
                { "sourceCreatedAtUtc", 1 }
            },
            MongoIndexOperationsService.Manifest.Single(
                item => item.Key == "feedbacktriage.source_fingerprint_category_created").Keys);
        Assert.Equal(
            TimeSpan.Zero,
            MongoIndexOperationsService.Manifest.Single(
                item => item.Key == "feedbacktriage.expiresat.ttl").ExpireAfter);
    }

    [Fact]
    public void Workshop_feature_manifest_is_included_in_the_central_operations_manifest()
    {
        Assert.All(WorkshopMongoIndexes.Manifest, index =>
            Assert.Contains(MongoIndexOperationsService.Manifest, manifestEntry =>
                manifestEntry.Key == index.Key &&
                manifestEntry.Name == index.Name &&
                manifestEntry.Collection == index.Collection &&
                manifestEntry.Keys.Equals(index.Keys) &&
                manifestEntry.Unique == index.Unique &&
                Equals(manifestEntry.PartialFilter, index.PartialFilter)));
    }

    [Fact]
    public void Recipe_journal_has_a_non_unique_account_recipe_date_query_index()
    {
        var index = WorkshopMongoIndexes.Manifest.Single(item =>
            item.Key == "recipejournal.account_recipe_date");

        Assert.False(index.Unique);
        Assert.Equal("workshopRecipeJournalEntries", index.Collection);
        Assert.Equal("ix_workshop_recipejournal_account_recipe_date", index.Name);
        Assert.Equal(new BsonDocument
        {
            { "accountId", 1 },
            { "recipeId", 1 },
            { "entryDate", -1 },
            { "_id", -1 }
        }, index.Keys);
        Assert.Contains(MongoIndexOperationsService.Manifest, item =>
            item.Key == index.Key && item.Name == index.Name && item.Keys.Equals(index.Keys));
    }

    [Fact]
    public void Video_importer_settings_manifest_requires_a_unique_channel_index()
    {
        var index = MongoIndexOperationsService.Manifest
            .Single(item => item.Key == "videoimportersettings.channelid.unique");

        Assert.True(index.Unique);
        Assert.Equal("videoImporterChannelSettings", index.Collection);
        Assert.Equal("channelId", index.Keys.GetElement(0).Name);
        Assert.Equal("ux_videoimportersettings_channelid", index.Name);
    }

    [Fact]
    public void Shortlink_manifest_requires_unique_normalized_code_index_without_collation()
    {
        var entry = MongoIndexOperationsService.Manifest.Single(item => item.Key == "shortlinks.code.unique");

        Assert.True(entry.Unique);
        Assert.Equal("code", entry.Keys.GetElement(0).Name);
        Assert.Null(entry.Collation);
        Assert.Equal("ux_shortlinks_code", entry.Name);
    }

    [Fact]
    public void Shortlink_collation_index_is_registered_for_removal_after_replacement()
    {
        var removal = MongoIndexOperationsService.RemovalManifest
            .Single(item => item.Key == "shortlinks_code_collation");

        Assert.Equal("ux_shortlinks_code_ci", removal.Name);
        Assert.Equal("shortlinks.code.unique", removal.ReplacementKey);
    }

    [Fact]
    public void Collated_shortlink_index_does_not_match_the_binary_definition()
    {
        var expected = MongoIndexOperationsService.Manifest
            .Single(item => item.Key == "shortlinks.code.unique");
        var collated = new BsonDocument
        {
            { "name", "ux_shortlinks_code" },
            { "key", new BsonDocument("code", 1) },
            { "unique", true },
            { "collation", new BsonDocument { { "locale", "en" }, { "strength", 2 } } }
        };

        Assert.False(MongoIndexOperationsService.HasExpectedDefinition(collated, expected));
    }

    [Fact]
    public void Replacement_definition_requires_unique_url_index()
    {
        var desired = MongoIndexOperationsService.Manifest.Single(item => item.Key == "pages_url.unique");
        var correct = new BsonDocument
        {
            { "name", "ux_pages_url_ci" },
            { "key", new BsonDocument("url", 1) },
            { "unique", true }
        };
        var nonUnique = correct.DeepClone().AsBsonDocument;
        nonUnique["unique"] = false;
        var wrongKeys = correct.DeepClone().AsBsonDocument;
        wrongKeys["key"] = new BsonDocument("url", -1);

        Assert.True(MongoIndexOperationsService.HasExpectedDefinition(correct, desired));
        Assert.False(MongoIndexOperationsService.HasExpectedDefinition(nonUnique, desired));
        Assert.False(MongoIndexOperationsService.HasExpectedDefinition(wrongKeys, desired));
    }

    [Fact]
    public void Partial_filter_definition_is_part_of_index_audit()
    {
        var expected = MongoIndexOperationsService.Manifest
            .Single(item => item.Key == "customforms_channelid_url.unique");
        var matching = new BsonDocument
        {
            { "name", expected.Name },
            { "key", expected.Keys },
            { "unique", true },
            { "partialFilterExpression", expected.PartialFilter }
        };
        var wrongFilter = matching.DeepClone().AsBsonDocument;
        wrongFilter["partialFilterExpression"] = new BsonDocument("channelId", new BsonDocument("$exists", false));
        var missingFilter = matching.DeepClone().AsBsonDocument;
        missingFilter.Remove("partialFilterExpression");

        Assert.True(MongoIndexOperationsService.HasExpectedDefinition(matching, expected));
        Assert.False(MongoIndexOperationsService.HasExpectedDefinition(wrongFilter, expected));
        Assert.False(MongoIndexOperationsService.HasExpectedDefinition(missingFilter, expected));
    }

    [Fact]
    public void Unexpected_partial_filter_is_not_treated_as_an_exact_definition()
    {
        var expected = MongoIndexOperationsService.Manifest.Single(item => item.Key == "pages_url.unique");
        var withPartialFilter = new BsonDocument
        {
            { "name", expected.Name },
            { "key", expected.Keys },
            { "unique", true },
            { "partialFilterExpression", new BsonDocument("url", new BsonDocument("$exists", true)) }
        };

        Assert.False(MongoIndexOperationsService.HasExpectedDefinition(withPartialFilter, expected));
    }

    [Fact]
    public void Removal_decision_targets_only_the_legacy_index_name()
    {
        var removal = MongoIndexOperationsService.RemovalManifest.Single(item => item.Key == "pages_url");
        var replacementOnly = new[]
        {
            new BsonDocument
            {
                { "name", "ux_pages_url_ci" },
                { "key", new BsonDocument("url", 1) },
                { "unique", true }
            }
        };
        var legacyPresent = replacementOnly.Append(new BsonDocument
        {
            { "name", "ix_pages_url" },
            { "key", new BsonDocument("url", 1) }
        });

        Assert.Equal("skipped_absent", MongoIndexOperationsService.GetRemovalAction(replacementOnly, removal));
        Assert.Equal("removed", MongoIndexOperationsService.GetRemovalAction(legacyPresent, removal));
    }

    [Fact]
    public void Remove_route_is_api_key_protected_and_has_explicit_route()
    {
        var controller = typeof(MongoIndexesController);
        var action = controller.GetMethod(nameof(MongoIndexesController.Remove));

        Assert.NotNull(controller.GetCustomAttributes(typeof(ApiKeyAuthAttribute), inherit: true).SingleOrDefault());
        Assert.Equal("remove", action?.GetCustomAttributes<HttpPostAttribute>().Single().Template);
    }

    [Fact]
    public async Task Remove_route_requires_approval_token_and_non_empty_removal_keys()
    {
        var service = new RecordingMongoIndexOperationsService();
        var controller = new MongoIndexesController(service);

        var invalidToken = await controller.Remove(
            new MongoIndexesController.RemoveMongoIndexesRequest
            {
                ApprovalToken = "wrong-token",
                ApprovedRemovalKeys = ["pages_url"]
            },
            CancellationToken.None);
        var emptyKeys = await controller.Remove(
            new MongoIndexesController.RemoveMongoIndexesRequest
            {
                ApprovalToken = "apply-approved-indexes",
                ApprovedRemovalKeys = []
            },
            CancellationToken.None);

        Assert.Equal(400, ((BadRequestObjectResult)invalidToken).StatusCode);
        Assert.Equal(400, ((BadRequestObjectResult)emptyKeys).StatusCode);
        Assert.Empty(service.RemovalKeys);
    }

    [Fact]
    public async Task Remove_route_forwards_allowlisted_key_and_returns_removal_result()
    {
        var service = new RecordingMongoIndexOperationsService
        {
            RemovalResults =
            [
                new MongoIndexRemovalResult("pages_url", "pages", "ix_pages_url", "removed")
            ]
        };
        var controller = new MongoIndexesController(service);

        var result = await controller.Remove(
            new MongoIndexesController.RemoveMongoIndexesRequest
            {
                ApprovalToken = "apply-approved-indexes",
                ApprovedRemovalKeys = ["pages_url"]
            },
            CancellationToken.None);

        var response = Assert.IsType<OkObjectResult>(result);
        Assert.Equal(["pages_url"], service.RemovalKeys);
        Assert.Same(service.RemovalResults, response.Value);
    }

    [Fact]
    public async Task Startup_attempts_all_manifest_indexes_after_an_individual_apply_failure()
    {
        var service = new RecordingMongoIndexOperationsService
        {
            FailingApplyKey = MongoIndexOperationsService.Manifest[0].Key
        };
        var feedbackRepository = new FeedbackMockRepository(new PrimaryScenario());
        var feedbackService = new FeedbackService(
            feedbackRepository,
            TimeProvider.System,
            NullLogger<FeedbackService>.Instance);
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IMongoIndexOperationsService>(service)
            .AddSingleton(feedbackService)
            .AddScoped<MongoIndexFeedbackReporter>()
            .BuildServiceProvider();
        var startup = new MongoIndexStartupService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<MongoIndexStartupService>.Instance);

        await startup.StartAsync(CancellationToken.None);
        await service.AllIndexesAudited.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await startup.StopAsync(CancellationToken.None);

        Assert.Equal(
            MongoIndexOperationsService.Manifest.Select(index => index.Key),
            service.AppliedKeys);
        Assert.Equal(
            MongoIndexOperationsService.Manifest.Select(index => index.Key),
            service.AuditedKeys);
        var feedbackItems = await feedbackRepository.ListAsync(null, null, 1, 100, DateTime.UtcNow);
        var diagnostic = Assert.Single(
            feedbackItems,
            item => item.Diagnostic?.IndexKey == MongoIndexOperationsService.Manifest[0].Key);
        Assert.Equal(MongoIndexOperationsService.Manifest[0].Key, diagnostic.Diagnostic?.IndexKey);
        Assert.Equal("verification", diagnostic.Diagnostic?.Phase);
        Assert.Equal("apply_failed_not_verified", diagnostic.Diagnostic?.Outcome);
    }

    [Fact]
    public async Task Startup_returns_without_waiting_for_index_operations()
    {
        var service = new RecordingMongoIndexOperationsService { BlockApply = true };
        using var provider = new ServiceCollection()
            .AddSingleton<IMongoIndexOperationsService>(service)
            .BuildServiceProvider();
        var startup = new MongoIndexStartupService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<MongoIndexStartupService>.Instance);

        await startup.StartAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2));
        await service.ApplyStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await startup.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Manual_apply_failure_creates_feedback_for_only_the_failed_index()
    {
        var index = MongoIndexOperationsService.Manifest[0];
        var service = new RecordingMongoIndexOperationsService
        {
            ApplyFailure = new MongoIndexOperationException(
                "Could not apply index.",
                new MongoException("provider details"),
                index,
                "apply",
                "manual-attempt")
        };
        var feedbackRepository = new FeedbackMockRepository(new PrimaryScenario());
        var reporter = new MongoIndexFeedbackReporter(
            new FeedbackService(feedbackRepository, TimeProvider.System, NullLogger<FeedbackService>.Instance),
            NullLogger<MongoIndexFeedbackReporter>.Instance);
        var controller = new MongoIndexesController(service, reporter);

        var result = await controller.Apply(
            new MongoIndexesController.ApplyMongoIndexesRequest
            {
                ApprovalToken = "apply-approved-indexes",
                ApprovedKeys = [index.Key]
            },
            CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result);
        var feedback = Assert.Single(await feedbackRepository.ListAsync(null, null, 1, 10, DateTime.UtcNow));
        Assert.Equal(index.Key, feedback.Diagnostic?.IndexKey);
        Assert.Equal("manual-attempt", feedback.Diagnostic?.AttemptId);
        Assert.Equal("operation_failed", feedback.Diagnostic?.Outcome);
        Assert.DoesNotContain("provider details", feedback.Description);
    }

    private sealed class RecordingMongoIndexOperationsService : IMongoIndexOperationsService
    {
        public IList<string> RemovalKeys { get; private set; } = [];
        public IList<MongoIndexRemovalResult> RemovalResults { get; set; } = [];
        public List<string> AppliedKeys { get; } = [];
        public List<string> AuditedKeys { get; } = [];
        public string? FailingApplyKey { get; set; }
        public Exception? ApplyFailure { get; set; }
        public bool BlockApply { get; set; }
        public TaskCompletionSource ApplyStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource AllIndexesAudited { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<IList<MongoIndexAuditItem>> AuditAsync(
            IList<string>? keys = null,
            CancellationToken cancellationToken = default,
            string? attemptId = null)
        {
            if (keys is not null)
                AuditedKeys.AddRange(keys);
            if (AuditedKeys.Distinct(StringComparer.Ordinal).Count() == MongoIndexOperationsService.Manifest.Count)
                AllIndexesAudited.TrySetResult();

            var results = keys?.Select(key =>
            {
                var entry = MongoIndexOperationsService.Manifest.Single(index => index.Key == key);
                return new MongoIndexAuditItem(
                    entry.Key,
                    entry.Collection,
                    entry.Name,
                    Exists: entry.Key != FailingApplyKey,
                    entry.Keys.ToJson());
            }).ToList() ?? [];
            return Task.FromResult<IList<MongoIndexAuditItem>>(results);
        }

        public async Task<IList<MongoIndexApplyResult>> ApplyAsync(
            IList<string> approvedKeys,
            CancellationToken cancellationToken = default,
            string? attemptId = null)
        {
            AppliedKeys.AddRange(approvedKeys);
            ApplyStarted.TrySetResult();
            if (BlockApply)
                await Task.Delay(Timeout.Infinite, cancellationToken);
            if (ApplyFailure is not null)
                throw ApplyFailure;
            if (approvedKeys.Contains(FailingApplyKey, StringComparer.Ordinal))
                throw new InvalidOperationException("Simulated index creation failure.");

            return approvedKeys.Select(key =>
            {
                var entry = MongoIndexOperationsService.Manifest.Single(index => index.Key == key);
                return new MongoIndexApplyResult(entry.Key, entry.Collection, entry.Name, "created");
            }).ToList();
        }

        public Task<IList<MongoIndexRemovalResult>> RemoveAsync(IList<string> approvedRemovalKeys, CancellationToken cancellationToken = default)
        {
            RemovalKeys = approvedRemovalKeys;
            return Task.FromResult(RemovalResults);
        }
    }
}