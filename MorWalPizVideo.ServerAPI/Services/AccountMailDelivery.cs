using System.Collections.Concurrent;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using MorWalPizVideo.Domain.Accounts;
using MorWalPizVideo.Domain;
using MorWalPizVideo.Domain.EmailHistory;
using MorWalPizVideo.Models.Models;

namespace MorWalPizVideo.ServerAPI.Services;

public sealed class AccountMailOptions
{
    public string WorkshopOrigin { get; set; } = string.Empty;
    public string PublicSiteOrigin { get; set; } = string.Empty;
    public string TravelOrigin { get; set; } = string.Empty;

    public bool HasValidOrigins =>
        WorkshopOrigin == "https://workshop.morwalpiz.com" &&
        PublicSiteOrigin == "https://morwalpiz.com" &&
        (string.IsNullOrWhiteSpace(TravelOrigin) || TravelOrigin == "https://booking.morwalpiz.com");
    public string GetOrigin(string site) => site switch
    {
        "workshop" => WorkshopOrigin,
        "public-site" => PublicSiteOrigin,
        "travel" => TravelOrigin,
        _ => throw new ArgumentException("Unknown account site.", nameof(site))
    };
}

public sealed class PublicAccountDeletionOptions
{
    public bool Enabled { get; set; }
    public int RetentionDays { get; set; } = 7;
    public string TokenKey { get; set; } = string.Empty;
    public int EffectiveRetentionDays => RetentionDays;
    public bool IsConfigured => RetentionDays is >= 1 and <= 365 &&
        !string.IsNullOrWhiteSpace(TokenKey) &&
        Encoding.UTF8.GetByteCount(TokenKey) >= 32;
}

public sealed class PublicAccountDeletionTokenService(IOptions<PublicAccountDeletionOptions> options)
{
    public bool IsConfigured => options.Value.IsConfigured;

    public string CreateToken(string accountId, DateTime requestedAtUtc)
    {
        if (!IsConfigured)
            throw new InvalidOperationException("Public-account deletion token protection is not configured.");
        var key = SHA256.HashData(Encoding.UTF8.GetBytes(options.Value.TokenKey));
        var persistedTicks = requestedAtUtc.Ticks - requestedAtUtc.Ticks % TimeSpan.TicksPerMillisecond;
        var payload = Encoding.UTF8.GetBytes($"{accountId}\0{persistedTicks}");
        return Convert.ToHexString(HMACSHA256.HashData(key, payload));
    }
}

public sealed record AccountMailWork(string Email, string Site, PublicAccountMailPurpose Purpose, bool Automatic = false);
public sealed record AccountMailMessage(string Recipient, PublicAccountMailPurpose Purpose, string Link);

public static class AccountMailTemplate
{
    public static string Subject(PublicAccountMailPurpose purpose) => purpose switch
    {
        PublicAccountMailPurpose.EmailConfirmation => "MorWalPiz - Confirm your email / Conferma la tua email",
        PublicAccountMailPurpose.AccountDeletionRecovery => "MorWalPiz - Restore account deletion / Ripristina la cancellazione dell'account",
        _ => "MorWalPiz - Reset your password / Reimposta la password"
    };

    public static string Body(PublicAccountMailPurpose purpose, string link) => purpose switch
    {
        PublicAccountMailPurpose.EmailConfirmation =>
            $"Confirm your email address. / Conferma il tuo indirizzo email.\n\n{link}\n\nThis link expires in 24 hours. / Il link scade tra 24 ore.",
        PublicAccountMailPurpose.AccountDeletionRecovery =>
            $"Your account is disabled and will be permanently deleted after the configured recovery period. To restore it before then, open this link. / Il tuo account è stato disabilitato e verrà cancellato definitivamente al termine del periodo di recupero configurato. Per ripristinarlo prima, apri questo link.\n\n{link}\n\nIf you do not restore your account, it and its private data will be deleted. / Se non ripristini l'account, l'account e i dati privati verranno cancellati.",
        _ =>
            $"Choose a new password. / Scegli una nuova password.\n\n{link}\n\nThis link expires in 30 minutes. If you did not request it, ignore this message. / Il link scade tra 30 minuti. Se non lo hai richiesto, ignora questo messaggio."
    };
}

