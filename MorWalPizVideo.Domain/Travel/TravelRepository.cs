using MongoDB.Bson;
using MongoDB.Driver;
using MorWalPizVideo.Domain.Scenarios;
using MorWalPizVideo.Models.Constraints;
using MorWalPizVideo.Models.Models.Travel;

namespace MorWalPizVideo.Domain.Travel;

public interface ITravelRepository
{
    Task<IReadOnlyList<TravelRange>> SearchRangesAsync(string query, CancellationToken ct);
    Task<TravelRange?> GetRangeAsync(string id, CancellationToken ct);
    Task<TravelRange> AddRangeAsync(TravelRange range, CancellationToken ct);
    Task<IReadOnlyList<TravelRange>> ResolveRangesAsync(string normalizedName, string region, CancellationToken ct);
    Task<IReadOnlyList<TravelRangeTip>> ListTipsAsync(string rangeId, CancellationToken ct);
    Task<TravelRangeTip?> GetTipAsync(string id, CancellationToken ct);
    Task<TravelRangeTip> AddTipAsync(TravelRangeTip tip, CancellationToken ct);
    Task<bool> ReplaceTipAsync(TravelRangeTip tip, long revision, CancellationToken ct);
    Task<bool> DeleteTipAsync(string id, string accountId, long revision, CancellationToken ct);
    Task<IReadOnlyList<TravelPlace>> SearchPlacesAsync(TravelPlaceType? type, string? rangeId, string? matchId, string query, CancellationToken ct);
    Task<TravelPlace?> GetPlaceAsync(string id, CancellationToken ct);
    Task<TravelPlace> AddPlaceAsync(TravelPlace place, CancellationToken ct);
    Task<bool> ReplacePlaceAsync(TravelPlace place, CancellationToken ct);
    Task<IReadOnlyList<TravelPlaceReview>> ListReviewsAsync(string placeId, CancellationToken ct);
    Task<TravelPlaceReview?> GetReviewAsync(string placeId, string accountId, CancellationToken ct);
    Task<TravelPlaceReview> UpsertReviewAsync(TravelPlaceReview review, CancellationToken ct);
    Task<bool> DeleteReviewAsync(string placeId, string accountId, CancellationToken ct);
    Task<IReadOnlyList<TravelMatch>> SearchMatchesAsync(string? rangeId, DateTime? from, DateTime? to, string query, CancellationToken ct);
    Task<TravelMatch?> GetMatchAsync(string id, CancellationToken ct);
    Task<TravelMatch?> FindMatchByDedupeKeyAsync(string key, CancellationToken ct);
    Task<TravelMatch> AddMatchAsync(TravelMatch match, CancellationToken ct);
    Task<IReadOnlyList<TravelMatch>> ResolveMatchesAsync(string rangeId, string normalizedName, DateTime startDate, CancellationToken ct);
    Task<IReadOnlyList<TravelIntention>> ListIntentionsAsync(string matchId, CancellationToken ct);
    Task<TravelIntention?> GetIntentionAsync(string matchId, string accountId, CancellationToken ct);
    Task<TravelIntention> UpsertIntentionAsync(TravelIntention intention, CancellationToken ct);
    Task<bool> DeleteIntentionAsync(string matchId, string accountId, CancellationToken ct);
    Task<TravelReport> AddReportAsync(TravelReport report, CancellationToken ct);
}

public sealed class TravelRepository(IMongoDatabase database) : ITravelRepository
{
    private IMongoCollection<T> Collection<T>(string name) => database.GetCollection<T>(name);

    public async Task<IReadOnlyList<TravelRange>> SearchRangesAsync(string query, CancellationToken ct) =>
        await Collection<TravelRange>(DbCollections.TravelRanges)
            .Find(Builders<TravelRange>.Filter.And(Builders<TravelRange>.Filter.Eq(x => x.IsHidden, false),
                string.IsNullOrWhiteSpace(query)
                    ? Builders<TravelRange>.Filter.Empty
                    : Builders<TravelRange>.Filter.Regex(x => x.NormalizedName, new MongoDB.Bson.BsonRegularExpression(query, "i"))))
            .SortBy(x => x.Name).Limit(100).ToListAsync(ct);

