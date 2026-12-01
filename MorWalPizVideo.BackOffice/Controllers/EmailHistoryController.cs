using System.Security.Claims;
using System.Net.Mail;
using Microsoft.AspNetCore.Mvc;
using MorWalPiz.Contracts.Contracts;
using MorWalPizVideo.BackOffice.Authorization;
using MorWalPizVideo.Domain.EmailHistory;
using MorWalPizVideo.Domain;
using MorWalPizVideo.Models.Constraints;

namespace MorWalPizVideo.BackOffice.Controllers;

[ApiController]
[Route("api/v1/platform/emails")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[AllowUser("perm:" + AuthorizationPermissionKeys.EmailsHistoryView)]
public sealed class EmailHistoryController(
    IEmailHistoryRepository repository,
    INewsletterEmailService emailService,
    TimeProvider timeProvider,
    ILogger<EmailHistoryController> logger) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<EmailHistoryPageContract>> List(
        [FromQuery] string? status, [FromQuery] string? purpose, [FromQuery] DateTimeOffset? fromUtc,
        [FromQuery] DateTimeOffset? toUtc, [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (page is < 1 or > 10000 || pageSize is < 1 or > 50 ||
            (status is not null && !EmailHistoryService.Statuses.Contains(status)) ||
            (purpose is not null && !EmailHistoryService.Purposes.Contains(purpose)) ||
            (fromUtc.HasValue && fromUtc.Value.Offset != TimeSpan.Zero) ||
            (toUtc.HasValue && toUtc.Value.Offset != TimeSpan.Zero) ||
            (fromUtc.HasValue && toUtc.HasValue && fromUtc > toUtc))
            return BadRequest("Invalid email history filters.");

        logger.LogInformation("Email history list accessed by actor {ActorId} at {AccessedAtUtc}",
            User.FindFirstValue("actor_user_id") ?? User.FindFirstValue(ClaimTypes.NameIdentifier), timeProvider.GetUtcNow());
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var filter = new EmailHistoryFilter(status, purpose, fromUtc?.UtcDateTime, toUtc?.UtcDateTime);
        var items = await repository.ListAsync(filter, page, pageSize, now, cancellationToken);
        var total = await repository.CountAsync(filter, now, cancellationToken);
        return Ok(new EmailHistoryPageContract(items.Select(item => new EmailHistorySummaryContract(
            item.Id, item.Recipient, item.Subject, item.Purpose, item.SourceHost, item.Status,
            item.AttemptedAtUtc, item.CompletedAtUtc)).ToArray(), page, pageSize, total));
    }

    [HttpPost("test")]
    public async Task<IActionResult> SendTest(
        [FromBody] SendTestEmailRequestContract request,
        CancellationToken cancellationToken)
    {
        if (request.Subject.Contains('\r') || request.Subject.Contains('\n'))
            return BadRequest("Subject must be a single line.");

        try
        {
            var htmlBody = $"<pre>{System.Net.WebUtility.HtmlEncode(request.Content)}</pre>";
            await emailService.SendAsync(request.Recipient, request.Subject, htmlBody,
                $"test-{Guid.NewGuid():N}", cancellationToken);
            return NoContent();
        }
        catch (SmtpException exception)
        {
            logger.LogWarning("Configured SMTP failed to accept a test email with status {SmtpStatusCode}",
                exception.StatusCode);
            return StatusCode(StatusCodes.Status502BadGateway, new ProblemDetails
            {
                Status = StatusCodes.Status502BadGateway,
                Title = "Test email could not be sent",
                Detail = exception.Message
            });
        }
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<EmailHistoryDetailContract>> Get(string id, CancellationToken cancellationToken)
    {
        if (!MongoDB.Bson.ObjectId.TryParse(id, out _)) return NotFound();
        logger.LogInformation("Email history detail accessed by actor {ActorId} for attempt {AttemptId} at {AccessedAtUtc}",
            User.FindFirstValue("actor_user_id") ?? User.FindFirstValue(ClaimTypes.NameIdentifier), id, timeProvider.GetUtcNow());
        var item = await repository.GetAsync(id, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        return item is null ? NotFound() : Ok(new EmailHistoryDetailContract(item.Id, item.Sender, item.Recipient,
            item.Subject, item.Body, item.BodyFormat, item.Purpose, item.SourceHost, item.Status, item.AttemptedAtUtc,
            item.CompletedAtUtc, item.ExpiresAtUtc, item.FailureCategory, item.ChannelId, item.WorkflowId,
            item.ProviderMessageId, item.ContentRedacted, item.ContentTruncated));
    }
}
