using MongoDB.Bson;
using MongoDB.Driver;
using MorWalPizVideo.Models.Constraints;
using MorWalPizVideo.Server.Models;
using MorWalPizVideo.Server.Services.Interfaces;

namespace MorWalPizVideo.BackOffice.Tests.Features;

[Trait("Category", "TestGroup:BackOffice")]
public sealed class ReservationEventMongoTests
{
    [ReservationMongoFact]
    public async Task Discovery_filters_capacity_in_mongo_and_matches_only_live_same_channel_events()
    {
        await using var fixture = new Fixture();
        var calendarEvents = fixture.Database.GetCollection<CalendarEvent>(DbCollections.CalendarEvents);
        var now = DateTime.UtcNow;
        var start = now.AddDays(10);

        for (var index = 0; index < 100; index++)
        {
            var reservation = Reservation(
                $"full-{index}",
                "channel-a",
                start,
                [Request("account-a", "slot-a", start)]);
            await fixture.First.TryInsertAsync(reservation);
            await calendarEvents.InsertOneAsync(Calendar(reservation, "channel-a"));
        }

        var available = Reservation("available", "channel-a", start.AddDays(1), []);
        await fixture.First.TryInsertAsync(available);
        await calendarEvents.InsertOneAsync(Calendar(available, "channel-a"));

        var wrongChannel = Reservation("wrong-channel", "channel-a", start.AddDays(2), []);
        await fixture.First.TryInsertAsync(wrongChannel);
        await calendarEvents.InsertOneAsync(Calendar(wrongChannel, "channel-b"));

        var result = await fixture.First.GetAvailablePublishedEventsAsync("channel-a", now, 20);

        var eventRecord = Assert.Single(result);
        Assert.Equal(available.CalendarEventId, eventRecord.CalendarEventId);
        Assert.Equal("available", eventRecord.SourceTitleSnapshot);
    }

    [ReservationMongoFact]
    public async Task Independent_repository_clients_allow_one_compare_and_swap_writer()
    {
        await using var fixture = new Fixture();
        var item = Reservation("cas-event", "channel-a", DateTime.UtcNow.AddDays(1), []);
        Assert.True(await fixture.First.TryInsertAsync(item));

        var results = await Task.WhenAll(
            fixture.First.TryReplaceAsync(item with { Published = true }, item.Revision),
            fixture.Second.TryReplaceAsync(item with { TimeZone = "Europe/London" }, item.Revision));

        Assert.Single(results, changed => changed);
        Assert.Equal(
            2,
            (await fixture.Second.GetByCalendarEventIdAsync("channel-a", item.CalendarEventId))!.Revision);
    }

    [ReservationMongoFact]
    public async Task Slug_index_allows_reuse_between_channels_and_rejects_duplicates_within_one()
    {
        await using var fixture = new Fixture();
        var collection = fixture.Database.GetCollection<ReservationEvent>(DbCollections.ReservationEvents);
        var index = new CreateIndexModel<ReservationEvent>(
            Builders<ReservationEvent>.IndexKeys
                .Ascending(item => item.ChannelId)
                .Ascending(item => item.Slug),
            new CreateIndexOptions<ReservationEvent>
            {
                Name = "ux_reservationevents_channel_slug",
                Unique = true,
                PartialFilterExpression = new BsonDocumentFilterDefinition<ReservationEvent>(
                    new BsonDocument("slug", new BsonDocument("$type", "string")))
            });
        await collection.Indexes.CreateOneAsync(index);

        var first = Reservation("first", "channel-a", DateTime.UtcNow.AddDays(1), []) with
        {
            Slug = "community-day"
        };
        var sameChannel = Reservation("same-channel", "channel-a", DateTime.UtcNow.AddDays(2), []) with
        {
            Slug = first.Slug
        };
        var otherChannel = Reservation("other-channel", "channel-b", DateTime.UtcNow.AddDays(3), []) with
        {
            Slug = first.Slug
        };

        Assert.True(await fixture.First.TryInsertAsync(first));
        Assert.False(await fixture.First.TryInsertAsync(sameChannel));
        Assert.True(await fixture.First.TryInsertAsync(otherChannel));
    }

    private sealed class ReservationMongoFactAttribute : FactAttribute
    {
        public ReservationMongoFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RESERVATION_TEST_MONGO_URI")))
                Skip = "Requires RESERVATION_TEST_MONGO_URI pointing to an explicitly disposable Mongo test server.";
        }
    }

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly MongoClient client;
        private readonly string databaseName = $"reservation_tests_{Guid.NewGuid():N}";
        public IMongoDatabase Database { get; }
        public ReservationEventRepository First { get; }
        public ReservationEventRepository Second { get; }

        public Fixture()
        {
            var uri = Environment.GetEnvironmentVariable("RESERVATION_TEST_MONGO_URI")!;
            client = new MongoClient(uri);
            Database = client.GetDatabase(databaseName);
            First = new(Database);
            Second = new(new MongoClient(uri).GetDatabase(databaseName));
        }

        public async ValueTask DisposeAsync() =>
            await client.DropDatabaseAsync(databaseName);
    }

    private static ReservationEvent Reservation(
        string title,
        string channelId,
        DateTime start,
        ReservationEventRequest[] requests)
    {
        var slotId = requests.FirstOrDefault()?.SlotId ?? "slot-a";
        var slots = new[]
        {
            new ReservationEventSlot
            {
                Id = slotId,
                StartUtc = start,
                EndUtc = start.AddHours(1),
                Capacity = requests.Length == 0 ? 1 : requests.Length,
                LifetimeRequestCount = requests.Length
            }
        };
        return new ReservationEvent
        {
            Id = ObjectId.GenerateNewId().ToString(),
            ChannelId = channelId,
            CalendarEventId = ObjectId.GenerateNewId().ToString(),
            SourceTitleSnapshot = title,
            Published = true,
            Revision = 1,
            Slots = slots,
            Requests = requests,
            LifetimeRequestCount = requests.Length
        };
    }

    private static ReservationEventRequest Request(string accountId, string slotId, DateTime start) => new()
    {
        Id = ObjectId.GenerateNewId().ToString(),
        AccountId = accountId,
        SlotId = slotId,
        SlotStartUtc = start,
        SlotEndUtc = start.AddHours(1),
        Status = ReservationRequestStatus.Pending,
        CreatedAtUtc = DateTime.UtcNow,
        UpdatedAtUtc = DateTime.UtcNow,
        RetainedUntilUtc = start.AddMonths(1)
    };

    private static CalendarEvent Calendar(ReservationEvent reservation, string channelId) => new(
        reservation.SourceTitleSnapshot,
        "Description",
        DateTime.UtcNow,
        DateTime.UtcNow.AddHours(1),
        []) { Id = reservation.CalendarEventId, ChannelId = channelId };
}
