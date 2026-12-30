using MongoDB.Bson;
using MorWalPiz.Contracts.Contracts;
using MorWalPizVideo.Domain.Scenarios;
using MorWalPizVideo.Models.Constraints;
using MorWalPizVideo.Server.Models;
using MorWalPizVideo.Server.Services;
using MorWalPizVideo.Server.Services.Interfaces;

namespace MorWalPizVideo.BackOffice.Tests.Features;

[Trait("Category", "TestGroup:BackOffice")]
public sealed class ReservationEventTests
{
    [Theory]
    [InlineData("Giornata al campo!", "giornata-al-campo")]
    [InlineData("  Festa d'été  ", "festa-d-ete")]
    [InlineData("!!!", "")]
    public void Slugs_are_suggested_from_titles(string title, string expected) =>
        Assert.Equal(expected, ReservationEventSlug.FromTitle(title));

    [Fact]
    public async Task Slug_is_unique_per_channel_and_can_be_changed()
    {
        var scenario = new ReservationScenario();
        scenario.Add(DbCollections.CalendarEvents, new CalendarEvent(
            "Same event",
            "Description",
            DateTime.UtcNow.AddDays(10),
            DateTime.UtcNow.AddDays(10).AddHours(1),
            []) { Id = "calendar-event-1", ChannelId = "channel-1" });
        scenario.Add(DbCollections.CalendarEvents, new CalendarEvent(
            "Other event",
            "Description",
            DateTime.UtcNow.AddDays(10),
            DateTime.UtcNow.AddDays(10).AddHours(1),
            []) { Id = "calendar-event-2", ChannelId = "channel-1" });
        scenario.Add(DbCollections.CalendarEvents, new CalendarEvent(
            "Same event",
            "Description",
            DateTime.UtcNow.AddDays(10),
            DateTime.UtcNow.AddDays(10).AddHours(1),
            []) { Id = "calendar-event-3", ChannelId = "channel-2" });
        var repository = new ReservationEventMockRepository(scenario);
        var service = new ReservationEventService(
            repository,
            new CalendarServiceFake(scenario),
            formRepository: null!,
            new FixedTimeProvider(new DateTime(2035, 4, 1, 0, 0, 0, DateTimeKind.Utc)));
        SaveReservationConfigurationCommand Configuration(string? slug = null) =>
            new(0, null, "Europe/Rome", 1, "Reservations", "", [], [], slug);

        var first = await service.SaveConfigurationAsync(
            "channel-1",
            "calendar-event-1",
            Configuration("same-event"));
        var duplicate = await Assert.ThrowsAsync<ReservationEventException>(() =>
            service.SaveConfigurationAsync(
                "channel-1",
                "calendar-event-2",
                Configuration("same-event")));
        var otherChannel = await service.SaveConfigurationAsync(
            "channel-2",
            "calendar-event-3",
            Configuration("same-event"));
        var renamed = await service.SaveConfigurationAsync(
            "channel-1",
            "calendar-event-1",
            ConfigurationForRevision(first.Revision, "new-slug"));

        Assert.Equal("slug_conflict", duplicate.Code);
        Assert.Equal("same-event", otherChannel.Slug);
        Assert.Equal("new-slug", renamed.Slug);
    }

    [Fact]
    public async Task Slug_backfill_is_bounded_resumable_and_preserves_existing_event_data()
    {
        var scenario = new ReservationScenario();
        var now = DateTime.UtcNow;
        var first = Event("calendar-event-first", [
            Request("request-1", "account-1", "slot-1", now.AddDays(1))
        ]) with { SourceTitleSnapshot = "Community day" };
        var second = Event("calendar-event-second", []) with
        {
            SourceTitleSnapshot = "Community day"
        };
        scenario.Add(DbCollections.CalendarEvents, new CalendarEvent(
            "Community day",
            "Description",
            now.AddDays(10),
            now.AddDays(10).AddHours(1),
            []) { Id = first.CalendarEventId, ChannelId = first.ChannelId });
        scenario.Add(DbCollections.CalendarEvents, new CalendarEvent(
            "Community day",
            "Description",
            now.AddDays(11),
            now.AddDays(11).AddHours(1),
            []) { Id = second.CalendarEventId, ChannelId = second.ChannelId });
        var repository = new ReservationEventMockRepository(scenario);
        await repository.TryInsertAsync(first);
        await repository.TryInsertAsync(second);
        var service = new ReservationEventService(
            repository,
            new CalendarServiceFake(scenario),
            formRepository: null!,
            new FixedTimeProvider(now));

        var pageOne = await service.BackfillMissingSlugsAsync("channel-1", null, null, 1);
        var pageTwo = await service.BackfillMissingSlugsAsync(
            "channel-1",
            pageOne.NextCalendarEventId,
            pageOne.NextId,
            1);
        var migratedFirst = await repository.GetByCalendarEventIdAsync(
            "channel-1",
            first.CalendarEventId);
        var migratedSecond = await repository.GetByCalendarEventIdAsync(
            "channel-1",
            second.CalendarEventId);

        Assert.Equal(1, pageOne.UpdatedCount);
        Assert.NotNull(pageOne.NextCalendarEventId);
        Assert.Equal(1, pageTwo.UpdatedCount);
        Assert.Null(pageTwo.NextCalendarEventId);
        Assert.NotEqual(migratedFirst!.Slug, migratedSecond!.Slug);
        Assert.Equal(first.Requests, migratedFirst.Requests);
        Assert.Equal(first.Slots, migratedFirst.Slots);
        Assert.Equal(first.Revision + 1, migratedFirst.Revision);
    }

