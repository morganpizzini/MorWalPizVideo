using MorWalPizVideo.Domain.Scenarios;
using MorWalPizVideo.Domain.Interfaces;
using MorWalPizVideo.Domain.Feedback;
using MorWalPizVideo.Models.Constraints;
using MorWalPizVideo.Models.Models;
using MorWalPizVideo.Models.Models.Travel;
using MorWalPizVideo.Models.Models.Workshop;
using MorWalPizVideo.Server.Models;
using System.Security.Cryptography;

namespace MorWalPizVideo.Server.Services.Interfaces
{
    public class MatchMockRepository : BaseMockRepository<YouTubeContent>, IYouTubeContentRepository
    {
        private static readonly object VideoReferenceSync = new();

        public MatchMockRepository(IMockScenario scenario) : base(scenario, "matches")
        {
        }

        protected override YouTubeContent PrepareForPersistence(YouTubeContent item)
            => item with { LatestPublishedAt = item.CalculateLatestPublishedAt() };

        public Task<bool> UpdateMutableFieldsAsync(YouTubeContent entity)
        {
            lock (VideoReferenceSync)
            {
                var match = scenario.Read<YouTubeContent>(_fileName)
                    .FirstOrDefault(item => item.Id == entity.Id);
                if (match is null)
                    return Task.FromResult(false);

                scenario.Replace(_fileName, match with
                {
                    Title = entity.Title,
                    Description = entity.Description,
                    Url = entity.Url,
                    ThumbnailVideoId = entity.ThumbnailVideoId,
                    Categories = entity.Categories,
                    Tags = entity.Tags,
                    Images = entity.Images
                });
                return Task.FromResult(true);
            }
        }

        public Task<VideoReferenceAppendResult> AddVideoReferenceAsync(string matchId, VideoRef videoReference)
        {
            lock (VideoReferenceSync)
            {
                var match = scenario.Read<YouTubeContent>(_fileName)
                    .FirstOrDefault(item => item.Id == matchId);
                if (match is null)
                {
                    return Task.FromResult(VideoReferenceAppendResult.NotFound);
                }

                if (match.VideoRefs.Any(video =>
                        string.Equals(video.YoutubeId, videoReference.YoutubeId, StringComparison.Ordinal)))
                {
                    return Task.FromResult(VideoReferenceAppendResult.Duplicate);
                }

                var videoRefs = match.VideoRefs.Append(videoReference).ToArray();
                scenario.Replace(_fileName, match with
                {
                    VideoRefs = videoRefs,
                    LatestPublishedAt = (match with { VideoRefs = videoRefs }).CalculateLatestPublishedAt()
                });
                return Task.FromResult(VideoReferenceAppendResult.Added);
            }
        }

        public Task<bool> RemoveVideoReferenceAsync(string matchId, string youtubeId)
        {
            lock (VideoReferenceSync)
            {
                var match = scenario.Read<YouTubeContent>(_fileName)
                    .FirstOrDefault(item => item.Id == matchId);
                if (match is null)
                {
                    return Task.FromResult(false);
                }

                var updatedReferences = match.VideoRefs
                    .Where(video => !string.Equals(video.YoutubeId, youtubeId, StringComparison.Ordinal))
                    .ToArray();
                if (updatedReferences.Length == match.VideoRefs.Length)
                {
                    return Task.FromResult(false);
                }

                scenario.Replace(_fileName, match with
                {
                    VideoRefs = updatedReferences,
                    LatestPublishedAt = (match with { VideoRefs = updatedReferences }).CalculateLatestPublishedAt()
                });
                return Task.FromResult(true);
            }
        }

        public Task<bool> RemoveVideoReferenceAsync(string matchId, VideoRef expectedReference)
        {
            lock (VideoReferenceSync)
            {
                var match = scenario.Read<YouTubeContent>(_fileName)
                    .FirstOrDefault(item => item.Id == matchId);
                if (match is null)
                    return Task.FromResult(false);

                var updatedReferences = match.VideoRefs
                    .Where(video => !ReferenceEquals(video, expectedReference) &&
                        !(video.YoutubeId == expectedReference.YoutubeId &&
                          video.Title == expectedReference.Title &&
                          video.Description == expectedReference.Description &&
                          video.PublishedAt == expectedReference.PublishedAt &&
                          video.CreationDateTime == expectedReference.CreationDateTime &&
                          video.Categories.SequenceEqual(expectedReference.Categories) &&
                          video.ChannelIds.SequenceEqual(expectedReference.ChannelIds)))
                    .ToArray();
                if (updatedReferences.Length == match.VideoRefs.Length)
                    return Task.FromResult(false);

                scenario.Replace(_fileName, match with
                {
                    VideoRefs = updatedReferences,
                    LatestPublishedAt = (match with { VideoRefs = updatedReferences }).CalculateLatestPublishedAt()
                });
                return Task.FromResult(true);
            }
        }

        public virtual Task<bool> RemoveEmbeddedYouTubeLinksAsync(string matchId)
        {
            lock (VideoReferenceSync)
            {
                var match = scenario.Read<YouTubeContent>(_fileName)
                    .FirstOrDefault(item => item.Id == matchId);
                if (match is null)
                {
                    return Task.FromResult(false);
                }

                var remainingLinks = match.ShortLinks
                    .Where(link => link.LinkType != LinkType.YouTubeVideo)
                    .ToArray();
                if (remainingLinks.Length != match.ShortLinks.Length)
                {
                    scenario.Replace(_fileName, match with { ShortLinks = remainingLinks });
                }

                return Task.FromResult(true);
            }
        }

        public async Task<IList<VideoPublication>> GetPublicationsAsync(DateTime fromInclusive, DateTime toExclusive, string? channelId = null)
            => (await GetItemsAsync())
                .Where(match => !match.IsPrivate)
            .Where(match => string.IsNullOrWhiteSpace(channelId) || match.OwnerChannelId == channelId || match.VideoRefs.Any(video => video.ChannelIds.Contains(channelId)))
                .SelectMany(match => match.VideoRefs ?? [])
                .Where(video => video.PublishedAt >= fromInclusive && video.PublishedAt < toExclusive)
                .Select(video => new VideoPublication(video.YoutubeId, video.Title, video.PublishedAt))
                .OrderBy(video => video.PublishedAt)
                .ToList();

        public async Task<IList<YouTubeContent>> GetOwnedAsync(string userId, IList<string> channelIds)
            => await GetItemsAsync(match =>
                match.CreatorUserId == userId ||
                match.VideoRefs.Any(video => video.ChannelIds.Any(channelIds.Contains)));

        public async Task<IList<YouTubeContent>> GetPublicOrderedAsync(bool includePrivate, int skip, int take)
        {
            var safeSkip = Math.Max(0, skip);
            var safeTake = Math.Clamp(take, 1, 200);
            var all = await GetItemsAsync();
            var query = all.AsEnumerable();
            if (!includePrivate)
            {
                query = query.Where(x => !x.IsPrivate);
            }

            return query
                .OrderByDescending(x => x.CreationDateTime)
                .Skip(safeSkip)
                .Take(safeTake)
                .ToList();
        }

        public async Task<long> CountPublicAsync(bool includePrivate)
        {
            var all = await GetItemsAsync();
            return includePrivate ? all.Count : all.Count(x => !x.IsPrivate);
        }

        public async Task<IList<YouTubeContent>> GetPublicOrderedForChannelAsync(string channelId, int skip, int take)
        {
            var safeSkip = Math.Max(0, skip);
            var safeTake = Math.Clamp(take, 1, 200);
            var matches = (await GetItemsAsync(x => !x.IsPrivate &&
                    x.VideoRefs.Any(video => video.ChannelIds.Contains(channelId))))
                .OrderByDescending(match => match.CalculateLatestPublishedAt())
                .ThenByDescending(match => match.CreationDateTime)
                .ToList();

            return matches.Skip(safeSkip).Take(safeTake).ToList();
        }

        public async Task<long> CountPublicForChannelAsync(string channelId)
            => (await GetItemsAsync(x => !x.IsPrivate &&
                x.VideoRefs.Any(video => video.ChannelIds.Contains(channelId)))).Count;

        public async Task<YouTubeContent?> GetByUrlAsync(string url, bool includePrivate)
        {
            var all = await GetItemsAsync();
            var query = all.Where(x => x.Url == url);
            if (!includePrivate)
            {
                query = query.Where(x => !x.IsPrivate).ToList();
            }

            return query.FirstOrDefault();
        }

        public async Task<IList<YouTubeContent>> GetByIdsAsync(IList<string> ids, bool includePrivate)
        {
            if (ids.Count == 0)
            {
                return [];
            }

            var all = await GetItemsAsync();
            var query = all.Where(x => ids.Contains(x.Id));
            if (!includePrivate)
            {
                query = query.Where(x => !x.IsPrivate).ToList();
            }

            return query.ToList();
        }
    }
    public class PageMockRepository : BaseMockRepository<Page>, IPageRepository
    {
        public PageMockRepository(IMockScenario scenario) : base(scenario, "pages")
        {
        }

        public async Task<Page?> GetByUrlAsync(string url, string? channelId = null)
            => (await GetItemsAsync(x => x.Url == url &&
                (string.IsNullOrWhiteSpace(channelId) || x.ChannelId == channelId))).FirstOrDefault();
    }
    public sealed class ChannelNavigationMockRepository(IMockScenario scenario)
        : BaseMockRepository<ChannelNavigation>(scenario, "channelNavigations"), IChannelNavigationRepository
    {
        public async Task<ChannelNavigation?> GetByChannelIdAsync(string channelId)
            => (await GetItemsAsync(x => x.ChannelId == channelId)).FirstOrDefault();
    }
    public class ProductMockRepository : BaseMockRepository<Product>, IProductRepository
    {
        public ProductMockRepository(IMockScenario scenario) : base(scenario, "products")
        {
        }

        public async Task<IList<Product>> GetPublicOrderedAsync(int skip, int take)
        {
            var safeSkip = Math.Max(0, skip);
            var safeTake = Math.Clamp(take, 1, 500);
            return (await GetItemsAsync())
                .OrderByDescending(x => x.CreationDateTime)
                .Skip(safeSkip)
                .Take(safeTake)
                .ToList();
        }

            public async Task<IList<Product>> GetPublicOrderedAsync(string channelId, int skip, int take)
            {
                var safeSkip = Math.Max(0, skip);
                var safeTake = Math.Clamp(take, 1, 500);
                return (await GetItemsAsync(x => x.ChannelId == channelId))
                .OrderByDescending(x => x.CreationDateTime)
                .Skip(safeSkip)
                .Take(safeTake)
                .ToList();
            }
    }

    public class ProductCategoryMockRepository : BaseMockRepository<ProductCategory>, IProductCategoryRepository
    {
        public ProductCategoryMockRepository(IMockScenario scenario) : base(scenario, "productCategories")
        {
        }
    }

    public class ConfigurationMockRepository : BaseMockRepository<MorWalPizConfiguration>, IConfigurationRepository
    {
        public ConfigurationMockRepository(IMockScenario scenario) : base(scenario, "configurations")
        {
        }
    }

