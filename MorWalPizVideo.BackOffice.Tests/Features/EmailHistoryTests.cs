using System.Net;
using System.Net.Http.Json;
using System.Net.Mail;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MorWalPiz.Contracts.Contracts;
using MorWalPizVideo.BackOffice.Controllers;
using MorWalPizVideo.BackOffice.Tests.Infrastructure;
using MorWalPizVideo.Domain;
using MorWalPizVideo.Domain.EmailHistory;
using MorWalPizVideo.Domain.Scenarios;
using MorWalPizVideo.Models.Constraints;

namespace MorWalPizVideo.BackOffice.Tests.Features;

public sealed class EmailHistoryTests
{
    private static readonly EmailHistoryMessage Message = new("sender@example.test", "recipient@example.test",
        "Subject", "Safe [credential link removed]", "text", "AccountConfirmation", "ServerAPI", true);

    [Fact]
    public async Task Records_safe_result_and_expiry_without_recording_provider_error_text()
    {
        var repository = new EmailHistoryMockRepository(new PrimaryScenario());
        var service = new EmailHistoryService(() => repository, TimeProvider.System, NullLogger<EmailHistoryService>.Instance);
        await service.SendAsync(Message, () => Task.FromResult("provider-id"), value => value);
        await Assert.ThrowsAsync<SmtpException>(() => service.SendAsync<string>(Message,
            () => throw new SmtpException(SmtpStatusCode.GeneralFailure, "private secret"), value => value));

        var records = await repository.ListAsync(new(null, null, null, null), 1, 20, DateTime.UtcNow, CancellationToken.None);
        Assert.Equal(2, records.Count);
        Assert.Contains(records, item => item.Status == "AcceptedByProvider" && item.ProviderMessageId == "provider-id");
        Assert.Contains(records, item => item.Status == "Unknown" && item.FailureCategory == nameof(SmtpException));
        Assert.All(records, item =>
        {
            Assert.Equal(Message.SafeBody, item.Body);
            Assert.Equal(TimeSpan.FromDays(90), item.ExpiresAtUtc - item.CompletedAtUtc);
            Assert.DoesNotContain("private secret", item.FailureCategory ?? "");
        });
    }

    [Fact]
    public async Task History_failure_never_changes_provider_result_or_original_error()
    {
        var service = new EmailHistoryService(() => throw new InvalidOperationException("db failure"),
            TimeProvider.System, NullLogger<EmailHistoryService>.Instance);
        Assert.Equal("accepted", await service.SendAsync(Message, () => Task.FromResult("accepted"), value => value));
        var failure = new SmtpException("provider failure");
        var observed = await Assert.ThrowsAsync<SmtpException>(() =>
            service.SendAsync<string>(Message, () => throw failure, value => value));
        Assert.Same(failure, observed);
    }

    [Fact]
    public async Task Cancellation_records_unknown_after_attempt_without_using_canceled_token()
    {
        var repository = new EmailHistoryMockRepository(new PrimaryScenario());
        var service = new EmailHistoryService(() => repository, TimeProvider.System, NullLogger<EmailHistoryService>.Instance);
        using var source = new CancellationTokenSource();
        await Assert.ThrowsAsync<OperationCanceledException>(() => service.SendAsync<bool>(Message, async () =>
        {
            Assert.Empty(await repository.ListAsync(new(null, null, null, null), 1, 20, DateTime.UtcNow, CancellationToken.None));
            source.Cancel();
            source.Token.ThrowIfCancellationRequested();
            return true;
        }, _ => null));
        var item = Assert.Single(
            await repository.ListAsync(new(null, null, null, null), 1, 20, DateTime.UtcNow, CancellationToken.None),
            entry => entry.Purpose == "AccountConfirmation");
        Assert.Equal("Unknown", item.Status);
    }

    [Fact]
    public async Task Truncates_only_safe_body_at_utf8_boundary_and_filters_expired_records()
    {
        var repository = new EmailHistoryMockRepository(new PrimaryScenario());
        var service = new EmailHistoryService(() => repository, TimeProvider.System, NullLogger<EmailHistoryService>.Instance);
        var body = new string('a', EmailHistoryService.BodyByteLimit - 1) + "😀";
        await service.SendAsync(Message with { SafeBody = body }, () => Task.FromResult(true), _ => null);
        var items = await repository.ListAsync(new(null, null, null, null), 1, 20, DateTime.UtcNow, CancellationToken.None);
        var item = Assert.Single(items);
        Assert.True(item.ContentTruncated);
        Assert.True(Encoding.UTF8.GetByteCount(item.Body) <= EmailHistoryService.BodyByteLimit);
        Assert.DoesNotContain("�", item.Body);
        Assert.Null(await repository.GetAsync(item.Id, item.ExpiresAtUtc, CancellationToken.None));
    }