    [Fact]
    public async Task Published_events_resolve_by_channel_scoped_slug_and_keep_calendar_identity()
    {
        var (service, eventId, _) = CreateService();
        var configured = await service.SaveConfigurationAsync(
            "channel-1",
            eventId,
            new SaveReservationConfigurationCommand(
                0,
                null,
                "Europe/Rome",
                1,
                "Reservations",
                string.Empty,
                [],
                [new ReservationSlotCommand(
                    null,
                    "2035-05-01T10:00",
                    "2035-05-01T11:00",
                    1)],
                "community-day"));
        await service.SetPublishedAsync("channel-1", eventId, configured.Revision, true);

        var found = await service.GetPublishedEventBySlugAsync("channel-1", " Community-Day ");
        var wrongChannel = await service.GetPublishedEventBySlugAsync("channel-2", "community-day");

        Assert.NotNull(found);
        Assert.Equal(eventId, found.CalendarEventId);
        Assert.Null(wrongChannel);
    }

    [Theory]
    [InlineData("has spaces")]
    [InlineData("-leading-hyphen")]
    [InlineData("0123456789abcdef01234567")]
    public async Task Invalid_slugs_are_rejected(string slug)
    {
        var (service, eventId, _) = CreateService();

        var exception = await Assert.ThrowsAsync<ReservationEventException>(() =>
            service.SaveConfigurationAsync(
                "channel-1",
                eventId,
                new SaveReservationConfigurationCommand(
                    0, null, "Europe/Rome", 1, "Reservations", "", [], [], slug)));

        Assert.Equal("invalid_slug", exception.Code);
    }

    [Fact]
    public async Task Slug_longer_than_120_characters_is_rejected()
    {
        var (service, eventId, _) = CreateService();

        var exception = await Assert.ThrowsAsync<ReservationEventException>(() =>
            service.SaveConfigurationAsync(
                "channel-1",
                eventId,
                new SaveReservationConfigurationCommand(
                    0, null, "Europe/Rome", 1, "Reservations", "", [], [], new string('a', 121))));

        Assert.Equal("invalid_slug", exception.Code);
    }

    private static SaveReservationConfigurationCommand ConfigurationForRevision(
        long revision,
        string slug) =>
        new(revision, null, "Europe/Rome", 1, "Reservations", "", [], [], slug);

    [Fact]
    public async Task Number_question_is_copied_from_source_form_with_a_new_id()
    {
        var forms = new CustomFormMockRepository(new PrimaryScenario());
        var form = new CustomForm("Source", "Description", "source",
            [new NumberQuestion("source-number", "Amount", false, 0)],
            channelId: "channel-1") { Id = "source-form" };
        await forms.AddItemAsync(form);
        var (service, eventId, _) = CreateService(formRepository: forms);

        var configured = await service.SaveConfigurationAsync("channel-1", eventId,
            new SaveReservationConfigurationCommand(0, form.Id, "Europe/Rome", 1,
                "Reservations", "", [], []));
        var copy = Assert.IsType<NumberQuestion>(Assert.Single(configured.Questions));
        Assert.NotEqual("source-number", copy.QuestionId);
        Assert.Equal("Amount", copy.QuestionText);
    }

    [Fact]
    public async Task Number_questions_validate_creation_updates_and_historical_visibility()
    {
        var (service, eventId, _) = CreateService();
        var configured = await service.SaveConfigurationAsync(
            "channel-1", eventId, new SaveReservationConfigurationCommand(
                0, null, "Europe/Rome", 1, "Reservations", "",
                [new NumberQuestion("temporary", "Amount", true, 0)],
                [new ReservationSlotCommand(null, "2035-05-01T10:00", "2035-05-01T11:00", 2)]));
        var question = Assert.IsType<NumberQuestion>(Assert.Single(configured.Questions));
        Assert.NotEqual("temporary", question.QuestionId);
        var published = await service.SetPublishedAsync("channel-1", eventId, configured.Revision, true);
        CreateReservationCommand Command(CustomFormAnswer[] answers) =>
            new(published.Slots[0].Id, published.FormVersion, answers, "number-request-key");

        var invalid = await Assert.ThrowsAsync<ReservationEventException>(() =>
            service.CreateRequestAsync("channel-1", eventId, "account-a",
                Command([new OpenAnswer(question.QuestionId, "1,5")])));
        Assert.Equal("invalid_number", invalid.Code);
        var missing = await Assert.ThrowsAsync<ReservationEventException>(() =>
            service.CreateRequestAsync("channel-1", eventId, "account-a", Command([])));
        Assert.Equal("required_answer", missing.Code);
        var wrongType = await Assert.ThrowsAsync<ReservationEventException>(() =>
            service.CreateRequestAsync("channel-1", eventId, "account-a",
                Command([new BooleanAnswer(question.QuestionId, true)])));
        Assert.Equal("answer_type_mismatch", wrongType.Code);

        var created = await service.CreateRequestAsync("channel-1", eventId, "account-a",
            Command([new OpenAnswer(question.QuestionId, "0")]));
        var rejectedUpdate = await Assert.ThrowsAsync<ReservationEventException>(() =>
            service.UpdateAnswersAsync("account-a", created.Request.Id, created.Request.Revision,
                published.FormVersion, [new OpenAnswer(question.QuestionId, "NaN")]));
        Assert.Equal("invalid_number", rejectedUpdate.Code);
        var updated = await service.UpdateAnswersAsync("account-a", created.Request.Id,
            created.Request.Revision, published.FormVersion, [new OpenAnswer(question.QuestionId, "-1.25e2")]);
        Assert.Equal("-1.25e2", Assert.IsType<OpenAnswer>(Assert.Single(updated.Request.Answers)).TextResponse);

        var visible = ReservationContractUtils.ToRequest(updated.Event, updated.Request, "Event");
        Assert.Single(visible.Answers);
        Assert.Null(visible.WithdrawalDeadlineUtc);
        var limited = ReservationContractUtils.ToRequest(
            updated.Event with { WithdrawalLimitDays = 2 },
            updated.Request,
            "Event");
        Assert.Equal(
            updated.Request.SlotStartUtc.AddDays(-2),
            limited.WithdrawalDeadlineUtc);
        var historical = updated.Request with { Answers = [new OpenAnswer(question.QuestionId, "old text")] };
        Assert.Empty(ReservationContractUtils.ToRequest(updated.Event, historical, "Event").Answers);
        Assert.Single(historical.Answers);
    }