public interface IAccountMailSender
{
    bool IsConfigured { get; }
    Task SendAsync(AccountMailMessage message, CancellationToken cancellationToken);
}

public sealed class AccountSmtpSender(IOptions<AccountMailOptions> options, IEmailSender sender,
    IOptions<NewsletterSmtpOptions> smtpOptions) : IAccountMailSender
{
    public bool IsConfigured => options.Value.HasValidOrigins && sender.IsConfigured &&
        smtpOptions.Value.EnableSsl && !string.IsNullOrWhiteSpace(smtpOptions.Value.Username) &&
        !string.IsNullOrWhiteSpace(smtpOptions.Value.Password);
    public async Task SendAsync(AccountMailMessage message, CancellationToken cancellationToken)
    {
        await sender.SendAsync(new(message.Recipient, AccountMailTemplate.Subject(message.Purpose),
            AccountMailTemplate.Body(message.Purpose, message.Link)), cancellationToken);
    }
}

public sealed class AccountMailMockSender(IOptions<AccountMailOptions> options, IEmailSender sender) : IAccountMailSender
{
    private readonly ConcurrentDictionary<(string, PublicAccountMailPurpose), TaskCompletionSource<AccountMailMessage>> messages = new();
    public bool IsConfigured => options.Value.HasValidOrigins && sender.IsConfigured;
    public Task<AccountMailMessage> WaitForAsync(string recipient, PublicAccountMailPurpose purpose, CancellationToken cancellationToken) =>
        messages.GetOrAdd((recipient.ToUpperInvariant(), purpose), _ => new(TaskCreationOptions.RunContinuationsAsynchronously)).Task.WaitAsync(cancellationToken);
    public async Task SendAsync(AccountMailMessage message, CancellationToken cancellationToken)
    {
        await sender.SendAsync(new(message.Recipient, AccountMailTemplate.Subject(message.Purpose),
            AccountMailTemplate.Body(message.Purpose, message.Link)), cancellationToken);
        messages.GetOrAdd((message.Recipient.ToUpperInvariant(), message.Purpose), _ => new(TaskCreationOptions.RunContinuationsAsynchronously))
            .TrySetResult(message);
    }
}

public sealed class AccountMailQueue(IAccountMailSender sender)
{
    private readonly Channel<AccountMailWork> channel = Channel.CreateBounded<AccountMailWork>(
        new BoundedChannelOptions(100) { FullMode = BoundedChannelFullMode.Wait, SingleReader = true });
    public bool IsAvailable => sender.IsConfigured;
    public bool TryEnqueue(AccountMailWork work) => IsAvailable && channel.Writer.TryWrite(work);
    public IAsyncEnumerable<AccountMailWork> ReadAllAsync(CancellationToken cancellationToken) => channel.Reader.ReadAllAsync(cancellationToken);
}

public sealed class AccountMailWorker(IServiceScopeFactory scopes, AccountMailQueue queue,
    IAccountMailSender sender, IOptions<AccountMailOptions> options, IOptions<NewsletterSmtpOptions> smtpOptions,
    ILogger<AccountMailWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!queue.IsAvailable)
            logger.LogError("Account mail is unavailable. Configure PublicAccount:Mail through protected configuration.");
        await foreach (var work in queue.ReadAllAsync(stoppingToken))
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            try
            {
                using var scope = scopes.CreateScope();
                var service = scope.ServiceProvider.GetRequiredService<PublicAccountMailService>();
                var link = await service.IssueAsync(work.Email, work.Purpose, work.Automatic, timeout.Token);
                if (link is null) continue;
                var path = work.Purpose == PublicAccountMailPurpose.PasswordReset ? "/account/reset-password" : "/account/confirm-email";
                var url = $"{options.Value.GetOrigin(work.Site)}{path}#accountId={link.Account.Id}&token={link.Token}";
                var history = scope.ServiceProvider.GetRequiredService<EmailHistoryService>();
                await history.SendAsync(new(smtpOptions.Value.From, link.Account.Email, AccountMailTemplate.Subject(work.Purpose),
                        AccountMailTemplate.Body(work.Purpose, EmailHistoryService.RedactedLink), "text",
                        work.Purpose == PublicAccountMailPurpose.EmailConfirmation ? "AccountConfirmation" : "AccountPasswordReset",
                        "ServerAPI", true),
                    async () => { await sender.SendAsync(new(link.Account.Email, work.Purpose, url), timeout.Token); return true; },
                    _ => null);
                logger.LogInformation("Account mail accepted by SMTP for {Purpose}", work.Purpose);
            }
            catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Account mail timed out for {Purpose}", work.Purpose);
            }
            catch (Exception exception) when (exception is SmtpException or MongoException or InvalidOperationException or IOException)
            {
                logger.LogError("Account mail failed for {Purpose} with {FailureType}", work.Purpose, exception.GetType().Name);
            }
        }
}

}

