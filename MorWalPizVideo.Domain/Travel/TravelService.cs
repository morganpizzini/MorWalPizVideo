using System.Globalization;
using MongoDB.Bson;
using MongoDB.Driver.GeoJsonObjectModel;
using MorWalPizVideo.Domain.Interfaces;
using MorWalPizVideo.Models.Models;
using MorWalPizVideo.Models.Models.Travel;
using MorWalPizVideo.Server.Services.Interfaces;

namespace MorWalPizVideo.Domain.Travel;

public sealed class TravelValidationException(string message) : Exception(message);
public sealed class TravelConflictException(string message) : Exception(message);

public sealed record TravelBoardIntention(
    TravelIntention Intention,
    bool IsOwner,
    int Compatibility,
    string CompatibilityBucket,
    IReadOnlyList<PublicAccountContactHandle>? ContactHandles);

public sealed class TravelService(ITravelRepository repository, IPublicAccountRepository accounts)
{
    public async Task<IReadOnlyList<TravelRange>> SearchRangesAsync(string query, CancellationToken ct) =>
        await repository.SearchRangesAsync(Normalize(query), ct);

    public async Task<TravelRange?> GetRangeAsync(string id, CancellationToken ct) =>
        await repository.GetRangeAsync(id, ct);

    public async Task<IReadOnlyList<TravelRange>> ResolveRangesAsync(string name, string region, CancellationToken ct) =>
        await repository.ResolveRangesAsync(Normalize(name), Normalize(region), ct);

    public async Task<TravelRange> CreateRangeAsync(string accountId, string name, string address, string region,
        double? latitude, double? longitude, CancellationToken ct)
    {
        await EnsureConfirmedAsync(accountId, ct);
        var normalized = Normalize(name);
        if (normalized.Length is < 2 or > 120) throw new TravelValidationException("Range name is invalid.");
        if ((latitude.HasValue || longitude.HasValue) && (!latitude.HasValue || !longitude.HasValue ||
            latitude.Value < -90 || latitude.Value > 90 || longitude.Value < -180 || longitude.Value > 180))
            throw new TravelValidationException("Coordinates are invalid.");
        var range = new TravelRange
        {
            Id = ObjectId.GenerateNewId().ToString(),
            Name = name.Trim(),
            NormalizedName = normalized,
            Address = address.Trim(),
            Region = region.Trim(),
            Location = latitude.HasValue ? GeoJson.Point(GeoJson.Geographic(longitude!.Value, latitude!.Value)) : null,
            CreatedByAccountId = accountId,
            CreationDateTime = DateTime.UtcNow,
            Revision = 1
        };
        return await repository.AddRangeAsync(range, ct);
    }

    public async Task<IReadOnlyList<TravelRangeTip>> ListTipsAsync(string rangeId, CancellationToken ct) =>
        await repository.ListTipsAsync(rangeId, ct);

    public async Task<TravelRangeTip> AddTipAsync(string accountId, string rangeId, TravelTipType type, string text, CancellationToken ct)
    {
        await EnsureConfirmedAsync(accountId, ct);
        if (await repository.GetRangeAsync(rangeId, ct) is null)
            throw new TravelValidationException("Range is unavailable.");
        if (text.Trim().Length is < 1 or > 1000)
            throw new TravelValidationException("Tip text is invalid.");
        return await repository.AddTipAsync(new TravelRangeTip
        {
            Id = ObjectId.GenerateNewId().ToString(),
            RangeId = rangeId,
            AccountId = accountId,
            Type = type,
            Text = text.Trim(),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            Revision = 1,
            CreationDateTime = DateTime.UtcNow
        }, ct);
    }

    public async Task<TravelRangeTip?> UpdateTipAsync(string accountId, string tipId, TravelTipType type, string text, long revision, CancellationToken ct)
    {
        await EnsureConfirmedAsync(accountId, ct);
        var tip = await repository.GetTipAsync(tipId, ct);
        if (tip is null) return null;
        if (tip.AccountId != accountId) throw new TravelValidationException("You do not own this tip.");
        if (tip.Revision != revision) throw new TravelConflictException("The tip changed. Reload and retry.");
        var updated = tip with { Type = type, Text = text.Trim(), UpdatedAt = DateTime.UtcNow, Revision = revision + 1 };
        return await repository.ReplaceTipAsync(updated, revision, ct) ? updated : null;
    }

