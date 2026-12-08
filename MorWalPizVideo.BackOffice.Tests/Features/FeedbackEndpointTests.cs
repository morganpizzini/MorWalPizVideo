using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using MorWalPiz.Contracts.Contracts;
using MorWalPizVideo.BackOffice.Tests.Infrastructure;
using MorWalPizVideo.Domain.Interfaces;
using MorWalPizVideo.Domain.Feedback;
using MorWalPizVideo.Models.Constraints;
using MorWalPizVideo.Models.Models;
using MorWalPizVideo.Server.Services.Interfaces;

namespace MorWalPizVideo.BackOffice.Tests.Features;

[Trait("Category", "TestGroup:Feedback")]
public sealed class FeedbackEndpointTests : IClassFixture<ServerApiWebApplicationFactory>
{
    private readonly ServerApiWebApplicationFactory factory;

    public FeedbackEndpointTests(ServerApiWebApplicationFactory factory) => this.factory = factory;

    [Fact]
    public async Task Intake_requires_csrf_and_accepts_anonymous_submission_without_caching()
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        var request = NewSubmission();

        var withoutCsrf = await client.PostAsJsonAsync("/api/v1/feedback", request);
        var csrf = await client.GetFromJsonAsync<PublicAccountCsrfContract>("/api/v1/account/csrf");
        using var submission = new HttpRequestMessage(HttpMethod.Post, "/api/v1/feedback")
        {
            Content = JsonContent.Create(request)
        };
        submission.Headers.Add("X-CSRF-TOKEN", csrf!.Token);

        var accepted = await client.SendAsync(submission);

