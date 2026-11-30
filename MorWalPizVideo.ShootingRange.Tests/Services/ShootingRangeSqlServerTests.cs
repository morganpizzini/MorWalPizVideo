using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Data.SqlClient;
using MorWalPizVideo.ShootingRange.Contracts;
using MorWalPizVideo.ShootingRange.Models;
using MorWalPizVideo.ShootingRange.Repositories;
using MorWalPizVideo.ShootingRange.Security;
using MorWalPizVideo.ShootingRange.Services;

namespace MorWalPizVideo.ShootingRange.Tests.Services;

[Trait("Category", "TestGroup:ShootingRange")]
public sealed class ShootingRangeSqlServerTests
{
    [SqlServerFact]
    public async Task Concurrent_bookings_only_consume_the_final_card_entrance_once()
    {
        await using var fixture = await Fixture.CreateAsync();
        var user = (await fixture.First.Users.GetAsync(fixture.UserId))!;
        await fixture.First.Users.ReplaceAsync(user with { IsAdmin = true });
        var service = new ShootingRangeService(fixture.First);
        await service.SaveCardSizesAsync(fixture.UserId, [1], default);
        await service.AssignCardAsync(fixture.UserId, fixture.UserId, 1, false, default);
        await Task.WhenAll(
            Task.Run(() => new ShootingRangeService(fixture.First).CreateBookingAsync(
                fixture.UserId, new(fixture.BayId, fixture.Date, "morning", ""), default)),
            Task.Run(() => new ShootingRangeService(fixture.Second).CreateBookingAsync(
                fixture.UserId, new(fixture.BayId, fixture.Date, "afternoon", ""), default)));

        var profile = await service.GetCardProfileAsync(fixture.UserId, default);
        profile.Cards.Single().Remaining.Should().Be(0);
        (await fixture.First.CardUsages.GetAllAsync()).Should().ContainSingle();
        var bookings = await service.GetAdminBookingsAsync(fixture.UserId, default);
        bookings.Should().ContainSingle(booking => booking.CardCoverage == "card-unpaid");
        bookings.Should().ContainSingle(booking => booking.CardCoverage == "uncovered");
    }

    [SqlServerFact]
    public async Task Concurrent_card_request_approvals_issue_only_one_card()
    {
        await using var fixture = await Fixture.CreateAsync();
        var user = (await fixture.First.Users.GetAsync(fixture.UserId))!;
        await fixture.First.Users.ReplaceAsync(user with { IsAdmin = true });
        var service = new ShootingRangeService(fixture.First);
        await service.SaveCardSizesAsync(fixture.UserId, [5], default);
        await service.RequestCardAsync(fixture.SecondUserId, 5, default);
        var request = (await service.GetPendingCardRequestsAsync(fixture.UserId, default)).Single();

        async Task<bool> TryApprove(SqlServerShootingRangeRepositorySet repositories)
        {
            try
            {
                await new ShootingRangeService(repositories).DecideCardRequestAsync(
                    fixture.UserId, request.Id, true, false, default);
                return true;
            }
            catch (InvalidOperationException error) when (error.Message == "This card request has already been decided.")
            {
                return false;
            }
        }

        var results = await Task.WhenAll(
            Task.Run(() => TryApprove(fixture.First)),
            Task.Run(() => TryApprove(fixture.Second)));
        results.Count(success => success).Should().Be(1);
        var cards = await fixture.Second.Cards.GetAllAsync();
        cards.Should().ContainSingle().Which.RequestId.Should().Be(request.Id);
        (await fixture.Second.CardRequests.GetAsync(request.Id))!.Status.Should().Be(ShootingRangeCardRequestStatus.Approved);
    }

