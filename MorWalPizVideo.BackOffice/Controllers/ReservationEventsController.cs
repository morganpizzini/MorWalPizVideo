using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Text;
using MorWalPiz.Contracts.Contracts;
using MorWalPizVideo.BackOffice.Authorization;
using MorWalPizVideo.BackOffice.Authentication;
using MorWalPizVideo.BackOffice.Configuration;
using MorWalPizVideo.BackOffice.Services;
using MorWalPizVideo.Domain.Accounts;
using MorWalPizVideo.Models.Constraints;
using MorWalPizVideo.Models.Models;
using MorWalPizVideo.Server.Models;
using MorWalPizVideo.Server.Services;
using MorWalPizVideo.Server.Services.Interfaces;
using MorWalPizVideo.Server.Utils;

namespace MorWalPizVideo.BackOffice.Controllers;

[ApiController]
[Route("api/v1/reservation-events")]
[Authorize]
[RequireChannelScope]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ReservationEventsController(
    IReservationEventService reservationService,
    ICustomFormRepository formRepository,
    ICalendarService calendarService,
    IPublicAccountService accountService,
    TimeProvider timeProvider,
    IConfiguration configuration,
    ILogger<ReservationEventsController> logger) : ControllerBase
{
    [HttpGet("forms")]
    [AllowUser(AuthorizationPermissionKeys.CalendarView, AuthorizationPermissionKeys.CalendarManage)]
    public async Task<ActionResult<IReadOnlyList<AdminReservationFormSourceContract>>> GetFormSources()
    {
        var channelId = HttpContext.GetChannelContext().ChannelId;
        var forms = await formRepository.GetItemsAsync(form => form.ChannelId == channelId);
        return Ok(forms
            .Where(form => form.EffectiveLifecycle == CustomFormLifecycle.Online)
            .OrderBy(form => form.Title, StringComparer.CurrentCulture)
            .Select(form => new AdminReservationFormSourceContract
            {
                Id = form.Id,
                Title = form.Title
            })
            .ToArray());
    }

    [HttpGet]
    [AllowUser(AuthorizationPermissionKeys.CalendarView, AuthorizationPermissionKeys.CalendarManage)]
    public async Task<ActionResult<ReservationPageContract<AdminReservationEventSummaryContract>>> List(
        [FromQuery] string? cursor,
        [FromQuery] int pageSize = 50)
    {
        if (pageSize is < 1 or > 100)
            return BadRequest(new { code = "invalid_page_size" });
        if (!TryDecodeCursor(cursor, out var afterCalendarEventId, out var afterId))
            return BadRequest(new { code = "invalid_cursor" });

        var channelId = HttpContext.GetChannelContext().ChannelId;
        var candidates = await reservationService.GetAdminEventsAsync(
            channelId,
            afterCalendarEventId,
            afterId,
            pageSize + 1);
        var hasMore = candidates.Count > pageSize;
        var events = candidates.Take(pageSize).ToArray();
        var summaries = new List<AdminReservationEventSummaryContract>(events.Length);
        foreach (var item in events)
        {
            var sourceEvent = await calendarService.GetAsync(item.CalendarEventId, channelId);
            var now = timeProvider.GetUtcNow().UtcDateTime;
            summaries.Add(new AdminReservationEventSummaryContract
            {
                Id = item.Id,
                CalendarEventId = item.CalendarEventId,
                EventTitle = sourceEvent?.Title ?? item.SourceTitleSnapshot,
                Slug = item.Slug ?? ReservationEventSlug.FromTitle(
                    sourceEvent?.Title ?? item.SourceTitleSnapshot),
                SourceEventMissing = sourceEvent is null,
                Published = item.Published,
                Revision = item.Revision,
                TimeZone = item.TimeZone,
                SlotCount = item.Slots.Length,
                ActiveRequestCount = item.Requests.Count(request =>
                    request.RetainedUntilUtc > now &&
                    request.Status is ReservationRequestStatus.Pending or ReservationRequestStatus.Accepted),
                LifetimeRequestCount = item.LifetimeRequestCount
            });
        }

        return Ok(new ReservationPageContract<AdminReservationEventSummaryContract>
        {
            Items = summaries
                .ToArray(),
            NextCursor = hasMore && events.Length > 0
                ? EncodeCursor(events[^1].CalendarEventId, events[^1].Id)
                : null
        });
    }

    [HttpGet("calendar-event-ids")]
    [AllowUser(AuthorizationPermissionKeys.CalendarView, AuthorizationPermissionKeys.CalendarManage)]
    public async Task<ActionResult<IReadOnlyList<string>>> GetCalendarEventIdsWithReservations(
        [FromQuery] string[] ids)
    {
        if (ids.Length > 100)
            return BadRequest(new { code = "too_many_calendar_events" });
        if (ids.Any(string.IsNullOrWhiteSpace))
            return BadRequest(new { code = "invalid_calendar_event_ids" });

        try
        {
            return Ok(await reservationService.GetCalendarEventIdsWithReservationsAsync(
                HttpContext.GetChannelContext().ChannelId,
                ids));
        }
        catch (ReservationEventException exception)
        {
            return MapException(exception);
        }
    }

    [HttpPost("migration/backfill-slugs")]
    [AllowUser(AuthorizationPermissionKeys.CalendarUpdate, AuthorizationPermissionKeys.CalendarManage)]
    public async Task<ActionResult<object>> BackfillSlugs(
        [FromQuery] string? cursor,
        [FromQuery] int pageSize = 50)
    {
        if (pageSize is < 1 or > 100)
            return BadRequest(new { code = "invalid_page_size" });
        if (!TryDecodeCursor(cursor, out var afterCalendarEventId, out var afterId))
            return BadRequest(new { code = "invalid_cursor" });

        var channelId = HttpContext.GetChannelContext().ChannelId;
        try
        {
            var result = await reservationService.BackfillMissingSlugsAsync(
                channelId,
                afterCalendarEventId,
                afterId,
                pageSize);
            return Ok(new
            {
                updatedCount = result.UpdatedCount,
                nextCursor = result.NextCalendarEventId is not null && result.NextId is not null
                    ? EncodeCursor(result.NextCalendarEventId, result.NextId)
                    : null
            });
        }
        catch (ReservationEventException exception)
        {
            return MapException(exception);
        }
    }

    [HttpGet("{eventId}")]
    [AllowUser(AuthorizationPermissionKeys.CalendarView, AuthorizationPermissionKeys.CalendarManage)]
    public async Task<ActionResult<AdminReservationEventContract>> Get(string eventId)
    {
        var channelId = HttpContext.GetChannelContext().ChannelId;
        var item = await reservationService.GetAdminEventAsync(channelId, eventId);
        var sourceEvent = await calendarService.GetAsync(eventId, channelId);
        if (item is null && sourceEvent is null)
            return NotFound();
        if (item is null)
            return Ok(new AdminReservationEventContract
            {
                Id = string.Empty,
                CalendarEventId = eventId,
                EventTitle = sourceEvent!.Title,
                Slug = ReservationEventSlug.FromTitle(sourceEvent.Title),
                SourceEventMissing = false,
                TimeZone = "Europe/Rome",
                Published = false,
                Revision = 0,
                ConfigurationRevision = 0,
                MaxActiveRequestsPerAccount = 1,
                WithdrawalLimitDays = 0,
                Form = new ReservationFormContract
                {
                    Version = 1,
                    Title = sourceEvent.Title,
                    Description = string.Empty,
                    Questions = []
                },
                Slots = [],
                LifetimeRequestCount = 0
            });

        var title = sourceEvent?.Title ?? item.SourceTitleSnapshot;
        return Ok(await ToAdminContractAsync(item, title, sourceEvent is null));
    }

    [HttpPut("{eventId}/configuration")]
    [AllowUser(AuthorizationPermissionKeys.CalendarUpdate, AuthorizationPermissionKeys.CalendarManage)]
    public async Task<ActionResult<AdminReservationEventContract>> SaveConfiguration(
        string eventId,
        [FromBody] SaveReservationConfigurationRequest request)
    {
        var channelId = HttpContext.GetChannelContext().ChannelId;
        try
        {
            var item = await reservationService.SaveConfigurationAsync(
                channelId,
                eventId,
                new SaveReservationConfigurationCommand(
                    request.Revision,
                    request.SourceFormId,
                    request.TimeZone,
                    request.MaxActiveRequestsPerAccount,
                    request.FormTitle,
                    request.FormDescription,
                    request.Questions,
                    request.Slots.Select(slot => new ReservationSlotCommand(
                        slot.Id,
                        slot.StartLocal,
                        slot.EndLocal,
                        slot.Capacity,
                        slot.Overbooking)).ToArray(),
                    request.Slug,
                    request.WithdrawalLimitDays,
                    request.ConfigurationRevision));
            return Ok(await ToAdminContractAsync(item, item.SourceTitleSnapshot, false));
        }
        catch (ReservationEventException exception)
        {
            return MapException(exception);
        }
    }

    [HttpPost("{eventId}/publish")]
    [AllowUser(AuthorizationPermissionKeys.CalendarUpdate, AuthorizationPermissionKeys.CalendarManage)]
    public Task<ActionResult<AdminReservationEventContract>> Publish(
        string eventId,
        [FromBody] ReservationRevisionRequest request) =>
        SetPublishedAsync(eventId, request.Revision, request.ConfigurationRevision, true);

    [HttpPost("{eventId}/unpublish")]
    [AllowUser(AuthorizationPermissionKeys.CalendarUpdate, AuthorizationPermissionKeys.CalendarManage)]
    public Task<ActionResult<AdminReservationEventContract>> Unpublish(
        string eventId,
        [FromBody] ReservationRevisionRequest request) =>
        SetPublishedAsync(eventId, request.Revision, request.ConfigurationRevision, false);

    [HttpPost("{eventId}/requests/{requestId}/status")]
    [AllowUser(AuthorizationPermissionKeys.CalendarUpdate, AuthorizationPermissionKeys.CalendarManage)]
    public async Task<ActionResult<AdminReservationEventContract>> Moderate(
        string eventId,
        string requestId,
        [FromBody] ModerateReservationRequest request)
    {
        if (!Enum.TryParse<ReservationRequestStatus>(request.Status, true, out var status) ||
            status is not (ReservationRequestStatus.Accepted or ReservationRequestStatus.Revoked))
            return BadRequest(new { code = "invalid_status", message = "Only accept or revoke is supported." });

        var channelId = HttpContext.GetChannelContext().ChannelId;
        try
        {
            var item = await reservationService.ModerateAsync(
                channelId,
                eventId,
                requestId,
                request.Revision,
                status);
            var sourceEvent = await calendarService.GetAsync(eventId, channelId);
            return Ok(await ToAdminContractAsync(
                item,
                sourceEvent?.Title ?? item.SourceTitleSnapshot,
                sourceEvent is null));
        }
        catch (ReservationEventException exception)
        {
            return MapException(exception);
        }
    }

    [HttpPost("{eventId}/manual-requests")]
    [AllowUser(AuthorizationPermissionKeys.CalendarUpdate, AuthorizationPermissionKeys.CalendarManage)]
    public async Task<ActionResult<AdminReservationEventContract>> CreateManualRequest(
        string eventId,
        [FromBody] CreateManualReservationRequest request)
    {
        if (!AreReservationsEnabled())
            return Conflict(new { code = "reservations_disabled" });

        var administratorId = ImpersonationClaimsTransformation.GetEffectiveUserId(User);
        var channelId = HttpContext.GetChannelContext().ChannelId;
        try
        {
            var result = await reservationService.CreateManualRequestAsync(
                channelId,
                eventId,
                administratorId,
                new CreateReservationCommand(
                    request.SlotId,
                    request.FormVersion,
                    request.Answers,
                    request.IdempotencyKey));
            var sourceEvent = await calendarService.GetAsync(eventId, channelId);
            return Ok(await ToAdminContractAsync(
                result.Event,
                sourceEvent?.Title ?? result.Event.SourceTitleSnapshot,
                sourceEvent is null));
        }
        catch (ReservationEventException exception)
        {
            return MapException(exception);
        }
    }

    private async Task<ActionResult<AdminReservationEventContract>> SetPublishedAsync(
        string eventId,
        long revision,
        long? configurationRevision,
        bool published)
    {
        if (published && !AreReservationsEnabled())
            return Conflict(new { code = "reservations_disabled" });

        var channelId = HttpContext.GetChannelContext().ChannelId;
        try
        {
            var item = await reservationService.SetPublishedAsync(
                channelId,
                eventId,
                revision,
                published,
                configurationRevision);
            var sourceEvent = await calendarService.GetAsync(eventId, channelId);
            return Ok(await ToAdminContractAsync(
                item,
                sourceEvent?.Title ?? item.SourceTitleSnapshot,
                sourceEvent is null));
        }
        catch (ReservationEventException exception)
        {
            return MapException(exception);
        }
    }

    private bool AreReservationsEnabled() =>
        configuration.GetValue<bool>($"FeatureManagement:{MyFeatureFlags.EnablePublicEventReservations}") &&
        configuration.GetValue<bool>($"FeatureManagement:{MyFeatureFlags.EnableHangFire}") &&
        !HangfireConfiguration.IsTestMode(configuration);

    private async Task<AdminReservationEventContract> ToAdminContractAsync(
        ReservationEvent item,
        string title,
        bool sourceEventMissing)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var liveRequests = item.Requests
            .Where(request => request.RetainedUntilUtc > now)
            .ToArray();
        var accountIds = liveRequests
            .Where(request => !request.IsManual && !string.IsNullOrWhiteSpace(request.AccountId))
            .Select(request => request.AccountId)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var accounts = await Task.WhenAll(accountIds.Select(async accountId =>
        {
            var account = await accountService.GetAccountAsync(accountId, HttpContext.RequestAborted);
            return (accountId, account);
        }));
        var accountMap = accounts.ToDictionary(
            result => result.accountId,
            result => result.account);

        var slots = item.Slots
            .OrderBy(slot => slot.StartUtc)
            .ThenBy(slot => slot.Id, StringComparer.Ordinal)
            .Select(slot =>
            {
                var slotContract = ReservationContractUtils.ToSlot(item, slot, now);
                var attendees = liveRequests
                    .Where(request => request.SlotId == slot.Id)
                    .OrderBy(request => request.CreatedAtUtc)
                    .ThenBy(request => request.Id, StringComparer.Ordinal)
                    .Select(request =>
                    {
                        if (request.IsManual)
                        {
                            return new AdminReservationAttendeeContract
                            {
                                Request = ReservationContractUtils.ToRequest(item, request, title),
                                AccountId = string.Empty,
                                DisplayName = "Manually added by administrator",
                                Email = string.Empty,
                                IsManual = true,
                                CreatedByAdminId = request.CreatedByAdminId
                            };
                        }
                        accountMap.TryGetValue(request.AccountId, out var account);
                        return new AdminReservationAttendeeContract
                        {
                            Request = ReservationContractUtils.ToRequest(item, request, title),
                            AccountId = request.AccountId,
                            DisplayName = account?.DisplayName ?? "Account non disponibile",
                            Email = account?.Email ?? string.Empty,
                            IsManual = false
                        };
                    })
                    .ToArray();
                return new AdminReservationSlotContract
                {
                    Id = slotContract.Id,
                    StartUtc = slotContract.StartUtc,
                    EndUtc = slotContract.EndUtc,
                    Capacity = slotContract.Capacity,
                    Overbooking = slot.Overbooking,
                    Remaining = Math.Max(0, slot.Capacity -
                        ReservationContractUtils.ActiveRequests(item, slot, now)),
                    ActiveRequestCount = ReservationContractUtils.ActiveRequests(item, slot, now),
                    AdmissionRemaining = ReservationContractUtils.AdmissionRemaining(item, slot, now),
                    LifetimeRequestCount = slot.LifetimeRequestCount,
                    Attendees = attendees
                };
            })
            .ToArray();

        return new AdminReservationEventContract
        {
            Id = item.Id,
            CalendarEventId = item.CalendarEventId,
            EventTitle = title,
            Slug = item.Slug ?? ReservationEventSlug.FromTitle(title),
            SourceEventMissing = sourceEventMissing,
            TimeZone = item.TimeZone,
            Published = item.Published,
            Revision = item.Revision,
            ConfigurationRevision = item.ConfigurationRevision,
            MaxActiveRequestsPerAccount = item.MaxActiveRequestsPerAccount,
            WithdrawalLimitDays = item.WithdrawalLimitDays,
            Form = ReservationContractUtils.ToForm(item),
            Slots = slots,
            LifetimeRequestCount = item.LifetimeRequestCount
        };
    }

    private ActionResult MapException(ReservationEventException exception)
    {
        var body = new { code = exception.Code, message = exception.Message };
        logger.LogInformation(
            "Reservation administration rejected with {ErrorCode} for event {CalendarEventId}",
            exception.Code,
            HttpContext.Request.RouteValues["eventId"]);
        return exception.Kind switch
        {
            ReservationErrorKind.NotFound => NotFound(body),
            ReservationErrorKind.Validation => BadRequest(body),
            ReservationErrorKind.Conflict or ReservationErrorKind.Disabled => Conflict(body),
            _ => StatusCode(StatusCodes.Status500InternalServerError, new { code = "reservation_error" })
        };
    }

    private static string EncodeCursor(string calendarEventId, string id) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes($"{calendarEventId}:{id}"));

    private static bool TryDecodeCursor(
        string? cursor,
        out string? calendarEventId,
        out string? id)
    {
        calendarEventId = null;
        id = null;
        if (string.IsNullOrEmpty(cursor))
            return true;

        try
        {
            var parts = Encoding.UTF8.GetString(Convert.FromBase64String(cursor)).Split(':', 2);
            if (parts.Length != 2 || string.IsNullOrWhiteSpace(parts[0]) || string.IsNullOrWhiteSpace(parts[1]))
                return false;
            calendarEventId = parts[0];
            id = parts[1];
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
