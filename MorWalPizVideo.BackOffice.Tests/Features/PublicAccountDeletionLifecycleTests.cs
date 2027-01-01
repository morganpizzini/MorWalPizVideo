using MorWalPizVideo.Domain.Accounts;
using MorWalPizVideo.Domain.Interfaces;
using MorWalPizVideo.Domain.Scenarios;
using MorWalPizVideo.Server.Services.Interfaces;

namespace MorWalPizVideo.BackOffice.Tests.Features;

public sealed class PublicAccountDeletionLifecycleTests
{
    [Fact]
    public async Task Request_disables_account_and_recovery_restores_it_before_retention_expires()
    {
        var repository = new PublicAccountMockRepository(new PrimaryScenario());
        var service = new PublicAccountService(repository);
        var account = (await service.RegisterPendingAsync(
            new("deletionuser", "deletion@example.test", "A-strong-password-123", "", true, true)))!;
        var requestedAt = DateTime.UtcNow;
        var tokenHash = PublicAccountService.HashToken("recovery-token");

        var pending = await service.RequestDeletionAsync(
            account.Id, tokenHash, "public-site", 7, requestedAt);

        Assert.NotNull(pending);
        Assert.False(pending.IsActive);
        Assert.Equal(account.SecurityVersion + 1, pending.SecurityVersion);
        Assert.Null(pending.DeletionScheduledAtUtc);
        var notice = Assert.Single(await service.ClaimDeletionNoticesAsync(
            requestedAt, requestedAt.AddMinutes(5), 20));
        var emailSentAt = requestedAt.AddMinutes(1);
        Assert.True(await service.MarkDeletionNoticeSentAsync(
            notice.Id, requestedAt.AddMinutes(5), emailSentAt));
        Assert.True(await service.RestoreDeletionRequestAsync(
            account.Id, tokenHash, emailSentAt.AddDays(6)));

        var restored = await service.GetAccountAsync(account.Id);
        Assert.NotNull(restored);
        Assert.True(restored.IsActive);
        Assert.Null(restored.DeletionRequestedAtUtc);
        Assert.False(await service.RestoreDeletionRequestAsync(
            account.Id, tokenHash, emailSentAt.AddDays(6)));
    }

    [Fact]
    public async Task Due_deletion_can_be_claimed_once_and_cannot_be_restored_while_claimed()
    {
        var repository = new PublicAccountMockRepository(new PrimaryScenario());
        var service = new PublicAccountService(repository);
        var account = (await service.RegisterPendingAsync(
            new("deletionclaim", "claim@example.test", "A-strong-password-123", "", true, true)))!;
        var requestedAt = DateTime.UtcNow;
        var tokenHash = PublicAccountService.HashToken("recovery-token");

        var pending = await service.RequestDeletionAsync(
            account.Id, tokenHash, "workshop", 1, requestedAt);
        Assert.NotNull(pending);
        var notice = Assert.Single(await service.ClaimDeletionNoticesAsync(
            requestedAt, requestedAt.AddMinutes(5), 20));
        var emailSentAt = requestedAt.AddMinutes(1);
        Assert.True(await service.MarkDeletionNoticeSentAsync(
            notice.Id, requestedAt.AddMinutes(5), emailSentAt));

        var dueAt = emailSentAt.AddDays(1).AddMinutes(1);
        var leaseUntil = dueAt.AddHours(2);
        var claims = await Task.WhenAll(
            service.ClaimDueDeletionRequestsAsync(dueAt, leaseUntil, 20),
            service.ClaimDueDeletionRequestsAsync(dueAt, leaseUntil, 20));

        Assert.Single(claims.SelectMany(batch => batch));
        Assert.False(await service.RestoreDeletionRequestAsync(account.Id, tokenHash, dueAt));
    }
}