        Assert.Equal(HttpStatusCode.Forbidden, withoutCsrf.StatusCode);
        Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
        Assert.Contains("no-store", accepted.Headers.CacheControl?.ToString());
        var receipt = await accepted.Content.ReadFromJsonAsync<FeedbackReceiptContract>();
        Assert.NotNull(receipt);
        Assert.False(receipt.Authenticated);
    }

    [Fact]
    public async Task System_diagnostic_is_stored_without_user_attribution_or_public_inbox_visibility()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var feedbackService = scope.ServiceProvider.GetRequiredService<FeedbackService>();
        var repository = scope.ServiceProvider.GetRequiredService<IFeedbackRepository>();

        var feedback = await feedbackService.RecordSystemDiagnosticAsync(new FeedbackDiagnosticDetails
        {
            Kind = "ServerApiMongo",
            ExceptionType = "MongoCommandException",
            ErrorCode = 2,
            HttpMethod = "GET",
            RouteTemplate = "api/v1/workshop/recipes/{recipeId}/journal",
            TraceId = "trace-system-test"
        });

        Assert.Equal(FeedbackSources.System, feedback.Source);
        Assert.Null(feedback.ReporterAccountId);
        Assert.Null(feedback.ReporterUsername);
        Assert.Equal("System", feedback.Application);
        Assert.Equal(2, feedback.Diagnostic?.ErrorCode);
        Assert.Empty(await repository.ListForReporterAsync(
            "test-account",
            1,
            20,
            DateTime.UtcNow));
    }

    [Fact]
    public async Task Authenticated_intake_records_attribution_and_replays_only_the_complete_payload()
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        var csrf = await client.GetFromJsonAsync<PublicAccountCsrfContract>("/api/v1/account/csrf");
        var registration = new PublicAccountRegistrationRequest
        {
            Site = "workshop",
            Username = $"feedback{Guid.NewGuid():N}"[..16],
            Email = $"{Guid.NewGuid():N}@example.test",
            Password = "A-strong-password-123",
            DisplayName = "Feedback Reporter",
            TermsAccepted = true,
            PrivacyNoticeAcknowledged = true
        };
        using var accountRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/accounts")
        {
            Content = JsonContent.Create(registration)
        };
        accountRequest.Headers.Add("X-CSRF-TOKEN", csrf!.Token);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(accountRequest)).StatusCode);
        await PublicAccountTestFlow.ConfirmAndLoginAsync(factory, client, registration, csrf);

        var request = NewSubmission();
        using var firstRequest = FeedbackRequest(request, csrf.Token);
        var first = await client.SendAsync(firstRequest);
        using var replayRequest = FeedbackRequest(request, csrf.Token);
        var replay = await client.SendAsync(replayRequest);
        var changed = request with
        {
            Context = request.Context with { ComponentKey = "different-component" }
        };
        using var conflictRequest = FeedbackRequest(changed, csrf.Token);
        var conflict = await client.SendAsync(conflictRequest);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        var firstReceipt = await first.Content.ReadFromJsonAsync<FeedbackReceiptContract>();
        var replayReceipt = await replay.Content.ReadFromJsonAsync<FeedbackReceiptContract>();
        Assert.True(firstReceipt!.Authenticated);
        Assert.Equal(firstReceipt.Id, replayReceipt!.Id);
        Assert.Equal(1, (await factory.Services.GetRequiredService<IFeedbackRepository>()
            .GetAsync(firstReceipt.Id, DateTime.UtcNow))!.SeenRevision);
    }

    [Fact]
    public async Task Workshop_feedback_is_owner_scoped_unread_only_after_status_changes_and_acknowledged_by_displayed_revision()
    {
        using var anonymous = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/feedback/mine")).StatusCode);

        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        var csrf = await client.GetFromJsonAsync<PublicAccountCsrfContract>("/api/v1/account/csrf");
        var registration = new PublicAccountRegistrationRequest
        {
            Site = "workshop",
            Username = $"feedback{Guid.NewGuid():N}"[..16],
            Email = $"{Guid.NewGuid():N}@example.test",
            Password = "A-strong-password-123",
            DisplayName = "Feedback Reporter",
            TermsAccepted = true,
            PrivacyNoticeAcknowledged = true
        };
        using var accountRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/accounts")
        {
            Content = JsonContent.Create(registration)
        };
        accountRequest.Headers.Add("X-CSRF-TOKEN", csrf!.Token);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(accountRequest)).StatusCode);
        await PublicAccountTestFlow.ConfirmAndLoginAsync(factory, client, registration, csrf);
        var account = await factory.Services.GetRequiredService<IPublicAccountRepository>()
            .FindByUsernameAsync(registration.Username.ToUpperInvariant());
        Assert.NotNull(account);

        var own = await AddFeedbackAsync(reporterAccountId: account.Id);
        var legacy = await AddFeedbackAsync(reporterAccountId: account.Id, revision: 2);
        var anotherUsers = await AddFeedbackAsync(reporterAccountId: "another-account", revision: 2);
        var anonymousReport = await AddFeedbackAsync(reporterAccountId: null, revision: 2);
        var expired = await AddFeedbackAsync(
            expiresAtUtc: DateTime.UtcNow.AddMinutes(-1), reporterAccountId: account.Id, revision: 2);

        var pageResponse = await client.GetAsync("/api/v1/feedback/mine");
        var page = await pageResponse.Content.ReadFromJsonAsync<WorkshopFeedbackPageContract>();
        var summary = await client.GetFromJsonAsync<FeedbackUnreadSummaryContract>("/api/v1/feedback/mine/unread-summary");
        Assert.NotNull(page);
        Assert.Contains("no-store", pageResponse.Headers.CacheControl?.ToString());
        Assert.Equal(2, page.Total);
        Assert.Contains(page.Items, item => item.Id == own.Id && item.Revision == 1);
        Assert.Contains(page.Items, item => item.Id == legacy.Id && item.Revision == 2);
        Assert.DoesNotContain(page.Items, item => item.Id == anotherUsers.Id || item.Id == anonymousReport.Id || item.Id == expired.Id);
        Assert.Equal(1, summary!.UnreadCount);

        var repository = factory.Services.GetRequiredService<IFeedbackRepository>();
        using var noCsrfAck = new HttpRequestMessage(HttpMethod.Post, "/api/v1/feedback/mine/seen")
        {
            Content = JsonContent.Create(new AcknowledgeFeedbackSeenRequest
            {
                Items = [new FeedbackSeenRevisionRequest { Id = legacy.Id, DisplayedRevision = 2 }]
            })
        };
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(noCsrfAck)).StatusCode);

        using var legacyAck = AcknowledgeRequest(csrf.Token, legacy.Id, displayedRevision: 2);
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(legacyAck)).StatusCode);
        summary = await client.GetFromJsonAsync<FeedbackUnreadSummaryContract>("/api/v1/feedback/mine/unread-summary");
        Assert.Equal(0, summary!.UnreadCount);

        Assert.True(await repository.UpdateStatusAsync(
            own.Id, FeedbackStatus.Reviewing, own.Revision, DateTime.UtcNow, "admin", "Admin"));
        summary = await client.GetFromJsonAsync<FeedbackUnreadSummaryContract>("/api/v1/feedback/mine/unread-summary");
        Assert.Equal(1, summary!.UnreadCount);

        using var staleAck = AcknowledgeRequest(csrf.Token, own.Id, displayedRevision: 1);
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(staleAck)).StatusCode);
        summary = await client.GetFromJsonAsync<FeedbackUnreadSummaryContract>("/api/v1/feedback/mine/unread-summary");
        Assert.Equal(1, summary!.UnreadCount);

        using var foreignAck = new HttpRequestMessage(HttpMethod.Post, "/api/v1/feedback/mine/seen")
        {
            Content = JsonContent.Create(new AcknowledgeFeedbackSeenRequest
            {
                Items = [new FeedbackSeenRevisionRequest { Id = anotherUsers.Id, DisplayedRevision = 2 }]
            })
        };
        foreignAck.Headers.Add("X-CSRF-TOKEN", csrf.Token);
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(foreignAck)).StatusCode);
        Assert.Equal(1, (await repository.GetAsync(anotherUsers.Id, DateTime.UtcNow))!.SeenRevision ?? 1);

        using var currentAck = AcknowledgeRequest(csrf.Token, own.Id, displayedRevision: 2);
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(currentAck)).StatusCode);
        Assert.True(await repository.UpdateStatusAsync(
            own.Id, FeedbackStatus.Resolved, expectedRevision: 2, DateTime.UtcNow, "admin", "Admin"));
        summary = await client.GetFromJsonAsync<FeedbackUnreadSummaryContract>("/api/v1/feedback/mine/unread-summary");
        Assert.Equal(1, summary!.UnreadCount);

        using var delayedAck = AcknowledgeRequest(csrf.Token, own.Id, displayedRevision: 2);
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(delayedAck)).StatusCode);
        summary = await client.GetFromJsonAsync<FeedbackUnreadSummaryContract>("/api/v1/feedback/mine/unread-summary");
        Assert.Equal(1, summary!.UnreadCount);
    }

    private static HttpRequestMessage AcknowledgeRequest(string csrf, string id, long displayedRevision)
    {
        var message = new HttpRequestMessage(HttpMethod.Post, "/api/v1/feedback/mine/seen")
        {
            Content = JsonContent.Create(new AcknowledgeFeedbackSeenRequest
            {
                Items = [new FeedbackSeenRevisionRequest { Id = id, DisplayedRevision = displayedRevision }]
            })
        };
        message.Headers.Add("X-CSRF-TOKEN", csrf);
        return message;
    }

    private static HttpRequestMessage FeedbackRequest(SubmitFeedbackRequest request, string csrf)
    {
        var message = new HttpRequestMessage(HttpMethod.Post, "/api/v1/feedback")
        {
            Content = JsonContent.Create(request)
        };
        message.Headers.Add("X-CSRF-TOKEN", csrf);
        return message;
    }

    private static SubmitFeedbackRequest NewSubmission() => new()
    {
        RequestId = Guid.NewGuid().ToString(),
        Description = "The preview toolbar is difficult to discover.",
        Context = new FeedbackContextRequest
        {
            Application = "Workshop",
            PagePath = "https://example.test/workshop/preview",
            ComponentKey = "preview-toolbar",
            ClientRelease = "test",
            Language = "en",
            Timezone = "UTC",
            ViewportWidth = 1280,
            ViewportHeight = 720,
            Online = true
        }
    };

    private async Task<Feedback> AddFeedbackAsync(
        DateTime? expiresAtUtc = null,
        string? reporterAccountId = null,
        long revision = 1)
    {
        var now = DateTime.UtcNow;
        var feedback = new Feedback
        {
            Id = MongoDB.Bson.ObjectId.GenerateNewId().ToString(),
            RequestId = Guid.NewGuid().ToString(),
            Fingerprint = Guid.NewGuid().ToString("N"),
            Application = "Workshop",
            Description = "Seeded feedback",
            PagePath = "https://example.test/workshop",
            ReporterAccountId = reporterAccountId,
            Revision = revision,
            SeenRevision = revision == 1 ? 1 : null,
            CreationDateTime = now,
            UpdatedAtUtc = now,
            ExpiresAtUtc = expiresAtUtc ?? now.AddDays(90)
        };
        await factory.Services.GetRequiredService<IFeedbackRepository>().AddAsync(feedback);
        return feedback;
    }
}

