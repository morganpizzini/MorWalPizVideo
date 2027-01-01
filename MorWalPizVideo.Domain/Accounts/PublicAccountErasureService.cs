using MongoDB.Bson;
using MongoDB.Driver;
using MorWalPizVideo.Models.Constraints;
using MorWalPizVideo.Models.Models;
using MorWalPizVideo.Models.Models.Travel;
using MorWalPizVideo.Models.Models.Workshop;
using MorWalPizVideo.Domain.Scenarios;
using MorWalPizVideo.Server.Models;
using MorWalPizVideo.Server.Services.Interfaces;
using FeedbackRecord = MorWalPizVideo.Models.Models.Feedback;
using EmailHistoryRecord = MorWalPizVideo.Models.Models.EmailHistory;

namespace MorWalPizVideo.Domain.Accounts;

public interface IPublicAccountErasureService
{
    Task ErasePrivateDataAsync(PublicAccount account, CancellationToken cancellationToken = default);
}

public sealed class PublicAccountErasureService(
    IMongoDatabase database,
    IReservationEventRepository reservationEvents) : IPublicAccountErasureService
{
    private static readonly string[] WorkshopCollections =
    [
        DbCollections.WorkshopFirearms,
        DbCollections.WorkshopComponentDefinitions,
        DbCollections.WorkshopComponentInstances,
        DbCollections.WorkshopComponentInstallations,
        DbCollections.WorkshopMaintenanceEvents,
        DbCollections.WorkshopRecipes,
        DbCollections.WorkshopRecipeVersions,
        DbCollections.WorkshopRecipeJournalEntries,
        DbCollections.WorkshopProductionSessions,
        DbCollections.WorkshopAmmoBatches,
        DbCollections.WorkshopSupplyProducts,
        DbCollections.WorkshopCustomSupplyTypes,
        DbCollections.WorkshopSupplyPurchases,
        DbCollections.WorkshopSupplyLots,
        DbCollections.WorkshopComponentPurchases,
        DbCollections.WorkshopAmmoAllocations,
        DbCollections.WorkshopShootingSessions,
        DbCollections.WorkshopOperations,
        DbCollections.WorkshopActivities,
        DbCollections.WorkshopReconciliation
    ];

    public async Task ErasePrivateDataAsync(PublicAccount account, CancellationToken cancellationToken = default)
    {
        var accountId = account.Id;
        foreach (var collection in WorkshopCollections)
            await DeleteByFieldAsync(collection, "accountId", accountId, cancellationToken);

        await DeleteByFieldAsync(DbCollections.PublicAccountSessions, "accountId", accountId, cancellationToken);
        await DeleteByFieldAsync(DbCollections.BlogReactions, "accountId", accountId, cancellationToken);
        await DeleteByFieldAsync(DbCollections.BlogPortalAccess, "accountId", accountId, cancellationToken);
        await DeleteByFieldAsync(DbCollections.Feedback, "reporterAccountId", accountId, cancellationToken);
        await DeleteByFieldAsync(DbCollections.TravelIntentions, "accountId", accountId, cancellationToken);
        await DeleteByFieldAsync(DbCollections.TravelReports, "reporterAccountId", accountId, cancellationToken);
        await DeleteByFieldAsync(DbCollections.EmailHistory, "recipient", account.Email, cancellationToken);
        await DeleteReservationRequestsAsync(accountId, cancellationToken);
        await AnonymizeBlogCommentsAsync(accountId, cancellationToken);
        await AnonymizeTravelContributionsAsync(accountId, cancellationToken);
    }

    public sealed class MockPublicAccountErasureService(IMockScenario scenario) : IPublicAccountErasureService
    {
        public Task ErasePrivateDataAsync(PublicAccount account, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            lock (scenario)
            {
                DeleteOwned<Firearm>(DbCollections.WorkshopFirearms, account.Id, item => item.AccountId);
                DeleteOwned<ComponentDefinition>(DbCollections.WorkshopComponentDefinitions, account.Id, item => item.AccountId);
                DeleteOwned<ComponentInstance>(DbCollections.WorkshopComponentInstances, account.Id, item => item.AccountId);
                DeleteOwned<ComponentInstallation>(DbCollections.WorkshopComponentInstallations, account.Id, item => item.AccountId);
                DeleteOwned<MaintenanceEvent>(DbCollections.WorkshopMaintenanceEvents, account.Id, item => item.AccountId);
                DeleteOwned<AmmoRecipe>(DbCollections.WorkshopRecipes, account.Id, item => item.AccountId);
                DeleteOwned<AmmoRecipeVersion>(DbCollections.WorkshopRecipeVersions, account.Id, item => item.AccountId);
                DeleteOwned<WorkshopRecipeJournalEntry>(DbCollections.WorkshopRecipeJournalEntries, account.Id, item => item.AccountId);
                DeleteOwned<ProductionSession>(DbCollections.WorkshopProductionSessions, account.Id, item => item.AccountId);
                DeleteOwned<AmmoBatch>(DbCollections.WorkshopAmmoBatches, account.Id, item => item.AccountId);
                DeleteOwned<WorkshopSupplyProduct>(DbCollections.WorkshopSupplyProducts, account.Id, item => item.AccountId);
                DeleteOwned<WorkshopCustomSupplyType>(DbCollections.WorkshopCustomSupplyTypes, account.Id, item => item.AccountId);
                DeleteOwned<WorkshopSupplyPurchase>(DbCollections.WorkshopSupplyPurchases, account.Id, item => item.AccountId);
                DeleteOwned<WorkshopSupplyLot>(DbCollections.WorkshopSupplyLots, account.Id, item => item.AccountId);
                DeleteOwned<WorkshopComponentPurchase>(DbCollections.WorkshopComponentPurchases, account.Id, item => item.AccountId);
                DeleteOwned<AmmoAllocation>(DbCollections.WorkshopAmmoAllocations, account.Id, item => item.AccountId);
                DeleteOwned<ShootingSession>(DbCollections.WorkshopShootingSessions, account.Id, item => item.AccountId);
                DeleteOwned<WorkshopOperation>(DbCollections.WorkshopOperations, account.Id, item => item.AccountId);
                DeleteOwned<WorkshopActivity>(DbCollections.WorkshopActivities, account.Id, item => item.AccountId);
                DeleteOwned<WorkshopReconciliationState>(DbCollections.WorkshopReconciliation, account.Id, item => item.AccountId);
                DeleteOwned<PublicAccountSession>(DbCollections.PublicAccountSessions, account.Id, item => item.AccountId);
                DeleteOwned<BlogReaction>(DbCollections.BlogReactions, account.Id, item => item.AccountId);
                DeleteOwned<BlogPortalAccess>(DbCollections.BlogPortalAccess, account.Id, item => item.AccountId);
                DeleteOwned<FeedbackRecord>(DbCollections.Feedback, account.Id, item => item.ReporterAccountId ?? string.Empty);
                DeleteOwned<TravelIntention>(DbCollections.TravelIntentions, account.Id, item => item.AccountId);
                DeleteOwned<TravelReport>(DbCollections.TravelReports, account.Id, item => item.ReporterAccountId);
                DeleteOwned<EmailHistoryRecord>(DbCollections.EmailHistory, account.Email, item => item.Recipient);

                foreach (var comment in scenario.Read<BlogComment>(DbCollections.BlogComments)
                             .Where(item => item.AccountId == account.Id))
                    scenario.Replace(DbCollections.BlogComments, comment with
                    {
                        AccountId = "anonymous",
                        DisplayName = "Anonymous",
                        Revision = comment.Revision + 1
                    });
                foreach (var item in scenario.Read<TravelRange>(DbCollections.TravelRanges)
                             .Where(item => item.CreatedByAccountId == account.Id))
                    scenario.Replace(DbCollections.TravelRanges, item with
                    {
                        CreatedByAccountId = "anonymous",
                        Revision = item.Revision + 1
                    });
                foreach (var item in scenario.Read<TravelPlace>(DbCollections.TravelPlaces)
                             .Where(item => item.CreatedByAccountId == account.Id))
                    scenario.Replace(DbCollections.TravelPlaces, item with
                    {
                        CreatedByAccountId = "anonymous",
                        Revision = item.Revision + 1
                    });
                foreach (var item in scenario.Read<TravelMatch>(DbCollections.TravelMatches)
                             .Where(item => item.CreatedByAccountId == account.Id))
                    scenario.Replace(DbCollections.TravelMatches, item with
                    {
                        CreatedByAccountId = "anonymous",
                        Revision = item.Revision + 1
                    });
                foreach (var item in scenario.Read<TravelRangeTip>(DbCollections.TravelRangeTips)
                             .Where(item => item.AccountId == account.Id))
                    scenario.Replace(DbCollections.TravelRangeTips, item with
                    {
                        AccountId = $"anonymous:{item.Id}",
                        Revision = item.Revision + 1
                    });
                foreach (var item in scenario.Read<TravelPlaceReview>(DbCollections.TravelPlaceReviews)
                             .Where(item => item.AccountId == account.Id))
                    scenario.Replace(DbCollections.TravelPlaceReviews, item with
                    {
                        AccountId = $"anonymous:{item.Id}",
                        Revision = item.Revision + 1
                    });
                foreach (var reservation in scenario.Read<ReservationEvent>(DbCollections.ReservationEvents)
                             .Where(item => item.Requests.Any(request => request.AccountId == account.Id)))
                    scenario.Replace(DbCollections.ReservationEvents, reservation with
                    {
                        Requests = reservation.Requests.Where(request => request.AccountId != account.Id).ToArray(),
                        Revision = reservation.Revision + 1
                    });
            }
            return Task.CompletedTask;
        }

        private void DeleteOwned<T>(string collection, string accountId, Func<T, string> owner)
            where T : BaseEntity
        {
            foreach (var item in scenario.Read<T>(collection).Where(item => owner(item) == accountId))
                scenario.Delete<T>(collection, item.Id);
        }
    }

    private async Task DeleteByFieldAsync(
        string collectionName,
        string fieldName,
        string accountId,
        CancellationToken cancellationToken)
    {
        var collection = database.GetCollection<BsonDocument>(collectionName);
        await collection.DeleteManyAsync(
            Builders<BsonDocument>.Filter.Eq(fieldName, accountId),
            cancellationToken);
    }

    private async Task AnonymizeBlogCommentsAsync(string accountId, CancellationToken cancellationToken)
    {
        var comments = database.GetCollection<BsonDocument>(DbCollections.BlogComments);
        var filter = Builders<BsonDocument>.Filter.Eq("accountId", accountId);
        var update = Builders<BsonDocument>.Update
            .Set("accountId", "anonymous")
            .Set("displayName", "Anonymous")
            .Inc("revision", 1);
        await comments.UpdateManyAsync(filter, update, cancellationToken: cancellationToken);
    }

    private async Task AnonymizeTravelContributionsAsync(string accountId, CancellationToken cancellationToken)
    {
        var ranges = database.GetCollection<TravelRange>(DbCollections.TravelRanges);
        await ranges.UpdateManyAsync(
            item => item.CreatedByAccountId == accountId,
            Builders<TravelRange>.Update.Set(item => item.CreatedByAccountId, "anonymous").Inc(item => item.Revision, 1),
            cancellationToken: cancellationToken);

        var places = database.GetCollection<TravelPlace>(DbCollections.TravelPlaces);
        await places.UpdateManyAsync(
            item => item.CreatedByAccountId == accountId,
            Builders<TravelPlace>.Update.Set(item => item.CreatedByAccountId, "anonymous").Inc(item => item.Revision, 1),
            cancellationToken: cancellationToken);

        var matches = database.GetCollection<TravelMatch>(DbCollections.TravelMatches);
        await matches.UpdateManyAsync(
            item => item.CreatedByAccountId == accountId,
            Builders<TravelMatch>.Update.Set(item => item.CreatedByAccountId, "anonymous").Inc(item => item.Revision, 1),
            cancellationToken: cancellationToken);

        var tips = database.GetCollection<TravelRangeTip>(DbCollections.TravelRangeTips);
        var ownedTips = await tips.Find(item => item.AccountId == accountId)
            .Project(item => item.Id)
            .ToListAsync(cancellationToken);
        foreach (var id in ownedTips)
            await tips.UpdateOneAsync(
                item => item.Id == id && item.AccountId == accountId,
                Builders<TravelRangeTip>.Update.Set(item => item.AccountId, $"anonymous:{id}").Inc(item => item.Revision, 1),
                cancellationToken: cancellationToken);

        var reviews = database.GetCollection<TravelPlaceReview>(DbCollections.TravelPlaceReviews);
        var ownedReviews = await reviews.Find(item => item.AccountId == accountId)
            .Project(item => item.Id)
            .ToListAsync(cancellationToken);
        foreach (var id in ownedReviews)
            await reviews.UpdateOneAsync(
                item => item.Id == id && item.AccountId == accountId,
                Builders<TravelPlaceReview>.Update.Set(item => item.AccountId, $"anonymous:{id}").Inc(item => item.Revision, 1),
                cancellationToken: cancellationToken);
    }

    private async Task DeleteReservationRequestsAsync(string accountId, CancellationToken cancellationToken)
    {
        var collection = database.GetCollection<ReservationEvent>(DbCollections.ReservationEvents);
        var candidates = await collection.Find(item => item.Requests.Any(request => request.AccountId == accountId))
            .ToListAsync(cancellationToken);
        foreach (var candidate in candidates)
        {
            var current = candidate;
            for (var attempt = 0; attempt < 10; attempt++)
            {
                var requests = current.Requests.Where(request => request.AccountId != accountId).ToArray();
                if (requests.Length == current.Requests.Length)
                    break;
                var updated = current with
                {
                    Requests = requests,
                    Revision = current.Revision + 1
                };
                if (await reservationEvents.TryReplaceAsync(updated, current.Revision))
                    break;

                current = await collection.Find(item => item.Id == candidate.Id)
                    .FirstOrDefaultAsync(cancellationToken)
                    ?? throw new InvalidOperationException("A reservation aggregate disappeared during account erasure.");
                if (attempt == 9 && current.Requests.Any(request => request.AccountId == accountId))
                    throw new InvalidOperationException("Reservation requests could not be removed after repeated concurrent updates.");
            }
        }
    }
}
