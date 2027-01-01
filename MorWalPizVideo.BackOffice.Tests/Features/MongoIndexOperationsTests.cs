using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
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
using MorWalPizVideo.Models.Configuration;
using MorWalPizVideo.Models.Constraints;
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
    public void Reservation_channel_paging_has_an_exact_compound_sort_index()
    {
        var index = MongoIndexOperationsService.Manifest
            .Single(item => item.Key == "reservationevents_calendar_id_sort");

        Assert.Equal("reservationEvents", index.Collection);
        Assert.Equal("ix_reservationevents_calendar_id_sort", index.Name);
        Assert.Equal(new BsonDocument
        {
            { "calendarEventId", 1 },
            { "_id", 1 }
        }, index.Keys);
        Assert.False(index.Unique);
    }

    [Fact]
    public void Reservation_slugs_are_unique_within_a_channel_and_ignore_legacy_documents()
    {
        var index = MongoIndexOperationsService.Manifest
            .Single(item => item.Key == "reservationevents_channel_slug.unique");

        Assert.Equal("reservationEvents", index.Collection);
        Assert.Equal("ux_reservationevents_channel_slug", index.Name);
        Assert.Equal(new BsonDocument
        {
            { "channelId", 1 },
            { "slug", 1 }
        }, index.Keys);
        Assert.True(index.Unique);
        Assert.Equal(
            new BsonDocument("slug", new BsonDocument("$type", "string")),
            index.PartialFilter);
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
    public void Feedback_serverapi_diagnostics_have_a_partial_unique_deduplication_index()
    {
        var index = MongoIndexOperationsService.Manifest
            .Single(item => item.Key == "feedback.diagnostic_deduplication.unique");

        Assert.Equal("feedback", index.Collection);
        Assert.Equal("ux_feedback_diagnostic_deduplication", index.Name);
        Assert.Equal(new BsonDocument("diagnosticDeduplicationKey", 1), index.Keys);
        Assert.True(index.Unique);
        Assert.Equal(
            new BsonDocument(
                "diagnosticDeduplicationKey",
                new BsonDocument("$type", "string")),
            index.PartialFilter);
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

        var sortIndex = WorkshopMongoIndexes.Manifest.Single(item =>
            item.Key == "recipejournal.entrydate_id_sort");

        Assert.False(sortIndex.Unique);
        Assert.Equal("workshopRecipeJournalEntries", sortIndex.Collection);
        Assert.Equal("ix_workshop_recipejournal_entrydate_id_desc", sortIndex.Name);
        Assert.Equal(new BsonDocument
        {
            { "entryDate", -1 },
            { "_id", -1 }
        }, sortIndex.Keys);
        Assert.Contains(MongoIndexOperationsService.Manifest, item =>
            item.Key == sortIndex.Key && item.Name == sortIndex.Name && item.Keys.Equals(sortIndex.Keys));
    }

    [Fact]
    public void Custom_supply_type_names_have_a_unique_account_scoped_index()
    {
        var index = WorkshopMongoIndexes.Manifest.Single(item =>
            item.Key == "customsupplytypes.account_name.unique");

        Assert.True(index.Unique);
        Assert.Equal("workshopCustomSupplyTypes", index.Collection);
        Assert.Equal(new BsonDocument
        {
            { "accountId", 1 },
            { "normalizedName", 1 }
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
    public void Diagnostics_distinguishes_same_name_conflicts_and_hides_namespace_metadata()
    {
        var expected = MongoIndexOperationsService.Manifest.Single(item => item.Key == "pages_url.unique");
        var conflicting = new BsonDocument
        {
            { "name", expected.Name },
            { "ns", "application.pages" },
            { "key", expected.Keys },
            { "unique", false },
            { "v", 2 }
        };
        var equivalentUnderAnotherName = new BsonDocument
        {
            { "name", "pages_url_unique_v2" },
            { "key", expected.Keys },
            { "unique", true }
        };

        var diagnostic = MongoIndexOperationsService.BuildExpectedDefinitionDiagnostic(
            expected,
            [conflicting, equivalentUnderAnotherName]);

        Assert.Equal("same_name_conflict", diagnostic.Status);
        Assert.Equal(["unique"], diagnostic.Differences);
        Assert.Equal([expected.Name, "pages_url_unique_v2"], diagnostic.SameKeyPatternIndexNames);
        Assert.Equal(["pages_url_unique_v2"], diagnostic.EquivalentIndexNames);
        Assert.Contains("\"unique\" : true", diagnostic.ExpectedSpecJson);
        Assert.Contains("\"unique\" : false", diagnostic.ActualSameNameSpecJson);
        Assert.DoesNotContain("application.pages", diagnostic.ActualSameNameSpecJson);
        Assert.DoesNotContain("\"ns\"", diagnostic.ActualSameNameSpecJson);
    }

    [Fact]
    public void Diagnostics_reports_partial_filter_and_exact_definition()
    {
        var expected = MongoIndexOperationsService.Manifest
            .Single(item => item.Key == "customforms_channelid_url.unique");
        var actual = new BsonDocument
        {
            { "name", expected.Name },
            { "key", expected.Keys },
            { "unique", true },
            { "partialFilterExpression", expected.PartialFilter },
            { "v", 2 }
        };

        var diagnostic = MongoIndexOperationsService.BuildExpectedDefinitionDiagnostic(expected, [actual]);

        Assert.Equal("exact_match", diagnostic.Status);
        Assert.Empty(diagnostic.Differences);
        Assert.Contains("partialFilterExpression", diagnostic.ExpectedSpecJson);
        Assert.Contains("partialFilterExpression", diagnostic.ActualSameNameSpecJson);
    }

    [Fact]
    public async Task Diagnostics_rejects_unknown_keys_before_database_access()
    {
        var service = new MongoIndexOperationsService(null!);

        var exception = await Assert.ThrowsAsync<MongoIndexOperationValidationException>(() =>
            service.DiagnoseAsync(["not-allowlisted"]));

        Assert.Contains("Unknown Mongo index key(s): not-allowlisted.", exception.Message);
    }

    [Fact]
    public async Task Diagnostics_endpoint_requires_operational_scope_and_returns_read_only_report()
    {
        var service = new RecordingMongoIndexOperationsService();
        var controller = new MongoIndexesController(service);
        var action = typeof(MongoIndexesController).GetMethod(nameof(MongoIndexesController.Diagnostics));

        Assert.Equal("diagnostics", action?.GetCustomAttributes<HttpGetAttribute>().Single().Template);
        Assert.Equal(
            AuthorizationPermissionKeys.MongoIndexesInitialize,
            Assert.Single(action!.GetCustomAttributes<RequireApiKeyScopeAttribute>()).Scope);

        var response = Assert.IsType<OkObjectResult>(
            await controller.Diagnostics(["pages_url.unique"], CancellationToken.None));

        Assert.Same(service.DiagnosticsResult, response.Value);
        Assert.Equal(["pages_url.unique"], service.DiagnosticKeys);
    }

    [Fact]
    public void Collection_migration_is_allowlisted_and_includes_all_unique_indexes_for_the_collection()
    {
        var workshopIndexes = MongoIndexCollectionMigrationService.GetUniqueMigrationEntries("workshopOperations");

        Assert.Equal(
            ["operations.account_idempotency.unique", "operations.account_causal_source.unique"],
            workshopIndexes.Select(index => index.Key));
        Assert.All(workshopIndexes, index => Assert.True(index.Unique));
        Assert.Throws<MongoIndexCollectionMigrationException>(() =>
            MongoIndexCollectionMigrationService.GetUniqueMigrationEntries("users"));
    }

    [Fact]
    public async Task Collection_migration_requires_explicit_concurrent_write_risk_acknowledgement()
    {
        var migration = new MongoIndexCollectionMigrationService(
            null!,
            null!,
            Microsoft.Extensions.Options.Options.Create(new BlobStorageOptions()),
            NullLogger<MongoIndexCollectionMigrationService>.Instance);

        var exception = await Assert.ThrowsAsync<MongoIndexCollectionMigrationException>(() =>
            migration.MigrateAsync(
                "pages",
                Guid.NewGuid().ToString(),
                "migrate-approved-indexes",
                confirmDataRewrite: true,
                confirmConcurrentWriteRisk: false,
                shardKeyFields: null,
                confirmUnsharded: false,
                CancellationToken.None));

        Assert.Contains("does not pause application writers", exception.Message);
    }

    [Fact]
    public void Collection_migration_requires_each_unique_index_to_start_with_the_shard_key()
    {
        var pageIndex = MongoIndexCollectionMigrationService.GetUniqueMigrationEntries("pages");

        MongoIndexCollectionMigrationService.ValidateUniqueIndexesForShardKey(pageIndex, ["url"]);
        var exception = Assert.Throws<MongoIndexCollectionMigrationException>(() =>
            MongoIndexCollectionMigrationService.ValidateUniqueIndexesForShardKey(pageIndex, ["_id"]));

        Assert.Contains("must start with the collection shard key", exception.Message);
    }

    [Fact]
    public void Recovery_backup_round_trip_preserves_bson_values()
    {
        var original = new BsonDocument
        {
            { "_id", MongoDB.Bson.ObjectId.GenerateNewId() },
            { "count", 42L },
            { "date", DateTime.UtcNow },
            { "nested", new BsonDocument("value", "sample") },
            { "items", new BsonArray([1, 2, 3]) }
        };
        using var output = new MemoryStream();
        using (var gzip = new System.IO.Compression.GZipStream(
                   output,
                   System.IO.Compression.CompressionLevel.Optimal,
                   leaveOpen: true))
            gzip.Write(original.ToBson());

        var restored = MongoIndexCollectionMigrationService.ReadBackup(output.ToArray());

        Assert.Equal(original, restored);
    }

    [Fact]
    public void Collection_migration_and_restore_routes_require_operational_scope()
    {
        var controller = typeof(MongoIndexesController);
        foreach (var actionName in new[]
                 {
                     nameof(MongoIndexesController.MigrateCollection),
                     nameof(MongoIndexesController.RestoreCollection)
                 })
        {
            var action = controller.GetMethod(actionName);
            Assert.NotNull(action);
            Assert.Equal(
                AuthorizationPermissionKeys.MongoIndexesInitialize,
                Assert.Single(action!.GetCustomAttributes<RequireApiKeyScopeAttribute>()).Scope);
        }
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
    public void Approved_legacy_shortlink_name_verifies_only_when_its_definition_matches()
    {
        var expected = MongoIndexOperationsService.Manifest
            .Single(item => item.Key == "shortlinks.code.unique");
        var legacy = new BsonDocument
        {
            { "name", "ux_shortlinks_code_ci" },
            { "key", new BsonDocument("code", 1) },
            { "unique", true }
        };
        var nonUnique = legacy.DeepClone().AsBsonDocument;
        nonUnique["unique"] = false;
        var collated = legacy.DeepClone().AsBsonDocument;
        collated["collation"] = new BsonDocument { { "locale", "en" }, { "strength", 2 } };
        var unapprovedName = legacy.DeepClone().AsBsonDocument;
        unapprovedName["name"] = "some_other_code_index";
        var conflictingCanonical = legacy.DeepClone().AsBsonDocument;
        conflictingCanonical["name"] = expected.Name;
        conflictingCanonical["unique"] = false;

        Assert.True(MongoIndexOperationsService.HasExpectedOrApprovedLegacyDefinition([legacy], expected));
        Assert.False(MongoIndexOperationsService.HasExpectedOrApprovedLegacyDefinition([nonUnique], expected));
        Assert.False(MongoIndexOperationsService.HasExpectedOrApprovedLegacyDefinition([collated], expected));
        Assert.False(MongoIndexOperationsService.HasExpectedOrApprovedLegacyDefinition([unapprovedName], expected));
        Assert.False(MongoIndexOperationsService.HasExpectedOrApprovedLegacyDefinition(
            [legacy, conflictingCanonical],
            expected));
    }

    [Fact]
    public void Diagnostics_reports_approved_legacy_shortlink_index_as_equivalent()
    {
        var expected = MongoIndexOperationsService.Manifest
            .Single(item => item.Key == "shortlinks.code.unique");
        var legacy = new BsonDocument
        {
            { "name", "ux_shortlinks_code_ci" },
            { "key", new BsonDocument("code", 1) },
            { "unique", true }
        };

        var diagnostic = MongoIndexOperationsService.BuildExpectedDefinitionDiagnostic(expected, [legacy]);

        Assert.Equal("equivalent", diagnostic.Status);
        Assert.Null(diagnostic.ActualSameNameSpecJson);
        Assert.Empty(diagnostic.Differences);
        Assert.Equal(["ux_shortlinks_code_ci"], diagnostic.EquivalentIndexNames);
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
    public async Task Initialize_action_declares_scope_requirement_and_initializes_the_manifest()
    {
        var service = new RecordingMongoIndexOperationsService();
        var initialization = new MongoIndexInitializationService(
            service,
            NullLogger<MongoIndexInitializationService>.Instance);
        var controller = new MongoIndexesController(service, initialization);

        var action = typeof(MongoIndexesController).GetMethod(nameof(MongoIndexesController.Initialize));
        Assert.NotNull(typeof(MongoIndexesController)
            .GetCustomAttributes(typeof(ApiKeyAuthAttribute), inherit: true)
            .SingleOrDefault());
        var scopeRequirement = Assert.Single(action!.GetCustomAttributes<RequireApiKeyScopeAttribute>());
        Assert.Equal(AuthorizationPermissionKeys.MongoIndexesInitialize, scopeRequirement.Scope);
        Assert.Equal(ApiKeyAuthenticationDefaults.Scheme, scopeRequirement.AuthenticationSchemes);
        Assert.Equal("initialize", action?.GetCustomAttributes<HttpPostAttribute>().Single().Template);

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext()
        };
        var allowed = await controller.Initialize(CancellationToken.None);

        var response = Assert.IsType<OkObjectResult>(allowed);
        var result = Assert.IsType<MongoIndexInitializationResult>(response.Value);
        Assert.Equal(MongoIndexOperationsService.Manifest.Count, result.VerifiedCount);
        Assert.Equal(MongoIndexOperationsService.Manifest.Count, service.AppliedKeys.Count);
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
    public async Task Initialization_attempts_all_manifest_indexes_after_an_individual_apply_failure()
    {
        var service = new RecordingMongoIndexOperationsService
        {
            FailingApplyKey = MongoIndexOperationsService.Manifest[0].Key
        };
        var initialization = new MongoIndexInitializationService(
            service,
            NullLogger<MongoIndexInitializationService>.Instance);

        var result = await initialization.InitializeAsync(CancellationToken.None);

        Assert.Equal(
            MongoIndexOperationsService.Manifest.Select(index => index.Key),
            service.AppliedKeys);
        Assert.Equal(
            MongoIndexOperationsService.Manifest.Select(index => index.Key),
            service.AuditedKeys);
        Assert.Equal(1, result.FailedCount);
        Assert.Equal(MongoIndexOperationsService.Manifest.Count - 1, result.VerifiedCount);
        Assert.Equal(0, result.UnverifiedCount);
        Assert.Equal("mongo_operation_failed", result.Items[0].ErrorCode);
        Assert.Contains("Simulated index creation failure.", result.Items[0].Diagnostic);
        Assert.Contains(nameof(InvalidOperationException), result.Items[0].Diagnostic);
        Assert.DoesNotContain("   at ", result.Items[0].Diagnostic);
    }

    [Fact]
    public async Task Initialization_reports_apply_failure_when_follow_up_audit_verifies_the_index()
    {
        var service = new RecordingMongoIndexOperationsService
        {
            ApplyFailure = new MongoIndexOperationException(
                "Simulated wrapped apply failure.",
                new MongoException("Provider-specific explanation.")),
            AuditExistsOverride = _ => true
        };
        var initialization = new MongoIndexInitializationService(
            service,
            NullLogger<MongoIndexInitializationService>.Instance);

        var result = await initialization.InitializeAsync(CancellationToken.None);

        Assert.Equal(MongoIndexOperationsService.Manifest.Count, result.VerifiedCount);
        Assert.Equal("verified", result.Items[0].Status);
        Assert.Equal("verified_after_apply_error", result.Items[0].Action);
        Assert.Equal("apply_failed_but_verified", result.Items[0].WarningCode);
        Assert.Contains("Simulated wrapped apply failure.", result.Items[0].Diagnostic);
        Assert.Contains("Provider-specific explanation.", result.Items[0].Diagnostic);
        Assert.DoesNotContain("   at ", result.Items[0].Diagnostic);
    }

    [Fact]
    public async Task Initialization_continues_after_an_audit_failure_and_marks_the_index_unverified()
    {
        var service = new RecordingMongoIndexOperationsService
        {
            FailingAuditKey = MongoIndexOperationsService.Manifest[0].Key
        };
        var initialization = new MongoIndexInitializationService(
            service,
            NullLogger<MongoIndexInitializationService>.Instance);

        var result = await initialization.InitializeAsync(CancellationToken.None);

        Assert.Equal(1, result.UnverifiedCount);
        Assert.Equal(MongoIndexOperationsService.Manifest.Count - 1, result.VerifiedCount);
        Assert.Equal("unverified", result.Items[0].Status);
        Assert.Equal("mongo_operation_failed", result.Items[0].ErrorCode);
        Assert.Contains("provider details", result.Items[0].Diagnostic);
        Assert.Contains(nameof(MongoException), result.Items[0].Diagnostic);
        Assert.DoesNotContain("   at ", result.Items[0].Diagnostic);
        Assert.Equal(MongoIndexOperationsService.Manifest.Count, service.AppliedKeys.Count);
    }

    [Fact]
    public async Task Initialize_endpoint_returns_partial_results_with_failure_status()
    {
        var service = new RecordingMongoIndexOperationsService
        {
            FailingApplyKey = MongoIndexOperationsService.Manifest[0].Key
        };
        var initialization = new MongoIndexInitializationService(
            service,
            NullLogger<MongoIndexInitializationService>.Instance);
        var controller = new MongoIndexesController(service, initialization);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                [
                    new Claim("scope", AuthorizationPermissionKeys.MongoIndexesInitialize)
                ], "ApiKey"))
            }
        };

        var response = Assert.IsType<ObjectResult>(
            await controller.Initialize(CancellationToken.None));

        Assert.Equal(StatusCodes.Status500InternalServerError, response.StatusCode);
        var result = Assert.IsType<MongoIndexInitializationResult>(response.Value);
        Assert.Equal(1, result.FailedCount);
        Assert.Equal(MongoIndexOperationsService.Manifest.Count, result.Items.Count);
        Assert.Contains("Simulated index creation failure.", result.Items[0].Diagnostic);
    }

    [Fact]
    public async Task Initialize_endpoint_is_explicitly_unavailable_without_mongo_operations()
    {
        var controller = new MongoIndexesController();
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                [
                    new Claim("scope", AuthorizationPermissionKeys.MongoIndexesInitialize)
                ], "ApiKey"))
            }
        };

        var response = await controller.Initialize(CancellationToken.None);

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, Assert.IsType<ObjectResult>(response).StatusCode);
    }

    [Fact]
    public async Task Manual_apply_failure_returns_error_without_feedback_reporting()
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
        var controller = new MongoIndexesController(service);

        var result = await controller.Apply(
            new MongoIndexesController.ApplyMongoIndexesRequest
            {
                ApprovalToken = "apply-approved-indexes",
                ApprovedKeys = [index.Key]
            },
            CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result);
    }

    private sealed class RecordingMongoIndexOperationsService : IMongoIndexOperationsService
    {
        public IList<string> RemovalKeys { get; private set; } = [];
        public IList<MongoIndexRemovalResult> RemovalResults { get; set; } = [];
        public IList<string>? DiagnosticKeys { get; private set; }
        public MongoIndexDiagnosticsResult DiagnosticsResult { get; } = new(
            "attempt",
            DateTime.UnixEpoch,
            []);
        public List<string> AppliedKeys { get; } = [];
        public List<string> AuditedKeys { get; } = [];
        public string? FailingApplyKey { get; set; }
        public string? FailingAuditKey { get; set; }
        public Exception? ApplyFailure { get; set; }
        public Func<string, bool>? AuditExistsOverride { get; set; }

        public Task<MongoIndexDiagnosticsResult> DiagnoseAsync(
            IList<string>? keys = null,
            CancellationToken cancellationToken = default)
        {
            DiagnosticKeys = keys;
            return Task.FromResult(DiagnosticsResult);
        }

        public Task<IList<MongoIndexAuditItem>> AuditAsync(
            IList<string>? keys = null,
            CancellationToken cancellationToken = default,
            string? attemptId = null)
        {
            if (keys is not null)
                AuditedKeys.AddRange(keys);
            if (keys?.Contains(FailingAuditKey, StringComparer.Ordinal) == true)
                throw new MongoException("provider details");

            var results = keys?.Select(key =>
            {
                var entry = MongoIndexOperationsService.Manifest.Single(index => index.Key == key);
                return new MongoIndexAuditItem(
                    entry.Key,
                    entry.Collection,
                    entry.Name,
                    Exists: AuditExistsOverride?.Invoke(key) ?? entry.Key != FailingApplyKey,
                    entry.Keys.ToJson());
            }).ToList() ?? [];
            return Task.FromResult<IList<MongoIndexAuditItem>>(results);
        }

        public Task<IList<MongoIndexApplyResult>> ApplyAsync(
            IList<string> approvedKeys,
            CancellationToken cancellationToken = default,
            string? attemptId = null)
        {
            AppliedKeys.AddRange(approvedKeys);
            if (ApplyFailure is not null)
                throw ApplyFailure;
            if (approvedKeys.Contains(FailingApplyKey, StringComparer.Ordinal))
                throw new InvalidOperationException("Simulated index creation failure.");

            return Task.FromResult<IList<MongoIndexApplyResult>>(approvedKeys.Select(key =>
            {
                var entry = MongoIndexOperationsService.Manifest.Single(index => index.Key == key);
                return new MongoIndexApplyResult(entry.Key, entry.Collection, entry.Name, "created");
            }).ToList());
        }

        public Task<IList<MongoIndexRemovalResult>> RemoveAsync(IList<string> approvedRemovalKeys, CancellationToken cancellationToken = default)
        {
            RemovalKeys = approvedRemovalKeys;
            return Task.FromResult(RemovalResults);
        }
    }
}