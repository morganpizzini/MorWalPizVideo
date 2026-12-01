using Microsoft.Extensions.Logging;

namespace MorWalPizVideo.Domain;

public sealed class NewsletterSmtpOptions
{
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string From { get; set; } = string.Empty;
}

public interface INewsletterEmailService
{
    Task<NewsletterSendResult> SendAsync(string recipient, string subject, string htmlBody, string providerKey, CancellationToken cancellationToken = default);
}

public sealed record NewsletterSendResult(string? ProviderMessageId);

public sealed class SmtpNewsletterEmailService(IEmailSender sender, ILogger<SmtpNewsletterEmailService> logger) : INewsletterEmailService
{
    public async Task<NewsletterSendResult> SendAsync(string recipient, string subject, string htmlBody, string providerKey, CancellationToken cancellationToken = default)
    {
        var providerMessageId = $"<{providerKey}@newsletter.local>";
        await sender.SendAsync(new(recipient, subject, htmlBody, true, providerMessageId), cancellationToken);
        logger.LogInformation("Newsletter email sent to recipient {RecipientHash} with provider key {ProviderKey}", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(recipient))), providerKey);
        return new NewsletterSendResult(providerMessageId);
    }
}

public sealed class SmtpMockService(IEmailSender sender) : INewsletterEmailService
{
    public SmtpMockService() : this(new MockEmailSender()) { }
    private readonly object sync = new();
    public List<(string Recipient, string Subject)> Sent { get; } = [];
    public List<(string Recipient, string Subject, string HtmlBody, string ProviderKey)> Messages { get; } = [];

    public void Clear()
    {
        lock (sync) { Sent.Clear(); Messages.Clear(); }
    }

    public async Task<NewsletterSendResult> SendAsync(string recipient, string subject, string htmlBody, string providerKey, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (sync)
        {
            if (Messages.Any(message => message.ProviderKey == providerKey)) return new NewsletterSendResult($"<{providerKey}@newsletter.local>");
            Sent.Add((recipient, subject));
            Messages.Add((recipient, subject, htmlBody, providerKey));
        }
        await sender.SendAsync(new(recipient, subject, htmlBody, true, $"<{providerKey}@newsletter.local>"), cancellationToken);
        return new NewsletterSendResult($"<{providerKey}@newsletter.local>");
    }
}