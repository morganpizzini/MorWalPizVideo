using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Security.Claims;
using MorWalPiz.Contracts.Contracts;
using MorWalPizVideo.Domain.Feedback;
using MorWalPizVideo.MvcHelpers.Authentication;

namespace MorWalPizVideo.ServerAPI.Controllers;

[ApiController]
[EnableCors("public-account")]
[Route("api/v1/feedback")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FeedbackController(FeedbackService feedbackService) : ControllerBase
{
    [HttpPost]
    [AllowAnonymous]
    [EnableRateLimiting("public-feedback")]
    [RequestSizeLimit(16 * 1024)]
    public async Task<ActionResult<FeedbackReceiptContract>> Submit(
        SubmitFeedbackRequest request,
        CancellationToken cancellationToken)
    {
        if (!PublicAccountSecurity.HasValidCsrf(Request))
            return StatusCode(StatusCodes.Status403Forbidden);

        var authentication = await HttpContext.AuthenticateAsync(PublicAccountSecurity.Scheme);
        var principal = authentication.Succeeded ? authentication.Principal : null;
        try
        {
            var result = await feedbackService.SubmitAsync(new FeedbackSubmissionCommand(
                request.RequestId, request.Description, request.Context.Application, request.Context.PagePath,
                request.Context.ComponentKey, request.Context.ClientRelease, request.Context.UserAgent,
                request.Context.Language, request.Context.Timezone, request.Context.ViewportWidth,
                request.Context.ViewportHeight, request.Context.Online), principal, cancellationToken);
            return result.Existing
                ? Ok(new FeedbackReceiptContract(result.Feedback.Id, result.Feedback.CreationDateTime, result.Feedback.ReporterAccountId is not null))
                : Created(string.Empty, new FeedbackReceiptContract(result.Feedback.Id, result.Feedback.CreationDateTime, result.Feedback.ReporterAccountId is not null));
        }
        catch (FeedbackValidationException exception) { return BadRequest(new ProblemDetails { Title = exception.Message }); }
        catch (FeedbackConflictException) { return Conflict(new ProblemDetails { Title = "The feedback request conflicts with an existing submission." }); }
    }

    [HttpGet("mine")]
    [Authorize(AuthenticationSchemes = PublicAccountSecurity.Scheme)]
    public async Task<ActionResult<WorkshopFeedbackPageContract>> Mine(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (page is < 1 or > 10000 || pageSize is < 1 or > 50) return BadRequest("Invalid pagination.");
        var accountId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(accountId)) return Unauthorized();
        var items = await feedbackService.ListForReporterAsync(accountId, page, pageSize, cancellationToken);
        var total = await feedbackService.CountForReporterAsync(accountId, cancellationToken);
        return Ok(new WorkshopFeedbackPageContract(items.Select(item => new WorkshopFeedbackStatusItemContract(
            item.Id, item.Description, item.PagePath, item.ComponentKey, item.Status.ToString(),
            item.Revision, item.CreationDateTime, item.UpdatedAtUtc)).ToArray(), page, pageSize, total));
    }

    [HttpGet("mine/unread-summary")]
    [Authorize(AuthenticationSchemes = PublicAccountSecurity.Scheme)]
    public async Task<ActionResult<FeedbackUnreadSummaryContract>> UnreadSummary(CancellationToken cancellationToken)
    {
        var accountId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(accountId)) return Unauthorized();
        var unreadCount = await feedbackService.CountUnreadForReporterAsync(accountId, cancellationToken);
        return Ok(new FeedbackUnreadSummaryContract(unreadCount));
    }

    [HttpPost("mine/seen")]
    [Authorize(AuthenticationSchemes = PublicAccountSecurity.Scheme)]
    public async Task<IActionResult> AcknowledgeSeen(
        AcknowledgeFeedbackSeenRequest request,
        CancellationToken cancellationToken)
    {
        if (!PublicAccountSecurity.HasValidCsrf(Request)) return StatusCode(StatusCodes.Status403Forbidden);
        if (request.Items is null or { Count: < 1 or > 50 } ||
            request.Items.Any(item => item is null || string.IsNullOrWhiteSpace(item.Id) || item.DisplayedRevision < 1))
            return BadRequest("Invalid acknowledgement list.");
        var accountId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(accountId)) return Unauthorized();
        foreach (var item in request.Items)
            await feedbackService.AcknowledgeSeenRevisionAsync(item.Id, accountId, item.DisplayedRevision, cancellationToken);
        return NoContent();
    }
}