public sealed class AccountDeletionNotificationWorker(
    IServiceScopeFactory scopes,
    IOptions<PublicAccountDeletionOptions> deletionOptions,
    IOptions<AccountMailOptions> mailOptions,
    IOptions<NewsletterSmtpOptions> smtpOptions,
    IAccountMailSender sender,
    PublicAccountDeletionTokenService tokenService,
    ILogger<AccountDeletionNotificationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (!stoppingToken.IsCancellationRequested)
        {
            if (deletionOptions.Value.Enabled && sender.IsConfigured && tokenService.IsConfigured)
                await ProcessBatchAsync(stoppingToken);
            await timer.WaitForNextTickAsync(stoppingToken);
        }
    }

    private async Task ProcessBatchAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IPublicAccountService>();
        var history = scope.ServiceProvider.GetRequiredService<EmailHistoryService>();
        var now = DateTime.UtcNow;
        var leaseUntil = now.AddMinutes(5);
        var pending = await accounts.ClaimDeletionNoticesAsync(now, leaseUntil, 20, cancellationToken);
        foreach (var account in pending)
        {
            try
            {
                if (account.DeletionSite is not ("workshop" or "public-site") ||
                    account.DeletionRequestedAtUtc is not { } requestedAt)
                    throw new InvalidOperationException("A deletion notice is missing required account state.");
                var token = tokenService.CreateToken(account.Id, requestedAt);
                var url = $"{mailOptions.Value.GetOrigin(account.DeletionSite)}/account/restore-deletion#accountId={account.Id}&token={token}";
                await history.SendAsync(
                    new(
                        smtpOptions.Value.From,
                        account.Email,
                        AccountMailTemplate.Subject(PublicAccountMailPurpose.AccountDeletionRecovery),
                        AccountMailTemplate.Body(PublicAccountMailPurpose.AccountDeletionRecovery, EmailHistoryService.RedactedLink),
                        "text",
                        "AccountDeletionRecovery",
                        "ServerAPI",
                        true,
                        WorkflowId: "public-account-self-deletion"),
                    async () =>
                    {
                        await sender.SendAsync(
                            new(account.Email, PublicAccountMailPurpose.AccountDeletionRecovery, url),
                            cancellationToken);
                        return true;
                    },
                    _ => null);
                if (!await accounts.MarkDeletionNoticeSentAsync(account.Id, leaseUntil, DateTime.UtcNow, cancellationToken))
                    throw new InvalidOperationException("The deletion notice claim was lost after SMTP acceptance.");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                var attempt = Math.Min(account.DeletionNoticeAttemptCount + 1, 10);
                var retryAt = DateTime.UtcNow.AddMinutes(Math.Min(5 * (1 << Math.Min(attempt - 1, 5)), 240));
                await accounts.ReleaseDeletionNoticeClaimAsync(account.Id, leaseUntil, retryAt, cancellationToken);
                logger.LogError("Account deletion notice failed with {FailureType}; retry scheduled.", exception.GetType().Name);
            }
        }
    }
}
