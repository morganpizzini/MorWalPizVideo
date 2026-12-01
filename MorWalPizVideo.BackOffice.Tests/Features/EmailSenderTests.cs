using System.Net;
using System.Net.Mail;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MimeKit;
using MorWalPizVideo.Domain;
using MorWalPizVideo.Models.Models;
using MorWalPizVideo.ServerAPI.Services;

namespace MorWalPizVideo.BackOffice.Tests.Features;

[Trait("Category", "TestGroup:Shared")]
public sealed class EmailSenderTests
{
    [Theory]
    [InlineData(465)]
    [InlineData(587)]
    public async Task Sends_authenticated_email_over_required_tls_and_preserves_content(int port)
    {
        await using var server = new SmtpServer();
        var client = new RedirectedClient(server.Port)
        {
            ServerCertificateValidationCallback = (_, certificate, _, errors) =>
                certificate?.GetCertHashString() == server.Certificate.GetCertHashString() &&
                (errors & SslPolicyErrors.RemoteCertificateNameMismatch) == 0
        };
        var sender = new SmtpEmailSender(Options.Create(Settings(port)), () => client);
        var received = server.ReceiveAsync(port == 465);

        var result = await sender.SendAsync(new("recipient@example.test", "Subject", "<p>Body</p>", true, "<confirm:channel:user@newsletter.local>"));
        using var mail = await received;

        Assert.Equal(port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls, client.RequestedSecurity);
        Assert.True(server.AuthenticatedAfterTls);
        Assert.Equal("sender@example.test", Assert.IsType<MailboxAddress>(Assert.Single(mail.From)).Address);
        Assert.Equal("recipient@example.test", Assert.Single(mail.To.Mailboxes).Address);
        Assert.Equal("Subject", mail.Subject);
        Assert.Equal("<p>Body</p>", mail.HtmlBody.TrimEnd('\r', '\n'));
        Assert.Equal("confirm:channel:user@newsletter.local", mail.MessageId);
        Assert.Equal("<confirm:channel:user@newsletter.local>", result.MessageId);
    }

    [Fact]
    public async Task Rejects_untrusted_tls_certificate_without_authenticating()
    {
        await using var server = new SmtpServer();
        var sender = new SmtpEmailSender(Options.Create(Settings(465)), () => new RedirectedClient(server.Port));
        var handshake = server.ObserveRejectedHandshakeAsync();

        var error = await Assert.ThrowsAsync<SmtpException>(() => sender.SendAsync(new("recipient@example.test", "Subject", "Body")));
        await handshake;

        Assert.IsType<SslHandshakeException>(error.InnerException);
        Assert.False(server.AuthenticatedAfterTls);
    }

    [Fact]
    public async Task Does_not_downgrade_when_starttls_is_unavailable()
    {
        await using var server = new SmtpServer();
        var sender = new SmtpEmailSender(Options.Create(Settings(587)), () => new RedirectedClient(server.Port));
        var conversation = server.DeclineStartTlsAsync();

        var error = await Assert.ThrowsAsync<SmtpException>(() => sender.SendAsync(new("recipient@example.test", "Subject", "Body")));
        await conversation;

        Assert.IsType<NotSupportedException>(error.InnerException);
        Assert.False(server.AuthenticatedAfterTls);
    }

    [Theory]
    [InlineData(450)]
    [InlineData(550)]
    public async Task Preserves_smtp_rejection_status_without_exposing_provider_text(int status)
    {
        await using var server = new SmtpServer();
        var sender = new SmtpEmailSender(Options.Create(Settings(2525, false)),
            () => new RedirectedClient(server.Port));
        var conversation = server.RejectRecipientAsync(status);

        var error = await Assert.ThrowsAsync<SmtpException>(() => sender.SendAsync(new("recipient@example.test", "Subject", "Body")));
        await conversation;

        Assert.Equal(status, (int)error.StatusCode);
        Assert.DoesNotContain("private-provider-text", error.Message);
        Assert.NotNull(error.InnerException);
    }

    [Fact]
    public async Task Authentication_failure_is_reported_as_smtp_error_without_provider_text()
    {
        await using var server = new SmtpServer();
        var sender = new SmtpEmailSender(Options.Create(Settings(2525, false)),
            () => new RedirectedClient(server.Port));
        var conversation = server.RejectRecipientAsync(535, rejectAuthentication: true);

        var error = await Assert.ThrowsAsync<SmtpException>(() => sender.SendAsync(new("recipient@example.test", "Subject", "Body")));
        await conversation;

        Assert.IsType<MailKit.Security.AuthenticationException>(error.InnerException);
        Assert.DoesNotContain("private-provider-text", error.Message);
    }

