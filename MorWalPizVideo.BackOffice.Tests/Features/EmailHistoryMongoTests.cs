using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Driver;
using MorWalPizVideo.BackOffice.Services;
using MorWalPizVideo.Domain.EmailHistory;

namespace MorWalPizVideo.BackOffice.Tests.Features;

public sealed class EmailHistoryMongoFactAttribute : FactAttribute
{
    public EmailHistoryMongoFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("EMAIL_HISTORY_TEST_MONGO_URI")))
            Skip = "Set EMAIL_HISTORY_TEST_MONGO_URI to an explicitly disposable MongoDB instance.";
    }
}

public sealed class EmailHistoryMongoTests
{
    [EmailHistoryMongoFact]
    public async Task Independent_clients_share_safe_records_indexes_and_expiry_filtering()
    {
        var uri = Environment.GetEnvironmentVariable("EMAIL_HISTORY_TEST_MONGO_URI");
        var client = new MongoClient(uri);
        var databaseName = $"email_history_test_{Guid.NewGuid():N}";
        try
        {
            var first = client.GetDatabase(databaseName);
            var second = new MongoClient(uri).GetDatabase(databaseName);
            var writer = new EmailHistoryService(() => new EmailHistoryRepository(first),
                TimeProvider.System, NullLogger<EmailHistoryService>.Instance);
            var reader = new EmailHistoryRepository(second);
            var indexes = new MongoIndexOperationsService(first);
            var indexKeys = new[] { "emailhistory.expiresat.ttl", "emailhistory.attemptedat.id", "emailhistory.status.purpose.attemptedat" };
            await indexes.ApplyAsync(indexKeys);
            Assert.All(await indexes.AuditAsync(indexKeys), item => Assert.True(item.Exists));
            await Task.WhenAll(Enumerable.Range(0, 5).Select(i => writer.SendAsync(
                new("sender", $"user{i}@example.test", "subject", "safe content", "text",
                    "AccountConfirmation", "ServerAPI", true),
                () => Task.FromResult(true), _ => null)));

            var filter = new EmailHistoryFilter("AcceptedByProvider", "AccountConfirmation", null, null);
            var items = await reader.ListAsync(filter, 1, 3, DateTime.UtcNow, CancellationToken.None);
            Assert.Equal(3, items.Count);
            Assert.All(items, item => Assert.Equal(string.Empty, item.Body));
            Assert.Equal(5, await reader.CountAsync(filter, DateTime.UtcNow, CancellationToken.None));
            var detail = await reader.GetAsync(items[0].Id, DateTime.UtcNow, CancellationToken.None);
            Assert.Equal("safe content", detail!.Body);
            Assert.Null(await reader.GetAsync(items[0].Id, detail.ExpiresAtUtc, CancellationToken.None));
        }
        finally
        {
            await client.DropDatabaseAsync(databaseName);
        }
    }
}