    public Task<TravelRange?> GetRangeAsync(string id, CancellationToken ct) =>
        Collection<TravelRange>(DbCollections.TravelRanges)
            .Find(x => x.Id == id && !x.IsHidden).FirstOrDefaultAsync(ct);
    public Task<TravelRange> AddRangeAsync(TravelRange range, CancellationToken ct) =>
        InsertAndReturn(Collection<TravelRange>(DbCollections.TravelRanges), range, ct);
    public async Task<IReadOnlyList<TravelRange>> ResolveRangesAsync(string normalizedName, string region, CancellationToken ct) =>
        await Collection<TravelRange>(DbCollections.TravelRanges).Find(x =>
            !x.IsHidden && x.Region == region && x.NormalizedName.Contains(normalizedName))
            .Limit(8).ToListAsync(ct);

    public async Task<IReadOnlyList<TravelRangeTip>> ListTipsAsync(string rangeId, CancellationToken ct) =>
        await Collection<TravelRangeTip>(DbCollections.TravelRangeTips).Find(x => x.RangeId == rangeId && !x.IsHidden).SortByDescending(x => x.CreatedAt).ToListAsync(ct);
    public Task<TravelRangeTip?> GetTipAsync(string id, CancellationToken ct) =>
        Collection<TravelRangeTip>(DbCollections.TravelRangeTips).Find(x => x.Id == id && !x.IsHidden).FirstOrDefaultAsync(ct);
    public Task<TravelRangeTip> AddTipAsync(TravelRangeTip tip, CancellationToken ct) =>
        InsertAndReturn(Collection<TravelRangeTip>(DbCollections.TravelRangeTips), tip, ct);
    public async Task<bool> ReplaceTipAsync(TravelRangeTip tip, long revision, CancellationToken ct)
    {
        var result = await Collection<TravelRangeTip>(DbCollections.TravelRangeTips).ReplaceOneAsync(
            x => x.Id == tip.Id && x.AccountId == tip.AccountId && x.Revision == revision, tip, cancellationToken: ct);
        return result.ModifiedCount == 1;
    }
    public async Task<bool> DeleteTipAsync(string id, string accountId, long revision, CancellationToken ct)
    {
        var result = await Collection<TravelRangeTip>(DbCollections.TravelRangeTips).DeleteOneAsync(
            x => x.Id == id && x.AccountId == accountId && x.Revision == revision, ct);
        return result.DeletedCount == 1;
    }