    [Fact]
    public async Task Connection_timeout_remains_an_smtp_failure()
    {
        await using var server = new SmtpServer();
        var sender = new SmtpEmailSender(Options.Create(Settings(2525, false)),
            () => new RedirectedClient(server.Port) { Timeout = 250 });
        var send = sender.SendAsync(new("recipient@example.test", "Subject", "Body"));
        using var accepted = await server.AcceptAsync();

        var error = await Assert.ThrowsAsync<SmtpException>(() => send.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.NotNull(error.InnerException);
    }

    [Fact]
    public async Task Cancellation_during_connection_remains_cancellation()
    {
        await using var server = new SmtpServer();
        using var source = new CancellationTokenSource();
        var sender = new SmtpEmailSender(Options.Create(Settings(465)), () => new RedirectedClient(server.Port));
        var send = sender.SendAsync(new("recipient@example.test", "Subject", "Body"), source.Token);
        using var accepted = await server.AcceptAsync();
        source.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => send);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void Registration_selects_one_complete_section_and_is_singleton_safe(bool shared, bool sharedFrom)
    {
        var values = new Dictionary<string, string?>
        {
            ["Newsletter:Smtp:Host"] = "legacy.example.test",
            ["Newsletter:Smtp:Port"] = "2525",
            ["Newsletter:Smtp:From"] = "legacy@example.test"
        };
        if (shared)
        {
            values["PublicAccount:Mail:Smtp:Host"] = "shared.example.test";
            values["PublicAccount:Mail:Smtp:Port"] = "465";
            if (sharedFrom)
                values["PublicAccount:Mail:Smtp:From"] = "shared@example.test";
        }
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        using var provider = new ServiceCollection().AddEmailDelivery(configuration, false)
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        var settings = provider.GetRequiredService<IOptions<NewsletterSmtpOptions>>().Value;
        var sender = provider.GetRequiredService<IEmailSender>();
        using var scope = provider.CreateScope();

        Assert.Same(sender, scope.ServiceProvider.GetRequiredService<IEmailSender>());
        Assert.Equal(shared ? "shared.example.test" : "legacy.example.test", settings.Host);
        Assert.Equal(shared ? 465 : 2525, settings.Port);
        Assert.Equal(shared ? (sharedFrom ? "shared@example.test" : "") : "legacy@example.test", settings.From);
        Assert.Equal(!shared || sharedFrom, sender.IsConfigured);
    }

    [Fact]
    public async Task Account_and_newsletter_adapters_delegate_to_the_same_sender_preserving_formats_and_mock_idempotency()
    {
        var sender = new MockEmailSender();
        var origins = Options.Create(new AccountMailOptions
        {
            WorkshopOrigin = "https://workshop.morwalpiz.com",
            PublicSiteOrigin = "https://morwalpiz.com"
        });
        var account = new AccountSmtpSender(origins, sender, Options.Create(Settings(465)));
        var newsletter = new SmtpNewsletterEmailService(sender, NullLogger<SmtpNewsletterEmailService>.Instance);
        var mockNewsletter = new SmtpMockService(sender);
        var work = new AccountMailMessage("account@example.test", PublicAccountMailPurpose.PasswordReset, "https://workshop.morwalpiz.com/account/reset-password#test");
        Assert.True(account.IsConfigured);

        await account.SendAsync(work, CancellationToken.None);
        await newsletter.SendAsync("newsletter@example.test", "Campaign", "<p>HTML</p>", "campaign-key");
        await mockNewsletter.SendAsync("mock@example.test", "Mock", "<p>Mock</p>", "mock-key");
        await mockNewsletter.SendAsync("mock@example.test", "Mock", "<p>Mock</p>", "mock-key");

        Assert.Equal(3, sender.Messages.Count);
        Assert.Contains(sender.Messages, mail => !mail.IsHtml && mail.Body == AccountMailTemplate.Body(work.Purpose, work.Link));
        Assert.Contains(sender.Messages, mail => mail.IsHtml && mail.MessageId == "<campaign-key@newsletter.local>");
        Assert.Single(mockNewsletter.Messages);
        origins.Value.WorkshopOrigin = "https://untrusted.example.test";
        Assert.False(account.IsConfigured);
    }

    private static NewsletterSmtpOptions Settings(int port, bool ssl = true) => new()
    {
        Host = "localhost", Port = port, EnableSsl = ssl,
        Username = "test-user", Password = "test-password", From = "sender@example.test"
    };

    private sealed class RedirectedClient(int port) : MailKit.Net.Smtp.SmtpClient
    {
        public SecureSocketOptions RequestedSecurity { get; private set; }
        public override Task ConnectAsync(string host, int requestedPort, SecureSocketOptions options, CancellationToken cancellationToken = default)
        {
            RequestedSecurity = options;
            return base.ConnectAsync(host, port, options, cancellationToken);
        }
    }

    private sealed class SmtpServer : IAsyncDisposable
    {
        private readonly TcpListener listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource timeout = new(TimeSpan.FromSeconds(10));
        public X509Certificate2 Certificate { get; }
        public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;
        public bool AuthenticatedAfterTls { get; private set; }

        public SmtpServer()
        {
            using var rsa = RSA.Create(2048);
            var request = new CertificateRequest("CN=localhost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var names = new SubjectAlternativeNameBuilder();
            names.AddDnsName("localhost");
            request.CertificateExtensions.Add(names.Build());
            Certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddHours(1));
            listener.Start();
        }

        public async Task<TcpClient> AcceptAsync() => await listener.AcceptTcpClientAsync(timeout.Token);

        private async Task<SslStream> SecureAsync(Stream stream)
        {
            var tls = new SslStream(stream, leaveInnerStreamOpen: true);
            await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = Certificate }, timeout.Token);
            return tls;
        }