    public class SponsorMockRepository : BaseMockRepository<Sponsor>, ISponsorRepository
    {
        public SponsorMockRepository(IMockScenario scenario) : base(scenario, "sponsors")
        {
        }
    }
    public sealed class PartnerMockRepository(IMockScenario scenario)
        : BaseMockRepository<Partner>(scenario, "partners"), IPartnerRepository
    {
    }
    public sealed class CampaignMockRepository(IMockScenario scenario)
        : BaseMockRepository<Campaign>(scenario, "creatorCampaigns"), ICampaignRepository
    {
    }
    public class YTChannelMockRepository : BaseMockRepository<YTChannel>, IYTChannelRepository
    {
        public YTChannelMockRepository(IMockScenario scenario) : base(scenario, "ytchannels")
        {
        }
    }
    public class CalendarEventMockRepository : BaseMockRepository<CalendarEvent>, ICalendarEventRepository
    {
        public CalendarEventMockRepository(IMockScenario scenario) : base(scenario, "calendarEvents")
        {
        }

        public new Task<CalendarEvent> AddItemAsync(CalendarEvent entity)
        {
            lock (scenario) return base.AddItemAsync(entity with { Revision = 1 });
        }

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

        public Task<bool> ReplaceAsync(CalendarEvent entity, long expectedRevision)
        {
            lock (scenario)
            {
                if (!scenario.Read<CalendarEvent>(_fileName).Any(item => item.Id == entity.Id &&
                    item.ChannelId == entity.ChannelId && item.Revision == expectedRevision)) return Task.FromResult(false);
                scenario.Replace(_fileName, entity with { Revision = expectedRevision + 1 });
                return Task.FromResult(true);
            }
        }

        public Task<bool> DeleteAsync(string channelId, string id, long expectedRevision)
        {
            lock (scenario)
            {
                if (!scenario.Read<CalendarEvent>(_fileName).Any(item => item.Id == id &&
                    item.ChannelId == channelId && item.Revision == expectedRevision)) return Task.FromResult(false);
                scenario.Delete<CalendarEvent>(_fileName, id);
                return Task.FromResult(true);
            }
        }

        public async Task<IList<CalendarEvent>> GetRecentAsync(DateTime fromInclusive, int limit)
        {
            var safeLimit = Math.Clamp(limit, 1, 250);
            return (await GetItemsAsync(x => x.CreationDateTime >= fromInclusive))
                .OrderByDescending(x => x.CreationDateTime)
                .Take(safeLimit)
                .ToList();
        }
    }

    public class CompilationMockRepository : BaseMockRepository<Compilation>, ICompilationRepository
    {
        public CompilationMockRepository(IMockScenario scenario) : base(scenario, "compilations")
        {
        }

        public async Task<Compilation?> GetByUrlAsync(string url)
            => (await GetItemsAsync(x => x.Url == url)).FirstOrDefault();
    }

    public class SponsorApplyMockRepository : BaseMockRepository<SponsorApply>, ISponsorApplyRepository
    {
        public SponsorApplyMockRepository(IMockScenario scenario) : base(scenario, "sponsorApplies") { }
    }

    public class ShortLinkMockRepository : BaseMockRepository<ShortLink>, IShortLinkRepository
    {
        private static readonly object IncrementLock = new();
        private static readonly object ArticleLinkLock = new();

        public ShortLinkMockRepository(IMockScenario scenario) : base(scenario, "shortLinks")
        {
        }

        public async Task<ShortLink?> GetByCodeAsync(string code)
        {
            var normalizedCode = code.Trim().ToLowerInvariant();
            return (await GetItemsAsync(x => x.Code.ToLowerInvariant() == normalizedCode)).FirstOrDefault();
        }

        public Task<ShortLink> ReplaceByNormalizedCodeAsync(
            ShortLink link,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var normalizedCode = ShortLink.NormalizeCode(link.Code);
            if (string.IsNullOrWhiteSpace(normalizedCode))
                throw new ArgumentException("A short-link code is required.", nameof(link));

            lock (IncrementLock)
            {
                var existing = scenario.Read<ShortLink>(_fileName)
                    .Where(item => item.MatchesCode(normalizedCode))
                    .OrderBy(item => item.Id, StringComparer.Ordinal)
                    .FirstOrDefault();
                var replacement = link with
                {
                    Id = existing?.Id ?? link.Id,
                    Code = normalizedCode
                };

                foreach (var conflict in scenario.Read<ShortLink>(_fileName)
                             .Where(item => item.MatchesCode(normalizedCode)))
                    scenario.Delete<ShortLink>(_fileName, conflict.Id);

                scenario.Add(_fileName, replacement);
                return Task.FromResult(replacement);
            }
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
            lock (IncrementLock)
            {
                var item = scenario.Read<ShortLink>(_fileName).FirstOrDefault(link => link.Id == id);
                if (item == null)
                    return 0;

                var updated = item with
                {
                    ClicksCount = item.ClicksCount + 1,
                    ClickTimestamps = item.ClickTimestamps.Append(timestamp).ToArray(),
                    SocialPreviewRequests = item.SocialPreviewRequests + (category == ShortLinkRequestCategory.SocialPreview ? 1 : 0),
                    OtherAutomationRequests = item.OtherAutomationRequests + (category == ShortLinkRequestCategory.OtherAutomation ? 1 : 0),
                    HumanCandidateRequests = item.HumanCandidateRequests + (category == ShortLinkRequestCategory.HumanCandidate ? 1 : 0),
                    UnclassifiedRequests = item.UnclassifiedRequests + (category == ShortLinkRequestCategory.Unclassified ? 1 : 0)
                };
                scenario.Replace(_fileName, updated);
                return updated.ClicksCount;
            }
        }

        public async Task<ShortLink?> GetByCampaignIdAsync(string campaignId)
            => (await GetItemsAsync(x => x.LinkType == LinkType.AskCampaign && x.CampaignId == campaignId)).FirstOrDefault();

        public Task<ShortLink> AddArticleShortLinkAsync(ShortLink link)
        {
            lock (ArticleLinkLock)
            {
                if (scenario.Read<ShortLink>(_fileName).Any(item => item.MatchesCode(link.Code)))
                    throw new ShortLinkCodeConflictException(link.Code);
                return Task.FromResult(scenario.Add(_fileName, PrepareForPersistence(link)));
            }
        }
    }

    public sealed class ShortLinkRequestEventMockRepository(IMockScenario scenario)
        : BaseMockRepository<ShortLinkRequestEvent>(scenario, DbCollections.ShortLinkRequestEvents), IShortLinkRequestEventRepository
    {
        public async Task<IList<ShortLinkRequestEvent>> GetByShortLinkIdAsync(
            string shortLinkId,
            DateTime fromInclusive,
            DateTime toExclusive,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return await GetItemsAsync(eventItem => eventItem.ShortLinkId == shortLinkId &&
                eventItem.Timestamp >= fromInclusive && eventItem.Timestamp < toExclusive);
        }
    }

    public sealed class NewsletterMockRepository(IMockScenario scenario) : BaseMockRepository<Newsletter>(scenario, "newsletters"), INewsletterRepository
    {
        private readonly object sync = new();

        public Task<Newsletter?> ClaimForSendingAsync(string channelId, string newsletterId, NewsletterState expectedState, DateTime now, DateTime? expectedScheduledAtUtc = null, CancellationToken cancellationToken = default)
        {
            lock (sync)
            {
                var item = scenario.Read<Newsletter>("newsletters").FirstOrDefault(candidate => candidate.Id == newsletterId && candidate.ChannelId == channelId && candidate.State == expectedState && (expectedState != NewsletterState.Scheduled || candidate.ScheduledAtUtc == expectedScheduledAtUtc));
                if (item is null) return Task.FromResult<Newsletter?>(null);
                var updated = item with { State = NewsletterState.Sending };
                scenario.Replace("newsletters", updated);
                return Task.FromResult<Newsletter?>(updated);
            }
        }

        public async Task<IList<Newsletter>> GetDueScheduledAsync(DateTime now, int limit, CancellationToken cancellationToken = default)
            => (await GetItemsAsync(item => item.State == NewsletterState.Scheduled && item.ScheduledAtUtc <= now)).OrderBy(item => item.ScheduledAtUtc).Take(Math.Clamp(limit, 1, 1000)).ToList();
    }
    public sealed class NewsletterTemplateMockRepository(IMockScenario scenario) : BaseMockRepository<NewsletterTemplate>(scenario, "newsletterTemplates"), INewsletterTemplateRepository;
    public sealed class NewsletterUserMockRepository(IMockScenario scenario) : BaseMockRepository<NewsletterUser>(scenario, "newsletterUsers"), INewsletterUserRepository
    {
        public Task<NewsletterUser?> ConsumeConfirmationAsync(string channelId, string tokenHash, DateTime now, CancellationToken cancellationToken = default)
            => ConsumeAsync(channelId, tokenHash, now, true);

        public Task<NewsletterUser?> ConsumeUnsubscribeAsync(string channelId, string tokenHash, DateTime now, CancellationToken cancellationToken = default)
            => ConsumeAsync(channelId, tokenHash, now, false);

        private Task<NewsletterUser?> ConsumeAsync(string channelId, string tokenHash, DateTime now, bool confirmation)
        {
            var item = scenario.Read<NewsletterUser>("newsletterUsers").FirstOrDefault(x => x.ChannelId == channelId && (confirmation ? x.ConfirmationTokenHash == tokenHash && x.ConfirmationExpiresAt > now : x.UnsubscribeTokenHash == tokenHash && x.UnsubscribeExpiresAt > now));
            if (item is null) return Task.FromResult<NewsletterUser?>(null);
            var updated = confirmation ? item with { Status = NewsletterUserStatus.Subscribed, ConfirmationTokenHash = null, ConfirmationExpiresAt = null } : item with { Status = NewsletterUserStatus.Unsubscribed, UnsubscribeTokenHash = null, UnsubscribeTokenCiphertext = null, UnsubscribeExpiresAt = null };
            scenario.Replace("newsletterUsers", updated);
            return Task.FromResult<NewsletterUser?>(item);
        }
    }
    public sealed class NewsletterRecipientMockRepository(IMockScenario scenario) : BaseMockRepository<NewsletterRecipient>(scenario, "newsletterRecipients"), INewsletterRecipientRepository, INewsletterRecipientDispatchRepository
    {
        private readonly object sync = new();

