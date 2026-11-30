using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using MorWalPiz.Contracts.Contracts.Travel;
using MorWalPizVideo.Domain.Travel;
using MorWalPizVideo.Models.Models.Travel;
using MorWalPizVideo.MvcHelpers.Authentication;

namespace MorWalPizVideo.ServerAPI.Controllers.Travel;

[ApiController]
[EnableCors("public-account")]
[Authorize(AuthenticationSchemes = PublicAccountSecurity.Scheme)]
[Route("api/v1/travel")]
public sealed class TravelController(TravelService service) : ControllerBase
{
    private string AccountId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

    [HttpGet("ranges")]
    public async Task<IActionResult> Ranges([FromQuery] string? query, CancellationToken ct) =>
        Ok(await service.SearchRangesAsync(query ?? string.Empty, ct));

    [HttpGet("ranges/{id}")]
    public async Task<IActionResult> RangeDetail(string id, CancellationToken ct)
    {
        var range = await service.GetRangeAsync(id, ct);
        if (range is null) return NotFound();
        var tips = await service.ListTipsAsync(id, ct);
        return Ok(new { range, tips });
    }

    [HttpPost("ranges/resolve")]
    public async Task<IActionResult> ResolveRanges(ResolveTravelRangeRequest request, CancellationToken ct) =>
        Ok(await service.ResolveRangesAsync(request.Name, request.Region, ct));

    [HttpPost("ranges")]
    public async Task<IActionResult> CreateRange(CreateTravelRangeRequest request, CancellationToken ct)
    {
        if (!PublicAccountSecurity.HasValidCsrf(Request)) return StatusCode(403);
        try { return Ok(await service.CreateRangeAsync(AccountId, request.Name, request.Address, request.Region,
            request.Latitude, request.Longitude, ct)); }
        catch (TravelValidationException ex) { return ValidationProblem(ex.Message); }
    }

    [HttpPost("ranges/{id}/tips")]
    public async Task<IActionResult> CreateTip(string id, CreateTravelTipRequest request, CancellationToken ct)
    {
        if (!PublicAccountSecurity.HasValidCsrf(Request)) return StatusCode(403);
        try { return Ok(await service.AddTipAsync(AccountId, id, request.Type, request.Text, ct)); }
        catch (TravelValidationException ex) { return ValidationProblem(ex.Message); }
    }