    [Theory]
    [InlineData(ReservationRequestStatus.Pending)]
    [InlineData(ReservationRequestStatus.Accepted)]
    public async Task Owner_can_revoke_active_request_before_day_limit(
        ReservationRequestStatus initialStatus)
    {
        var clock = new FixedTimeProvider(new DateTime(2035, 4, 1, 0, 0, 0, DateTimeKind.Utc));
        var (service, eventId, _) = CreateService(clock);
        var published = await ConfigureAndPublishAsync(
            service,
            eventId,
            capacity: 1,
            slotCount: 1,
            withdrawalLimitDays: 2);
        var created = await service.CreateRequestAsync(
            "channel-1",
            eventId,
            "account-a",
            CreateCommand(published.Slots[0].Id, "request-key-000001"));
        var wrongOwner = await Assert.ThrowsAsync<ReservationEventException>(() =>
            service.RevokeMyRequestAsync("account-b", created.Request.Id, created.Request.Revision));
        Assert.Equal(ReservationErrorKind.NotFound, wrongOwner.Kind);
        var requestRevision = created.Request.Revision;
        if (initialStatus == ReservationRequestStatus.Accepted)
        {
            var accepted = await service.ModerateAsync(
                "channel-1",
                eventId,
                created.Request.Id,
                created.Event.Revision,
                ReservationRequestStatus.Accepted);
            requestRevision = accepted.Requests.Single().Revision;
        }

        clock.SetUtcNow(published.Slots[0].StartUtc.AddDays(-2).AddTicks(-1));
        var revoked = await service.RevokeMyRequestAsync(
            "account-a",
            created.Request.Id,
            requestRevision);

        Assert.Equal(ReservationRequestStatus.Revoked, revoked.Request.Status);
        Assert.Equal(requestRevision + 1, revoked.Request.Revision);
        Assert.Equal(created.Request.Answers, revoked.Request.Answers);
        Assert.Equal(created.Request.RetainedUntilUtc, revoked.Request.RetainedUntilUtc);
        Assert.Equal(1, revoked.Event.LifetimeRequestCount);
        Assert.Equal(
            1,
            ReservationContractUtils.ToSlot(
                revoked.Event,
                Assert.Single(revoked.Event.Slots),
                clock.GetUtcNow().UtcDateTime).Remaining);
    }

    [Fact]
    public async Task Owner_cannot_revoke_at_or_after_positive_day_limit()
    {
        var clock = new FixedTimeProvider(new DateTime(2035, 4, 1, 0, 0, 0, DateTimeKind.Utc));
        var (service, eventId, _) = CreateService(clock);
        var published = await ConfigureAndPublishAsync(
            service,
            eventId,
            capacity: 1,
            slotCount: 1,
            withdrawalLimitDays: 2);
        var created = await service.CreateRequestAsync(
            "channel-1",
            eventId,
            "account-a",
            CreateCommand(published.Slots[0].Id, "request-key-000001"));
        clock.SetUtcNow(published.Slots[0].StartUtc.AddDays(-2));

        var exception = await Assert.ThrowsAsync<ReservationEventException>(() =>
            service.RevokeMyRequestAsync("account-a", created.Request.Id, created.Request.Revision));

        Assert.Equal("withdrawal_closed", exception.Code);
        var unchanged = await service.GetHistoryAsync("account-a", null, 20);
        Assert.Equal(ReservationRequestStatus.Pending, Assert.Single(unchanged.Items).Request.Status);
    }

    [Fact]
    public async Task Zero_day_limit_allows_revocation_after_slot_starts_during_retention()
    {
        var clock = new FixedTimeProvider(new DateTime(2035, 4, 1, 0, 0, 0, DateTimeKind.Utc));
        var (service, eventId, _) = CreateService(clock);
        var published = await ConfigureAndPublishAsync(service, eventId, 1, 1);
        var created = await service.CreateRequestAsync(
            "channel-1",
            eventId,
            "account-a",
            CreateCommand(published.Slots[0].Id, "request-key-000001"));
        clock.SetUtcNow(published.Slots[0].EndUtc.AddHours(1));

        var revoked = await service.RevokeMyRequestAsync(
            "account-a",
            created.Request.Id,
            created.Request.Revision);

        Assert.Equal(ReservationRequestStatus.Revoked, revoked.Request.Status);
    }

