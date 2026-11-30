using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MorWalPizVideo.ShootingRange.Contracts;
using MorWalPizVideo.ShootingRange.Controllers;
using MorWalPizVideo.ShootingRange.Models;
using MorWalPizVideo.ShootingRange.Repositories;
using MorWalPizVideo.ShootingRange.Security;
using MorWalPizVideo.ShootingRange.Services;

namespace MorWalPizVideo.ShootingRange.Tests.Features;

[Trait("Category", "TestGroup:ShootingRange")]
public sealed class ShootingRangeApiTests
{
    private const string Origin = "https://range-spa-bjeqb5gwggf0hfaj.westeurope-01.azurewebsites.net";
    private const string Password = "test-password-only-123";

    [Fact]
    public async Task Card_requests_require_member_authentication_csrf_and_admin_decision()
    {
        await using var factory = new Factory();
        using var member = await LoginAsync(factory, false, username: "card-member");
        using var admin = await LoginAsync(factory, true, username: "card-admin");
        using var otherMember = await LoginAsync(factory, false, username: "other-card-member");
        using var forbidden = await member.GetAsync("/api/shooting-range/admin/card-requests");
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        using var noCsrf = await member.PostAsJsonAsync("/api/shooting-range/card-requests", new CardRequestCreate(5));
        noCsrf.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await SetCsrfAsync(admin);
        using var sizes = await admin.PutAsJsonAsync("/api/shooting-range/admin/card-sizes", new CardSizesRequest([5]));
        sizes.StatusCode.Should().Be(HttpStatusCode.OK);
        await SetCsrfAsync(member);
        using var requested = await member.PostAsJsonAsync("/api/shooting-range/card-requests", new CardRequestCreate(5));
        requested.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var requests = await admin.GetFromJsonAsync<CardRequestDto[]>("/api/shooting-range/admin/card-requests");
        requests.Should().ContainSingle();
        using var missingPaid = await admin.PostAsJsonAsync(
            $"/api/shooting-range/admin/card-requests/{requests![0].Id}/decision", new CardRequestDecision(true, null));
        missingPaid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var approved = await admin.PostAsJsonAsync(
            $"/api/shooting-range/admin/card-requests/{requests[0].Id}/decision", new CardRequestDecision(true, false));
        approved.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var profile = await member.GetFromJsonAsync<CardProfileDto>("/api/shooting-range/cards/mine");
        profile!.Cards.Should().ContainSingle().Which.Should().Match<CardDto>(card => !card.IsPaid && card.Remaining == 5);
        using var otherUsage = await otherMember.GetAsync($"/api/shooting-range/cards/{profile.Cards.Single().Id}/usage");
        otherUsage.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using (var scope = factory.Services.CreateScope())
        {
            var repositories = scope.ServiceProvider.GetRequiredService<IShootingRangeRepositorySet>();
            await repositories.Bays.InsertAsync(new() { Id = "card-test-bay", Code = "C1" });
        }
        using var booked = await member.PostAsJsonAsync("/api/shooting-range/bookings",
            new BookingRequest("card-test-bay", new(2030, 1, 12), "morning", ""));
        booked.StatusCode.Should().Be(HttpStatusCode.Created);
        var afterBooking = await member.GetFromJsonAsync<CardProfileDto>("/api/shooting-range/cards/mine");
        afterBooking!.Cards.Single().Remaining.Should().Be(4);
        var history = await member.GetFromJsonAsync<CardUsagePageDto>($"/api/shooting-range/cards/{profile.Cards.Single().Id}/usage");
        history!.Items.Should().ContainSingle().Which.BayCode.Should().Be("C1");
        var adminBookings = await admin.GetFromJsonAsync<AdminBookingDto[]>("/api/shooting-range/admin/bookings");
        adminBookings.Should().ContainSingle(booking => booking.UserId == "card-member" && booking.CardCoverage == "card-unpaid");
    }

    [Fact]
    public async Task In_memory_database_flag_uses_the_ef_provider_and_isolates_factories()
    {
        await using var factory = new Factory(seedInMemoryAdmin: true);
        using var firstScope = factory.Services.CreateScope();
        var firstRepositories = firstScope.ServiceProvider.GetRequiredService<IShootingRangeRepositorySet>();
        firstScope.ServiceProvider.GetRequiredService<ShootingRangeDbContext>().Database.IsInMemory().Should().BeTrue();
        firstRepositories.Should().BeOfType<SqlServerShootingRangeRepositorySet>();
        (await firstRepositories.MechanismTypes.GetAllAsync()).Should().HaveCountGreaterThanOrEqualTo(3);
        (await firstRepositories.Bays.GetAllAsync()).Should().HaveCountGreaterThanOrEqualTo(4);
        (await firstRepositories.Users.GetAllAsync()).Should().Contain(user => user.Status == ShootingRangeAccountStatus.Pending);
        (await firstRepositories.Bookings.GetAllAsync()).Should().Contain(booking => booking.Status == ShootingRangeBookingStatus.Pending);
        (await firstRepositories.Bookings.GetAllAsync()).Should().Contain(booking => booking.Status == ShootingRangeBookingStatus.Approved);
        (await firstRepositories.Exceptions.GetAllAsync()).Should().Contain(closure => closure.BayId == null);
        (await firstRepositories.Exceptions.GetAllAsync()).Should().Contain(closure => closure.BayId != null);
        var sampleCounts = (
            Types: (await firstRepositories.MechanismTypes.GetAllAsync()).Count,
            Bays: (await firstRepositories.Bays.GetAllAsync()).Count,
            Users: (await firstRepositories.Users.GetAllAsync()).Count,
            Bookings: (await firstRepositories.Bookings.GetAllAsync()).Count,
            Closures: (await firstRepositories.Exceptions.GetAllAsync()).Count);
        await new InMemorySampleDataSeeder().SeedAsync(firstRepositories, CancellationToken.None);
        (await firstRepositories.MechanismTypes.GetAllAsync()).Should().HaveCount(sampleCounts.Types);
        (await firstRepositories.Bays.GetAllAsync()).Should().HaveCount(sampleCounts.Bays);
        (await firstRepositories.Users.GetAllAsync()).Should().HaveCount(sampleCounts.Users);
        (await firstRepositories.Bookings.GetAllAsync()).Should().HaveCount(sampleCounts.Bookings);
        (await firstRepositories.Exceptions.GetAllAsync()).Should().HaveCount(sampleCounts.Closures);
        var seededAdmin = await firstRepositories.Users.FindByUsernameAsync("admin");
        seededAdmin.Should().NotBeNull();
        seededAdmin!.Status.Should().Be(ShootingRangeAccountStatus.Approved);
        seededAdmin.IsAdmin.Should().BeTrue();
        seededAdmin.ForcePasswordChange.Should().BeTrue();
        var passwordParts = seededAdmin.PasswordHash.Split(':', 2);
        PasswordHashing.VerifyPassword(factory.InMemoryAdminPassword!, passwordParts[0], passwordParts[1]).Should().BeTrue();
        await firstRepositories.Users.InsertAsync(new() { Id = "memory-user", Username = "memory-user" });

        using var secondScope = factory.Services.CreateScope();
        var secondRepositories = secondScope.ServiceProvider.GetRequiredService<IShootingRangeRepositorySet>();
        (await secondRepositories.Users.GetAsync("memory-user")).Should().NotBeNull();

        await using var isolatedFactory = new Factory();
        using var isolatedScope = isolatedFactory.Services.CreateScope();
        var isolatedRepositories = isolatedScope.ServiceProvider.GetRequiredService<IShootingRangeRepositorySet>();
        (await isolatedRepositories.Users.GetAsync("memory-user")).Should().BeNull();
    }

