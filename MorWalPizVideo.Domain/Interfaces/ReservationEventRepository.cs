using MongoDB.Driver;
using MongoDB.Bson;
using MorWalPizVideo.Domain.Scenarios;
using MorWalPizVideo.Models.Constraints;
using MorWalPizVideo.Server.Models;
using MorWalPizVideo.Server.Services.Interfaces;

namespace MorWalPizVideo.Server.Services.Interfaces;

public sealed class ReservationEventRepository(IMongoDatabase database)
    : BaseRepository<ReservationEvent>(database, DbCollections.ReservationEvents),
      IReservationEventRepository
{
    public async Task<IReadOnlyList<string>> GetCalendarEventIdsWithReservationsAsync(
        string channelId,
        IReadOnlyList<string> calendarEventIds)
    {
        if (calendarEventIds.Count == 0)
            return [];
        return await _collection.Find(item =>
                item.ChannelId == channelId &&
                calendarEventIds.Contains(item.CalendarEventId))
            .Project(item => item.CalendarEventId)
            .ToListAsync();
    }

    public Task<ReservationEvent?> GetByCalendarEventIdAsync(
        string channelId,
        string calendarEventId) =>
        _collection
            .Find(item =>
                item.ChannelId == channelId &&
                item.CalendarEventId == calendarEventId)
            .FirstOrDefaultAsync();

    public Task<ReservationEvent?> GetByChannelIdAndSlugAsync(
        string channelId,
        string slug) =>
        _collection
            .Find(item => item.ChannelId == channelId && item.Slug == slug)
            .FirstOrDefaultAsync();

    public async Task<IList<ReservationEvent>> GetByChannelIdAsync(string channelId, int limit = 100) =>
        await _collection.Find(item => item.ChannelId == channelId)
            .SortBy(item => item.CalendarEventId)
            .ThenBy(item => item.Id)
            .Limit(limit)
            .ToListAsync();

    public async Task<IList<ReservationEvent>> GetAvailablePublishedEventsAsync(
        string channelId,
        DateTime nowUtc,
        int limit)
    {
        var now = new BsonDateTime(nowUtc);
        var activeRequestCondition = And(
            Compare("$eq", "$$request.slotId", "$$slot.id"),
            new BsonDocument("$in", new BsonArray
            {
                "$$request.status",
                new BsonArray
                {
                    ReservationRequestStatus.Pending.ToString(),
                    ReservationRequestStatus.Accepted.ToString()
                }
            }),
            Compare("$gt", "$$request.retainedUntilUtc", now));
        var activeRequestsForSlot = new BsonDocument("$size",
            ArrayFilter("$requests", "request", activeRequestCondition));
        var availableSlots = ArrayFilter(
            "$slots",
            "slot",
            And(
                Compare("$gt", "$$slot.startUtc", now),
                Compare(
                    "$lt",
                    activeRequestsForSlot,
                    new BsonDocument("$add", new BsonArray
                    {
                        "$$slot.capacity",
                        new BsonDocument("$ifNull", new BsonArray { "$$slot.overbooking", 0 })
                    }))));
        var pipeline = new[]
        {
            new BsonDocument("$match", new BsonDocument
            {
                { "channelId", channelId },
                { "published", true }
            }),
            new BsonDocument("$addFields", new BsonDocument("availableSlots", availableSlots)),
            new BsonDocument("$match", new BsonDocument("availableSlots.0", new BsonDocument("$exists", true))),
            new BsonDocument("$addFields", new BsonDocument("calendarEventObjectId",
                new BsonDocument("$convert", new BsonDocument
                {
                    { "input", "$calendarEventId" },
                    { "to", "objectId" },
                    { "onError", BsonNull.Value },
                    { "onNull", BsonNull.Value }
                }))),
            new BsonDocument("$lookup", new BsonDocument
            {
                { "from", DbCollections.CalendarEvents },
                { "localField", "calendarEventObjectId" },
                { "foreignField", "_id" },
                { "as", "calendarEvent" }
            }),
            new BsonDocument("$unwind", "$calendarEvent"),
            new BsonDocument("$match", new BsonDocument("calendarEvent.channelId", channelId)),
            new BsonDocument("$addFields", new BsonDocument
            {
                { "sourceTitleSnapshot", "$calendarEvent.title" },
                { "nextAvailableSlotUtc", new BsonDocument("$min", "$availableSlots.startUtc") }
            }),
            new BsonDocument("$sort", new BsonDocument
            {
                { "nextAvailableSlotUtc", 1 },
                { "_id", 1 }
            }),
            new BsonDocument("$limit", limit),
            new BsonDocument("$project", new BsonDocument
            {
                { "availableSlots", 0 },
                { "calendarEvent", 0 },
                { "calendarEventObjectId", 0 },
                { "nextAvailableSlotUtc", 0 }
            })
        };

        return await _collection.Aggregate<ReservationEvent>(pipeline).ToListAsync();
    }

    private static BsonDocument ArrayFilter(string input, string variable, BsonValue condition) =>
        new("$filter", new BsonDocument
        {
            { "input", input },
            { "as", variable },
            { "cond", condition }
        });

    private static BsonDocument And(params BsonValue[] conditions) =>
        new("$and", new BsonArray(conditions));

    private static BsonDocument Compare(string operation, BsonValue left, BsonValue right) =>
        new(operation, new BsonArray { left, right });

    public async Task<IList<ReservationEvent>> GetChannelPageAsync(
        string channelId,
        string? afterCalendarEventId,
        string? afterId,
        int limit)
    {
        var filter = Builders<ReservationEvent>.Filter.Eq(item => item.ChannelId, channelId);
        if (!string.IsNullOrEmpty(afterCalendarEventId) && !string.IsNullOrEmpty(afterId))
        {
            filter &= Builders<ReservationEvent>.Filter.Or(
                Builders<ReservationEvent>.Filter.Gt(
                    item => item.CalendarEventId,
                    afterCalendarEventId),
                Builders<ReservationEvent>.Filter.And(
                    Builders<ReservationEvent>.Filter.Eq(
                        item => item.CalendarEventId,
                        afterCalendarEventId),
                    Builders<ReservationEvent>.Filter.Gt(item => item.Id, afterId)));
        }

        return await _collection.Find(filter)
            .SortBy(item => item.CalendarEventId)
            .ThenBy(item => item.Id)
            .Limit(limit)
            .ToListAsync();
    }

    public Task<ReservationEvent?> GetByEventAndAccountAsync(
        string channelId,
        string calendarEventId,
        string accountId)
    {
        var filter = Builders<ReservationEvent>.Filter.Eq(item => item.ChannelId, channelId) &
                     Builders<ReservationEvent>.Filter.Eq(item => item.CalendarEventId, calendarEventId) &
                     Builders<ReservationEvent>.Filter.ElemMatch(
                         item => item.Requests,
            request => request.AccountId == accountId && !request.IsManual);
        return _collection.Find(filter).FirstOrDefaultAsync();
    }

    public async Task<IList<ReservationHistoryCandidate>> GetHistoryPageAsync(
        string accountId,
        DateTime retainedAfterUtc,
        DateTime? afterStartUtc,
        string? afterRequestId,
        int limit)
    {
        var pipeline = new List<BsonDocument>
        {
            new("$match", new BsonDocument("requests", new BsonDocument("$elemMatch",
                new BsonDocument
                {
                    { "accountId", accountId },
                    { "isManual", new BsonDocument("$ne", true) },
                    { "retainedUntilUtc", new BsonDocument("$gt", new BsonDateTime(retainedAfterUtc)) }
                }))),
            new("$unwind", "$requests"),
            new("$match", new BsonDocument
            {
                { "requests.accountId", accountId },
                { "requests.isManual", new BsonDocument("$ne", true) },
                { "requests.retainedUntilUtc", new BsonDocument("$gt", new BsonDateTime(retainedAfterUtc)) }
            }),
            new("$unwind", "$slots"),
            new("$match", new BsonDocument("$expr",
                new BsonDocument("$eq", new BsonArray { "$requests.slotId", "$slots.id" })))
        };

        if (afterStartUtc is not null && !string.IsNullOrEmpty(afterRequestId))
        {
            pipeline.Add(new BsonDocument("$match", new BsonDocument("$or", new BsonArray
            {
                new BsonDocument("slots.startUtc", new BsonDocument("$gt", new BsonDateTime(afterStartUtc.Value))),
                new BsonDocument
                {
                    { "slots.startUtc", new BsonDateTime(afterStartUtc.Value) },
                    { "requests.id", new BsonDocument("$gt", afterRequestId) }
                }
            })));
        }

        pipeline.Add(new BsonDocument("$sort", new BsonDocument
        {
            { "slots.startUtc", 1 },
            { "requests.id", 1 }
        }));
        pipeline.Add(new BsonDocument("$limit", limit));
        pipeline.Add(new BsonDocument("$project", new BsonDocument
        {
            { "_id", 1 },
            { "creationDateTime", 1 },
            { "channelId", 1 },
            { "calendarEventId", 1 },
            { "sourceTitleSnapshot", 1 },
            { "timeZone", 1 },
            { "published", 1 },
            { "revision", 1 },
            { "configurationRevision", 1 },
            { "maxActiveRequestsPerAccount", 1 },
            { "withdrawalLimitDays", 1 },
            { "formVersion", 1 },
            { "formTitle", 1 },
            { "formDescription", 1 },
            { "questions", 1 },
            { "usedQuestionIds", 1 },
            { "usedOptionIds", 1 },
            { "slots", new BsonArray { "$slots" } },
            { "requests", new BsonArray { "$requests" } },
            { "lifetimeRequestCount", 1 }
        }));

        var events = await _collection.Aggregate<ReservationEvent>(pipeline).ToListAsync();
        return events.Select(item => new ReservationHistoryCandidate(
            item,
            item.Requests[0],
            item.Slots[0])).ToList();
    }

    public Task<ReservationEvent?> GetByRequestAsync(
        string accountId,
        string requestId)
    {
        var filter = Builders<ReservationEvent>.Filter.ElemMatch(
            item => item.Requests,
            request => request.AccountId == accountId && request.Id == requestId && !request.IsManual);
        return _collection.Find(filter).FirstOrDefaultAsync();
    }

    public async Task<IList<ReservationEvent>> GetExpiredCandidatesAsync(DateTime nowUtc, int limit = 100)
    {
        var filter = Builders<ReservationEvent>.Filter.Lte(
            "requests.retainedUntilUtc",
            nowUtc);
        return await _collection.Find(filter)
            .SortBy(item => item.Id)
            .Limit(limit)
            .ToListAsync();
    }

    public async Task<bool> TryInsertAsync(ReservationEvent reservationEvent)
    {
        try
        {
            await _collection.InsertOneAsync(reservationEvent);
            return true;
        }
        catch (MongoWriteException exception)
            when (exception.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            return false;
        }
    }

    public async Task<bool> TryReplaceAsync(
        ReservationEvent reservationEvent,
        long expectedRevision)
    {
        var filter = Builders<ReservationEvent>.Filter.Eq(item => item.Id, reservationEvent.Id) &
                     Builders<ReservationEvent>.Filter.Eq(item => item.ChannelId, reservationEvent.ChannelId) &
                     Builders<ReservationEvent>.Filter.Eq(item => item.Revision, expectedRevision);
        try
        {
            var result = await _collection.ReplaceOneAsync(
                filter,
                reservationEvent with { Revision = expectedRevision + 1 });
            return result.ModifiedCount == 1;
        }
        catch (MongoWriteException exception)
            when (exception.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            return false;
        }
    }
}

