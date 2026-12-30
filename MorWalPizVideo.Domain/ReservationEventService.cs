using System.Globalization;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using MongoDB.Bson;
using MorWalPizVideo.Models.Converters;
using MorWalPizVideo.Server.Models;
using MorWalPizVideo.Server.Services.Interfaces;

namespace MorWalPizVideo.Server.Services;

public interface IReservationEventService
{
    Task<IReadOnlyList<string>> GetCalendarEventIdsWithReservationsAsync(
        string channelId,
        IReadOnlyList<string> calendarEventIds);
    Task<IList<ReservationEvent>> GetAdminEventsAsync(
        string channelId,
        string? afterCalendarEventId,
        string? afterId,
        int limit);
    Task<ReservationEvent?> GetAdminEventAsync(string channelId, string calendarEventId);
    Task<IList<ReservationEvent>> GetPublishedEventsAsync(string channelId);
    Task<ReservationEvent?> GetPublishedEventAsync(string channelId, string calendarEventId);
    Task<ReservationEvent?> GetPublishedEventBySlugAsync(string channelId, string slug);
    Task<(ReservationEvent Event, IList<ReservationEventRequest> Requests)?> GetMineAsync(
        string channelId,
        string calendarEventId,
        string accountId);
    Task<ReservationHistoryPage> GetHistoryAsync(string accountId, string? cursor, int pageSize);
    Task<ReservationRequestResult> CreateRequestAsync(
        string channelId,
        string calendarEventId,
        string accountId,
        CreateReservationCommand command);
    Task<ReservationRequestResult> CreateManualRequestAsync(
        string channelId,
        string calendarEventId,
        string createdByAdminId,
        CreateReservationCommand command);
    Task<ReservationRequestResult> UpdateAnswersAsync(
        string accountId,
        string requestId,
        long expectedRevision,
        int formVersion,
        CustomFormAnswer[] answers);
    Task<ReservationRequestResult> RevokeMyRequestAsync(
        string accountId,
        string requestId,
        long expectedRevision);
    Task<ReservationEvent> SaveConfigurationAsync(
        string channelId,
        string calendarEventId,
        SaveReservationConfigurationCommand command);
    Task<ReservationEvent> SetPublishedAsync(
        string channelId,
        string calendarEventId,
        long expectedRevision,
        bool published,
        long? expectedConfigurationRevision = null);
    Task<ReservationEvent> ModerateAsync(
        string channelId,
        string calendarEventId,
        string requestId,
        long expectedRevision,
        ReservationRequestStatus status);
    Task<ReservationSlugBackfillResult> BackfillMissingSlugsAsync(
        string channelId,
        string? afterCalendarEventId,
        string? afterId,
        int pageSize);
    Task<int> CleanupExpiredAsync();
}

public sealed record CreateReservationCommand(
    string SlotId,
    int FormVersion,
    CustomFormAnswer[] Answers,
    string IdempotencyKey);

public sealed record ReservationSlotCommand(
    string? Id,
    string StartLocal,
    string EndLocal,
    int Capacity,
    int? Overbooking = null);

public sealed record SaveReservationConfigurationCommand(
    long Revision,
    string? SourceFormId,
    string TimeZone,
    int MaxActiveRequestsPerAccount,
    string FormTitle,
    string FormDescription,
    CustomFormQuestion[] Questions,
    ReservationSlotCommand[] Slots,
    string? Slug = null,
    int? WithdrawalLimitDays = null,
    long? ExpectedConfigurationRevision = null);

public sealed record ReservationRequestResult(
    ReservationEvent Event,
    ReservationEventRequest Request,
    bool WasReplay);

public sealed record ReservationHistoryRecord(
    ReservationEvent Event,
    ReservationEventRequest Request,
    ReservationEventSlot Slot,
    string EventTitle);

public sealed record ReservationHistoryPage(
    ReservationHistoryRecord[] Items,
    string? NextCursor);

public sealed record ReservationSlugBackfillResult(
    int UpdatedCount,
    string? NextCalendarEventId,
    string? NextId);

public enum ReservationErrorKind
{
    NotFound,
    Validation,
    Conflict,
    Disabled
}

public sealed class ReservationEventException(
    ReservationErrorKind kind,
    string code,
    string message) : Exception(message)
{
    public ReservationErrorKind Kind { get; } = kind;
    public string Code { get; } = code;
}