        public Task EnsurePendingAsync(NewsletterRecipient recipient, CancellationToken cancellationToken = default)
        {
            lock (sync)
            {
                if (!scenario.Read<NewsletterRecipient>("newsletterRecipients").Any(item => item.ChannelId == recipient.ChannelId && item.NewsletterId == recipient.NewsletterId && item.NewsletterUserId == recipient.NewsletterUserId))
                    scenario.Add("newsletterRecipients", recipient);
            }
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<NewsletterRecipient>> ClaimBatchAsync(string channelId, string newsletterId, int batchSize, DateTime now, TimeSpan lease, CancellationToken cancellationToken = default)
        {
            lock (sync)
            {
                var result = scenario.Read<NewsletterRecipient>("newsletterRecipients")
                    .Where(item => item.ChannelId == channelId && item.NewsletterId == newsletterId &&
                        (item.Status == NewsletterRecipientStatus.Pending || item.Status == NewsletterRecipientStatus.Sending && item.LastAttemptAt < now - lease))
                    .OrderBy(item => item.CreationDateTime).Take(batchSize).ToList();
                foreach (var item in result)
                    scenario.Replace("newsletterRecipients", item with { Status = NewsletterRecipientStatus.Sending, LastAttemptAt = now, AttemptCount = item.AttemptCount + 1 });
                return Task.FromResult<IReadOnlyList<NewsletterRecipient>>(result.Select(item => item with { Status = NewsletterRecipientStatus.Sending, LastAttemptAt = now, AttemptCount = item.AttemptCount + 1 }).ToList());
            }
        }

        public Task MarkSentAsync(string recipientId, string? providerMessageId, DateTime sentAt, CancellationToken cancellationToken = default)
        {
            var item = scenario.Read<NewsletterRecipient>("newsletterRecipients").FirstOrDefault(x => x.Id == recipientId);
            if (item is not null) scenario.Replace("newsletterRecipients", item with { Status = NewsletterRecipientStatus.Sent, ProviderMessageId = providerMessageId, SentAt = sentAt });
            return Task.CompletedTask;
        }

        public Task MarkSuppressedAsync(string recipientId, string reason, DateTime suppressedAt, CancellationToken cancellationToken = default)
        {
            var item = scenario.Read<NewsletterRecipient>("newsletterRecipients").FirstOrDefault(x => x.Id == recipientId);
            if (item is not null) scenario.Replace("newsletterRecipients", item with { Status = NewsletterRecipientStatus.Suppressed, FailureReason = reason, FailedAt = suppressedAt });
            return Task.CompletedTask;
        }

        public Task MarkFailedAsync(string recipientId, string reason, bool retryable, DateTime failedAt, CancellationToken cancellationToken = default)
        {
            var item = scenario.Read<NewsletterRecipient>("newsletterRecipients").FirstOrDefault(x => x.Id == recipientId);
            if (item is not null) scenario.Replace("newsletterRecipients", item with { Status = retryable ? NewsletterRecipientStatus.Pending : NewsletterRecipientStatus.Failed, FailureReason = reason, FailedAt = retryable ? null : failedAt });
            return Task.CompletedTask;
        }
    }
    public sealed class NewsletterEventMockRepository(IMockScenario scenario) : BaseMockRepository<NewsletterEvent>(scenario, "newsletterEvents"), INewsletterEventRepository
    {
        public Task RecordClickAsync(string channelId, string newsletterId, string shortLinkCode, DateTime occurredAt, CancellationToken cancellationToken = default)
        {
            var context = shortLinkCode.Trim().ToLowerInvariant();
            var item = scenario.Read<NewsletterEvent>("newsletterEvents").FirstOrDefault(x => x.ChannelId == channelId && x.NewsletterId == newsletterId && x.Type == NewsletterEventType.Click && x.ShortLinkContext == context);
            if (item is null) scenario.Add("newsletterEvents", new NewsletterEvent(channelId, newsletterId, NewsletterEventType.Click, occurredAt, ShortLinkContext: context));
            else scenario.Replace("newsletterEvents", item with { Count = item.Count + 1 });
            return Task.CompletedTask;
        }
    }

    public sealed class QuickLinksMockRepository(IMockScenario scenario)
        : BaseMockRepository<QuickLinks>(scenario, "quickLinks"), IQuickLinksRepository
    {
        public async Task<QuickLinks?> GetByUrlAsync(string url)
        {
            var normalizedUrl = QuickLinks.NormalizeUrl(url);
            return (await GetItemsAsync(entity => entity.Url == normalizedUrl)).FirstOrDefault();
        }
    }

    public sealed class ChannelNewsMockRepository(IMockScenario scenario)
        : BaseMockRepository<ChannelNews>(scenario, "channelNews"), IChannelNewsRepository
    {
    }

    public sealed class EditorialProductionCardMockRepository(IMockScenario scenario)
        : BaseMockRepository<EditorialProductionCard>(scenario, "editorialProductionCards"), IEditorialProductionCardRepository
    {
    }

    public sealed class GalleryMockRepository(IMockScenario scenario)
        : BaseMockRepository<Gallery>(scenario, "galleries"), IGalleryRepository
    {
        public async Task<Gallery?> GetBySlugAsync(string channelId, string slug)
            => (await GetItemsAsync(item => item.ChannelId == channelId && item.Slug == Gallery.NormalizeSlug(slug))).FirstOrDefault();

        public async Task<int> IncrementDownloadCountAsync(string id)
        {
            var item = (await GetItemsAsync(entity => entity.Id == id)).FirstOrDefault();
            if (item is null) return 0;
            var updated = item with { DownloadCount = item.DownloadCount + 1 };
            await UpdateItemAsync(updated);
            return updated.DownloadCount;
        }
    }

    public sealed class AskCampaignMockRepository(IMockScenario scenario)
        : BaseMockRepository<AskCampaign>(scenario, "askCampaigns"), IAskCampaignRepository
    {
        public async Task<AskCampaign?> GetByChannelAndSlugAsync(string channelId, string slug)
            => (await GetItemsAsync(x => x.ChannelId == channelId && x.Slug == slug)).FirstOrDefault();

        public async Task<IList<AskCampaign>> GetByChannelIdAsync(string channelId)
            => await GetItemsAsync(x => x.ChannelId == channelId);
    }

    public sealed class AskSubmissionMockRepository(IMockScenario scenario)
        : BaseMockRepository<AskSubmission>(scenario, "askSubmissions"), IAskSubmissionRepository
    {
        public async Task<IList<AskSubmission>> GetByCampaignIdAsync(string campaignId, int limit = 500)
            => (await GetItemsAsync(x => x.CampaignId == campaignId)).OrderByDescending(x => x.SubmittedAt)
                .Take(Math.Clamp(limit, 1, 5000)).ToList();

        public async Task<int> CountByCampaignIdAsync(string campaignId)
            => (await GetItemsAsync(x => x.CampaignId == campaignId)).Count;

        public async Task<AskSubmission?> GetByIdempotencyKeyAsync(string campaignId, string idempotencyKey)
            => (await GetItemsAsync(x => x.CampaignId == campaignId && x.IdempotencyKey == idempotencyKey)).FirstOrDefault();

        public async Task<bool> HasRecentDuplicateAsync(string campaignId, string contentHash, DateTime since)
            => (await GetItemsAsync(x => x.CampaignId == campaignId && x.ContentHash == contentHash && x.SubmittedAt >= since)).Count > 0;

        public async Task<int> DeleteExpiredAsync(DateTime now)
        {
            var expired = await GetItemsAsync(x => x.RetentionUntil <= now);
            foreach (var item in expired) await DeleteItemAsync(item.Id);
            return expired.Count;
        }
    }

    public sealed class AskReactionMockRepository(IMockScenario scenario)
        : BaseMockRepository<AskReaction>(scenario, "askReactions"), IAskReactionRepository
    {
        public async Task<bool> ExistsAsync(string submissionId, string fingerprint)
            => (await GetItemsAsync(x => x.SubmissionId == submissionId && x.Fingerprint == fingerprint)).Count > 0;

        public async Task<int> CountBySubmissionIdAsync(string submissionId)
            => (await GetItemsAsync(x => x.SubmissionId == submissionId)).Count;
    }

    public sealed class FaqMockRepository(IMockScenario scenario) : BaseMockRepository<Faq>(scenario, "faqs"), IFaqRepository
    {
        public async Task<IList<Faq>> GetPublicAsync(string? categoryId = null)
            => await GetItemsAsync(x => x.Status == FaqLifecycleStatus.Published && (categoryId == null || x.CategoryId == categoryId));
    }
    public sealed class FaqCategoryMockRepository(IMockScenario scenario) : BaseMockRepository<FaqCategory>(scenario, "faqCategories"), IFaqCategoryRepository { }
    public sealed class FaqAnswerMockRepository(IMockScenario scenario) : BaseMockRepository<FaqAnswer>(scenario, "faqAnswers"), IFaqAnswerRepository
    {
        public async Task<IList<FaqAnswer>> GetByFaqIdAsync(string faqId) => await GetItemsAsync(x => x.FaqId == faqId);
        public async Task<IList<FaqAnswer>> GetByFaqIdAndChannelIdAsync(string faqId, string channelId) => await GetItemsAsync(x => x.FaqId == faqId && x.ChannelId == channelId);
        public async Task<IList<FaqAnswer>> GetByChannelIdAsync(string channelId) => await GetItemsAsync(x => x.ChannelId == channelId);
        public async Task<int> IncrementVoteAsync(string id, FaqVoteValue value, int delta)
        {
            var item = (await GetItemsAsync(x => x.Id == id)).FirstOrDefault();
            if (item is null) return 0;
            var updated = value == FaqVoteValue.Helpful ? item with { HelpfulVotes = item.HelpfulVotes + delta } : item with { NotHelpfulVotes = item.NotHelpfulVotes + delta };
            await UpdateItemAsync(updated);
            return value == FaqVoteValue.Helpful ? updated.HelpfulVotes : updated.NotHelpfulVotes;
        }

        public async Task<bool> SetVoteCountsAsync(string id, int helpfulVotes, int notHelpfulVotes)
        {
            var item = (await GetItemsAsync(x => x.Id == id)).FirstOrDefault();
            if (item is null) return false;
            await UpdateItemAsync(item with { HelpfulVotes = helpfulVotes, NotHelpfulVotes = notHelpfulVotes });
            return true;
        }
    }
    public sealed class FaqCandidateMockRepository(IMockScenario scenario) : BaseMockRepository<FaqCandidate>(scenario, "faqCandidates"), IFaqCandidateRepository { }
    public sealed class FaqVoteMockRepository(IMockScenario scenario) : BaseMockRepository<FaqVote>(scenario, "faqVotes"), IFaqVoteRepository
    {
        public async Task<FaqVote?> GetByAnswerAndUserAsync(string answerId, string userId)
            => (await GetItemsAsync(x => x.AnswerId == answerId && x.UserId == userId)).FirstOrDefault();

        public async Task<IReadOnlyList<FaqVoteCountSnapshot>> GetCountsByAnswerIdsAsync(IReadOnlyCollection<string> answerIds)
            => (await GetItemsAsync(x => answerIds.Contains(x.AnswerId)))
                .GroupBy(x => x.AnswerId)
                .Select(group => new FaqVoteCountSnapshot(
                    group.Key,
                    group.Count(x => x.Value == FaqVoteValue.Helpful),
                    group.Count(x => x.Value == FaqVoteValue.NotHelpful),
                    group.Max(x => x.UpdatedAt)))
                .ToArray();
    }

    public class CategoryMockRepository : BaseMockRepository<Category>, ICategoryRepository
    {
        public CategoryMockRepository(IMockScenario scenario) : base(scenario, "categories")
        {
        }
    }
    public class QueryLinkMockRepository : BaseMockRepository<QueryLink>, IQueryLinkRepository
    {
        public QueryLinkMockRepository(IMockScenario scenario) : base(scenario, "queryLinks")
        {
        }
    }

