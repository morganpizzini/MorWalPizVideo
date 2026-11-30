using FluentAssertions;
using Microsoft.Extensions.Configuration;
using MorWalPizVideo.Domain;
using MorWalPizVideo.Domain.EmailHistory;
using MorWalPizVideo.Domain.Scenarios;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using MorWalPizVideo.BackOffice.Services;
using MorWalPizVideo.Domain.Interfaces;
using System.Security.Cryptography;
using System.Text;
using MorWalPizVideo.Server.Models;
using MorWalPizVideo.Server.Services.Interfaces;

namespace MorWalPizVideo.BackOffice.Tests.Features;

[Trait("Category", "TestGroup:BackOffice")]
public sealed class NewsletterDeliveryTests
{
    [Fact]
    public async Task Subscribe_sends_confirmation_link_and_does_not_persist_raw_token()
    {
        var users = new TestUserRepository();
        var email = new SmtpMockService();
        var repository = new EmailHistoryMockRepository(new PrimaryScenario());
        var history = new EmailHistoryService(() => repository, TimeProvider.System, NullLogger<EmailHistoryService>.Instance);
        var service = new NewsletterService(new EmptyNewsletterRepository(), users, email, new EmptyEventRepository(), Configuration(), history, EmailHistoryTestFixture.Host, EmailHistoryTestFixture.Options);

        var token = await service.SubscribeAsync("channel-a", "Person@example.com", "IT");

        token.Should().NotBeNullOrWhiteSpace();
        email.Messages.Should().ContainSingle();
        email.Messages[0].HtmlBody.Should().Contain("action=confirm");
        users.Item!.ConfirmationTokenHash.Should().NotBe(token);
        var archived = (await repository.ListAsync(new(null, null, null, null), 1, 20, DateTime.UtcNow, CancellationToken.None)).Single();
        archived.Body.Should().NotContain(token);
        archived.Body.Should().NotContain("action=confirm");
        archived.Body.Should().Contain(EmailHistoryService.RedactedLink);
    }

    [Fact]
    public async Task Mock_provider_deduplicates_same_provider_key_after_retry()
    {
        var email = new SmtpMockService();
        await email.SendAsync("person@example.com", "Subject", "<p>body</p>", "channel:newsletter:user");
        await email.SendAsync("person@example.com", "Subject", "<p>body</p>", "channel:newsletter:user");

        email.Messages.Should().ContainSingle();
    }

    [Fact]
    public async Task Campaign_records_safe_copy_without_unsubscribe_credentials()
    {
        var scenario = new PrimaryScenario();
        var newsletters = new NewsletterMockRepository(scenario);
        var users = new NewsletterUserMockRepository(scenario);
        var recipients = new NewsletterRecipientMockRepository(scenario);
        var events = new NewsletterEventMockRepository(scenario);
        var email = new SmtpMockService();
        var historyRepository = new EmailHistoryMockRepository(scenario);
        var history = new EmailHistoryService(() => historyRepository, TimeProvider.System, NullLogger<EmailHistoryService>.Instance);
        var newsletter = await newsletters.AddItemAsync(new Newsletter("channel-a", "Test", "Oggetto", "Subject",
            "template", 1, [new NewsletterSection("text", null, "Hello", null, null)], NewsletterState.Sending));
        var user = await users.AddItemAsync(new NewsletterUser("channel-a", "hash", Encrypt("person@example.com"),
            "ENG", NewsletterUserStatus.Subscribed) { UnsubscribeTokenCiphertext = Encrypt("private-token") });
        await recipients.EnsurePendingAsync(new NewsletterRecipient("channel-a", newsletter.Id, user.Id, "ENG")
            { IdempotencyKey = "campaign-key" });
        using var services = new ServiceCollection().BuildServiceProvider();
        var dispatch = new NewsletterDispatchService(newsletters, users, recipients, recipients, events, email,
            history, EmailHistoryTestFixture.Options, services, Configuration(), NullLogger<NewsletterDispatchService>.Instance);

        await dispatch.ProcessBatchAsync("channel-a", newsletter.Id);

        email.Messages.Should().ContainSingle();
        email.Messages[0].HtmlBody.Should().Contain("private-token").And.Contain("&amp;");
        var archived = (await historyRepository.ListAsync(new(null, null, null, null), 1, 20, DateTime.UtcNow, CancellationToken.None)).Single();
        archived.Purpose.Should().Be("NewsletterCampaign");
        archived.Body.Should().NotContain("private-token").And.NotContain("action=unsubscribe").And.Contain(EmailHistoryService.RedactedLink);
    }