        public async Task<MimeMessage> ReceiveAsync(bool implicitTls)
        {
            using var connection = await AcceptAsync();
            using var network = connection.GetStream();
            Stream stream = network;
            SslStream? tls = null;
            try
            {
                if (implicitTls)
                    stream = tls = await SecureAsync(network);
                var (reader, writer) = Conversation(stream);
                await writer.WriteLineAsync("220 localhost");
                Assert.StartsWith("EHLO ", await reader.ReadLineAsync(timeout.Token));
                if (!implicitTls)
                {
                    await writer.WriteLineAsync("250-localhost\r\n250 STARTTLS");
                    Assert.Equal("STARTTLS", await reader.ReadLineAsync(timeout.Token));
                    await writer.WriteLineAsync("220 Ready");
                    stream = tls = await SecureAsync(network);
                    (reader, writer) = Conversation(stream);
                    Assert.StartsWith("EHLO ", await reader.ReadLineAsync(timeout.Token));
                }
                await writer.WriteLineAsync("250-localhost\r\n250 AUTH PLAIN");
                var authentication = await reader.ReadLineAsync(timeout.Token);
                Assert.StartsWith("AUTH PLAIN ", authentication);
                Assert.Equal("\0test-user\0test-password", Encoding.UTF8.GetString(
                    Convert.FromBase64String(authentication!["AUTH PLAIN ".Length..])));
                AuthenticatedAfterTls = tls?.IsAuthenticated == true;
                await writer.WriteLineAsync("235 Authenticated");
                Assert.StartsWith("MAIL FROM:", await reader.ReadLineAsync(timeout.Token));
                await writer.WriteLineAsync("250 OK");
                Assert.StartsWith("RCPT TO:", await reader.ReadLineAsync(timeout.Token));
                await writer.WriteLineAsync("250 OK");
                Assert.Equal("DATA", await reader.ReadLineAsync(timeout.Token));
                await writer.WriteLineAsync("354 Continue");
                var content = new StringBuilder();
                while (await reader.ReadLineAsync(timeout.Token) is { } line && line != ".")
                    content.AppendLine(line.StartsWith("..") ? line[1..] : line);
                await writer.WriteLineAsync("250 Accepted");
                using var buffer = new MemoryStream(Encoding.UTF8.GetBytes(content.ToString()));
                return await MimeMessage.LoadAsync(buffer, timeout.Token);
            }
            finally { tls?.Dispose(); }
        }

        public async Task ObserveRejectedHandshakeAsync()
        {
            using var connection = await AcceptAsync();
            using var stream = connection.GetStream();
            try { using var tls = await SecureAsync(stream); }
            catch (System.Security.Authentication.AuthenticationException) { }
            catch (IOException) { }
        }

        public async Task DeclineStartTlsAsync()
        {
            using var connection = await AcceptAsync();
            var (reader, writer) = Conversation(connection.GetStream());
            await writer.WriteLineAsync("220 localhost");
            Assert.StartsWith("EHLO ", await reader.ReadLineAsync(timeout.Token));
            await writer.WriteLineAsync("250 localhost");
        }

        public async Task RejectRecipientAsync(int status, bool rejectAuthentication = false)
        {
            using var connection = await AcceptAsync();
            var (reader, writer) = Conversation(connection.GetStream());
            await writer.WriteLineAsync("220 localhost");
            Assert.StartsWith("EHLO ", await reader.ReadLineAsync(timeout.Token));
            await writer.WriteLineAsync("250-localhost\r\n250 AUTH PLAIN");
            Assert.StartsWith("AUTH PLAIN", await reader.ReadLineAsync(timeout.Token));
            if (rejectAuthentication)
            {
                await writer.WriteLineAsync($"{status} private-provider-text");
                return;
            }
            await writer.WriteLineAsync("235 Authenticated");
            Assert.StartsWith("MAIL FROM:", await reader.ReadLineAsync(timeout.Token));
            await writer.WriteLineAsync("250 OK");
            Assert.StartsWith("RCPT TO:", await reader.ReadLineAsync(timeout.Token));
            await writer.WriteLineAsync($"{status} private-provider-text");
        }

        private static (StreamReader Reader, StreamWriter Writer) Conversation(Stream stream) =>
            (new StreamReader(stream, Encoding.ASCII, leaveOpen: true),
                new StreamWriter(stream, Encoding.ASCII, leaveOpen: true) { AutoFlush = true, NewLine = "\r\n" });

        public ValueTask DisposeAsync()
        {
            listener.Stop();
            timeout.Dispose();
            Certificate.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