public sealed class ReservationEventMockRepository(IMockScenario scenario)
    : BaseMockRepository<ReservationEvent>(scenario, DbCollections.ReservationEvents),
      IReservationEventRepository
{
    public Task<IReadOnlyList<string>> GetCalendarEventIdsWithReservationsAsync(
        string channelId,
        IReadOnlyList<string> calendarEventIds) =>
        Task.FromResult<IReadOnlyList<string>>(scenario.Read<ReservationEvent>(_fileName)
            .Where(item =>
                item.ChannelId == channelId &&
                calendarEventIds.Contains(item.CalendarEventId, StringComparer.Ordinal))
            .Select(item => item.CalendarEventId)
            .ToArray());

    public Task<ReservationEvent?> GetByCalendarEventIdAsync(
        string channelId,
        string calendarEventId) =>
        Task.FromResult(scenario.Read<ReservationEvent>(_fileName).FirstOrDefault(item =>
            item.ChannelId == channelId &&
            item.CalendarEventId == calendarEventId));

    public Task<ReservationEvent?> GetByChannelIdAndSlugAsync(
        string channelId,
        string slug) =>
        Task.FromResult(scenario.Read<ReservationEvent>(_fileName).FirstOrDefault(item =>
            item.ChannelId == channelId &&
            item.Slug == slug));

    public Task<IList<ReservationEvent>> GetByChannelIdAsync(string channelId, int limit = 100) =>
        Task.FromResult<IList<ReservationEvent>>(
            scenario.Read<ReservationEvent>(_fileName)
                .Where(item => item.ChannelId == channelId)
                .OrderBy(item => item.CalendarEventId, StringComparer.Ordinal)
                .ThenBy(item => item.Id, StringComparer.Ordinal)
                .Take(limit)
                .ToList());

    public Task<IList<ReservationEvent>> GetAvailablePublishedEventsAsync(
        string channelId,
        DateTime nowUtc,
        int limit) =>
        Task.FromResult<IList<ReservationEvent>>(
            scenario.Read<ReservationEvent>(_fileName)
                .Where(item =>
                    item.ChannelId == channelId &&
                    item.Published &&
                    item.Slots.Any(slot =>
                        slot.StartUtc > nowUtc &&
                        item.Requests.Count(request =>
                            request.SlotId == slot.Id &&
                            request.RetainedUntilUtc > nowUtc &&
                            request.Status is ReservationRequestStatus.Pending or ReservationRequestStatus.Accepted) <
                        (long)slot.Capacity + slot.Overbooking))
                .Select(item => (
                    Event: item,
                    Source: scenario.Read<CalendarEvent>(DbCollections.CalendarEvents)
                        .FirstOrDefault(source =>
                            source.Id == item.CalendarEventId &&
                            source.ChannelId == channelId)))
                .Where(candidate => candidate.Source is not null)
                .Select(candidate => candidate.Event with
                {
                    SourceTitleSnapshot = candidate.Source!.Title
                })
                .OrderBy(item => item.Slots
                    .Where(slot => slot.StartUtc > nowUtc &&
                        item.Requests.Count(request =>
                            request.SlotId == slot.Id &&
                            request.RetainedUntilUtc > nowUtc &&
                            request.Status is ReservationRequestStatus.Pending or ReservationRequestStatus.Accepted) <
                        (long)slot.Capacity + slot.Overbooking)
                    .Min(slot => slot.StartUtc))
                .ThenBy(item => item.Id, StringComparer.Ordinal)
                .Take(limit)
                .ToList());

    public Task<IList<ReservationEvent>> GetChannelPageAsync(
        string channelId,
        string? afterCalendarEventId,
        string? afterId,
        int limit) =>
        Task.FromResult<IList<ReservationEvent>>(
            scenario.Read<ReservationEvent>(_fileName)
                .Where(item =>
                    item.ChannelId == channelId &&
                    (string.IsNullOrEmpty(afterCalendarEventId) ||
                     string.CompareOrdinal(item.CalendarEventId, afterCalendarEventId) > 0 ||
                     (StringComparer.Ordinal.Equals(item.CalendarEventId, afterCalendarEventId) &&
                      string.CompareOrdinal(item.Id, afterId) > 0)))
                .OrderBy(item => item.CalendarEventId, StringComparer.Ordinal)
                .ThenBy(item => item.Id, StringComparer.Ordinal)
                .Take(limit)
                .ToList());

    public Task<ReservationEvent?> GetByEventAndAccountAsync(
        string channelId,
        string calendarEventId,
        string accountId) =>
        Task.FromResult(scenario.Read<ReservationEvent>(_fileName).FirstOrDefault(item =>
            item.ChannelId == channelId &&
            item.CalendarEventId == calendarEventId &&
            item.Requests.Any(request => !request.IsManual && request.AccountId == accountId)));

    public Task<IList<ReservationHistoryCandidate>> GetHistoryPageAsync(
        string accountId,
        DateTime retainedAfterUtc,
        DateTime? afterStartUtc,
        string? afterRequestId,
        int limit)
    {
        var candidates = scenario.Read<ReservationEvent>(_fileName)
            .Where(item => item.Requests.Any(request =>
                !request.IsManual &&
                request.AccountId == accountId &&
                request.RetainedUntilUtc > retainedAfterUtc))
            .SelectMany(item => item.Requests
                .Where(request =>
                    !request.IsManual &&
                    request.AccountId == accountId &&
                    request.RetainedUntilUtc > retainedAfterUtc)
                .SelectMany(request => item.Slots
                    .Where(slot => slot.Id == request.SlotId)
                    .Select(slot => new ReservationHistoryCandidate(item, request, slot))))
            .Where(candidate =>
                afterStartUtc is null ||
                candidate.Slot.StartUtc > afterStartUtc.Value ||
                (candidate.Slot.StartUtc == afterStartUtc.Value &&
                 string.CompareOrdinal(candidate.Request.Id, afterRequestId) > 0))
            .OrderBy(candidate => candidate.Slot.StartUtc)
            .ThenBy(candidate => candidate.Request.Id, StringComparer.Ordinal)
            .Select(candidate => candidate with
            {
                Event = candidate.Event with
                {
                    Requests = [candidate.Request],
                    Slots = [candidate.Slot]
                }
            })
            .Take(limit)
            .ToList();
        return Task.FromResult<IList<ReservationHistoryCandidate>>(candidates);
    }

    public Task<ReservationEvent?> GetByRequestAsync(
        string accountId,
        string requestId) =>
        Task.FromResult(scenario.Read<ReservationEvent>(_fileName).FirstOrDefault(item =>
            item.Requests.Any(request =>
                !request.IsManual &&
                request.AccountId == accountId &&
                request.Id == requestId)));

    public Task<IList<ReservationEvent>> GetExpiredCandidatesAsync(DateTime nowUtc, int limit = 100) =>
        Task.FromResult<IList<ReservationEvent>>(
            scenario.Read<ReservationEvent>(_fileName)
                .Where(item => item.Requests.Any(request =>
                    request.RetainedUntilUtc <= nowUtc))
                .OrderBy(item => item.Id, StringComparer.Ordinal)
                .Take(limit)
                .ToList());

    public Task<bool> TryInsertAsync(ReservationEvent reservationEvent)
    {
        lock (scenario)
        {
            if (scenario.Read<ReservationEvent>(_fileName).Any(item =>
                    item.ChannelId == reservationEvent.ChannelId &&
                    (item.CalendarEventId == reservationEvent.CalendarEventId ||
                     (reservationEvent.Slug is not null &&
                      item.Slug == reservationEvent.Slug))))
                return Task.FromResult(false);

            scenario.Add(_fileName, reservationEvent);
            return Task.FromResult(true);
        }
    }

    public Task<bool> TryReplaceAsync(
        ReservationEvent reservationEvent,
        long expectedRevision)
    {
        lock (scenario)
        {
            if (!scenario.Read<ReservationEvent>(_fileName).Any(item =>
                    item.Id == reservationEvent.Id &&
                    item.ChannelId == reservationEvent.ChannelId &&
                    item.Revision == expectedRevision))
                return Task.FromResult(false);
            if (reservationEvent.Slug is not null &&
                scenario.Read<ReservationEvent>(_fileName).Any(item =>
                    item.ChannelId == reservationEvent.ChannelId &&
                    item.Id != reservationEvent.Id &&
                    item.Slug == reservationEvent.Slug))
                return Task.FromResult(false);

            scenario.Replace(
                _fileName,
                reservationEvent with { Revision = expectedRevision + 1 });
            return Task.FromResult(true);
        }
    }
}