    [SqlServerFact]
    public async Task Failed_guarded_booking_rolls_back_booking_and_card_usage()
    {
        await using var fixture = await Fixture.CreateAsync();
        var user = (await fixture.First.Users.GetAsync(fixture.UserId))!;
        await fixture.First.Users.ReplaceAsync(user with { IsAdmin = true });
        var service = new ShootingRangeService(fixture.First);
        await service.SaveCardSizesAsync(fixture.UserId, [1], default);
        await service.AssignCardAsync(fixture.UserId, fixture.UserId, 1, false, default);

        var action = () => fixture.First.ExecuteGuardedAsync<bool>(async () =>
        {
            await service.CreateBookingAsync(fixture.UserId,
                new(fixture.BayId, fixture.Date, "morning", ""), default);
            (await fixture.First.CardUsages.GetAllAsync()).Should().ContainSingle();
            throw new ArgumentException("card rollback probe");
        });

        await action.Should().ThrowAsync<ArgumentException>().WithMessage("card rollback probe");
        (await fixture.Second.Bookings.GetAllAsync()).Should().BeEmpty();
        (await fixture.Second.CardUsages.GetAllAsync()).Should().BeEmpty();
        (await new ShootingRangeService(fixture.Second).GetCardProfileAsync(fixture.UserId, default))
            .Cards.Single().Remaining.Should().Be(1);
    }

    [SqlServerFact]
    public async Task No_show_cancellation_returns_card_entrance_atomically()
    {
        await using var fixture = await Fixture.CreateAsync();
        var user = (await fixture.First.Users.GetAsync(fixture.UserId))!;
        await fixture.First.Users.ReplaceAsync(user with { IsAdmin = true });
        var service = new ShootingRangeService(fixture.First);
        await service.SaveCardSizesAsync(fixture.UserId, [1], default);
        await service.AssignCardAsync(fixture.UserId, fixture.UserId, 1, false, default);
        var policy = await service.GetBookingPolicyAsync(fixture.UserId, default);
        policy = await service.SaveBookingPolicyAsync(fixture.UserId, new(policy.Revision, 1, []), default);
        var booking = await service.CreateBookingAsync(fixture.UserId,
            new(fixture.BayId, fixture.Date, "morning", ""), default);
        await service.DecideBookingAsync(fixture.UserId, booking.Id, true, default);
        var cancellation = new AdminBookingCancellationRequest(policy.Revision, true, false, false, null, false);

        var missingChoice = () => service.CancelBookingAsAdminAsync(
            fixture.UserId, booking.Id, cancellation with { CountCardEntrance = null }, default);
        await missingChoice.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Choose whether to count the card entrance.");

        var failing = () => fixture.First.ExecuteGuardedAsync<bool>(async () =>
        {
            await service.CancelBookingAsAdminAsync(fixture.UserId, booking.Id, cancellation, default);
            (await fixture.First.CardUsages.GetAllAsync()).Should().BeEmpty();
            throw new ArgumentException("return rollback probe");
        });
        await failing.Should().ThrowAsync<ArgumentException>().WithMessage("return rollback probe");
        (await fixture.Second.CardUsages.GetAllAsync()).Should().ContainSingle();
        (await fixture.Second.Bookings.GetAsync(booking.Id))!.Status.Should().Be(ShootingRangeBookingStatus.Approved);

        await service.CancelBookingAsAdminAsync(fixture.UserId, booking.Id, cancellation, default);
        (await fixture.Second.CardUsages.GetAllAsync()).Should().BeEmpty();
        var persisted = (await fixture.Second.Bookings.GetAsync(booking.Id))!;
        persisted.Status.Should().Be(ShootingRangeBookingStatus.Cancelled);
        persisted.IsNoShow.Should().BeTrue();
        persisted.CardEntranceReturned.Should().BeTrue();
        (await new ShootingRangeService(fixture.Second).GetCardProfileAsync(fixture.UserId, default))
            .Cards.Single().Remaining.Should().Be(1);
        var repeat = () => service.CancelBookingAsAdminAsync(fixture.UserId, booking.Id, cancellation, default);
        await repeat.Should().ThrowAsync<InvalidOperationException>();
    }

    [SqlServerFact]
    public async Task Punch_card_schema_can_be_downgraded_before_card_writes_and_reapplied()
    {
        await using var fixture = await Fixture.CreateAsync();
        const string previousMigration = "20261123110721_AddShootingRangeAttendanceAndPolicy";
        const string cardMigration = "20261127230213_AddShootingRangePunchCards";
        var migrator = fixture.FirstContext.GetService<IMigrator>();

        await migrator.MigrateAsync(previousMigration);
        (await fixture.FirstContext.Database.GetAppliedMigrationsAsync()).Should().NotContain(cardMigration);
        await migrator.MigrateAsync();
        (await fixture.FirstContext.Database.GetAppliedMigrationsAsync()).Should().Contain(cardMigration);
        (await fixture.Second.Cards.GetAllAsync()).Should().BeEmpty();
        (await fixture.Second.Users.GetAsync(fixture.UserId)).Should().NotBeNull();
    }