    [Fact]
    public async Task Configuration_preserves_existing_limits_when_older_client_omits_them()
    {
        var (service, eventId, _) = CreateService();
        var configured = await service.SaveConfigurationAsync(
            "channel-1",
            eventId,
            new SaveReservationConfigurationCommand(
                0,
                null,
                "Europe/Rome",
                1,
                "Reservations",
                "",
                [],
                [new ReservationSlotCommand(
                    null,
                    "2035-05-01T10:00",
                    "2035-05-01T11:00",
                    1,
                    2)],
                WithdrawalLimitDays: 14));

        var updated = await service.SaveConfigurationAsync(
            "channel-1",
            eventId,
            new SaveReservationConfigurationCommand(
                configured.Revision,
                null,
                "Europe/Rome",
                1,
                "Reservations",
                "",
                [],
                [new ReservationSlotCommand(
                    configured.Slots[0].Id,
                    "2035-05-01T10:00",
                    "2035-05-01T11:00",
                    1)]));

        Assert.Equal(14, updated.WithdrawalLimitDays);
        Assert.Equal(2, updated.Slots[0].Overbooking);
    }

    [Fact]
    public async Task Overbooking_admits_additional_requests_and_projects_one_until_the_allowance_is_full()
    {
        var (service, eventId, _) = CreateService();
        var configured = await service.SaveConfigurationAsync(
            "channel-1",
            eventId,
            new SaveReservationConfigurationCommand(
                0,
                null,
                "Europe/Rome",
                1,
                "Reservations",
                "",
                [],
                [new ReservationSlotCommand(
                    null,
                    "2035-05-01T10:00",
                    "2035-05-01T11:00",
                    2,
                    2)]));
        var published = await service.SetPublishedAsync(
            "channel-1",
            eventId,
            configured.Revision,
            true);
        var initialRemaining = ReservationContractUtils.ToSlot(
            published, published.Slots[0], DateTime.UtcNow).Remaining;

        var first = await service.CreateRequestAsync(
            "channel-1", eventId, "account-1", CreateCommand(published.Slots[0].Id, "request-key-000001"));
        var firstRemaining = ReservationContractUtils.ToSlot(
            first.Event, first.Event.Slots[0], DateTime.UtcNow).Remaining;
        var second = await service.CreateRequestAsync(
            "channel-1", eventId, "account-2", CreateCommand(published.Slots[0].Id, "request-key-000002"));
        var secondRemaining = ReservationContractUtils.ToSlot(
            second.Event, second.Event.Slots[0], DateTime.UtcNow).Remaining;
        var third = await service.CreateRequestAsync(
            "channel-1", eventId, "account-3", CreateCommand(published.Slots[0].Id, "request-key-000003"));
        var thirdRemaining = ReservationContractUtils.ToSlot(
            third.Event, third.Event.Slots[0], DateTime.UtcNow).Remaining;

        Assert.Equal(2, initialRemaining);
        Assert.Equal(1, firstRemaining);
        Assert.Equal(1, secondRemaining);
        Assert.Equal(1, thirdRemaining);
        Assert.Contains(await service.GetPublishedEventsAsync("channel-1"), item => item.Id == published.Id);

        var fourth = await service.CreateRequestAsync(
            "channel-1", eventId, "account-4", CreateCommand(published.Slots[0].Id, "request-key-000004"));
        Assert.Equal(0, ReservationContractUtils.ToSlot(
            fourth.Event, fourth.Event.Slots[0], DateTime.UtcNow).Remaining);
        Assert.DoesNotContain(await service.GetPublishedEventsAsync("channel-1"), item => item.Id == published.Id);

        var full = await Assert.ThrowsAsync<ReservationEventException>(() =>
            service.CreateRequestAsync(
                "channel-1", eventId, "account-5", CreateCommand(published.Slots[0].Id, "request-key-000005")));
        Assert.Equal("slot_full", full.Code);
    }

    [Fact]
    public async Task Manual_attendees_are_accepted_idempotent_and_excluded_from_account_history()
    {
        var (service, eventId, _) = CreateService();
        var configured = await service.SaveConfigurationAsync(
            "channel-1",
            eventId,
            new SaveReservationConfigurationCommand(
                0,
                null,
                "Europe/Rome",
                1,
                "Reservations",
                "",
                [new OpenQuestion("attendee-name", "Attendee name", true, 0)],
                [new ReservationSlotCommand(
                    null,
                    "2035-05-01T10:00",
                    "2035-05-01T11:00",
                    1,
                    1)]));
        var command = new CreateReservationCommand(
            configured.Slots[0].Id,
            configured.FormVersion,
            [new OpenAnswer(configured.Questions[0].QuestionId, "Morgan")],
            "manual-request-key-001");

        var created = await service.CreateManualRequestAsync(
            "channel-1", eventId, "admin-1", command);
        var replay = await service.CreateManualRequestAsync(
            "channel-1", eventId, "admin-1", command);
        var second = await service.CreateManualRequestAsync(
            "channel-1",
            eventId,
            "admin-1",
            command with { IdempotencyKey = "manual-request-key-002" });
        var lifetimeCountAfterSecond = second.Event.LifetimeRequestCount;

        Assert.Equal(ReservationRequestStatus.Accepted, created.Request.Status);
        Assert.True(created.Request.IsManual);
        Assert.Equal("admin-1", created.Request.CreatedByAdminId);
        Assert.Equal("Morgan", Assert.IsType<OpenAnswer>(Assert.Single(created.Request.Answers)).TextResponse);
        Assert.True(replay.WasReplay);
        Assert.Equal(created.Request.Id, replay.Request.Id);
        Assert.Equal(2, lifetimeCountAfterSecond);
        Assert.Equal(created.Event.ConfigurationRevision, second.Event.ConfigurationRevision);
        Assert.Empty((await service.GetHistoryAsync("admin-1", null, 20)).Items);
        Assert.Null(await service.GetMineAsync("channel-1", eventId, "admin-1"));

        var full = await Assert.ThrowsAsync<ReservationEventException>(() =>
            service.CreateManualRequestAsync(
                "channel-1",
                eventId,
                "admin-1",
                command with { IdempotencyKey = "manual-request-key-003" }));
        Assert.Equal("slot_full", full.Code);
    }

