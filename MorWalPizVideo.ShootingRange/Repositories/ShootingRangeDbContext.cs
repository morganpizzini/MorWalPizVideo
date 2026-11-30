using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using MorWalPizVideo.ShootingRange.Models;
using MorWalPizVideo.ShootingRange.Security;

namespace MorWalPizVideo.ShootingRange.Repositories;

public sealed class ShootingRangeDbContext(
    DbContextOptions<ShootingRangeDbContext> options,
    ShootingRangeTenantContext? tenantContext = null) : DbContext(options)
{
    private readonly ShootingRangeTenantContext _tenantContext = tenantContext ?? new();

    private static readonly ValueConverter<DateTime, DateTime> UtcDateTimeConverter = new(
        value => DateTime.SpecifyKind(value, DateTimeKind.Unspecified),
        value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

    public DbSet<ShootingRangeConfig> Configs => Set<ShootingRangeConfig>();
    public DbSet<ShootingRangeTenant> Tenants => Set<ShootingRangeTenant>();
    public DbSet<ShootingRangeBay> Bays => Set<ShootingRangeBay>();
    public DbSet<ShootingRangeMechanismType> MechanismTypes => Set<ShootingRangeMechanismType>();
    public DbSet<ShootingRangeException> Exceptions => Set<ShootingRangeException>();
    public DbSet<ShootingRangeUser> Users => Set<ShootingRangeUser>();
    public DbSet<ShootingRangeLocalSession> LocalSessions => Set<ShootingRangeLocalSession>();
    public DbSet<ShootingRangeFriendship> Friendships => Set<ShootingRangeFriendship>();
    public DbSet<ShootingRangeBooking> Bookings => Set<ShootingRangeBooking>();
    public DbSet<ShootingRangeCard> Cards => Set<ShootingRangeCard>();
    public DbSet<ShootingRangeCardRequest> CardRequests => Set<ShootingRangeCardRequest>();
    public DbSet<ShootingRangeCardUsage> CardUsages => Set<ShootingRangeCardUsage>();
    public DbSet<ShootingRangeThread> Threads => Set<ShootingRangeThread>();
    public DbSet<ShootingRangeMutationGuard> MutationGuards => Set<ShootingRangeMutationGuard>();
    internal ShootingRangeTenantContext TenantContext => _tenantContext;
    public string? CurrentTenantId => _tenantContext.TenantId;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ShootingRangeTenant>(entity =>
        {
            entity.ToTable("shooting_range_tenants");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasMaxLength(128).ValueGeneratedNever();
            entity.Ignore(x => x.TenantId);
            entity.Property(x => x.Slug).HasMaxLength(64).IsRequired();
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.ClientOrigin).HasMaxLength(300).IsRequired();
            entity.HasIndex(x => x.Slug).IsUnique().HasDatabaseName("ux_shooting_range_tenants_slug");
            entity.HasIndex(x => x.ClientOrigin).IsUnique().HasDatabaseName("ux_shooting_range_tenants_client_origin");
        });

        ConfigureBase<ShootingRangeConfig>(modelBuilder, "shooting_range_configs");
        ConfigureBase<ShootingRangeBay>(modelBuilder, "shooting_range_bays");
        ConfigureBase<ShootingRangeMechanismType>(modelBuilder, "shooting_range_mechanism_types");
        ConfigureBase<ShootingRangeException>(modelBuilder, "shooting_range_exceptions");
        ConfigureBase<ShootingRangeUser>(modelBuilder, "shooting_range_users");
        ConfigureBase<ShootingRangeLocalSession>(modelBuilder, "shooting_range_local_sessions");
        ConfigureBase<ShootingRangeFriendship>(modelBuilder, "shooting_range_friendships");
        ConfigureBase<ShootingRangeBooking>(modelBuilder, "shooting_range_bookings");
        ConfigureBase<ShootingRangeCard>(modelBuilder, "shooting_range_cards");
        ConfigureBase<ShootingRangeCardRequest>(modelBuilder, "shooting_range_card_requests");
        ConfigureBase<ShootingRangeCardUsage>(modelBuilder, "shooting_range_card_usages");
        ConfigureBase<ShootingRangeThread>(modelBuilder, "shooting_range_threads");

        ConfigureTenantOwned<ShootingRangeConfig>(modelBuilder);
        ConfigureTenantOwned<ShootingRangeBay>(modelBuilder);
        ConfigureTenantOwned<ShootingRangeMechanismType>(modelBuilder);
        ConfigureTenantOwned<ShootingRangeException>(modelBuilder);
        ConfigureTenantOwned<ShootingRangeUser>(modelBuilder);
        ConfigureTenantOwned<ShootingRangeLocalSession>(modelBuilder);
        ConfigureTenantOwned<ShootingRangeFriendship>(modelBuilder);
        ConfigureTenantOwned<ShootingRangeBooking>(modelBuilder);
        ConfigureTenantOwned<ShootingRangeCard>(modelBuilder);
        ConfigureTenantOwned<ShootingRangeCardRequest>(modelBuilder);
        ConfigureTenantOwned<ShootingRangeCardUsage>(modelBuilder);
        ConfigureTenantOwned<ShootingRangeThread>(modelBuilder);

        modelBuilder.Entity<ShootingRangeConfig>(entity =>
        {
            entity.HasIndex(x => x.TenantId).IsUnique().HasDatabaseName("ux_shooting_range_configs_tenant");
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.TimeZone).HasMaxLength(100).IsRequired();
            entity.Property(x => x.SessionMode).HasConversion<int>();
            ConfigureJson(entity.Property(x => x.OpeningDays));
            entity.Property(x => x.MorningStart).HasColumnType("time");
            entity.Property(x => x.MorningEnd).HasColumnType("time");
            entity.Property(x => x.AfternoonStart).HasColumnType("time");
            entity.Property(x => x.AfternoonEnd).HasColumnType("time");
            entity.Property(x => x.ContinuousStart).HasColumnType("time");
            entity.Property(x => x.ContinuousEnd).HasColumnType("time");
            entity.Property(x => x.MinimumCancellationDays).HasDefaultValue(0);
            entity.Property(x => x.PolicyRevision).HasDefaultValue(0);
            ConfigureJson(entity.Property(x => x.NoShowRules));
            entity.Property(x => x.NoShowRules).HasDefaultValueSql("N'[]'");
            ConfigureJson(entity.Property(x => x.CardSizes));
            entity.Property(x => x.CardSizes).HasDefaultValueSql("N'[]'");
        });

        modelBuilder.Entity<ShootingRangeBay>(entity =>
        {
            entity.Property(x => x.Code).HasMaxLength(100).IsRequired();
            ConfigureJson(entity.Property(x => x.Mechanisms));
            entity.Property(x => x.Targets).HasDefaultValue(0);
            entity.Property(x => x.Pepper).IsRequired();
            entity.Property(x => x.Height).HasColumnType("decimal(18,2)");
            entity.Property(x => x.Width).HasColumnType("decimal(18,2)");
            entity.Property(x => x.Status).HasConversion<int>();
            entity.Property(x => x.Description).IsRequired();
            entity.Property(x => x.ReservedUntilUtc).HasColumnType("datetime2")
                .HasConversion(UtcDateTimeConverter);
            ConfigureJson(entity.Property(x => x.WhitelistUserIds));
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
        });

        modelBuilder.Entity<ShootingRangeMechanismType>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(80).IsRequired();
            entity.Property(x => x.NormalizedName).HasMaxLength(80).IsRequired().UseCollation("Latin1_General_100_BIN2");
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
            entity.HasIndex(x => new { x.TenantId, x.NormalizedName }).IsUnique().HasDatabaseName("ux_shooting_range_mechanism_types_tenant_normalized_name");
        });

        modelBuilder.Entity<ShootingRangeException>(entity =>
        {
            entity.Property(x => x.LocalDate).HasColumnType("date");
            entity.Property(x => x.BayId).HasMaxLength(128);
            entity.Property(x => x.Reason).IsRequired();
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
            entity.HasOne<ShootingRangeBay>().WithMany().HasForeignKey(x => new { x.TenantId, x.BayId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ShootingRangeUser>(entity =>
        {
            entity.Property(x => x.Username).HasMaxLength(200).IsRequired();
            entity.Property(x => x.NormalizedUsername).HasMaxLength(200).IsRequired();
            entity.Property(x => x.NormalizedUsername).UseCollation("Latin1_General_100_BIN2");
            entity.Property(x => x.FirstName).IsRequired();
            entity.Property(x => x.LastName).IsRequired();
            entity.Property(x => x.PasswordHash).IsRequired();
            entity.Property(x => x.Status).HasConversion<int>();
            entity.Property(x => x.SecurityVersion).HasMaxLength(64).IsRequired();
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
            entity.HasIndex(x => new { x.TenantId, x.NormalizedUsername }).IsUnique().HasDatabaseName("ux_shooting_range_users_tenant_normalized_username");
        });

        modelBuilder.Entity<ShootingRangeLocalSession>(entity =>
        {
            entity.Property(x => x.UserId).HasMaxLength(128).IsRequired();
            entity.Property(x => x.SecurityVersion).HasMaxLength(64).IsRequired();
            entity.Property(x => x.ExpiresUtc).HasColumnType("datetime2")
                .HasConversion(UtcDateTimeConverter);
            entity.HasIndex(x => new { x.TenantId, x.UserId, x.Revoked, x.ExpiresUtc }).HasDatabaseName("ix_shooting_range_sessions_user_expiry");
            entity.HasOne<ShootingRangeUser>().WithMany().HasForeignKey(x => new { x.TenantId, x.UserId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ShootingRangeFriendship>(entity =>
        {
            entity.ToTable("shooting_range_friendships", table =>
            {
                table.HasCheckConstraint("ck_shooting_range_friendships_canonical_pair",
                    "[user_a_id] COLLATE Latin1_General_100_BIN2 < [user_b_id] COLLATE Latin1_General_100_BIN2");
                table.HasCheckConstraint("ck_shooting_range_friendships_status",
                    "[status] IN (0, 1)");
                table.HasCheckConstraint("ck_shooting_range_friendships_requester",
                    "[requester_user_id] COLLATE Latin1_General_100_BIN2 = [user_a_id] COLLATE Latin1_General_100_BIN2 OR [requester_user_id] COLLATE Latin1_General_100_BIN2 = [user_b_id] COLLATE Latin1_General_100_BIN2");
            });
            entity.Property(x => x.UserAId).HasMaxLength(128).IsRequired();
            entity.Property(x => x.UserBId).HasMaxLength(128).IsRequired();
            entity.Property(x => x.Status).HasConversion<int>();
            entity.Property(x => x.RequesterUserId).HasMaxLength(128).IsRequired();
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
            entity.HasIndex(x => new { x.TenantId, x.UserAId, x.UserBId }).IsUnique()
                .HasDatabaseName("ux_shooting_range_friendships_pair");
            entity.HasIndex(x => new { x.TenantId, x.UserBId }).HasDatabaseName("ix_shooting_range_friendships_user_b");
            entity.HasIndex(x => new { x.TenantId, x.RequesterUserId })
                .HasDatabaseName("ix_shooting_range_friendships_requester");
            entity.HasOne<ShootingRangeUser>().WithMany().HasForeignKey(x => new { x.TenantId, x.UserAId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ShootingRangeUser>().WithMany().HasForeignKey(x => new { x.TenantId, x.UserBId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ShootingRangeUser>().WithMany().HasForeignKey(x => new { x.TenantId, x.RequesterUserId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ShootingRangeBooking>(entity =>
        {
            entity.Property(x => x.UserId).HasMaxLength(128).IsRequired();
            entity.Property(x => x.BayId).HasMaxLength(128).IsRequired();
            entity.Property(x => x.LocalDate).HasColumnType("date");
            entity.Property(x => x.PeriodKey).HasMaxLength(40).IsRequired();
            entity.Property(x => x.StartUtc).HasColumnType("datetime2")
                .HasConversion(UtcDateTimeConverter);
            entity.Property(x => x.EndUtc).HasColumnType("datetime2")
                .HasConversion(UtcDateTimeConverter);
            entity.Property(x => x.Request).IsRequired();
            entity.Property(x => x.Status).HasConversion<int>();
            entity.Property(x => x.IsNoShow).HasDefaultValue(false);
            entity.Property(x => x.NoShowDate).HasColumnType("date");
            entity.Property(x => x.CardEntranceReturned).HasDefaultValue(false);
            entity.HasAlternateKey(x => new { x.TenantId, x.Id, x.UserId });
            entity.HasIndex(x => new { x.TenantId, x.BayId, x.StartUtc, x.EndUtc, x.Status }).HasDatabaseName("ix_shooting_range_bookings_interval");
            entity.HasIndex(x => new { x.TenantId, x.UserId, x.StartUtc }).HasDatabaseName("ix_shooting_range_bookings_user_start");
            entity.HasIndex(x => new { x.TenantId, x.UserId, x.IsNoShow, x.LocalDate, x.StartUtc })
                .HasDatabaseName("ix_shooting_range_bookings_user_attendance");
            entity.HasIndex(x => new { x.TenantId, x.LocalDate, x.StartUtc })
                .HasDatabaseName("ix_shooting_range_bookings_local_date");
            entity.HasIndex(x => new { x.TenantId, x.IsNoShow, x.NoShowDate })
                .HasDatabaseName("ix_shooting_range_bookings_attendance_date");
            entity.HasOne<ShootingRangeUser>().WithMany().HasForeignKey(x => new { x.TenantId, x.UserId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ShootingRangeBay>().WithMany().HasForeignKey(x => new { x.TenantId, x.BayId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ShootingRangeCardRequest>(entity =>
        {
            entity.ToTable("shooting_range_card_requests", table =>
            {
                table.HasCheckConstraint("ck_range_card_request_entrances", "[entrances] > 0");
                table.HasCheckConstraint("ck_range_card_request_status", "[status] IN (0, 1, 2)");
            });
            entity.Property(x => x.UserId).HasMaxLength(128).IsRequired();
            entity.Property(x => x.Status).HasConversion<int>();
            entity.HasAlternateKey(x => new { x.TenantId, x.Id, x.UserId });
            entity.HasIndex(x => new { x.TenantId, x.UserId }).IsUnique()
                .HasFilter("[status] = 0").HasDatabaseName("ux_range_card_request_pending");
            entity.HasOne<ShootingRangeUser>().WithMany().HasForeignKey(x => new { x.TenantId, x.UserId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ShootingRangeCard>(entity =>
        {
            entity.ToTable("shooting_range_cards", table =>
                table.HasCheckConstraint("ck_range_card_entrances", "[entrances] > 0"));
            entity.Property(x => x.UserId).HasMaxLength(128).IsRequired();
            entity.Property(x => x.RequestId).HasMaxLength(128);
            entity.Property(x => x.IssuedUtc).HasColumnType("datetime2").HasConversion(UtcDateTimeConverter);
            entity.HasAlternateKey(x => new { x.TenantId, x.Id, x.UserId });
            entity.HasIndex(x => new { x.TenantId, x.UserId, x.IssuedUtc });
            entity.HasIndex(x => new { x.TenantId, x.RequestId }).IsUnique().HasFilter("[request_id] IS NOT NULL");
            entity.HasOne<ShootingRangeUser>().WithMany().HasForeignKey(x => new { x.TenantId, x.UserId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ShootingRangeCardRequest>().WithMany().HasForeignKey(x => new { x.TenantId, x.RequestId, x.UserId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.UserId }).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ShootingRangeCardUsage>(entity =>
        {
            entity.Property(x => x.UserId).HasMaxLength(128).IsRequired();
            entity.Property(x => x.CardId).HasMaxLength(128).IsRequired();
            entity.Property(x => x.BookingId).HasMaxLength(128).IsRequired();
            entity.HasIndex(x => new { x.TenantId, x.BookingId }).IsUnique();
            entity.HasIndex(x => new { x.TenantId, x.CardId });
            entity.HasOne<ShootingRangeCard>().WithMany().HasForeignKey(x => new { x.TenantId, x.CardId, x.UserId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.UserId }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ShootingRangeBooking>().WithMany().HasForeignKey(x => new { x.TenantId, x.BookingId, x.UserId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.UserId }).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ShootingRangeThread>(entity =>
        {
            entity.Property(x => x.UserId).HasMaxLength(128).IsRequired();
            entity.Property(x => x.Subject).HasMaxLength(500).IsRequired();
            entity.Property(x => x.Status).HasConversion<int>().HasDefaultValue(ShootingRangeThreadStatus.Pending);
            ConfigureJson(entity.Property(x => x.Messages));
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
            entity.HasOne<ShootingRangeUser>().WithMany().HasForeignKey(x => new { x.TenantId, x.UserId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ShootingRangeMutationGuard>(entity =>
        {
            entity.ToTable("shooting_range_mutation_guards");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.HasData(new ShootingRangeMutationGuard { Id = 1 });
        });

        foreach (var entity in modelBuilder.Model.GetEntityTypes())
            foreach (var property in entity.GetProperties())
                property.SetColumnName(ToSnakeCase(property.Name));
    }

    private static void ConfigureBase<TEntity>(ModelBuilder modelBuilder, string tableName)
        where TEntity : BaseEntity
    {
        var entity = modelBuilder.Entity<TEntity>();
        entity.ToTable(tableName);
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).HasMaxLength(128).ValueGeneratedNever();
        entity.Property(x => x.CreationDateTime).HasColumnType("datetime2");
        entity.Property(x => x.TenantId).HasMaxLength(128).IsRequired();
    }

    private void ConfigureTenantOwned<TEntity>(ModelBuilder modelBuilder)
        where TEntity : BaseEntity
    {
        var entity = modelBuilder.Entity<TEntity>();
        entity.HasQueryFilter(item => CurrentTenantId != null && item.TenantId == CurrentTenantId);
        entity.HasOne<ShootingRangeTenant>().WithMany().HasForeignKey(item => item.TenantId)
            .HasPrincipalKey(item => item.Id).OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigureJson<TValue>(PropertyBuilder<List<TValue>> property)
    {
        property.HasConversion(JsonListConverter<TValue>.Converter)
            .HasColumnType("nvarchar(max)")
            .Metadata.SetValueComparer(JsonListConverter<TValue>.Comparer);
    }

    private static string ToSnakeCase(string value)
    {
        var result = new System.Text.StringBuilder(value.Length + 8);
        for (var index = 0; index < value.Length; index++)
        {
            if (char.IsUpper(value[index]) && index > 0) result.Append('_');
            result.Append(char.ToLowerInvariant(value[index]));
        }
        return result.ToString();
    }
}

public sealed class ShootingRangeMutationGuard
{
    public int Id { get; set; }
}

internal static class JsonListConverter<T>
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    internal static readonly ValueConverter<List<T>, string> Converter = new(
        value => JsonSerializer.Serialize(value, Options),
        value => JsonSerializer.Deserialize<List<T>>(value, Options) ?? new List<T>());

    internal static readonly ValueComparer<List<T>> Comparer = new(
        (left, right) => left != null && right != null && left.SequenceEqual(right),
        value => value.Aggregate(0, (hash, item) => HashCode.Combine(hash, item)),
        value => value.ToList());
}