    [SqlServerFact]
    public async Task Database_unique_username_constraint_rejects_duplicate_values()
    {
        await using var fixture = await Fixture.CreateAsync();
        await fixture.First.Users.InsertAsync(new() { Id = "second-user", Username = "another", NormalizedUsername = "test-only" });

        var duplicate = async () =>
        {
            fixture.FirstContext.Users.Add(new()
            {
                Id = "database-duplicate",
                TenantId = fixture.FirstContext.CurrentTenantId!,
                Username = "third",
                NormalizedUsername = "test-only"
            });
            await fixture.FirstContext.SaveChangesAsync();
        };
        (await duplicate.Should().ThrowAsync<DbUpdateException>()).Which
            .GetBaseException().Should().BeOfType<SqlException>()
            .Which.Number.Should().BeOneOf(2601, 2627);
    }

    [SqlServerFact]
    public async Task Same_normalized_username_is_allowed_in_different_tenants()
    {
        await using var fixture = await Fixture.CreateAsync();
        const string secondTenantId = "second-sql-tenant";
        await fixture.First.Tenants.InsertAsync(new()
        {
            Id = secondTenantId,
            Slug = "second-sql-tenant",
            Name = "Second SQL tenant",
            ClientOrigin = "https://second-sql-tenant.example"
        });

        using (fixture.First.TenantContext.BeginScope(secondTenantId))
            await fixture.First.Users.InsertAsync(new() { Id = "second-user", Username = "test-only" });

        (await fixture.First.Users.FindByUsernameAsync("TEST-ONLY"))!.Id.Should().Be(fixture.UserId);
        using (fixture.First.TenantContext.BeginScope(secondTenantId))
            (await fixture.First.Users.FindByUsernameAsync("TEST-ONLY"))!.Id.Should().Be("second-user");
    }

    [SqlServerFact]
    public async Task Independent_writers_contend_on_guard_and_other_slots_remain_available()
    {
        await using var fixture = await Fixture.CreateAsync();
        async Task<bool> TryBook(SqlServerShootingRangeRepositorySet repositories, string period)
        {
            try
            {
                await new ShootingRangeService(repositories).CreateBookingAsync(fixture.UserId,
                    new(fixture.BayId, fixture.Date, period, ""), default);
                return true;
            }
            catch (InvalidOperationException) { return false; }
        }

        var results = await Task.WhenAll(
            Task.Run(() => TryBook(fixture.First, "morning")),
            Task.Run(() => TryBook(fixture.Second, "MORNING")));
        results.Count(success => success).Should().Be(1);
        (await fixture.First.Bookings.GetAllAsync()).Should().HaveCount(1);

        await new ShootingRangeService(fixture.Second).CreateBookingAsync(fixture.UserId,
            new(fixture.BayId, fixture.Date, "afternoon", ""), default);
        var otherBay = await fixture.Second.Bays.InsertAsync(new() { Id = ShootingRangeIds.NewId(), Code = "02" });
        await new ShootingRangeService(fixture.First).CreateBookingAsync(fixture.UserId,
            new(otherBay.Id, fixture.Date, "morning", ""), default);
    }

    [SqlServerFact]
    public async Task Concurrent_accepted_friends_can_join_one_exact_slot_without_a_numeric_cap()
    {
        await using var fixture = await Fixture.CreateAsync();
        var service = new ShootingRangeService(fixture.First);
        await service.CreateBookingAsync(fixture.UserId, new(fixture.BayId, fixture.Date, "morning", "anchor"), default);
        await AcceptFriendRequestAsync(service, fixture.SecondUserId, fixture.UserId, "test-only");
        await AcceptFriendRequestAsync(service, fixture.ThirdUserId, fixture.UserId, "test-only");

        async Task<bool> TryJoin(SqlServerShootingRangeRepositorySet repositories, string userId)
        {
            try
            {
                await new ShootingRangeService(repositories).CreateBookingAsync(
                    userId, new(fixture.BayId, fixture.Date, "morning", ""), default);
                return true;
            }
            catch (InvalidOperationException) { return false; }
        }

        var results = await Task.WhenAll(
            Task.Run(() => TryJoin(fixture.First, fixture.SecondUserId)),
            Task.Run(() => TryJoin(fixture.Second, fixture.ThirdUserId)));
        results.Count(success => success).Should().Be(2);
        (await fixture.First.Bookings.GetAllAsync())
            .Count(booking => booking.Status is ShootingRangeBookingStatus.Pending or ShootingRangeBookingStatus.Approved)
            .Should().Be(3);
    }