    public sealed class PublicAccountMockRepository(IMockScenario scenario)
        : BaseMockRepository<PublicAccount>(scenario, DbCollections.PublicAccounts), IPublicAccountRepository
    {
        public async Task<PublicAccount?> FindByUsernameAsync(string normalizedUsername, CancellationToken cancellationToken = default) =>
            (await GetItemsAsync(item => item.NormalizedUsername == normalizedUsername)).FirstOrDefault();

        public async Task<PublicAccount?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken = default) =>
            (await GetItemsAsync(item => item.NormalizedEmail == normalizedEmail)).FirstOrDefault();

        public async Task<PublicAccount?> GetAccountAsync(string accountId, CancellationToken cancellationToken = default) =>
            (await GetItemsAsync(item => item.Id == accountId)).FirstOrDefault();

        public Task<PublicAccount> AddAccountAsync(PublicAccount account, CancellationToken cancellationToken = default) =>
            AddItemAsync(account);

        public Task UpdateAccountAsync(PublicAccount account, CancellationToken cancellationToken = default) =>
            UpdateContactsAsync(account, cancellationToken);

        private Task UpdateContactsAsync(PublicAccount updated, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            lock (scenario)
            {
                var account = scenario.Read<PublicAccount>(DbCollections.PublicAccounts)
                    .FirstOrDefault(item => item.Id == updated.Id && item.IsActive);
                if (account is not null)
                    scenario.Replace(DbCollections.PublicAccounts, account with
                    {
                        ContactHandles = updated.ContactHandles,
                        ShareContactsWithAttendees = updated.ShareContactsWithAttendees
                    });
            }
            return Task.CompletedTask;
        }

        public Task<bool> DisableAccountAsync(string accountId, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            lock (scenario)
            {
                var account = scenario.Read<PublicAccount>(DbCollections.PublicAccounts)
                    .FirstOrDefault(item => item.Id == accountId);
                if (account is null)
                    return Task.FromResult(false);
                if (account.IsActive)
                    scenario.Replace(DbCollections.PublicAccounts, account with
                    {
                        IsActive = false,
                        SecurityVersion = account.SecurityVersion + 1
                    });
                return Task.FromResult(true);
            }
        }

        public Task<PublicAccount?> RequestDeletionAsync(
            string accountId, string recoveryTokenHash, string site, int retentionDays, DateTime requestedAtUtc,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            lock (scenario)
            {
                var account = scenario.Read<PublicAccount>(DbCollections.PublicAccounts)
                    .FirstOrDefault(item => item.Id == accountId && item.IsActive && item.DeletionScheduledAtUtc == null);
                if (account is null)
                    return Task.FromResult<PublicAccount?>(null);
                var updated = account with
                {
                    IsActive = false,
                    SecurityVersion = account.SecurityVersion + 1,
                    DeletionRequestedAtUtc = requestedAtUtc,
                    DeletionScheduledAtUtc = null,
                    DeletionRetentionDays = retentionDays,
                    DeletionSite = site,
                    DeletionNoticeSentAtUtc = null,
                    DeletionRecoveryTokenHash = recoveryTokenHash,
                    DeletionProcessingLeaseUntilUtc = null,
                    DeletionNoticeAttemptCount = 0,
                    DeletionNoticeRetryAtUtc = requestedAtUtc,
                    DeletionNoticeLeaseUntilUtc = null
                };
                scenario.Replace(DbCollections.PublicAccounts, updated);
                return Task.FromResult<PublicAccount?>(updated);
            }
        }

        public Task<IReadOnlyList<PublicAccount>> ClaimDeletionNoticesAsync(
            DateTime nowUtc, DateTime leaseUntilUtc, int limit,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            lock (scenario)
            {
                var accounts = scenario.Read<PublicAccount>(DbCollections.PublicAccounts)
                    .Where(item => !item.IsActive && item.DeletionNoticeSentAtUtc is null &&
                                   item.DeletionRecoveryTokenHash is not null &&
                                   (item.DeletionNoticeRetryAtUtc is null || item.DeletionNoticeRetryAtUtc <= nowUtc) &&
                                   (item.DeletionNoticeLeaseUntilUtc is null || item.DeletionNoticeLeaseUntilUtc <= nowUtc))
                    .OrderBy(item => item.DeletionNoticeRetryAtUtc)
                    .Take(Math.Clamp(limit, 1, 100))
                    .Select(item => item with { DeletionNoticeLeaseUntilUtc = leaseUntilUtc })
                    .ToArray();
                foreach (var account in accounts)
                    scenario.Replace(DbCollections.PublicAccounts, account);
                return Task.FromResult<IReadOnlyList<PublicAccount>>(accounts);
            }
        }

        public Task<bool> MarkDeletionNoticeSentAsync(
            string accountId, DateTime leaseUntilUtc, DateTime sentAtUtc,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            lock (scenario)
            {
                var account = scenario.Read<PublicAccount>(DbCollections.PublicAccounts).FirstOrDefault(item =>
                    item.Id == accountId && !item.IsActive && item.DeletionNoticeSentAtUtc is null &&
                    item.DeletionNoticeLeaseUntilUtc == leaseUntilUtc && item.DeletionRetentionDays.HasValue);
                if (account is null)
                    return Task.FromResult(false);
                scenario.Replace(DbCollections.PublicAccounts, account with
                {
                    DeletionNoticeSentAtUtc = sentAtUtc,
                    DeletionScheduledAtUtc = sentAtUtc.AddDays(Math.Clamp(account.DeletionRetentionDays!.Value, 1, 365)),
                    DeletionNoticeLeaseUntilUtc = null
                });
                return Task.FromResult(true);
            }
        }

        public Task ReleaseDeletionNoticeClaimAsync(
            string accountId, DateTime leaseUntilUtc, DateTime retryAtUtc,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            lock (scenario)
            {
                var account = scenario.Read<PublicAccount>(DbCollections.PublicAccounts).FirstOrDefault(item =>
                    item.Id == accountId && item.DeletionNoticeLeaseUntilUtc == leaseUntilUtc &&
                    item.DeletionNoticeSentAtUtc is null);
                if (account is not null)
                    scenario.Replace(DbCollections.PublicAccounts, account with
                    {
                        DeletionNoticeAttemptCount = account.DeletionNoticeAttemptCount + 1,
                        DeletionNoticeRetryAtUtc = retryAtUtc,
                        DeletionNoticeLeaseUntilUtc = null
                    });
            }
            return Task.CompletedTask;
        }

        public Task<bool> CancelDeletionRequestAsync(
            string accountId, string recoveryTokenHash, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            lock (scenario)
            {
                var account = scenario.Read<PublicAccount>(DbCollections.PublicAccounts).FirstOrDefault(item =>
                    item.Id == accountId && !item.IsActive && item.DeletionRecoveryTokenHash == recoveryTokenHash &&
                    item.DeletionProcessingLeaseUntilUtc == null);
                if (account is null)
                    return Task.FromResult(false);
                scenario.Replace(DbCollections.PublicAccounts, ClearDeletion(account, true));
                return Task.FromResult(true);
            }
        }

        public Task<bool> RestoreDeletionRequestAsync(
            string accountId, string recoveryTokenHash, DateTime nowUtc,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            lock (scenario)
            {
                var account = scenario.Read<PublicAccount>(DbCollections.PublicAccounts).FirstOrDefault(item =>
                    item.Id == accountId && !item.IsActive && item.DeletionRecoveryTokenHash == recoveryTokenHash &&
                    item.DeletionScheduledAtUtc > nowUtc && item.DeletionProcessingLeaseUntilUtc == null);
                if (account is null)
                    return Task.FromResult(false);
                scenario.Replace(DbCollections.PublicAccounts, ClearDeletion(account, true));
                return Task.FromResult(true);
            }
        }

        public Task<PublicAccount?> StartAdministrativeDeletionAsync(
            string accountId, DateTime nowUtc, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            lock (scenario)
            {
                var account = scenario.Read<PublicAccount>(DbCollections.PublicAccounts).FirstOrDefault(item =>
                    item.Id == accountId && item.DeletionProcessingLeaseUntilUtc == null);
                if (account is null)
                    return Task.FromResult<PublicAccount?>(null);
                var updated = account with
                {
                    IsActive = false,
                    SecurityVersion = account.IsActive ? account.SecurityVersion + 1 : account.SecurityVersion,
                    DeletionRequestedAtUtc = nowUtc,
                    DeletionScheduledAtUtc = nowUtc,
                    DeletionNoticeSentAtUtc = nowUtc,
                    DeletionRetentionDays = null,
                    DeletionSite = null,
                    DeletionRecoveryTokenHash = null,
                    DeletionProcessingLeaseUntilUtc = nowUtc.AddHours(2),
                    DeletionNoticeRetryAtUtc = null,
                    DeletionNoticeLeaseUntilUtc = null
                };
                scenario.Replace(DbCollections.PublicAccounts, updated);
                return Task.FromResult<PublicAccount?>(updated);
            }
        }

        public Task<IReadOnlyList<PublicAccount>> ClaimDueDeletionRequestsAsync(
            DateTime nowUtc, DateTime leaseUntilUtc, int limit,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            lock (scenario)
            {
                var accounts = scenario.Read<PublicAccount>(DbCollections.PublicAccounts)
                    .Where(item => !item.IsActive && item.DeletionScheduledAtUtc <= nowUtc &&
                                   item.DeletionNoticeSentAtUtc is not null &&
                                   (item.DeletionProcessingLeaseUntilUtc is null ||
                                    item.DeletionProcessingLeaseUntilUtc <= nowUtc))
                    .OrderBy(item => item.DeletionScheduledAtUtc)
                    .Take(Math.Clamp(limit, 1, 100))
                    .Select(item => item with { DeletionProcessingLeaseUntilUtc = leaseUntilUtc })
                    .ToArray();
                foreach (var account in accounts)
                    scenario.Replace(DbCollections.PublicAccounts, account);
                return Task.FromResult<IReadOnlyList<PublicAccount>>(accounts);
            }
        }

        public Task ReleaseDeletionClaimAsync(
            string accountId, DateTime leaseUntilUtc, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            lock (scenario)
            {
                var account = scenario.Read<PublicAccount>(DbCollections.PublicAccounts).FirstOrDefault(item =>
                    item.Id == accountId && item.DeletionProcessingLeaseUntilUtc == leaseUntilUtc);
                if (account is not null)
                    scenario.Replace(DbCollections.PublicAccounts, account with { DeletionProcessingLeaseUntilUtc = null });
            }
            return Task.CompletedTask;
        }

        public Task<bool> CompleteAccountDeletionAsync(string accountId, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            lock (scenario)
            {
                var account = scenario.Read<PublicAccount>(DbCollections.PublicAccounts).FirstOrDefault(item =>
                    item.Id == accountId && !item.IsActive && item.DeletionProcessingLeaseUntilUtc != null);
                if (account is null)
                    return Task.FromResult(false);
                scenario.Delete<PublicAccount>(DbCollections.PublicAccounts, accountId);
                foreach (var session in scenario.Read<PublicAccountSession>(DbCollections.PublicAccountSessions)
                             .Where(item => item.AccountId == accountId).ToArray())
                    scenario.Delete<PublicAccountSession>(DbCollections.PublicAccountSessions, session.Id);
                return Task.FromResult(true);
            }
        }