    [Fact]
    public async Task Mock_repository_does_not_receive_in_memory_sample_data()
    {
        await using var factory = new Factory(enableInMemoryDb: false, useMock: true);
        using var scope = factory.Services.CreateScope();
        var repositories = scope.ServiceProvider.GetRequiredService<IShootingRangeRepositorySet>();

        (await repositories.MechanismTypes.GetAllAsync()).Should().BeEmpty();
        (await repositories.Bays.GetAllAsync()).Should().BeEmpty();
        (await repositories.Bookings.GetAllAsync()).Should().BeEmpty();
        (await repositories.Exceptions.GetAllAsync()).Should().BeEmpty();
    }

    [Theory]
    [InlineData(true, HttpStatusCode.OK)]
    [InlineData(false, HttpStatusCode.NotFound)]
    public async Task Swagger_is_controlled_by_feature_management(bool enabled, HttpStatusCode expectedStatus)
    {
        await using var factory = new Factory(enableSwagger: enabled);
        using var client = await LoginAsync(factory, admin: false);

        using var response = await client.GetAsync("/swagger/v1/swagger.json");

        response.StatusCode.Should().Be(expectedStatus);
    }

    [Fact]
    public async Task Swagger_is_accessible_without_authentication_when_enabled()
    {
        await using var factory = new Factory(enableSwagger: true);
        using var client = factory.CreateClient();

        using var uiResponse = await client.GetAsync("/swagger");
        using var documentResponse = await client.GetAsync("/swagger/v1/swagger.json");

        uiResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        documentResponse.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData(Origin, true)]
    [InlineData("https://evil.example", false)]
    [InlineData(Origin + ".evil.example", false)]
    [InlineData("http://range-spa-bjeqb5gwggf0hfaj.westeurope-01.azurewebsites.net", false)]
    [InlineData(Origin + "/", false)]
    public async Task Cors_allows_only_exact_credentialed_origin(string origin, bool allowed)
    {
        await using var factory = new Factory();
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Options, "/api/shooting-range/bookings");
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "POST");
        request.Headers.Add("Access-Control-Request-Headers", "X-CSRF-TOKEN,Content-Type,X-Shooting-Range");
        using var response = await client.SendAsync(request);
        response.Headers.Contains("Access-Control-Allow-Origin").Should().Be(allowed);
        if (allowed)
        {
            response.Headers.GetValues("Access-Control-Allow-Origin").Should().Equal(Origin);
            response.Headers.GetValues("Access-Control-Allow-Credentials").Should().Equal("true");
        }
    }

    [Fact]
    public async Task Tenant_selector_is_required_and_domain_reads_require_authentication()
    {
        await using var factory = new Factory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        using var csrf = await client.GetAsync("/api/shooting-range/csrf");
        csrf.StatusCode.Should().Be(HttpStatusCode.OK);
        foreach (var path in new[]
        {
            "/api/shooting-range/config",
            "/api/shooting-range/sessions?date=2030-01-12",
            "/api/shooting-range/availability?date=2030-01-12"
        })
        {
            using var response = await client.GetAsync(path);
            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        client.DefaultRequestHeaders.Remove("X-Shooting-Range");
        using var missingTenant = await client.GetAsync("/api/shooting-range/csrf");
        missingTenant.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        client.DefaultRequestHeaders.Add("X-Shooting-Range", "unknown-range");
        using var unknownTenant = await client.GetAsync("/api/shooting-range/csrf");
        unknownTenant.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Management_key_provisions_tenant_and_default_configuration()
    {
        await using var factory = new Factory();
        using var client = factory.CreateClient();
        var request = new CreateShootingRangeTenantRequest(
            "second-range", "Second Range", "https://second-range.example");

        using var unauthorized = await client.PostAsJsonAsync("/api/shooting-range/management/tenants", request);
        unauthorized.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using var unauthorizedFetchAll = await client.GetAsync("/api/shooting-range/management/tenants");
        unauthorizedFetchAll.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using var unauthorizedFetch = await client.GetAsync("/api/shooting-range/management/tenants/test-tenant-id");
        unauthorizedFetch.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        client.DefaultRequestHeaders.Add(
            ShootingRangeManagementAuthenticationHandler.HeaderName,
            "test-management-key-long-enough-for-tests-123456");
        using var created = await client.PostAsJsonAsync("/api/shooting-range/management/tenants", request);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var tenant = (await created.Content.ReadFromJsonAsync<ShootingRangeTenantDto>())!;
        tenant.Should().BeEquivalentTo(new ShootingRangeTenantDto(
            tenant.Id, "second-range", "Second Range", "https://second-range.example", true));
        created.Content.Headers.ContentLength.Should().NotBeNull();
        (await created.Content.ReadAsStringAsync()).Should().NotContain("test-management-key");

        using var fetched = await client.GetAsync($"/api/shooting-range/management/tenants/{tenant.Id}");
        fetched.StatusCode.Should().Be(HttpStatusCode.OK);
        (await fetched.Content.ReadFromJsonAsync<ShootingRangeTenantDto>())
            .Should().BeEquivalentTo(tenant);

        using var fetchedAll = await client.GetAsync("/api/shooting-range/management/tenants");
        fetchedAll.StatusCode.Should().Be(HttpStatusCode.OK);
        var tenants = (await fetchedAll.Content.ReadFromJsonAsync<ShootingRangeTenantDto[]>())!;
        tenants.Should().Contain(tenant);
        tenants.Should().Contain(new ShootingRangeTenantDto(
            "test-range-id", "test-range", "Local Shooting Range", Origin, true));

        using var missing = await client.GetAsync("/api/shooting-range/management/tenants/missing-tenant");
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);

        using var scope = factory.Services.CreateScope();
        var repositories = scope.ServiceProvider.GetRequiredService<IShootingRangeRepositorySet>();
        using (repositories.TenantContext.BeginScope(tenant.Id))
            (await repositories.Configs.GetAllAsync()).Should().ContainSingle();

        using var duplicate = await client.PostAsJsonAsync("/api/shooting-range/management/tenants", request);
        duplicate.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Local_tenant_settings_are_anonymous_only_in_development()
    {
        await using var testFactory = new Factory();
        using var testClient = testFactory.CreateClient();
        using var unavailable = await testClient.GetAsync(
            "/api/shooting-range/management/tenants/local-settings");
        unavailable.StatusCode.Should().Be(HttpStatusCode.NotFound);

        await using var developmentFactory = new Factory(environment: "Development", enableSwagger: true);
        using var developmentClient = developmentFactory.CreateClient();
        developmentClient.DefaultRequestHeaders.Remove("X-Shooting-Range");
        using var response = await developmentClient.GetAsync(
            "/api/shooting-range/management/tenants/local-settings");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<ShootingRangeLocalTenantSettingsDto>())
            .Should().Be(new ShootingRangeLocalTenantSettingsDto("test-range", Origin));

        using var swagger = await developmentClient.GetAsync("/swagger/v1/swagger.json");
        using var document = JsonDocument.Parse(await swagger.Content.ReadAsStringAsync());
        var localSettingsOperation = document.RootElement
            .GetProperty("paths")
            .GetProperty("/api/shooting-range/management/tenants/local-settings")
            .GetProperty("get");
        localSettingsOperation.TryGetProperty("security", out _).Should().BeFalse();
    }

    [Fact]
    public async Task Tenant_cookie_and_ids_cannot_cross_range_boundaries()
    {
        await using var factory = new Factory();
        using var firstTenantClient = await LoginAsync(factory, true);
        using var scope = factory.Services.CreateScope();
        var repositories = scope.ServiceProvider.GetRequiredService<IShootingRangeRepositorySet>();
        const string secondTenantId = "second-test-tenant";
        await repositories.Tenants.InsertAsync(new()
        {
            Id = secondTenantId,
            Slug = "second-test-range",
            Name = "Second test range",
            ClientOrigin = "https://second-test-range.example"
        });

        using (repositories.TenantContext.BeginScope(secondTenantId))
        {
            await repositories.Configs.InsertAsync(new() { Id = "second-config" });
            await repositories.Users.InsertAsync(new()
            {
                Id = "second-account",
                Username = "account",
                PasswordHash = $"{PasswordHashing.HashPassword(Password, out var salt)}:{salt}",
                Status = ShootingRangeAccountStatus.Approved,
                IsAdmin = true
            });
            await repositories.Users.InsertAsync(new()
            {
                Id = "second-only-account",
                Username = "second-only",
                Status = ShootingRangeAccountStatus.Approved
            });
            await repositories.Bays.InsertAsync(new() { Id = "second-bay", Code = "Second" });
            await repositories.Cards.InsertAsync(new()
            {
                Id = "second-card",
                UserId = "second-account",
                Entrances = 5,
                IssuedUtc = DateTime.UtcNow
            });
            await repositories.Threads.InsertAsync(new()
            {
                Id = "second-thread",
                UserId = "second-account",
                Subject = "Private to second range"
            });
        }

        firstTenantClient.DefaultRequestHeaders.Remove("X-Shooting-Range");
        firstTenantClient.DefaultRequestHeaders.Add("X-Shooting-Range", "second-test-range");
        using var crossTenantSession = await firstTenantClient.GetAsync("/api/shooting-range/auth/session");
        crossTenantSession.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        firstTenantClient.DefaultRequestHeaders.Remove("X-Shooting-Range");
        firstTenantClient.DefaultRequestHeaders.Add("X-Shooting-Range", "test-range");
        using var restoredFirstTenant = await firstTenantClient.GetAsync("/api/shooting-range/auth/session");
        restoredFirstTenant.StatusCode.Should().Be(HttpStatusCode.OK);

        using var secondTenantClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        secondTenantClient.DefaultRequestHeaders.Remove("X-Shooting-Range");
        secondTenantClient.DefaultRequestHeaders.Add("X-Shooting-Range", "second-test-range");
        await SetCsrfAsync(secondTenantClient);
        using var secondTenantLogin = await secondTenantClient.PostAsJsonAsync(
            "/api/shooting-range/auth/login",
            new ShootingRangeLoginRequest("account", Password));
        secondTenantLogin.StatusCode.Should().Be(HttpStatusCode.OK);

        firstTenantClient.DefaultRequestHeaders.Remove("X-Shooting-Range");
        firstTenantClient.DefaultRequestHeaders.Add("X-Shooting-Range", "test-range");
        await SetCsrfAsync(firstTenantClient);
        using var crossTenantUpdate = await firstTenantClient.PutAsJsonAsync(
            "/api/shooting-range/admin/bays/second-bay",
            new ShootingRangeBay { Id = "second-bay", Code = "Overwritten" });
        crossTenantUpdate.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var crossTenantCard = await firstTenantClient.PostAsJsonAsync(
            "/api/shooting-range/admin/cards/second-card/paid", new CardPaidRequest(true));
        crossTenantCard.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var crossTenantFriend = await firstTenantClient.PostAsJsonAsync(
            "/api/shooting-range/friends", new CreateFriendRequest("second-only"));
        crossTenantFriend.StatusCode.Should().Be(HttpStatusCode.Gone);
        (await firstTenantClient.GetFromJsonAsync<FriendDto[]>("/api/shooting-range/friends")).Should().BeEmpty();

        (await repositories.Bays.GetAsync("second-bay")).Should().BeNull();
    }

    [Fact]
    public async Task Admin_contract_preserves_safe_fields_and_requires_current_admin_and_csrf()
    {
        await using var factory = new Factory();
        using var client = await LoginAsync(factory, true);
        var users = await client.GetFromJsonAsync<JsonElement[]>("/api/shooting-range/admin/users");
        var adminDto = users!.Single(user => user.GetProperty("username").GetString() == "account");
        adminDto.EnumerateObject().Select(property => property.Name).Should().BeEquivalentTo("id", "creationDateTime", "username", "firstName", "lastName", "status", "isAdmin", "forcePasswordChange");
        adminDto.GetProperty("status").GetInt32().Should().Be(1);
        using var withoutCsrf = await client.PutAsJsonAsync("/api/shooting-range/admin/config", new ShootingRangeConfig());
        withoutCsrf.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var attendanceWithoutCsrf = await client.PostAsJsonAsync(
            "/api/shooting-range/admin/bookings/missing/attendance",
            new BookingAttendanceRequest(true));
        attendanceWithoutCsrf.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var cancellationWithoutCsrf = await client.PostAsJsonAsync(
            "/api/shooting-range/admin/bookings/missing/cancel",
            new AdminBookingCancellationRequest(0, null, false, false, null));
        cancellationWithoutCsrf.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await SetCsrfAsync(client);
        var policy = new BookingPolicyRequest(0, 2, [new("five-in-90", 5, 90, "Five in ninety days")]);
        using var savedPolicy = await client.PutAsJsonAsync("/api/shooting-range/admin/booking-policy", policy);
        savedPolicy.StatusCode.Should().Be(HttpStatusCode.OK);
        var config = new ShootingRangeConfig { SessionMode = ShootingRangeSessionMode.HourlyContinuous, ContinuousStart = new(9, 30, 0), ContinuousEnd = new(13, 0, 0) };
        using var saved = await client.PutAsJsonAsync("/api/shooting-range/admin/config", config);
        saved.StatusCode.Should().Be(HttpStatusCode.OK);
        var loaded = await client.GetFromJsonAsync<ShootingRangeConfig>("/api/shooting-range/admin/config");
        loaded!.Id.Should().NotBeNullOrWhiteSpace();
        loaded.SessionMode.Should().Be(ShootingRangeSessionMode.HourlyContinuous);
        using var loadedConfigJson = JsonDocument.Parse(await saved.Content.ReadAsStringAsync());
        loadedConfigJson.RootElement.EnumerateObject().Select(property => property.Name)
            .Should().NotContain("minimumCancellationDays", "policyRevision", "noShowRules");
        var preservedPolicy = await client.GetFromJsonAsync<BookingPolicyDto>("/api/shooting-range/admin/booking-policy");
        preservedPolicy.Should().BeEquivalentTo(new BookingPolicyDto(
            1, 2, [new("five-in-90", 5, 90, "Five in ninety days")]));
        using var stalePolicy = await client.PutAsJsonAsync("/api/shooting-range/admin/booking-policy",
            policy with { MinimumCancellationDays = 1 });
        stalePolicy.StatusCode.Should().Be(HttpStatusCode.Conflict);
        using var invalid = await client.PutAsJsonAsync("/api/shooting-range/admin/config", config with { HourlyMinutes = 30 });
        invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var closureResponse = await client.PostAsJsonAsync("/api/shooting-range/admin/exceptions", new ShootingRangeException { LocalDate = new(2030, 1, 12), IsClosed = true, Reason = "test closure" });
        closureResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var closure = await closureResponse.Content.ReadFromJsonAsync<ShootingRangeException>();
        using var reopened = await client.PutAsJsonAsync($"/api/shooting-range/admin/exceptions/{closure!.Id}", closure with { IsClosed = false });
        reopened.StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetFromJsonAsync<ShootingRangeException[]>("/api/shooting-range/admin/exceptions"))!
            .Single(item => item.Id == closure.Id).IsClosed.Should().BeFalse();
        using var scope = factory.Services.CreateScope();
        var repositories = scope.ServiceProvider.GetRequiredService<IShootingRangeRepositorySet>();
        var admin = (await repositories.Users.GetAllAsync()).Single(user => user.Username == "account");
        await repositories.Users.ReplaceAsync(admin with { Status = ShootingRangeAccountStatus.Disabled });
        using var staleCookie = await client.PutAsJsonAsync("/api/shooting-range/admin/config", config);
        staleCookie.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Admin_mechanism_catalogue_requires_admin_and_csrf_and_bays_use_numeric_pepper()
    {
        await using var factory = new Factory();
        using var client = await LoginAsync(factory, true);
        using var withoutCsrf = await client.PostAsJsonAsync(
            "/api/shooting-range/admin/mechanism-types",
            new CreateMechanismTypeRequest("Bersaglio dinamico"));
        withoutCsrf.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        await SetCsrfAsync(client);
        using var created = await client.PostAsJsonAsync(
            "/api/shooting-range/admin/mechanism-types",
            new CreateMechanismTypeRequest("  Bersaglio dinamico  "));
        created.StatusCode.Should().Be(HttpStatusCode.OK);
        var mechanismType = await created.Content.ReadFromJsonAsync<MechanismTypeDto>();
        mechanismType!.Name.Should().Be("Bersaglio dinamico");
        using var duplicate = await client.PostAsJsonAsync(
            "/api/shooting-range/admin/mechanism-types",
            new CreateMechanismTypeRequest("bersaglio DINAMICO"));
        duplicate.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var bay = new ShootingRangeBay
        {
            Id = "type-test-bay",
            Code = "Type test",
            Pepper = 3,
            Targets = 4,
            Height = 1.5m,
            Width = 2.25m,
            Mechanisms = [new(mechanismType.Name, 2)]
        };
        using var saved = await client.PutAsJsonAsync($"/api/shooting-range/admin/bays/{bay.Id}", bay);
        saved.StatusCode.Should().Be(HttpStatusCode.OK);
        var savedBay = (await saved.Content.ReadFromJsonAsync<ShootingRangeBay>())!;
        savedBay.Pepper.Should().Be(3);
        savedBay.Targets.Should().Be(4);
        savedBay.Height.Should().Be(1.5m);
        savedBay.Width.Should().Be(2.25m);

        using var negative = await client.PutAsJsonAsync(
            $"/api/shooting-range/admin/bays/{bay.Id}",
            bay with { Pepper = -1 });
        negative.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var negativeTargets = await client.PutAsJsonAsync(
            $"/api/shooting-range/admin/bays/{bay.Id}",
            bay with { Targets = -1 });
        negativeTargets.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var incompleteDimensions = await client.PutAsJsonAsync(
            $"/api/shooting-range/admin/bays/{bay.Id}",
            bay with { Width = null });
        incompleteDimensions.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var unknown = await client.PutAsJsonAsync(
            $"/api/shooting-range/admin/bays/{bay.Id}",
            bay with { Mechanisms = [new("not in catalogue", 1)] });
        unknown.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        using var oldClientPayload = new StringContent(
            """{"id":"type-test-bay","code":"Type test","mechanisms":[],"partitions":0,"plates":0,"pepper":3,"status":0,"description":"","reservedUntilUtc":null,"whitelistUserIds":[]}""",
            System.Text.Encoding.UTF8,
            "application/json");
        using var rejectedOldPayload = await client.PutAsync(
            $"/api/shooting-range/admin/bays/{bay.Id}",
            oldClientPayload);
        rejectedOldPayload.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await client.GetFromJsonAsync<ShootingRangeBay[]>("/api/shooting-range/admin/bays"))!
            .Single(saved => saved.Id == bay.Id).Targets.Should().Be(4);
    }

    [Fact]
    public async Task Friendship_requests_require_recipient_acceptance_and_keep_shared_availability_private()
    {
        await using var factory = new Factory();
        using var owner = await LoginAsync(factory, false, username: "friend-owner");
        using var member = await LoginAsync(factory, false, username: "friend-member");
        using (var scope = factory.Services.CreateScope())
        {
            var repositories = scope.ServiceProvider.GetRequiredService<IShootingRangeRepositorySet>();
            await repositories.Bays.InsertAsync(new() { Id = "friend-bay", Code = "F1" });
            await repositories.Users.InsertAsync(new()
            {
                Id = "pending-target",
                Username = "pending-target",
                Status = ShootingRangeAccountStatus.Pending
            });
        }

        await SetCsrfAsync(owner);
        using var created = await owner.PostAsJsonAsync("/api/shooting-range/bookings",
            new BookingRequest("friend-bay", new(2030, 1, 12), "morning", "private booking note"));
        created.StatusCode.Should().Be(HttpStatusCode.Created);

        await SetCsrfAsync(member);
        using var oldAdd = await member.PostAsJsonAsync(
            "/api/shooting-range/friends",
            new CreateFriendRequest("friend-owner"));
        oldAdd.StatusCode.Should().Be(HttpStatusCode.Gone);

        member.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        using var requestWithoutCsrf = await member.PostAsJsonAsync(
            "/api/shooting-range/friend-requests",
            new CreateFriendRequest("friend-owner"));
        requestWithoutCsrf.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        await SetCsrfAsync(member);
        using var createdRequest = await member.PostAsJsonAsync(
            "/api/shooting-range/friend-requests",
            new CreateFriendRequest("friend-owner"));
        createdRequest.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var outgoing = await member.GetFromJsonAsync<FriendRequestsDto>("/api/shooting-range/friend-requests");
        outgoing!.Outgoing.Should().ContainSingle();
        using (var requestDtoResponse = await member.GetAsync("/api/shooting-range/friend-requests"))
        using (var requestDtoDocument = JsonDocument.Parse(await requestDtoResponse.Content.ReadAsStringAsync()))
            requestDtoDocument.RootElement.GetProperty("outgoing")[0].EnumerateObject()
                .Select(property => property.Name)
                .Should().Equal("id", "username", "firstName", "lastName", "createdUtc");
        outgoing.Outgoing.Single().Should().Be(new FriendRequestDto(
            outgoing.Outgoing.Single().Id, "friend-owner", string.Empty, string.Empty, outgoing.Outgoing.Single().CreatedUtc));
        var requestId = outgoing.Outgoing.Single().Id;

        using var requesterAccept = await member.PostAsync(
            $"/api/shooting-range/friend-requests/{requestId}/accept",
            null);
        requesterAccept.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await member.GetFromJsonAsync<FriendDto[]>("/api/shooting-range/friends")).Should().BeEmpty();
        using var unavailableBeforeAcceptance = await member.GetAsync(
            "/api/shooting-range/availability?date=2030-01-12&period=morning");
        (await unavailableBeforeAcceptance.Content.ReadFromJsonAsync<AvailabilityDto>())!
            .Bays.Should().NotContain(bay => bay.Id == "friend-bay");

        await SetCsrfAsync(owner);
        using var accepted = await owner.PostAsync(
            $"/api/shooting-range/friend-requests/{requestId}/accept",
            null);
        accepted.StatusCode.Should().Be(HttpStatusCode.NoContent);

        using var friendResponse = await member.GetAsync("/api/shooting-range/friends");
        var friendPayload = await friendResponse.Content.ReadAsStringAsync();
        using var friendDocument = JsonDocument.Parse(friendPayload);
        friendDocument.RootElement[0].EnumerateObject().Select(property => property.Name)
            .Should().Equal("id", "username", "firstName", "lastName");
        friendPayload.Should().NotContain("userId").And.NotContain("displayName");
        var friends = JsonSerializer.Deserialize<FriendDto[]>(friendPayload, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        friends.Should().ContainSingle()
            .Which.Should().Be(new FriendDto("friend-owner", "friend-owner", string.Empty, string.Empty));
        using var availability = await member.GetAsync("/api/shooting-range/availability?date=2030-01-12&period=morning");
        availability.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await availability.Content.ReadAsStringAsync();
        payload.Should().Contain("\"friendBookings\":[{\"bayId\":\"friend-bay\",\"username\":\"friend-owner\",\"status\":0}]");
        payload.Should().NotContain("private booking note");
        payload.Should().NotContain("request");

        using var incomingRequestsResponse = await owner.GetAsync("/api/shooting-range/friend-requests");
        var incomingRequests = await incomingRequestsResponse.Content.ReadFromJsonAsync<FriendRequestsDto>();
        incomingRequests!.Incoming.Should().BeEmpty();
        incomingRequests.Outgoing.Should().BeEmpty();

        var failureBodies = new List<string>();
        foreach (var username in new[] { "nobody", "friend-member", "friend-owner", "pending-target" })
        {
            using var failed = await member.PostAsJsonAsync("/api/shooting-range/friend-requests", new CreateFriendRequest(username));
            failed.StatusCode.Should().Be(HttpStatusCode.Conflict);
            failureBodies.Add(await failed.Content.ReadAsStringAsync());
        }
        failureBodies.Distinct(StringComparer.Ordinal).Should().ContainSingle();

        using var removed = await member.DeleteAsync("/api/shooting-range/friends/friend-owner");
        removed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await member.GetFromJsonAsync<FriendDto[]>("/api/shooting-range/friends")).Should().BeEmpty();
        (await owner.GetFromJsonAsync<ShootingRangeBooking[]>("/api/shooting-range/bookings/mine"))!
            .Should().ContainSingle(booking => booking.Status == ShootingRangeBookingStatus.Pending);
        using var blockedAvailability = await member.GetAsync("/api/shooting-range/availability?date=2030-01-12&period=morning");
        (await blockedAvailability.Content.ReadFromJsonAsync<AvailabilityDto>())!.Bays.Should().NotContain(bay => bay.Id == "friend-bay");
    }

    [Fact]
    public async Task Admin_direct_booking_enforces_role_csrf_and_target_account_state()
    {
        await using var factory = new Factory();
        using var member = await LoginAsync(factory, false, username: "booking-member");
        using var admin = await LoginAsync(factory, true, username: "booking-admin");
        using (var scope = factory.Services.CreateScope())
        {
            var repositories = scope.ServiceProvider.GetRequiredService<IShootingRangeRepositorySet>();
            await repositories.Users.InsertAsync(new()
            {
                Id = "forced-target",
                Username = "forced-target",
                Status = ShootingRangeAccountStatus.Approved,
                ForcePasswordChange = true
            });
            await repositories.Users.InsertAsync(new()
            {
                Id = "pending-target",
                Username = "pending-target",
                Status = ShootingRangeAccountStatus.Pending
            });
            await repositories.Users.InsertAsync(new()
            {
                Id = "approved-target",
                Username = "approved-target",
                Status = ShootingRangeAccountStatus.Approved
            });
            await repositories.Bays.InsertAsync(new() { Id = "admin-booking-bay", Code = "A1" });
        }

        var (start, end) = ShootingRangeService.ResolvePeriod(new(), new(2030, 1, 12), "morning");
        var request = new AdminBookingRequest("approved-target", "admin-booking-bay", new(2030, 1, 12),
            "morning", "admin-created", start, end);
        await SetCsrfAsync(member);
        using var forbidden = await member.PostAsJsonAsync("/api/shooting-range/admin/bookings", request);
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        using var missingCsrf = await admin.PostAsJsonAsync("/api/shooting-range/admin/bookings", request);
        missingCsrf.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await SetCsrfAsync(admin);
        using var forced = await admin.PostAsJsonAsync("/api/shooting-range/admin/bookings", request with { UserId = "forced-target" });
        forced.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        using var pending = await admin.PostAsJsonAsync("/api/shooting-range/admin/bookings", request with { UserId = "pending-target" });
        pending.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        using var stale = await admin.PostAsJsonAsync("/api/shooting-range/admin/bookings",
            request with { ExpectedStartUtc = start.AddHours(1) });
        stale.StatusCode.Should().Be(HttpStatusCode.Conflict);
        using var created = await admin.PostAsJsonAsync("/api/shooting-range/admin/bookings", request);
        created.StatusCode.Should().Be(HttpStatusCode.NoContent);
        using var conflict = await admin.PostAsJsonAsync("/api/shooting-range/admin/bookings", request);
        conflict.StatusCode.Should().Be(HttpStatusCode.Conflict);

        using var scopeAfter = factory.Services.CreateScope();
        var stored = (await scopeAfter.ServiceProvider.GetRequiredService<IShootingRangeRepositorySet>().Bookings.GetAllAsync())
            .Single(booking => booking.UserId == "approved-target" && booking.BayId == "admin-booking-bay");
        stored.Status.Should().Be(ShootingRangeBookingStatus.Approved);
    }

    [Fact]
    public async Task Future_booking_cancellation_requires_csrf_retains_history_and_updates_admin_count()
    {
        await using var factory = new Factory();
        using var user = await LoginAsync(factory, false);
        using var scope = factory.Services.CreateScope();
        var repositories = scope.ServiceProvider.GetRequiredService<IShootingRangeRepositorySet>();
        await repositories.Bays.InsertAsync(new() { Id = "cancel-test-bay", Code = "Cancel test" });
        var date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(7));
        while (date.DayOfWeek != DayOfWeek.Saturday) date = date.AddDays(1);
        using var admin = await LoginAsync(factory, true, username: "administrator");
        var baselineCount = (await admin.GetFromJsonAsync<PendingBookingCountDto>(
            "/api/shooting-range/admin/bookings/pending-count"))!.Count;

        await SetCsrfAsync(user);
        using var created = await user.PostAsJsonAsync(
            "/api/shooting-range/bookings",
            new BookingRequest("cancel-test-bay", date, "morning", "test"));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var booking = (await created.Content.ReadFromJsonAsync<ShootingRangeBooking>())!;
        using (var mineResponse = await user.GetAsync("/api/shooting-range/bookings/mine"))
        using (var mineDocument = JsonDocument.Parse(await mineResponse.Content.ReadAsStringAsync()))
        {
            var memberBooking = mineDocument.RootElement[0];
            var memberFields = memberBooking.EnumerateObject().Select(property => property.Name).ToArray();
            memberFields.Should().Contain("canCancel").And.Contain("cancellationMessage");
            memberFields.Should().NotContain("isNoShow").And.NotContain("noShowDate");
        }

        var pendingCount = await admin.GetFromJsonAsync<PendingBookingCountDto>(
            "/api/shooting-range/admin/bookings/pending-count");
        pendingCount!.Count.Should().Be(baselineCount + 1);

        user.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        using var missingCsrf = await user.PostAsync(
            $"/api/shooting-range/bookings/{booking.Id}/cancel",
            null);
        missingCsrf.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        await SetCsrfAsync(user);
        using var cancelled = await user.PostAsync(
            $"/api/shooting-range/bookings/{booking.Id}/cancel",
            null);
        cancelled.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await user.GetFromJsonAsync<ShootingRangeBooking[]>("/api/shooting-range/bookings/mine"))!
            .Single(item => item.Id == booking.Id).Status.Should().Be(ShootingRangeBookingStatus.Cancelled);
        (await admin.GetFromJsonAsync<PendingBookingCountDto>(
            "/api/shooting-range/admin/bookings/pending-count"))!.Count.Should().Be(baselineCount);

        await SetCsrfAsync(user);
        using var repeated = await user.PostAsync(
            $"/api/shooting-range/bookings/{booking.Id}/cancel",
            null);
        repeated.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Normal_user_cannot_admin_but_can_discover_book_and_receive_conflict()
    {
        await using var factory = new Factory();
        using var client = await LoginAsync(factory, false);
        using var scope = factory.Services.CreateScope();
        var repositories = scope.ServiceProvider.GetRequiredService<IShootingRangeRepositorySet>();
        await repositories.Bays.InsertAsync(new() { Id = "bay-1", Code = "01" });
        using var forbidden = await client.GetAsync("/api/shooting-range/admin/users");
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        using var forbiddenTypes = await client.GetAsync("/api/shooting-range/admin/mechanism-types");
        forbiddenTypes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        using var forbiddenPolicy = await client.GetAsync("/api/shooting-range/admin/booking-policy");
        forbiddenPolicy.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        using var forbiddenAlerts = await client.GetAsync("/api/shooting-range/admin/bookings/no-show-alerts");
        forbiddenAlerts.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        using var forbiddenHistory = await client.GetAsync("/api/shooting-range/admin/bookings/history?date=2030-01-12");
        forbiddenHistory.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        using var forbiddenReport = await client.GetAsync("/api/shooting-range/admin/reports/bookings?userId=approved");
        forbiddenReport.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        using var forbiddenAttendance = await client.PostAsJsonAsync(
            "/api/shooting-range/admin/bookings/missing/attendance",
            new BookingAttendanceRequest(true));
        forbiddenAttendance.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        using var forbiddenCount = await client.GetAsync("/api/shooting-range/admin/bookings/pending-count");
        forbiddenCount.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(7));
        while (date.DayOfWeek != DayOfWeek.Saturday) date = date.AddDays(1);
        var sessions = await client.GetFromJsonAsync<SessionsDto>($"/api/shooting-range/sessions?date={date:yyyy-MM-dd}");
        sessions!.Sessions.Select(session => session.PeriodKey).Should().Equal("morning", "afternoon");
        await SetCsrfAsync(client);
        var booking = new BookingRequest("bay-1", date, "morning", "test request");
        using var created = await client.PostAsJsonAsync("/api/shooting-range/bookings", booking);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await created.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("creationDateTime").ValueKind.Should().Be(JsonValueKind.String);
        body.GetProperty("status").GetInt32().Should().Be(0);
        using var conflict = await client.PostAsJsonAsync("/api/shooting-range/bookings", booking);
        conflict.StatusCode.Should().Be(HttpStatusCode.Conflict);
        using var invalid = await client.PostAsJsonAsync("/api/shooting-range/bookings", booking with { PeriodKey = "09:00" });
        invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var missing = await client.PostAsJsonAsync("/api/shooting-range/bookings", booking with { BayId = "missing" });
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Login_requires_prelogin_csrf_and_refresh_after_identity_change()
    {
        await using var factory = new Factory();
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var missing = await client.PostAsJsonAsync("/api/shooting-range/auth/login", new ShootingRangeLoginRequest("unknown", Password));
        missing.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var authenticated = await LoginAsync(factory, false, keepPreloginToken: true);
        using var withoutToken = await authenticated.PostAsync("/api/shooting-range/auth/logout", null);
        withoutToken.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await SetCsrfAsync(authenticated);
        using var logout = await authenticated.PostAsync("/api/shooting-range/auth/logout", null);
        logout.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Csrf_accepts_https_forwarded_by_the_app_service_proxy()
    {
        await using var factory = new Factory();
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("http://localhost") });
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/shooting-range/csrf");
        request.Headers.Add("X-Forwarded-Proto", "https");

        using var response = await client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.GetValues("Set-Cookie").Should().ContainSingle(cookie => cookie.Contains("Secure", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task New_passwords_require_seven_characters_for_password_change_and_reset()
    {
        await using var factory = new Factory();
        using var user = await LoginAsync(factory, false);
        await SetCsrfAsync(user);
        using var rejectedChange = await user.PostAsJsonAsync("/api/shooting-range/auth/password", new PasswordChangeRequest(Password, "123456"));
        rejectedChange.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var acceptedChange = await user.PostAsJsonAsync("/api/shooting-range/auth/password", new PasswordChangeRequest(Password, "1234567"));
        acceptedChange.StatusCode.Should().Be(HttpStatusCode.NoContent);

        using var admin = await LoginAsync(factory, true, username: "administrator");
        await SetCsrfAsync(admin);
        using var rejectedReset = await admin.PostAsJsonAsync("/api/shooting-range/admin/users/account/password", new AdminPasswordResetRequest("123456"));
        rejectedReset.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var acceptedReset = await admin.PostAsJsonAsync("/api/shooting-range/admin/users/account/password", new AdminPasswordResetRequest("1234567"));
        acceptedReset.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Login_is_throttled_with_generic_failure()
    {
        await using var factory = new Factory();
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        await SetCsrfAsync(client);
        for (var attempt = 0; attempt < 10; attempt++)
        {
            using var rejected = await client.PostAsJsonAsync("/api/shooting-range/auth/login", new ShootingRangeLoginRequest("unknown", Password));
            rejected.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }
        using var throttled = await client.PostAsJsonAsync("/api/shooting-range/auth/login", new ShootingRangeLoginRequest("unknown", Password));
        throttled.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Logout_revokes_replayed_cookie()
    {
        await using var factory = new Factory();
        using var client = await LoginAsync(factory, false);
        using var replay = await ReplayAsync(factory, client);
        await SetCsrfAsync(client);
        using var logout = await client.PostAsync("/api/shooting-range/auth/logout", null);
        logout.StatusCode.Should().Be(HttpStatusCode.NoContent);
        using var restored = await replay.GetAsync("/api/shooting-range/auth/session");
        restored.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Expired_sessions_and_legacy_cookies_require_reauthentication(bool legacy)
    {
        await using var factory = new Factory();
        using var client = await LoginAsync(factory, false);
        using var replay = await ReplayAsync(factory, client, includeSession: !legacy);
        if (!legacy)
        {
            using var scope = factory.Services.CreateScope();
            var repositories = scope.ServiceProvider.GetRequiredService<IShootingRangeRepositorySet>();
            var session = (await repositories.LocalSessions.GetAllAsync()).Single();
            await repositories.LocalSessions.ReplaceAsync(session with { ExpiresUtc = DateTime.UtcNow.AddMinutes(-1) });
        }
        using var rejected = await replay.GetAsync("/api/shooting-range/messages");
        rejected.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Forced_change_session_can_logout_before_changing_password()
    {
        await using var factory = new Factory();
        using var client = await LoginAsync(factory, false);
        using var scope = factory.Services.CreateScope();
        var repositories = scope.ServiceProvider.GetRequiredService<IShootingRangeRepositorySet>();
        var user = await repositories.Users.GetAsync("account");
        await repositories.Users.ReplaceAsync(user! with { ForcePasswordChange = true });
        await SetCsrfAsync(client);
        using var logout = await client.PostAsync("/api/shooting-range/auth/logout", null);
        logout.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await repositories.LocalSessions.GetAllAsync()).Single().Revoked.Should().BeTrue();
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void Deployed_host_rejects_mock_before_resolving_storage(string environment)
    {
        using var factory = new Factory(enableInMemoryDb: false, useMock: true, environment: environment);
        Action start = () => factory.CreateClient();
        start.Should().Throw<InvalidOperationException>().WithMessage("*mock storage*");
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void Deployed_host_rejects_in_memory_database_before_resolving_storage(string environment)
    {
        using var factory = new Factory(environment: environment);
        Action start = () => factory.CreateClient();
        start.Should().Throw<InvalidOperationException>().WithMessage("*in-memory database*");
    }

    [Fact]
    public void Sql_server_mode_requires_connection_configuration()
    {
        using var factory = new Factory(enableInMemoryDb: false);
        Action start = () => factory.CreateClient();
        start.Should().Throw<InvalidOperationException>()
            .WithMessage("*ShootingRangeDatabase:ConnectionString*");
    }

    [Theory]
    [InlineData("/api/shooting-range/auth/session")]
    [InlineData("/api/shooting-range/bookings/mine")]
    [InlineData("/api/shooting-range/messages")]
    public async Task Disabled_account_is_rejected_on_all_authenticated_reads(string path)
    {
        await using var factory = new Factory();
        using var client = await LoginAsync(factory, false);
        using var scope = factory.Services.CreateScope();
        var repositories = scope.ServiceProvider.GetRequiredService<IShootingRangeRepositorySet>();
        var user = await repositories.Users.GetAsync("account");
        await repositories.Users.ReplaceAsync(user! with { Status = ShootingRangeAccountStatus.Disabled });
        using var rejected = await client.GetAsync(path);
        rejected.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Demoted_admin_loses_admin_and_other_users_messages_immediately()
    {
        await using var factory = new Factory();
        using var client = await LoginAsync(factory, true);
        using var scope = factory.Services.CreateScope();
        var repositories = scope.ServiceProvider.GetRequiredService<IShootingRangeRepositorySet>();
        await repositories.Users.InsertAsync(new()
        {
            Id = "another-user",
            Username = "another-user",
            Status = ShootingRangeAccountStatus.Approved
        });
        await repositories.Threads.InsertAsync(new() { Id = "private", UserId = "another-user", Subject = "private" });
        var user = await repositories.Users.GetAsync("account");
        await repositories.Users.ReplaceAsync(user! with { IsAdmin = false });
        using var rejected = await client.GetAsync("/api/shooting-range/admin/users");
        rejected.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await client.GetFromJsonAsync<ShootingRangeThread[]>("/api/shooting-range/messages"))!.Should().BeEmpty();
    }

    [Fact]
    public async Task Message_status_decisions_require_admin_and_csrf_and_can_be_corrected()
    {
        await using var factory = new Factory();
        using var member = await LoginAsync(factory, false);
        using var admin = await LoginAsync(factory, true, username: "administrator");
        using var scope = factory.Services.CreateScope();
        var repositories = scope.ServiceProvider.GetRequiredService<IShootingRangeRepositorySet>();
        var thread = await repositories.Threads.InsertAsync(new()
        {
            Id = "message-request",
            UserId = "account",
            Subject = "Portal request",
            Messages = [new("account", false, "Please help", DateTime.UtcNow)]
        });

        var memberList = await member.GetFromJsonAsync<ShootingRangeThread[]>("/api/shooting-range/messages");
        memberList.Should().ContainSingle(item => item.Id == thread.Id);
        using var forbidden = await member.PostAsJsonAsync(
            $"/api/shooting-range/admin/messages/{thread.Id}/status",
            new ThreadStatusDecisionRequest(ShootingRangeThreadStatus.InProgress));
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        using var noCsrf = await admin.PostAsJsonAsync(
            $"/api/shooting-range/admin/messages/{thread.Id}/status",
            new ThreadStatusDecisionRequest(ShootingRangeThreadStatus.InProgress));
        noCsrf.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        await SetCsrfAsync(admin);
        using var missing = await admin.PostAsJsonAsync(
            $"/api/shooting-range/admin/messages/{thread.Id}/status",
            new { });
        missing.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var pending = await admin.PostAsJsonAsync(
            $"/api/shooting-range/admin/messages/{thread.Id}/status",
            new ThreadStatusDecisionRequest(ShootingRangeThreadStatus.Pending));
        pending.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        foreach (var status in new[]
        {
            ShootingRangeThreadStatus.InProgress,
            ShootingRangeThreadStatus.Completed,
            ShootingRangeThreadStatus.Refused,
            ShootingRangeThreadStatus.InProgress
        })
        {
            using var updated = await admin.PostAsJsonAsync(
                $"/api/shooting-range/admin/messages/{thread.Id}/status",
                new ThreadStatusDecisionRequest(status));
            updated.StatusCode.Should().Be(HttpStatusCode.OK);
            (await updated.Content.ReadFromJsonAsync<ShootingRangeThread>())!.Status.Should().Be(status);
        }

        using var notFound = await admin.PostAsJsonAsync(
            "/api/shooting-range/admin/messages/missing/status",
            new ThreadStatusDecisionRequest(ShootingRangeThreadStatus.Completed));
        notFound.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var persisted = await repositories.Threads.GetAsync(thread.Id);
        persisted!.Status.Should().Be(ShootingRangeThreadStatus.InProgress);
        persisted.Messages.Should().BeEquivalentTo(thread.Messages);
    }

    [Fact]
    public async Task Password_change_invalidates_other_sessions_and_renews_current_session()
    {
        await using var factory = new Factory();
        using var first = await LoginAsync(factory, false);
        using var oldCookie = await ReplayAsync(factory, first);
        using var second = await LoginAsync(factory, false, insert: false);
        await SetCsrfAsync(first);
        using var changed = await first.PostAsJsonAsync("/api/shooting-range/auth/password", new PasswordChangeRequest(Password, "new-test-password-123"));
        changed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        await SetCsrfAsync(first);
        using var renewed = await first.GetAsync("/api/shooting-range/auth/session");
        renewed.StatusCode.Should().Be(HttpStatusCode.OK);
        using var rejected = await second.GetAsync("/api/shooting-range/bookings/mine");
        rejected.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using var replayRejected = await oldCookie.GetAsync("/api/shooting-range/auth/session");
        replayRejected.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Admin_reset_invalidates_sessions_and_forced_change_allows_only_recovery()
    {
        await using var factory = new Factory();
        using var target = await LoginAsync(factory, false);
        using var admin = await LoginAsync(factory, true, username: "administrator");
        await SetCsrfAsync(admin);
        using var reset = await admin.PostAsJsonAsync("/api/shooting-range/admin/users/account/password", new AdminPasswordResetRequest(Password));
        reset.StatusCode.Should().Be(HttpStatusCode.NoContent);
        using var stale = await target.GetAsync("/api/shooting-range/auth/session");
        stale.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using var forced = await LoginAsync(factory, false, insert: false);
        (await forced.GetFromJsonAsync<AccountDto>("/api/shooting-range/auth/session"))!.ForcePasswordChange.Should().BeTrue();
        foreach (var path in new[] { "bookings/mine", "messages", "config", "sessions?date=2030-01-12", "availability?date=2030-01-12", "friends" })
        {
            using var forbidden = await forced.GetAsync("/api/shooting-range/" + path);
            forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
        await SetCsrfAsync(forced);
        using var changed = await forced.PostAsJsonAsync("/api/shooting-range/auth/password", new PasswordChangeRequest(Password, "replacement-test-123"));
        changed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        await SetCsrfAsync(forced);
        using var permitted = await forced.GetAsync("/api/shooting-range/messages");
        permitted.StatusCode.Should().Be(HttpStatusCode.OK);
        using var logout = await forced.PostAsync("/api/shooting-range/auth/logout", null);
        logout.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    private static async Task<HttpClient> ReplayAsync(Factory factory, HttpClient client, bool includeSession = true)
    {
        var session = await client.GetFromJsonAsync<AccountDto>("/api/shooting-range/auth/session");
        session.Should().NotBeNull();
        using var scope = factory.Services.CreateScope();
        var repositories = scope.ServiceProvider.GetRequiredService<IShootingRangeRepositorySet>();
        var localSession = (await repositories.LocalSessions.GetAllAsync()).Single(session => session.UserId == "account" && !session.Revoked);
        var user = await repositories.Users.GetAsync("account");
        var principal = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity([
            new(System.Security.Claims.ClaimTypes.NameIdentifier, user!.Id),
            new(System.Security.Claims.ClaimTypes.Role, user.IsAdmin ? "admin" : "user"),
            new(ShootingRangeSessions.TenantClaim, localSession.TenantId),
            new(ShootingRangeSessions.SessionClaim, localSession.Id)
        ], Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme));
        if (!includeSession) ((System.Security.Claims.ClaimsIdentity)principal.Identity!).RemoveClaim(principal.FindFirst(ShootingRangeSessions.SessionClaim)!);
        var options = factory.Services.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions>>().Get("Cookies");
        var ticket = new Microsoft.AspNetCore.Authentication.AuthenticationTicket(principal, new() { ExpiresUtc = new DateTimeOffset(localSession.ExpiresUtc) }, "Cookies");
        var replay = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        replay.DefaultRequestHeaders.Add("Cookie", "shooting_range_auth=" + options.TicketDataFormat.Protect(ticket));
        return replay;
    }

    private static async Task<HttpClient> LoginAsync(Factory factory, bool admin, bool insert = true, string username = "account", bool keepPreloginToken = false)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var hash = PasswordHashing.HashPassword(Password, out var salt);
        if (insert)
        {
            using var scope = factory.Services.CreateScope();
            var repositories = scope.ServiceProvider.GetRequiredService<IShootingRangeRepositorySet>();
            await repositories.Users.InsertAsync(new() { Id = username, Username = username, PasswordHash = $"{hash}:{salt}", Status = ShootingRangeAccountStatus.Approved, IsAdmin = admin });
        }
        await SetCsrfAsync(client);
        using var login = await client.PostAsJsonAsync("/api/shooting-range/auth/login", new ShootingRangeLoginRequest(username, Password));
        login.StatusCode.Should().Be(HttpStatusCode.OK);
        if (!keepPreloginToken) client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        return client;
    }

    private static async Task SetCsrfAsync(HttpClient client)
    {
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/shooting-range/csrf");
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
    }

    private sealed class Factory : WebApplicationFactory<ShootingRangeController>
    {
        private readonly bool enableInMemoryDb;
        private readonly bool useMock;
        private readonly bool enableSwagger;
        private readonly string environment;
        private readonly string inMemoryDatabaseName = $"ShootingRange-{Guid.NewGuid():N}";
        public string? InMemoryAdminPassword { get; }

        public Factory(
            bool enableInMemoryDb = true,
            bool useMock = false,
            string environment = "Test",
            bool seedInMemoryAdmin = false,
            bool enableSwagger = false)
        {
            this.enableInMemoryDb = enableInMemoryDb;
            this.useMock = useMock;
            this.enableSwagger = enableSwagger;
            this.environment = environment;
            InMemoryAdminPassword = seedInMemoryAdmin ? Guid.NewGuid().ToString("N") : null;
        }

        public new HttpClient CreateClient() => CreateClient(new WebApplicationFactoryClientOptions());

        public new HttpClient CreateClient(WebApplicationFactoryClientOptions options)
        {
            var client = base.CreateClient(options);
            client.DefaultRequestHeaders.Add("X-Shooting-Range", "test-range");
            return client;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(environment);
            builder.UseSetting("FeatureManagement:UseMock", useMock.ToString());
            builder.UseSetting("FeatureManagement:EnableInMemoryDb", enableInMemoryDb.ToString());
            builder.UseSetting("FeatureManagement:EnableKeyVault", "false");
            builder.UseSetting("FeatureManagement:EnableSwagger", enableSwagger.ToString());
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["FeatureManagement:UseMock"] = useMock.ToString(),
                ["FeatureManagement:EnableInMemoryDb"] = enableInMemoryDb.ToString(),
                ["FeatureManagement:EnableKeyVault"] = "false",
                ["FeatureManagement:EnableSwagger"] = enableSwagger.ToString(),
                ["ShootingRange:InMemoryAdminPassword"] = InMemoryAdminPassword,
                ["ShootingRange:LocalTenantSlug"] = "test-range",
                ["ShootingRange:LocalTenantOrigin"] = Origin,
                ["ShootingRange:LocalTenantId"] = "test-range-id",
                ["ShootingRange:TestTenantId"] = "test-range-id",
                ["ShootingRange:ManagementKey"] = "test-management-key-long-enough-for-tests-123456",
                ["ShootingRangeDatabase:ConnectionString"] = null,
                ["Logging:LogLevel:Default"] = "Error"
            }));
            if (enableInMemoryDb)
            {
                builder.ConfigureTestServices(services =>
                {
                    services.RemoveAll<ShootingRangeDbContext>();
                    services.RemoveAll<DbContextOptions<ShootingRangeDbContext>>();
                    services.AddDbContext<ShootingRangeDbContext>(options =>
                        options.UseInMemoryDatabase(inMemoryDatabaseName));
                });
            }
        }
    }
}