[Trait("Category", "TestGroup:Feedback")]
public sealed class BackOfficeFeedbackEndpointTests : IClassFixture<BackOfficeWebApplicationFactory>
{
    private readonly BackOfficeWebApplicationFactory factory;

    public BackOfficeFeedbackEndpointTests(BackOfficeWebApplicationFactory factory) => this.factory = factory;

    [Fact]
    public async Task Same_status_admin_save_does_not_increment_feedback_revision()
    {
        var feedback = await AddFeedbackAsync();
        using var manager = factory.CreateClientWithPermissions(AuthorizationPermissionKeys.FeedbackManage);
        using var firstRequest = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/feedback/{feedback.Id}/status")
        {
            Content = JsonContent.Create(new UpdateFeedbackStatusRequest
            {
                Status = nameof(FeedbackStatus.Reviewing),
                ExpectedRevision = feedback.Revision
            })
        };
        Assert.Equal(HttpStatusCode.OK, (await manager.SendAsync(firstRequest)).StatusCode);

        using var sameStatusRequest = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/feedback/{feedback.Id}/status")
        {
            Content = JsonContent.Create(new UpdateFeedbackStatusRequest
            {
                Status = nameof(FeedbackStatus.Reviewing),
                ExpectedRevision = feedback.Revision + 1
            })
        };
        var response = await manager.SendAsync(sameStatusRequest);
        var updated = await response.Content.ReadFromJsonAsync<FeedbackItemContract>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(feedback.Revision + 1, updated!.Revision);
    }