    private static string Encrypt(string value)
    {
        using var aes = Aes.Create();
        aes.Key = SHA256.HashData(Encoding.UTF8.GetBytes("test-only-newsletter-key"));
        aes.GenerateIV();
        using var encryptor = aes.CreateEncryptor();
        var bytes = Encoding.UTF8.GetBytes(value);
        return Convert.ToBase64String([.. aes.IV, .. encryptor.TransformFinalBlock(bytes, 0, bytes.Length)]);
    }

    private static IConfiguration Configuration() => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["Newsletter:EncryptionKey"] = "test-only-newsletter-key",
        ["Newsletter:PublicBaseUrl"] = "https://example.test"
    }).Build();

    private sealed class TestUserRepository : INewsletterUserRepository
    {
        public NewsletterUser? Item { get; private set; }
        public Task<NewsletterUser> AddItemAsync(NewsletterUser item) { Item = item with { Id = "user-1" }; return Task.FromResult(Item); }
        public Task DeleteItemAsync(string id) => Task.CompletedTask;
        public Task<NewsletterUser> GetItemAsync(string id) => Task.FromResult(Item!);
        public Task<IList<NewsletterUser>> GetItemsAsync() => Task.FromResult<IList<NewsletterUser>>(Item is null ? [] : [Item]);
        public Task<IList<NewsletterUser>> GetItemsAsync(System.Linq.Expressions.Expression<Func<NewsletterUser, bool>> predicate) => Task.FromResult<IList<NewsletterUser>>(GetItemsAsync().Result.AsQueryable().Where(predicate).ToList());
        public Task UpdateItemAsync(NewsletterUser item) { Item = item; return Task.CompletedTask; }
        public Task<NewsletterUser?> ConsumeConfirmationAsync(string channelId, string tokenHash, DateTime now, CancellationToken cancellationToken = default) => Task.FromResult<NewsletterUser?>(null);
        public Task<NewsletterUser?> ConsumeUnsubscribeAsync(string channelId, string tokenHash, DateTime now, CancellationToken cancellationToken = default) => Task.FromResult<NewsletterUser?>(null);
    }

    private sealed class EmptyNewsletterRepository : INewsletterRepository
    {
        public Task<Newsletter> AddItemAsync(Newsletter item) => Task.FromResult(item);
        public Task DeleteItemAsync(string id) => Task.CompletedTask;
        public Task<Newsletter> GetItemAsync(string id) => Task.FromResult<Newsletter>(null!);
        public Task<IList<Newsletter>> GetItemsAsync() => Task.FromResult<IList<Newsletter>>([]);
        public Task<IList<Newsletter>> GetItemsAsync(System.Linq.Expressions.Expression<Func<Newsletter, bool>> predicate) => Task.FromResult<IList<Newsletter>>([]);
        public Task UpdateItemAsync(Newsletter item) => Task.CompletedTask;
        public Task<Newsletter?> ClaimForSendingAsync(string channelId, string newsletterId, NewsletterState expectedState, DateTime now, DateTime? expectedScheduledAtUtc = null, CancellationToken cancellationToken = default) => Task.FromResult<Newsletter?>(null);
        public Task<IList<Newsletter>> GetDueScheduledAsync(DateTime now, int limit, CancellationToken cancellationToken = default) => Task.FromResult<IList<Newsletter>>([]);
    }

    private sealed class EmptyEventRepository : INewsletterEventRepository
    {
        public Task<NewsletterEvent> AddItemAsync(NewsletterEvent item) => Task.FromResult(item);
        public Task DeleteItemAsync(string id) => Task.CompletedTask;
        public Task<NewsletterEvent> GetItemAsync(string id) => Task.FromResult<NewsletterEvent>(null!);
        public Task<IList<NewsletterEvent>> GetItemsAsync() => Task.FromResult<IList<NewsletterEvent>>([]);
        public Task<IList<NewsletterEvent>> GetItemsAsync(System.Linq.Expressions.Expression<Func<NewsletterEvent, bool>> predicate) => Task.FromResult<IList<NewsletterEvent>>([]);
        public Task UpdateItemAsync(NewsletterEvent item) => Task.CompletedTask;
        public Task RecordClickAsync(string channelId, string newsletterId, string shortLinkCode, DateTime occurredAt, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
