using System.Net;
using System.Net.Http.Json;
using MorWalPiz.Contracts.Contracts;
using MorWalPiz.Contracts.Contracts.Workshop;
using MorWalPizVideo.BackOffice.Tests.Infrastructure;

namespace MorWalPizVideo.BackOffice.Tests.Features;

[Trait("Category", "TestGroup:ServerAPI")]
public sealed class WorkshopCustomSupplyTypeEndpointTests
{
    [Fact]
    public async Task Custom_inventory_is_account_scoped_and_legacy_clients_get_an_update_conflict()
    {
        await using var factory = new ServerApiWebApplicationFactory(enableWorkshopCustomSupplyTypes: true);
        using var owner = factory.CreateClient(new() { HandleCookies = true });
        var ownerCsrf = await RegisterAndLoginAsync(factory, owner, "owner");

        using var missingCsrf = await owner.PostAsJsonAsync(
            "/api/v1/workshop/inventory/product-types?representation=2",
            new CreateWorkshopCustomSupplyTypeRequest
            {
                Name = "Primers",
                Behavior = "packagedCountedUnits",
                IdempotencyKey = "type-no-csrf"
            });
        Assert.Equal(HttpStatusCode.Forbidden, missingCsrf.StatusCode);

        using var createType = new HttpRequestMessage(
            HttpMethod.Post, "/api/v1/workshop/inventory/product-types?representation=2")
        {
            Content = JsonContent.Create(new CreateWorkshopCustomSupplyTypeRequest
            {
                Name = "Primers",
                Behavior = "packagedCountedUnits",
                IdempotencyKey = "type-create"
            })
        };
        createType.Headers.Add("X-CSRF-TOKEN", ownerCsrf.Token);
        using var typeResponse = await owner.SendAsync(createType);
        var customType = await typeResponse.Content.ReadFromJsonAsync<WorkshopCustomSupplyTypeContract>();
        Assert.Equal(HttpStatusCode.OK, typeResponse.StatusCode);
        Assert.NotNull(customType);

        using var createProduct = new HttpRequestMessage(
            HttpMethod.Post, "/api/v1/workshop/inventory/products?representation=2")
        {
            Content = JsonContent.Create(new CreateWorkshopSupplyProductRequest
            {
                Type = "Custom",
                CustomTypeId = customType.Id,
                Brand = "Brand A",
                Name = "Small primers",
                IdempotencyKey = "product-create"
            })
        };
        createProduct.Headers.Add("X-CSRF-TOKEN", ownerCsrf.Token);
        using var productResponse = await owner.SendAsync(createProduct);
        Assert.Equal(HttpStatusCode.OK, productResponse.StatusCode);
        var customProduct = await productResponse.Content.ReadFromJsonAsync<WorkshopInventoryProductContract>();
        Assert.NotNull(customProduct);

        using var legacyInventory = await owner.GetAsync("/api/v1/workshop/inventory");
        Assert.Equal(HttpStatusCode.Conflict, legacyInventory.StatusCode);
        Assert.Contains("no-store", legacyInventory.Headers.CacheControl?.ToString(),
            StringComparison.OrdinalIgnoreCase);
        using var legacyArchive = new HttpRequestMessage(
            HttpMethod.Post, $"/api/v1/workshop/inventory/products/{customProduct!.Id}/archive")
        {
            Content = JsonContent.Create(new SetWorkshopSupplyProductArchivedRequest
            {
                Archived = true,
                ExpectedRevision = 0,
                IdempotencyKey = "legacy-archive"
            })
        };
        legacyArchive.Headers.Add("X-CSRF-TOKEN", ownerCsrf.Token);
        using var legacyArchiveResponse = await owner.SendAsync(legacyArchive);
        Assert.Equal(HttpStatusCode.Conflict, legacyArchiveResponse.StatusCode);

        using var customInventoryResponse = await owner.GetAsync("/api/v1/workshop/inventory?representation=2");
        var customInventory = await customInventoryResponse.Content.ReadFromJsonAsync<WorkshopInventoryContract>();
        Assert.Equal(HttpStatusCode.OK, customInventoryResponse.StatusCode);
        Assert.True(customInventory!.CanCreateCustomSupplyTypes);
        Assert.Equal("Primers", Assert.Single(customInventory.CustomSupplyTypes!).Name);
        Assert.Equal("custom", Assert.Single(customInventory.Products).Type);

        using var otherAccount = factory.CreateClient(new() { HandleCookies = true });
        var otherCsrf = await RegisterAndLoginAsync(factory, otherAccount, "other");
        using var otherInventoryResponse = await otherAccount.GetAsync(
            "/api/v1/workshop/inventory?representation=2");
        var otherInventory = await otherInventoryResponse.Content.ReadFromJsonAsync<WorkshopInventoryContract>();
        Assert.Equal(HttpStatusCode.OK, otherInventoryResponse.StatusCode);
        Assert.Empty(otherInventory!.CustomSupplyTypes!);
        Assert.Empty(otherInventory.Products);
    }

    private static async Task<PublicAccountCsrfContract> RegisterAndLoginAsync(
        ServerApiWebApplicationFactory factory, HttpClient client, string usernamePrefix)
    {
        var registration = new PublicAccountRegistrationRequest
        {
            Site = "workshop",
            Username = $"{usernamePrefix}{Guid.NewGuid():N}"[..14],
            Email = $"{Guid.NewGuid():N}@example.test",
            Password = "A-strong-password-123",
            DisplayName = usernamePrefix,
            TermsAccepted = true,
            PrivacyNoticeAcknowledged = true
        };
        var csrf = await client.GetFromJsonAsync<PublicAccountCsrfContract>("/api/v1/account/csrf");
        Assert.NotNull(csrf);
        using var register = new HttpRequestMessage(HttpMethod.Post, "/api/v1/accounts")
        {
            Content = JsonContent.Create(registration)
        };
        register.Headers.Add("X-CSRF-TOKEN", csrf.Token);
        using var registrationResponse = await client.SendAsync(register);
        Assert.Equal(HttpStatusCode.OK, registrationResponse.StatusCode);
        await PublicAccountTestFlow.ConfirmAndLoginAsync(factory, client, registration, csrf);
        return csrf;
    }
}
