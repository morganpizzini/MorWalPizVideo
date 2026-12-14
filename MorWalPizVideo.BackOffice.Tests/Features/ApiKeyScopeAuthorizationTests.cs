using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using MorWalPizVideo.BackOffice.Authentication;
using MorWalPizVideo.BackOffice.Services;
using MorWalPizVideo.Models.Constraints;
using System.Text.Encodings.Web;

namespace MorWalPizVideo.BackOffice.Tests.Features;

[Trait("Category", "TestGroup:BackOffice")]
public sealed class ApiKeyScopeAuthorizationTests
{
    [Fact]
    public async Task Required_scope_is_satisfied_only_by_the_api_key_identity()
    {
        Assert.True(await IsAuthorized(
            new ClaimsIdentity(
                [new Claim("scope", AuthorizationPermissionKeys.MongoIndexesInitialize.ToUpperInvariant())],
                ApiKeyAuthenticationDefaults.Scheme)));

        Assert.False(await IsAuthorized(
            new ClaimsIdentity([], ApiKeyAuthenticationDefaults.Scheme),
            new ClaimsIdentity(
                [new Claim("scope", AuthorizationPermissionKeys.MongoIndexesInitialize)],
                "Bearer")));

        Assert.False(await IsAuthorized(
            new ClaimsIdentity(
                [new Claim("scope", "mongoindexes.initialize.other")],
                ApiKeyAuthenticationDefaults.Scheme)));
    }

    [Fact]
    public void Scope_attribute_declares_its_requirement_and_api_key_scheme()
    {
        var attribute = new RequireApiKeyScopeAttribute(AuthorizationPermissionKeys.MongoIndexesInitialize);

        Assert.Equal(ApiKeyAuthenticationDefaults.Scheme, attribute.AuthenticationSchemes);
        Assert.IsAssignableFrom<IAuthorizationRequirementData>(attribute);
        var requirement = Assert.IsType<ApiKeyScopeRequirement>(Assert.Single(attribute.GetRequirements()));
        Assert.Equal(AuthorizationPermissionKeys.MongoIndexesInitialize, requirement.Scope);
    }

    [Fact]
    public async Task Scope_attribute_enforces_scope_without_requiring_it_on_other_api_key_endpoints()
    {
        using var host = await CreateTestHost();
        using var client = host.GetTestClient();

        var missingKey = await client.GetAsync("/initialize");
        client.DefaultRequestHeaders.Add("X-Test-Api-Key", "valid");
        var missingScope = await client.GetAsync("/initialize");
        client.DefaultRequestHeaders.Add("X-Test-Scope", "unrelated.scope");
        var wrongScope = await client.GetAsync("/initialize");
        client.DefaultRequestHeaders.Remove("X-Test-Scope");
        client.DefaultRequestHeaders.Add(
            "X-Test-Scope",
            AuthorizationPermissionKeys.MongoIndexesInitialize.ToUpperInvariant());
        var correctScope = await client.GetAsync("/initialize");
        client.DefaultRequestHeaders.Remove("X-Test-Scope");
        var unscopedLegacyEndpoint = await client.GetAsync("/audit");

        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, missingKey.StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, missingScope.StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, wrongScope.StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.OK, correctScope.StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.OK, unscopedLegacyEndpoint.StatusCode);
    }

    [Fact]
    public void Scope_normalization_trims_lowercases_and_deduplicates_without_requiring_scopes()
    {
        var normalized = ApiKeyScopeNormalizer.Normalize(
            [" MongoIndexes.Initialize ", "mongoindexes.initialize", " ", "VideoImporter.Settings.Read"]);

        Assert.Equal(
            ["mongoindexes.initialize", "videoimporter.settings.read"],
            normalized);
        Assert.Empty(ApiKeyScopeNormalizer.Normalize(null));
    }

    [Fact]
    public void Scope_normalization_rejects_null_entries()
    {
        Assert.Throws<ArgumentException>(() =>
            ApiKeyScopeNormalizer.Normalize(["mongoindexes.initialize", null]));
    }

    private static async Task<bool> IsAuthorized(params ClaimsIdentity[] identities)
    {
        var requirement = new ApiKeyScopeRequirement(AuthorizationPermissionKeys.MongoIndexesInitialize);
        var context = new AuthorizationHandlerContext(
            [requirement],
            new ClaimsPrincipal(identities),
            resource: null);

        await new ApiKeyScopeAuthorizationHandler().HandleAsync(context);
        return context.HasSucceeded;
    }

    private static Task<IHost> CreateTestHost() =>
        new HostBuilder()
            .ConfigureWebHost(webHost =>
            {
                webHost.UseTestServer();
                webHost.ConfigureServices(services =>
                {
                    services.AddRouting();
                    services.AddAuthentication()
                        .AddScheme<AuthenticationSchemeOptions, TestApiKeyAuthenticationHandler>(
                            ApiKeyAuthenticationDefaults.Scheme,
                            _ => { });
                    services.AddAuthorization();
                    services.AddSingleton<IAuthorizationHandler, ApiKeyScopeAuthorizationHandler>();
                });
                webHost.Configure(app =>
                {
                    app.UseRouting();
                    app.UseAuthentication();
                    app.UseAuthorization();
                    app.UseEndpoints(endpoints =>
                    {
                        endpoints.MapGet("/initialize", () => "ok")
                            .WithMetadata(new RequireApiKeyScopeAttribute(
                                AuthorizationPermissionKeys.MongoIndexesInitialize));
                        endpoints.MapGet("/audit", () => "ok")
                            .WithMetadata(new ApiKeyAuthAttribute());
                    });
                });
            })
            .StartAsync();

    private sealed class TestApiKeyAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.ContainsKey("X-Test-Api-Key"))
            {
                return Task.FromResult(AuthenticateResult.Fail("Missing test API key"));
            }

            var claims = Request.Headers["X-Test-Scope"].ToString()
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(scope => new Claim("scope", scope))
                .ToArray();
            var identity = new ClaimsIdentity(claims, Scheme.Name);
            var principal = new ClaimsPrincipal(identity);
            var ticket = new AuthenticationTicket(principal, Scheme.Name);

            return Task.FromResult(AuthenticateResult.Success(ticket));
        }
    }
}