    [Fact]
    public async Task Configuration_revision_ignores_attendance_changes_and_no_op_saves()
    {
        var (service, eventId, _) = CreateService();
        var configured = await service.SaveConfigurationAsync(
            "channel-1",
            eventId,
            new SaveReservationConfigurationCommand(
                0,
                null,
                "Europe/Rome",
                1,
                "Reservations",
                "",
                [],
                [new ReservationSlotCommand(null, "2035-05-01T10:00", "2035-05-01T11:00", 1)]));
        var published = await service.SetPublishedAsync(
            "channel-1",
            eventId,
            configured.Revision,
            true,
            configured.ConfigurationRevision);
        var request = await service.CreateRequestAsync(
            "channel-1",
            eventId,
            "account-1",
            CreateCommand(published.Slots[0].Id, "request-key-000001"));
        var accepted = await service.ModerateAsync(
            "channel-1",
            eventId,
            request.Request.Id,
            request.Event.Revision,
            ReservationRequestStatus.Accepted);
        var unchanged = await service.SaveConfigurationAsync(
            "channel-1",
            eventId,
            new SaveReservationConfigurationCommand(
                request.Event.Revision,
                null,
                "Europe/Rome",
                1,
                "Reservations",
                "",
                [],
                [new ReservationSlotCommand(
                    configured.Slots[0].Id,
                    "2035-05-01T10:00",
                    "2035-05-01T11:00",
                    1)],
                ExpectedConfigurationRevision: published.ConfigurationRevision));

        Assert.Equal(published.ConfigurationRevision, accepted.ConfigurationRevision);
        Assert.Equal(accepted.Revision, unchanged.Revision);
        Assert.Equal(published.ConfigurationRevision, unchanged.ConfigurationRevision);

        var changed = await service.SaveConfigurationAsync(
            "channel-1",
            eventId,
            new SaveReservationConfigurationCommand(
                unchanged.Revision,
                null,
                "Europe/Rome",
                1,
                "Reservations",
                "Changed",
                [],
                [new ReservationSlotCommand(
                    configured.Slots[0].Id,
                    "2035-05-01T10:00",
                    "2035-05-01T11:00",
                    1)],
                ExpectedConfigurationRevision: unchanged.ConfigurationRevision));

        Assert.Equal(unchanged.ConfigurationRevision + 1, changed.ConfigurationRevision);
        Assert.Equal(unchanged.FormVersion + 1, changed.FormVersion);
    }

    [Fact]
    public async Task Configuration_rejects_negative_withdrawal_limit()
    {
        var (service, eventId, _) = CreateService();

        var exception = await Assert.ThrowsAsync<ReservationEventException>(() =>
            service.SaveConfigurationAsync(
                "channel-1",
                eventId,
                new SaveReservationConfigurationCommand(
                    0, null, "Europe/Rome", 1, "Reservations", "", [], [],
                    WithdrawalLimitDays: -1)));

        Assert.Equal("invalid_withdrawal_limit", exception.Code);
    }

    [Fact]
    public async Task History_pages_are_account_filtered_ordered_and_bounded()
    {
        var scenario = new ReservationScenario();
        var repository = new ReservationEventMockRepository(scenario);
        var start = DateTime.UtcNow.AddDays(3);
        var first = Event("event-1", [
            Request("request-b", "account-a", "slot-b", start.AddDays(1)),
            Request("request-a", "account-a", "slot-a", start),
            Request("other-user", "account-b", "slot-c", start.AddDays(2))
        ]);
        var second = Event("event-2", [
            Request("request-c", "account-a", "slot-c", start.AddDays(2))
        ]);
        await repository.TryInsertAsync(first);
        await repository.TryInsertAsync(second);

        var page1 = await repository.GetHistoryPageAsync(
            "account-a", DateTime.UtcNow, null, null, 2);
        var page2 = await repository.GetHistoryPageAsync(
            "account-a", DateTime.UtcNow, page1[1].Slot.StartUtc, page1[1].Request.Id, 2);

        Assert.Equal(["request-a", "request-b"], page1.Select(item => item.Request.Id));
        Assert.Equal(["request-c"], page2.Select(item => item.Request.Id));
        Assert.All(page1, item =>
        {
            Assert.Single(item.Event.Requests);
            Assert.Equal("account-a", item.Event.Requests[0].AccountId);
            Assert.Single(item.Event.Slots);
        });
    }