        private static PublicAccount ClearDeletion(PublicAccount account, bool active) => account with
        {
            IsActive = active,
            SecurityVersion = account.SecurityVersion + 1,
            DeletionRequestedAtUtc = null,
            DeletionScheduledAtUtc = null,
            DeletionNoticeSentAtUtc = null,
            DeletionRetentionDays = null,
            DeletionSite = null,
            DeletionNoticeAttemptCount = 0,
            DeletionNoticeRetryAtUtc = null,
            DeletionNoticeLeaseUntilUtc = null,
            DeletionRecoveryTokenHash = null,
            DeletionProcessingLeaseUntilUtc = null
        };

        public Task UpdateProfileAsync(
            string accountId,
            string email,
            string normalizedEmail,
            string displayName,
            CancellationToken cancellationToken = default)
        {
            lock (scenario)
            {
                var account = scenario.Read<PublicAccount>(DbCollections.PublicAccounts).FirstOrDefault(item => item.Id == accountId);
                if (account is not null)
                {
                    var changed = account.NormalizedEmail != normalizedEmail;
                    scenario.Replace(DbCollections.PublicAccounts, account with
                    {
                        Email = email, NormalizedEmail = normalizedEmail, DisplayName = displayName,
                        EmailConfirmedAtUtc = changed ? null : account.EmailConfirmedAtUtc,
                        ConfirmedEmail = changed ? null : account.ConfirmedEmail,
                        ConfirmationTokenHash = changed ? null : account.ConfirmationTokenHash,
                        ConfirmationExpiresAtUtc = changed ? null : account.ConfirmationExpiresAtUtc,
                        ResetTokenHash = changed ? null : account.ResetTokenHash,
                        ResetExpiresAtUtc = changed ? null : account.ResetExpiresAtUtc,
                        ResetSecurityVersion = changed ? null : account.ResetSecurityVersion
                    });
                }
            }
            return Task.CompletedTask;
        }

        public Task<bool> IssueMailTokenAsync(string accountId, string normalizedEmail, int securityVersion,
            PublicAccountMailPurpose purpose, string tokenHash, DateTime expiresAtUtc, DateTime now, bool onlyIfExpired,
            CancellationToken cancellationToken = default)
        {
            lock (scenario)
            {
                var account = scenario.Read<PublicAccount>(DbCollections.PublicAccounts).FirstOrDefault(item =>
                    item.Id == accountId && item.IsActive && item.NormalizedEmail == normalizedEmail && item.SecurityVersion == securityVersion);
                if (account is null || (onlyIfExpired && account.ConfirmationTokenHash is not null && account.ConfirmationExpiresAtUtc > now))
                    return Task.FromResult(false);
                scenario.Replace(DbCollections.PublicAccounts, purpose == PublicAccountMailPurpose.PasswordReset
                    ? account with { ResetTokenHash = tokenHash, ResetExpiresAtUtc = expiresAtUtc, ResetSecurityVersion = securityVersion }
                    : account with { ConfirmationTokenHash = tokenHash, ConfirmationExpiresAtUtc = expiresAtUtc });
                return Task.FromResult(true);
            }
        }

        public Task<bool> ConsumeMailTokenAsync(string accountId, string normalizedEmail, int securityVersion,
            PublicAccountMailPurpose purpose, string tokenHash, DateTime now, string? passwordHash, string? salt,
            CancellationToken cancellationToken = default)
        {
            lock (scenario)
            {
                var account = scenario.Read<PublicAccount>(DbCollections.PublicAccounts).FirstOrDefault(item =>
                    item.Id == accountId && item.IsActive && item.NormalizedEmail == normalizedEmail && item.SecurityVersion == securityVersion);
                if (account is null) return Task.FromResult(false);
                if (purpose == PublicAccountMailPurpose.PasswordReset)
                {
                    if (passwordHash is null || salt is null) throw new ArgumentException("A reset requires a password hash and salt.");
                    if (account.ResetTokenHash != tokenHash || account.ResetExpiresAtUtc is null ||
                        account.ResetExpiresAtUtc <= now || account.ResetSecurityVersion != securityVersion) return Task.FromResult(false);
                    scenario.Replace(DbCollections.PublicAccounts, account with
                    {
                        PasswordHash = passwordHash, Salt = salt, SecurityVersion = securityVersion + 1,
                        ResetTokenHash = null, ResetExpiresAtUtc = null, ResetSecurityVersion = null
                    });
                }
                else
                {
                    if (account.ConfirmationTokenHash != tokenHash || account.ConfirmationExpiresAtUtc is null ||
                        account.ConfirmationExpiresAtUtc <= now) return Task.FromResult(false);
                    scenario.Replace(DbCollections.PublicAccounts, account with
                    {
                        EmailConfirmedAtUtc = now, ConfirmedEmail = normalizedEmail,
                        ConfirmationTokenHash = null, ConfirmationExpiresAtUtc = null
                    });
                }
                return Task.FromResult(true);
            }
        }

        public async Task<int> AdvanceWorkshopCapabilityGuideSeenVersionAsync(
            string accountId,
            int version,
            CancellationToken cancellationToken = default)
        {
            var account = await GetAccountAsync(accountId, cancellationToken);
            if (account is null)
                return 0;
            var updated = account with
            {
                WorkshopCapabilityGuideSeenVersion =
                    Math.Max(account.WorkshopCapabilityGuideSeenVersion, version)
            };
            await UpdateItemAsync(updated);
            return updated.WorkshopCapabilityGuideSeenVersion;
        }

