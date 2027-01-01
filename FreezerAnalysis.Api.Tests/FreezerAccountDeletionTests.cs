using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MorWalPizVideo.Domain.FreezerAnalysis;
using MorWalPizVideo.Models.FreezerAnalysis;

namespace FreezerAnalysis.Api.Tests;

public sealed class FreezerAccountDeletionTests
{
    private const string AccountId = "account-to-delete";
    private const string ServiceKey = "freezer-internal-service-test-key";

    [Fact]
    public async Task Deletion_removes_private_data_anonymizes_published_data_and_preserves_referenced_objects()
    {
        var objectStorage = new TestPrivateObjectStorage();
        await using var factory = CreateFactory(objectStorage);
        var state = factory.Services.GetRequiredService<InMemoryFreezerAnalysisState>();
        SeedAccountData(state);

        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Internal-Service-Key", ServiceKey);

        var response = await client.PostAsync($"/api/v1/internal/account-deletion/{AccountId}", null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("anonymous", state.Matches["published-match"].OwnerAccountId);
        Assert.False(state.Matches.ContainsKey("unpublished-match"));
        Assert.True(state.Revisions.ContainsKey("published-revision"));
        Assert.False(state.Revisions.ContainsKey("unpublished-revision"));
        Assert.Contains(state.ResultsByHash.Values, x => x.Id == "shared-result");
        Assert.DoesNotContain(state.ResultsByHash.Values, x => x.Id == "private-result");

        Assert.DoesNotContain(AccountId, state.Profiles.Keys);
        Assert.DoesNotContain(state.Identities.Values, x => x.CreatedByAccountId == AccountId);
        Assert.DoesNotContain(state.IdentityResolutions.Values, x => x.AccountId == AccountId);
        Assert.DoesNotContain(state.ImportsById.Values, x => x.AccountId == AccountId);
        Assert.DoesNotContain(state.Drafts.Values, x => x.AccountId == AccountId);
        Assert.DoesNotContain(state.Snapshots.Values, x => x.AccountId == AccountId);
        Assert.DoesNotContain(state.EventsByOperation.Values, x => x.AccountId == AccountId);
        Assert.DoesNotContain(state.Verifications.Values, x => x.AccountId == AccountId);
        Assert.DoesNotContain(state.ParameterBacktests.Values, x => x.AccountId == AccountId);
        Assert.DoesNotContain(state.ParameterAdoptions.Values, x => x.AccountId == AccountId);
        Assert.DoesNotContain(state.Artifacts.Values, x => x.AccountId == AccountId);
        Assert.Contains(state.Artifacts.Values, x => x.AccountId == "other-account");

        Assert.Equal(
            new[] { SourceObjectKey, InputObjectKey }.Order(StringComparer.Ordinal).ToArray(),
            objectStorage.DeletedKeys.Order(StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public async Task Missing_or_invalid_service_key_does_not_run_cleanup()
    {
        var objectStorage = new TestPrivateObjectStorage();
        await using var factory = CreateFactory(objectStorage);
        var state = factory.Services.GetRequiredService<InMemoryFreezerAnalysisState>();
        state.Profiles[AccountId] = new FreezerProfile { Id = "profile", AccountId = AccountId };

        using var client = factory.CreateClient();
        var missingKeyResponse = await client.PostAsync($"/api/v1/internal/account-deletion/{AccountId}", null);
        client.DefaultRequestHeaders.Add("X-Internal-Service-Key", "incorrect-key");
        var invalidKeyResponse = await client.PostAsync($"/api/v1/internal/account-deletion/{AccountId}", null);

        Assert.Equal(HttpStatusCode.Unauthorized, missingKeyResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, invalidKeyResponse.StatusCode);
        Assert.Contains(AccountId, state.Profiles.Keys);
        Assert.Empty(objectStorage.DeletedKeys);
    }

    [Fact]
    public async Task Storage_failure_is_reported_and_retry_finishes_from_persisted_object_journal()
    {
        var objectStorage = new TestPrivateObjectStorage { FailNextDelete = true };
        await using var factory = CreateFactory(objectStorage);
        var state = factory.Services.GetRequiredService<InMemoryFreezerAnalysisState>();
        state.ImportsById["import"] = new FreezerImportManifest
        {
            Id = "import",
            AccountId = AccountId,
            MatchId = "missing-match",
            SourceHash = SourceHash,
            SourceObjectKey = SourceObjectKey
        };

        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Internal-Service-Key", ServiceKey);
        var firstResponse = await client.PostAsync($"/api/v1/internal/account-deletion/{AccountId}", null);
        var retryResponse = await client.PostAsync($"/api/v1/internal/account-deletion/{AccountId}", null);

        Assert.Equal(HttpStatusCode.InternalServerError, firstResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, retryResponse.StatusCode);
        Assert.DoesNotContain(state.ImportsById.Values, x => x.AccountId == AccountId);
        Assert.Equal(new[] { SourceObjectKey, SourceObjectKey }, objectStorage.AttemptedKeys);
        Assert.Equal(new[] { SourceObjectKey }, objectStorage.DeletedKeys);
    }

    private static WebApplicationFactory<Program> CreateFactory(TestPrivateObjectStorage objectStorage) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["FreezerAnalysis:SeedMockData"] = "false",
                    ["FreezerAnalysis:AccountDeletion:InternalServiceKey"] = ServiceKey
                }));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IFreezerPrivateObjectStorage>();
                services.AddSingleton<IFreezerPrivateObjectStorage>(objectStorage);
            });
        });

    private static void SeedAccountData(InMemoryFreezerAnalysisState state)
    {
        var sharedObjectKey = ObjectKey("artifact", SharedObjectHash);
        state.Profiles[AccountId] = new FreezerProfile { Id = "profile", AccountId = AccountId };
        state.Identities["identity"] = new FreezerShooterIdentity
        {
            Id = "identity",
            CreatedByAccountId = AccountId,
            NormalizedName = "PRIVATE"
        };
        state.IdentityResolutions["resolution"] = new FreezerIdentityResolution
        {
            Id = "resolution",
            AccountId = AccountId,
            MatchId = "published-match",
            ResultId = "shared-result",
            IdentityId = "identity"
        };
        state.ImportsById["import"] = new FreezerImportManifest
        {
            Id = "import",
            AccountId = AccountId,
            MatchId = "published-match",
            SourceHash = SourceHash,
            SourceObjectKey = SourceObjectKey,
            State = FreezerImportState.Published
        };
        state.Drafts["draft"] = new FreezerAnalysisDraft
        {
            Id = "draft",
            AccountId = AccountId,
            MatchId = "published-match"
        };
        state.Snapshots["snapshot"] = new FreezerFrozenSnapshot
        {
            Id = "snapshot",
            AccountId = AccountId,
            DraftId = "draft",
            MatchId = "published-match",
            InputPackageHash = InputHash,
            InputPackageObjectKey = InputObjectKey
        };
        state.EventsByOperation["event"] = new FreezerFieldEvent
        {
            Id = "event",
            AccountId = AccountId,
            SnapshotId = "snapshot"
        };
        state.Verifications["verification"] = new FreezerVerificationReport
        {
            Id = "verification",
            AccountId = AccountId,
            SnapshotId = "snapshot"
        };
        state.ParameterBacktests["backtest"] = new FreezerParameterBacktest
        {
            Id = "backtest",
            AccountId = AccountId
        };
        state.ParameterAdoptions["adoption"] = new FreezerParameterAdoption
        {
            Id = "adoption",
            AccountId = AccountId
        };
        state.Artifacts["private-artifact"] = new FreezerArtifactManifest
        {
            Id = "private-artifact",
            AccountId = AccountId,
            ObjectKey = sharedObjectKey,
            Sha256 = SharedObjectHash
        };
        state.Artifacts["shared-artifact"] = new FreezerArtifactManifest
        {
            Id = "shared-artifact",
            AccountId = "other-account",
            ObjectKey = sharedObjectKey,
            Sha256 = SharedObjectHash
        };

        state.Matches["published-match"] = new FreezerMatch
        {
            Id = "published-match",
            OwnerAccountId = AccountId,
            ActiveRevisionId = "published-revision",
            MatchKey = "published-key"
        };
        state.Matches["unpublished-match"] = new FreezerMatch
        {
            Id = "unpublished-match",
            OwnerAccountId = AccountId,
            MatchKey = "unpublished-key"
        };
        state.Revisions["published-revision"] = new FreezerMatchRevision
        {
            Id = "published-revision",
            MatchId = "published-match",
            ResultIds = ["shared-result"]
        };
        state.Revisions["unpublished-revision"] = new FreezerMatchRevision
        {
            Id = "unpublished-revision",
            MatchId = "unpublished-match",
            ResultIds = ["shared-result", "private-result"]
        };
        state.ResultsByHash["shared-hash"] = new FreezerCompetitorResult
        {
            Id = "shared-result",
            ContentHash = "shared-hash",
            MatchId = "published-match"
        };
        state.ResultsByHash["private-hash"] = new FreezerCompetitorResult
        {
            Id = "private-result",
            ContentHash = "private-hash",
            MatchId = "unpublished-match"
        };
    }

    private static string ObjectKey(string category, string hash) => $"{category}/{hash[..2]}/{hash}";

    private static string SourceHash { get; } = new('b', 64);
    private static string InputHash { get; } = new('c', 64);
    private static string SharedObjectHash { get; } = new('d', 64);
    private static string SourceObjectKey { get; } = ObjectKey("source", SourceHash);
    private static string InputObjectKey { get; } = ObjectKey("input", InputHash);

    private sealed class TestPrivateObjectStorage : IFreezerPrivateObjectStorage
    {
        public List<string> AttemptedKeys { get; } = [];
        public List<string> DeletedKeys { get; } = [];
        public bool FailNextDelete { get; set; }

        public Task<PrivateObjectReference> PutAsync(
            string category,
            string sha256,
            ReadOnlyMemory<byte> content,
            string contentType,
            CancellationToken cancellationToken) =>
            Task.FromResult(new PrivateObjectReference(ObjectKey(category, sha256), sha256, content.Length, contentType));

        public Task<byte[]> GetAsync(PrivateObjectReference reference, CancellationToken cancellationToken) =>
            Task.FromResult(Array.Empty<byte>());

        public Task DeleteAsync(PrivateObjectReference reference, CancellationToken cancellationToken)
        {
            AttemptedKeys.Add(reference.Key);
            if (FailNextDelete)
            {
                FailNextDelete = false;
                throw new IOException("Simulated private object storage failure.");
            }
            DeletedKeys.Add(reference.Key);
            return Task.CompletedTask;
        }
    }
}
