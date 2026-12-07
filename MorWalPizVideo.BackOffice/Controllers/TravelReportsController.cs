using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;
using MorWalPizVideo.BackOffice.Authentication;
using MorWalPizVideo.BackOffice.Authorization;
using MorWalPizVideo.BackOffice.Services;
using MorWalPiz.Contracts.Contracts;
using MorWalPiz.Contracts.Contracts.Travel;
using MorWalPizVideo.Models.Constraints;
using MorWalPizVideo.Models.Models.Travel;

namespace MorWalPizVideo.BackOffice.Controllers;

public sealed record TravelReportModerationRequest(string Action, long ExpectedRevision);

[ApiController]
[Route("api/v1/travel-reports")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class TravelReportsController(IMongoDatabase database, IFeedbackTriageSummaryProvider triageProvider) : ControllerBase
{
    [HttpGet]
    [AllowUser(AuthorizationPermissionKeys.TravelReportsView, AuthorizationPermissionKeys.TravelReportsManage)]
    public async Task<IActionResult> List([FromQuery] TravelReportReviewStatus? status,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        if (page < 1 || pageSize is < 1 or > 50) return BadRequest("Invalid pagination.");
        var filter = status.HasValue
            ? Builders<TravelReport>.Filter.Eq(x => x.ReviewStatus, status.Value)
            : Builders<TravelReport>.Filter.Empty;
        var collection = database.GetCollection<TravelReport>(DbCollections.TravelReports);
        var items = await collection.Find(filter).SortByDescending(x => x.CreatedAt)
            .Skip((page - 1) * pageSize).Limit(pageSize).ToListAsync(ct);
        var total = await collection.CountDocumentsAsync(filter, cancellationToken: ct);
        var triage = await triageProvider.GetSummariesAsync("TravelReport", items.Select(item => item.Id), ct);
        var projected = items.Select(item => new TravelReportAdminItemContract(
            item.Id, item.TargetKind, item.TargetId, item.Reason, item.CreatedAt, item.ReviewStatus, item.Revision,
            triage.TryGetValue(item.Id, out var summary) ? new FeedbackTriageSummaryContract(
                summary.State, summary.Category, summary.Confidence, summary.ErrorCode, summary.IssueNumber, summary.IssueUrl) : null)).ToArray();
        return Ok(new TravelReportAdminPageContract(projected, page, pageSize, total));
    }

    [HttpGet("{id}")]
    [AllowUser(AuthorizationPermissionKeys.TravelReportsView, AuthorizationPermissionKeys.TravelReportsManage)]
    public async Task<IActionResult> Get(string id, CancellationToken ct)
    {
        var report = await database.GetCollection<TravelReport>(DbCollections.TravelReports)
            .Find(x => x.Id == id).FirstOrDefaultAsync(ct);
        if (report is null) return NotFound();
        var summary = await triageProvider.GetSummaryAsync("TravelReport", id, ct);
        var triage = summary is null ? null : new FeedbackTriageSummaryContract(
            summary.State, summary.Category, summary.Confidence, summary.ErrorCode, summary.IssueNumber, summary.IssueUrl);
        return Ok(new TravelReportAdminItemContract(
            report.Id, report.TargetKind, report.TargetId, report.Reason, report.CreatedAt,
            report.ReviewStatus, report.Revision, triage));
    }

    [HttpPut("{id}/moderation")]
    [AllowUser(AuthorizationPermissionKeys.TravelReportsManage)]
    [RequireCookieAntiforgery]
    public async Task<IActionResult> Moderate(string id, TravelReportModerationRequest request, CancellationToken ct)
    {
        var hide = request.Action.Equals("hide", StringComparison.OrdinalIgnoreCase);
        var dismiss = request.Action.Equals("dismiss", StringComparison.OrdinalIgnoreCase);
        var restore = request.Action.Equals("restore", StringComparison.OrdinalIgnoreCase);
        if (!hide && !dismiss && !restore) return BadRequest("Invalid moderation action.");

        var collection = database.GetCollection<TravelReport>(DbCollections.TravelReports);
        var report = await collection.Find(x => x.Id == id).FirstOrDefaultAsync(ct);
        if (report is null) return NotFound();
        if (report.Revision != request.ExpectedRevision)
            return Conflict(new ProblemDetails { Title = "The report changed. Reload and retry." });

        if (hide || restore)
        {
            var changed = await SetTargetVisibilityAsync(report.TargetKind, report.TargetId, hide, ct);
            if (!changed) return NotFound(new ProblemDetails { Title = "The reported target is unavailable." });
        }
        else if (dismiss)
        {
            // Dismissal keeps the target visible.
        }

        var moderatorId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var updated = report with
        {
            ReviewStatus = dismiss ? TravelReportReviewStatus.Dismissed : TravelReportReviewStatus.Reviewed,
            Revision = report.Revision + 1,
            ModeratorId = moderatorId,
            ModeratedAt = DateTime.UtcNow
        };
        await collection.ReplaceOneAsync(x => x.Id == id && x.Revision == request.ExpectedRevision, updated,
            cancellationToken: ct);
        return Ok(updated);
    }

    private async Task<bool> SetTargetVisibilityAsync(TravelReportTargetKind kind, string id, bool hidden, CancellationToken ct)
    {
        if (kind == TravelReportTargetKind.Range)
            return await SetVisibilityAsync<TravelRange>(DbCollections.TravelRanges, id,
                Builders<TravelRange>.Update.Set(x => x.IsHidden, hidden), ct);
        if (kind == TravelReportTargetKind.Place)
            return await SetVisibilityAsync<TravelPlace>(DbCollections.TravelPlaces, id,
                Builders<TravelPlace>.Update.Set(x => x.IsHidden, hidden), ct);
        if (kind == TravelReportTargetKind.Review)
            return await SetVisibilityAsync<TravelPlaceReview>(DbCollections.TravelPlaceReviews, id,
                Builders<TravelPlaceReview>.Update.Set(x => x.IsHidden, hidden), ct);
        if (kind == TravelReportTargetKind.Tip)
            return await SetVisibilityAsync<TravelRangeTip>(DbCollections.TravelRangeTips, id,
                Builders<TravelRangeTip>.Update.Set(x => x.IsHidden, hidden), ct);
        if (kind == TravelReportTargetKind.Match)
            return await SetVisibilityAsync<TravelMatch>(DbCollections.TravelMatches, id,
                Builders<TravelMatch>.Update.Set(x => x.IsHidden, hidden), ct);
        if (kind == TravelReportTargetKind.Intention)
            return await SetVisibilityAsync<TravelIntention>(DbCollections.TravelIntentions, id,
                Builders<TravelIntention>.Update.Set(x => x.IsHidden, hidden), ct);
        return false;
    }

    private async Task<bool> SetVisibilityAsync<T>(string collectionName, string id,
        UpdateDefinition<T> update, CancellationToken ct) where T : MorWalPizVideo.Server.Models.BaseEntity
    {
        var result = await database.GetCollection<T>(collectionName).UpdateOneAsync(
            x => x.Id == id, update, cancellationToken: ct);
        return result.MatchedCount == 1;
    }
}