        public async Task<IReadOnlyList<PublicAccount>> ListAccountsAsync(string? search, int page, int pageSize, CancellationToken cancellationToken = default)
        {
            var accounts = await GetItemsAsync(string.IsNullOrWhiteSpace(search)
                ? _ => true
                : item => item.Username.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase) ||
                          item.DisplayName.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase));
            return accounts.OrderBy(item => item.Username, StringComparer.OrdinalIgnoreCase)
                .Skip((Math.Clamp(page, 1, 10000) - 1) * Math.Clamp(pageSize, 1, 50))
                .Take(Math.Clamp(pageSize, 1, 50)).ToArray();
        }

        public async Task<long> CountAccountsAsync(string? search, CancellationToken cancellationToken = default)
        {
            var accounts = await GetItemsAsync(string.IsNullOrWhiteSpace(search)
                ? _ => true
                : item => item.Username.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase) ||
                          item.DisplayName.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase));
            return accounts.Count;
        }

        public Task<PublicAccountSession> AddSessionAsync(PublicAccountSession session, CancellationToken cancellationToken = default) =>
            Task.FromResult(scenario.Add(DbCollections.PublicAccountSessions, session));

        public async Task<PublicAccountSession?> FindActiveSessionAsync(string tokenHash, DateTime now, CancellationToken cancellationToken = default) =>
            scenario.Read<PublicAccountSession>(DbCollections.PublicAccountSessions)
                .FirstOrDefault(item => item.TokenHash == tokenHash && item.RevokedAt == null && item.ExpiresAt > now);

        public Task RevokeSessionAsync(string tokenHash, DateTime revokedAt, CancellationToken cancellationToken = default)
        {
            var session = scenario.Read<PublicAccountSession>(DbCollections.PublicAccountSessions)
                .FirstOrDefault(item => item.TokenHash == tokenHash && item.RevokedAt == null);
            if (session is not null)
                scenario.Replace(DbCollections.PublicAccountSessions, session with { RevokedAt = revokedAt });
            return Task.CompletedTask;
        }
    }

    public sealed class FeedbackMockRepository(IMockScenario scenario)
        : BaseMockRepository<Feedback>(scenario, DbCollections.Feedback), IFeedbackRepository
    {
        public async Task<Feedback?> GetAsync(string id, DateTime now, CancellationToken cancellationToken = default) =>
            (await GetItemsAsync(item => item.Id == id && item.ExpiresAtUtc > now)).FirstOrDefault();
        public async Task<Feedback?> FindByRequestIdAsync(string requestId, CancellationToken cancellationToken = default) =>
            (await GetItemsAsync(item => item.RequestId == requestId)).FirstOrDefault();
        public Task<Feedback> AddAsync(Feedback feedback, CancellationToken cancellationToken = default)
        {
            lock (scenario)
            {
                if (scenario.Read<Feedback>(DbCollections.Feedback).Any(item => item.RequestId == feedback.RequestId))
                    throw new FeedbackDuplicateRequestException();
                return AddItemAsync(feedback);
            }
        }
        public Task<(Feedback Feedback, bool Created)> AddSystemDiagnosticAsync(
            Feedback feedback, DateTime now, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var key = feedback.DiagnosticDeduplicationKey;
            if (feedback.Source != FeedbackSources.System || string.IsNullOrWhiteSpace(key))
                throw new ArgumentException("A system diagnostic deduplication key is required.", nameof(feedback));

            lock (scenario)
            {
                var matching = scenario.Read<Feedback>(_fileName)
                    .Where(item => item.DiagnosticDeduplicationKey == key)
                    .ToArray();
                var existing = matching.FirstOrDefault(item => item.ExpiresAtUtc > now);
                if (existing is not null)
                    return Task.FromResult((existing, false));

                foreach (var expired in matching.Where(item => item.ExpiresAtUtc <= now))
                    scenario.Delete<Feedback>(_fileName, expired.Id);

                return Task.FromResult((scenario.Add(_fileName, feedback), true));
            }
        }
        public async Task<IReadOnlyList<Feedback>> ListAsync(FeedbackStatus? status, string? application, int page, int pageSize, DateTime now, CancellationToken cancellationToken = default) =>
            (await GetItemsAsync(item => item.ExpiresAtUtc > now && (!status.HasValue || item.Status == status) &&
                (string.IsNullOrWhiteSpace(application) || item.Application == application)))
            .OrderByDescending(item => item.CreationDateTime).ThenByDescending(item => item.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToArray();
        public async Task<long> CountAsync(FeedbackStatus? status, string? application, DateTime now, CancellationToken cancellationToken = default) =>
            (await GetItemsAsync(item => item.ExpiresAtUtc > now && (!status.HasValue || item.Status == status) &&
                (string.IsNullOrWhiteSpace(application) || item.Application == application))).Count;
        public async Task<IReadOnlyList<Feedback>> ListForReporterAsync(
            string reporterAccountId, int page, int pageSize, DateTime now, CancellationToken cancellationToken = default) =>
            (await GetItemsAsync(item => item.ReporterAccountId == reporterAccountId && item.Application == "Workshop" && item.ExpiresAtUtc > now))
            .OrderByDescending(item => item.CreationDateTime).ThenByDescending(item => item.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToArray();
        public async Task<long> CountForReporterAsync(
            string reporterAccountId, DateTime now, CancellationToken cancellationToken = default) =>
            (await GetItemsAsync(item => item.ReporterAccountId == reporterAccountId && item.Application == "Workshop" &&
                item.ExpiresAtUtc > now)).Count;
        public async Task<long> CountUnreadForReporterAsync(
            string reporterAccountId, DateTime now, CancellationToken cancellationToken = default) =>
            (await GetItemsAsync(item => item.ReporterAccountId == reporterAccountId && item.Application == "Workshop" &&
                item.ExpiresAtUtc > now && item.Revision > (item.SeenRevision ?? 1))).Count;
        public Task<bool> AcknowledgeSeenRevisionAsync(
            string id, string reporterAccountId, long displayedRevision, DateTime now, CancellationToken cancellationToken = default)
        {
            lock (scenario)
            {
                var item = scenario.Read<Feedback>(DbCollections.Feedback).FirstOrDefault(candidate =>
                    candidate.Id == id && candidate.ReporterAccountId == reporterAccountId &&
                    candidate.Application == "Workshop" && candidate.ExpiresAtUtc > now &&
                    candidate.Revision >= displayedRevision);
                if (item is null || (item.SeenRevision ?? 1) >= displayedRevision)
                    return Task.FromResult(false);
                scenario.Replace(_fileName, item with { SeenRevision = displayedRevision });
                return Task.FromResult(true);
            }
        }
        public async Task<bool> UpdateStatusAsync(string id, FeedbackStatus status, long expectedRevision, DateTime updatedAtUtc, string? actorId, string? actorUsername, CancellationToken cancellationToken = default)
        {
            lock (scenario)
            {
                var item = scenario.Read<Feedback>(_fileName).FirstOrDefault(candidate =>
                    candidate.Id == id && candidate.ExpiresAtUtc > updatedAtUtc && candidate.Revision == expectedRevision);
                if (item is null) return false;
                if (item.Status == status) return true;
                scenario.Replace(_fileName, item with
                {
                    Status = status,
                    UpdatedAtUtc = updatedAtUtc,
                    UpdatedByAccountId = actorId,
                    UpdatedByUsername = actorUsername,
                    Revision = item.Revision + 1
                });
                return true;
            }
        }
        public async Task<bool> DeleteAsync(string id, DateTime now, CancellationToken cancellationToken = default)
        {
            var exists = await GetAsync(id, now, cancellationToken) is not null;
            if (exists) await DeleteItemAsync(id);
            return exists;
        }
    }

    public class UserMockRepository : BaseMockRepository<User>, IUserRepository
    {
        private static readonly object QuotaSync = new();
        public UserMockRepository(IMockScenario scenario) : base(scenario, "users")
        {
        }

        public async Task<User?> AuthenticateAsync(string username, string password)
        {
            var u = username.ToLower();
            var user = (await GetItemsAsync(x => x.Username.ToLower() == u || x.Email.ToLower() == u)).FirstOrDefault();
            if (user == null || !user.IsActive)
                return null;

            return UserRepository.VerifyPassword(password, user.PasswordHash, user.Salt) ? user : null;
        }

        public Task<ScriptStudioQuotaConsumption> ConsumeScriptStudioQuotaAsync(string userId, string period, CancellationToken cancellationToken = default)
        {
            lock (QuotaSync)
            {
                var user = scenario.Read<User>(_fileName).FirstOrDefault(x => x.Id == userId);
                if (user is null || user.ScriptStudioMonthlyQuota <= 0)
                    return Task.FromResult(new ScriptStudioQuotaConsumption(false, user?.ScriptStudioMonthlyQuota ?? 0, 0, 0, period));
                var used = user.ScriptStudioQuotaPeriod == period ? user.ScriptStudioQuotaUsed : 0;
                if (used >= user.ScriptStudioMonthlyQuota)
                    return Task.FromResult(new ScriptStudioQuotaConsumption(false, user.ScriptStudioMonthlyQuota, used, used, period));
                scenario.Replace(_fileName, user with { ScriptStudioQuotaPeriod = period, ScriptStudioQuotaUsed = used + 1 });
                return Task.FromResult(new ScriptStudioQuotaConsumption(true, user.ScriptStudioMonthlyQuota, used, used + 1, period));
            }
        }
    }

    public class ScriptStudioMockRepository(IMockScenario scenario) : BaseMockRepository<ScriptStudioChannelData>(scenario, "scriptStudio"), IScriptStudioRepository
    {
        public Task<ScriptStudioChannelData?> GetByChannelIdAsync(string channelId, CancellationToken cancellationToken = default) => Task.FromResult(scenario.Read<ScriptStudioChannelData>(_fileName).FirstOrDefault(x => x.ChannelId == channelId));
        public Task<ScriptStudioChannelData> UpsertAsync(ScriptStudioChannelData item, CancellationToken cancellationToken = default) { scenario.Replace(_fileName, item); return Task.FromResult(item); }
    }

    public class ScriptStudioGlobalPromptMockRepository(IMockScenario scenario) : BaseMockRepository<ScriptStudioGlobalPrompt>(scenario, "scriptStudioGlobalPrompt"), IScriptStudioGlobalPromptRepository
    {
        public Task<ScriptStudioGlobalPrompt?> GetCurrentAsync(CancellationToken cancellationToken = default) => Task.FromResult(scenario.Read<ScriptStudioGlobalPrompt>(_fileName).FirstOrDefault());
        public Task<ScriptStudioGlobalPrompt> SaveAsync(ScriptStudioGlobalPrompt item, CancellationToken cancellationToken = default) { scenario.Replace(_fileName, item); return Task.FromResult(item); }
    }

    public class ScriptStudioAuditMockRepository(IMockScenario scenario) : BaseMockRepository<ScriptStudioAuditEvent>(scenario, "scriptStudioAudit"), IScriptStudioAuditRepository
    {
        public Task DeleteExpiredAsync(DateTime utcNow, CancellationToken cancellationToken = default)
        {
            foreach (var item in scenario.Read<ScriptStudioAuditEvent>(_fileName).Where(x => x.ExpiresAtUtc <= utcNow)) scenario.Delete<ScriptStudioAuditEvent>(_fileName, item.Id);
            return Task.CompletedTask;
        }
    }

    public class UserGroupMockRepository : BaseMockRepository<UserGroup>, IUserGroupRepository
    {
        public UserGroupMockRepository(IMockScenario scenario) : base(scenario, "userGroups")
        {
        }

        public async Task<UserGroup?> GetByCodeAsync(string code)
        {
            var normalizedCode = code.Trim().ToLowerInvariant();
            return (await GetItemsAsync(group => group.Code.ToLower() == normalizedCode)).FirstOrDefault();
        }

        public async Task<IList<UserGroup>> GetByIdsAsync(IList<string> groupIds)
        {
            if (groupIds.Count == 0)
            {
                return [];
            }

            return await GetItemsAsync(group => groupIds.Contains(group.Id));
        }
    }

    public class ImpersonationGrantMockRepository : BaseMockRepository<ImpersonationGrant>, IImpersonationGrantRepository
    {
        private static readonly object RedemptionSync = new();

        public ImpersonationGrantMockRepository(IMockScenario scenario) : base(scenario, "impersonationGrants")
        {
        }

        public async Task<ImpersonationGrant?> GetByHashAsync(string grantHash)
            => (await GetItemsAsync(x => x.GrantHash == grantHash)).FirstOrDefault();

        public Task<ImpersonationGrant?> RedeemAsync(string grantHash, string sessionId, DateTime redeemedAt)
        {
            lock (RedemptionSync)
            {
                var grant = GetItemsAsync(x => x.GrantHash == grantHash &&
                    x.RedeemedAt == null && x.ExpiresAt > redeemedAt).GetAwaiter().GetResult().FirstOrDefault();
                if (grant is null)
                {
                    return Task.FromResult<ImpersonationGrant?>(null);
                }

                var redeemed = grant with { RedeemedAt = redeemedAt, SessionId = sessionId };
                UpdateItemAsync(redeemed).GetAwaiter().GetResult();
                return Task.FromResult<ImpersonationGrant?>(redeemed);
            }
        }
    }

    public class ImpersonationSessionMockRepository : BaseMockRepository<ImpersonationSession>, IImpersonationSessionRepository
    {
        private static readonly object EndSync = new();

        public ImpersonationSessionMockRepository(IMockScenario scenario) : base(scenario, "impersonationSessions")
        {
        }

        public async Task<ImpersonationSession?> GetByHashAsync(string sessionHash)
            => (await GetItemsAsync(x => x.SessionHash == sessionHash)).FirstOrDefault();

        public Task<bool> EndAsync(string sessionHash, DateTime endedAt, string reason)
        {
            lock (EndSync)
            {
                var session = GetItemsAsync(x => x.SessionHash == sessionHash && x.EndedAt == null)
                    .GetAwaiter().GetResult().FirstOrDefault();
                if (session is null)
                {
                    return Task.FromResult(false);
                }

                UpdateItemAsync(session with { EndedAt = endedAt, EndReason = reason })
                    .GetAwaiter().GetResult();
                return Task.FromResult(true);
            }
        }
    }

    public class ImpersonationAuditMockRepository : BaseMockRepository<ImpersonationAuditEvent>, IImpersonationAuditRepository
    {
        public ImpersonationAuditMockRepository(IMockScenario scenario) : base(scenario, "impersonationAuditEvents")
        {
        }
    }

    public class AuditEventMockRepository : BaseMockRepository<AuditEvent>, IAuditEventRepository
    {
        public AuditEventMockRepository(IMockScenario scenario) : base(scenario, "auditEvents") { }
    }

    public class LoginAttemptMockRepository : BaseMockRepository<LoginAttempt>, ILoginAttemptRepository
    {
        public LoginAttemptMockRepository(IMockScenario scenario) : base(scenario, "loginAttempts")
        {
        }

        public async Task<List<LoginAttempt>> GetRecentAttemptsByIpAsync(string ipAddress, TimeSpan timeWindow)
        {
            var cutoffTime = DateTime.UtcNow.Subtract(timeWindow);
            var items = await GetItemsAsync();
            return items.Where(a => a.IpAddress == ipAddress && a.AttemptTime >= cutoffTime)
                       .OrderByDescending(a => a.AttemptTime)
                       .ToList();
        }

        public async Task<List<LoginAttempt>> GetRecentAttemptsByUsernameAsync(string username, TimeSpan timeWindow)
        {
            var cutoffTime = DateTime.UtcNow.Subtract(timeWindow);
            var items = await GetItemsAsync();
            return items.Where(a => a.Username == username && a.AttemptTime >= cutoffTime)
                       .OrderByDescending(a => a.AttemptTime)
                       .ToList();
        }

        public async Task<int> GetFailedAttemptsCountByIpAsync(string ipAddress, TimeSpan timeWindow)
        {
            var cutoffTime = DateTime.UtcNow.Subtract(timeWindow);
            var items = await GetItemsAsync();
            return items.Count(a => a.IpAddress == ipAddress && !a.IsSuccessful && a.AttemptTime >= cutoffTime);
        }

        public async Task<int> GetFailedAttemptsCountByUsernameAsync(string username, TimeSpan timeWindow)
        {
            var cutoffTime = DateTime.UtcNow.Subtract(timeWindow);
            var items = await GetItemsAsync();
            return items.Count(a => a.Username == username && !a.IsSuccessful && a.AttemptTime >= cutoffTime);
        }

        public async Task<DateTime?> GetLastFailedAttemptTimeByIpAsync(string ipAddress)
        {
            var items = await GetItemsAsync();
            var lastAttempt = items.Where(a => a.IpAddress == ipAddress && !a.IsSuccessful)
                                  .OrderByDescending(a => a.AttemptTime)
                                  .FirstOrDefault();
            return lastAttempt?.AttemptTime;
        }

        public async Task<DateTime?> GetLastFailedAttemptTimeByUsernameAsync(string username)
        {
            var items = await GetItemsAsync();
            var lastAttempt = items.Where(a => a.Username == username && !a.IsSuccessful)
                                  .OrderByDescending(a => a.AttemptTime)
                                  .FirstOrDefault();
            return lastAttempt?.AttemptTime;
        }

        public async Task CleanupOldAttemptsAsync(TimeSpan olderThan)
        {
            var cutoffTime = DateTime.UtcNow.Subtract(olderThan);
            var items = await GetItemsAsync();
            var itemsToRemove = items.Where(a => a.AttemptTime < cutoffTime).ToList();
            foreach (var item in itemsToRemove)
            {
                await DeleteItemAsync(item.Id!);
            }
        }
    }

    public class PublishScheduleMockRepository : BaseMockRepository<PublishSchedule>, IPublishScheduleRepository
    {
        public PublishScheduleMockRepository(IMockScenario scenario) : base(scenario, "publishSchedules")
        {
        }
    }

    public class CustomFormMockRepository : BaseMockRepository<CustomForm>, ICustomFormRepository
    {
        public CustomFormMockRepository(IMockScenario scenario) : base(scenario, "customForms")
        {
        }

        public Task<IList<CustomForm>> GetActiveAsync(string? channelId = null) => GetItemsAsync(x => (channelId == null || x.ChannelId == channelId) && x.EffectiveLifecycle == CustomFormLifecycle.Online && x.EffectiveAccessMode == CustomFormAccessMode.Direct);

        public async Task<CustomForm?> GetByUrlAsync(string url, string? channelId = null)
            => (await GetItemsAsync(x => (channelId == null || x.ChannelId == channelId) && x.Url.ToLower() == url.ToLower())).FirstOrDefault();

        public async Task<IList<CustomForm>> GetBatchAsync(string? continuationToken, int batchSize)
        {
            var safeBatchSize = Math.Clamp(batchSize, 1, 200);
            var forms = await GetItemsAsync();
            var ordered = forms.OrderBy(x => x.Id, StringComparer.Ordinal);

            if (!string.IsNullOrWhiteSpace(continuationToken))
            {
                ordered = ordered.Where(x => string.CompareOrdinal(x.Id, continuationToken) > 0)
                    .OrderBy(x => x.Id, StringComparer.Ordinal);
            }

            return ordered.Take(safeBatchSize).ToList();
        }
    }

    public class SurveyMockRepository : BaseMockRepository<Survey>, ISurveyRepository
    {
        public SurveyMockRepository(IMockScenario scenario) : base(scenario, "surveys") { }
        public Task<IList<Survey>> GetEligibleAsync(string channelId, DateTime utcNow) => GetItemsAsync(x => x.ChannelId == channelId && x.IsPubliclyEligible(utcNow));
        public async Task<Survey?> GetByUrlAsync(string url, string channelId) => (await GetItemsAsync(x => x.ChannelId == channelId && x.Url.ToLower() == url.Trim().ToLower())).FirstOrDefault();
        public async Task<bool> ExistsReferencingFormAsync(string formId, string channelId)
            => (await GetItemsAsync(x => x.ChannelId == channelId
                && (x.Lifecycle == SurveyLifecycle.Draft || x.Lifecycle == SurveyLifecycle.Online)
                && x.FormIds.Contains(formId))).Count > 0;
    }

    public class CustomFormResponseMockRepository : BaseMockRepository<CustomFormResponseDocument>, ICustomFormResponseRepository
    {
        public CustomFormResponseMockRepository(IMockScenario scenario) : base(scenario, "customFormResponses")
        {
        }

        public async Task<IList<CustomFormResponseDocument>> GetByFormIdAsync(string formId, int limit = 500)
        {
            var safeLimit = Math.Clamp(limit, 1, 5000);
            return (await GetItemsAsync(x => x.FormId == formId))
                .OrderByDescending(x => x.SubmittedAt)
                .Take(safeLimit)
                .ToList();
        }

        public async Task<int> CountByFormIdAsync(string formId)
            => (await GetItemsAsync(x => x.FormId == formId)).Count;

        public async Task<bool> ExistsForFormAsync(string formId)
            => (await GetItemsAsync(x => x.FormId == formId)).Count > 0;

        public async Task<bool> UpsertByFormAndResponseIdAsync(CustomFormResponseDocument item)
        {
            var existing = (await GetItemsAsync(x => x.FormId == item.FormId && x.ResponseId == item.ResponseId)).FirstOrDefault();
            if (existing == null)
            {
                await AddItemAsync(item);
                return true;
            }

            await UpdateItemAsync(existing with
            {
                FormId = item.FormId,
                ResponseId = item.ResponseId,
                SubmittedAt = item.SubmittedAt,
                Answers = item.Answers
            });
            return false;
        }

        public async Task<IList<CustomFormResponseDocument>> ClaimBatchAsync(DateTime now, DateTime leaseUntil, string workerId, int batchSize)
        {
            var safeBatchSize = Math.Clamp(batchSize, 1, 500);
            var claimed = new List<CustomFormResponseDocument>();
            foreach (var item in (await GetItemsAsync()).OrderBy(x => x.SubmittedAt))
            {
                if (claimed.Count >= safeBatchSize)
                    break;

                var eligible = item.ProcessingStatus == ResponseProcessingStatus.Pending
                    || item.ProcessingStatus == ResponseProcessingStatus.Failed
                    || (item.ProcessingStatus == ResponseProcessingStatus.Claimed
                        && item.ProcessingLeaseUntil < now);
                if (!eligible)
                    continue;

                var updated = item with
                {
                    ProcessingStatus = ResponseProcessingStatus.Claimed,
                    ProcessingWorkerId = workerId,
                    ProcessingLeaseUntil = leaseUntil,
                    ProcessingAttemptCount = item.ProcessingAttemptCount + 1
                };
                await UpdateItemAsync(updated);
                claimed.Add(updated);
            }

            return claimed;
        }

        public Task<bool> MarkProcessedAsync(string formId, string responseId, string workerId)
            => UpdateStateAsync(formId, responseId, workerId, ResponseProcessingStatus.Processed, null);

        public Task<bool> MarkSkippedAsync(string formId, string responseId, string workerId, string reason)
            => UpdateStateAsync(formId, responseId, workerId, ResponseProcessingStatus.Skipped, reason);

        public Task<bool> MarkFailedAsync(string formId, string responseId, string workerId, string error)
            => UpdateStateAsync(formId, responseId, workerId, ResponseProcessingStatus.Failed, error);

        private async Task<bool> UpdateStateAsync(string formId, string responseId, string workerId, ResponseProcessingStatus state, string? error)
        {
            var item = (await GetItemsAsync(x => x.FormId == formId && x.ResponseId == responseId && x.ProcessingStatus == ResponseProcessingStatus.Claimed && x.ProcessingWorkerId == workerId)).FirstOrDefault();
            if (item is null)
                return false;

            await UpdateItemAsync(item with
            {
                ProcessingStatus = state,
                ProcessingWorkerId = null,
                ProcessingLeaseUntil = null,
                ProcessingLastError = error
            });
            return true;
        }
    }

    public class DigitalProductMockRepository : BaseMockRepository<DigitalProduct>, IDigitalProductRepository
    {
        public DigitalProductMockRepository(IMockScenario scenario) : base(scenario, "digitalProducts")
        {
        }

        public async Task<IList<DigitalProduct>> GetPublicCatalogAsync(int skip, int take)
        {
            var safeSkip = Math.Max(0, skip);
            var safeTake = Math.Clamp(take, 1, 500);
            return (await GetItemsAsync(x => x.IsActive))
                .OrderByDescending(x => x.CreationDateTime)
                .Skip(safeSkip)
                .Take(safeTake)
                .ToList();
        }

        public async Task<IList<DigitalProduct>> GetByCategoryIdAsync(string categoryId, int limit = 500)
        {
            var safeLimit = Math.Clamp(limit, 1, 2000);
            return (await GetItemsAsync(x => x.CategoryIds.Contains(categoryId)))
                .Take(safeLimit)
                .ToList();
        }
    }

    public class DigitalProductCategoryMockRepository : BaseMockRepository<DigitalProductCategory>, IDigitalProductCategoryRepository
    {
        public DigitalProductCategoryMockRepository(IMockScenario scenario) : base(scenario, "digitalProductCategories")
        {
        }

        public async Task<IList<DigitalProductCategory>> GetOrderedAsync(int skip, int take)
        {
            var safeSkip = Math.Max(0, skip);
            var safeTake = Math.Clamp(take, 1, 500);
            return (await GetItemsAsync())
                .OrderBy(x => x.DisplayOrder)
                .Skip(safeSkip)
                .Take(safeTake)
                .ToList();
        }
    }

    public class CustomerMockRepository : BaseMockRepository<Customer>, ICustomerRepository
    {
        public CustomerMockRepository(IMockScenario scenario) : base(scenario, "customers")
        {
        }
    }

    public class CartMockRepository : BaseMockRepository<Cart>, ICartRepository
    {
        public CartMockRepository(IMockScenario scenario) : base(scenario, "carts")
        {
        }
    }

    public class ShopOrderMockRepository : BaseMockRepository<ShopOrder>, IShopOrderRepository
    {
        public ShopOrderMockRepository(IMockScenario scenario) : base(scenario, "shopOrders") { }

        public async Task<ShopOrder?> GetByCustomerAndIdempotencyKeyAsync(string customerId, string idempotencyKey) =>
            (await GetItemsAsync(x => x.CustomerId == customerId && x.IdempotencyKey == idempotencyKey)).FirstOrDefault();

        public async Task<IList<ShopOrder>> GetByCustomerIdAsync(string customerId) =>
            (await GetItemsAsync(x => x.CustomerId == customerId)).OrderByDescending(x => x.CreationDateTime).ToList();
    }

    public class ShopCustomerSessionMockRepository : BaseMockRepository<ShopCustomerSession>, IShopCustomerSessionRepository
    {
        public ShopCustomerSessionMockRepository(IMockScenario scenario) : base(scenario, "shopCustomerSessions") { }

        public async Task<ShopCustomerSession?> GetActiveByTokenHashAsync(string tokenHash, DateTime now) =>
            (await GetItemsAsync(x => x.TokenHash == tokenHash && x.RevokedAt == null && x.ExpiresAt > now)).FirstOrDefault();
    }

    public class InsightTopicMockRepository : BaseMockRepository<InsightTopic>, IInsightTopicRepository
    {
        public InsightTopicMockRepository(IMockScenario scenario) : base(scenario, "insightTopics")
        {
        }
    }

    public class InsightNewsItemMockRepository : BaseMockRepository<InsightNewsItem>, IInsightNewsItemRepository
    {
        public InsightNewsItemMockRepository(IMockScenario scenario) : base(scenario, "insightNewsItems")
        {
        }
    }

    public class InsightContentPlanMockRepository : BaseMockRepository<InsightContentPlan>, IInsightContentPlanRepository
    {
        public InsightContentPlanMockRepository(IMockScenario scenario) : base(scenario, "insightContentPlans")
        {
        }
    }

    public class InsightSourceCursorMockRepository : BaseMockRepository<InsightSourceCursor>, IInsightSourceCursorRepository
    {
        public InsightSourceCursorMockRepository(IMockScenario scenario) : base(scenario, "insightSourceCursors")
        {
        }
    }

    public class InsightCommentAnalysisRunMockRepository : BaseMockRepository<InsightCommentAnalysisRun>, IInsightCommentAnalysisRunRepository
    {
        public InsightCommentAnalysisRunMockRepository(IMockScenario scenario) : base(scenario, "insightCommentAnalysisRuns")
        {
        }
    }

    public class CompetitionMockRepository : BaseMockRepository<Competition>, ICompetitionRepository
    {
        public CompetitionMockRepository(IMockScenario scenario) : base(scenario, "competitions")
        {
        }
    }

    public class UserChannelMockRepository : BaseMockRepository<UserChannel>, IUserChannelRepository
    {
        public UserChannelMockRepository(IMockScenario scenario) : base(scenario, "userChannels") { }

        public async Task<IList<UserChannel>> GetByUserIdAsync(string userId)
            => (await GetItemsAsync(uc => uc.UserId == userId && uc.IsActive));

        public async Task<IList<UserChannel>> GetByChannelIdAsync(string channelId)
            => (await GetItemsAsync(uc => uc.ChannelId == channelId && uc.IsActive));

        public async Task<UserChannel?> GetByUserAndChannelAsync(string userId, string channelId)
        {
            var all = await GetItemsAsync(uc => uc.UserId == userId && uc.ChannelId == channelId);
            return all.FirstOrDefault();
        }
    }

    public class UserChannelOwnerMockRepository : BaseMockRepository<UserChannelOwner>, IUserChannelOwnerRepository
    {
        public UserChannelOwnerMockRepository(IMockScenario scenario) : base(scenario, "userChannelOwners") { }

        public async Task<IList<UserChannelOwner>> GetByUserIdAsync(string userId)
            => (await GetItemsAsync(o => o.UserId == userId && o.IsActive));

        public async Task<IList<UserChannelOwner>> GetByChannelIdAsync(string channelId)
            => (await GetItemsAsync(o => o.ChannelId == channelId && o.IsActive));
    }

    public class UserRequestMockRepository : BaseMockRepository<UserRequest>, IUserRequestRepository
    {
        public UserRequestMockRepository(IMockScenario scenario) : base(scenario, "userRequests") { }
    }

    public sealed class PushSubscriptionMockRepository(IMockScenario scenario)
        : BaseMockRepository<PushChannelSubscription>(scenario, DbCollections.PushSubscriptions), IPushSubscriptionRepository
    {
        private readonly object sync = new();

        public Task<PushChannelSubscription?> GetByEndpointHashAsync(string endpointHash, CancellationToken cancellationToken = default)
            => Task.FromResult(scenario.Read<PushChannelSubscription>(_fileName).FirstOrDefault(item => item.EndpointHash == endpointHash));

        public Task<IReadOnlyList<PushChannelSubscription>> GetActiveByChannelsAsync(IReadOnlyCollection<string> channelIds, CancellationToken cancellationToken = default)
            => GetActiveByChannelsAndApplicationAsync(channelIds, string.Empty, cancellationToken);

        public Task<IReadOnlyList<PushChannelSubscription>> GetActiveByChannelsAndApplicationAsync(IReadOnlyCollection<string> channelIds, string applicationKey, CancellationToken cancellationToken = default)
        {
            if (channelIds.Count == 0) return Task.FromResult<IReadOnlyList<PushChannelSubscription>>([]);
            var wanted = channelIds.ToHashSet(StringComparer.Ordinal);
            IReadOnlyList<PushChannelSubscription> result = scenario.Read<PushChannelSubscription>(_fileName)
                .Where(item => item.IsActive && item.Scope == PushSubscriptionScope.Channel && item.ChannelIds.Any(wanted.Contains) &&
                    (string.IsNullOrWhiteSpace(applicationKey) || item.ApplicationKey == applicationKey))
                .ToList();
            return Task.FromResult(result);
        }

        public Task<IReadOnlyList<PushChannelSubscription>> GetActivePlatformByApplicationAsync(string applicationKey, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<PushChannelSubscription>>(scenario.Read<PushChannelSubscription>(_fileName)
                .Where(item => item.IsActive && item.Scope == PushSubscriptionScope.Platform &&
                    item.ChannelIds.Count == 0 && item.ApplicationKey == applicationKey)
                .ToList());

        public Task<PushChannelSubscription> UpsertAsync(PushChannelSubscription subscription, CancellationToken cancellationToken = default)
        {
            lock (sync)
            {
                var existing = scenario.Read<PushChannelSubscription>(_fileName).FirstOrDefault(item => item.EndpointHash == subscription.EndpointHash);
                if (existing is null)
                    return Task.FromResult(scenario.Add(_fileName, subscription));

                var merged = existing with
                {
                    Endpoint = subscription.Endpoint,
                    Keys = subscription.Keys,
                    ChannelIds = subscription.ChannelIds,
                    ApplicationKey = subscription.ApplicationKey,
                    Language = subscription.Language,
                    IsActive = subscription.IsActive,
                    UpdatedAt = subscription.UpdatedAt,
                    RevokedAt = subscription.RevokedAt
                };
                scenario.Replace(_fileName, merged);
                return Task.FromResult(merged);
            }
        }

        public Task<bool> DeactivateAsync(string endpointHash, DateTime revokedAt, CancellationToken cancellationToken = default)
        {
            lock (sync)
            {
                var existing = scenario.Read<PushChannelSubscription>(_fileName).FirstOrDefault(item => item.EndpointHash == endpointHash);
                if (existing is null || !existing.IsActive) return Task.FromResult(false);
                scenario.Replace(_fileName, existing with { IsActive = false, RevokedAt = revokedAt, UpdatedAt = revokedAt });
                return Task.FromResult(true);
            }
        }
    }

    public sealed class PushAudienceMockRepository(IMockScenario scenario)
        : BaseMockRepository<PushAudience>(scenario, DbCollections.PushAudiences), IPushAudienceRepository
    {
        public Task<PushAudience?> GetByCodeAsync(string code, CancellationToken cancellationToken = default)
            => Task.FromResult(scenario.Read<PushAudience>(_fileName).FirstOrDefault(item => item.Code == code));

        public Task<IList<PushAudience>> GetByIdsAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default)
        {
            var wanted = ids.ToHashSet(StringComparer.Ordinal);
            IList<PushAudience> result = scenario.Read<PushAudience>(_fileName).Where(item => wanted.Contains(item.Id)).ToList();
            return Task.FromResult(result);
        }
    }

    public sealed class PushNotificationTemplateMockRepository(IMockScenario scenario)
        : BaseMockRepository<PushNotificationTemplate>(scenario, DbCollections.PushNotificationTemplates), IPushNotificationTemplateRepository;

    public sealed class PushDispatchMockRepository(IMockScenario scenario)
        : BaseMockRepository<PushDispatch>(scenario, DbCollections.PushDispatches), IPushDispatchRepository
    {
        private readonly object sync = new();

        public Task<PushDispatch?> ClaimForSendingAsync(string dispatchId, PushDispatchState expectedState, DateTime now, CancellationToken cancellationToken = default)
        {
            lock (sync)
            {
                var item = scenario.Read<PushDispatch>(_fileName).FirstOrDefault(candidate => candidate.Id == dispatchId && candidate.State == expectedState);
                if (item is null) return Task.FromResult<PushDispatch?>(null);
                var updated = item with { State = PushDispatchState.Sending, QueuedAt = now };
                scenario.Replace(_fileName, updated);
                return Task.FromResult<PushDispatch?>(updated);
            }
        }

        public Task<IList<PushDispatch>> GetStalledAsync(DateTime olderThan, int limit, CancellationToken cancellationToken = default)
        {
            IList<PushDispatch> result = scenario.Read<PushDispatch>(_fileName)
                .Where(item => (item.State == PushDispatchState.Queued || item.State == PushDispatchState.Sending) && item.QueuedAt < olderThan)
                .OrderBy(item => item.QueuedAt)
                .Take(Math.Clamp(limit, 1, 1000))
                .ToList();
            return Task.FromResult(result);
        }
    }

    public sealed class PushDispatchRecipientMockRepository(IMockScenario scenario)
        : BaseMockRepository<PushDispatchRecipient>(scenario, DbCollections.PushDispatchRecipients), IPushDispatchRecipientRepository
    {
        private readonly object sync = new();

        public Task EnsurePendingAsync(PushDispatchRecipient recipient, CancellationToken cancellationToken = default)
        {
            lock (sync)
            {
                if (!scenario.Read<PushDispatchRecipient>(_fileName).Any(item => item.IdempotencyKey == recipient.IdempotencyKey))
                    scenario.Add(_fileName, recipient);
            }
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<PushDispatchRecipient>> ClaimBatchAsync(string dispatchId, int batchSize, DateTime now, TimeSpan lease, CancellationToken cancellationToken = default)
        {
            lock (sync)
            {
                var claimed = scenario.Read<PushDispatchRecipient>(_fileName)
                    .Where(item => item.DispatchId == dispatchId &&
                        (item.Status == PushDeliveryStatus.Pending ||
                         item.Status == PushDeliveryStatus.Sending && item.LastAttemptAt < now - lease))
                    .OrderBy(item => item.CreationDateTime)
                    .Take(batchSize)
                    .Select(item => item with { Status = PushDeliveryStatus.Sending, LastAttemptAt = now, AttemptCount = item.AttemptCount + 1 })
                    .ToList();
                foreach (var item in claimed) scenario.Replace(_fileName, item);
                return Task.FromResult<IReadOnlyList<PushDispatchRecipient>>(claimed);
            }
        }

        public Task MarkSentAsync(string recipientId, DateTime sentAt, CancellationToken cancellationToken = default)
            => UpdateStatusAsync(recipientId, PushDeliveryStatus.Sent, sentAt, null);

        public Task MarkSuppressedAsync(string recipientId, string reason, DateTime suppressedAt, CancellationToken cancellationToken = default)
            => UpdateStatusAsync(recipientId, PushDeliveryStatus.Suppressed, suppressedAt, reason);

        public Task MarkFailedAsync(string recipientId, string reason, bool retryable, DateTime failedAt, CancellationToken cancellationToken = default)
            => UpdateStatusAsync(recipientId, retryable ? PushDeliveryStatus.Pending : PushDeliveryStatus.Failed, failedAt, reason);

        private Task UpdateStatusAsync(string recipientId, PushDeliveryStatus status, DateTime at, string? reason)
        {
            lock (sync)
            {
                var item = scenario.Read<PushDispatchRecipient>(_fileName).FirstOrDefault(candidate => candidate.Id == recipientId);
                if (item is not null)
                    scenario.Replace(_fileName, item with
                    {
                        Status = status,
                        FailureReason = reason,
                        SentAt = status == PushDeliveryStatus.Sent ? at : item.SentAt,
                        FailedAt = status is PushDeliveryStatus.Failed or PushDeliveryStatus.Suppressed ? at : item.FailedAt
                    });
            }
            return Task.CompletedTask;
        }
    }
}