    [Fact]
    public async Task Cleanup_removes_expired_request_data_but_keeps_lifetime_counts()
    {
        var scenario = new ReservationScenario();
        var repository = new ReservationEventMockRepository(scenario);
        var now = DateTime.UtcNow;
        var expiredRequest = Request("expired", "account-a", "slot-a", now.AddDays(-40)) with
        {
            RetainedUntilUtc = now.AddTicks(-1),
            Answers = []
        };
        var retainedRequest = Request("retained", "account-b", "slot-a", now.AddDays(3)) with
        {
            RetainedUntilUtc = now.AddDays(34)
        };
        var item = Event("event-1", [
            expiredRequest,
            retainedRequest
        ]) with
        {
            LifetimeRequestCount = 2,
            Slots = [new ReservationEventSlot
            {
                Id = "slot-a",
                StartUtc = now.AddDays(-40),
                EndUtc = now.AddDays(-39),
                Capacity = 2,
                LifetimeRequestCount = 2
            }]
        };
        await repository.TryInsertAsync(item);
        var service = new ReservationEventService(
            repository,
            calendarService: null!,
            formRepository: null!,
            new FixedTimeProvider(now));

        var removed = await service.CleanupExpiredAsync();
        var current = await repository.GetByCalendarEventIdAsync("channel-1", "event-1");

        Assert.Equal(1, removed);
        Assert.NotNull(current);
        Assert.Equal(2, current.LifetimeRequestCount);
        Assert.Equal(2, current.Slots.Single().LifetimeRequestCount);
        Assert.Equal(["retained"], current.Requests.Select(request => request.Id));
        Assert.DoesNotContain("account-a", current.ToJson());
    }

    [Fact]
    public async Task Mock_compare_and_swap_allows_only_one_writer_for_a_revision()
    {
        var scenario = new ReservationScenario();
        var repository = new ReservationEventMockRepository(scenario);
        var item = Event("event-1", []);
        await repository.TryInsertAsync(item);

        var result = await Task.WhenAll(
            repository.TryReplaceAsync(item with { Published = true }, 1),
            repository.TryReplaceAsync(item with { TimeZone = "Europe/London" }, 1));

        Assert.Single(result, written => written);
        Assert.Equal(2, (await repository.GetByCalendarEventIdAsync("channel-1", "event-1"))!.Revision);
    }

    [Fact]
    public async Task Published_discovery_does_not_skip_available_events_after_full_candidates()
    {
        var scenario = new ReservationScenario();
        var repository = new ReservationEventMockRepository(scenario);
        var now = DateTime.UtcNow;
        var start = now.AddDays(10);
        for (var index = 0; index < 100; index++)
        {
            var id = $"event-{index:D3}";
            var request = Request($"request-{index}", "account-a", "slot-a", start);
            await repository.TryInsertAsync(Event(id, [request]) with
            {
                Published = true,
                Slots = [new ReservationEventSlot
                {
                    Id = "slot-a",
                    StartUtc = start,
                    EndUtc = start.AddHours(1),
                    Capacity = 1,
                    LifetimeRequestCount = 1
                }]
            });
        }

        var available = Event("event-100", []) with
        {
            Published = true,
            Slots = [new ReservationEventSlot
            {
                Id = "slot-available",
                StartUtc = start.AddDays(1),
                EndUtc = start.AddDays(1).AddHours(1),
                Capacity = 1
            }]
        };
        await repository.TryInsertAsync(available);
        scenario.Add(DbCollections.CalendarEvents, new CalendarEvent(
            "Available event",
            "Description",
            start,
            start.AddHours(1),
            []) { Id = available.CalendarEventId, ChannelId = "channel-1" });

        var events = await repository.GetAvailablePublishedEventsAsync("channel-1", now, 20);

        Assert.Single(events);
        Assert.Equal("event-100", events[0].CalendarEventId);
        Assert.Equal("Available event", events[0].SourceTitleSnapshot);
    }

    [Fact]
    public async Task Creation_replays_idempotently_and_rejects_full_slots()
    {
        var (service, eventId, _) = CreateService();
        var configured = await ConfigureAndPublishAsync(service, eventId, capacity: 1, slotCount: 1);
        var slotId = configured.Slots[0].Id;
        var command = CreateCommand(slotId, "request-key-000001");

        var created = await service.CreateRequestAsync("channel-1", eventId, "account-a", command);
        var replay = await service.CreateRequestAsync("channel-1", eventId, "account-a", command);

        Assert.False(created.WasReplay);
        Assert.True(replay.WasReplay);
        Assert.Equal(created.Request.Id, replay.Request.Id);
        var exception = await Assert.ThrowsAsync<ReservationEventException>(() =>
            service.CreateRequestAsync(
                "channel-1",
                eventId,
                "account-b",
                CreateCommand(slotId, "request-key-000002")));
        Assert.Equal("slot_full", exception.Code);
    }

    [Fact]
    public async Task Account_limit_applies_across_slots()
    {
        var (service, eventId, _) = CreateService();
        var configured = await ConfigureAndPublishAsync(service, eventId, capacity: 2, slotCount: 2);
        await service.CreateRequestAsync(
            "channel-1",
            eventId,
            "account-a",
            CreateCommand(configured.Slots[0].Id, "request-key-000001"));

        var exception = await Assert.ThrowsAsync<ReservationEventException>(() =>
            service.CreateRequestAsync(
                "channel-1",
                eventId,
                "account-a",
                CreateCommand(configured.Slots[1].Id, "request-key-000002")));

        Assert.Equal("account_limit", exception.Code);
    }