    public async Task<IReadOnlyList<TravelPlace>> SearchPlacesAsync(TravelPlaceType? type, string? rangeId, string? matchId, string query, CancellationToken ct)
    {
        var filters = new List<FilterDefinition<TravelPlace>> { Builders<TravelPlace>.Filter.Eq(x => x.IsHidden, false) };
        if (type.HasValue) filters.Add(Builders<TravelPlace>.Filter.Eq(x => x.Type, type.Value));
        if (!string.IsNullOrWhiteSpace(rangeId)) filters.Add(Builders<TravelPlace>.Filter.AnyEq(x => x.LinkedRangeIds, rangeId));
        if (!string.IsNullOrWhiteSpace(query)) filters.Add(Builders<TravelPlace>.Filter.Regex(x => x.NormalizedName, new BsonRegularExpression(query, "i")));
        return await Collection<TravelPlace>(DbCollections.TravelPlaces).Find(Builders<TravelPlace>.Filter.And(filters)).SortByDescending(x => x.AverageRating).Limit(100).ToListAsync(ct);
    }
    public Task<TravelPlace?> GetPlaceAsync(string id, CancellationToken ct) =>
        Collection<TravelPlace>(DbCollections.TravelPlaces).Find(x => x.Id == id && !x.IsHidden).FirstOrDefaultAsync(ct);
    public Task<TravelPlace> AddPlaceAsync(TravelPlace place, CancellationToken ct) =>
        InsertAndReturn(Collection<TravelPlace>(DbCollections.TravelPlaces), place, ct);
    public async Task<bool> ReplacePlaceAsync(TravelPlace place, CancellationToken ct)
    {
        var result = await Collection<TravelPlace>(DbCollections.TravelPlaces).ReplaceOneAsync(
            x => x.Id == place.Id, place, cancellationToken: ct);
        return result.ModifiedCount == 1;
    }
    public async Task<IReadOnlyList<TravelPlaceReview>> ListReviewsAsync(string placeId, CancellationToken ct) =>
        await Collection<TravelPlaceReview>(DbCollections.TravelPlaceReviews).Find(x => x.PlaceId == placeId && !x.IsHidden).SortByDescending(x => x.UpdatedAt).ToListAsync(ct);
    public Task<TravelPlaceReview?> GetReviewAsync(string placeId, string accountId, CancellationToken ct) =>
        Collection<TravelPlaceReview>(DbCollections.TravelPlaceReviews).Find(x => x.PlaceId == placeId && x.AccountId == accountId).FirstOrDefaultAsync(ct);
    public async Task<TravelPlaceReview> UpsertReviewAsync(TravelPlaceReview review, CancellationToken ct)
    {
        await Collection<TravelPlaceReview>(DbCollections.TravelPlaceReviews).ReplaceOneAsync(
            x => x.PlaceId == review.PlaceId && x.AccountId == review.AccountId,
            review, new ReplaceOptions { IsUpsert = true }, ct);
        return review;
    }
    public async Task<bool> DeleteReviewAsync(string placeId, string accountId, CancellationToken ct)
    {
        var result = await Collection<TravelPlaceReview>(DbCollections.TravelPlaceReviews).DeleteOneAsync(x => x.PlaceId == placeId && x.AccountId == accountId, ct);
        return result.DeletedCount == 1;
    }
    public async Task<IReadOnlyList<TravelMatch>> SearchMatchesAsync(string? rangeId, DateTime? from, DateTime? to, string query, CancellationToken ct)
    {
        var filters = new List<FilterDefinition<TravelMatch>> { Builders<TravelMatch>.Filter.Eq(x => x.IsHidden, false) };
        if (!string.IsNullOrWhiteSpace(rangeId)) filters.Add(Builders<TravelMatch>.Filter.Eq(x => x.RangeId, rangeId));
        if (from.HasValue) filters.Add(Builders<TravelMatch>.Filter.Gte(x => x.StartDate, from.Value));
        if (to.HasValue) filters.Add(Builders<TravelMatch>.Filter.Lte(x => x.EndDate, to.Value));
        if (!string.IsNullOrWhiteSpace(query)) filters.Add(Builders<TravelMatch>.Filter.Regex(x => x.NormalizedName, new BsonRegularExpression(query, "i")));
        return await Collection<TravelMatch>(DbCollections.TravelMatches).Find(Builders<TravelMatch>.Filter.And(filters)).SortBy(x => x.StartDate).Limit(100).ToListAsync(ct);
    }
    public Task<TravelMatch?> GetMatchAsync(string id, CancellationToken ct) =>
        Collection<TravelMatch>(DbCollections.TravelMatches).Find(x => x.Id == id && !x.IsHidden).FirstOrDefaultAsync(ct);
    public Task<TravelMatch?> FindMatchByDedupeKeyAsync(string key, CancellationToken ct) =>
        Collection<TravelMatch>(DbCollections.TravelMatches).Find(x => x.DedupeKey == key).FirstOrDefaultAsync(ct);
    public Task<TravelMatch> AddMatchAsync(TravelMatch match, CancellationToken ct) =>
        InsertAndReturn(Collection<TravelMatch>(DbCollections.TravelMatches), match, ct);
    public async Task<IReadOnlyList<TravelMatch>> ResolveMatchesAsync(string rangeId, string normalizedName, DateTime startDate, CancellationToken ct) =>
        await Collection<TravelMatch>(DbCollections.TravelMatches).Find(x => !x.IsHidden && x.RangeId == rangeId &&
            x.StartDate >= startDate.AddDays(-3) && x.StartDate <= startDate.AddDays(3)).Limit(8).ToListAsync(ct);
    public async Task<IReadOnlyList<TravelIntention>> ListIntentionsAsync(string matchId, CancellationToken ct) =>
        await Collection<TravelIntention>(DbCollections.TravelIntentions).Find(x => x.MatchId == matchId && !x.IsHidden && x.Status == TravelIntentionStatus.Active).ToListAsync(ct);
    public Task<TravelIntention?> GetIntentionAsync(string matchId, string accountId, CancellationToken ct) =>
        Collection<TravelIntention>(DbCollections.TravelIntentions).Find(x => x.MatchId == matchId && x.AccountId == accountId).FirstOrDefaultAsync(ct);
    public Task<TravelIntention> UpsertIntentionAsync(TravelIntention intention, CancellationToken ct) =>
        UpsertIntent(Collection<TravelIntention>(DbCollections.TravelIntentions), intention, ct);
    public async Task<bool> DeleteIntentionAsync(string matchId, string accountId, CancellationToken ct)
    {
        var result = await Collection<TravelIntention>(DbCollections.TravelIntentions).DeleteOneAsync(x => x.MatchId == matchId && x.AccountId == accountId, ct);
        return result.DeletedCount == 1;
    }
    public Task<TravelReport> AddReportAsync(TravelReport report, CancellationToken ct) =>
        InsertAndReturn(Collection<TravelReport>(DbCollections.TravelReports), report, ct);

