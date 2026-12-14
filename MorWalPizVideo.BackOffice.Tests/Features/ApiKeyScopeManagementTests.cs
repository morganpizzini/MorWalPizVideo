using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using MorWalPizVideo.BackOffice.Tests.Infrastructure;
using MorWalPizVideo.Domain.Interfaces;
using MorWalPizVideo.Domain.Scenarios;
using MorWalPizVideo.Models.Constraints;
using MorWalPizVideo.Models.Models;

namespace MorWalPizVideo.BackOffice.Tests.Features;

[Trait("Category", "TestGroup:BackOffice")]
public sealed class ApiKeyScopeManagementTests(
    BackOfficeWebApplicationFactory factory) : IClassFixture<BackOfficeWebApplicationFactory>
{
    [Fact]
    public async Task Update_preserves_omitted_scopes_normalizes_supplied_scopes_and_allows_clearing()
    {
        var createdKey = await factory.Services.GetRequiredService<IApiKeyRepository>()
            .AddItemAsync(new ApiKey
            {
                Id = $"scope-management-{Guid.NewGuid():N}",
                Name = $"scope-management-{Guid.NewGuid():N}",
                Key = "stored-test-hash",
                ChannelId = PrimaryScenario.ChannelId,
                Scopes = ["existing.scope"]
            });
        using var client = factory.CreateClientWithPermissions(AuthorizationPermissionKeys.ApiKeysUpdate);

        var omittedScopesResponse = await client.PutAsJsonAsync(
            $"/api/ApiKeys/{createdKey.Id}",
            new { description = "Updated without changing scopes" });
        var afterOmittedScopes = await factory.Services.GetRequiredService<IApiKeyRepository>()
            .GetItemAsync(createdKey.Id!);

        var suppliedScopesResponse = await client.PutAsJsonAsync(
            $"/api/ApiKeys/{createdKey.Id}",
            new { scopes = new[] { " New.Scope ", "new.scope", " " } });
        var afterSuppliedScopes = await factory.Services.GetRequiredService<IApiKeyRepository>()
            .GetItemAsync(createdKey.Id!);

        var nullScopeResponse = await client.PutAsJsonAsync(
            $"/api/ApiKeys/{createdKey.Id}",
            new { scopes = new string?[] { null } });
        var emptyScopesResponse = await client.PutAsJsonAsync(
            $"/api/ApiKeys/{createdKey.Id}",
            new { scopes = Array.Empty<string>() });
        var afterEmptyScopes = await factory.Services.GetRequiredService<IApiKeyRepository>()
            .GetItemAsync(createdKey.Id!);

        Assert.True(
            omittedScopesResponse.StatusCode == HttpStatusCode.OK,
            $"Expected update success, got {(int)omittedScopesResponse.StatusCode}: " +
            $"{await omittedScopesResponse.Content.ReadAsStringAsync()}");
        Assert.Equal(new[] { "existing.scope" }, afterOmittedScopes?.Scopes);
        Assert.Equal(HttpStatusCode.OK, suppliedScopesResponse.StatusCode);
        Assert.Equal(new[] { "new.scope" }, afterSuppliedScopes?.Scopes);
        Assert.Equal(HttpStatusCode.BadRequest, nullScopeResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, emptyScopesResponse.StatusCode);
        Assert.Empty(afterEmptyScopes!.Scopes);
    }
}
