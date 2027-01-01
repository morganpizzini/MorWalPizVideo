using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using MorWalPizVideo.Domain.Security;
using MorWalPizVideo.Models.Constraints;
using MorWalPizVideo.Server.Models;
using MorWalPizVideo.Models.Models;
using MorWalPizVideo.Domain.Interfaces;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace MorWalPizVideo.Server.Services.Interfaces
{
    public sealed class NewsletterRepository(IMongoDatabase database) : BaseRepository<Newsletter>(database, DbCollections.Newsletters), INewsletterRepository
    {
        public Task<Newsletter?> ClaimForSendingAsync(string channelId, string newsletterId, NewsletterState expectedState, DateTime now, DateTime? expectedScheduledAtUtc = null, CancellationToken cancellationToken = default)
        {
            var filter = Builders<Newsletter>.Filter.And(
                Builders<Newsletter>.Filter.Eq(item => item.Id, newsletterId),
                Builders<Newsletter>.Filter.Eq(item => item.ChannelId, channelId),
                Builders<Newsletter>.Filter.Eq(item => item.State, expectedState));
            if (expectedState == NewsletterState.Scheduled)
                filter &= Builders<Newsletter>.Filter.Eq(item => item.ScheduledAtUtc, expectedScheduledAtUtc);
            var update = Builders<Newsletter>.Update.Set(item => item.State, NewsletterState.Sending);
            return _collection.FindOneAndUpdateAsync(filter, update, new FindOneAndUpdateOptions<Newsletter> { ReturnDocument = ReturnDocument.After }, cancellationToken);
        }

        public async Task<IList<Newsletter>> GetDueScheduledAsync(DateTime now, int limit, CancellationToken cancellationToken = default)
            => await _collection.Find(Builders<Newsletter>.Filter.And(
                Builders<Newsletter>.Filter.Eq(item => item.State, NewsletterState.Scheduled),
                Builders<Newsletter>.Filter.Lte(item => item.ScheduledAtUtc, now)))
                .SortBy(item => item.ScheduledAtUtc).Limit(Math.Clamp(limit, 1, 1000)).ToListAsync(cancellationToken);
    }
    public sealed class NewsletterTemplateRepository(IMongoDatabase database) : BaseRepository<NewsletterTemplate>(database, DbCollections.NewsletterTemplates), INewsletterTemplateRepository;
    public sealed class NewsletterUserRepository(IMongoDatabase database) : BaseRepository<NewsletterUser>(database, DbCollections.NewsletterUsers), INewsletterUserRepository
    {
        public Task<NewsletterUser?> ConsumeConfirmationAsync(string channelId, string tokenHash, DateTime now, CancellationToken cancellationToken = default)
            => ConsumeAsync(channelId, tokenHash, now, true, cancellationToken);

        public Task<NewsletterUser?> ConsumeUnsubscribeAsync(string channelId, string tokenHash, DateTime now, CancellationToken cancellationToken = default)
            => ConsumeAsync(channelId, tokenHash, now, false, cancellationToken);

        private async Task<NewsletterUser?> ConsumeAsync(string channelId, string tokenHash, DateTime now, bool confirmation, CancellationToken cancellationToken)
        {
            var tokenFilter = confirmation
                ? Builders<NewsletterUser>.Filter.And(Builders<NewsletterUser>.Filter.Eq(x => x.ConfirmationTokenHash, tokenHash), Builders<NewsletterUser>.Filter.Gt(x => x.ConfirmationExpiresAt, now))
                : Builders<NewsletterUser>.Filter.And(Builders<NewsletterUser>.Filter.Eq(x => x.UnsubscribeTokenHash, tokenHash), Builders<NewsletterUser>.Filter.Gt(x => x.UnsubscribeExpiresAt, now));
            var filter = Builders<NewsletterUser>.Filter.And(Builders<NewsletterUser>.Filter.Eq(x => x.ChannelId, channelId), tokenFilter);
            var update = confirmation
                ? Builders<NewsletterUser>.Update.Set(x => x.ConfirmationTokenHash, null).Set(x => x.ConfirmationExpiresAt, null).Set(x => x.Status, NewsletterUserStatus.Subscribed)
                : Builders<NewsletterUser>.Update.Set(x => x.UnsubscribeTokenHash, null).Set(x => x.UnsubscribeTokenCiphertext, null).Set(x => x.UnsubscribeExpiresAt, null).Set(x => x.Status, NewsletterUserStatus.Unsubscribed);
            return await _collection.FindOneAndUpdateAsync(filter, update, new FindOneAndUpdateOptions<NewsletterUser> { ReturnDocument = ReturnDocument.Before }, cancellationToken);
        }
    }
    public sealed class NewsletterRecipientRepository(IMongoDatabase database) : BaseRepository<NewsletterRecipient>(database, DbCollections.NewsletterRecipients), INewsletterRecipientRepository, INewsletterRecipientDispatchRepository
    {
        public async Task EnsurePendingAsync(NewsletterRecipient recipient, CancellationToken cancellationToken = default)
        {
            var filter = Builders<NewsletterRecipient>.Filter.And(
                Builders<NewsletterRecipient>.Filter.Eq(x => x.ChannelId, recipient.ChannelId),
                Builders<NewsletterRecipient>.Filter.Eq(x => x.NewsletterId, recipient.NewsletterId),
                Builders<NewsletterRecipient>.Filter.Eq(x => x.NewsletterUserId, recipient.NewsletterUserId));
            var options = new UpdateOptions { IsUpsert = true };
            var update = Builders<NewsletterRecipient>.Update
                .SetOnInsert(x => x.ChannelId, recipient.ChannelId)
                .SetOnInsert(x => x.NewsletterId, recipient.NewsletterId)
                .SetOnInsert(x => x.NewsletterUserId, recipient.NewsletterUserId)
                .SetOnInsert(x => x.Language, recipient.Language)
                .SetOnInsert(x => x.Status, NewsletterRecipientStatus.Pending)
                .SetOnInsert(x => x.IdempotencyKey, recipient.IdempotencyKey);
            await _collection.UpdateOneAsync(filter, update, options, cancellationToken);
        }

        public async Task<IReadOnlyList<NewsletterRecipient>> ClaimBatchAsync(string channelId, string newsletterId, int batchSize, DateTime now, TimeSpan lease, CancellationToken cancellationToken = default)
        {
            var claimed = new List<NewsletterRecipient>();
            var filter = Builders<NewsletterRecipient>.Filter.And(
                Builders<NewsletterRecipient>.Filter.Eq(x => x.ChannelId, channelId),
                Builders<NewsletterRecipient>.Filter.Eq(x => x.NewsletterId, newsletterId),
                Builders<NewsletterRecipient>.Filter.Or(
                    Builders<NewsletterRecipient>.Filter.Eq(x => x.Status, NewsletterRecipientStatus.Pending),
                    Builders<NewsletterRecipient>.Filter.And(
                        Builders<NewsletterRecipient>.Filter.Eq(x => x.Status, NewsletterRecipientStatus.Sending),
                        Builders<NewsletterRecipient>.Filter.Lt(x => x.LastAttemptAt, now - lease))));
            var update = Builders<NewsletterRecipient>.Update
                .Set(x => x.Status, NewsletterRecipientStatus.Sending)
                .Set(x => x.LastAttemptAt, now)
                .Inc(x => x.AttemptCount, 1);
            for (var index = 0; index < batchSize; index++)
            {
                var item = await _collection.FindOneAndUpdateAsync(filter, update, new FindOneAndUpdateOptions<NewsletterRecipient> { ReturnDocument = ReturnDocument.After, Sort = Builders<NewsletterRecipient>.Sort.Ascending(x => x.CreationDateTime) }, cancellationToken);
                if (item is null) break;
                claimed.Add(item);
            }
            return claimed;
        }

        public Task MarkSentAsync(string recipientId, string? providerMessageId, DateTime sentAt, CancellationToken cancellationToken = default) =>
            UpdateStatusAsync(recipientId, NewsletterRecipientStatus.Sent, sentAt, providerMessageId, null, cancellationToken);

        public Task MarkSuppressedAsync(string recipientId, string reason, DateTime suppressedAt, CancellationToken cancellationToken = default) =>
            UpdateStatusAsync(recipientId, NewsletterRecipientStatus.Suppressed, suppressedAt, null, reason, cancellationToken);

        public Task MarkFailedAsync(string recipientId, string reason, bool retryable, DateTime failedAt, CancellationToken cancellationToken = default) =>
            UpdateStatusAsync(recipientId, retryable ? NewsletterRecipientStatus.Pending : NewsletterRecipientStatus.Failed, failedAt, null, reason, cancellationToken);

        private async Task UpdateStatusAsync(string id, NewsletterRecipientStatus status, DateTime at, string? providerMessageId, string? reason, CancellationToken cancellationToken)
        {
            var filter = ObjectId.TryParse(id, out var objectId)
                ? Builders<NewsletterRecipient>.Filter.Eq("_id", objectId)
                : Builders<NewsletterRecipient>.Filter.Eq("_id", id);
            var update = Builders<NewsletterRecipient>.Update.Set(x => x.Status, status).Set(x => x.FailureReason, reason);
            if (providerMessageId is not null) update = update.Set(x => x.ProviderMessageId, providerMessageId);
            if (status == NewsletterRecipientStatus.Sent) update = update.Set(x => x.SentAt, at);
            if (status == NewsletterRecipientStatus.Failed) update = update.Set(x => x.FailedAt, at);
            await _collection.UpdateOneAsync(filter, update, cancellationToken: cancellationToken);
        }
    }
    public sealed class NewsletterEventRepository(IMongoDatabase database) : BaseRepository<NewsletterEvent>(database, DbCollections.NewsletterEvents), INewsletterEventRepository
    {
        public async Task RecordClickAsync(string channelId, string newsletterId, string shortLinkCode, DateTime occurredAt, CancellationToken cancellationToken = default)
        {
            var context = shortLinkCode.Trim().ToLowerInvariant();
            var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"click:{channelId}:{newsletterId}:{context}")))[..24].ToLowerInvariant();
            var filter = Builders<NewsletterEvent>.Filter.Eq(x => x.Id, id);
            var update = Builders<NewsletterEvent>.Update.Inc(x => x.Count, 1).SetOnInsert(x => x.ChannelId, channelId).SetOnInsert(x => x.NewsletterId, newsletterId).SetOnInsert(x => x.Type, NewsletterEventType.Click).SetOnInsert(x => x.OccurredAt, occurredAt).SetOnInsert(x => x.ShortLinkContext, context);
            await _collection.UpdateOneAsync(filter, update, new UpdateOptions { IsUpsert = true }, cancellationToken);
        }
    }

    public class YouTubeContentRepository : BaseRepository<YouTubeContent>, IYouTubeContentRepository
    {
        public YouTubeContentRepository(IMongoDatabase database) : base(database, DbCollections.YouTubeContent)
        {
        }

        protected override YouTubeContent PrepareForPersistence(YouTubeContent item)
            => item with { LatestPublishedAt = item.CalculateLatestPublishedAt() };

        public async Task<bool> UpdateMutableFieldsAsync(YouTubeContent entity)
        {
            var idFilter = ObjectId.TryParse(entity.Id, out var objectId)
                ? Builders<YouTubeContent>.Filter.Eq("_id", objectId)
                : Builders<YouTubeContent>.Filter.Eq("_id", entity.Id);
            var update = Builders<YouTubeContent>.Update.Combine(
                Builders<YouTubeContent>.Update.Set(x => x.Title, entity.Title),
                Builders<YouTubeContent>.Update.Set(x => x.Description, entity.Description),
                Builders<YouTubeContent>.Update.Set(x => x.Url, entity.Url),
                Builders<YouTubeContent>.Update.Set(x => x.ThumbnailVideoId, entity.ThumbnailVideoId),
                Builders<YouTubeContent>.Update.Set(x => x.Categories, entity.Categories),
                Builders<YouTubeContent>.Update.Set(x => x.Tags, entity.Tags),
                Builders<YouTubeContent>.Update.Set(x => x.Images, entity.Images));

            var result = await _collection.UpdateOneAsync(idFilter, update);
            return result.MatchedCount == 1;
        }

        public async Task<VideoReferenceAppendResult> AddVideoReferenceAsync(string matchId, VideoRef videoReference)
        {
            var idFilter = ObjectId.TryParse(matchId, out var objectId)
                ? Builders<YouTubeContent>.Filter.Eq("_id", objectId)
                : Builders<YouTubeContent>.Filter.Eq("_id", matchId);
            var noDuplicateFilter = Builders<YouTubeContent>.Filter.Not(
                Builders<YouTubeContent>.Filter.ElemMatch(
                    x => x.VideoRefs,
                    video => video.YoutubeId == videoReference.YoutubeId));
            // Append and recompute the denormalized ordering field in one atomic update.
            // Recomputing from all references also repairs legacy documents whose aggregate
            // field is missing or still DateTime.MinValue.
            var updatePipeline = PipelineDefinition<YouTubeContent, YouTubeContent>.Create(
            [
                new BsonDocument("$set", new BsonDocument("videoRefs",
                    new BsonDocument("$concatArrays", new BsonArray
                    {
                        new BsonDocument("$ifNull", new BsonArray { "$videoRefs", new BsonArray() }),
                        new BsonArray { videoReference.ToBsonDocument() }
                    }))),
                new BsonDocument("$set", new BsonDocument("latestPublishedAt",
                    CalculateLatestPublishedAtExpression()))
            ]);

            var result = await _collection.UpdateOneAsync(idFilter & noDuplicateFilter, updatePipeline);
            if (result.ModifiedCount == 1)
            {
                return VideoReferenceAppendResult.Added;
            }

            var existingMatch = await GetItemAsync(matchId);
            return existingMatch is null
                ? VideoReferenceAppendResult.NotFound
                : VideoReferenceAppendResult.Duplicate;
        }

        public async Task<bool> RemoveVideoReferenceAsync(string matchId, string youtubeId)
        {
            var idFilter = ObjectId.TryParse(matchId, out var objectId)
                ? Builders<YouTubeContent>.Filter.Eq("_id", objectId)
                : Builders<YouTubeContent>.Filter.Eq("_id", matchId);
            var hasReferenceFilter = Builders<YouTubeContent>.Filter.ElemMatch(
                x => x.VideoRefs,
                video => video.YoutubeId == youtubeId);
            var updatePipeline = PipelineDefinition<YouTubeContent, YouTubeContent>.Create(
            [
                new BsonDocument("$set", new BsonDocument("videoRefs",
                    new BsonDocument("$filter", new BsonDocument
                    {
                        { "input", new BsonDocument("$ifNull", new BsonArray { "$videoRefs", new BsonArray() }) },
                        { "as", "video" },
                        { "cond", new BsonDocument("$ne", new BsonArray { "$$video.youtubeId", youtubeId }) }
                    }))),
                new BsonDocument("$set", new BsonDocument("latestPublishedAt",
                    CalculateLatestPublishedAtExpression()))
            ]);

            var result = await _collection.UpdateOneAsync(idFilter & hasReferenceFilter, updatePipeline);
            return result.ModifiedCount == 1;
        }

        public async Task<bool> RemoveVideoReferenceAsync(string matchId, VideoRef expectedReference)
        {
            var idFilter = ObjectId.TryParse(matchId, out var objectId)
                ? Builders<YouTubeContent>.Filter.Eq("_id", objectId)
                : Builders<YouTubeContent>.Filter.Eq("_id", matchId);
            var expectedFilter = new BsonDocumentFilterDefinition<VideoRef>(expectedReference.ToBsonDocument());
            var hasExpectedReferenceFilter = Builders<YouTubeContent>.Filter.ElemMatch(
                x => x.VideoRefs, expectedFilter);
            var updatePipeline = PipelineDefinition<YouTubeContent, YouTubeContent>.Create(
            [
                new BsonDocument("$set", new BsonDocument("videoRefs",
                    new BsonDocument("$filter", new BsonDocument
                    {
                        { "input", new BsonDocument("$ifNull", new BsonArray { "$videoRefs", new BsonArray() }) },
                        { "as", "video" },
                        { "cond", new BsonDocument("$ne", new BsonArray { "$$video.youtubeId", expectedReference.YoutubeId }) }
                    }))),
                new BsonDocument("$set", new BsonDocument("latestPublishedAt",
                    CalculateLatestPublishedAtExpression()))
            ]);

            var result = await _collection.UpdateOneAsync(idFilter & hasExpectedReferenceFilter, updatePipeline);
            return result.ModifiedCount == 1;
        }

        public async Task<bool> RemoveEmbeddedYouTubeLinksAsync(string matchId)
        {
            var idFilter = ObjectId.TryParse(matchId, out var objectId)
                ? Builders<YouTubeContent>.Filter.Eq("_id", objectId)
                : Builders<YouTubeContent>.Filter.Eq("_id", matchId);
            var update = Builders<YouTubeContent>.Update.PullFilter(
                x => x.ShortLinks,
                link => link.LinkType == LinkType.YouTubeVideo);
            var result = await _collection.UpdateOneAsync(idFilter, update);
            return result.MatchedCount == 1;
        }

        private static BsonDocument CalculateLatestPublishedAtExpression()
        {
            var minDate = BsonDateTime.Create(DateTime.MinValue);
            var publishedDates = new BsonDocument("$map", new BsonDocument
            {
                {
                    "input", new BsonDocument("$filter", new BsonDocument
                    {
                        { "input", new BsonDocument("$ifNull", new BsonArray { "$videoRefs", new BsonArray() }) },
                        { "as", "video" },
                        {
                            "cond", new BsonDocument("$ne", new BsonArray
                            {
                                new BsonDocument("$ifNull", new BsonArray { "$$video.publishedAt", minDate }),
                                minDate
                            })
                        }
                    })
                },
                { "as", "video" },
                { "in", "$$video.publishedAt" }
            });

            return new BsonDocument("$let", new BsonDocument
            {
                { "vars", new BsonDocument("publishedDates", publishedDates) },
                {
                    "in", new BsonDocument("$cond", new BsonArray
                    {
                        new BsonDocument("$gt", new BsonArray
                        {
                            new BsonDocument("$size", "$$publishedDates"),
                            0
                        }),
                        new BsonDocument("$max", "$$publishedDates"),
                        "$creationDateTime"
                    })
                }
            });
        }

        public async Task<IList<VideoPublication>> GetPublicationsAsync(DateTime fromInclusive, DateTime toExclusive, string? channelId = null)
        {
            var filter = Builders<YouTubeContent>.Filter.And(
                    Builders<YouTubeContent>.Filter.Eq(x => x.IsPrivate, false),
                    Builders<YouTubeContent>.Filter.ElemMatch(x => x.VideoRefs,
                        video => video.PublishedAt >= fromInclusive && video.PublishedAt < toExclusive));
            if (!string.IsNullOrWhiteSpace(channelId))
            {
                filter &= Builders<YouTubeContent>.Filter.Or(
                    Builders<YouTubeContent>.Filter.Eq(x => x.OwnerChannelId, channelId),
                    Builders<YouTubeContent>.Filter.ElemMatch(x => x.VideoRefs, video => video.ChannelIds.Contains(channelId)));
            }

            var matches = await _collection.Find(filter)
                .ToListAsync();

            return matches
                .SelectMany(match => match.VideoRefs ?? [])
                .Where(video => video.PublishedAt >= fromInclusive && video.PublishedAt < toExclusive)
                .Select(video => new VideoPublication(video.YoutubeId, video.Title, video.PublishedAt))
                .OrderBy(video => video.PublishedAt)
                .ToList();
        }

        public async Task<IList<YouTubeContent>> GetOwnedAsync(string userId, IList<string> channelIds)
        {
            var filter = Builders<YouTubeContent>.Filter.Eq(x => x.CreatorUserId, userId);
            if (channelIds.Count > 0)
            {
                filter |= Builders<YouTubeContent>.Filter.ElemMatch(
                    x => x.VideoRefs,
                    video => video.ChannelIds.Any(channelIds.Contains));
            }

            return await _collection.Find(filter).ToListAsync();
        }

        public async Task<IList<YouTubeContent>> GetPublicOrderedAsync(bool includePrivate, int skip, int take)
        {
            var safeSkip = Math.Max(0, skip);
            var safeTake = Math.Clamp(take, 1, 200);
            var filter = includePrivate
                ? Builders<YouTubeContent>.Filter.Empty
                : Builders<YouTubeContent>.Filter.Eq(x => x.IsPrivate, false);

            return await _collection
                .Find(filter)
                .SortByDescending(x => x.LatestPublishedAt)
                .ThenByDescending(x => x.CreationDateTime)
                .Skip(safeSkip)
                .Limit(safeTake)
                .ToListAsync();
        }

        public async Task<long> CountPublicAsync(bool includePrivate)
        {
            var filter = includePrivate
                ? Builders<YouTubeContent>.Filter.Empty
                : Builders<YouTubeContent>.Filter.Eq(x => x.IsPrivate, false);
            return await _collection.CountDocumentsAsync(filter);
        }

        public async Task<IList<YouTubeContent>> GetPublicOrderedForChannelAsync(string channelId, int skip, int take)
        {
            var safeSkip = Math.Max(0, skip);
            var safeTake = Math.Clamp(take, 1, 200);
            var filter = Builders<YouTubeContent>.Filter.And(
                Builders<YouTubeContent>.Filter.Eq(x => x.IsPrivate, false),
                Builders<YouTubeContent>.Filter.ElemMatch(x => x.VideoRefs,
                    video => video.ChannelIds.Contains(channelId)));

            return await _collection.Find(filter)
                .SortByDescending(x => x.LatestPublishedAt)
                .ThenByDescending(x => x.CreationDateTime)
                .Skip(safeSkip)
                .Limit(safeTake)
                .ToListAsync();
        }

        public Task<long> CountPublicForChannelAsync(string channelId)
            => _collection.CountDocumentsAsync(Builders<YouTubeContent>.Filter.And(
                Builders<YouTubeContent>.Filter.Eq(x => x.IsPrivate, false),
                Builders<YouTubeContent>.Filter.ElemMatch(x => x.VideoRefs,
                    video => video.ChannelIds.Contains(channelId))));

        public async Task<YouTubeContent?> GetByUrlAsync(string url, bool includePrivate)
        {
            var filter = Builders<YouTubeContent>.Filter.Eq(x => x.Url, url);
            if (!includePrivate)
            {
                filter &= Builders<YouTubeContent>.Filter.Eq(x => x.IsPrivate, false);
            }

            return await _collection.Find(filter).FirstOrDefaultAsync();
        }

        public async Task<IList<YouTubeContent>> GetByIdsAsync(IList<string> ids, bool includePrivate)
        {
            if (ids == null || ids.Count == 0)
            {
                return [];
            }

            var filter = Builders<YouTubeContent>.Filter.In(x => x.Id, ids);
            if (!includePrivate)
            {
                filter &= Builders<YouTubeContent>.Filter.Eq(x => x.IsPrivate, false);
            }

            return await _collection.Find(filter).ToListAsync();
        }
    }
    public class QueryLinkRepository : BaseRepository<QueryLink>, IQueryLinkRepository
    {
        public QueryLinkRepository(IMongoDatabase database) : base(database, DbCollections.QueryLinks)
        {
        }
    }
    public class PublishScheduleRepository : BaseRepository<PublishSchedule>, IPublishScheduleRepository
    {
        public PublishScheduleRepository(IMongoDatabase database) : base(database, DbCollections.PublishSchedules)
        {
        }
    }
    public class PageRepository : BaseRepository<Page>, IPageRepository
    {
        public PageRepository(IMongoDatabase database) : base(database, DbCollections.Pages)
        {
        }

        public async Task<Page?> GetByUrlAsync(string url, string? channelId = null)
        {
            var filter = Builders<Page>.Filter.Eq(x => x.Url, url);
            if (!string.IsNullOrWhiteSpace(channelId))
                filter &= Builders<Page>.Filter.Eq(x => x.ChannelId, channelId);
            return await _collection.Find(filter).FirstOrDefaultAsync();
        }
    }
    public class ChannelNavigationRepository : BaseRepository<ChannelNavigation>, IChannelNavigationRepository
    {
        public ChannelNavigationRepository(IMongoDatabase database) : base(database, DbCollections.ChannelNavigations)
        {
        }

        public async Task<ChannelNavigation?> GetByChannelIdAsync(string channelId)
            => await _collection.Find(x => x.ChannelId == channelId).FirstOrDefaultAsync();
    }
    public class SponsorRepository : BaseRepository<Sponsor>, ISponsorRepository
    {
        public SponsorRepository(IMongoDatabase database) : base(database, DbCollections.Sponsors)
        {
        }
    }
    public sealed class PartnerRepository(IMongoDatabase database)
        : BaseRepository<Partner>(database, DbCollections.Partners), IPartnerRepository
    {
    }
    public sealed class CampaignRepository(IMongoDatabase database)
        : BaseRepository<Campaign>(database, DbCollections.Campaigns), ICampaignRepository
    {
    }
    public class ProductRepository : BaseRepository<Product>, IProductRepository
    {
        public ProductRepository(IMongoDatabase database) : base(database, DbCollections.Products)
        {
        }

        public async Task<IList<Product>> GetPublicOrderedAsync(int skip, int take)
        {
            var safeSkip = Math.Max(0, skip);
            var safeTake = Math.Clamp(take, 1, 500);
            return await _collection
                .Find(_ => true)
                .SortByDescending(x => x.CreationDateTime)
                .Skip(safeSkip)
                .Limit(safeTake)
                .ToListAsync();
        }

            public async Task<IList<Product>> GetPublicOrderedAsync(string channelId, int skip, int take)
            {
                var safeSkip = Math.Max(0, skip);
                var safeTake = Math.Clamp(take, 1, 500);
                return await _collection
                .Find(x => x.ChannelId == channelId)
                .SortByDescending(x => x.CreationDateTime)
                .Skip(safeSkip)
                .Limit(safeTake)
                .ToListAsync();
            }
    }
    public class ProductCategoryRepository : BaseRepository<ProductCategory>, IProductCategoryRepository
    {
        public ProductCategoryRepository(IMongoDatabase database) : base(database, DbCollections.ProductCategories)
        {
        }
    }

    public class CalendarEventRepository : BaseRepository<CalendarEvent>, ICalendarEventRepository
    {
        public CalendarEventRepository(IMongoDatabase database) : base(database, DbCollections.CalendarEvents)
        {
        }

        public new Task<CalendarEvent> AddItemAsync(CalendarEvent entity) => base.AddItemAsync(entity with { Revision = 1 });

        public new async Task UpdateItemAsync(CalendarEvent entity)
        {
            if (await GetItemAsync(entity.Id) is { } existing)
                await new CalendarService(this).UpdateAsync(entity.Id, entity, existing.ChannelId);
        }

        public new async Task DeleteItemAsync(string id)
        {
            if (await GetItemAsync(id) is { } existing)
                await new CalendarService(this).DeleteAsync(id, existing.ChannelId);
        }

        public async Task<bool> ReplaceAsync(CalendarEvent entity, long expectedRevision) =>
            (await _collection.ReplaceOneAsync(RevisionFilter(entity.ChannelId, entity.Id, expectedRevision),
                entity with { Revision = expectedRevision + 1 })).ModifiedCount == 1;

        public async Task<bool> DeleteAsync(string channelId, string id, long expectedRevision) =>
            (await _collection.DeleteOneAsync(RevisionFilter(channelId, id, expectedRevision))).DeletedCount == 1;

        private static FilterDefinition<CalendarEvent> RevisionFilter(string channelId, string id, long revision)
        {
            var filters = Builders<CalendarEvent>.Filter;
            var identity = ObjectId.TryParse(id, out var objectId) ? filters.Eq("_id", objectId) : filters.Eq("_id", id);
            var expected = filters.Eq(entity => entity.Revision, revision);
            if (revision == 0) expected |= filters.Exists("revision", false);
            return identity & filters.Eq(entity => entity.ChannelId, channelId) & expected;
        }

        public async Task<IList<CalendarEvent>> GetRecentAsync(DateTime fromInclusive, int limit)
        {
            var safeLimit = Math.Clamp(limit, 1, 250);
            return await _collection
                .Find(x => x.CreationDateTime >= fromInclusive)
                .SortByDescending(x => x.CreationDateTime)
                .Limit(safeLimit)
                .ToListAsync();
        }
    }

    public class CompilationRepository : BaseRepository<Compilation>, ICompilationRepository
    {
        public CompilationRepository(IMongoDatabase database) : base(database, DbCollections.Compilations)
        {
        }

        public async Task<Compilation?> GetByUrlAsync(string url)
            => await _collection.Find(x => x.Url == url).FirstOrDefaultAsync();
    }

    public class ShortLinkRepository : BaseRepository<ShortLink>, IShortLinkRepository
    {
        public ShortLinkRepository(IMongoDatabase database) : base(database, DbCollections.ShortLinks)
        {
        }

        public async Task<ShortLink?> GetByCodeAsync(string code)
        {
            var normalizedCode = ShortLink.NormalizeCode(code);
            if (string.IsNullOrWhiteSpace(normalizedCode))
            {
                return null;
            }

            var filter = Builders<ShortLink>.Filter.Regex(x => x.Code, new BsonRegularExpression($"^{Regex.Escape(normalizedCode)}$", "i"));
            return await _collection.Find(filter).FirstOrDefaultAsync();
        }

        public async Task<ShortLink> ReplaceByNormalizedCodeAsync(
            ShortLink link,
            CancellationToken cancellationToken = default)
        {
            var normalizedCode = ShortLink.NormalizeCode(link.Code);
            if (string.IsNullOrWhiteSpace(normalizedCode))
                throw new ArgumentException("A short-link code is required.", nameof(link));

            var filter = Builders<ShortLink>.Filter.Regex(
                x => x.Code,
                new BsonRegularExpression($"^{Regex.Escape(normalizedCode)}$", "i"));
            var existing = await _collection.Find(filter).FirstOrDefaultAsync(cancellationToken);
            var replacement = link with
            {
                Id = existing?.Id ?? link.Id,
                Code = normalizedCode
            };
            var options = new FindOneAndReplaceOptions<ShortLink>
            {
                IsUpsert = true,
                ReturnDocument = ReturnDocument.After
            };

            return await _collection.FindOneAndReplaceAsync(filter, replacement, options, cancellationToken)
                ?? replacement;
        }

        public async Task<int> IncrementClicksAsync(string id)
            => await IncrementClicksAsyncCore(id, null, DateTime.UtcNow);

        public async Task<int> IncrementClicksAsync(
            string id,
            ShortLinkRequestCategory category,
            DateTime timestamp)
            => await IncrementClicksAsyncCore(id, category, timestamp);

        private async Task<int> IncrementClicksAsyncCore(
            string id,
            ShortLinkRequestCategory? category,
            DateTime timestamp)
        {
            var filter = ObjectId.TryParse(id, out var objectId)
                ? Builders<ShortLink>.Filter.Eq("_id", objectId)
                : Builders<ShortLink>.Filter.Eq("_id", id);
            var update = Builders<ShortLink>.Update
                .Inc(x => x.ClicksCount, 1)
                .Push(x => x.ClickTimestamps, timestamp);
            if (category is not null)
            {
                update = update.Inc(category.Value switch
                {
                    ShortLinkRequestCategory.SocialPreview => nameof(ShortLink.SocialPreviewRequests),
                    ShortLinkRequestCategory.OtherAutomation => nameof(ShortLink.OtherAutomationRequests),
                    ShortLinkRequestCategory.HumanCandidate => nameof(ShortLink.HumanCandidateRequests),
                    _ => nameof(ShortLink.UnclassifiedRequests)
                }, 1);
            }
            var options = new FindOneAndUpdateOptions<ShortLink> { ReturnDocument = ReturnDocument.After };
            var updated = await _collection.FindOneAndUpdateAsync(filter, update, options);
            return updated?.ClicksCount ?? 0;
        }

        public Task<ShortLink?> GetByCampaignIdAsync(string campaignId)
            => _collection.Find(x => x.LinkType == LinkType.AskCampaign && x.CampaignId == campaignId).FirstOrDefaultAsync();

        public Task<ShortLink> AddArticleShortLinkAsync(ShortLink link) => AddItemAsync(link);
    }

    public sealed class ShortLinkRequestEventRepository(IMongoDatabase database)
        : BaseRepository<ShortLinkRequestEvent>(database, DbCollections.ShortLinkRequestEvents), IShortLinkRequestEventRepository
    {
        public async Task<IList<ShortLinkRequestEvent>> GetByShortLinkIdAsync(
            string shortLinkId,
            DateTime fromInclusive,
            DateTime toExclusive,
            CancellationToken cancellationToken = default)
            => await _collection.Find(eventItem => eventItem.ShortLinkId == shortLinkId &&
                    eventItem.Timestamp >= fromInclusive && eventItem.Timestamp < toExclusive)
                .SortBy(eventItem => eventItem.Timestamp)
                .ToListAsync(cancellationToken);
    }

    public sealed class QuickLinksRepository(IMongoDatabase database)
        : BaseRepository<QuickLinks>(database, DbCollections.QuickLinks), IQuickLinksRepository
    {
        public Task<QuickLinks?> GetByUrlAsync(string url)
            => _collection.Find(entity => entity.Url == QuickLinks.NormalizeUrl(url)).FirstOrDefaultAsync();
    }

    public sealed class ChannelNewsRepository(IMongoDatabase database)
        : BaseRepository<ChannelNews>(database, DbCollections.ChannelNews), IChannelNewsRepository
    {
    }

    public sealed class EditorialProductionCardRepository(IMongoDatabase database)
        : BaseRepository<EditorialProductionCard>(database, DbCollections.EditorialProductionCards), IEditorialProductionCardRepository
    {
    }

    public sealed class GalleryRepository(IMongoDatabase database)
        : BaseRepository<Gallery>(database, DbCollections.Galleries), IGalleryRepository
    {
        public Task<Gallery?> GetBySlugAsync(string channelId, string slug)
            => _collection.Find(item => item.ChannelId == channelId && item.Slug == Gallery.NormalizeSlug(slug)).FirstOrDefaultAsync();

        public async Task<int> IncrementDownloadCountAsync(string id)
        {
            var filter = ObjectId.TryParse(id, out var objectId)
                ? Builders<Gallery>.Filter.Eq("_id", objectId)
                : Builders<Gallery>.Filter.Eq("_id", id);
            var updated = await _collection.FindOneAndUpdateAsync(
                filter,
                Builders<Gallery>.Update.Inc(item => item.DownloadCount, 1),
                new FindOneAndUpdateOptions<Gallery> { ReturnDocument = ReturnDocument.After });
            return updated?.DownloadCount ?? 0;
        }
    }

    public sealed class AskCampaignRepository(IMongoDatabase database)
        : BaseRepository<AskCampaign>(database, DbCollections.AskCampaigns), IAskCampaignRepository
    {
        public Task<AskCampaign?> GetByChannelAndSlugAsync(string channelId, string slug)
            => _collection.Find(x => x.ChannelId == channelId && x.Slug == slug).FirstOrDefaultAsync();

        public async Task<IList<AskCampaign>> GetByChannelIdAsync(string channelId)
            => await _collection.Find(x => x.ChannelId == channelId).ToListAsync();
    }

    public sealed class AskSubmissionRepository(IMongoDatabase database)
        : BaseRepository<AskSubmission>(database, DbCollections.AskSubmissions), IAskSubmissionRepository
    {
        public async Task<IList<AskSubmission>> GetByCampaignIdAsync(string campaignId, int limit = 500)
            => await _collection.Find(x => x.CampaignId == campaignId)
                .SortByDescending(x => x.SubmittedAt).Limit(Math.Clamp(limit, 1, 5000)).ToListAsync();

        public Task<int> CountByCampaignIdAsync(string campaignId)
            => CountAsync(x => x.CampaignId == campaignId);

        public Task<AskSubmission?> GetByIdempotencyKeyAsync(string campaignId, string idempotencyKey)
            => _collection.Find(x => x.CampaignId == campaignId && x.IdempotencyKey == idempotencyKey).FirstOrDefaultAsync();

        public Task<bool> HasRecentDuplicateAsync(string campaignId, string contentHash, DateTime since)
            => _collection.Find(x => x.CampaignId == campaignId && x.ContentHash == contentHash && x.SubmittedAt >= since)
                .Limit(1).AnyAsync();

        public async Task<int> DeleteExpiredAsync(DateTime now)
            => (int)(await _collection.DeleteManyAsync(x => x.RetentionUntil <= now)).DeletedCount;

        private async Task<int> CountAsync(System.Linq.Expressions.Expression<Func<AskSubmission, bool>> predicate)
            => (int)await _collection.CountDocumentsAsync(predicate);
    }

    public sealed class AskReactionRepository(IMongoDatabase database)
        : BaseRepository<AskReaction>(database, DbCollections.AskReactions), IAskReactionRepository
    {
        public Task<bool> ExistsAsync(string submissionId, string fingerprint)
            => _collection.Find(x => x.SubmissionId == submissionId && x.Fingerprint == fingerprint).Limit(1).AnyAsync();

        public Task<int> CountBySubmissionIdAsync(string submissionId)
            => CountAsync(x => x.SubmissionId == submissionId);

        private async Task<int> CountAsync(System.Linq.Expressions.Expression<Func<AskReaction, bool>> predicate)
            => (int)await _collection.CountDocumentsAsync(predicate);
    }

    public sealed class FaqRepository(IMongoDatabase database) : BaseRepository<Faq>(database, DbCollections.Faqs), IFaqRepository
    {
        public async Task<IList<Faq>> GetPublicAsync(string? categoryId = null)
            => await _collection.Find(x => x.Status == FaqLifecycleStatus.Published && (categoryId == null || x.CategoryId == categoryId)).ToListAsync();
    }
    public sealed class FaqCategoryRepository(IMongoDatabase database) : BaseRepository<FaqCategory>(database, DbCollections.FaqCategories), IFaqCategoryRepository { }
    public sealed class FaqAnswerRepository(IMongoDatabase database) : BaseRepository<FaqAnswer>(database, DbCollections.FaqAnswers), IFaqAnswerRepository
    {
        public async Task<IList<FaqAnswer>> GetByFaqIdAsync(string faqId) => await _collection.Find(x => x.FaqId == faqId).ToListAsync();
        public async Task<IList<FaqAnswer>> GetByFaqIdAndChannelIdAsync(string faqId, string channelId) => await _collection.Find(x => x.FaqId == faqId && x.ChannelId == channelId).ToListAsync();
        public async Task<IList<FaqAnswer>> GetByChannelIdAsync(string channelId) => await _collection.Find(x => x.ChannelId == channelId).ToListAsync();
        public async Task<int> IncrementVoteAsync(string id, FaqVoteValue value, int delta)
        {
            var update = value == FaqVoteValue.Helpful
                ? Builders<FaqAnswer>.Update.Inc(x => x.HelpfulVotes, delta)
                : Builders<FaqAnswer>.Update.Inc(x => x.NotHelpfulVotes, delta);
            var result = await _collection.FindOneAndUpdateAsync(x => x.Id == id, update, new FindOneAndUpdateOptions<FaqAnswer> { ReturnDocument = ReturnDocument.After });
            return result is null ? 0 : value == FaqVoteValue.Helpful ? result.HelpfulVotes : result.NotHelpfulVotes;
        }

        public async Task<bool> SetVoteCountsAsync(string id, int helpfulVotes, int notHelpfulVotes)
        {
            var update = Builders<FaqAnswer>.Update
                .Set(x => x.HelpfulVotes, helpfulVotes)
                .Set(x => x.NotHelpfulVotes, notHelpfulVotes);
            var result = await _collection.UpdateOneAsync(x => x.Id == id, update);
            return result.MatchedCount > 0;
        }
    }
    public sealed class FaqCandidateRepository(IMongoDatabase database) : BaseRepository<FaqCandidate>(database, DbCollections.FaqCandidates), IFaqCandidateRepository { }
    public sealed class FaqVoteRepository(IMongoDatabase database) : BaseRepository<FaqVote>(database, DbCollections.FaqVotes), IFaqVoteRepository
    {
        public Task<FaqVote?> GetByAnswerAndUserAsync(string answerId, string userId)
            => _collection.Find(x => x.AnswerId == answerId && x.UserId == userId).FirstOrDefaultAsync();

        public async Task<IReadOnlyList<FaqVoteCountSnapshot>> GetCountsByAnswerIdsAsync(IReadOnlyCollection<string> answerIds)
        {
            if (answerIds.Count == 0) return [];
            var ids = answerIds.ToArray();

            var counts = await _collection.Aggregate()
                .Match(x => ids.Contains(x.AnswerId))
                .Group(x => x.AnswerId, group => new
                {
                    AnswerId = group.Key,
                    HelpfulVotes = group.Count(x => x.Value == FaqVoteValue.Helpful),
                    NotHelpfulVotes = group.Count(x => x.Value == FaqVoteValue.NotHelpful),
                    LatestUpdatedAt = group.Max(x => x.UpdatedAt)
                })
                .ToListAsync();

            return counts.Select(count => new FaqVoteCountSnapshot(
                    count.AnswerId,
                    count.HelpfulVotes,
                    count.NotHelpfulVotes,
                    count.LatestUpdatedAt))
                .ToArray();
        }
    }

    public class ConfigurationRepository : BaseRepository<MorWalPizConfiguration>, IConfigurationRepository
    {
        public ConfigurationRepository(IMongoDatabase database) : base(database, DbCollections.Configurations)
        {
        }
    }
    public class YTChannelRepository : BaseRepository<YTChannel>, IYTChannelRepository
    {
        public YTChannelRepository(IMongoDatabase database) : base(database, DbCollections.Channels)
        {
        }
    }

    public class SponsorApplyRepository : BaseRepository<SponsorApply>, ISponsorApplyRepository
    {
        public SponsorApplyRepository(IMongoDatabase database) : base(database, DbCollections.SponsorApplies)
        {
        }
    }
    public class CategoryRepository : BaseRepository<Category>, ICategoryRepository
    {
        public CategoryRepository(IMongoDatabase database) : base(database, DbCollections.Categories)
        {
        }
    }

    public class CustomFormRepository : BaseRepository<CustomForm>, ICustomFormRepository
    {
        public CustomFormRepository(IMongoDatabase database) : base(database, DbCollections.CustomForms)
        {
        }

        public async Task<IList<CustomForm>> GetActiveAsync(string? channelId = null)
            => (await _collection.Find(x => channelId == null || x.ChannelId == channelId).ToListAsync())
                .Where(x => x.EffectiveLifecycle == CustomFormLifecycle.Online && x.EffectiveAccessMode == CustomFormAccessMode.Direct)
                .ToList();

        public async Task<CustomForm?> GetByUrlAsync(string url, string? channelId = null)
        {
            var escaped = Regex.Escape(url.Trim());
            var filter = Builders<CustomForm>.Filter.Regex(x => x.Url, new BsonRegularExpression($"^{escaped}$", "i"));
            if (channelId is not null)
                filter &= Builders<CustomForm>.Filter.Eq(x => x.ChannelId, channelId);
            return await _collection.Find(filter).FirstOrDefaultAsync();
        }

        public async Task<IList<CustomForm>> GetBatchAsync(string? continuationToken, int batchSize)
        {
            var safeBatchSize = Math.Clamp(batchSize, 1, 200);
            var filter = string.IsNullOrWhiteSpace(continuationToken)
                ? Builders<CustomForm>.Filter.Empty
                : Builders<CustomForm>.Filter.Gt(x => x.Id, continuationToken);

            return await _collection
                .Find(filter)
                .SortBy(x => x.Id)
                .Limit(safeBatchSize)
                .ToListAsync();
        }
    }

    public class SurveyRepository : BaseRepository<Survey>, ISurveyRepository
    {
        public SurveyRepository(IMongoDatabase database) : base(database, DbCollections.Surveys) { }

        public async Task<IList<Survey>> GetEligibleAsync(string channelId, DateTime utcNow)
            => (await _collection.Find(x => x.ChannelId == channelId && x.Lifecycle == SurveyLifecycle.Online && x.FromUtc <= utcNow && x.ToUtc > utcNow).ToListAsync());

        public async Task<Survey?> GetByUrlAsync(string url, string channelId)
            => await _collection.Find(x => x.ChannelId == channelId && x.Url.ToLower() == url.Trim().ToLower()).FirstOrDefaultAsync();

        public Task<bool> ExistsReferencingFormAsync(string formId, string channelId)
            => _collection.Find(x => x.ChannelId == channelId
                && (x.Lifecycle == SurveyLifecycle.Draft || x.Lifecycle == SurveyLifecycle.Online)
                && x.FormIds.Contains(formId)).Limit(1).AnyAsync();
    }

    public class CustomFormResponseRepository : BaseRepository<CustomFormResponseDocument>, ICustomFormResponseRepository
    {
        public CustomFormResponseRepository(IMongoDatabase database) : base(database, DbCollections.CustomFormResponses)
        {
        }

        public async Task<IList<CustomFormResponseDocument>> GetByFormIdAsync(string formId, int limit = 500)
        {
            var safeLimit = Math.Clamp(limit, 1, 5000);
            return await _collection
                .Find(x => x.FormId == formId)
                .SortByDescending(x => x.SubmittedAt)
                .Limit(safeLimit)
                .ToListAsync();
        }

        public async Task<int> CountByFormIdAsync(string formId)
            => (int)await _collection.CountDocumentsAsync(x => x.FormId == formId);

        public async Task<bool> ExistsForFormAsync(string formId)
            => await _collection.Find(x => x.FormId == formId).Limit(1).AnyAsync();

        public async Task<bool> UpsertByFormAndResponseIdAsync(CustomFormResponseDocument item)
        {
            var filter = Builders<CustomFormResponseDocument>.Filter.Eq(x => x.FormId, item.FormId)
                & Builders<CustomFormResponseDocument>.Filter.Eq(x => x.ResponseId, item.ResponseId);
            var update = Builders<CustomFormResponseDocument>.Update
                .Set(x => x.FormId, item.FormId)
                .Set(x => x.ResponseId, item.ResponseId)
                .Set(x => x.SubmittedAt, item.SubmittedAt)
                .Set(x => x.Answers, item.Answers)
                .SetOnInsert(x => x.Id, item.Id)
                .SetOnInsert(x => x.CreationDateTime, item.CreationDateTime);
            var result = await _collection.UpdateOneAsync(filter, update, new UpdateOptions { IsUpsert = true });
            return result.UpsertedId != null;
        }

        public async Task<IList<CustomFormResponseDocument>> ClaimBatchAsync(DateTime now, DateTime leaseUntil, string workerId, int batchSize)
        {
            var safeBatchSize = Math.Clamp(batchSize, 1, 500);
            var claimed = new List<CustomFormResponseDocument>(safeBatchSize);
            var status = Builders<CustomFormResponseDocument>.Filter;
            var eligible = status.Eq(x => x.ProcessingStatus, ResponseProcessingStatus.Pending)
                | status.Exists("processingStatus", false)
                | status.Eq(x => x.ProcessingStatus, ResponseProcessingStatus.Failed)
                | (status.Eq(x => x.ProcessingStatus, ResponseProcessingStatus.Claimed)
                    & status.Lt(x => x.ProcessingLeaseUntil, now));

            for (var index = 0; index < safeBatchSize; index++)
            {
                var item = await _collection.FindOneAndUpdateAsync(
                    eligible,
                    Builders<CustomFormResponseDocument>.Update
                        .Set(x => x.ProcessingStatus, ResponseProcessingStatus.Claimed)
                        .Set(x => x.ProcessingWorkerId, workerId)
                        .Set(x => x.ProcessingLeaseUntil, leaseUntil)
                        .Inc(x => x.ProcessingAttemptCount, 1),
                    new FindOneAndUpdateOptions<CustomFormResponseDocument> { ReturnDocument = ReturnDocument.After });

                if (item is null)
                    break;

                claimed.Add(item);
            }

            return claimed;
        }

        public Task<bool> MarkProcessedAsync(string formId, string responseId, string workerId)
            => UpdateProcessingStateAsync(formId, responseId, workerId, ResponseProcessingStatus.Processed, null);

        public Task<bool> MarkSkippedAsync(string formId, string responseId, string workerId, string reason)
            => UpdateProcessingStateAsync(formId, responseId, workerId, ResponseProcessingStatus.Skipped, reason);

        public Task<bool> MarkFailedAsync(string formId, string responseId, string workerId, string error)
            => UpdateProcessingStateAsync(formId, responseId, workerId, ResponseProcessingStatus.Failed, error);

        private async Task<bool> UpdateProcessingStateAsync(string formId, string responseId, string workerId, ResponseProcessingStatus state, string? error)
        {
            var filter = Builders<CustomFormResponseDocument>.Filter.Eq(x => x.FormId, formId)
                & Builders<CustomFormResponseDocument>.Filter.Eq(x => x.ResponseId, responseId)
                & Builders<CustomFormResponseDocument>.Filter.Eq(x => x.ProcessingStatus, ResponseProcessingStatus.Claimed)
                & Builders<CustomFormResponseDocument>.Filter.Eq(x => x.ProcessingWorkerId, workerId);
            var update = Builders<CustomFormResponseDocument>.Update
                .Set(x => x.ProcessingStatus, state)
                .Set(x => x.ProcessingWorkerId, null)
                .Set(x => x.ProcessingLeaseUntil, null)
                .Set(x => x.ProcessingLastError, error);
            var result = await _collection.UpdateOneAsync(filter, update);
            return result.ModifiedCount == 1;
        }
    }

    public class DigitalProductRepository : BaseRepository<DigitalProduct>, IDigitalProductRepository
    {
        public DigitalProductRepository(IMongoDatabase database) : base(database, DbCollections.DigitalProducts)
        {
        }

        public async Task<IList<DigitalProduct>> GetPublicCatalogAsync(int skip, int take)
        {
            var safeSkip = Math.Max(0, skip);
            var safeTake = Math.Clamp(take, 1, 500);
            return await _collection
                .Find(x => x.IsActive)
                .SortByDescending(x => x.CreationDateTime)
                .Skip(safeSkip)
                .Limit(safeTake)
                .ToListAsync();
        }

        public async Task<IList<DigitalProduct>> GetByCategoryIdAsync(string categoryId, int limit = 500)
        {
            var safeLimit = Math.Clamp(limit, 1, 2000);
            return await _collection
                .Find(x => x.CategoryIds.Contains(categoryId))
                .Limit(safeLimit)
                .ToListAsync();
        }
    }

    public class DigitalProductCategoryRepository : BaseRepository<DigitalProductCategory>, IDigitalProductCategoryRepository
    {
        public DigitalProductCategoryRepository(IMongoDatabase database) : base(database, DbCollections.DigitalProductCategories)
        {
        }

        public async Task<IList<DigitalProductCategory>> GetOrderedAsync(int skip, int take)
        {
            var safeSkip = Math.Max(0, skip);
            var safeTake = Math.Clamp(take, 1, 500);
            return await _collection
                .Find(_ => true)
                .SortBy(x => x.DisplayOrder)
                .Skip(safeSkip)
                .Limit(safeTake)
                .ToListAsync();
        }
    }

    public class CustomerRepository : BaseRepository<Customer>, ICustomerRepository
    {
        public CustomerRepository(IMongoDatabase database) : base(database, DbCollections.Customers)
        {
        }
    }

    public class CartRepository : BaseRepository<Cart>, ICartRepository
    {
        public CartRepository(IMongoDatabase database) : base(database, DbCollections.Carts)
        {
        }
    }

    public class ShopOrderRepository : BaseRepository<ShopOrder>, IShopOrderRepository
    {
        public ShopOrderRepository(IMongoDatabase database) : base(database, DbCollections.ShopOrders) { }

        public Task<ShopOrder?> GetByCustomerAndIdempotencyKeyAsync(string customerId, string idempotencyKey) =>
            _collection.Find(x => x.CustomerId == customerId && x.IdempotencyKey == idempotencyKey).FirstOrDefaultAsync();

        public async Task<IList<ShopOrder>> GetByCustomerIdAsync(string customerId) =>
            await _collection.Find(x => x.CustomerId == customerId).SortByDescending(x => x.CreationDateTime).ToListAsync();
    }

    public class ShopCustomerSessionRepository : BaseRepository<ShopCustomerSession>, IShopCustomerSessionRepository
    {
        public ShopCustomerSessionRepository(IMongoDatabase database) : base(database, DbCollections.ShopCustomerSessions) { }

        public Task<ShopCustomerSession?> GetActiveByTokenHashAsync(string tokenHash, DateTime now) =>
            _collection.Find(x => x.TokenHash == tokenHash && x.RevokedAt == null && x.ExpiresAt > now).FirstOrDefaultAsync();
    }

    public class InsightTopicRepository : BaseRepository<InsightTopic>, IInsightTopicRepository
    {
        public InsightTopicRepository(IMongoDatabase database) : base(database, DbCollections.InsightTopics)
        {
        }
    }

    public class InsightNewsItemRepository : BaseRepository<InsightNewsItem>, IInsightNewsItemRepository
    {
        public InsightNewsItemRepository(IMongoDatabase database) : base(database, DbCollections.InsightNewsItems)
        {
        }
    }

    public class InsightContentPlanRepository : BaseRepository<InsightContentPlan>, IInsightContentPlanRepository
    {
        public InsightContentPlanRepository(IMongoDatabase database) : base(database, DbCollections.InsightContentPlans)
        {
        }
    }

    public class InsightSourceCursorRepository : BaseRepository<InsightSourceCursor>, IInsightSourceCursorRepository
    {
        public InsightSourceCursorRepository(IMongoDatabase database) : base(database, DbCollections.InsightSourceCursors)
        {
        }
    }

    public class InsightCommentAnalysisRunRepository : BaseRepository<InsightCommentAnalysisRun>, IInsightCommentAnalysisRunRepository
    {
        public InsightCommentAnalysisRunRepository(IMongoDatabase database) : base(database, DbCollections.InsightCommentAnalysisRuns)
        {
        }
    }

    public class CompetitionRepository : BaseRepository<Competition>, ICompetitionRepository
    {
        public CompetitionRepository(IMongoDatabase database) : base(database, DbCollections.Competitions)
        {
        }
    }

    public sealed class PublicAccountRepository(IMongoDatabase database)
        : BaseRepository<PublicAccount>(database, DbCollections.PublicAccounts), IPublicAccountRepository
    {
        public Task<PublicAccount?> FindByUsernameAsync(string normalizedUsername, CancellationToken cancellationToken = default) =>
            _collection.Find(item => item.NormalizedUsername == normalizedUsername).FirstOrDefaultAsync(cancellationToken);

        public Task<PublicAccount?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken = default) =>
            _collection.Find(item => item.NormalizedEmail == normalizedEmail).FirstOrDefaultAsync(cancellationToken);

        public Task<PublicAccount?> GetAccountAsync(string accountId, CancellationToken cancellationToken = default) =>
            _collection.Find(item => item.Id == accountId).FirstOrDefaultAsync(cancellationToken);

        public Task<PublicAccount> AddAccountAsync(PublicAccount account, CancellationToken cancellationToken = default) =>
            AddAccountCoreAsync(account, cancellationToken);

        private async Task<PublicAccount> AddAccountCoreAsync(PublicAccount account, CancellationToken cancellationToken)
        {
            await _collection.InsertOneAsync(account, cancellationToken: cancellationToken);
            return account;
        }

        public Task UpdateAccountAsync(PublicAccount account, CancellationToken cancellationToken = default) =>
            _collection.UpdateOneAsync(
                Builders<PublicAccount>.Filter.Eq(item => item.Id, account.Id) &
                Builders<PublicAccount>.Filter.Ne(item => item.IsActive, false),
                Builders<PublicAccount>.Update
                    .Set(item => item.ContactHandles, account.ContactHandles)
                    .Set(item => item.ShareContactsWithAttendees, account.ShareContactsWithAttendees),
                cancellationToken: cancellationToken);

        public async Task<bool> DisableAccountAsync(string accountId, CancellationToken cancellationToken = default)
        {
            var filter = Builders<PublicAccount>.Filter.Eq(item => item.Id, accountId) &
                         Builders<PublicAccount>.Filter.Ne(item => item.IsActive, false);
            var result = await _collection.UpdateOneAsync(
                filter,
                Builders<PublicAccount>.Update.Set(item => item.IsActive, false).Inc(item => item.SecurityVersion, 1),
                cancellationToken: cancellationToken);
            return result.MatchedCount == 1 ||
                   await _collection.Find(item => item.Id == accountId).AnyAsync(cancellationToken);
        }

        public async Task<PublicAccount?> RequestDeletionAsync(
            string accountId,
            string recoveryTokenHash,
            string site,
            int retentionDays,
            DateTime requestedAtUtc,
            CancellationToken cancellationToken = default)
        {
            var filter = Builders<PublicAccount>.Filter.Eq(item => item.Id, accountId) &
                         Builders<PublicAccount>.Filter.Ne(item => item.IsActive, false) &
                         Builders<PublicAccount>.Filter.Eq(item => item.DeletionScheduledAtUtc, null);
            return await _collection.FindOneAndUpdateAsync(
                filter,
                Builders<PublicAccount>.Update
                    .Set(item => item.IsActive, false)
                    .Inc(item => item.SecurityVersion, 1)
                    .Set(item => item.DeletionRequestedAtUtc, requestedAtUtc)
                    .Set(item => item.DeletionScheduledAtUtc, null)
                    .Set(item => item.DeletionRetentionDays, retentionDays)
                    .Set(item => item.DeletionSite, site)
                    .Set(item => item.DeletionNoticeSentAtUtc, null)
                    .Set(item => item.DeletionRecoveryTokenHash, recoveryTokenHash)
                    .Set(item => item.DeletionProcessingLeaseUntilUtc, null)
                    .Set(item => item.DeletionNoticeAttemptCount, 0)
                    .Set(item => item.DeletionNoticeRetryAtUtc, requestedAtUtc)
                    .Set(item => item.DeletionNoticeLeaseUntilUtc, null),
                new FindOneAndUpdateOptions<PublicAccount> { ReturnDocument = ReturnDocument.After },
                cancellationToken);
        }

        public async Task<IReadOnlyList<PublicAccount>> ClaimDeletionNoticesAsync(
            DateTime nowUtc,
            DateTime leaseUntilUtc,
            int limit,
            CancellationToken cancellationToken = default)
        {
            var due = Builders<PublicAccount>.Filter.Eq(item => item.IsActive, false) &
                      Builders<PublicAccount>.Filter.Eq(item => item.DeletionNoticeSentAtUtc, null) &
                      Builders<PublicAccount>.Filter.Ne(item => item.DeletionRecoveryTokenHash, null) &
                      (Builders<PublicAccount>.Filter.Eq(item => item.DeletionNoticeRetryAtUtc, null) |
                       Builders<PublicAccount>.Filter.Lte(item => item.DeletionNoticeRetryAtUtc, nowUtc)) &
                      (Builders<PublicAccount>.Filter.Eq(item => item.DeletionNoticeLeaseUntilUtc, null) |
                       Builders<PublicAccount>.Filter.Lte(item => item.DeletionNoticeLeaseUntilUtc, nowUtc));
            var claimed = new List<PublicAccount>();
            for (var index = 0; index < Math.Clamp(limit, 1, 100); index++)
            {
                var account = await _collection.FindOneAndUpdateAsync(
                    due,
                    Builders<PublicAccount>.Update.Set(item => item.DeletionNoticeLeaseUntilUtc, leaseUntilUtc),
                    new FindOneAndUpdateOptions<PublicAccount>
                    {
                        ReturnDocument = ReturnDocument.After,
                        Sort = Builders<PublicAccount>.Sort.Ascending(item => item.DeletionNoticeRetryAtUtc)
                    },
                    cancellationToken);
                if (account is null)
                    break;
                claimed.Add(account);
            }
            return claimed;
        }

        public async Task<bool> MarkDeletionNoticeSentAsync(
            string accountId,
            DateTime leaseUntilUtc,
            DateTime sentAtUtc,
            CancellationToken cancellationToken = default)
        {
            var account = await _collection.Find(item => item.Id == accountId && !item.IsActive &&
                item.DeletionNoticeSentAtUtc == null &&
                item.DeletionNoticeLeaseUntilUtc == leaseUntilUtc).FirstOrDefaultAsync(cancellationToken);
            if (account?.DeletionRetentionDays is not { } retentionDays)
                return false;
            var result = await _collection.UpdateOneAsync(
                item => item.Id == accountId && !item.IsActive &&
                        item.DeletionNoticeSentAtUtc == null &&
                        item.DeletionNoticeLeaseUntilUtc == leaseUntilUtc,
                Builders<PublicAccount>.Update
                    .Set(item => item.DeletionNoticeSentAtUtc, sentAtUtc)
                    .Set(item => item.DeletionScheduledAtUtc, sentAtUtc.AddDays(Math.Clamp(retentionDays, 1, 365)))
                    .Set(item => item.DeletionNoticeLeaseUntilUtc, null),
                cancellationToken: cancellationToken);
            return result.ModifiedCount == 1;
        }

        public Task ReleaseDeletionNoticeClaimAsync(
            string accountId,
            DateTime leaseUntilUtc,
            DateTime retryAtUtc,
            CancellationToken cancellationToken = default) =>
            _collection.UpdateOneAsync(
                item => item.Id == accountId && item.DeletionNoticeLeaseUntilUtc == leaseUntilUtc &&
                        item.DeletionNoticeSentAtUtc == null,
                Builders<PublicAccount>.Update
                    .Inc(item => item.DeletionNoticeAttemptCount, 1)
                    .Set(item => item.DeletionNoticeRetryAtUtc, retryAtUtc)
                    .Set(item => item.DeletionNoticeLeaseUntilUtc, null),
                cancellationToken: cancellationToken);

        public async Task<bool> CancelDeletionRequestAsync(
            string accountId,
            string recoveryTokenHash,
            CancellationToken cancellationToken = default)
        {
            var result = await _collection.UpdateOneAsync(
                item => item.Id == accountId && !item.IsActive &&
                        item.DeletionRecoveryTokenHash == recoveryTokenHash &&
                        item.DeletionProcessingLeaseUntilUtc == null,
                Builders<PublicAccount>.Update
                    .Set(item => item.IsActive, true)
                    .Inc(item => item.SecurityVersion, 1)
                    .Set(item => item.DeletionRequestedAtUtc, null)
                    .Set(item => item.DeletionScheduledAtUtc, null)
                    .Set(item => item.DeletionNoticeSentAtUtc, null)
                    .Set(item => item.DeletionRetentionDays, null)
                    .Set(item => item.DeletionSite, null)
                    .Set(item => item.DeletionNoticeAttemptCount, 0)
                    .Set(item => item.DeletionNoticeRetryAtUtc, null)
                    .Set(item => item.DeletionNoticeLeaseUntilUtc, null)
                    .Set(item => item.DeletionRecoveryTokenHash, null),
                cancellationToken: cancellationToken);
            return result.ModifiedCount == 1;
        }

        public async Task<bool> RestoreDeletionRequestAsync(
            string accountId,
            string recoveryTokenHash,
            DateTime nowUtc,
            CancellationToken cancellationToken = default)
        {
            var result = await _collection.UpdateOneAsync(
                item => item.Id == accountId && !item.IsActive &&
                        item.DeletionRecoveryTokenHash == recoveryTokenHash &&
                        item.DeletionScheduledAtUtc > nowUtc &&
                        item.DeletionProcessingLeaseUntilUtc == null,
                Builders<PublicAccount>.Update
                    .Set(item => item.IsActive, true)
                    .Inc(item => item.SecurityVersion, 1)
                    .Set(item => item.DeletionRequestedAtUtc, null)
                    .Set(item => item.DeletionScheduledAtUtc, null)
                    .Set(item => item.DeletionNoticeSentAtUtc, null)
                    .Set(item => item.DeletionRetentionDays, null)
                    .Set(item => item.DeletionSite, null)
                    .Set(item => item.DeletionNoticeAttemptCount, 0)
                    .Set(item => item.DeletionNoticeRetryAtUtc, null)
                    .Set(item => item.DeletionNoticeLeaseUntilUtc, null)
                    .Set(item => item.DeletionRecoveryTokenHash, null),
                cancellationToken: cancellationToken);
            return result.ModifiedCount == 1;
        }

        public async Task<PublicAccount?> StartAdministrativeDeletionAsync(
            string accountId,
            DateTime nowUtc,
            CancellationToken cancellationToken = default)
        {
            var account = await GetAccountAsync(accountId, cancellationToken);
            if (account is null)
                return null;

            var leaseUntilUtc = nowUtc.AddHours(2);
            var updated = await _collection.FindOneAndUpdateAsync(
                Builders<PublicAccount>.Filter.Eq(item => item.Id, accountId) &
                (Builders<PublicAccount>.Filter.Eq(item => item.DeletionProcessingLeaseUntilUtc, null) |
                 Builders<PublicAccount>.Filter.Lte(item => item.DeletionProcessingLeaseUntilUtc, nowUtc)),
                Builders<PublicAccount>.Update
                    .Set(item => item.IsActive, false)
                    .Inc(item => item.SecurityVersion, account.IsActive ? 1 : 0)
                    .Set(item => item.DeletionRequestedAtUtc, nowUtc)
                    .Set(item => item.DeletionScheduledAtUtc, nowUtc)
                    .Set(item => item.DeletionNoticeSentAtUtc, nowUtc)
                    .Set(item => item.DeletionRetentionDays, null)
                    .Set(item => item.DeletionSite, null)
                    .Set(item => item.DeletionRecoveryTokenHash, null)
                    .Set(item => item.DeletionNoticeRetryAtUtc, null)
                    .Set(item => item.DeletionNoticeLeaseUntilUtc, null)
                    .Set(item => item.DeletionProcessingLeaseUntilUtc, leaseUntilUtc),
                new FindOneAndUpdateOptions<PublicAccount> { ReturnDocument = ReturnDocument.After },
                cancellationToken);
            return updated;
        }

        public async Task<IReadOnlyList<PublicAccount>> ClaimDueDeletionRequestsAsync(
            DateTime nowUtc,
            DateTime leaseUntilUtc,
            int limit,
            CancellationToken cancellationToken = default)
        {
            var due = Builders<PublicAccount>.Filter.Eq(item => item.IsActive, false) &
                      Builders<PublicAccount>.Filter.Lte(item => item.DeletionScheduledAtUtc, nowUtc) &
                      Builders<PublicAccount>.Filter.Ne(item => item.DeletionNoticeSentAtUtc, null) &
                      (Builders<PublicAccount>.Filter.Eq(item => item.DeletionProcessingLeaseUntilUtc, null) |
                       Builders<PublicAccount>.Filter.Lte(item => item.DeletionProcessingLeaseUntilUtc, nowUtc));
            var claimed = new List<PublicAccount>();
            for (var index = 0; index < Math.Clamp(limit, 1, 100); index++)
            {
                var account = await _collection.FindOneAndUpdateAsync(
                    due,
                    Builders<PublicAccount>.Update.Set(item => item.DeletionProcessingLeaseUntilUtc, leaseUntilUtc),
                    new FindOneAndUpdateOptions<PublicAccount>
                    {
                        ReturnDocument = ReturnDocument.After,
                        Sort = Builders<PublicAccount>.Sort.Ascending(item => item.DeletionScheduledAtUtc)
                    },
                    cancellationToken);
                if (account is null)
                    break;
                claimed.Add(account);
            }
            return claimed;
        }

        public Task ReleaseDeletionClaimAsync(
            string accountId,
            DateTime leaseUntilUtc,
            CancellationToken cancellationToken = default) =>
            _collection.UpdateOneAsync(
                item => item.Id == accountId && item.DeletionProcessingLeaseUntilUtc == leaseUntilUtc,
                Builders<PublicAccount>.Update.Set(item => item.DeletionProcessingLeaseUntilUtc, null),
                cancellationToken: cancellationToken);

        public async Task<bool> CompleteAccountDeletionAsync(
            string accountId,
            CancellationToken cancellationToken = default)
        {
            var account = await _collection.Find(item => item.Id == accountId && !item.IsActive &&
                item.DeletionProcessingLeaseUntilUtc != null).FirstOrDefaultAsync(cancellationToken);
            if (account is null)
                return false;
            await database.GetCollection<PublicAccountSession>(DbCollections.PublicAccountSessions)
                .DeleteManyAsync(item => item.AccountId == accountId, cancellationToken);
            var result = await _collection.DeleteOneAsync(
                item => item.Id == accountId && !item.IsActive &&
                        item.DeletionProcessingLeaseUntilUtc != null,
                cancellationToken);
            return result.DeletedCount == 1;
        }

        public Task UpdateProfileAsync(
            string accountId,
            string email,
            string normalizedEmail,
            string displayName,
            CancellationToken cancellationToken = default) =>
            UpdateProfileCoreAsync(accountId, email, normalizedEmail, displayName, cancellationToken);

        private Task UpdateProfileCoreAsync(string accountId, string email, string normalizedEmail, string displayName, CancellationToken cancellationToken)
        {
            var fields = new BsonDocument
            {
                ["email"] = new BsonDocument("$literal", email),
                ["normalizedEmail"] = new BsonDocument("$literal", normalizedEmail),
                ["displayName"] = new BsonDocument("$literal", displayName)
            };
            foreach (var field in new[] { "emailConfirmedAtUtc", "confirmedEmail", "confirmationTokenHash", "confirmationExpiresAtUtc", "resetTokenHash", "resetExpiresAtUtc", "resetSecurityVersion" })
                fields[field] = new BsonDocument("$cond", new BsonArray
                {
                    new BsonDocument("$eq", new BsonArray { "$normalizedEmail", new BsonDocument("$literal", normalizedEmail) }),
                    $"${field}", BsonNull.Value
                });
            return _collection.UpdateOneAsync(item => item.Id == accountId,
                new PipelineUpdateDefinition<PublicAccount>(new[] { new BsonDocument("$set", fields) }),
                cancellationToken: cancellationToken);
        }

        public async Task<bool> IssueMailTokenAsync(string accountId, string normalizedEmail, int securityVersion,
            PublicAccountMailPurpose purpose, string tokenHash, DateTime expiresAtUtc, DateTime now, bool onlyIfExpired,
            CancellationToken cancellationToken = default)
        {
            var filter = Builders<PublicAccount>.Filter.Where(item => item.Id == accountId &&
                item.IsActive && item.NormalizedEmail == normalizedEmail && item.SecurityVersion == securityVersion);
            var update = purpose == PublicAccountMailPurpose.PasswordReset
                ? Builders<PublicAccount>.Update.Set(item => item.ResetTokenHash, tokenHash)
                    .Set(item => item.ResetExpiresAtUtc, expiresAtUtc).Set(item => item.ResetSecurityVersion, securityVersion)
                : Builders<PublicAccount>.Update.Set(item => item.ConfirmationTokenHash, tokenHash)
                    .Set(item => item.ConfirmationExpiresAtUtc, expiresAtUtc);
            if (onlyIfExpired)
                filter &= Builders<PublicAccount>.Filter.Eq(item => item.ConfirmationTokenHash, null) |
                          Builders<PublicAccount>.Filter.Lte(item => item.ConfirmationExpiresAtUtc, now);
            var result = await _collection.UpdateOneAsync(filter, update, cancellationToken: cancellationToken);
            return result.ModifiedCount == 1;
        }

        public async Task<bool> ConsumeMailTokenAsync(string accountId, string normalizedEmail, int securityVersion,
            PublicAccountMailPurpose purpose, string tokenHash, DateTime now, string? passwordHash, string? salt,
            CancellationToken cancellationToken = default)
        {
            var filter = Builders<PublicAccount>.Filter.Where(item => item.Id == accountId &&
                item.IsActive && item.NormalizedEmail == normalizedEmail && item.SecurityVersion == securityVersion);
            UpdateDefinition<PublicAccount> update;
            if (purpose == PublicAccountMailPurpose.PasswordReset)
            {
                if (passwordHash is null || salt is null) throw new ArgumentException("A reset requires a password hash and salt.");
                filter &= Builders<PublicAccount>.Filter.Where(item => item.ResetTokenHash == tokenHash &&
                    item.ResetExpiresAtUtc > now && item.ResetSecurityVersion == securityVersion);
                update = Builders<PublicAccount>.Update.Set(item => item.PasswordHash, passwordHash)
                    .Set(item => item.Salt, salt).Inc(item => item.SecurityVersion, 1)
                    .Unset(item => item.ResetTokenHash).Unset(item => item.ResetExpiresAtUtc).Unset(item => item.ResetSecurityVersion);
            }
            else
            {
                filter &= Builders<PublicAccount>.Filter.Where(item => item.ConfirmationTokenHash == tokenHash &&
                    item.ConfirmationExpiresAtUtc > now);
                update = Builders<PublicAccount>.Update.Set(item => item.EmailConfirmedAtUtc, now)
                    .Set(item => item.ConfirmedEmail, normalizedEmail)
                    .Unset(item => item.ConfirmationTokenHash).Unset(item => item.ConfirmationExpiresAtUtc);
            }
            var result = await _collection.UpdateOneAsync(filter, update, cancellationToken: cancellationToken);
            return result.ModifiedCount == 1;
        }

        public async Task<int> AdvanceWorkshopCapabilityGuideSeenVersionAsync(
            string accountId,
            int version,
            CancellationToken cancellationToken = default)
        {
            await _collection.UpdateOneAsync(
                item => item.Id == accountId,
                Builders<PublicAccount>.Update.Max(item => item.WorkshopCapabilityGuideSeenVersion, version),
                cancellationToken: cancellationToken);
            return (await GetAccountAsync(accountId, cancellationToken))!.WorkshopCapabilityGuideSeenVersion;
        }

        public async Task<IReadOnlyList<PublicAccount>> ListAccountsAsync(string? search, int page, int pageSize, CancellationToken cancellationToken = default)
        {
            var filter = string.IsNullOrWhiteSpace(search)
                ? Builders<PublicAccount>.Filter.Empty
                : Builders<PublicAccount>.Filter.Regex(item => item.Username, new BsonRegularExpression(Regex.Escape(search.Trim()), "i")) |
                  Builders<PublicAccount>.Filter.Regex(item => item.DisplayName, new BsonRegularExpression(Regex.Escape(search.Trim()), "i"));
            var accounts = await _collection.Find(filter).ToListAsync(cancellationToken);
            return accounts
                .OrderBy(item => item.Username, StringComparer.OrdinalIgnoreCase)
                .Skip((Math.Clamp(page, 1, 10000) - 1) * Math.Clamp(pageSize, 1, 50))
                .Take(Math.Clamp(pageSize, 1, 50))
                .ToArray();
        }

        public Task<long> CountAccountsAsync(string? search, CancellationToken cancellationToken = default)
        {
            var filter = string.IsNullOrWhiteSpace(search)
                ? Builders<PublicAccount>.Filter.Empty
                : Builders<PublicAccount>.Filter.Regex(item => item.Username, new BsonRegularExpression(Regex.Escape(search.Trim()), "i")) |
                  Builders<PublicAccount>.Filter.Regex(item => item.DisplayName, new BsonRegularExpression(Regex.Escape(search.Trim()), "i"));
            return _collection.CountDocumentsAsync(filter, cancellationToken: cancellationToken);
        }

        public Task<PublicAccountSession> AddSessionAsync(PublicAccountSession session, CancellationToken cancellationToken = default) =>
            AddSessionCoreAsync(session, cancellationToken);

        private async Task<PublicAccountSession> AddSessionCoreAsync(PublicAccountSession session, CancellationToken cancellationToken)
        {
            await _sessionCollection.InsertOneAsync(session, cancellationToken: cancellationToken);
            return session;
        }

        public Task<PublicAccountSession?> FindActiveSessionAsync(string tokenHash, DateTime now, CancellationToken cancellationToken = default) =>
            _sessionCollection.Find(item => item.TokenHash == tokenHash && item.RevokedAt == null && item.ExpiresAt > now)
                .FirstOrDefaultAsync(cancellationToken);

        public Task RevokeSessionAsync(string tokenHash, DateTime revokedAt, CancellationToken cancellationToken = default) =>
            _sessionCollection.UpdateOneAsync(
                item => item.TokenHash == tokenHash && item.RevokedAt == null,
                Builders<PublicAccountSession>.Update.Set(item => item.RevokedAt, revokedAt),
                cancellationToken: cancellationToken);

        private IMongoCollection<PublicAccountSession> _sessionCollection =>
            database.GetCollection<PublicAccountSession>(DbCollections.PublicAccountSessions);
    }

    public sealed class FeedbackRepository(IMongoDatabase database)
        : BaseRepository<Feedback>(database, DbCollections.Feedback), IFeedbackRepository
    {
        public Task<Feedback?> GetAsync(string id, DateTime now, CancellationToken cancellationToken = default) =>
            _collection.Find(item => item.Id == id && item.ExpiresAtUtc > now).FirstOrDefaultAsync(cancellationToken);
        public Task<Feedback?> FindByRequestIdAsync(string requestId, CancellationToken cancellationToken = default) =>
            _collection.Find(item => item.RequestId == requestId).FirstOrDefaultAsync(cancellationToken);
        public Task<Feedback> AddAsync(Feedback feedback, CancellationToken cancellationToken = default) => AddItemAsync(feedback);

        public async Task<(Feedback Feedback, bool Created)> AddSystemDiagnosticAsync(
            Feedback feedback, DateTime now, CancellationToken cancellationToken = default)
        {
            var key = feedback.DiagnosticDeduplicationKey;
            if (feedback.Source != FeedbackSources.System || string.IsNullOrWhiteSpace(key))
                throw new ArgumentException("A system diagnostic deduplication key is required.", nameof(feedback));

            var filters = Builders<Feedback>.Filter;
            var matchingKey = filters.Eq(item => item.DiagnosticDeduplicationKey, key);
            var activeKey = matchingKey & filters.Gt(item => item.ExpiresAtUtc, now);
            var existing = await _collection.Find(activeKey).FirstOrDefaultAsync(cancellationToken);
            if (existing is not null)
                return (existing, false);

            await _collection.DeleteManyAsync(
                matchingKey & filters.Lte(item => item.ExpiresAtUtc, now),
                cancellationToken);

            try
            {
                await _collection.InsertOneAsync(feedback, cancellationToken: cancellationToken);
                return (feedback, true);
            }
            catch (MongoWriteException exception) when (exception.WriteError?.Code == 11000)
            {
                existing = await _collection.Find(activeKey).FirstOrDefaultAsync(cancellationToken);
                if (existing is not null)
                    return (existing, false);

                throw;
            }
        }

        public async Task<IReadOnlyList<Feedback>> ListAsync(FeedbackStatus? status, string? application, int page, int pageSize, DateTime now, CancellationToken cancellationToken = default)
        {
            var filter = Builders<Feedback>.Filter.Gt(item => item.ExpiresAtUtc, now);
            if (status.HasValue) filter &= Builders<Feedback>.Filter.Eq(item => item.Status, status.Value);
            if (!string.IsNullOrWhiteSpace(application)) filter &= Builders<Feedback>.Filter.Eq(item => item.Application, application);
            return await _collection.Find(filter).SortByDescending(item => item.CreationDateTime).ThenByDescending(item => item.Id)
                .Skip((page - 1) * pageSize).Limit(pageSize).ToListAsync(cancellationToken);
        }

        public Task<long> CountAsync(FeedbackStatus? status, string? application, DateTime now, CancellationToken cancellationToken = default)
        {
            var filter = Builders<Feedback>.Filter.Gt(item => item.ExpiresAtUtc, now);
            if (status.HasValue) filter &= Builders<Feedback>.Filter.Eq(item => item.Status, status.Value);
            if (!string.IsNullOrWhiteSpace(application)) filter &= Builders<Feedback>.Filter.Eq(item => item.Application, application);
            return _collection.CountDocumentsAsync(filter, cancellationToken: cancellationToken);
        }

        public async Task<IReadOnlyList<Feedback>> ListForReporterAsync(
            string reporterAccountId, int page, int pageSize, DateTime now, CancellationToken cancellationToken = default)
        {
            var filter = Builders<Feedback>.Filter.And(
                Builders<Feedback>.Filter.Eq(item => item.ReporterAccountId, reporterAccountId),
                Builders<Feedback>.Filter.Eq(item => item.Application, "Workshop"),
                Builders<Feedback>.Filter.Gt(item => item.ExpiresAtUtc, now));
            return await _collection.Find(filter)
                .SortByDescending(item => item.CreationDateTime).ThenByDescending(item => item.Id)
                .Skip((page - 1) * pageSize).Limit(pageSize).ToListAsync(cancellationToken);
        }

        public Task<long> CountForReporterAsync(
            string reporterAccountId, DateTime now, CancellationToken cancellationToken = default)
        {
            var filter = Builders<Feedback>.Filter.And(
                Builders<Feedback>.Filter.Eq(item => item.ReporterAccountId, reporterAccountId),
                Builders<Feedback>.Filter.Eq(item => item.Application, "Workshop"),
                Builders<Feedback>.Filter.Gt(item => item.ExpiresAtUtc, now));
            return _collection.CountDocumentsAsync(filter, cancellationToken: cancellationToken);
        }

        public Task<long> CountUnreadForReporterAsync(
            string reporterAccountId, DateTime now, CancellationToken cancellationToken = default)
        {
            var revisionAdvanced = new BsonDocumentFilterDefinition<Feedback>(new BsonDocument("$expr",
                new BsonDocument("$gt", new BsonArray
                {
                    new BsonDocument("$ifNull", new BsonArray { "$revision", 1 }),
                    new BsonDocument("$ifNull", new BsonArray { "$seenRevision", 1 })
                })));
            var filter = Builders<Feedback>.Filter.And(
                Builders<Feedback>.Filter.Eq(item => item.ReporterAccountId, reporterAccountId),
                Builders<Feedback>.Filter.Eq(item => item.Application, "Workshop"),
                Builders<Feedback>.Filter.Gt(item => item.ExpiresAtUtc, now),
                revisionAdvanced);
            return _collection.CountDocumentsAsync(filter, cancellationToken: cancellationToken);
        }

        public async Task<bool> AcknowledgeSeenRevisionAsync(
            string id, string reporterAccountId, long displayedRevision, DateTime now, CancellationToken cancellationToken = default)
        {
            var displayedRevisionExists = new BsonDocumentFilterDefinition<Feedback>(new BsonDocument("$expr",
                new BsonDocument("$gte", new BsonArray
                {
                    new BsonDocument("$ifNull", new BsonArray { "$revision", 1 }),
                    displayedRevision
                })));
            var filter = Builders<Feedback>.Filter.And(
                Builders<Feedback>.Filter.Eq(item => item.Id, id),
                Builders<Feedback>.Filter.Eq(item => item.ReporterAccountId, reporterAccountId),
                Builders<Feedback>.Filter.Eq(item => item.Application, "Workshop"),
                Builders<Feedback>.Filter.Gt(item => item.ExpiresAtUtc, now),
                displayedRevisionExists);
            var update = Builders<Feedback>.Update.Max(item => item.SeenRevision, displayedRevision);
            var result = await _collection.UpdateOneAsync(filter, update, cancellationToken: cancellationToken);
            return result.ModifiedCount == 1;
        }

        public async Task<bool> UpdateStatusAsync(string id, FeedbackStatus status, long expectedRevision, DateTime updatedAtUtc, string? actorId, string? actorUsername, CancellationToken cancellationToken = default)
        {
            var filter = Builders<Feedback>.Filter.And(Builders<Feedback>.Filter.Eq(item => item.Id, id), Builders<Feedback>.Filter.Eq(item => item.Revision, expectedRevision), Builders<Feedback>.Filter.Gt(item => item.ExpiresAtUtc, updatedAtUtc));
            var changedStatus = filter & Builders<Feedback>.Filter.Ne(item => item.Status, status);
            var result = await _collection.UpdateOneAsync(changedStatus, Builders<Feedback>.Update.Set(item => item.Status, status)
                .Set(item => item.UpdatedAtUtc, updatedAtUtc).Set(item => item.UpdatedByAccountId, actorId)
                .Set(item => item.UpdatedByUsername, actorUsername).Inc(item => item.Revision, 1), cancellationToken: cancellationToken);
            if (result.ModifiedCount == 1) return true;
            return await _collection.Find(filter & Builders<Feedback>.Filter.Eq(item => item.Status, status))
                .AnyAsync(cancellationToken);
        }

        public async Task<bool> DeleteAsync(string id, DateTime now, CancellationToken cancellationToken = default) =>
            (await _collection.DeleteOneAsync(item => item.Id == id && item.ExpiresAtUtc > now, cancellationToken)).DeletedCount == 1;
    }

    public class UserRepository : BaseRepository<User>, IUserRepository
    {
        public UserRepository(IMongoDatabase database) : base(database, DbCollections.Users)
        {
        }

        public async Task<User?> FindByUsernameAsync(string username)
        {
            var filter = Builders<User>.Filter.Eq(u => u.Username, username);
            return await _collection.Find(filter).FirstOrDefaultAsync();
        }

        public async Task<User?> FindByEmailAsync(string email)
        {
            var filter = Builders<User>.Filter.Eq(u => u.Email, email);
            return await _collection.Find(filter).FirstOrDefaultAsync();
        }

        public async Task<User?> AuthenticateAsync(string username, string password)
        {
            var user = await FindByUsernameAsync(username) ?? await FindByEmailAsync(username);

            if (user == null)
                return null;

            // Verify password
            if (!VerifyPassword(password, user.PasswordHash, user.Salt))
                return null;

            return user;
        }

        public static bool VerifyPassword(string password, string hash, string salt)
        {
            return PasswordHashing.VerifyPassword(password, hash, salt);
        }

        public static string HashPassword(string password, out string salt)
        {
            return PasswordHashing.HashPassword(password, out salt);
        }

        public async Task<ScriptStudioQuotaConsumption> ConsumeScriptStudioQuotaAsync(string userId, string period, CancellationToken cancellationToken = default)
        {
            var idFilter = Builders<User>.Filter.Eq(x => x.Id, userId);
            var resetFilter = idFilter & Builders<User>.Filter.Gt(x => x.ScriptStudioMonthlyQuota, 0) &
                Builders<User>.Filter.Ne(x => x.ScriptStudioQuotaPeriod, period);
            var reset = await _collection.FindOneAndUpdateAsync(
                resetFilter,
                Builders<User>.Update.Set(x => x.ScriptStudioQuotaPeriod, period).Set(x => x.ScriptStudioQuotaUsed, 1),
                new FindOneAndUpdateOptions<User> { ReturnDocument = ReturnDocument.Before }, cancellationToken);
            if (reset is not null)
                return new(true, reset.ScriptStudioMonthlyQuota, 0, 1, period);

            var current = await _collection.FindOneAndUpdateAsync(
                idFilter & Builders<User>.Filter.Eq(x => x.ScriptStudioQuotaPeriod, period) &
                new BsonDocument("$expr", new BsonDocument("$lt", new BsonArray { "$scriptStudioQuotaUsed", "$scriptStudioMonthlyQuota" })),
                Builders<User>.Update.Inc(x => x.ScriptStudioQuotaUsed, 1),
                new FindOneAndUpdateOptions<User> { ReturnDocument = ReturnDocument.Before }, cancellationToken);
            return current is null
                ? CreateQuotaDeniedOutcome(await GetItemAsync(userId), period)
                : new(true, current.ScriptStudioMonthlyQuota, current.ScriptStudioQuotaUsed, current.ScriptStudioQuotaUsed + 1, period);
        }

        private static ScriptStudioQuotaConsumption CreateQuotaDeniedOutcome(User? user, string period)
        {
            var used = user?.ScriptStudioQuotaPeriod == period ? user.ScriptStudioQuotaUsed : 0;
            return new(false, user?.ScriptStudioMonthlyQuota ?? 0, used, used, period);
        }
    }
    public sealed class ScriptStudioRepository(IMongoDatabase database) : BaseRepository<ScriptStudioChannelData>(database, DbCollections.ScriptStudio), IScriptStudioRepository
    {
        public Task<ScriptStudioChannelData?> GetByChannelIdAsync(string channelId, CancellationToken cancellationToken = default)
            => _collection.Find(x => x.ChannelId == channelId).FirstOrDefaultAsync(cancellationToken);

        public async Task<ScriptStudioChannelData> UpsertAsync(ScriptStudioChannelData item, CancellationToken cancellationToken = default)
        {
            await _collection.ReplaceOneAsync(x => x.ChannelId == item.ChannelId, item, new ReplaceOptions { IsUpsert = true }, cancellationToken);
            return item;
        }
    }

    public sealed class ScriptStudioGlobalPromptRepository(IMongoDatabase database) : BaseRepository<ScriptStudioGlobalPrompt>(database, DbCollections.ScriptStudioGlobalPrompt), IScriptStudioGlobalPromptRepository
    {
        public Task<ScriptStudioGlobalPrompt?> GetCurrentAsync(CancellationToken cancellationToken = default)
            => _collection.Find(Builders<ScriptStudioGlobalPrompt>.Filter.Empty).FirstOrDefaultAsync(cancellationToken);

        public async Task<ScriptStudioGlobalPrompt> SaveAsync(ScriptStudioGlobalPrompt item, CancellationToken cancellationToken = default)
        {
            await _collection.ReplaceOneAsync(x => x.Id == item.Id, item, new ReplaceOptions { IsUpsert = true }, cancellationToken);
            return item;
        }
    }

    public sealed class ScriptStudioAuditRepository(IMongoDatabase database) : BaseRepository<ScriptStudioAuditEvent>(database, DbCollections.ScriptStudioAudit), IScriptStudioAuditRepository
    {
        public async Task DeleteExpiredAsync(DateTime utcNow, CancellationToken cancellationToken = default)
            => await _collection.DeleteManyAsync(x => x.ExpiresAtUtc <= utcNow, cancellationToken);
    }
    public class UserGroupRepository : BaseRepository<UserGroup>, IUserGroupRepository
    {
        public UserGroupRepository(IMongoDatabase database) : base(database, DbCollections.UserGroups)
        {
        }

        public async Task<UserGroup?> GetByCodeAsync(string code)
        {
            var normalizedCode = code.Trim().ToLowerInvariant();
            return await _collection.Find(group => group.Code.ToLower() == normalizedCode).FirstOrDefaultAsync();
        }

        public async Task<IList<UserGroup>> GetByIdsAsync(IList<string> groupIds)
        {
            if (groupIds.Count == 0)
            {
                return [];
            }

            return await _collection.Find(group => groupIds.Contains(group.Id)).ToListAsync();
        }
    }

    public class ImpersonationGrantRepository : BaseRepository<ImpersonationGrant>, IImpersonationGrantRepository
    {
        public ImpersonationGrantRepository(IMongoDatabase database) : base(database, DbCollections.ImpersonationGrants)
        {
        }

        public Task<ImpersonationGrant?> GetByHashAsync(string grantHash)
            => _collection.Find(x => x.GrantHash == grantHash).FirstOrDefaultAsync();

        public Task<ImpersonationGrant?> RedeemAsync(string grantHash, string sessionId, DateTime redeemedAt)
        {
            var filter = Builders<ImpersonationGrant>.Filter.And(
                Builders<ImpersonationGrant>.Filter.Eq(x => x.GrantHash, grantHash),
                Builders<ImpersonationGrant>.Filter.Eq(x => x.RedeemedAt, null),
                Builders<ImpersonationGrant>.Filter.Gt(x => x.ExpiresAt, redeemedAt));
            var update = Builders<ImpersonationGrant>.Update
                .Set(x => x.RedeemedAt, redeemedAt)
                .Set(x => x.SessionId, sessionId);
            return _collection.FindOneAndUpdateAsync(
                filter,
                update,
                new FindOneAndUpdateOptions<ImpersonationGrant> { ReturnDocument = ReturnDocument.After });
        }
    }

    public class ImpersonationSessionRepository : BaseRepository<ImpersonationSession>, IImpersonationSessionRepository
    {
        public ImpersonationSessionRepository(IMongoDatabase database) : base(database, DbCollections.ImpersonationSessions)
        {
        }

        public Task<ImpersonationSession?> GetByHashAsync(string sessionHash)
            => _collection.Find(x => x.SessionHash == sessionHash).FirstOrDefaultAsync();

        public async Task<bool> EndAsync(string sessionHash, DateTime endedAt, string reason)
        {
            var filter = Builders<ImpersonationSession>.Filter.And(
                Builders<ImpersonationSession>.Filter.Eq(x => x.SessionHash, sessionHash),
                Builders<ImpersonationSession>.Filter.Eq(x => x.EndedAt, null));
            var update = Builders<ImpersonationSession>.Update
                .Set(x => x.EndedAt, endedAt)
                .Set(x => x.EndReason, reason);
            var result = await _collection.UpdateOneAsync(filter, update);
            return result.ModifiedCount == 1;
        }
    }

    public class ImpersonationAuditRepository : BaseRepository<ImpersonationAuditEvent>, IImpersonationAuditRepository
    {
        public ImpersonationAuditRepository(IMongoDatabase database) : base(database, DbCollections.ImpersonationAuditEvents)
        {
        }
    }

    public class AuditEventRepository : BaseRepository<AuditEvent>, IAuditEventRepository
    {
        public AuditEventRepository(IMongoDatabase database) : base(database, DbCollections.AuditEvents)
        {
        }
    }

    public class LoginAttemptRepository : BaseRepository<LoginAttempt>, ILoginAttemptRepository
    {
        public LoginAttemptRepository(IMongoDatabase database) : base(database, DbCollections.LoginAttempts)
        {
        }

        public async Task<List<LoginAttempt>> GetRecentAttemptsByIpAsync(string ipAddress, TimeSpan timeWindow)
        {
            var cutoffTime = DateTime.UtcNow.Subtract(timeWindow);
            var filter = Builders<LoginAttempt>.Filter.And(
                Builders<LoginAttempt>.Filter.Eq(a => a.IpAddress, ipAddress),
                Builders<LoginAttempt>.Filter.Gte(a => a.AttemptTime, cutoffTime)
            );

            return await _collection.Find(filter)
                .SortByDescending(a => a.AttemptTime)
                .ToListAsync();
        }

        public async Task<List<LoginAttempt>> GetRecentAttemptsByUsernameAsync(string username, TimeSpan timeWindow)
        {
            var cutoffTime = DateTime.UtcNow.Subtract(timeWindow);
            var filter = Builders<LoginAttempt>.Filter.And(
                Builders<LoginAttempt>.Filter.Eq(a => a.Username, username),
                Builders<LoginAttempt>.Filter.Gte(a => a.AttemptTime, cutoffTime)
            );

            return await _collection.Find(filter)
                .SortByDescending(a => a.AttemptTime)
                .ToListAsync();
        }

        public async Task<int> GetFailedAttemptsCountByIpAsync(string ipAddress, TimeSpan timeWindow)
        {
            var cutoffTime = DateTime.UtcNow.Subtract(timeWindow);
            var filter = Builders<LoginAttempt>.Filter.And(
                Builders<LoginAttempt>.Filter.Eq(a => a.IpAddress, ipAddress),
                Builders<LoginAttempt>.Filter.Eq(a => a.IsSuccessful, false),
                Builders<LoginAttempt>.Filter.Gte(a => a.AttemptTime, cutoffTime)
            );

            return (int)await _collection.CountDocumentsAsync(filter);
        }

        public async Task<int> GetFailedAttemptsCountByUsernameAsync(string username, TimeSpan timeWindow)
        {
            var cutoffTime = DateTime.UtcNow.Subtract(timeWindow);
            var filter = Builders<LoginAttempt>.Filter.And(
                Builders<LoginAttempt>.Filter.Eq(a => a.Username, username),
                Builders<LoginAttempt>.Filter.Eq(a => a.IsSuccessful, false),
                Builders<LoginAttempt>.Filter.Gte(a => a.AttemptTime, cutoffTime)
            );

            return (int)await _collection.CountDocumentsAsync(filter);
        }

        public async Task<DateTime?> GetLastFailedAttemptTimeByIpAsync(string ipAddress)
        {
            var filter = Builders<LoginAttempt>.Filter.And(
                Builders<LoginAttempt>.Filter.Eq(a => a.IpAddress, ipAddress),
                Builders<LoginAttempt>.Filter.Eq(a => a.IsSuccessful, false)
            );

            var lastAttempt = await _collection.Find(filter)
                .SortByDescending(a => a.AttemptTime)
                .FirstOrDefaultAsync();

            return lastAttempt?.AttemptTime;
        }

        public async Task<DateTime?> GetLastFailedAttemptTimeByUsernameAsync(string username)
        {
            var filter = Builders<LoginAttempt>.Filter.And(
                Builders<LoginAttempt>.Filter.Eq(a => a.Username, username),
                Builders<LoginAttempt>.Filter.Eq(a => a.IsSuccessful, false)
            );

            var lastAttempt = await _collection.Find(filter)
                .SortByDescending(a => a.AttemptTime)
                .FirstOrDefaultAsync();

            return lastAttempt?.AttemptTime;
        }

        public async Task CleanupOldAttemptsAsync(TimeSpan olderThan)
        {
            var cutoffTime = DateTime.UtcNow.Subtract(olderThan);
            var filter = Builders<LoginAttempt>.Filter.Lt(a => a.AttemptTime, cutoffTime);

            await _collection.DeleteManyAsync(filter);
        }
    }

    public class UserChannelRepository : BaseRepository<UserChannel>, IUserChannelRepository
    {
        public UserChannelRepository(IMongoDatabase database) : base(database, DbCollections.UserChannels) { }

        public async Task<IList<UserChannel>> GetByUserIdAsync(string userId)
            => await GetItemsAsync(uc => uc.UserId == userId && uc.IsActive);

        public async Task<IList<UserChannel>> GetByChannelIdAsync(string channelId)
            => await GetItemsAsync(uc => uc.ChannelId == channelId && uc.IsActive);

        public async Task<UserChannel?> GetByUserAndChannelAsync(string userId, string channelId)
        {
            var results = await GetItemsAsync(uc => uc.UserId == userId && uc.ChannelId == channelId);
            return results.FirstOrDefault();
        }
    }

    public class UserChannelOwnerRepository : BaseRepository<UserChannelOwner>, IUserChannelOwnerRepository
    {
        public UserChannelOwnerRepository(IMongoDatabase database) : base(database, DbCollections.UserChannelOwners) { }

        public async Task<IList<UserChannelOwner>> GetByUserIdAsync(string userId)
            => await GetItemsAsync(o => o.UserId == userId && o.IsActive);

        public async Task<IList<UserChannelOwner>> GetByChannelIdAsync(string channelId)
            => await GetItemsAsync(o => o.ChannelId == channelId && o.IsActive);
    }

    public class UserRequestRepository : BaseRepository<UserRequest>, IUserRequestRepository
    {
        public UserRequestRepository(IMongoDatabase database) : base(database, DbCollections.UserRequests) { }
    }

    public sealed class PushSubscriptionRepository(IMongoDatabase database)
        : BaseRepository<PushChannelSubscription>(database, DbCollections.PushSubscriptions), IPushSubscriptionRepository
    {
        public Task<PushChannelSubscription?> GetByEndpointHashAsync(string endpointHash, CancellationToken cancellationToken = default)
            => _collection.Find(Builders<PushChannelSubscription>.Filter.Eq(item => item.EndpointHash, endpointHash))
                .FirstOrDefaultAsync(cancellationToken)!;

        public Task<IReadOnlyList<PushChannelSubscription>> GetActiveByChannelsAsync(IReadOnlyCollection<string> channelIds, CancellationToken cancellationToken = default)
            => GetActiveByChannelsAndApplicationAsync(channelIds, string.Empty, cancellationToken);

        public async Task<IReadOnlyList<PushChannelSubscription>> GetActiveByChannelsAndApplicationAsync(IReadOnlyCollection<string> channelIds, string applicationKey, CancellationToken cancellationToken = default)
        {
            if (channelIds.Count == 0) return [];
            var filters = new List<FilterDefinition<PushChannelSubscription>>
            {
                Builders<PushChannelSubscription>.Filter.Eq(item => item.IsActive, true),
                Builders<PushChannelSubscription>.Filter.Eq(item => item.Scope, PushSubscriptionScope.Channel),
                Builders<PushChannelSubscription>.Filter.AnyIn(item => item.ChannelIds, channelIds)
            };
            if (!string.IsNullOrWhiteSpace(applicationKey))
                filters.Add(Builders<PushChannelSubscription>.Filter.Eq(item => item.ApplicationKey, applicationKey));
            var filter = Builders<PushChannelSubscription>.Filter.And(filters);
            return await _collection.Find(filter).ToListAsync(cancellationToken);
        }

        public async Task<IReadOnlyList<PushChannelSubscription>> GetActivePlatformByApplicationAsync(string applicationKey, CancellationToken cancellationToken = default)
        {
            var filter = Builders<PushChannelSubscription>.Filter.And(
                Builders<PushChannelSubscription>.Filter.Eq(item => item.IsActive, true),
                Builders<PushChannelSubscription>.Filter.Eq(item => item.ApplicationKey, applicationKey),
                Builders<PushChannelSubscription>.Filter.Eq(item => item.Scope, PushSubscriptionScope.Platform),
                Builders<PushChannelSubscription>.Filter.Size(item => item.ChannelIds, 0));
            return await _collection.Find(filter).ToListAsync(cancellationToken);
        }

        public async Task<PushChannelSubscription> UpsertAsync(PushChannelSubscription subscription, CancellationToken cancellationToken = default)
        {
            var filter = Builders<PushChannelSubscription>.Filter.Eq(item => item.EndpointHash, subscription.EndpointHash);
            var update = Builders<PushChannelSubscription>.Update
                .Set(item => item.Endpoint, subscription.Endpoint)
                .Set(item => item.Keys, subscription.Keys)
                .Set(item => item.ChannelIds, subscription.ChannelIds)
                .Set(item => item.ApplicationKey, subscription.ApplicationKey)
                .Set(item => item.Scope, subscription.Scope)
                .Set(item => item.Language, subscription.Language)
                .Set(item => item.IsActive, subscription.IsActive)
                .Set(item => item.UpdatedAt, subscription.UpdatedAt)
                .Set(item => item.RevokedAt, subscription.RevokedAt)
                .SetOnInsert(item => item.EndpointHash, subscription.EndpointHash)
                .SetOnInsert(item => item.CredentialHash, subscription.CredentialHash)
                .SetOnInsert(item => item.ConsentedAt, subscription.ConsentedAt)
                .SetOnInsert(item => item.CreationDateTime, subscription.CreationDateTime);
            return await _collection.FindOneAndUpdateAsync(filter, update,
                new FindOneAndUpdateOptions<PushChannelSubscription> { IsUpsert = true, ReturnDocument = ReturnDocument.After },
                cancellationToken);
        }

        public async Task<bool> DeactivateAsync(string endpointHash, DateTime revokedAt, CancellationToken cancellationToken = default)
        {
            var update = Builders<PushChannelSubscription>.Update
                .Set(item => item.IsActive, false)
                .Set(item => item.RevokedAt, revokedAt)
                .Set(item => item.UpdatedAt, revokedAt);
            var result = await _collection.UpdateOneAsync(
                Builders<PushChannelSubscription>.Filter.Eq(item => item.EndpointHash, endpointHash), update, cancellationToken: cancellationToken);
            return result.ModifiedCount > 0;
        }
    }

    public sealed class PushAudienceRepository(IMongoDatabase database)
        : BaseRepository<PushAudience>(database, DbCollections.PushAudiences), IPushAudienceRepository
    {
        public Task<PushAudience?> GetByCodeAsync(string code, CancellationToken cancellationToken = default)
            => _collection.Find(Builders<PushAudience>.Filter.Eq(item => item.Code, code)).FirstOrDefaultAsync(cancellationToken)!;

        public async Task<IList<PushAudience>> GetByIdsAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default)
            => ids.Count == 0 ? [] : await _collection.Find(Builders<PushAudience>.Filter.In(item => item.Id, ids)).ToListAsync(cancellationToken);
    }
    public sealed class PushNotificationTemplateRepository(IMongoDatabase database)
        : BaseRepository<PushNotificationTemplate>(database, DbCollections.PushNotificationTemplates), IPushNotificationTemplateRepository;

    public sealed class PushDispatchRepository(IMongoDatabase database)
        : BaseRepository<PushDispatch>(database, DbCollections.PushDispatches), IPushDispatchRepository
    {
        public Task<PushDispatch?> ClaimForSendingAsync(string dispatchId, PushDispatchState expectedState, DateTime now, CancellationToken cancellationToken = default)
        {
            var filter = Builders<PushDispatch>.Filter.And(
                Builders<PushDispatch>.Filter.Eq(item => item.Id, dispatchId),
                Builders<PushDispatch>.Filter.Eq(item => item.State, expectedState));
            var update = Builders<PushDispatch>.Update
                .Set(item => item.State, PushDispatchState.Sending)
                .Set(item => item.QueuedAt, now);
            return _collection.FindOneAndUpdateAsync(filter, update,
                new FindOneAndUpdateOptions<PushDispatch> { ReturnDocument = ReturnDocument.After }, cancellationToken);
        }

        public async Task<IList<PushDispatch>> GetStalledAsync(DateTime olderThan, int limit, CancellationToken cancellationToken = default)
            => await _collection.Find(Builders<PushDispatch>.Filter.And(
                    Builders<PushDispatch>.Filter.In(item => item.State, new[] { PushDispatchState.Queued, PushDispatchState.Sending }),
                    Builders<PushDispatch>.Filter.Lt(item => item.QueuedAt, olderThan)))
                .SortBy(item => item.QueuedAt)
                .Limit(Math.Clamp(limit, 1, 1000))
                .ToListAsync(cancellationToken);
    }

    public sealed class PushDispatchRecipientRepository(IMongoDatabase database)
        : BaseRepository<PushDispatchRecipient>(database, DbCollections.PushDispatchRecipients), IPushDispatchRecipientRepository
    {
        public async Task EnsurePendingAsync(PushDispatchRecipient recipient, CancellationToken cancellationToken = default)
        {
            var filter = Builders<PushDispatchRecipient>.Filter.Eq(item => item.IdempotencyKey, recipient.IdempotencyKey);
            var update = Builders<PushDispatchRecipient>.Update
                .SetOnInsert(item => item.DispatchId, recipient.DispatchId)
                .SetOnInsert(item => item.SubscriptionId, recipient.SubscriptionId)
                .SetOnInsert(item => item.EndpointHash, recipient.EndpointHash)
                .SetOnInsert(item => item.Status, PushDeliveryStatus.Pending)
                .SetOnInsert(item => item.IdempotencyKey, recipient.IdempotencyKey)
                .SetOnInsert(item => item.CreationDateTime, recipient.CreationDateTime);
            await _collection.UpdateOneAsync(filter, update, new UpdateOptions { IsUpsert = true }, cancellationToken);
        }

        public async Task<IReadOnlyList<PushDispatchRecipient>> ClaimBatchAsync(string dispatchId, int batchSize, DateTime now, TimeSpan lease, CancellationToken cancellationToken = default)
        {
            var claimed = new List<PushDispatchRecipient>();
            var filter = Builders<PushDispatchRecipient>.Filter.And(
                Builders<PushDispatchRecipient>.Filter.Eq(item => item.DispatchId, dispatchId),
                Builders<PushDispatchRecipient>.Filter.Or(
                    Builders<PushDispatchRecipient>.Filter.Eq(item => item.Status, PushDeliveryStatus.Pending),
                    Builders<PushDispatchRecipient>.Filter.And(
                        Builders<PushDispatchRecipient>.Filter.Eq(item => item.Status, PushDeliveryStatus.Sending),
                        Builders<PushDispatchRecipient>.Filter.Lt(item => item.LastAttemptAt, now - lease))));
            var update = Builders<PushDispatchRecipient>.Update
                .Set(item => item.Status, PushDeliveryStatus.Sending)
                .Set(item => item.LastAttemptAt, now)
                .Inc(item => item.AttemptCount, 1);
            for (var index = 0; index < batchSize; index++)
            {
                var item = await _collection.FindOneAndUpdateAsync(filter, update,
                    new FindOneAndUpdateOptions<PushDispatchRecipient>
                    {
                        ReturnDocument = ReturnDocument.After,
                        Sort = Builders<PushDispatchRecipient>.Sort.Ascending(candidate => candidate.CreationDateTime)
                    }, cancellationToken);
                if (item is null) break;
                claimed.Add(item);
            }
            return claimed;
        }

        public Task MarkSentAsync(string recipientId, DateTime sentAt, CancellationToken cancellationToken = default)
            => UpdateStatusAsync(recipientId, PushDeliveryStatus.Sent, sentAt, null, cancellationToken);

        public Task MarkSuppressedAsync(string recipientId, string reason, DateTime suppressedAt, CancellationToken cancellationToken = default)
            => UpdateStatusAsync(recipientId, PushDeliveryStatus.Suppressed, suppressedAt, reason, cancellationToken);

        public Task MarkFailedAsync(string recipientId, string reason, bool retryable, DateTime failedAt, CancellationToken cancellationToken = default)
            => UpdateStatusAsync(recipientId, retryable ? PushDeliveryStatus.Pending : PushDeliveryStatus.Failed, failedAt, reason, cancellationToken);

        private async Task UpdateStatusAsync(string id, PushDeliveryStatus status, DateTime at, string? reason, CancellationToken cancellationToken)
        {
            var filter = ObjectId.TryParse(id, out var objectId)
                ? Builders<PushDispatchRecipient>.Filter.Eq("_id", objectId)
                : Builders<PushDispatchRecipient>.Filter.Eq("_id", id);
            var update = Builders<PushDispatchRecipient>.Update
                .Set(item => item.Status, status)
                .Set(item => item.FailureReason, reason);
            if (status == PushDeliveryStatus.Sent) update = update.Set(item => item.SentAt, at);
            if (status is PushDeliveryStatus.Failed or PushDeliveryStatus.Suppressed) update = update.Set(item => item.FailedAt, at);
            await _collection.UpdateOneAsync(filter, update, cancellationToken: cancellationToken);
        }
    }
}