    private static async Task<T> InsertAndReturn<T>(IMongoCollection<T> collection, T item, CancellationToken ct) where T : MorWalPizVideo.Server.Models.BaseEntity
    {
        await collection.InsertOneAsync(item, cancellationToken: ct);
        return item;
    }
    private static async Task<TravelIntention> UpsertIntent(IMongoCollection<TravelIntention> collection, TravelIntention intention, CancellationToken ct)
    {
        await collection.ReplaceOneAsync(x => x.MatchId == intention.MatchId && x.AccountId == intention.AccountId,
            intention, new ReplaceOptions { IsUpsert = true }, ct);
        return intention;
    }
}

public sealed class TravelMockRepository(IMockScenario scenario) : ITravelRepository
{
    public Task<IReadOnlyList<TravelRange>> SearchRangesAsync(string query, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<TravelRange>>(scenario.Read<TravelRange>(DbCollections.TravelRanges)
            .Where(x => !x.IsHidden && (string.IsNullOrWhiteSpace(query) || x.NormalizedName.Contains(Normalize(query), StringComparison.OrdinalIgnoreCase))).ToArray());
    public Task<TravelRange?> GetRangeAsync(string id, CancellationToken ct) =>
        Task.FromResult(scenario.Read<TravelRange>(DbCollections.TravelRanges).FirstOrDefault(x => x.Id == id && !x.IsHidden));
    public Task<TravelRange> AddRangeAsync(TravelRange range, CancellationToken ct) =>
        Task.FromResult(scenario.Add(DbCollections.TravelRanges, range));
    public Task<IReadOnlyList<TravelRange>> ResolveRangesAsync(string normalizedName, string region, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<TravelRange>>(scenario.Read<TravelRange>(DbCollections.TravelRanges)
            .Where(x => !x.IsHidden && x.Region == region && x.NormalizedName.Contains(normalizedName, StringComparison.OrdinalIgnoreCase)).Take(8).ToArray());
    public Task<IReadOnlyList<TravelRangeTip>> ListTipsAsync(string rangeId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<TravelRangeTip>>(scenario.Read<TravelRangeTip>(DbCollections.TravelRangeTips).Where(x => x.RangeId == rangeId && !x.IsHidden).ToArray());
    public Task<TravelRangeTip?> GetTipAsync(string id, CancellationToken ct) =>
        Task.FromResult(scenario.Read<TravelRangeTip>(DbCollections.TravelRangeTips).FirstOrDefault(x => x.Id == id && !x.IsHidden));
    public Task<TravelRangeTip> AddTipAsync(TravelRangeTip tip, CancellationToken ct) =>
        Task.FromResult(scenario.Add(DbCollections.TravelRangeTips, tip));
    public Task<bool> ReplaceTipAsync(TravelRangeTip tip, long revision, CancellationToken ct)
    {
        var existing = scenario.Read<TravelRangeTip>(DbCollections.TravelRangeTips).FirstOrDefault(x => x.Id == tip.Id && x.AccountId == tip.AccountId && x.Revision == revision);
        if (existing is null) return Task.FromResult(false);
        scenario.Replace(DbCollections.TravelRangeTips, tip);
        return Task.FromResult(true);
    }
    public Task<bool> DeleteTipAsync(string id, string accountId, long revision, CancellationToken ct)
    {
        var existing = scenario.Read<TravelRangeTip>(DbCollections.TravelRangeTips).FirstOrDefault(x => x.Id == id && x.AccountId == accountId && x.Revision == revision);
        if (existing is null) return Task.FromResult(false);
        scenario.Delete<TravelRangeTip>(DbCollections.TravelRangeTips, id);
        return Task.FromResult(true);
    }
    public Task<IReadOnlyList<TravelPlace>> SearchPlacesAsync(TravelPlaceType? type, string? rangeId, string? matchId, string query, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<TravelPlace>>(scenario.Read<TravelPlace>(DbCollections.TravelPlaces).Where(x =>
            !x.IsHidden && (!type.HasValue || x.Type == type.Value) &&
            (string.IsNullOrWhiteSpace(rangeId) || x.LinkedRangeIds.Contains(rangeId)) &&
            (string.IsNullOrWhiteSpace(query) || x.NormalizedName.Contains(Normalize(query), StringComparison.OrdinalIgnoreCase))).ToArray());
    public Task<TravelPlace?> GetPlaceAsync(string id, CancellationToken ct) =>
        Task.FromResult(scenario.Read<TravelPlace>(DbCollections.TravelPlaces).FirstOrDefault(x => x.Id == id && !x.IsHidden));
    public Task<TravelPlace> AddPlaceAsync(TravelPlace place, CancellationToken ct) =>
        Task.FromResult(scenario.Add(DbCollections.TravelPlaces, place));
    public Task<bool> ReplacePlaceAsync(TravelPlace place, CancellationToken ct)
    {
        scenario.Replace(DbCollections.TravelPlaces, place);
        return Task.FromResult(true);
    }
    public Task<IReadOnlyList<TravelPlaceReview>> ListReviewsAsync(string placeId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<TravelPlaceReview>>(scenario.Read<TravelPlaceReview>(DbCollections.TravelPlaceReviews).Where(x => x.PlaceId == placeId && !x.IsHidden).ToArray());
    public Task<TravelPlaceReview?> GetReviewAsync(string placeId, string accountId, CancellationToken ct) =>
        Task.FromResult(scenario.Read<TravelPlaceReview>(DbCollections.TravelPlaceReviews).FirstOrDefault(x => x.PlaceId == placeId && x.AccountId == accountId));
    public Task<TravelPlaceReview> UpsertReviewAsync(TravelPlaceReview review, CancellationToken ct)
    {
        var existing = scenario.Read<TravelPlaceReview>(DbCollections.TravelPlaceReviews).FirstOrDefault(x => x.PlaceId == review.PlaceId && x.AccountId == review.AccountId);
        if (existing is null) return Task.FromResult(scenario.Add(DbCollections.TravelPlaceReviews, review));
        scenario.Replace(DbCollections.TravelPlaceReviews, review);
        return Task.FromResult(review);
    }
    public Task<bool> DeleteReviewAsync(string placeId, string accountId, CancellationToken ct)
    {
        var existing = scenario.Read<TravelPlaceReview>(DbCollections.TravelPlaceReviews).FirstOrDefault(x => x.PlaceId == placeId && x.AccountId == accountId);
        if (existing is null) return Task.FromResult(false);
        scenario.Delete<TravelPlaceReview>(DbCollections.TravelPlaceReviews, existing.Id);
        return Task.FromResult(true);
    }
    public Task<IReadOnlyList<TravelMatch>> SearchMatchesAsync(string? rangeId, DateTime? from, DateTime? to, string query, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<TravelMatch>>(scenario.Read<TravelMatch>(DbCollections.TravelMatches).Where(x =>
            !x.IsHidden && (rangeId is null || x.RangeId == rangeId) &&
            (!from.HasValue || x.StartDate >= from.Value) && (!to.HasValue || x.EndDate <= to.Value) &&
            (string.IsNullOrWhiteSpace(query) || x.NormalizedName.Contains(Normalize(query), StringComparison.OrdinalIgnoreCase))).ToArray());
    public Task<TravelMatch?> GetMatchAsync(string id, CancellationToken ct) =>
        Task.FromResult(scenario.Read<TravelMatch>(DbCollections.TravelMatches).FirstOrDefault(x => x.Id == id && !x.IsHidden));
    public Task<TravelMatch?> FindMatchByDedupeKeyAsync(string key, CancellationToken ct) =>
        Task.FromResult(scenario.Read<TravelMatch>(DbCollections.TravelMatches).FirstOrDefault(x => x.DedupeKey == key));
    public Task<TravelMatch> AddMatchAsync(TravelMatch match, CancellationToken ct) =>
        Task.FromResult(scenario.Add(DbCollections.TravelMatches, match));
    public Task<IReadOnlyList<TravelMatch>> ResolveMatchesAsync(string rangeId, string normalizedName, DateTime startDate, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<TravelMatch>>(scenario.Read<TravelMatch>(DbCollections.TravelMatches).Where(x =>
            !x.IsHidden && x.RangeId == rangeId && x.StartDate >= startDate.AddDays(-3) && x.StartDate <= startDate.AddDays(3)).Take(8).ToArray());
    public Task<IReadOnlyList<TravelIntention>> ListIntentionsAsync(string matchId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<TravelIntention>>(scenario.Read<TravelIntention>(DbCollections.TravelIntentions).Where(x =>
            x.MatchId == matchId && !x.IsHidden && x.Status == TravelIntentionStatus.Active && x.ExpiresAt >= DateTime.UtcNow).ToArray());
    public Task<TravelIntention?> GetIntentionAsync(string matchId, string accountId, CancellationToken ct) =>
        Task.FromResult(scenario.Read<TravelIntention>(DbCollections.TravelIntentions).FirstOrDefault(x => x.MatchId == matchId && x.AccountId == accountId));
    public Task<TravelIntention> UpsertIntentionAsync(TravelIntention intention, CancellationToken ct)
    {
        var existing = scenario.Read<TravelIntention>(DbCollections.TravelIntentions).FirstOrDefault(x => x.MatchId == intention.MatchId && x.AccountId == intention.AccountId);
        if (existing is null) scenario.Add(DbCollections.TravelIntentions, intention); else scenario.Replace(DbCollections.TravelIntentions, intention);
        return Task.FromResult(intention);
    }
    public Task<bool> DeleteIntentionAsync(string matchId, string accountId, CancellationToken ct)
    {
        var existing = scenario.Read<TravelIntention>(DbCollections.TravelIntentions).FirstOrDefault(x => x.MatchId == matchId && x.AccountId == accountId);
        if (existing is null) return Task.FromResult(false);
        scenario.Delete<TravelIntention>(DbCollections.TravelIntentions, existing.Id);
        return Task.FromResult(true);
    }
    public Task<TravelReport> AddReportAsync(TravelReport report, CancellationToken ct) =>
        Task.FromResult(scenario.Add(DbCollections.TravelReports, report));

    private static string Normalize(string value) =>
        new(value.Trim().ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
}

public sealed record TravelMongoIndexDefinition(string Key, string Collection, string Name, MongoDB.Bson.BsonDocument Keys,
    bool Unique = false, TimeSpan? ExpireAfter = null);

public static class TravelMongoIndexes
{
    public static readonly IReadOnlyList<TravelMongoIndexDefinition> Manifest =
    [
        new("travel.ranges.location.2dsphere", DbCollections.TravelRanges, "2dsphere_location",
            new MongoDB.Bson.BsonDocument("location", "2dsphere")),
        new("travel.ranges.normalized.region", DbCollections.TravelRanges, "ix_travel_range_normalized_region",
            new MongoDB.Bson.BsonDocument { { "normalizedName", 1 }, { "region", 1 } }),
        new("travel.places.location.2dsphere", DbCollections.TravelPlaces, "2dsphere_location",
            new MongoDB.Bson.BsonDocument("location", "2dsphere")),
        new("travel.matches.dedupe.unique", DbCollections.TravelMatches, "ux_travel_match_dedupe",
            new MongoDB.Bson.BsonDocument("dedupeKey", 1), Unique: true),
        new("travel.reviews.account.place.unique", DbCollections.TravelPlaceReviews, "ux_travel_review_place_account",
            new MongoDB.Bson.BsonDocument { { "placeId", 1 }, { "accountId", 1 } }, Unique: true),
        new("travel.intentions.expires.ttl", DbCollections.TravelIntentions, "ttl_travel_intention_expires",
            new MongoDB.Bson.BsonDocument("expiresAt", 1), ExpireAfter: TimeSpan.Zero),
        new("travel.intentions.match.account.unique", DbCollections.TravelIntentions, "ux_travel_intention_match_account",
            new MongoDB.Bson.BsonDocument { { "matchId", 1 }, { "accountId", 1 } }, Unique: true)
    ];
}