    [SqlServerFact]
    public async Task Guarded_failure_rolls_back_multiple_repository_mutations()
    {
        await using var fixture = await Fixture.CreateAsync();
        var booking = await new ShootingRangeService(fixture.First).CreateBookingAsync(fixture.UserId,
            new(fixture.BayId, fixture.Date, "morning", ""), default);
        var action = () => fixture.First.ExecuteGuardedAsync<bool>(async () =>
        {
            var current = await fixture.First.Bookings.GetAsync(booking.Id);
            await fixture.First.Bookings.ReplaceAsync(current! with { Status = ShootingRangeBookingStatus.Cancelled });
            var bay = await fixture.First.Bays.GetAsync(fixture.BayId);
            await fixture.First.Bays.ReplaceAsync(bay! with { Status = ShootingRangeBayStatus.Maintenance });
            throw new ArgumentException("rollback probe");
        });

        await action.Should().ThrowAsync<ArgumentException>();
        (await fixture.Second.Bookings.GetAsync(booking.Id)).Should().Be(booking);
        (await fixture.Second.Bays.GetAsync(fixture.BayId))!.Status.Should().Be(ShootingRangeBayStatus.Available);
    }

    [SqlServerFact]
    public async Task Historical_period_is_not_reinterpreted_after_schedule_change()
    {
        await using var fixture = await Fixture.CreateAsync();
        var historical = await new ShootingRangeService(fixture.First).CreateBookingAsync(fixture.UserId,
            new(fixture.BayId, fixture.Date, "morning", ""), default);
        await fixture.Second.Configs.ReplaceAsync(new() { Id = "default", SessionMode = ShootingRangeSessionMode.Hourly });

        var create = () => new ShootingRangeService(fixture.Second).CreateBookingAsync(fixture.UserId,
            new(fixture.BayId, fixture.Date, "10:00", ""), default);
        await create.Should().ThrowAsync<InvalidOperationException>();
        (await fixture.First.Bookings.GetAsync(historical.Id)).Should().Be(historical);
    }

    [SqlServerFact]
    public async Task Independent_reactivations_have_one_winner()
    {
        await using var fixture = await Fixture.CreateAsync();
        var (start, end) = ShootingRangeService.ResolvePeriod(new(), fixture.Date, "morning");
        var first = await fixture.First.Bookings.InsertAsync(new()
        {
            Id = ShootingRangeIds.NewId(), UserId = fixture.UserId, BayId = fixture.BayId, LocalDate = fixture.Date,
            PeriodKey = "morning", StartUtc = start, EndUtc = end, Status = ShootingRangeBookingStatus.Rejected
        });
        var second = await fixture.Second.Bookings.InsertAsync(first with
        {
            Id = ShootingRangeIds.NewId(), PeriodKey = "MORNING", Status = ShootingRangeBookingStatus.Cancelled
        });

        async Task<bool> TryActivate(SqlServerShootingRangeRepositorySet repositories, ShootingRangeBooking booking)
        {
            try
            {
                await repositories.Bookings.ReplaceAsync(booking with { Status = ShootingRangeBookingStatus.Approved });
                return true;
            }
            catch (InvalidOperationException) { return false; }
        }

        var results = await Task.WhenAll(
            Task.Run(() => TryActivate(fixture.First, first)),
            Task.Run(() => TryActivate(fixture.Second, second)));
        results.Count(success => success).Should().Be(1);
        (await fixture.First.Bookings.GetAllAsync()).Count(booking =>
            booking.Status is ShootingRangeBookingStatus.Pending or ShootingRangeBookingStatus.Approved).Should().Be(1);
    }

