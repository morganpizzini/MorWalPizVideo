using System.Collections.Concurrent;
using System.Net.Mail;
using System.Net.Sockets;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MimeKit;

namespace MorWalPizVideo.Domain;

public sealed record EmailMessage(string Recipient, string Subject, string Body, bool IsHtml = false, string? MessageId = null);
public sealed record EmailSendResult(string? MessageId);

public interface IEmailSender
{
    bool IsConfigured { get; }
    Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken = default);
}

public static class EmailServiceRegistration
{
    public static IServiceCollection AddEmailDelivery(this IServiceCollection services, IConfiguration configuration, bool enableMock)
    {
        services.Configure<NewsletterSmtpOptions>(options =>
        {
            var shared = configuration.GetSection("PublicAccount:Mail:Smtp");
            (shared.Exists() ? shared : configuration.GetSection("Newsletter:Smtp")).Bind(options);
        });
        if (enableMock)
        {
            services.AddSingleton<MockEmailSender>();
            services.AddSingleton<IEmailSender>(provider => provider.GetRequiredService<MockEmailSender>());
        }
        else
        {
            services.AddSingleton<IEmailSender, SmtpEmailSender>();
        }
        return services;
    }
}

public sealed class SmtpEmailSender : IEmailSender
{
    private readonly IOptions<NewsletterSmtpOptions> options;
    private readonly Func<MailKit.Net.Smtp.SmtpClient> createClient;

    public SmtpEmailSender(IOptions<NewsletterSmtpOptions> options)
        : this(options, () => new MailKit.Net.Smtp.SmtpClient()) { }

    internal SmtpEmailSender(IOptions<NewsletterSmtpOptions> options, Func<MailKit.Net.Smtp.SmtpClient> createClient)
    {
        this.options = options;
        this.createClient = createClient;
    }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(options.Value.Host) &&
        options.Value.Port is > 0 and <= 65535 &&
        MailboxAddress.TryParse(options.Value.From, out _) &&
        (string.IsNullOrEmpty(options.Value.Username) == string.IsNullOrEmpty(options.Value.Password));

    internal static SecureSocketOptions GetSocketOptions(NewsletterSmtpOptions settings) =>
        !settings.EnableSsl ? SecureSocketOptions.None :
        settings.Port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls;

    public async Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsConfigured)
            throw new SmtpException("SMTP configuration is missing or invalid.");

        var settings = options.Value;
        using var mail = new MimeMessage();
        mail.From.Add(MailboxAddress.Parse(settings.From));
        mail.To.Add(MailboxAddress.Parse(message.Recipient));
        mail.Subject = message.Subject;
        mail.Body = new TextPart(message.IsHtml ? "html" : "plain") { Text = message.Body };
        if (message.MessageId is not null)
            mail.MessageId = message.MessageId.Trim('<', '>');

        using var client = createClient();
        try
        {
            await client.ConnectAsync(settings.Host, settings.Port, GetSocketOptions(settings), cancellationToken);
            if (!string.IsNullOrEmpty(settings.Username))
                await client.AuthenticateAsync(settings.Username, settings.Password, cancellationToken);
            await client.SendAsync(FormatOptions.Default, new MailKit.SendRequest(mail), cancellationToken);
            // Acceptance has already occurred: do not turn a failed QUIT into a retryable send failure.
            return new EmailSendResult(mail.MessageId is null ? null : $"<{mail.MessageId}>");
        }
        catch (SmtpCommandException exception)
        {
            throw new SmtpException("SMTP server rejected the email command.", exception)
            {
                StatusCode = (System.Net.Mail.SmtpStatusCode)(int)exception.StatusCode
            };
        }
        catch (SslHandshakeException exception) when (cancellationToken.IsCancellationRequested &&
            exception.InnerException is OperationCanceledException)
        {
            throw new OperationCanceledException("SMTP TLS negotiation was canceled.", exception, cancellationToken);
        }
        catch (Exception exception) when (exception is MailKit.Security.AuthenticationException or
            System.Security.Authentication.AuthenticationException or SslHandshakeException or
            MailKit.ProtocolException or IOException or SocketException or TimeoutException or
            MailKit.ServiceNotAuthenticatedException or MailKit.ServiceNotConnectedException or NotSupportedException)
        {
            throw new SmtpException("SMTP connection, TLS negotiation or authentication failed.", exception);
        }
    }
}

public sealed class MockEmailSender : IEmailSender
{
    private readonly ConcurrentQueue<EmailMessage> messages = new();
    public IReadOnlyList<EmailMessage> Messages => messages.ToArray();
    public bool IsConfigured => true;
    public void Clear() => messages.Clear();

    public Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        messages.Enqueue(message);
        return Task.FromResult(new EmailSendResult(message.MessageId));
    }
}
