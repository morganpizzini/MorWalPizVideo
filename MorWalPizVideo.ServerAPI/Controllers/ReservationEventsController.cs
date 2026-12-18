using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using MorWalPiz.Contracts.Contracts;
using MorWalPizVideo.MvcHelpers.Authentication;
using MorWalPizVideo.ServerAPI.Security;
using MorWalPizVideo.Server.Models;
using MorWalPizVideo.Server.Services;
using MorWalPizVideo.Server.Utils;

namespace MorWalPizVideo.ServerAPI.Controllers;

[ApiController]
[EnableCors("public-account")]
[Route("api/v1/reservation-events")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ReservationEventsController(
    IReservationEventService reservationService,
    IContentService contentService,
    ICalendarService calendarService,
    IConfiguration configuration,
    ILogger<ReservationEventsController> logger) : ControllerBase
{
    [AllowAnonymous]
    [HttpGet]
    public async Task<ActionResult<ReservationPageContract<PublicReservationEventContract>>> List(
        [FromQuery] int pageSize = 10)
    {
        if (!IsFeatureEnabled())
            return NotFound();
        if (pageSize is < 1 or > 20)
            return BadRequest(new { code = "invalid_page_size" });

        var channelId = await ResolvePublicChannelIdAsync();
        if (channelId is null)
            return NotFound();

        var events = await reservationService.GetPublishedEventsAsync(channelId);
        var items = events.Take(pageSize)
            .Select(item => ReservationContractUtils.ToPublicEvent(
                item,
                item.SourceTitleSnapshot,
                DateTime.UtcNow))
            .ToArray();

        return Ok(new ReservationPageContract<PublicReservationEventContract>
        {
            Items = items,
            NextCursor = null
        });
    }

    [AllowAnonymous]
    [HttpGet("{eventId}")]
    public async Task<ActionResult<PublicReservationEventContract>> Get(string eventId)
    {
        if (!IsFeatureEnabled())
            return NotFound();
        var channelId = await ResolvePublicChannelIdAsync();
        if (channelId is null)
            return NotFound();
        var item = await reservationService.GetPublishedEventAsync(channelId, eventId);
        if (item is null)
            return NotFound();
        return Ok(ReservationContractUtils.ToPublicEvent(
            item,
            item.SourceTitleSnapshot,
            DateTime.UtcNow));
    }

    [AllowAnonymous]
    [HttpGet("by-slug/{slug}")]
    public async Task<ActionResult<PublicReservationEventContract>> GetBySlug(string slug)
    {
        if (!IsFeatureEnabled())
            return NotFound();
        var channelId = await ResolvePublicChannelIdAsync();
        if (channelId is null)
            return NotFound();
        var item = await reservationService.GetPublishedEventBySlugAsync(channelId, slug);
        if (item is null)
            return NotFound();
        return Ok(ReservationContractUtils.ToPublicEvent(
            item,
            item.SourceTitleSnapshot,
            DateTime.UtcNow));
    }

    [Authorize(AuthenticationSchemes = PublicAccountSecurity.Scheme)]
    [HttpGet("{eventId}/mine")]
    public async Task<ActionResult<IReadOnlyList<ReservationRequestContract>>> Mine(string eventId)
    {
        var accountId = CurrentAccountId();
        if (accountId is null)
            return Unauthorized();
        var channelId = await ResolvePublicChannelIdAsync();
        if (channelId is null)
            return NotFound();
        var result = await reservationService.GetMineAsync(channelId, eventId, accountId);
        if (result is null)
            return Ok(Array.Empty<ReservationRequestContract>());
        var (item, requests) = result.Value;
        var sourceEvent = await calendarService.GetAsync(item.CalendarEventId, item.ChannelId);
        var title = sourceEvent?.Title ?? item.SourceTitleSnapshot;
        var now = DateTime.UtcNow;
        return Ok(requests
            .Where(request => request.RetainedUntilUtc > now)
            .Select(request => ReservationContractUtils.ToRequest(item, request, title))
            .ToArray());
    }

    [Authorize(AuthenticationSchemes = PublicAccountSecurity.Scheme)]
    [HttpPost("{eventId}/requests")]
    [ServiceFilter(typeof(ReservationAdmissionRateLimitFilter))]
    public async Task<ActionResult<ReservationRequestContract>> Create(
        string eventId,
        [FromBody] CreateReservationRequest request)
    {
        var accountId = CurrentAccountId();
        if (accountId is null)
            return Unauthorized();
        if (!IsFeatureEnabled())
            return Conflict(new { code = "reservations_disabled" });
        if (!PublicAccountSecurity.HasValidCsrf(Request))
            return StatusCode(StatusCodes.Status403Forbidden, new { code = "csrf_invalid" });

        var channelId = await ResolvePublicChannelIdAsync();
        if (channelId is null)
            return NotFound();

        try
        {
            var result = await reservationService.CreateRequestAsync(
                channelId,
                eventId,
                accountId,
                new CreateReservationCommand(
                    request.SlotId,
                    request.FormVersion,
                    request.Answers,
                    request.IdempotencyKey));
            var sourceEvent = await calendarService.GetAsync(eventId, channelId);
            var title = sourceEvent?.Title ?? result.Event.SourceTitleSnapshot;
            return result.WasReplay
                ? Ok(ReservationContractUtils.ToRequest(result.Event, result.Request, title))
                : CreatedAtAction(
                    nameof(Mine),
                    new { eventId },
                    ReservationContractUtils.ToRequest(result.Event, result.Request, title));
        }
        catch (ReservationEventException exception)
        {
            return MapException(exception);
        }
    }

    [Authorize(AuthenticationSchemes = PublicAccountSecurity.Scheme)]
    [HttpGet("/api/v1/profile/reservations")]
    public async Task<ActionResult<ReservationPageContract<ReservationRequestContract>>> History(
        [FromQuery] string? cursor,
        [FromQuery] int pageSize = 20)
    {
        var accountId = CurrentAccountId();
        if (accountId is null)
            return Unauthorized();
        try
        {
            var page = await reservationService.GetHistoryAsync(accountId, cursor, pageSize);
            var items = page.Items.Select(record =>
                ReservationContractUtils.ToRequest(
                    record.Event,
                    record.Request,
                    record.EventTitle)).ToArray();
            return Ok(new ReservationPageContract<ReservationRequestContract>
            {
                Items = items,
                NextCursor = page.NextCursor
            });
        }
        catch (ReservationEventException exception)
        {
            return MapException(exception);
        }
    }

    [Authorize(AuthenticationSchemes = PublicAccountSecurity.Scheme)]
    [HttpPut("/api/v1/profile/reservations/{requestId}/answers")]
    public async Task<ActionResult<ReservationRequestContract>> UpdateAnswers(
        string requestId,
        [FromBody] UpdateReservationAnswersRequest request)
    {
        var accountId = CurrentAccountId();
        if (accountId is null)
            return Unauthorized();
        if (!PublicAccountSecurity.HasValidCsrf(Request))
            return StatusCode(StatusCodes.Status403Forbidden, new { code = "csrf_invalid" });

        try
        {
            var result = await reservationService.UpdateAnswersAsync(
                accountId,
                requestId,
                request.Revision,
                request.FormVersion,
                request.Answers);
            var sourceEvent = await calendarService.GetAsync(
                result.Event.CalendarEventId,
                result.Event.ChannelId);
            var title = sourceEvent?.Title ?? result.Event.SourceTitleSnapshot;
            return Ok(ReservationContractUtils.ToRequest(result.Event, result.Request, title));
        }
        catch (ReservationEventException exception)
        {
            return MapException(exception);
        }
    }

    [Authorize(AuthenticationSchemes = PublicAccountSecurity.Scheme)]
    [HttpPost("/api/v1/profile/reservations/{requestId}/revoke")]
    public async Task<ActionResult<ReservationRequestContract>> RevokeMyRequest(
        string requestId,
        [FromBody] ReservationRevisionRequest request)
    {
        var accountId = CurrentAccountId();
        if (accountId is null)
            return Unauthorized();
        if (!PublicAccountSecurity.HasValidCsrf(Request))
            return StatusCode(StatusCodes.Status403Forbidden, new { code = "csrf_invalid" });

        try
        {
            var result = await reservationService.RevokeMyRequestAsync(
                accountId,
                requestId,
                request.Revision);
            var sourceEvent = await calendarService.GetAsync(
                result.Event.CalendarEventId,
                result.Event.ChannelId);
            var title = sourceEvent?.Title ?? result.Event.SourceTitleSnapshot;
            return Ok(ReservationContractUtils.ToRequest(result.Event, result.Request, title));
        }
        catch (ReservationEventException exception)
        {
            return MapException(exception);
        }
    }

    private bool IsFeatureEnabled() =>
        configuration.GetValue<bool>($"FeatureManagement:{MyFeatureFlags.EnablePublicEventReservations}");

    private async Task<string?> ResolvePublicChannelIdAsync()
    {
        var configuredId = configuration["YouTubeChannelId"]?.Trim();
        if (string.IsNullOrEmpty(configuredId))
        {
            logger.LogWarning("Public reservation channel is not configured");
            return null;
        }

        var channel = await contentService.GetChannelByIdAsync(configuredId);
        if (channel is null)
        {
            logger.LogWarning(
                "Public reservation channel could not be resolved {ConfiguredChannelId}",
                configuredId);
            return null;
        }

        return channel.ChannelId;
    }

    private string? CurrentAccountId() =>
        User.FindFirstValue(ClaimTypes.NameIdentifier);

    private ActionResult MapException(ReservationEventException exception)
    {
        var body = new { code = exception.Code, message = exception.Message };
        return exception.Kind switch
        {
            ReservationErrorKind.NotFound => NotFound(body),
            ReservationErrorKind.Validation => BadRequest(body),
            ReservationErrorKind.Conflict or ReservationErrorKind.Disabled => Conflict(body),
            _ => StatusCode(StatusCodes.Status500InternalServerError, new { code = "reservation_error" })
        };
    }
}