    [SqlServerFact]
    public async Task Approval_and_rejection_preserve_interval_and_capacity()
    {
        await using var fixture = await Fixture.CreateAsync();
        var booking = await new ShootingRangeService(fixture.First).CreateBookingAsync(fixture.UserId,
            new(fixture.BayId, fixture.Date, "morning", ""), default);
        await Task.WhenAll(
            Task.Run(() => fixture.First.Bookings.ReplaceAsync(booking with { Status = ShootingRangeBookingStatus.Approved })),
            Task.Run(() => fixture.Second.Bookings.ReplaceAsync(booking with { Status = ShootingRangeBookingStatus.Rejected })));

        var current = (await fixture.First.Bookings.GetAsync(booking.Id))!;
        current.StartUtc.Should().Be(booking.StartUtc);
        current.EndUtc.Should().Be(booking.EndUtc);
        current.StartUtc.Kind.Should().Be(DateTimeKind.Utc);
        current.EndUtc.Kind.Should().Be(DateTimeKind.Utc);
        current.Status.Should().BeOneOf(ShootingRangeBookingStatus.Approved, ShootingRangeBookingStatus.Rejected);
        var create = () => new ShootingRangeService(fixture.Second).CreateBookingAsync(fixture.UserId,
            new(fixture.BayId, fixture.Date, "MORNING", ""), default);
        if (current.Status == ShootingRangeBookingStatus.Approved)
            await create.Should().ThrowAsync<InvalidOperationException>();
        else
            await create();
        (await fixture.First.Bookings.GetAllAsync()).Count(item =>
            item.Status is ShootingRangeBookingStatus.Pending or ShootingRangeBookingStatus.Approved).Should().Be(1);
    }

    [SqlServerFact]
    public async Task Concurrent_thread_reply_and_status_updates_preserve_both_changes()
    {
        await using var fixture = await Fixture.CreateAsync();
        const string adminId = "message-admin";
        await fixture.First.Users.InsertAsync(new()
        {
            Id = adminId,
            Username = adminId,
            Status = ShootingRangeAccountStatus.Approved,
            IsAdmin = true
        });
        var thread = await fixture.First.Threads.InsertAsync(new()
        {
            Id = "message-thread",
            UserId = fixture.UserId,
            Subject = "Question",
            Messages = [new(fixture.UserId, false, "Original", DateTime.UtcNow)]
        });

        await Task.WhenAll(
            new ShootingRangeService(fixture.First).ReplyToThreadAsync(adminId, thread.Id, "Reply", default),
            new ShootingRangeService(fixture.Second).DecideThreadStatusAsync(
                adminId, thread.Id, ShootingRangeThreadStatus.Completed, default));

        var persisted = (await fixture.First.Threads.GetAsync(thread.Id))!;
        persisted.Status.Should().Be(ShootingRangeThreadStatus.Completed);
        persisted.Messages.Select(message => message.Text).Should().Contain("Original").And.Contain("Reply");
    }

    private static async Task AcceptFriendRequestAsync(
        ShootingRangeService service,
        string requesterId,
        string recipientId,
        string recipientUsername)
    {
        await service.RequestFriendAsync(requesterId, recipientUsername, default);
        var request = (await service.GetFriendRequestsAsync(recipientId, default)).Incoming.Single();
        await service.RespondToFriendRequestAsync(recipientId, request.Id, true, default);
    }