    [HttpPut("ranges/{rangeId}/tips/{tipId}")]
    public async Task<IActionResult> UpdateTip(string tipId, long revision, CreateTravelTipRequest request, CancellationToken ct)
    {
        if (!PublicAccountSecurity.HasValidCsrf(Request)) return StatusCode(403);
        try
        {
            var tip = await service.UpdateTipAsync(AccountId, tipId, request.Type, request.Text, revision, ct);
            return tip is null ? NotFound() : Ok(tip);
        }
        catch (TravelValidationException ex) { return ValidationProblem(ex.Message); }
        catch (TravelConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpDelete("ranges/{rangeId}/tips/{tipId}")]
    public async Task<IActionResult> DeleteTip(string tipId, [FromQuery] long revision, CancellationToken ct)
    {
        if (!PublicAccountSecurity.HasValidCsrf(Request)) return StatusCode(403);
        try { return await service.DeleteTipAsync(AccountId, tipId, revision, ct) ? NoContent() : NotFound(); }
        catch (TravelValidationException ex) { return ValidationProblem(ex.Message); }
    }

    [HttpGet("places")]
    public async Task<IActionResult> Places([FromQuery] TravelPlaceType? type, [FromQuery] string? rangeId,
        [FromQuery] string? matchId, [FromQuery] string? query, CancellationToken ct) =>
        Ok(await service.SearchPlacesAsync(type, rangeId, matchId, query ?? string.Empty, ct));

    [HttpGet("places/{id}")]
    public async Task<IActionResult> PlaceDetail(string id, CancellationToken ct)
    {
        var place = await service.GetPlaceAsync(id, ct);
        if (place is null) return NotFound();
        return Ok(new { place, reviews = await service.ListReviewsAsync(id, ct) });
    }

    [HttpPost("places")]
    public async Task<IActionResult> CreatePlace(CreateTravelPlaceRequest request, CancellationToken ct)
    {
        if (!PublicAccountSecurity.HasValidCsrf(Request)) return StatusCode(403);
        try { return Ok(await service.CreatePlaceAsync(AccountId, request.Type, request.Name, request.Address,
            request.WebsiteUrl, request.Latitude, request.Longitude, request.LinkedRangeIds, ct)); }
        catch (TravelValidationException ex) { return ValidationProblem(ex.Message); }
    }

    [HttpPut("places/{id}/reviews/mine")]
    public async Task<IActionResult> UpsertReview(string id, UpsertTravelReviewRequest request, CancellationToken ct)
    {
        if (!PublicAccountSecurity.HasValidCsrf(Request)) return StatusCode(403);
        try { return Ok(await service.UpsertReviewAsync(AccountId, id, request.Rating, request.Tags, request.Comment, ct)); }
        catch (TravelValidationException ex) { return ValidationProblem(ex.Message); }
    }

    [HttpDelete("places/{id}/reviews/mine")]
    public async Task<IActionResult> DeleteReview(string id, CancellationToken ct)
    {
        if (!PublicAccountSecurity.HasValidCsrf(Request)) return StatusCode(403);
        return await service.DeleteReviewAsync(AccountId, id, ct) ? NoContent() : NotFound();
    }

    [HttpGet("matches")]
    public async Task<IActionResult> Matches([FromQuery] string? rangeId, [FromQuery] DateTime? from,
        [FromQuery] DateTime? to, [FromQuery] string? query, CancellationToken ct) =>
        Ok(await service.SearchMatchesAsync(rangeId, from, to, query ?? string.Empty, ct));

    [HttpPost("matches/resolve")]
    public async Task<IActionResult> ResolveMatches(ResolveTravelMatchRequest request, CancellationToken ct)
    {
        try { return Ok(await service.ResolveMatchesAsync(AccountId, request.RangeId, request.Name, request.StartDate, ct)); }
        catch (TravelValidationException ex) { return ValidationProblem(ex.Message); }
    }

    [HttpPost("matches")]
    public async Task<IActionResult> CreateMatch(CreateTravelMatchRequest request, CancellationToken ct)
    {
        if (!PublicAccountSecurity.HasValidCsrf(Request)) return StatusCode(403);
        try { return Ok(await service.CreateMatchAsync(AccountId, request.RangeId, request.Name, request.StartDate,
            request.EndDate, request.Discipline, request.TimeZone, ct)); }
        catch (TravelValidationException ex) { return ValidationProblem(ex.Message); }
        catch (TravelConflictException ex) { return Conflict(new ProblemDetails { Title = "A matching event already exists.", Detail = ex.Message }); }
    }

    [HttpGet("matches/{id}/board")]
    public async Task<IActionResult> Board(string id, CancellationToken ct) =>
        Ok(await service.GetBoardAsync(AccountId, id, ct));

    [HttpPut("matches/{id}/intentions/mine")]
    public async Task<IActionResult> UpsertIntention(string id, UpsertTravelIntentionRequest request, CancellationToken ct)
    {
        if (!PublicAccountSecurity.HasValidCsrf(Request)) return StatusCode(403);
        try { return Ok(await service.UpsertIntentionAsync(AccountId, id, request.Role, request.TurnDate,
            request.TurnStart, request.TurnEnd, request.ArriveBy, request.LeaveAfter, request.StartArea,
            request.Notes, ct)); }
        catch (TravelValidationException ex) { return ValidationProblem(ex.Message); }
    }

    [HttpPost("matches/{id}/intentions/mine/organized")]
    public async Task<IActionResult> OrganizeIntention(string id, CancellationToken ct)
    {
        if (!PublicAccountSecurity.HasValidCsrf(Request)) return StatusCode(403);
        var intention = await service.OrganizeIntentionAsync(AccountId, id, ct);
        return intention is null ? NotFound() : Ok(intention);
    }

    [HttpDelete("matches/{id}/intentions/mine")]
    public async Task<IActionResult> DeleteIntention(string id, CancellationToken ct)
    {
        if (!PublicAccountSecurity.HasValidCsrf(Request)) return StatusCode(403);
        return await service.DeleteIntentionAsync(AccountId, id, ct) ? NoContent() : NotFound();
    }

    [HttpPost("reports")]
    public async Task<IActionResult> Report(CreateTravelReportRequest request, CancellationToken ct)
    {
        if (!PublicAccountSecurity.HasValidCsrf(Request)) return StatusCode(403);
        try { return Ok(await service.AddReportAsync(AccountId, request.TargetKind, request.TargetId, request.Reason, ct)); }
        catch (TravelValidationException ex) { return ValidationProblem(ex.Message); }
    }

    [HttpGet("dashboard")]
    public async Task<IActionResult> Dashboard(CancellationToken ct)
    {
        var ranges = await service.SearchRangesAsync(string.Empty, ct);
        var places = await service.SearchPlacesAsync(null, null, null, string.Empty, ct);
        var matches = await service.SearchMatchesAsync(null, null, null, string.Empty, ct);
        return Ok(new TravelDashboardContract
        {
            RangeCount = ranges.Count,
            PlaceCount = places.Count,
            MatchCount = matches.Count,
            IntentionCount = 0
        });
    }
}