    [Fact]
    public async Task Test_send_returns_smtp_failure_details_without_recording_the_message()
    {
        var smtpFailure = new SmtpException(SmtpStatusCode.GeneralFailure, "SMTP authentication failed");
        var controller = new EmailHistoryController(
            new EmailHistoryMockRepository(new PrimaryScenario()),
            new FailingNewsletterEmailService(smtpFailure),
            TimeProvider.System,
            NullLogger<EmailHistoryController>.Instance);

        var result = await controller.SendTest(
            new SendTestEmailRequestContract
            {
                Recipient = "recipient@example.test",
                Subject = "Test subject",
                Content = "Test content"
            },
            CancellationToken.None);

        var response = Assert.IsType<ObjectResult>(result);
        Assert.Equal((int)HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Equal(smtpFailure.Message, Assert.IsType<ProblemDetails>(response.Value).Detail);
    }

    private sealed class FailingNewsletterEmailService(SmtpException failure) : INewsletterEmailService
    {
        public Task<NewsletterSendResult> SendAsync(
            string recipient,
            string subject,
            string htmlBody,
            string providerKey,
            CancellationToken cancellationToken = default) =>
            Task.FromException<NewsletterSendResult>(failure);
    }
}

public sealed class EmailHistoryEndpointTests(BackOfficeWebApplicationFactory factory) : IClassFixture<BackOfficeWebApplicationFactory>
{
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void Smtp_settings_use_shared_section_when_present_without_mixing_with_legacy_settings(
        bool configureShared, bool configureSharedFrom)
    {
        var values = new Dictionary<string, string?>
        {
            ["Newsletter:Smtp:Host"] = "legacy.example.test",
            ["Newsletter:Smtp:Port"] = "2525",
            ["Newsletter:Smtp:EnableSsl"] = "false",
            ["Newsletter:Smtp:Username"] = "legacy-user",
            ["Newsletter:Smtp:Password"] = "legacy-password",
            ["Newsletter:Smtp:From"] = "legacy@example.test"
        };
        if (configureShared)
        {
            values["PublicAccount:Mail:Smtp:Host"] = "shared.example.test";
            values["PublicAccount:Mail:Smtp:Port"] = "587";
            values["PublicAccount:Mail:Smtp:EnableSsl"] = "true";
            values["PublicAccount:Mail:Smtp:Username"] = "shared-user";
            values["PublicAccount:Mail:Smtp:Password"] = "shared-password";
            if (configureSharedFrom)
                values["PublicAccount:Mail:Smtp:From"] = "shared@example.test";
        }

        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration(
            (_, configuration) => configuration.AddInMemoryCollection(values)));
        var smtp = host.Services.GetRequiredService<IOptions<NewsletterSmtpOptions>>().Value;

        Assert.Equal(configureShared ? "shared.example.test" : "legacy.example.test", smtp.Host);
        Assert.Equal(configureShared ? 587 : 2525, smtp.Port);
        Assert.Equal(configureShared, smtp.EnableSsl);
        Assert.Equal(configureShared ? "shared-user" : "legacy-user", smtp.Username);
        Assert.Equal(configureShared ? "shared-password" : "legacy-password", smtp.Password);
        Assert.Equal(configureShared ? (configureSharedFrom ? "shared@example.test" : "") : "legacy@example.test", smtp.From);