    private sealed class SqlServerFactAttribute : FactAttribute
    {
        public SqlServerFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SHOOTING_RANGE_TEST_SQL_HOST")))
                Skip = "Requires an explicitly configured disposable SQL Server test instance.";
        }

    }

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly string adminConnectionString;
        private readonly string databaseName;
        private readonly string databaseConnectionString;
        private readonly ShootingRangeTenantContext tenantContext = new("sql-test-tenant");

        public ShootingRangeDbContext FirstContext { get; }
        private ShootingRangeDbContext SecondContext { get; }
        public SqlServerShootingRangeRepositorySet First { get; }
        public SqlServerShootingRangeRepositorySet Second { get; }
        public string UserId { get; } = ShootingRangeIds.NewId();
        public string SecondUserId { get; } = ShootingRangeIds.NewId();
        public string ThirdUserId { get; } = ShootingRangeIds.NewId();
        public string BayId { get; } = ShootingRangeIds.NewId();
        public DateOnly Date { get; }

        private Fixture(string adminConnectionString, string databaseName, string databaseConnectionString)
        {
            this.adminConnectionString = adminConnectionString;
            this.databaseName = databaseName;
            this.databaseConnectionString = databaseConnectionString;
            var options = new DbContextOptionsBuilder<ShootingRangeDbContext>()
                .UseSqlServer(databaseConnectionString)
                .Options;
            FirstContext = new(options, tenantContext);
            SecondContext = new(options, tenantContext);
            First = new(FirstContext);
            Second = new(SecondContext);
            var date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(14));
            while (date.DayOfWeek != DayOfWeek.Saturday) date = date.AddDays(1);
            Date = date;
        }

        public static async Task<Fixture> CreateAsync()
        {
            var adminHost = Environment.GetEnvironmentVariable("SHOOTING_RANGE_TEST_SQL_HOST")
                ?? throw new InvalidOperationException("SQL Server test instance must be explicitly configured.");
            var adminBuilder = new SqlConnectionStringBuilder
            {
                DataSource = $"{adminHost},{(int.TryParse(Environment.GetEnvironmentVariable("SHOOTING_RANGE_TEST_SQL_PORT"), out var port) ? port : 1433)}",
                InitialCatalog = Environment.GetEnvironmentVariable("SHOOTING_RANGE_TEST_SQL_DATABASE") ?? "master",
                UserID = Environment.GetEnvironmentVariable("SHOOTING_RANGE_TEST_SQL_USERNAME") ?? "sa",
                Password = Environment.GetEnvironmentVariable("SHOOTING_RANGE_TEST_SQL_PASSWORD"),
                Encrypt = SqlConnectionEncryptOption.Mandatory,
                TrustServerCertificate = true,
                Pooling = false
            };
            var databaseName = $"shooting_range_test_{Guid.NewGuid():N}";
            await using (var connection = new SqlConnection(adminBuilder.ConnectionString))
            {
                await connection.OpenAsync();
                await using var command = new SqlCommand($"CREATE DATABASE [{databaseName}]", connection);
                await command.ExecuteNonQueryAsync();
            }

            var databaseBuilder = new SqlConnectionStringBuilder(adminBuilder.ConnectionString)
            {
                InitialCatalog = databaseName,
                Pooling = false
            };
            var fixture = new Fixture(adminBuilder.ConnectionString, databaseName, databaseBuilder.ConnectionString);
            await fixture.FirstContext.Database.MigrateAsync();
            await fixture.First.Tenants.InsertAsync(new()
            {
                Id = "sql-test-tenant",
                Slug = "sql-test-tenant",
                Name = "SQL test tenant",
                ClientOrigin = "https://sql-test-tenant.example"
            });
            (await fixture.First.Configs.GetAllAsync()).Should().BeEmpty();
            await fixture.First.Configs.ReplaceAsync(new() { Id = "default" });
            await fixture.First.Users.InsertAsync(new() { Id = fixture.UserId, Username = "test-only", Status = ShootingRangeAccountStatus.Approved });
            await fixture.First.Users.InsertAsync(new() { Id = fixture.SecondUserId, Username = "second-test", Status = ShootingRangeAccountStatus.Approved });
            await fixture.First.Users.InsertAsync(new() { Id = fixture.ThirdUserId, Username = "third-test", Status = ShootingRangeAccountStatus.Approved });
            await fixture.First.Bays.InsertAsync(new() { Id = fixture.BayId, Code = "01" });
            return fixture;
        }

        public async ValueTask DisposeAsync()
        {
            await FirstContext.DisposeAsync();
            await SecondContext.DisposeAsync();
            await using var connection = new SqlConnection(adminConnectionString);
            await connection.OpenAsync();
            await using var command = new SqlCommand(
                $"IF DB_ID(N'{databaseName}') IS NOT NULL BEGIN ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{databaseName}]; END",
                connection);
            await command.ExecuteNonQueryAsync();
        }
    }
}