    [Fact]
    public async Task Configuration_rejects_dst_gaps_and_keeps_slot_instants_immutable()
    {
        var (service, eventId, _) = CreateService();
        var invalidTime = new SaveReservationConfigurationCommand(
            Revision: 0,
            SourceFormId: null,
            TimeZone: "Europe/Rome",
            MaxActiveRequestsPerAccount: 1,
            FormTitle: "Reservations",
            FormDescription: string.Empty,
            Questions: [],
            Slots:
            [
                new ReservationSlotCommand(null, "2035-03-25T02:30", "2035-03-25T03:30", 1)
            ]);

        var invalidTimeException = await Assert.ThrowsAsync<ReservationEventException>(() =>
            service.SaveConfigurationAsync("channel-1", eventId, invalidTime));
        Assert.Equal("invalid_local_time", invalidTimeException.Code);

        var configured = await ConfigureAndPublishAsync(service, eventId, capacity: 1, slotCount: 1);
        var changedSlotTime = new SaveReservationConfigurationCommand(
            Revision: configured.Revision,
            SourceFormId: null,
            TimeZone: "Europe/Rome",
            MaxActiveRequestsPerAccount: 1,
            FormTitle: "Reservations",
            FormDescription: string.Empty,
            Questions: [],
            Slots:
            [
                new ReservationSlotCommand(configured.Slots[0].Id, "2035-05-01T11:00", "2035-05-01T12:00", 1)
            ]);

        var slotException = await Assert.ThrowsAsync<ReservationEventException>(() =>
            service.SaveConfigurationAsync("channel-1", eventId, changedSlotTime));
        Assert.Equal("slot_time_immutable", slotException.Code);
    }

    [Fact]
    public async Task Expired_slots_with_history_do_not_block_future_slot_configuration_or_republication()
    {
        var now = new DateTime(2035, 4, 1, 0, 0, 0, DateTimeKind.Utc);
        var clock = new FixedTimeProvider(now);
        var (service, eventId, _) = CreateService(clock);
        var configured = await ConfigureAndPublishAsync(service, eventId, capacity: 1, slotCount: 1);
        var originalSlot = Assert.Single(configured.Slots);
        var created = await service.CreateRequestAsync(
            "channel-1",
            eventId,
            "account-a",
            CreateCommand(originalSlot.Id, "request-key-000001"));

        clock.SetUtcNow(new DateTime(2035, 5, 2, 0, 0, 0, DateTimeKind.Utc));
        var withFutureSlot = await service.SaveConfigurationAsync(
            "channel-1",
            eventId,
            new SaveReservationConfigurationCommand(
                Revision: created.Event.Revision,
                SourceFormId: null,
                TimeZone: "Europe/Rome",
                MaxActiveRequestsPerAccount: 1,
                FormTitle: "Reservations",
                FormDescription: string.Empty,
                Questions: [],
                Slots:
                [
                    new ReservationSlotCommand(
                        originalSlot.Id,
                        "2035-05-01T10:00",
                        "2035-05-01T11:00",
                        1),
                    new ReservationSlotCommand(
                        null,
                        "2035-05-03T10:00",
                        "2035-05-03T11:00",
                        1)
                ]));

        Assert.Equal(2, withFutureSlot.Slots.Length);
        Assert.Contains(withFutureSlot.Slots, slot => slot.Id == originalSlot.Id);
        Assert.Contains(withFutureSlot.Requests, request => request.Id == created.Request.Id);

        var unpublished = await service.SetPublishedAsync(
            "channel-1",
            eventId,
            withFutureSlot.Revision,
            published: false);
        var republished = await service.SetPublishedAsync(
            "channel-1",
            eventId,
            unpublished.Revision,
            published: true);

        Assert.True(republished.Published);
        Assert.Contains(republished.Slots, slot => slot.StartUtc <= clock.GetUtcNow().UtcDateTime);
        Assert.Contains(republished.Slots, slot => slot.StartUtc > clock.GetUtcNow().UtcDateTime);
        Assert.Contains(republished.Requests, request => request.Id == created.Request.Id);
    }

    private static ReservationEvent Event(string calendarEventId, ReservationEventRequest[] requests) => new()
    {
        Id = ObjectId.GenerateNewId().ToString(),
        ChannelId = "channel-1",
        CalendarEventId = calendarEventId,
        SourceTitleSnapshot = calendarEventId,
        Revision = 1,
        Requests = requests,
        Slots = requests
            .Select(request => new ReservationEventSlot
            {
                Id = request.SlotId,
                StartUtc = request.SlotStartUtc,
                EndUtc = request.SlotEndUtc,
                Capacity = 5,
                LifetimeRequestCount = 1
            })
            .DistinctBy(slot => slot.Id)
            .ToArray(),
        LifetimeRequestCount = requests.Length
    };

    private static ReservationEventRequest Request(
        string id,
        string accountId,
        string slotId,
        DateTime startUtc) => new()
    {
        Id = id,
        AccountId = accountId,
        SlotId = slotId,
        SlotStartUtc = startUtc,
        SlotEndUtc = startUtc.AddHours(1),
        Status = ReservationRequestStatus.Pending,
        CreatedAtUtc = startUtc.AddDays(-1),
        UpdatedAtUtc = startUtc.AddDays(-1),
        RetainedUntilUtc = startUtc.AddMonths(1)
    };

