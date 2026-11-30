using MorWalPizVideo.Domain.Interfaces;
using MorWalPizVideo.Domain.Accounts;
using MorWalPizVideo.Domain.Scenarios;
using MorWalPizVideo.Domain.Travel;
using MorWalPizVideo.Models.Constraints;
using MorWalPizVideo.Models.Models;
using MorWalPizVideo.Models.Models.Travel;
using MorWalPizVideo.Server.Services.Interfaces;

namespace MorWalPizVideo.BackOffice.Tests.Features;

[Trait("Category", "TestGroup:ServerAPI")]
public sealed class TravelServiceTests
{
    [Fact]
    public async Task Board_shares_opted_in_owners_contacts_with_active_attendees_without_reciprocal_sharing()
    {
        var (service, scenario) = CreateService();
        AddAccount(scenario, "viewer", false);
        AddAccount(scenario, "owner", true);
        AddIntention(scenario, "viewer");
        AddIntention(scenario, "owner");

        var board = await service.GetBoardAsync("viewer", "match", CancellationToken.None);

        var owner = Assert.Single(board, entry => entry.Intention.AccountId == "owner");
        Assert.Equal("owner-handle", Assert.Single(owner.ContactHandles!).Handle);
        Assert.Null(Assert.Single(board, entry => entry.IsOwner).ContactHandles);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("other-match")]
    [InlineData("expired")]
    [InlineData("hidden")]
    [InlineData("organized")]
    public async Task Board_does_not_disclose_other_attendees_without_a_valid_active_intention(string state)
    {
        var (service, scenario) = CreateService();
        AddAccount(scenario, "viewer", false);
        AddAccount(scenario, "owner", true);
        AddIntention(scenario, "owner");
        if (state != "missing")
            AddIntention(scenario, "viewer",
                matchId: state == "other-match" ? "other" : "match",
                expired: state == "expired",
                hidden: state == "hidden",
                organized: state == "organized");

        var board = await service.GetBoardAsync("viewer", "match", CancellationToken.None);

        Assert.DoesNotContain(board, entry => entry.Intention.AccountId == "owner");
        if (state == "organized")
            Assert.True(Assert.Single(board).IsOwner);
        else
            Assert.Empty(board);
    }

    [Fact]
    public async Task Board_hides_contacts_when_the_owner_has_not_opted_in()
    {
        var (service, scenario) = CreateService();
        AddAccount(scenario, "viewer", true);
        AddAccount(scenario, "owner", false);
        AddIntention(scenario, "viewer");
        AddIntention(scenario, "owner");

        var board = await service.GetBoardAsync("viewer", "match", CancellationToken.None);

        Assert.Null(Assert.Single(board, entry => entry.Intention.AccountId == "owner").ContactHandles);
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public async Task Board_excludes_inactive_or_hidden_target_intentions(bool expired, bool hidden, bool organized)
    {
        var (service, scenario) = CreateService();
        AddAccount(scenario, "viewer", false);
        AddAccount(scenario, "owner", true);
        AddIntention(scenario, "viewer");
        AddIntention(scenario, "owner", expired: expired, hidden: hidden, organized: organized);

        var board = await service.GetBoardAsync("viewer", "match", CancellationToken.None);

        Assert.True(Assert.Single(board).IsOwner);
    }

    [Theory]
    [InlineData("+391234567890")]
    [InlineData("391234567890")]
    [InlineData("39 123 456 7890")]
    [InlineData("wa.me/391234567890")]
    [InlineData("https://wa.me/391234567890")]
    public async Task Contact_updates_reject_phone_numbers_and_whatsapp_phone_links(string handle)
    {
        var scenario = new PrimaryScenario();
        AddAccount(scenario, "owner", false);
        var service = new PublicAccountService(new PublicAccountMockRepository(scenario));

        await Assert.ThrowsAsync<PublicAccountValidationException>(() =>
            service.UpdateContactsAsync("owner", [new PublicAccountContactHandle
            {
                Platform = "WhatsApp",
                Handle = handle
            }], true));
    }

    [Fact]
    public async Task Editing_a_hidden_review_does_not_restore_it()
    {
        var (service, scenario) = CreateService();
        AddAccount(scenario, "owner", true);
        scenario.Add(DbCollections.TravelPlaces, new TravelPlace { Id = "place" });
        scenario.Add(DbCollections.TravelPlaceReviews, new TravelPlaceReview
        {
            Id = "review", PlaceId = "place", AccountId = "owner", IsHidden = true
        });

        await service.UpsertReviewAsync("owner", "place", 4, [], "Updated", CancellationToken.None);

        Assert.True(Assert.Single(scenario.Read<TravelPlaceReview>(DbCollections.TravelPlaceReviews)).IsHidden);
        Assert.Empty(await service.ListReviewsAsync("place", CancellationToken.None));
    }

    [Fact]
    public async Task Editing_a_hidden_intention_does_not_restore_it()
    {
        var (service, scenario) = CreateService();
        AddAccount(scenario, "owner", true);
        var now = DateTime.UtcNow.Date;
        scenario.Replace(DbCollections.TravelMatches, new TravelMatch
        {
            Id = "match", StartDate = now, EndDate = now.AddDays(1)
        });
        AddIntention(scenario, "owner", hidden: true);

        await service.UpsertIntentionAsync("owner", "match", TravelIntentionRole.Either, now,
            "09:00", "17:00", "09:00", "17:00", "Town", "", CancellationToken.None);

        Assert.True(Assert.Single(scenario.Read<TravelIntention>(DbCollections.TravelIntentions)).IsHidden);
        Assert.Empty(await service.GetBoardAsync("owner", "match", CancellationToken.None));
    }

    private static (TravelService Service, PrimaryScenario Scenario) CreateService()
    {
        var scenario = new PrimaryScenario();
        scenario.Add(DbCollections.TravelMatches, new TravelMatch { Id = "match" });
        return (new TravelService(new TravelMockRepository(scenario), new PublicAccountMockRepository(scenario)), scenario);
    }

    private static void AddAccount(PrimaryScenario scenario, string id, bool sharing) =>
        scenario.Add("publicAccounts", new PublicAccount
        {
            Id = id,
            NormalizedEmail = $"{id}@EXAMPLE.TEST",
            ConfirmedEmail = $"{id}@EXAMPLE.TEST",
            EmailConfirmedAtUtc = DateTime.UtcNow,
            ShareContactsWithAttendees = sharing,
            ContactHandles = [new PublicAccountContactHandle { Platform = "Instagram", Handle = $"{id}-handle" }]
        });

    private static void AddIntention(PrimaryScenario scenario, string accountId, string matchId = "match",
        bool expired = false, bool hidden = false, bool organized = false) =>
        scenario.Add(DbCollections.TravelIntentions, new TravelIntention
        {
            Id = $"intention-{accountId}",
            MatchId = matchId,
            AccountId = accountId,
            ExpiresAt = DateTime.UtcNow.AddDays(expired ? -1 : 1),
            IsHidden = hidden,
            Status = organized ? TravelIntentionStatus.Organized : TravelIntentionStatus.Active
        });
}
