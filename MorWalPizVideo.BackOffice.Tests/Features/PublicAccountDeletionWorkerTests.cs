using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MorWalPizVideo.Domain;
using MorWalPizVideo.Domain.Accounts;
using MorWalPizVideo.Domain.EmailHistory;
using MorWalPizVideo.Domain.Interfaces;
using MorWalPizVideo.Domain.Scenarios;
using MorWalPizVideo.Models.Models;
using MorWalPizVideo.Server.Services.Interfaces;
using MorWalPizVideo.ServerAPI.Services;

namespace MorWalPizVideo.BackOffice.Tests.Features;

public sealed class PublicAccountDeletionWorkerTests
{
    [Fact]
    public async Task Notification_worker_sends_recovery_link_and_starts_retention_after_acceptance()
    {
        var scenario = new PrimaryScenario();
        var repository = new PublicAccountMockRepository(scenario);
        var accounts = new PublicAccountService(repository);
        var account = (await accounts.RegisterPendingAsync(
            new("deletionmail", "deletion-mail@example.test", "A-strong-password-123", "", true, true)))!;
        var requestedAt = DateTime.UtcNow;
        await accounts.RequestDeletionAsync(
            account.Id,
            PublicAccountService.HashToken("recovery-token"),
            "workshop",
            7,
            requestedAt);

        var mailOptions = Options.Create(new AccountMailOptions
        {
            WorkshopOrigin = "https://workshop.morwalpiz.com",
            PublicSiteOrigin = "https://morwalpiz.com"
        });
        var sender = new AccountMailMockSender(mailOptions, new MockEmailSender());
        var deletionOptions = Options.Create(new PublicAccountDeletionOptions
        {
            Enabled = true,
            RetentionDays = 7,
            TokenKey = "test-account-deletion-token-key-is-long-enough-123"
        });
        var tokenService = new PublicAccountDeletionTokenService(deletionOptions);
        var historyRepository = new EmailHistoryMockRepository(scenario);
        var history = new EmailHistoryService(
            () => historyRepository,
            TimeProvider.System,
            NullLogger<EmailHistoryService>.Instance);
        using var services = new ServiceCollection()
            .AddSingleton<IPublicAccountService>(accounts)
            .AddSingleton(history)
            .BuildServiceProvider();
        using var worker = new AccountDeletionNotificationWorker(
            services.GetRequiredService<IServiceScopeFactory>(),
            deletionOptions,
            mailOptions,
            Options.Create(new NewsletterSmtpOptions { From = "no-reply@example.test" }),
            sender,
            tokenService,
            NullLogger<AccountDeletionNotificationWorker>.Instance);

        await worker.StartAsync(CancellationToken.None);
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var message = await sender.WaitForAsync(
                account.Email,
                PublicAccountMailPurpose.AccountDeletionRecovery,
                timeout.Token);
            var deadline = DateTime.UtcNow.AddSeconds(5);
            var pending = await accounts.GetAccountAsync(account.Id);
            while (pending?.DeletionNoticeSentAtUtc is null && DateTime.UtcNow < deadline)
            {
                await Task.Delay(10, timeout.Token);
                pending = await accounts.GetAccountAsync(account.Id);
            }
            Assert.NotNull(pending);
            var expectedToken = tokenService.CreateToken(account.Id, pending.DeletionRequestedAtUtc!.Value);

            Assert.Contains(
                $"https://workshop.morwalpiz.com/account/restore-deletion#accountId={account.Id}&token={expectedToken}",
                message.Link);
            Assert.NotNull(pending.DeletionNoticeSentAtUtc);
            Assert.Equal(
                pending.DeletionNoticeSentAtUtc.Value.AddDays(7),
                pending.DeletionScheduledAtUtc);

            var historyEntry = Assert.Single(await historyRepository.ListAsync(
                new(null, null, null, null),
                1,
                20,
                DateTime.UtcNow,
                CancellationToken.None));
            Assert.Equal("AccountDeletionRecovery", historyEntry.Purpose);
            Assert.Equal(
                AccountMailTemplate.Body(PublicAccountMailPurpose.AccountDeletionRecovery, EmailHistoryService.RedactedLink),
                historyEntry.Body);
            Assert.DoesNotContain(expectedToken, historyEntry.Body);
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }
    }
}