    private static (ReservationEventService Service, string EventId, DateTime Now) CreateService(
        FixedTimeProvider? timeProvider = null,
        ICustomFormRepository? formRepository = null)
    {
        var now = new DateTime(2035, 4, 1, 0, 0, 0, DateTimeKind.Utc);
        var eventId = "calendar-event-1";
        var scenario = new ReservationScenario();
        scenario.Add(DbCollections.CalendarEvents, new CalendarEvent(
            "Event",
            "Description",
            now.AddDays(10),
            now.AddDays(10).AddHours(1),
            []) { Id = eventId, ChannelId = "channel-1" });
        var repository = new ReservationEventMockRepository(scenario);
        var calendarService = new CalendarServiceFake(scenario);
        return (
            new ReservationEventService(
                repository,
                calendarService,
                formRepository: formRepository!,
                timeProvider ?? new FixedTimeProvider(now)),
            eventId,
            now);
    }

    private static async Task<ReservationEvent> ConfigureAndPublishAsync(
        ReservationEventService service,
        string eventId,
        int capacity,
        int slotCount,
        int withdrawalLimitDays = 0)
    {
        var slots = Enumerable.Range(0, slotCount)
            .Select(index => new ReservationSlotCommand(
                null,
                $"2035-05-01T{10 + index:00}:00",
                $"2035-05-01T{11 + index:00}:00",
                capacity))
            .ToArray();
        var configured = await service.SaveConfigurationAsync(
            "channel-1",
            eventId,
            new SaveReservationConfigurationCommand(
                Revision: 0,
                SourceFormId: null,
                TimeZone: "Europe/Rome",
                MaxActiveRequestsPerAccount: 1,
                FormTitle: "Reservations",
                FormDescription: string.Empty,
                Questions: [],
                Slots: slots,
                WithdrawalLimitDays: withdrawalLimitDays));
        return await service.SetPublishedAsync(
            "channel-1",
            eventId,
            configured.Revision,
            published: true);
    }

    private static CreateReservationCommand CreateCommand(string slotId, string idempotencyKey) =>
        new(slotId, 1, [], idempotencyKey);

    private sealed class FixedTimeProvider(DateTime nowUtc) : TimeProvider
    {
        private DateTime currentUtc = nowUtc;

        public void SetUtcNow(DateTime value) =>
            currentUtc = DateTime.SpecifyKind(value, DateTimeKind.Utc);

        public override DateTimeOffset GetUtcNow() => new(currentUtc, TimeSpan.Zero);
    }

    private sealed class CalendarServiceFake(IMockScenario scenario) : ICalendarService
    {
        public Task<IList<CalendarEvent>> ListAsync(string? channelId = null) =>
            Task.FromException<IList<CalendarEvent>>(new NotSupportedException());

        public Task<IList<CalendarEvent>> GetRecentAsync(DateTime fromInclusive, int limit) =>
            Task.FromException<IList<CalendarEvent>>(new NotSupportedException());

        public Task<CalendarEvent?> GetByTitleAsync(string title, string? channelId = null) =>
            Task.FromException<CalendarEvent?>(new NotSupportedException());

        public Task<CalendarEvent?> GetAsync(string id, string? channelId = null) =>
            Task.FromResult(scenario.Read<CalendarEvent>(DbCollections.CalendarEvents).FirstOrDefault(item =>
                item.Id == id && (channelId is null || item.ChannelId == channelId)));

        public Task<CalendarEvent> CreateAsync(CalendarEvent entity, string channelId) =>
            Task.FromException<CalendarEvent>(new NotSupportedException());

        public Task<CalendarEvent?> UpdateAsync(
            string id,
            CalendarEvent entity,
            string channelId,
            long? expectedRevision = null) =>
            Task.FromException<CalendarEvent?>(new NotSupportedException());

        public Task<bool> DeleteAsync(string id, string channelId, long? expectedRevision = null) =>
            Task.FromException<bool>(new NotSupportedException());
    }

    private sealed class ReservationScenario : IMockScenario
    {
        private readonly List<ReservationEvent> events = [];
        private readonly List<CalendarEvent> calendarEvents = [];

        public void Reset()
        {
            events.Clear();
            calendarEvents.Clear();
        }

        public IList<T> Read<T>(string collectionName) where T : BaseEntity =>
            collectionName == DbCollections.ReservationEvents
                ? events.Cast<T>().ToList()
                : collectionName == DbCollections.CalendarEvents
                    ? calendarEvents.Cast<T>().ToList()
                    : [];

        public T Add<T>(string collectionName, T item) where T : BaseEntity
        {
            if (collectionName == DbCollections.ReservationEvents)
                events.Add((ReservationEvent)(BaseEntity)item);
            else if (collectionName == DbCollections.CalendarEvents)
                calendarEvents.Add((CalendarEvent)(BaseEntity)item);
            return item;
        }

        public void Replace<T>(string collectionName, T item) where T : BaseEntity
        {
            if (collectionName == DbCollections.ReservationEvents)
            {
                var reservation = (ReservationEvent)(BaseEntity)item;
                var index = events.FindIndex(existing => existing.Id == reservation.Id);
                if (index >= 0)
                    events[index] = reservation;
            }
        }

        public void Delete<T>(string collectionName, string id) where T : BaseEntity =>
            events.RemoveAll(item => item.Id == id);
    }
}
