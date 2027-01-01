using MorWalPizVideo.Server.Models;
using MorWalPizVideo.Models.Models;
using System.Linq.Expressions;

namespace MorWalPizVideo.Server.Services.Interfaces
{
    public interface IRepository<T> where T : BaseEntity
    {
        Task<T> GetItemAsync(string id);
        Task<IList<T>> GetItemsAsync();
        Task<IList<T>> GetItemsAsync(Expression<Func<T, bool>> predicate);
        Task<T> AddItemAsync(T item);
        Task UpdateItemAsync(T item);
        Task DeleteItemAsync(string id);
    }

    public interface IPublicAccountRepository
    {
        Task<PublicAccount?> FindByUsernameAsync(string normalizedUsername, CancellationToken cancellationToken = default);
        Task<PublicAccount?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken = default);
        Task<PublicAccount?> GetAccountAsync(string accountId, CancellationToken cancellationToken = default);
        Task<PublicAccount> AddAccountAsync(PublicAccount account, CancellationToken cancellationToken = default);
        Task UpdateAccountAsync(PublicAccount account, CancellationToken cancellationToken = default);
        Task<bool> DisableAccountAsync(string accountId, CancellationToken cancellationToken = default);
        Task<PublicAccount?> RequestDeletionAsync(string accountId, string recoveryTokenHash, string site,
            int retentionDays, DateTime requestedAtUtc, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<PublicAccount>> ClaimDeletionNoticesAsync(DateTime nowUtc, DateTime leaseUntilUtc,
            int limit, CancellationToken cancellationToken = default);
        Task<bool> MarkDeletionNoticeSentAsync(string accountId, DateTime leaseUntilUtc, DateTime sentAtUtc,
            CancellationToken cancellationToken = default);
        Task ReleaseDeletionNoticeClaimAsync(string accountId, DateTime leaseUntilUtc, DateTime retryAtUtc,
            CancellationToken cancellationToken = default);
        Task<bool> CancelDeletionRequestAsync(string accountId, string recoveryTokenHash, CancellationToken cancellationToken = default);
        Task<bool> RestoreDeletionRequestAsync(string accountId, string recoveryTokenHash, DateTime nowUtc,
            CancellationToken cancellationToken = default);
        Task<PublicAccount?> StartAdministrativeDeletionAsync(string accountId, DateTime nowUtc,
            CancellationToken cancellationToken = default);
        Task<IReadOnlyList<PublicAccount>> ClaimDueDeletionRequestsAsync(DateTime nowUtc, DateTime leaseUntilUtc,
            int limit, CancellationToken cancellationToken = default);
        Task ReleaseDeletionClaimAsync(string accountId, DateTime leaseUntilUtc, CancellationToken cancellationToken = default);
        Task<bool> CompleteAccountDeletionAsync(string accountId, CancellationToken cancellationToken = default);
        Task UpdateProfileAsync(string accountId, string email, string normalizedEmail, string displayName, CancellationToken cancellationToken = default);
        Task<bool> IssueMailTokenAsync(string accountId, string normalizedEmail, int securityVersion, PublicAccountMailPurpose purpose, string tokenHash, DateTime expiresAtUtc, DateTime now, bool onlyIfExpired, CancellationToken cancellationToken = default);
        Task<bool> ConsumeMailTokenAsync(string accountId, string normalizedEmail, int securityVersion, PublicAccountMailPurpose purpose, string tokenHash, DateTime now, string? passwordHash, string? salt, CancellationToken cancellationToken = default);
        Task<int> AdvanceWorkshopCapabilityGuideSeenVersionAsync(string accountId, int version, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<PublicAccount>> ListAccountsAsync(string? search, int page, int pageSize, CancellationToken cancellationToken = default);
        Task<long> CountAccountsAsync(string? search, CancellationToken cancellationToken = default);
        Task<PublicAccountSession> AddSessionAsync(PublicAccountSession session, CancellationToken cancellationToken = default);
        Task<PublicAccountSession?> FindActiveSessionAsync(string tokenHash, DateTime now, CancellationToken cancellationToken = default);
        Task RevokeSessionAsync(string tokenHash, DateTime revokedAt, CancellationToken cancellationToken = default);
    }
    public interface IFeedbackRepository
    {
        Task<Feedback?> GetAsync(string id, DateTime now, CancellationToken cancellationToken = default);
        Task<Feedback?> FindByRequestIdAsync(string requestId, CancellationToken cancellationToken = default);
        Task<Feedback> AddAsync(Feedback feedback, CancellationToken cancellationToken = default);
        Task<(Feedback Feedback, bool Created)> AddSystemDiagnosticAsync(
            Feedback feedback, DateTime now, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<Feedback>> ListAsync(FeedbackStatus? status, string? application, int page, int pageSize, DateTime now, CancellationToken cancellationToken = default);
        Task<long> CountAsync(FeedbackStatus? status, string? application, DateTime now, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<Feedback>> ListForReporterAsync(string reporterAccountId, int page, int pageSize, DateTime now, CancellationToken cancellationToken = default);
        Task<long> CountForReporterAsync(string reporterAccountId, DateTime now, CancellationToken cancellationToken = default);
        Task<long> CountUnreadForReporterAsync(string reporterAccountId, DateTime now, CancellationToken cancellationToken = default);
        Task<bool> AcknowledgeSeenRevisionAsync(string id, string reporterAccountId, long displayedRevision, DateTime now, CancellationToken cancellationToken = default);
        Task<bool> UpdateStatusAsync(string id, FeedbackStatus status, long expectedRevision, DateTime updatedAtUtc, string? actorId, string? actorUsername, CancellationToken cancellationToken = default);
        Task<bool> DeleteAsync(string id, DateTime now, CancellationToken cancellationToken = default);
    }
    public interface IYouTubeContentRepository : IRepository<YouTubeContent>
    {
        Task<bool> UpdateMutableFieldsAsync(YouTubeContent entity);
        Task<VideoReferenceAppendResult> AddVideoReferenceAsync(string matchId, VideoRef videoReference);
        Task<bool> RemoveVideoReferenceAsync(string matchId, string youtubeId);
        Task<bool> RemoveVideoReferenceAsync(string matchId, VideoRef expectedReference);
        Task<bool> RemoveEmbeddedYouTubeLinksAsync(string matchId);
        Task<IList<VideoPublication>> GetPublicationsAsync(DateTime fromInclusive, DateTime toExclusive, string? channelId = null);
        Task<IList<YouTubeContent>> GetOwnedAsync(string userId, IList<string> channelIds);
        Task<IList<YouTubeContent>> GetPublicOrderedAsync(bool includePrivate, int skip, int take);
        Task<long> CountPublicAsync(bool includePrivate);
        Task<IList<YouTubeContent>> GetPublicOrderedForChannelAsync(string channelId, int skip, int take);
        Task<long> CountPublicForChannelAsync(string channelId);
        Task<YouTubeContent?> GetByUrlAsync(string url, bool includePrivate);
        Task<IList<YouTubeContent>> GetByIdsAsync(IList<string> ids, bool includePrivate);
    }

    public interface ISocialAssetRepository : IRepository<SocialAsset>
    {
        Task<SocialAsset?> GetByIdempotencyKeyAsync(string channelId, string idempotencyKey);
    }

    public interface IVideoImporterChannelSettingsRepository : IRepository<VideoImporterChannelSettings>
    {
        Task<VideoImporterChannelSettings?> GetByChannelIdAsync(string channelId, CancellationToken cancellationToken = default);
        Task<VideoImporterChannelSettings> UpsertByChannelIdAsync(VideoImporterChannelSettings settings, CancellationToken cancellationToken = default);
    }

    public enum VideoReferenceAppendResult
    {
        Added,
        Duplicate,
        NotFound
    }

    public sealed record VideoReferenceAppendOutcome(
        VideoReferenceAppendResult AppendResult,
        string? CacheStatus,
        string? CacheError = null);

    public sealed record VideoPublication(string VideoId, string Title, DateTime PublishedAt);
    public interface IProductRepository : IRepository<Product>
    {
        Task<IList<Product>> GetPublicOrderedAsync(int skip, int take);
        Task<IList<Product>> GetPublicOrderedAsync(string channelId, int skip, int take);
    }
    public interface IProductCategoryRepository : IRepository<ProductCategory> { }
    public interface IYTChannelRepository : IRepository<YTChannel> { }
    public interface ISponsorRepository : IRepository<Sponsor> { }
    public interface IPartnerRepository : IRepository<Partner> { }
    public interface ICampaignRepository : IRepository<Campaign> { }
    public interface ISponsorApplyRepository : IRepository<SponsorApply> { }
    public interface IPageRepository : IRepository<Page>
    {
        Task<Page?> GetByUrlAsync(string url, string? channelId = null);
    }
    public interface IChannelNavigationRepository : IRepository<ChannelNavigation>
    {
        Task<ChannelNavigation?> GetByChannelIdAsync(string channelId);
    }
    public interface IQueryLinkRepository : IRepository<QueryLink> { }
    public interface IPublishScheduleRepository : IRepository<PublishSchedule> { }
    public interface ICalendarEventRepository : IRepository<CalendarEvent>
    {
        Task<IList<CalendarEvent>> GetRecentAsync(DateTime fromInclusive, int limit);
        Task<bool> ReplaceAsync(CalendarEvent entity, long expectedRevision);
        Task<bool> DeleteAsync(string channelId, string id, long expectedRevision);
    }
    public interface ICompilationRepository : IRepository<Compilation>
    {
        Task<Compilation?> GetByUrlAsync(string url);
    }
    public interface IShortLinkRepository : IRepository<ShortLink>
    {
        // Indexed canonical lookup by normalized code; comparison is case-insensitive for legacy compatibility.
        Task<ShortLink?> GetByCodeAsync(string code);
        // Atomically replace the canonical record for a normalized code, or insert it when absent.
        Task<ShortLink> ReplaceByNormalizedCodeAsync(ShortLink link, CancellationToken cancellationToken = default);
        // Atomic counter increment, avoiding the read-modify-replace race on click tracking.
        Task<int> IncrementClicksAsync(string id);
        Task<int> IncrementClicksAsync(string id, ShortLinkRequestCategory category, DateTime timestamp);
        Task<ShortLink?> GetByCampaignIdAsync(string campaignId);
        Task<ShortLink> AddArticleShortLinkAsync(ShortLink link);
    }
    public interface IShortLinkRequestEventRepository : IRepository<ShortLinkRequestEvent>
    {
        Task<IList<ShortLinkRequestEvent>> GetByShortLinkIdAsync(string shortLinkId, DateTime fromInclusive, DateTime toExclusive, CancellationToken cancellationToken = default);
    }
    public interface IQuickLinksRepository : IRepository<QuickLinks>
    {
        Task<QuickLinks?> GetByUrlAsync(string url);
    }
    public interface IChannelNewsRepository : IRepository<ChannelNews> { }
    public interface IEditorialProductionCardRepository : IRepository<EditorialProductionCard> { }
    public interface IGalleryRepository : IRepository<Gallery>
    {
        Task<Gallery?> GetBySlugAsync(string channelId, string slug);
        Task<int> IncrementDownloadCountAsync(string id);
    }
    public interface IConfigurationRepository : IRepository<MorWalPizConfiguration> { }
    public interface IScriptStudioRepository : IRepository<ScriptStudioChannelData>
    {
        Task<ScriptStudioChannelData?> GetByChannelIdAsync(string channelId, CancellationToken cancellationToken = default);
        Task<ScriptStudioChannelData> UpsertAsync(ScriptStudioChannelData item, CancellationToken cancellationToken = default);
    }
    public interface IScriptStudioGlobalPromptRepository : IRepository<ScriptStudioGlobalPrompt>
    {
        Task<ScriptStudioGlobalPrompt?> GetCurrentAsync(CancellationToken cancellationToken = default);
        Task<ScriptStudioGlobalPrompt> SaveAsync(ScriptStudioGlobalPrompt item, CancellationToken cancellationToken = default);
    }
    public interface IScriptStudioAuditRepository : IRepository<ScriptStudioAuditEvent>
    {
        Task DeleteExpiredAsync(DateTime utcNow, CancellationToken cancellationToken = default);
    }
    public interface ICategoryRepository : IRepository<Category>
    {
    }
    public interface ICustomFormRepository : IRepository<CustomForm>
    {
        Task<IList<CustomForm>> GetActiveAsync(string? channelId = null);
        Task<CustomForm?> GetByUrlAsync(string url, string? channelId = null);
        Task<IList<CustomForm>> GetBatchAsync(string? continuationToken, int batchSize);
    }

    public interface ICustomFormResponseRepository : IRepository<CustomFormResponseDocument>
    {
        Task<IList<CustomFormResponseDocument>> GetByFormIdAsync(string formId, int limit = 500);
        Task<int> CountByFormIdAsync(string formId);
        Task<bool> ExistsForFormAsync(string formId);
        Task<bool> UpsertByFormAndResponseIdAsync(CustomFormResponseDocument item);
        Task<IList<CustomFormResponseDocument>> ClaimBatchAsync(DateTime now, DateTime leaseUntil, string workerId, int batchSize);
        Task<bool> MarkProcessedAsync(string formId, string responseId, string workerId);
        Task<bool> MarkSkippedAsync(string formId, string responseId, string workerId, string reason);
        Task<bool> MarkFailedAsync(string formId, string responseId, string workerId, string error);
    }

    public interface ISurveyRepository : IRepository<Survey>
    {
        Task<IList<Survey>> GetEligibleAsync(string channelId, DateTime utcNow);
        Task<Survey?> GetByUrlAsync(string url, string channelId);
        Task<bool> ExistsReferencingFormAsync(string formId, string channelId);
    }

    public interface IAskCampaignRepository : IRepository<AskCampaign>
    {
        Task<AskCampaign?> GetByChannelAndSlugAsync(string channelId, string slug);
        Task<IList<AskCampaign>> GetByChannelIdAsync(string channelId);
    }

    public interface IAskSubmissionRepository : IRepository<AskSubmission>
    {
        Task<IList<AskSubmission>> GetByCampaignIdAsync(string campaignId, int limit = 500);
        Task<int> CountByCampaignIdAsync(string campaignId);
        Task<AskSubmission?> GetByIdempotencyKeyAsync(string campaignId, string idempotencyKey);
        Task<bool> HasRecentDuplicateAsync(string campaignId, string contentHash, DateTime since);
        Task<int> DeleteExpiredAsync(DateTime now);
    }
    public interface IAskReactionRepository : IRepository<AskReaction>
    {
        Task<bool> ExistsAsync(string submissionId, string fingerprint);
        Task<int> CountBySubmissionIdAsync(string submissionId);
    }
    public interface IFaqRepository : IRepository<Faq>
    {
        Task<IList<Faq>> GetPublicAsync(string? categoryId = null);
    }
    public interface IFaqCategoryRepository : IRepository<FaqCategory> { }
    public interface IFaqAnswerRepository : IRepository<FaqAnswer>
    {
        Task<IList<FaqAnswer>> GetByFaqIdAsync(string faqId);
        Task<IList<FaqAnswer>> GetByFaqIdAndChannelIdAsync(string faqId, string channelId);
        Task<IList<FaqAnswer>> GetByChannelIdAsync(string channelId);
        Task<int> IncrementVoteAsync(string id, FaqVoteValue value, int delta);
        Task<bool> SetVoteCountsAsync(string id, int helpfulVotes, int notHelpfulVotes);
    }
    public interface IFaqCandidateRepository : IRepository<FaqCandidate> { }
    public interface IFaqVoteRepository : IRepository<FaqVote>
    {
        Task<FaqVote?> GetByAnswerAndUserAsync(string answerId, string userId);
        Task<IReadOnlyList<FaqVoteCountSnapshot>> GetCountsByAnswerIdsAsync(IReadOnlyCollection<string> answerIds);
    }

    public sealed record FaqVoteCountSnapshot(string AnswerId, int HelpfulVotes, int NotHelpfulVotes, DateTime LatestUpdatedAt)
    {
        public int TotalVotes => HelpfulVotes + NotHelpfulVotes;
    }

    // Insights repositories
    public interface IInsightTopicRepository : IRepository<InsightTopic> { }
    public interface IInsightNewsItemRepository : IRepository<InsightNewsItem> { }
    public interface IInsightContentPlanRepository : IRepository<InsightContentPlan> { }
    public interface IInsightSourceCursorRepository : IRepository<InsightSourceCursor> { }
    public interface IInsightCommentAnalysisRunRepository : IRepository<InsightCommentAnalysisRun> { }

    // Shop repositories
    public interface IDigitalProductRepository : IRepository<DigitalProduct>
    {
        Task<IList<DigitalProduct>> GetByCategoryIdAsync(string categoryId, int limit = 500);
        Task<IList<DigitalProduct>> GetPublicCatalogAsync(int skip, int take);
    }
    public interface IDigitalProductCategoryRepository : IRepository<DigitalProductCategory>
    {
        Task<IList<DigitalProductCategory>> GetOrderedAsync(int skip, int take);
    }
    public interface ICustomerRepository : IRepository<Customer> { }
    public interface ICartRepository : IRepository<Cart> { }
    public interface IShopOrderRepository : IRepository<ShopOrder>
    {
        Task<ShopOrder?> GetByCustomerAndIdempotencyKeyAsync(string customerId, string idempotencyKey);
        Task<IList<ShopOrder>> GetByCustomerIdAsync(string customerId);
    }
    public interface IShopCustomerSessionRepository : IRepository<ShopCustomerSession>
    {
        Task<ShopCustomerSession?> GetActiveByTokenHashAsync(string tokenHash, DateTime now);
    }

    // Shooting ITA repositories
    public interface ICompetitionRepository : IRepository<Competition> { }
    public interface IUserChannelRepository : IRepository<UserChannel>
    {
        Task<IList<UserChannel>> GetByUserIdAsync(string userId);
        Task<IList<UserChannel>> GetByChannelIdAsync(string channelId);
        Task<UserChannel?> GetByUserAndChannelAsync(string userId, string channelId);
    }
    public interface IUserChannelOwnerRepository : IRepository<UserChannelOwner>
    {
        Task<IList<UserChannelOwner>> GetByUserIdAsync(string userId);
        Task<IList<UserChannelOwner>> GetByChannelIdAsync(string channelId);
    }
    public interface IUserRequestRepository : IRepository<UserRequest> { }
    public interface INewsletterRepository : IRepository<Newsletter>
    {
        Task<Newsletter?> ClaimForSendingAsync(string channelId, string newsletterId, NewsletterState expectedState, DateTime now, DateTime? expectedScheduledAtUtc = null, CancellationToken cancellationToken = default);
        Task<IList<Newsletter>> GetDueScheduledAsync(DateTime now, int limit, CancellationToken cancellationToken = default);
    }
    public interface INewsletterTemplateRepository : IRepository<NewsletterTemplate> { }
    public interface INewsletterUserRepository : IRepository<NewsletterUser>
    {
        Task<NewsletterUser?> ConsumeConfirmationAsync(string channelId, string tokenHash, DateTime now, CancellationToken cancellationToken = default);
        Task<NewsletterUser?> ConsumeUnsubscribeAsync(string channelId, string tokenHash, DateTime now, CancellationToken cancellationToken = default);
    }
    public interface INewsletterRecipientRepository : IRepository<NewsletterRecipient> { }
    public interface INewsletterRecipientDispatchRepository
    {
        Task EnsurePendingAsync(NewsletterRecipient recipient, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<NewsletterRecipient>> ClaimBatchAsync(string channelId, string newsletterId, int batchSize, DateTime now, TimeSpan lease, CancellationToken cancellationToken = default);
        Task MarkSentAsync(string recipientId, string? providerMessageId, DateTime sentAt, CancellationToken cancellationToken = default);
        Task MarkSuppressedAsync(string recipientId, string reason, DateTime suppressedAt, CancellationToken cancellationToken = default);
        Task MarkFailedAsync(string recipientId, string reason, bool retryable, DateTime failedAt, CancellationToken cancellationToken = default);
    }
    public interface INewsletterEventRepository : IRepository<NewsletterEvent>
    {
        Task RecordClickAsync(string channelId, string newsletterId, string shortLinkCode, DateTime occurredAt, CancellationToken cancellationToken = default);
    }

    public interface IPushSubscriptionRepository : IRepository<PushChannelSubscription>
    {
        Task<PushChannelSubscription?> GetByEndpointHashAsync(string endpointHash, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<PushChannelSubscription>> GetActiveByChannelsAsync(IReadOnlyCollection<string> channelIds, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<PushChannelSubscription>> GetActiveByChannelsAndApplicationAsync(IReadOnlyCollection<string> channelIds, string applicationKey, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<PushChannelSubscription>> GetActivePlatformByApplicationAsync(string applicationKey, CancellationToken cancellationToken = default);
        Task<PushChannelSubscription> UpsertAsync(PushChannelSubscription subscription, CancellationToken cancellationToken = default);
        Task<bool> DeactivateAsync(string endpointHash, DateTime revokedAt, CancellationToken cancellationToken = default);
    }

    public interface IPushAudienceRepository : IRepository<PushAudience>
    {
        Task<PushAudience?> GetByCodeAsync(string code, CancellationToken cancellationToken = default);
        Task<IList<PushAudience>> GetByIdsAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default);
    }
    public interface IPushNotificationTemplateRepository : IRepository<PushNotificationTemplate> { }

    public interface IPushDispatchRepository : IRepository<PushDispatch>
    {
        Task<PushDispatch?> ClaimForSendingAsync(string dispatchId, PushDispatchState expectedState, DateTime now, CancellationToken cancellationToken = default);
        Task<IList<PushDispatch>> GetStalledAsync(DateTime olderThan, int limit, CancellationToken cancellationToken = default);
    }

    public interface IPushDispatchRecipientRepository : IRepository<PushDispatchRecipient>
    {
        Task EnsurePendingAsync(PushDispatchRecipient recipient, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<PushDispatchRecipient>> ClaimBatchAsync(string dispatchId, int batchSize, DateTime now, TimeSpan lease, CancellationToken cancellationToken = default);
        Task MarkSentAsync(string recipientId, DateTime sentAt, CancellationToken cancellationToken = default);
        Task MarkSuppressedAsync(string recipientId, string reason, DateTime suppressedAt, CancellationToken cancellationToken = default);
        Task MarkFailedAsync(string recipientId, string reason, bool retryable, DateTime failedAt, CancellationToken cancellationToken = default);
    }

    public interface IUserGroupRepository : IRepository<UserGroup>
    {
        Task<UserGroup?> GetByCodeAsync(string code);
        Task<IList<UserGroup>> GetByIdsAsync(IList<string> groupIds);
    }

    public interface IImpersonationGrantRepository : IRepository<ImpersonationGrant>
    {
        Task<ImpersonationGrant?> GetByHashAsync(string grantHash);
        Task<ImpersonationGrant?> RedeemAsync(string grantHash, string sessionId, DateTime redeemedAt);
    }

    public interface IImpersonationSessionRepository : IRepository<ImpersonationSession>
    {
        Task<ImpersonationSession?> GetByHashAsync(string sessionHash);
        Task<bool> EndAsync(string sessionHash, DateTime endedAt, string reason);
    }

    public interface IImpersonationAuditRepository : IRepository<ImpersonationAuditEvent>;
    public interface IAuditEventRepository : IRepository<AuditEvent>;
}
