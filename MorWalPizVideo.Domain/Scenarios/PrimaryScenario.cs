using MorWalPizVideo.Models.Models;
using MorWalPizVideo.Models.Models.Workshop;
using MorWalPizVideo.Domain.Security;
using MorWalPizVideo.Models.Constraints;
using MorWalPizVideo.Server.Models;
using System.Security.Cryptography;

namespace MorWalPizVideo.Domain.Scenarios;

public class PrimaryScenario : BaseScenario
{
    public const string AdminUsername = "MorWalPiz";
    public const string AdminEmail = "morwalpiz@example.test";
    public const string AdminPassword = "MockPassword123!";
    private const string AdminPasswordSalt = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8=";
    public const string AdminUserId = "100000000000000000000001";
    public const string MatchId = "200000000000000000000001";
    public const string VideoId = "scenario-video-1";
    public const string ChannelId = "UCQRMDE-gxoD43w2q-QCVmIA";
    public const string StandaloneShortLinkCode = "test1";
    public const string ChannelShortLinkCode = "channel1";
    public const string AdminGroupId = "700000000000000000000001";
    public const string ContributorGroupId = "700000000000000000000002";

    private static readonly DateTime CreatedAt = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    protected override void Initialize()
    {
        var category = new Category("Scenario category", "Canonical mock category")
        {
            Id = "300000000000000000000001",
            ChannelId = ChannelId,
            CreationDateTime = CreatedAt
        };
        var categoryReference = new CategoryRef(category.Id, category.Title);
        var video = new VideoRef(VideoId, [categoryReference], "Scenario video", "Canonical mock video",
            publishedAt: DateTime.UtcNow.Date.AddDays(-7), channelIds: [ChannelId])
        {
            CreationDateTime = CreatedAt
        };
        var channelShortLink = CreateShortLink(
            "400000000000000000000003",
            ChannelShortLinkCode,
            ChannelId,
            LinkType.YouTubeChannel) with
        {
            ChannelId = ChannelId
        };

        Set("categories", [category]);
        Set("surveys", Array.Empty<Survey>());
        Set("matches",
        [
            new YouTubeContent(
                "scenario-content-1",
                "Scenario match",
                "Canonical mock match",
                "scenario-match",
                VideoId,
                [video],
                [categoryReference],
                YoutubeContentType.Collection)
            {
                Id = MatchId,
                CreationDateTime = CreatedAt,
                CreatorUserId = "test-user-id",
                OwnerChannelId = ChannelId,
                Tags = ["Scenario", "Mock"]
            }
        ]);
        Set("ytchannels",
        [
            new YTChannel(ChannelId, "Scenario channel")
            {
                Id = "500000000000000000000001",
                CreationDateTime = CreatedAt,
                Videos = [new YouTubeVideo { VideoId = VideoId, Title = video.Title }]
            }
        ]);
        Set("shortLinks",
        [
            CreateShortLink(
                "400000000000000000000001",
                StandaloneShortLinkCode,
                "https://example.test/scenario",
                LinkType.CustomUrl),
            channelShortLink
        ]);
        Set(DbCollections.ShortLinkRequestEvents, Array.Empty<ShortLinkRequestEvent>());
        Set("quickLinks", Array.Empty<QuickLinks>());
        Set(DbCollections.BackOfficeQuickActionPreferences, Array.Empty<BackOfficeQuickActionPreferences>());
        Set("channelNews", Array.Empty<ChannelNews>());
        Set("editorialProductionCards", Array.Empty<EditorialProductionCard>());
        Set("partners", Array.Empty<Partner>());
        Set("creatorCampaigns", Array.Empty<Campaign>());
        Set("newsletterEvents", Array.Empty<NewsletterEvent>());
        Set("pushSubscriptions", Array.Empty<PushChannelSubscription>());
        Set("pushAudiences", Array.Empty<PushAudience>());
        Set("pushDispatches", Array.Empty<PushDispatch>());
        Set("pushDispatchRecipients", Array.Empty<PushDispatchRecipient>());
        Set(DbCollections.AiPromptDefinitions, Array.Empty<AiPromptDefinition>());
        Set(DbCollections.AiPromptRevisions, Array.Empty<AiPromptRevision>());
        Set(DbCollections.AiExecutionRecords, Array.Empty<AiExecutionRecord>());
        Set(DbCollections.AiEvaluationCases, Array.Empty<AiEvaluationCase>());
        Set(DbCollections.AiPromptExperiments, Array.Empty<AiPromptExperiment>());
        Set(DbCollections.AiPromptAudit, Array.Empty<AiPromptAuditEvent>());
        Set("publicAccounts", Array.Empty<PublicAccount>());
        Set("publicAccountSessions", Array.Empty<PublicAccountSession>());
        Set(DbCollections.WorkshopFirearms, Array.Empty<Firearm>());
        Set(DbCollections.WorkshopComponentDefinitions, Array.Empty<ComponentDefinition>());
        Set(DbCollections.WorkshopComponentInstances, Array.Empty<ComponentInstance>());
        Set(DbCollections.WorkshopComponentInstallations, Array.Empty<ComponentInstallation>());
        Set(DbCollections.WorkshopMaintenanceEvents, Array.Empty<MaintenanceEvent>());
        Set(DbCollections.WorkshopRecipes, Array.Empty<AmmoRecipe>());
        Set(DbCollections.WorkshopRecipeVersions, Array.Empty<AmmoRecipeVersion>());
        Set(DbCollections.WorkshopRecipeJournalEntries, Array.Empty<WorkshopRecipeJournalEntry>());
        Set(DbCollections.WorkshopProductionSessions, Array.Empty<ProductionSession>());
        Set(DbCollections.WorkshopAmmoBatches, Array.Empty<AmmoBatch>());
        Set(DbCollections.WorkshopSupplyProducts, Array.Empty<WorkshopSupplyProduct>());
        Set(DbCollections.WorkshopCustomSupplyTypes, Array.Empty<WorkshopCustomSupplyType>());
        Set(DbCollections.WorkshopSupplyPurchases, Array.Empty<WorkshopSupplyPurchase>());
        Set(DbCollections.WorkshopSupplyLots, Array.Empty<WorkshopSupplyLot>());
        Set(DbCollections.WorkshopComponentPurchases, Array.Empty<WorkshopComponentPurchase>());
        Set(DbCollections.WorkshopAmmoAllocations, Array.Empty<AmmoAllocation>());
        Set(DbCollections.WorkshopShootingSessions, Array.Empty<ShootingSession>());
        Set(DbCollections.WorkshopOperations, Array.Empty<WorkshopOperation>());
        Set(DbCollections.WorkshopActivities, Array.Empty<WorkshopActivity>());
        Set(DbCollections.WorkshopReconciliation, Array.Empty<WorkshopReconciliationState>());
        Set(DbCollections.BlogComments, Array.Empty<BlogComment>());
        Set(DbCollections.BlogReactions, Array.Empty<BlogReaction>());
        Set(DbCollections.BlogPortalAccess, Array.Empty<BlogPortalAccess>());

        var passwordHash = PasswordHashing.HashPassword(AdminPassword, AdminPasswordSalt);
        Set("users",
        [
            new User
            {
                Id = AdminUserId,
                CreationDateTime = CreatedAt,
                Username = AdminUsername,
                Email = AdminEmail,
                PasswordHash = passwordHash,
                Salt = AdminPasswordSalt,
                IsActive = true,
                CanAccessBackoffice = true,
                DirectPermissions = [AuthorizationPermissionKeys.BackofficeAccess],
                GroupIds = [AdminGroupId]
            },
            new User
            {
                Id = "test-user-id",
                CreationDateTime = CreatedAt,
                Username = "test-user",
                Email = "test-user@example.test",
                IsActive = true,
                CanAccessBackoffice = true,
                DirectPermissions = [AuthorizationPermissionKeys.BackofficeAccess],
                GroupIds = [ContributorGroupId]
            }
        ]);

        Set("userGroups",
        [
            new UserGroup
            {
                Id = AdminGroupId,
                CreationDateTime = CreatedAt,
                Code = AuthorizationGroupCodes.Admin,
                Name = "Administrators",
                Description = "BackOffice administrators",
                IsActive = true,
                Permissions = [AuthorizationPermissionKeys.BackofficeAccess, AuthorizationPermissionKeys.BackofficeManageAll]
            },
            new UserGroup
            {
                Id = ContributorGroupId,
                CreationDateTime = CreatedAt,
                Code = AuthorizationGroupCodes.Contributor,
                Name = "Contributors",
                Description = "BackOffice contributors",
                IsActive = true,
                Permissions = [AuthorizationPermissionKeys.BackofficeAccess]
            }
        ]);

        Set("products", Array.Empty<Product>());
        Set("productCategories", Array.Empty<ProductCategory>());
        Set("sponsors", Array.Empty<Sponsor>());
        Set("sponsorApplies", Array.Empty<SponsorApply>());
        Set("pages", Array.Empty<Page>());
        Set("channelNavigations", Array.Empty<ChannelNavigation>());
        Set("queryLinks", Array.Empty<QueryLink>());
        Set("publishSchedules", Array.Empty<PublishSchedule>());
        Set("calendarEvents", Array.Empty<CalendarEvent>());
        Set("compilations", Array.Empty<Compilation>());
        Set("configurations", Array.Empty<MorWalPizConfiguration>());
        Set(DbCollections.VideoImporterChannelSettings, Array.Empty<VideoImporterChannelSettings>());
        Set("customForms", Array.Empty<CustomForm>());
        Set("customFormResponses", Array.Empty<CustomFormResponseDocument>());
        Set("askCampaigns", Array.Empty<AskCampaign>());
        Set("askSubmissions", Array.Empty<AskSubmission>());
        Set("faqs", Array.Empty<Faq>());
        Set("faqCategories", Array.Empty<FaqCategory>());
        Set("faqAnswers", Array.Empty<FaqAnswer>());
        Set("faqCandidates", Array.Empty<FaqCandidate>());
        Set("faqVotes", Array.Empty<FaqVote>());
        Set("askReactions", Array.Empty<AskReaction>());
        Set("insightTopics", Array.Empty<InsightTopic>());
        Set("insightNewsItems", Array.Empty<InsightNewsItem>());
        Set("insightContentPlans", Array.Empty<InsightContentPlan>());
        Set("insightSourceCursors", Array.Empty<InsightSourceCursor>());
        Set("digitalProducts", Array.Empty<DigitalProduct>());
        Set("digitalProductCategories", Array.Empty<DigitalProductCategory>());
        Set("customers", Array.Empty<Customer>());
        Set("carts", Array.Empty<Cart>());
        Set("competitions", Array.Empty<Competition>());
        Set("userChannels", Array.Empty<UserChannel>());
        Set("userChannelOwners", [new UserChannelOwner
        {
            Id = "600000000000000000000001",
            UserId = "test-user-id",
            ChannelId = ChannelId,
            IsActive = true
        }]);
        Set("userRequests", Array.Empty<UserRequest>());
        Set("loginAttempts", Array.Empty<LoginAttempt>());
        Set("apiKeys", Array.Empty<ApiKey>());
        Set("impersonationGrants", Array.Empty<ImpersonationGrant>());
        Set("impersonationSessions", Array.Empty<ImpersonationSession>());
        Set("impersonationAuditEvents", Array.Empty<ImpersonationAuditEvent>());
        Set("auditEvents", Array.Empty<AuditEvent>());
    }

    private static ShortLink CreateShortLink(string id, string code, string target, LinkType linkType) =>
        new(code, target, Array.Empty<QueryLink>())
        {
            Id = id,
            CreationDateTime = CreatedAt,
            LinkType = linkType
        };
}