public sealed class ReservationEventService(
    IReservationEventRepository repository,
    ICalendarService calendarService,
    ICustomFormRepository formRepository,
    TimeProvider timeProvider) : IReservationEventService
{
    public Task<IList<ReservationEvent>> GetAdminEventsAsync(
        string channelId,
        string? afterCalendarEventId,
        string? afterId,
        int limit) =>
        repository.GetChannelPageAsync(channelId, afterCalendarEventId, afterId, limit);

    public Task<ReservationEvent?> GetAdminEventAsync(
        string channelId,
        string calendarEventId) =>
        repository.GetByCalendarEventIdAsync(channelId, calendarEventId);

    public async Task<IReadOnlyList<string>> GetCalendarEventIdsWithReservationsAsync(
        string channelId,
        IReadOnlyList<string> calendarEventIds)
    {
        if (calendarEventIds.Count > 100)
            throw Validation("too_many_calendar_events", "At most 100 calendar event IDs can be checked at once.");
        if (calendarEventIds.Any(string.IsNullOrWhiteSpace))
            throw Validation("invalid_calendar_event_ids", "Calendar event IDs cannot be empty.");
        return await repository.GetCalendarEventIdsWithReservationsAsync(
            channelId,
            calendarEventIds.Distinct(StringComparer.Ordinal).ToArray());
    }

    public async Task<IList<ReservationEvent>> GetPublishedEventsAsync(string channelId)
    {
        return await repository.GetAvailablePublishedEventsAsync(channelId, UtcNow, 20);
    }

    public async Task<ReservationEvent?> GetPublishedEventAsync(
        string channelId,
        string calendarEventId)
    {
        var item = await repository.GetByCalendarEventIdAsync(channelId, calendarEventId);
        return await GetPublishedEventAsync(channelId, item);
    }

    public async Task<ReservationEvent?> GetPublishedEventBySlugAsync(
        string channelId,
        string slug)
    {
        var normalizedSlug = ReservationEventSlug.Normalize(slug);
        if (!ReservationEventSlug.IsValid(normalizedSlug))
            return null;

        var item = await repository.GetByChannelIdAndSlugAsync(channelId, normalizedSlug);
        return await GetPublishedEventAsync(channelId, item);
    }

    public async Task<ReservationSlugBackfillResult> BackfillMissingSlugsAsync(
        string channelId,
        string? afterCalendarEventId,
        string? afterId,
        int pageSize)
    {
        if (pageSize is < 1 or > 100)
            throw Validation("invalid_page_size", "Slug backfill page size must be between 1 and 100.");

        var candidates = await repository.GetChannelPageAsync(
            channelId,
            afterCalendarEventId,
            afterId,
            pageSize + 1);
        var page = candidates.Take(pageSize).ToArray();
        var updatedCount = 0;
        foreach (var candidate in page.Where(item => item.Slug is null))
        {
            for (var attempt = 0; attempt < ReservationEventLimits.MaximumCompareAndSwapAttempts; attempt++)
            {
                var current = await repository.GetByCalendarEventIdAsync(
                    channelId,
                    candidate.CalendarEventId);
                if (current is null || current.Slug is not null)
                    break;

                var sourceEvent = await calendarService.GetAsync(
                    current.CalendarEventId,
                    current.ChannelId);
                var baseSlug = ReservationEventSlug.FromTitleWithCalendarEventId(
                    sourceEvent?.Title ?? current.SourceTitleSnapshot,
                    current.CalendarEventId);
                if (!ReservationEventSlug.IsValid(baseSlug))
                    throw Validation("invalid_slug", "A reservation event could not be assigned a valid slug.");

                var slug = baseSlug;
                for (var suffix = 2; ; suffix++)
                {
                    var owner = await repository.GetByChannelIdAndSlugAsync(channelId, slug);
                    if (owner is null || owner.Id == current.Id)
                        break;
                    slug = ReservationEventSlug.AppendNumericSuffix(baseSlug, suffix);
                }

                if (await repository.TryReplaceAsync(
                        current with
                        {
                            Slug = slug,
                            ConfigurationRevision = current.ConfigurationRevision + 1
                        },
                        current.Revision))
                {
                    updatedCount++;
                    break;
                }

                if (attempt == ReservationEventLimits.MaximumCompareAndSwapAttempts - 1)
                    throw Conflict("contention", "The event changed during slug backfill. Resume from the returned cursor.");
            }
        }

        return new ReservationSlugBackfillResult(
            updatedCount,
            candidates.Count > pageSize && page.Length > 0
                ? page[^1].CalendarEventId
                : null,
            candidates.Count > pageSize && page.Length > 0
                ? page[^1].Id
                : null);
    }

    private async Task<ReservationEvent?> GetPublishedEventAsync(
        string channelId,
        ReservationEvent? item)
    {
        if (item is null || !item.Published)
            return null;

        var sourceEvent = await calendarService.GetAsync(item.CalendarEventId, channelId);
        return sourceEvent is null
            ? null
            : item with { SourceTitleSnapshot = sourceEvent.Title };
    }

    public async Task<(ReservationEvent Event, IList<ReservationEventRequest> Requests)?> GetMineAsync(
        string channelId,
        string calendarEventId,
        string accountId)
    {
        var item = await repository.GetByEventAndAccountAsync(channelId, calendarEventId, accountId);
        if (item is null)
            return null;

        var now = UtcNow;
        var requests = item.Requests
            .Where(request =>
                !request.IsManual &&
                request.AccountId == accountId &&
                request.RetainedUntilUtc > now)
            .OrderBy(request => request.Id, StringComparer.Ordinal)
            .ToList();
        return (item, requests);
    }

    public async Task<ReservationHistoryPage> GetHistoryAsync(
        string accountId,
        string? cursor,
        int pageSize)
    {
        if (pageSize is < 1 or > 50)
            throw Validation("invalid_page_size", "The page size is outside the allowed range.");

        var now = UtcNow;
        (long StartTicks, string RequestId)? boundary =
            string.IsNullOrEmpty(cursor) ? null : DecodeCursor(cursor);
        var candidates = await repository.GetHistoryPageAsync(
            accountId,
            now,
            boundary is null
                ? null
                : DateTime.SpecifyKind(new DateTime(boundary.Value.StartTicks), DateTimeKind.Utc),
            boundary?.RequestId,
            pageSize + 1);
        var page = new List<ReservationHistoryRecord>(Math.Min(candidates.Count, pageSize));
        foreach (var candidate in candidates.Take(pageSize))
        {
            var source = await calendarService.GetAsync(
                candidate.Event.CalendarEventId,
                candidate.Event.ChannelId);
            page.Add(new ReservationHistoryRecord(
                candidate.Event,
                candidate.Request,
                candidate.Slot,
                source?.Title ?? candidate.Event.SourceTitleSnapshot));
        }

        var hasMore = candidates.Count > pageSize;
        var next = hasMore && page.Count > 0
            ? EncodeCursor(page[^1].Slot.StartUtc, page[^1].Request.Id)
            : null;
        return new ReservationHistoryPage(page.ToArray(), next);
    }

    public async Task<ReservationRequestResult> CreateRequestAsync(
        string channelId,
        string calendarEventId,
        string accountId,
        CreateReservationCommand command)
        => await CreateRequestCoreAsync(
            channelId,
            calendarEventId,
            accountId,
            createdByAdminId: null,
            isManual: false,
            requiresPublication: true,
            command);

    public async Task<ReservationRequestResult> CreateManualRequestAsync(
        string channelId,
        string calendarEventId,
        string createdByAdminId,
        CreateReservationCommand command)
    {
        if (string.IsNullOrWhiteSpace(createdByAdminId))
            throw Validation("admin_identity_required", "A BackOffice administrator identity is required.");
        return await CreateRequestCoreAsync(
            channelId,
            calendarEventId,
            accountId: string.Empty,
            createdByAdminId,
            isManual: true,
            requiresPublication: false,
            command);
    }

    private async Task<ReservationRequestResult> CreateRequestCoreAsync(
        string channelId,
        string calendarEventId,
        string accountId,
        string? createdByAdminId,
        bool isManual,
        bool requiresPublication,
        CreateReservationCommand command)
    {
        ValidateIdempotencyKey(command.IdempotencyKey);
        var answerBytes = SerializeAnswers(command.Answers);
        if (answerBytes.Length > ReservationEventLimits.MaximumAnswerPayloadBytes)
            throw Validation("answers_too_large", "The answers exceed the allowed size.");

        var digest = ComputeRequestDigest(command.SlotId, command.FormVersion, command.Answers);
        for (var attempt = 0; attempt < ReservationEventLimits.MaximumCompareAndSwapAttempts; attempt++)
        {
            var current = await repository.GetByCalendarEventIdAsync(channelId, calendarEventId)
                ?? throw NotFound();
            var now = UtcNow;

            var replay = current.Requests.FirstOrDefault(request =>
                request.IsManual == isManual &&
                (isManual
                    ? StringComparer.Ordinal.Equals(request.CreatedByAdminId, createdByAdminId)
                    : StringComparer.Ordinal.Equals(request.AccountId, accountId)) &&
                request.IdempotencyKey == command.IdempotencyKey);
            if (replay is not null && replay.RetainedUntilUtc > now)
            {
                if (!StringComparer.Ordinal.Equals(replay.RequestDigest, digest))
                    throw Conflict("idempotency_conflict", "The retry key was used with different request data.");
                var replaySource = await calendarService.GetAsync(calendarEventId, channelId);
                return new ReservationRequestResult(current with
                {
                    SourceTitleSnapshot = replaySource?.Title ?? current.SourceTitleSnapshot
                }, replay, true);
            }

            var sourceEvent = await calendarService.GetAsync(calendarEventId, channelId);
            if (sourceEvent is null)
                throw NotFound();
            if (requiresPublication && !current.Published)
                throw Disabled("event_unpublished", "This event is not accepting reservations.");
            if (command.FormVersion != current.FormVersion)
                throw Conflict("form_changed", "The reservation questions changed. Reload the event and review your answers.");
            var slot = current.Slots.FirstOrDefault(slot => slot.Id == command.SlotId)
                ?? throw NotFound();
            if (slot.StartUtc <= now)
                throw Conflict("slot_started", "This slot is no longer accepting reservations.");
            ValidateAnswers(current.Questions, command.Answers);

            var activeRequests = current.Requests.Where(request =>
                request.RetainedUntilUtc > now &&
                request.Status is ReservationRequestStatus.Pending or ReservationRequestStatus.Accepted)
                .ToArray();
            if (!isManual && activeRequests.Any(request =>
                    !request.IsManual &&
                    request.AccountId == accountId &&
                    request.SlotId == slot.Id))
                throw Conflict("already_reserved", "You already have an active request for this slot.");
            if (!isManual && activeRequests.Count(request =>
                    !request.IsManual && request.AccountId == accountId) >=
                current.MaxActiveRequestsPerAccount)
                throw Conflict("account_limit", "You have reached the reservation limit for this event.");
            if (activeRequests.Count(request => request.SlotId == slot.Id) >=
                (long)slot.Capacity + slot.Overbooking)
                throw Conflict("slot_full", "This slot is full.");
            if (current.LifetimeRequestCount >= ReservationEventLimits.MaximumLifetimeRequests)
                throw Conflict("event_request_limit", "This event has reached its request limit.");
            if (current.Slots.Sum(item => item.LifetimeRequestCount) >=
                ReservationEventLimits.MaximumLifetimeRequests)
                throw Conflict("event_request_limit", "This event has reached its request limit.");

            var request = new ReservationEventRequest
            {
                Id = ObjectId.GenerateNewId().ToString(),
                AccountId = accountId,
                IsManual = isManual,
                CreatedByAdminId = createdByAdminId,
                SlotId = slot.Id,
                SlotStartUtc = slot.StartUtc,
                SlotEndUtc = slot.EndUtc,
                Status = isManual ? ReservationRequestStatus.Accepted : ReservationRequestStatus.Pending,
                Revision = 1,
                Answers = command.Answers,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
                RetainedUntilUtc = slot.EndUtc.AddMonths(1),
                IdempotencyKey = command.IdempotencyKey,
                RequestDigest = digest
            };
            var updated = current with
            {
                SourceTitleSnapshot = sourceEvent.Title,
                Requests = [.. current.Requests, request],
                Slots = current.Slots.Select(item => item.Id == slot.Id
                    ? item with { LifetimeRequestCount = item.LifetimeRequestCount + 1 }
                    : item).ToArray(),
                LifetimeRequestCount = current.LifetimeRequestCount + 1
            };

            EnsureAggregateWithinLimit(updated);
            if (await repository.TryReplaceAsync(updated, current.Revision))
                return new ReservationRequestResult(
                    updated with { Revision = current.Revision + 1 },
                    request,
                    false);
        }

        throw Conflict("contention", "The event changed during submission. Reload and try again.");
    }

    public async Task<ReservationRequestResult> UpdateAnswersAsync(
        string accountId,
        string requestId,
        long expectedRevision,
        int formVersion,
        CustomFormAnswer[] answers)
    {
        if (SerializeAnswers(answers).Length > ReservationEventLimits.MaximumAnswerPayloadBytes)
            throw Validation("answers_too_large", "The answers exceed the allowed size.");

        for (var attempt = 0; attempt < ReservationEventLimits.MaximumCompareAndSwapAttempts; attempt++)
        {
            var current = await repository.GetByRequestAsync(accountId, requestId)
                ?? throw NotFound();
            var request = current.Requests.FirstOrDefault(item =>
                item.Id == requestId && !item.IsManual && item.AccountId == accountId)
                ?? throw NotFound();
            var now = UtcNow;
            if (request.RetainedUntilUtc <= now)
                throw NotFound();
            if (request.Revision != expectedRevision)
                throw Conflict("request_changed", "This reservation changed. Reload before saving.");
            if (current.FormVersion != formVersion)
                throw Conflict("form_changed", "The reservation questions changed. Reload and review your answers.");
            ValidateAnswers(current.Questions, answers);

            var updatedRequest = request with
            {
                Answers = answers,
                UpdatedAtUtc = now,
                Revision = request.Revision + 1
            };
            var updated = current with
            {
                Requests = current.Requests.Select(item =>
                    item.Id == requestId ? updatedRequest : item).ToArray()
            };
            EnsureAggregateWithinLimit(updated);
            if (await repository.TryReplaceAsync(updated, current.Revision))
                return new ReservationRequestResult(
                    updated with { Revision = current.Revision + 1 },
                    updatedRequest,
                    false);
        }

        throw Conflict("contention", "The event changed during the answer update. Reload and try again.");
    }

    public async Task<ReservationRequestResult> RevokeMyRequestAsync(
        string accountId,
        string requestId,
        long expectedRevision)
    {
        for (var attempt = 0; attempt < ReservationEventLimits.MaximumCompareAndSwapAttempts; attempt++)
        {
            var current = await repository.GetByRequestAsync(accountId, requestId)
                ?? throw NotFound();
            var request = current.Requests.FirstOrDefault(item =>
                item.Id == requestId && !item.IsManual && item.AccountId == accountId)
                ?? throw NotFound();
            var now = UtcNow;
            if (request.RetainedUntilUtc <= now)
                throw NotFound();
            if (request.Revision != expectedRevision)
                throw Conflict("request_changed", "This reservation changed. Reload before revoking.");
            if (request.Status is not (ReservationRequestStatus.Pending or ReservationRequestStatus.Accepted))
                throw Conflict("invalid_transition", "This reservation can no longer be revoked.");
            if (current.WithdrawalLimitDays > 0 &&
                (request.SlotStartUtc - now).TotalDays <= current.WithdrawalLimitDays)
                throw Conflict("withdrawal_closed", "The withdrawal deadline has passed.");

            var updatedRequest = request with
            {
                Status = ReservationRequestStatus.Revoked,
                UpdatedAtUtc = now,
                Revision = request.Revision + 1
            };
            var updated = current with
            {
                Requests = current.Requests.Select(item =>
                    item.Id == requestId ? updatedRequest : item).ToArray()
            };
            if (await repository.TryReplaceAsync(updated, current.Revision))
                return new ReservationRequestResult(
                    updated with { Revision = current.Revision + 1 },
                    updatedRequest,
                    false);
        }

        throw Conflict("contention", "The event changed during revocation. Reload and try again.");
    }

    public async Task<ReservationEvent> SaveConfigurationAsync(
        string channelId,
        string calendarEventId,
        SaveReservationConfigurationCommand command)
    {
        var sourceEvent = await calendarService.GetAsync(calendarEventId, channelId)
            ?? throw NotFound();
        for (var attempt = 0; attempt < ReservationEventLimits.MaximumCompareAndSwapAttempts; attempt++)
        {
            var current = await repository.GetByCalendarEventIdAsync(channelId, calendarEventId);
            if (current is null)
            {
                if ((command.ExpectedConfigurationRevision ?? command.Revision) != 0)
                    throw Conflict("event_changed", "Reload the event before changing its attendance settings.");
            }
            else if (command.ExpectedConfigurationRevision is long expectedConfigurationRevision
                ? current.ConfigurationRevision != expectedConfigurationRevision
                : current.Revision != command.Revision)
            {
                throw Conflict("event_changed", "Attendance settings changed. Reload before saving.");
            }

            var timeZone = ResolveTimeZone(command.TimeZone);
            if (command.MaxActiveRequestsPerAccount is < 1 or > 100)
                throw Validation("invalid_account_limit", "The per-account limit must be between 1 and 100.");
            var withdrawalLimitDays = command.WithdrawalLimitDays ?? current?.WithdrawalLimitDays ?? 0;
            if (withdrawalLimitDays < 0)
                throw Validation("invalid_withdrawal_limit", "The withdrawal limit cannot be negative.");
            if (command.Slots is null)
                throw Validation("invalid_slots", "The event slots are required.");
            if (command.Slots.Length > ReservationEventLimits.MaximumSlots)
                throw Validation("too_many_slots", "An event can have at most 100 slots.");
            if (command.Questions is null)
                throw Validation("invalid_form", "The reservation questions are required.");

            var questionSet = await ResolveQuestionsAsync(
                channelId,
                command,
                current);
            if (SerializeForm(command.FormTitle, command.FormDescription, questionSet.Questions).Length >
                ReservationEventLimits.MaximumFormBytes)
                throw Validation("form_too_large", "The reservation form exceeds the allowed size.");

            var slots = BuildSlots(
                command.Slots,
                current,
                timeZone,
                command.TimeZone,
                UtcNow);
            ValidateSlots(slots);
            ValidateCapacityAndAccountLimit(
                current,
                slots,
                command.MaxActiveRequestsPerAccount,
                UtcNow);
            if (slots.Any(slot =>
                    slot.StartUtc <= UtcNow &&
                    (current is null || current.Slots.All(previous => previous.Id != slot.Id))))
                throw Validation("past_slot", "New event slots must start in the future.");

            var changedForm = current is null ||
                !StringComparer.Ordinal.Equals(current.FormTitle, command.FormTitle.Trim()) ||
                !StringComparer.Ordinal.Equals(current.FormDescription, command.FormDescription.Trim()) ||
                !QuestionsEqual(current.Questions, questionSet.Questions);
            var slug = ReservationEventSlug.Normalize(
                command.Slug ?? current?.Slug ?? ReservationEventSlug.FromTitle(sourceEvent.Title));
            if (!ReservationEventSlug.IsValid(slug))
                throw Validation("invalid_slug", "Enter a URL slug with 1 to 120 letters, numbers, or internal hyphens.");
            var normalizedTitle = command.FormTitle.Trim();
            var normalizedDescription = command.FormDescription.Trim();
            var configurationChanged = current is null ||
                !ConfigurationEquals(
                    current,
                    slug,
                    command.TimeZone,
                    command.MaxActiveRequestsPerAccount,
                    withdrawalLimitDays,
                    normalizedTitle,
                    normalizedDescription,
                    questionSet.Questions,
                    slots);
            if (current is not null && !configurationChanged)
                return current;

            await ThrowIfSlugIsTakenAsync(channelId, slug, calendarEventId);
            var updated = new ReservationEvent
            {
                Id = current?.Id ?? ObjectId.GenerateNewId().ToString(),
                CreationDateTime = current?.CreationDateTime ?? UtcNow,
                ChannelId = channelId,
                CalendarEventId = calendarEventId,
                Slug = slug,
                SourceTitleSnapshot = sourceEvent.Title,
                TimeZone = command.TimeZone,
                Published = current?.Published ?? false,
                Revision = current?.Revision ?? 1,
                ConfigurationRevision = current is null
                    ? 1
                    : current.ConfigurationRevision + 1,
                MaxActiveRequestsPerAccount = command.MaxActiveRequestsPerAccount,
                WithdrawalLimitDays = withdrawalLimitDays,
                FormVersion = current is null
                    ? 1
                    : current.FormVersion + (changedForm ? 1 : 0),
                FormTitle = normalizedTitle,
                FormDescription = normalizedDescription,
                Questions = questionSet.Questions,
                UsedQuestionIds = questionSet.UsedQuestionIds,
                UsedOptionIds = questionSet.UsedOptionIds,
                Slots = slots,
                Requests = current?.Requests ?? [],
                LifetimeRequestCount = current?.LifetimeRequestCount ?? 0
            };
            EnsureAggregateWithinLimit(updated);
            if (current is null)
            {
                if (await repository.TryInsertAsync(updated))
                    return updated;
                await ThrowIfSlugIsTakenAsync(channelId, slug, calendarEventId);
            }
            else if (await repository.TryReplaceAsync(updated, current.Revision))
            {
                return updated with { Revision = current.Revision + 1 };
            }
            else
            {
                await ThrowIfSlugIsTakenAsync(channelId, slug, calendarEventId);
            }
        }

        throw Conflict("contention", "The event changed during configuration. Reload and try again.");
    }

    private async Task ThrowIfSlugIsTakenAsync(
        string channelId,
        string slug,
        string calendarEventId)
    {
        var owner = await repository.GetByChannelIdAndSlugAsync(channelId, slug);
        if (owner is not null && owner.CalendarEventId != calendarEventId)
            throw Conflict("slug_conflict", "This slug is already used by another reservation event in this channel.");
    }

    public async Task<ReservationEvent> SetPublishedAsync(
        string channelId,
        string calendarEventId,
        long expectedRevision,
        bool published,
        long? expectedConfigurationRevision = null)
    {
        for (var attempt = 0; attempt < ReservationEventLimits.MaximumCompareAndSwapAttempts; attempt++)
        {
            var current = await repository.GetByCalendarEventIdAsync(channelId, calendarEventId)
                ?? throw NotFound();
            if (expectedConfigurationRevision is long expectedConfiguration &&
                current.ConfigurationRevision != expectedConfiguration ||
                expectedConfigurationRevision is null &&
                current.Revision != expectedRevision)
                throw Conflict("event_changed", "Reload the event before changing publication.");
            if (current.Published == published)
                return current;

            if (published)
            {
                if (await calendarService.GetAsync(calendarEventId, channelId) is null)
                    throw Conflict("source_event_missing", "A deleted calendar event cannot be published.");
                if (!current.Slots.Any(slot => slot.StartUtc > UtcNow))
                    throw Validation("no_future_slots", "Add at least one future slot before publishing.");
            }

            var updated = current with
            {
                Published = published,
                ConfigurationRevision = current.ConfigurationRevision + 1
            };
            EnsureAggregateWithinLimit(updated);
            if (await repository.TryReplaceAsync(updated, current.Revision))
                return updated with { Revision = current.Revision + 1 };
        }

        throw Conflict("contention", "The event changed during publication. Reload and try again.");
    }

    public async Task<ReservationEvent> ModerateAsync(
        string channelId,
        string calendarEventId,
        string requestId,
        long expectedRevision,
        ReservationRequestStatus status)
    {
        if (status is not (ReservationRequestStatus.Accepted or ReservationRequestStatus.Revoked))
            throw Validation("invalid_status", "Only acceptance or revocation is supported.");

        for (var attempt = 0; attempt < ReservationEventLimits.MaximumCompareAndSwapAttempts; attempt++)
        {
            var current = await repository.GetByCalendarEventIdAsync(channelId, calendarEventId)
                ?? throw NotFound();
            if (current.Revision != expectedRevision)
                throw Conflict("event_changed", "Reload the attendee list before moderating requests.");
            var request = current.Requests.FirstOrDefault(item => item.Id == requestId)
                ?? throw NotFound();
            if (request.RetainedUntilUtc <= UtcNow)
                throw NotFound();
            if (request.Status == status)
                return current;
            if (request.Status == ReservationRequestStatus.Revoked)
                throw Conflict("invalid_transition", "A revoked request cannot be changed.");
            if (status == ReservationRequestStatus.Accepted &&
                ActiveRequests(current, request.SlotId, UtcNow) >
                (long)current.Slots.First(slot => slot.Id == request.SlotId).Capacity +
                current.Slots.First(slot => slot.Id == request.SlotId).Overbooking)
                throw Conflict("slot_full", "The slot no longer has capacity.");

            var updatedRequest = request with
            {
                Status = status,
                UpdatedAtUtc = UtcNow,
                Revision = request.Revision + 1
            };
            var updated = current with
            {
                Requests = current.Requests.Select(item =>
                    item.Id == requestId ? updatedRequest : item).ToArray()
            };
            if (await repository.TryReplaceAsync(updated, current.Revision))
                return updated with { Revision = current.Revision + 1 };
        }

        throw Conflict("contention", "The event changed during moderation. Reload and try again.");
    }

    public async Task<int> CleanupExpiredAsync()
    {
        var now = UtcNow;
        var removed = 0;
        while (true)
        {
            var candidates = await repository.GetExpiredCandidatesAsync(now);
            if (candidates.Count == 0)
                break;

            foreach (var candidate in candidates)
            {
                for (var attempt = 0; attempt < ReservationEventLimits.MaximumCompareAndSwapAttempts; attempt++)
                {
                    var current = await repository.GetByCalendarEventIdAsync(
                        candidate.ChannelId,
                        candidate.CalendarEventId);
                    if (current is null)
                        break;

                    var retained = current.Requests
                        .Where(request => request.RetainedUntilUtc > now)
                        .ToArray();
                    var count = current.Requests.Length - retained.Length;
                    if (count == 0)
                        break;
                    var updated = current with { Requests = retained };
                    if (await repository.TryReplaceAsync(updated, current.Revision))
                    {
                        removed += count;
                        break;
                    }

                    if (attempt == ReservationEventLimits.MaximumCompareAndSwapAttempts - 1)
                        throw Conflict("cleanup_contention", "Expired reservation cleanup could not complete.");
                }
            }
        }

        return removed;
    }

    private DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;

    private async Task<(CustomFormQuestion[] Questions, string[] UsedQuestionIds, string[] UsedOptionIds)>
        ResolveQuestionsAsync(
            string channelId,
            SaveReservationConfigurationCommand command,
            ReservationEvent? current)
    {
        var usedQuestionIds = new HashSet<string>(
            current?.UsedQuestionIds ?? [],
            StringComparer.Ordinal);
        var usedOptionIds = new HashSet<string>(
            current?.UsedOptionIds ?? [],
            StringComparer.Ordinal);

        if (!string.IsNullOrWhiteSpace(command.SourceFormId))
        {
            var source = (await formRepository.GetItemsAsync(form =>
                    form.Id == command.SourceFormId &&
                    form.ChannelId == channelId))
                .FirstOrDefault();
            if (source is null)
                throw NotFound();
            if (source.EffectiveLifecycle != CustomFormLifecycle.Online)
                throw Validation("source_form_unavailable", "Only online forms from this channel can be copied.");
            ValidateQuestionDefinitions(source.Questions);
            var copied = source.Questions.Select(question =>
                CopyQuestion(question, NewId, _ => NewId())).ToArray();
            foreach (var question in copied)
            {
                usedQuestionIds.Add(question.QuestionId);
                foreach (var option in GetOptions(question))
                    usedOptionIds.Add(option.OptionId);
            }
            return (copied, usedQuestionIds.ToArray(), usedOptionIds.ToArray());
        }

        ValidateQuestionDefinitions(command.Questions);
        var currentById = (current?.Questions ?? [])
            .ToDictionary(question => question.QuestionId, StringComparer.Ordinal);
        var normalized = command.Questions.Select(question =>
        {
            currentById.TryGetValue(question.QuestionId, out var previous);
            var keepQuestionId = previous is not null &&
                !string.IsNullOrWhiteSpace(question.QuestionId);
            var questionId = keepQuestionId ? question.QuestionId : NewId();
            var previousOptions = previous is null
                ? new Dictionary<string, QuestionOption>(StringComparer.Ordinal)
                : GetOptions(previous).ToDictionary(option => option.OptionId, StringComparer.Ordinal);
            return CopyQuestion(
                question,
                () => questionId,
                option =>
                {
                    if (previousOptions.TryGetValue(option.OptionId, out var prior) &&
                        StringComparer.Ordinal.Equals(prior.OptionId, option.OptionId))
                        return option.OptionId;
                    return NewId();
                });
        }).ToArray();

        foreach (var question in normalized)
        {
            usedQuestionIds.Add(question.QuestionId);
            foreach (var option in GetOptions(question))
                usedOptionIds.Add(option.OptionId);
        }
        return (normalized, usedQuestionIds.ToArray(), usedOptionIds.ToArray());
    }

    private static ReservationEventSlot[] BuildSlots(
        ReservationSlotCommand[] commands,
        ReservationEvent? current,
        TimeZoneInfo timeZone,
        string timeZoneId,
        DateTime nowUtc)
    {
        if (current is not null &&
            current.Slots.Length > 0 &&
            !StringComparer.Ordinal.Equals(current.TimeZone, timeZoneId))
            throw Conflict("time_zone_immutable", "The event time zone cannot change after slots are created.");

        var previousSlots = (current?.Slots ?? [])
            .ToDictionary(slot => slot.Id, StringComparer.Ordinal);
        var usedIds = new HashSet<string>(StringComparer.Ordinal);
        var slots = new List<ReservationEventSlot>(commands.Length);
        foreach (var command in commands)
        {
            if (command.Capacity < 1)
                throw Validation("invalid_capacity", "Slot capacity must be positive.");
            if (command.Overbooking is < 0 or > ReservationEventLimits.MaximumLifetimeRequests)
                throw Validation("invalid_overbooking", "Slot overbooking must be between 0 and 500.");
            var previous = !string.IsNullOrWhiteSpace(command.Id) &&
                previousSlots.TryGetValue(command.Id, out var savedSlot)
                    ? savedSlot
                    : null;
            var overbooking = command.Overbooking ?? previous?.Overbooking ?? 0;
            if ((long)command.Capacity + overbooking > ReservationEventLimits.MaximumLifetimeRequests)
                throw Validation("invalid_overbooking", "Slot capacity and overbooking cannot exceed 500.");
            if (!TryConvertLocal(command.StartLocal, timeZone, out var startUtc) ||
                !TryConvertLocal(command.EndLocal, timeZone, out var endUtc))
                throw Validation("invalid_local_time", "A slot contains an invalid or ambiguous local time.");
            if (endUtc <= startUtc)
                throw Validation("invalid_slot_range", "A slot must end after it starts.");

            ReservationEventSlot slot;
            if (!string.IsNullOrWhiteSpace(command.Id))
            {
                if (previous is null)
                    throw Conflict("slot_changed", "A slot identifier is no longer available.");
                if (previous.StartUtc != startUtc || previous.EndUtc != endUtc)
                    throw Conflict("slot_time_immutable", "A slot's date and time cannot be changed.");
                slot = previous with
                {
                    Capacity = command.Capacity,
                    Overbooking = overbooking
                };
            }
            else
            {
                slot = new ReservationEventSlot
                {
                    Id = NewId(),
                    StartUtc = startUtc,
                    EndUtc = endUtc,
                    Capacity = command.Capacity,
                    Overbooking = overbooking
                };
            }

            if (!usedIds.Add(slot.Id))
                throw Validation("duplicate_slot", "Slot identifiers must be unique.");
            slots.Add(slot);
        }

        foreach (var removed in previousSlots.Values.Where(slot => !usedIds.Contains(slot.Id)))
        {
            if (removed.LifetimeRequestCount > 0 ||
                (current?.Requests.Any(request => request.SlotId == removed.Id) ?? false))
                throw Conflict("slot_in_use", "A slot with request history cannot be removed.");
        }

        return slots.OrderBy(slot => slot.StartUtc).ThenBy(slot => slot.Id, StringComparer.Ordinal).ToArray();
    }

    private static void ValidateSlots(IReadOnlyList<ReservationEventSlot> slots)
    {
        for (var index = 1; index < slots.Count; index++)
        {
            if (slots[index].StartUtc < slots[index - 1].EndUtc)
                throw Validation("overlapping_slots", "Event slots cannot overlap.");
        }
    }

    private static void ValidateCapacityAndAccountLimit(
        ReservationEvent? current,
        ReservationEventSlot[] slots,
        int accountLimit,
        DateTime nowUtc)
    {
        if (current is null)
            return;

        foreach (var slot in slots)
        {
            if (ActiveRequests(current, slot.Id, nowUtc) >
                (long)slot.Capacity + slot.Overbooking)
                throw Conflict("capacity_below_occupancy", "Capacity and overbooking cannot be lower than active reservations.");
        }

        var activeCounts = current.Requests
            .Where(request =>
                request.RetainedUntilUtc > nowUtc &&
                !request.IsManual &&
                request.Status is ReservationRequestStatus.Pending or ReservationRequestStatus.Accepted)
            .GroupBy(request => request.AccountId, StringComparer.Ordinal);
        if (activeCounts.Any(group => group.Count() > accountLimit))
            throw Conflict("limit_below_occupancy", "The per-account limit cannot be lower than existing active requests.");
    }

    private static bool ConfigurationEquals(
        ReservationEvent current,
        string slug,
        string timeZone,
        int accountLimit,
        int withdrawalLimitDays,
        string formTitle,
        string formDescription,
        CustomFormQuestion[] questions,
        ReservationEventSlot[] slots) =>
        StringComparer.Ordinal.Equals(current.Slug ?? string.Empty, slug) &&
        StringComparer.Ordinal.Equals(current.TimeZone, timeZone) &&
        current.MaxActiveRequestsPerAccount == accountLimit &&
        current.WithdrawalLimitDays == withdrawalLimitDays &&
        StringComparer.Ordinal.Equals(current.FormTitle, formTitle) &&
        StringComparer.Ordinal.Equals(current.FormDescription, formDescription) &&
        QuestionsEqual(current.Questions, questions) &&
        current.Slots.Length == slots.Length &&
        current.Slots.Zip(slots).All(pair =>
            StringComparer.Ordinal.Equals(pair.First.Id, pair.Second.Id) &&
            pair.First.StartUtc == pair.Second.StartUtc &&
            pair.First.EndUtc == pair.Second.EndUtc &&
            pair.First.Capacity == pair.Second.Capacity &&
            pair.First.Overbooking == pair.Second.Overbooking);

    private static bool TryConvertLocal(
        string value,
        TimeZoneInfo timeZone,
        out DateTime utc)
    {
        var formats = new[] { "yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd'T'HH:mm:ss" };
        if (!DateTime.TryParseExact(
                value,
                formats,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var local))
        {
            utc = default;
            return false;
        }

        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (timeZone.IsInvalidTime(local) || timeZone.IsAmbiguousTime(local))
        {
            utc = default;
            return false;
        }

        utc = TimeZoneInfo.ConvertTimeToUtc(local, timeZone);
        return true;
    }

    private static TimeZoneInfo ResolveTimeZone(string timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
            throw Validation("invalid_time_zone", "A time zone is required.");
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            throw Validation("invalid_time_zone", "The event time zone is not recognized.");
        }
        catch (InvalidTimeZoneException)
        {
            throw Validation("invalid_time_zone", "The event time zone is invalid.");
        }
    }

    private static void ValidateQuestionDefinitions(CustomFormQuestion[] questions)
    {
        if (questions is null)
            throw Validation("invalid_form", "The reservation questions are required.");
        if (questions.Any(question =>
                string.IsNullOrWhiteSpace(question.QuestionId) ||
                string.IsNullOrWhiteSpace(question.QuestionText) ||
                question.QuestionText.Length > 500))
            throw Validation("invalid_question", "Every question needs a valid identifier and label.");
        if (questions.Select(question => question.QuestionId)
            .Distinct(StringComparer.Ordinal).Count() != questions.Length)
            throw Validation("duplicate_question_id", "Question identifiers must be unique.");

        foreach (var question in questions)
        {
            if (question.Order < 0)
                throw Validation("invalid_question_order", "Question order cannot be negative.");
            var options = GetOptions(question);
            if (options.Any(option =>
                    string.IsNullOrWhiteSpace(option.OptionId) ||
                    string.IsNullOrWhiteSpace(option.OptionText) ||
                    option.OptionText.Length > 200))
                throw Validation("invalid_option", "Every choice needs a valid identifier and label.");
            if (options.Select(option => option.OptionId)
                .Distinct(StringComparer.Ordinal).Count() != options.Length)
                throw Validation("duplicate_option_id", "Choice identifiers must be unique.");
            if (question is MultipleChoiceQuestion or SingleChoiceQuestion && options.Length == 0)
                throw Validation("empty_choices", "Choice questions need at least one option.");
        }
    }

    private static CustomFormQuestion CopyQuestion(
        CustomFormQuestion question,
        Func<string> nextQuestionId,
        Func<QuestionOption, string> nextOptionId)
    {
        var id = nextQuestionId();
        return question switch
        {
            OpenQuestion item => new OpenQuestion(id, item.QuestionText, item.IsRequired, item.Order),
            TextInputQuestion item => new TextInputQuestion(id, item.QuestionText, item.IsRequired, item.Order),
            NumberQuestion item => new NumberQuestion(id, item.QuestionText, item.IsRequired, item.Order),
            MultipleChoiceQuestion item => new MultipleChoiceQuestion(
                id,
                item.QuestionText,
                item.IsRequired,
                item.Order,
                item.Options.Select(option => new QuestionOption(
                    nextOptionId(option),
                    option.OptionText,
                    option.Order)).ToArray()),
            SingleChoiceQuestion item => new SingleChoiceQuestion(
                id,
                item.QuestionText,
                item.IsRequired,
                item.Order,
                item.Options.Select(option => new QuestionOption(
                    nextOptionId(option),
                    option.OptionText,
                    option.Order)).ToArray()),
            BooleanQuestion item => new BooleanQuestion(id, item.QuestionText, item.IsRequired, item.Order),
            EmailQuestion item => new EmailQuestion(id, item.QuestionText, item.IsRequired, item.Order),
            _ => throw Validation("unsupported_question_type", "This question type is not supported.")
        };
    }

    private static QuestionOption[] GetOptions(CustomFormQuestion question) =>
        question switch
        {
            MultipleChoiceQuestion multiple => multiple.Options,
            SingleChoiceQuestion single => single.Options,
            _ => []
        };

    private static void ValidateAnswers(
        CustomFormQuestion[] questions,
        CustomFormAnswer[] answers)
    {
        if (answers is null)
            throw Validation("invalid_answers", "The answers are required.");
        if (answers.Select(answer => answer.QuestionId)
            .Distinct(StringComparer.Ordinal).Count() != answers.Length)
            throw Validation("duplicate_answer", "Each question can have one answer.");

        var questionMap = questions.ToDictionary(question => question.QuestionId, StringComparer.Ordinal);
        foreach (var answer in answers)
        {
            if (!questionMap.TryGetValue(answer.QuestionId, out var question))
                throw Validation("unknown_question", "An answer does not match the current reservation form.");
            ValidateAnswer(question, answer);
        }

        foreach (var question in questions.Where(question => question.IsRequired))
        {
            var answer = answers.FirstOrDefault(item => item.QuestionId == question.QuestionId);
            if (answer is null || IsEmptyRequiredAnswer(answer))
                throw Validation("required_answer", "Complete every required reservation question.");
        }
    }

    private static void ValidateAnswer(CustomFormQuestion question, CustomFormAnswer answer)
    {
        switch (question, answer)
        {
            case (OpenQuestion, OpenAnswer open):
                ValidateText(open.TextResponse);
                break;
            case (TextInputQuestion, OpenAnswer input):
                ValidateText(input.TextResponse);
                break;
            case (NumberQuestion, OpenAnswer number):
                if (!string.IsNullOrWhiteSpace(number.TextResponse) &&
                    !NumberQuestionValidation.IsValid(number.TextResponse))
                    throw Validation("invalid_number", "Enter a valid number.");
                break;
            case (EmailQuestion, EmailAnswer email):
                ValidateText(email.Email);
                if (!string.IsNullOrWhiteSpace(email.Email) &&
                    !MailAddress.TryCreate(email.Email, out _))
                    throw Validation("invalid_email", "Enter a valid email address.");
                break;
            case (BooleanQuestion, BooleanAnswer):
                break;
            case (SingleChoiceQuestion single, SingleChoiceAnswer selection):
                if (!single.Options.Any(option => option.OptionId == selection.SelectedOptionId))
                    throw Validation("invalid_choice", "A selected option is not part of the current form.");
                break;
            case (MultipleChoiceQuestion multiple, MultipleChoiceAnswer selection):
                if (selection.SelectedOptionIds.Distinct(StringComparer.Ordinal).Count() !=
                    selection.SelectedOptionIds.Length ||
                    selection.SelectedOptionIds.Any(id =>
                        !multiple.Options.Any(option => option.OptionId == id)))
                    throw Validation("invalid_choice", "A selected option is not part of the current form.");
                break;
            default:
                throw Validation("answer_type_mismatch", "An answer does not match its question type.");
        }
    }

    private static void ValidateText(string? value)
    {
        if ((value?.Length ?? 0) > 4000)
            throw Validation("answer_too_long", "Text answers are limited to 4,000 characters.");
    }

    private static bool IsEmptyRequiredAnswer(CustomFormAnswer answer) =>
        answer switch
        {
            OpenAnswer open => string.IsNullOrWhiteSpace(open.TextResponse),
            EmailAnswer email => string.IsNullOrWhiteSpace(email.Email),
            SingleChoiceAnswer selection => string.IsNullOrWhiteSpace(selection.SelectedOptionId),
            MultipleChoiceAnswer selection => selection.SelectedOptionIds.Length == 0,
            _ => false
        };

    private static bool QuestionsEqual(
        CustomFormQuestion[] left,
        CustomFormQuestion[] right)
    {
        if (left.Length != right.Length)
            return false;
        for (var index = 0; index < left.Length; index++)
        {
            var first = left[index];
            var second = right[index];
            if (first.GetType() != second.GetType() ||
                first.QuestionId != second.QuestionId ||
                first.QuestionText != second.QuestionText ||
                first.QuestionType != second.QuestionType ||
                first.IsRequired != second.IsRequired ||
                first.Order != second.Order)
                return false;
            var firstOptions = GetOptions(first);
            var secondOptions = GetOptions(second);
            if (firstOptions.Length != secondOptions.Length ||
                firstOptions.Where((option, optionIndex) =>
                    option.OptionId != secondOptions[optionIndex].OptionId ||
                    option.OptionText != secondOptions[optionIndex].OptionText ||
                    option.Order != secondOptions[optionIndex].Order).Any())
                return false;
        }
        return true;
    }

    private static int ActiveRequests(
        ReservationEvent item,
        string slotId,
        DateTime nowUtc) =>
        item.Requests.Count(request =>
            request.SlotId == slotId &&
            request.RetainedUntilUtc > nowUtc &&
            request.Status is ReservationRequestStatus.Pending or ReservationRequestStatus.Accepted);

    private static byte[] SerializeAnswers(CustomFormAnswer[] answers) =>
        new BsonDocument
        {
            { "answers", new BsonArray(answers.Select(answer => answer.ToBsonDocument())) }
        }.ToBson();

    private static byte[] SerializeForm(
        string title,
        string description,
        CustomFormQuestion[] questions)
    {
        return new BsonDocument
        {
            { "title", title },
            { "description", description },
            { "questions", new BsonArray(questions.Select(question => question.ToBsonDocument())) }
        }.ToBson();
    }

    private static void EnsureAggregateWithinLimit(ReservationEvent item)
    {
        if (item.ToBson().Length >
            ReservationEventLimits.MaximumAggregateBytes)
            throw Validation("aggregate_too_large", "This event has reached its storage limit.");
    }

    private static string ComputeRequestDigest(
        string slotId,
        int formVersion,
        CustomFormAnswer[] answers)
    {
        var builder = new StringBuilder();
        AppendDigestValue(builder, slotId);
        AppendDigestValue(builder, formVersion.ToString(CultureInfo.InvariantCulture));
        foreach (var answer in answers.OrderBy(answer => answer.QuestionId, StringComparer.Ordinal))
        {
            AppendDigestValue(builder, answer.QuestionId);
            AppendDigestValue(builder, answer.AnswerType.ToString());
            switch (answer)
            {
                case OpenAnswer open:
                    AppendDigestValue(builder, open.TextResponse);
                    break;
                case EmailAnswer email:
                    AppendDigestValue(builder, email.Email);
                    break;
                case BooleanAnswer boolean:
                    AppendDigestValue(builder, boolean.Value ? "true" : "false");
                    break;
                case SingleChoiceAnswer single:
                    AppendDigestValue(builder, single.SelectedOptionId);
                    break;
                case MultipleChoiceAnswer multiple:
                    foreach (var optionId in multiple.SelectedOptionIds.OrderBy(id => id, StringComparer.Ordinal))
                        AppendDigestValue(builder, optionId);
                    break;
                default:
                    throw Validation("unsupported_answer_type", "This answer type is not supported.");
            }
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())));
    }

    private static void AppendDigestValue(StringBuilder builder, string value) =>
        builder.Append(value.Length).Append(':').Append(value);

    private static void ValidateIdempotencyKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length is < 16 or > 100)
            throw Validation("invalid_idempotency_key", "A valid submission key is required.");
    }

    private static (long StartTicks, string RequestId) DecodeCursor(string cursor)
    {
        try
        {
            var values = Encoding.UTF8.GetString(Convert.FromBase64String(cursor)).Split(':', 2);
            if (values.Length != 2 ||
                !long.TryParse(values[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) ||
                ticks < DateTime.MinValue.Ticks ||
                ticks > DateTime.MaxValue.Ticks ||
                string.IsNullOrWhiteSpace(values[1]))
                throw new FormatException();
            return (ticks, values[1]);
        }
        catch (FormatException)
        {
            throw Validation("invalid_cursor", "The history cursor is invalid.");
        }
    }

    private static string EncodeCursor(DateTime startUtc, string requestId) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(
            $"{startUtc.Ticks.ToString(CultureInfo.InvariantCulture)}:{requestId}"));

    private static string NewId() => ObjectId.GenerateNewId().ToString();

    private static ReservationEventException NotFound() =>
        new(ReservationErrorKind.NotFound, "not_found", "The requested event or reservation was not found.");

    private static ReservationEventException Validation(string code, string message) =>
        new(ReservationErrorKind.Validation, code, message);

    private static ReservationEventException Conflict(string code, string message) =>
        new(ReservationErrorKind.Conflict, code, message);

    private static ReservationEventException Disabled(string code, string message) =>
        new(ReservationErrorKind.Disabled, code, message);
}
