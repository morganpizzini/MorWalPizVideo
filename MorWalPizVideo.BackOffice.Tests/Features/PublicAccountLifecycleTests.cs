using System.Net;
using Microsoft.Extensions.DependencyInjection;
using MorWalPizVideo.BackOffice.Tests.Infrastructure;
using MorWalPizVideo.Domain.Accounts;
using MorWalPizVideo.Domain.Scenarios;
using MorWalPizVideo.Models.Constraints;
using MorWalPizVideo.Models.Models;
using MorWalPizVideo.Models.Models.Travel;
using MorWalPizVideo.Models.Models.Workshop;
using MorWalPizVideo.Server.Models;
using MorWalPizVideo.Server.Services.Interfaces;

namespace MorWalPizVideo.BackOffice.Tests.Features;

public sealed class PublicAccountLifecycleTests(BackOfficeWebApplicationFactory factory)
    : IClassFixture<BackOfficeWebApplicationFactory>
{
    [Fact]
    public async Task Delete_removes_private_data_and_anonymizes_shared_contributions()
    {
        var scenario = factory.Services.GetRequiredService<IMockScenario>();
        var accountId = MongoDB.Bson.ObjectId.GenerateNewId().ToString();
        var account = new PublicAccount
        {
            Id = accountId,
            Username = $"user-{accountId}",
            NormalizedUsername = $"USER-{accountId}",
            Email = $"{accountId}@example.test",
            NormalizedEmail = $"{accountId}@EXAMPLE.TEST",
            DisplayName = "Private Display Name"
        };
        var comment = new BlogComment
        {
            Id = MongoDB.Bson.ObjectId.GenerateNewId().ToString(),
            AccountId = accountId,
            DisplayName = account.DisplayName,
            Body = "A shared comment"
        };
        var intention = new TravelIntention
        {
            Id = MongoDB.Bson.ObjectId.GenerateNewId().ToString(),
            AccountId = accountId,
            MatchId = "shared-match"
        };
        var review = new TravelPlaceReview
        {
            Id = MongoDB.Bson.ObjectId.GenerateNewId().ToString(),
            AccountId = accountId,
            PlaceId = "shared-place",
            Comment = "A shared review",
            Rating = 5
        };
        var reservationEvent = new ReservationEvent
        {
            Id = MongoDB.Bson.ObjectId.GenerateNewId().ToString(),
            Requests =
            [
                new ReservationEventRequest { Id = "private-request", AccountId = accountId },
                new ReservationEventRequest { Id = "other-request", AccountId = "other-account" }
            ]
        };

        scenario.Add(DbCollections.PublicAccounts, account);
        scenario.Add(DbCollections.WorkshopFirearms, new Firearm
        {
            Id = MongoDB.Bson.ObjectId.GenerateNewId().ToString(),
            AccountId = accountId,
            Manufacturer = "Private"
        });
        scenario.Add(DbCollections.BlogComments, comment);
        scenario.Add(DbCollections.TravelIntentions, intention);
        scenario.Add(DbCollections.TravelPlaceReviews, review);
        scenario.Add(DbCollections.ReservationEvents, reservationEvent);
        scenario.Add(DbCollections.Feedback, new Feedback
        {
            Id = MongoDB.Bson.ObjectId.GenerateNewId().ToString(),
            ReporterAccountId = accountId,
            Description = "Private feedback"
        });
        scenario.Add(DbCollections.PublicAccountSessions, new PublicAccountSession
        {
            Id = MongoDB.Bson.ObjectId.GenerateNewId().ToString(),
            AccountId = accountId,
            TokenHash = Guid.NewGuid().ToString("N"),
            ExpiresAt = DateTime.UtcNow.AddHours(1)
        });

        using var client = factory.CreateClientWithPermissions(AuthorizationPermissionKeys.PublicAccountsDelete);
        var response = await client.DeleteAsync($"/api/publicaccounts/{accountId}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.DoesNotContain(scenario.Read<PublicAccount>(DbCollections.PublicAccounts), item => item.Id == accountId);
        Assert.DoesNotContain(scenario.Read<Firearm>(DbCollections.WorkshopFirearms), item => item.AccountId == accountId);
        Assert.DoesNotContain(scenario.Read<TravelIntention>(DbCollections.TravelIntentions), item => item.AccountId == accountId);
        Assert.DoesNotContain(scenario.Read<Feedback>(DbCollections.Feedback), item => item.ReporterAccountId == accountId);
        Assert.DoesNotContain(scenario.Read<PublicAccountSession>(DbCollections.PublicAccountSessions), item => item.AccountId == accountId);

        var retainedComment = Assert.Single(scenario.Read<BlogComment>(DbCollections.BlogComments), item => item.Id == comment.Id);
        Assert.Equal("anonymous", retainedComment.AccountId);
        Assert.Equal("Anonymous", retainedComment.DisplayName);
        Assert.Equal(comment.Body, retainedComment.Body);

        var retainedReview = Assert.Single(scenario.Read<TravelPlaceReview>(DbCollections.TravelPlaceReviews), item => item.Id == review.Id);
        Assert.StartsWith("anonymous:", retainedReview.AccountId);
        Assert.Equal(review.Comment, retainedReview.Comment);
        Assert.Equal(review.Rating, retainedReview.Rating);

        var retainedEvent = Assert.Single(scenario.Read<ReservationEvent>(DbCollections.ReservationEvents), item => item.Id == reservationEvent.Id);
        Assert.Collection(retainedEvent.Requests, request => Assert.Equal("other-account", request.AccountId));
        using var viewer = factory.CreateClientWithPermissions(AuthorizationPermissionKeys.PublicAccountsView);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await viewer.DeleteAsync($"/api/publicaccounts/{accountId}")).StatusCode);
    }

    [Fact]
    public async Task Disable_requires_its_own_permission_and_is_idempotent()
    {
        var scenario = factory.Services.GetRequiredService<IMockScenario>();
        var accountId = MongoDB.Bson.ObjectId.GenerateNewId().ToString();
        scenario.Add(DbCollections.PublicAccounts, new PublicAccount
        {
            Id = accountId,
            Username = $"user-{accountId}",
            NormalizedUsername = $"USER-{accountId}",
            Email = $"{accountId}@example.test",
            NormalizedEmail = $"{accountId}@EXAMPLE.TEST"
        });
        var sessionToken = Guid.NewGuid().ToString("N");
        scenario.Add(DbCollections.PublicAccountSessions, new PublicAccountSession
        {
            Id = MongoDB.Bson.ObjectId.GenerateNewId().ToString(),
            AccountId = accountId,
            TokenHash = PublicAccountService.HashToken(sessionToken),
            ExpiresAt = DateTime.UtcNow.AddHours(1)
        });
        var accountService = factory.Services.GetRequiredService<IPublicAccountService>();
        Assert.NotNull(await accountService.ValidateSessionAsync(sessionToken));

        using var viewer = factory.CreateClientWithPermissions(AuthorizationPermissionKeys.PublicAccountsView);
        var denied = await viewer.PostAsync($"/api/publicaccounts/{accountId}/disable", content: null);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        using var manager = factory.CreateClientWithPermissions(AuthorizationPermissionKeys.PublicAccountsDisable);
        var first = await manager.PostAsync($"/api/publicaccounts/{accountId}/disable", content: null);
        var second = await manager.PostAsync($"/api/publicaccounts/{accountId}/disable", content: null);

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, second.StatusCode);
        var disabled = Assert.Single(scenario.Read<PublicAccount>(DbCollections.PublicAccounts), item => item.Id == accountId);
        Assert.False(disabled.IsActive);
        Assert.Equal(1, disabled.SecurityVersion);
        Assert.Null(await accountService.ValidateSessionAsync(sessionToken));
    }
}