    [Fact]
    public async Task Feedback_view_can_read_but_manage_is_required_for_status_and_delete()
    {
        var feedback = await AddFeedbackAsync();
        using var viewer = factory.CreateClientWithPermissions(AuthorizationPermissionKeys.FeedbackView);
        using var manager = factory.CreateClientWithPermissions(AuthorizationPermissionKeys.FeedbackManage);

        var detail = await viewer.GetAsync($"/api/v1/feedback/{feedback.Id}");
        using var statusRequest = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/feedback/{feedback.Id}/status")
        {
            Content = JsonContent.Create(new UpdateFeedbackStatusRequest
            {
                Status = nameof(FeedbackStatus.Reviewing),
                ExpectedRevision = feedback.Revision
            })
        };
        var viewerStatus = await viewer.SendAsync(statusRequest);

        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        Assert.Contains("no-store", detail.Headers.CacheControl?.ToString());
        Assert.Equal(HttpStatusCode.Forbidden, viewerStatus.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await manager.DeleteAsync($"/api/v1/feedback/{feedback.Id}")).StatusCode);
    }

    [Fact]
    public async Task Status_is_revision_checked_and_feedback_is_not_channel_scoped()
    {
        var feedback = await AddFeedbackAsync();
        using var manager = factory.CreateClientWithPermissions(AuthorizationPermissionKeys.FeedbackManage);
        manager.DefaultRequestHeaders.Remove("X-Channel-Id");
        manager.DefaultRequestHeaders.Add("X-Channel-Id", $"unrelated-{Guid.NewGuid():N}");

        var list = await manager.GetFromJsonAsync<FeedbackPageContract>("/api/v1/feedback");
        using var staleRequest = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/feedback/{feedback.Id}/status")
        {
            Content = JsonContent.Create(new UpdateFeedbackStatusRequest
            {
                Status = nameof(FeedbackStatus.Resolved),
                ExpectedRevision = feedback.Revision + 1
            })
        };
        var stale = await manager.SendAsync(staleRequest);
        using var currentRequest = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/feedback/{feedback.Id}/status")
        {
            Content = JsonContent.Create(new UpdateFeedbackStatusRequest
            {
                Status = nameof(FeedbackStatus.Resolved),
                ExpectedRevision = feedback.Revision
            })
        };
        var current = await manager.SendAsync(currentRequest);

        Assert.Contains(list!.Items, item => item.Id == feedback.Id);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(HttpStatusCode.OK, current.StatusCode);
        Assert.Contains("no-store", current.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task Expired_feedback_is_hidden_from_detail_status_and_delete()
    {
        var feedback = await AddFeedbackAsync(DateTime.UtcNow.AddMinutes(-1));
        using var manager = factory.CreateClientWithPermissions(AuthorizationPermissionKeys.FeedbackManage);

        var detail = await manager.GetAsync($"/api/v1/feedback/{feedback.Id}");
        using var statusRequest = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/feedback/{feedback.Id}/status")
        {
            Content = JsonContent.Create(new UpdateFeedbackStatusRequest
            {
                Status = nameof(FeedbackStatus.Dismissed),
                ExpectedRevision = feedback.Revision
            })
        };
        var status = await manager.SendAsync(statusRequest);
        var delete = await manager.DeleteAsync($"/api/v1/feedback/{feedback.Id}");

        Assert.Equal(HttpStatusCode.NotFound, detail.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, status.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
    }

    private async Task<Feedback> AddFeedbackAsync(
        DateTime? expiresAtUtc = null,
        string? reporterAccountId = null,
        long revision = 1)
    {
        var now = DateTime.UtcNow;
        var feedback = new Feedback
        {
            Id = MongoDB.Bson.ObjectId.GenerateNewId().ToString(),
            RequestId = Guid.NewGuid().ToString(),
            Fingerprint = Guid.NewGuid().ToString("N"),
            Application = "Workshop",
            Description = "Seeded feedback",
            PagePath = "https://example.test/workshop",
            ReporterAccountId = reporterAccountId,
            Revision = revision,
            SeenRevision = revision == 1 ? 1 : null,
            CreationDateTime = now,
            UpdatedAtUtc = now,
            ExpiresAtUtc = expiresAtUtc ?? now.AddDays(90)
        };
        await factory.Services.GetRequiredService<IFeedbackRepository>().AddAsync(feedback);
        return feedback;
    }
}
