using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using MorWalPiz.Contracts.Contracts;
using MorWalPizVideo.BackOffice.Tests.Infrastructure;

namespace MorWalPizVideo.BackOffice.Tests.Features;

[Trait("Category", "TestGroup:ServerAPI")]
public sealed class ReservationEventEndpointTests : IClassFixture<ServerApiWebApplicationFactory>
{
    private readonly ServerApiWebApplicationFactory factory;

    public ReservationEventEndpointTests(ServerApiWebApplicationFactory factory) =>
        this.factory = factory;

    [Fact]
    public async Task Discovery_is_no_store_and_safe_off_by_default()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/v1/reservation-events");
        var slugResponse = await client.GetAsync(
            "/api/v1/reservation-events/by-slug/community-day");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal(HttpStatusCode.NotFound, slugResponse.StatusCode);
        Assert.True(slugResponse.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task Request_creation_requires_public_account_authentication()
    {
        using var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync(
            "/api/v1/reservation-events/event-1/requests",
            new CreateReservationRequest
            {
                SlotId = "slot-1",
                FormVersion = 1,
                Answers = [],
                IdempotencyKey = "request-key-000001"
            });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);

        using var historyResponse = await client.GetAsync("/api/v1/profile/reservations");
        Assert.Equal(HttpStatusCode.Unauthorized, historyResponse.StatusCode);
        Assert.True(historyResponse.Headers.CacheControl?.NoStore);

        using var revokeResponse = await client.PostAsJsonAsync(
            "/api/v1/profile/reservations/request-1/revoke",
            new ReservationRevisionRequest { Revision = 1 });
        Assert.Equal(HttpStatusCode.Unauthorized, revokeResponse.StatusCode);
        Assert.True(revokeResponse.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task Request_revocation_requires_csrf_for_an_authenticated_public_account()
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        var csrf = await client.GetFromJsonAsync<PublicAccountCsrfContract>("/api/v1/account/csrf");
        var registration = new PublicAccountRegistrationRequest
        {
            Site = "workshop",
            Username = $"user{Guid.NewGuid():N}"[..12],
            Email = $"{Guid.NewGuid():N}@example.test",
            Password = "A-strong-password-123",
            DisplayName = "Public User",
            TermsAccepted = true,
            PrivacyNoticeAcknowledged = true
        };
        using var register = new HttpRequestMessage(HttpMethod.Post, "/api/v1/accounts")
        {
            Content = JsonContent.Create(registration)
        };
        register.Headers.Add("X-CSRF-TOKEN", csrf!.Token);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(register)).StatusCode);
        await PublicAccountTestFlow.ConfirmAndLoginAsync(factory, client, registration, csrf);

        using var response = await client.PostAsJsonAsync(
            "/api/v1/profile/reservations/request-1/revoke",
            new ReservationRevisionRequest { Revision = 1 });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
    }
}