    public async Task<bool> DeleteTipAsync(string accountId, string tipId, long revision, CancellationToken ct)
    {
        await EnsureConfirmedAsync(accountId, ct);
        var tip = await repository.GetTipAsync(tipId, ct);
        if (tip is null) return false;
        if (tip.AccountId != accountId) throw new TravelValidationException("You do not own this tip.");
        return await repository.DeleteTipAsync(tipId, accountId, revision, ct);
    }

    public async Task<IReadOnlyList<TravelPlace>> SearchPlacesAsync(TravelPlaceType? type, string? rangeId, string? matchId, string query, CancellationToken ct) =>
        await repository.SearchPlacesAsync(type, rangeId, matchId, Normalize(query), ct);

    public async Task<TravelPlace?> GetPlaceAsync(string id, CancellationToken ct) =>
        await repository.GetPlaceAsync(id, ct);

    public async Task<TravelPlace> CreatePlaceAsync(string accountId, TravelPlaceType type, string name, string address,
        string? websiteUrl, double? latitude, double? longitude, IReadOnlyList<string> linkedRangeIds, CancellationToken ct)
    {
        await EnsureConfirmedAsync(accountId, ct);
        if (websiteUrl is not null &&
            (!Uri.TryCreate(websiteUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps))
            throw new TravelValidationException("Website URL must use HTTPS.");
        if ((latitude.HasValue || longitude.HasValue) && (!latitude.HasValue || !longitude.HasValue ||
            latitude.Value < -90 || latitude.Value > 90 || longitude.Value < -180 || longitude.Value > 180))
            throw new TravelValidationException("Coordinates are invalid.");
        var place = new TravelPlace
        {
            Id = ObjectId.GenerateNewId().ToString(),
            Type = type,
            Name = name.Trim(),
            NormalizedName = Normalize(name),
            Address = address.Trim(),
            WebsiteUrl = websiteUrl,
            Location = latitude.HasValue ? GeoJson.Point(GeoJson.Geographic(longitude!.Value, latitude!.Value)) : null,
            LinkedRangeIds = linkedRangeIds.Distinct().ToArray(),
            CreatedByAccountId = accountId,
            Revision = 1,
            CreationDateTime = DateTime.UtcNow
        };
        return await repository.AddPlaceAsync(place, ct);
    }

    public async Task<TravelPlaceReview?> UpsertReviewAsync(string accountId, string placeId, int rating,
        IReadOnlyList<string> tags, string comment, CancellationToken ct)
    {
        await EnsureConfirmedAsync(accountId, ct);
        if (await repository.GetPlaceAsync(placeId, ct) is null)
            throw new TravelValidationException("Place is unavailable.");
        if (rating is < 1 or > 5 || comment.Trim().Length > 2000)
            throw new TravelValidationException("Review is invalid.");
        var existing = await repository.GetReviewAsync(placeId, accountId, ct);
        var review = new TravelPlaceReview
        {
            Id = existing?.Id ?? ObjectId.GenerateNewId().ToString(),
            PlaceId = placeId,
            AccountId = accountId,
            Rating = rating,
            Tags = tags.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct().Take(12).ToArray(),
            Comment = comment.Trim(),
            IsHidden = existing?.IsHidden ?? false,
            CreatedAt = existing?.CreatedAt ?? DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            Revision = (existing?.Revision ?? 0) + 1,
            CreationDateTime = existing?.CreationDateTime ?? DateTime.UtcNow
        };
        var saved = await repository.UpsertReviewAsync(review, ct);
        await RecalculatePlaceStatsAsync(placeId, ct);
        return saved;
    }

    public async Task<bool> DeleteReviewAsync(string accountId, string placeId, CancellationToken ct)
    {
        await EnsureConfirmedAsync(accountId, ct);
        var deleted = await repository.DeleteReviewAsync(placeId, accountId, ct);
        if (deleted) await RecalculatePlaceStatsAsync(placeId, ct);
        return deleted;
    }

    public async Task<IReadOnlyList<TravelPlaceReview>> ListReviewsAsync(string placeId, CancellationToken ct) =>
        await repository.ListReviewsAsync(placeId, ct);

    public async Task<IReadOnlyList<TravelMatch>> SearchMatchesAsync(string? rangeId, DateTime? from, DateTime? to, string query, CancellationToken ct) =>
        await repository.SearchMatchesAsync(rangeId, from, to, Normalize(query), ct);

    public async Task<IReadOnlyList<TravelMatch>> ResolveMatchesAsync(string accountId, string rangeId, string name, DateTime startDate, CancellationToken ct)
    {
        await EnsureConfirmedAsync(accountId, ct);
        return await repository.ResolveMatchesAsync(rangeId, Normalize(name), startDate, ct);
    }

    public async Task<TravelMatch> CreateMatchAsync(string accountId, string rangeId, string name, DateTime startDate,
        DateTime endDate, string? discipline, string timeZone, CancellationToken ct)
    {
        await EnsureConfirmedAsync(accountId, ct);
        if (await repository.GetRangeAsync(rangeId, ct) is null)
            throw new TravelValidationException("Range is unavailable.");
        if (endDate.Date < startDate.Date || endDate > startDate.AddMonths(18))
            throw new TravelValidationException("Match dates are invalid.");
        var normalized = Normalize(name);
        var key = $"{rangeId}|{startDate:yyyy-MM-dd}|{normalized}";
        var existing = await repository.FindMatchByDedupeKeyAsync(key, ct);
        if (existing is not null) throw new TravelConflictException(existing.Id);
        var match = new TravelMatch
        {
            Id = ObjectId.GenerateNewId().ToString(),
            RangeId = rangeId,
            Name = name.Trim(),
            NormalizedName = normalized,
            StartDate = startDate.Date,
            EndDate = endDate.Date,
            Discipline = discipline,
            TimeZone = string.IsNullOrWhiteSpace(timeZone) ? "Europe/Rome" : timeZone.Trim(),
            DedupeKey = key,
            CreatedByAccountId = accountId,
            Revision = 1,
            CreationDateTime = DateTime.UtcNow
        };
        return await repository.AddMatchAsync(match, ct);
    }

    public async Task<IReadOnlyList<TravelBoardIntention>> GetBoardAsync(string accountId, string matchId, CancellationToken ct)
    {
        var caller = await accounts.GetAccountAsync(accountId, ct);
        var match = await repository.GetMatchAsync(matchId, ct);
        if (caller is null || match is null) return Array.Empty<TravelBoardIntention>();
        var callerIntention = await repository.GetIntentionAsync(matchId, accountId, ct);
        var now = DateTime.UtcNow;
        if (callerIntention is null || callerIntention.IsHidden || callerIntention.ExpiresAt < now)
            return Array.Empty<TravelBoardIntention>();
        if (callerIntention.Status != TravelIntentionStatus.Active)
            return [new TravelBoardIntention(callerIntention, true, 0, "Others", null)];

        var intentions = await repository.ListIntentionsAsync(matchId, ct);
        var result = new List<TravelBoardIntention>();
        foreach (var intention in intentions.Where(x => x.ExpiresAt >= now))
        {
            var compatibility = CompatibilityScore(callerIntention, intention);
            IReadOnlyList<PublicAccountContactHandle>? handles = null;
            var owner = await accounts.GetAccountAsync(intention.AccountId, ct);
            if (owner?.ShareContactsWithAttendees == true)
                handles = owner.ContactHandles;
            result.Add(new TravelBoardIntention(intention, intention.AccountId == accountId, compatibility,
                compatibility >= 80 ? "Best fit" : compatibility >= 40 ? "Same area" : "Others", handles));
        }
        return result.OrderByDescending(x => x.Compatibility).ToArray();
    }

    public async Task<TravelIntention> UpsertIntentionAsync(string accountId, string matchId,
        TravelIntentionRole role, DateTime turnDate, string turnStart, string turnEnd, string arriveBy,
        string leaveAfter, string startArea, string notes, CancellationToken ct)
    {
        await EnsureConfirmedAsync(accountId, ct);
        var match = await repository.GetMatchAsync(matchId, ct);
        if (match is null) throw new TravelValidationException("Match is unavailable.");
        if (turnDate.Date < match.StartDate.Date || turnDate.Date > match.EndDate.Date)
            throw new TravelValidationException("Turn date must be within the match.");
        var expires = match.EndDate.Date.AddDays(7);
        var existing = await repository.GetIntentionAsync(matchId, accountId, ct);
        var intention = new TravelIntention
        {
            Id = existing?.Id ?? ObjectId.GenerateNewId().ToString(),
            MatchId = matchId,
            AccountId = accountId,
            Role = role,
            TurnDate = turnDate.Date,
            TurnStart = turnStart,
            TurnEnd = turnEnd,
            ArriveBy = arriveBy,
            LeaveAfter = leaveAfter,
            StartArea = startArea.Trim(),
            NormalizedStartArea = Normalize(startArea),
            Notes = notes.Trim(),
            Status = existing?.Status ?? TravelIntentionStatus.Active,
            IsHidden = existing?.IsHidden ?? false,
            ExpiresAt = expires,
            Revision = (existing?.Revision ?? 0) + 1,
            CreationDateTime = existing?.CreationDateTime ?? DateTime.UtcNow
        };
        return await repository.UpsertIntentionAsync(intention, ct);
    }

    public async Task<TravelIntention?> OrganizeIntentionAsync(string accountId, string matchId, CancellationToken ct)
    {
        var intention = await repository.GetIntentionAsync(matchId, accountId, ct);
        if (intention is null) return null;
        var organized = intention with { Status = TravelIntentionStatus.Organized, Revision = intention.Revision + 1 };
        return await repository.UpsertIntentionAsync(organized, ct);
    }

    public async Task<bool> DeleteIntentionAsync(string accountId, string matchId, CancellationToken ct) =>
        await repository.DeleteIntentionAsync(matchId, accountId, ct);

    public async Task<TravelReport> AddReportAsync(string accountId, TravelReportTargetKind kind, string targetId, string reason, CancellationToken ct)
    {
        await EnsureConfirmedAsync(accountId, ct);
        if (targetId.Length is < 1 or > 64 || reason.Trim().Length is < 1 or > 1000)
            throw new TravelValidationException("Report is invalid.");
        return await repository.AddReportAsync(new TravelReport
        {
            Id = ObjectId.GenerateNewId().ToString(),
            TargetKind = kind,
            TargetId = targetId,
            ReporterAccountId = accountId,
            Reason = reason.Trim(),
            CreatedAt = DateTime.UtcNow,
            ReviewStatus = TravelReportReviewStatus.Open,
            Revision = 1,
            CreationDateTime = DateTime.UtcNow
        }, ct);
    }

    private async Task EnsureConfirmedAsync(string accountId, CancellationToken ct)
    {
        var account = await accounts.GetAccountAsync(accountId, ct);
        if (account is null || !account.EmailConfirmed)
            throw new TravelValidationException("A confirmed email is required.");
    }

    private async Task RecalculatePlaceStatsAsync(string placeId, CancellationToken ct)
    {
        var place = await repository.GetPlaceAsync(placeId, ct);
        if (place is null) return;
        var reviews = await repository.ListReviewsAsync(placeId, ct);
        var visible = reviews.Where(x => !x.IsHidden).ToArray();
        var tags = visible.SelectMany(x => x.Tags)
            .GroupBy(x => x, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(x => x.Key, x => x.Count(), StringComparer.OrdinalIgnoreCase);
        var updated = place with
        {
            AverageRating = visible.Length == 0 ? 0 : visible.Average(x => x.Rating),
            ReviewCount = visible.Length,
            TagCounts = tags,
            Revision = place.Revision + 1
        };
        await repository.ReplacePlaceAsync(updated, ct);
    }

    private static int CompatibilityScore(TravelIntention a, TravelIntention b)
    {
        var score = 0;
        if (a.Role != b.Role || (a.Role == TravelIntentionRole.Either && b.Role == TravelIntentionRole.Either)) score += 40;
        if (a.NormalizedStartArea == b.NormalizedStartArea && !string.IsNullOrEmpty(a.NormalizedStartArea)) score += 30;
        if (TimeDiff(a.ArriveBy, b.ArriveBy) <= 60 && TimeDiff(a.LeaveAfter, b.LeaveAfter) <= 60) score += 30;
        return score;
    }

    private static int TimeDiff(string a, string b)
    {
        return Math.Abs(ToMinutes(a) - ToMinutes(b));
    }

    private static int ToMinutes(string value)
    {
        var parts = value.Split(':');
        return parts.Length == 2 && int.TryParse(parts[0], out var h) && int.TryParse(parts[1], out var m)
            ? h * 60 + m : int.MaxValue;
    }

    private static string Normalize(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var form = value.Trim().ToUpperInvariant().Normalize(System.Text.NormalizationForm.FormD);
        return new string(form.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark &&
            char.IsLetterOrDigit(c)).ToArray()).Trim();
    }
}