        using var serverFactory = new ServerApiWebApplicationFactory();
        using var server = serverFactory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration(
            (_, configuration) => configuration.AddInMemoryCollection(values)));
        var serverSmtp = server.Services.GetRequiredService<IOptions<NewsletterSmtpOptions>>().Value;
        Assert.Equal(smtp.Host, serverSmtp.Host);
        Assert.Equal(smtp.Port, serverSmtp.Port);
        Assert.Equal(smtp.EnableSsl, serverSmtp.EnableSsl);
        Assert.Equal(smtp.Username, serverSmtp.Username);
        Assert.Equal(smtp.Password, serverSmtp.Password);
        Assert.Equal(smtp.From, serverSmtp.From);
    }

    [Fact]
    public async Task Test_send_uses_configured_email_service_without_recording_history()
    {
        var recipient = $"test-{Guid.NewGuid():N}@example.test";
        using var viewer = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
            AllowAutoRedirect = false
        });
        viewer.DefaultRequestHeaders.Add("X-Test-Permissions", AuthorizationPermissionKeys.EmailsHistoryView);
        var emailService = factory.Services.GetRequiredService<SmtpMockService>();
        Assert.IsType<SmtpMockService>(factory.Services.GetRequiredService<INewsletterEmailService>());
        emailService.Clear();
        var csrf = await viewer.GetFromJsonAsync<CsrfTokenResponse>("/api/auth/csrf");
        viewer.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf!.Token);

        var response = await viewer.PostAsJsonAsync("/api/v1/platform/emails/test",
            new SendTestEmailRequestContract
            {
                Recipient = recipient,
                Subject = "Test subject",
                Content = "<script>plain text</script>"
            });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var message = Assert.Single(emailService.Messages, item => item.Recipient == recipient);
        Assert.Contains("&lt;script&gt;plain text&lt;/script&gt;", message.HtmlBody);
        var transported = Assert.Single(factory.Services.GetRequiredService<MockEmailSender>().Messages,
            item => item.Recipient == recipient);
        Assert.Equal(message.HtmlBody, transported.Body);
        using var scope = factory.Services.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IEmailHistoryRepository>();
        Assert.Empty(await repository.ListAsync(new(null, null, null, null), 1, 20, DateTime.UtcNow, CancellationToken.None));

        using var denied = factory.CreateClientWithPermissions(AuthorizationPermissionKeys.FeedbackView);
        Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsJsonAsync("/api/v1/platform/emails/test",
            new SendTestEmailRequestContract
            {
                Recipient = recipient,
                Subject = "Test subject",
                Content = "Content"
            })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await viewer.PostAsJsonAsync("/api/v1/platform/emails/test",
            new SendTestEmailRequestContract
            {
                Recipient = "not-an-email",
                Subject = "Test subject",
                Content = "Content"
            })).StatusCode);
    }

    private sealed record CsrfTokenResponse(string Token);

    [Fact]
    public async Task Dedicated_permission_controls_reads_and_responses_are_not_cached()
    {
        using var scope = factory.Services.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IEmailHistoryRepository>();
        var history = scope.ServiceProvider.GetRequiredService<EmailHistoryService>();
        await history.SendAsync(new("sender@example.test", "recipient@example.test", "Subject", "Safe body",
                "text", "AccountConfirmation", "ServerAPI", true),
            () => Task.FromResult(true), _ => null);
        await history.SendAsync(new("sender@example.test", "recipient@example.test", "Subject", "[credential link removed]",
                "text", "AccountDeletionRecovery", "ServerAPI", true),
            () => Task.FromResult(true), _ => null);
        var item = Assert.Single(
            await repository.ListAsync(new(null, null, null, null), 1, 20, DateTime.UtcNow, CancellationToken.None),
            entry => entry.Purpose == "AccountConfirmation");
        using var denied = factory.CreateClientWithPermissions(AuthorizationPermissionKeys.FeedbackView);
        using var channelOnly = factory.CreateClientWithPermissions(AuthorizationPermissionKeys.ChannelsManage);
        using var viewer = factory.CreateClientWithPermissions(AuthorizationPermissionKeys.EmailsHistoryView);
        using var admin = factory.CreateClientWithPermissions(AuthorizationPermissionKeys.BackofficeManageAll);

        Assert.Equal(HttpStatusCode.Forbidden, (await denied.GetAsync("/api/v1/platform/emails")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await denied.GetAsync($"/api/v1/platform/emails/{item.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await channelOnly.GetAsync("/api/v1/platform/emails")).StatusCode);
        var response = await viewer.GetAsync("/api/v1/platform/emails");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
        var page = await response.Content.ReadFromJsonAsync<EmailHistoryPageContract>();
        Assert.Contains(page!.Items, entry => entry.Id == item.Id);
        Assert.DoesNotContain("Safe body", await response.Content.ReadAsStringAsync());
        var detail = await viewer.GetFromJsonAsync<EmailHistoryDetailContract>($"/api/v1/platform/emails/{item.Id}");
        Assert.Equal("Safe body", detail!.Body);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/v1/platform/emails/{item.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await viewer.GetAsync("/api/v1/platform/emails?pageSize=51")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await viewer.GetAsync("/api/v1/platform/emails?status=Delivered")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await viewer.GetAsync("/api/v1/platform/emails?purpose=Other")).StatusCode);
        var deletionNotices = await viewer.GetFromJsonAsync<EmailHistoryPageContract>(
            "/api/v1/platform/emails?purpose=AccountDeletionRecovery");
        Assert.Contains(deletionNotices!.Items, entry => entry.Purpose == "AccountDeletionRecovery");
        Assert.Equal(HttpStatusCode.BadRequest, (await viewer.GetAsync("/api/v1/platform/emails?fromUtc=2026-03-01T00%3A00%3A00Z&toUtc=2026-02-01T00%3A00%3A00Z")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await viewer.GetAsync("/api/v1/platform/emails/not-an-id")).StatusCode);
    }
}
