using MorWalPizVideo.ServerAPI.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Azure.Identity;
using Azure.Storage.Blobs;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.FeatureManagement;
using Microsoft.SemanticKernel.ChatCompletion;
using Microsoft.SemanticKernel.Connectors.AzureOpenAI;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using MorWalPizVideo.Domain;
using MorWalPizVideo.Domain.Interfaces;
using MorWalPizVideo.Domain.Scenarios;
using MorWalPizVideo.Domain.Push;
using MorWalPizVideo.Domain.Accounts;
using MorWalPizVideo.Domain.BlogInteractions;
using MorWalPizVideo.Domain.Feedback;
using MorWalPizVideo.Domain.Workshop;
using MorWalPizVideo.Domain.ContentIndexes;
using MorWalPizVideo.Models.Configuration;
using MorWalPizVideo.Models.Constraints;
using MorWalPizVideo.MvcHelpers.Utils;
using MorWalPizVideo.MvcHelpers.Authentication;
using MorWalPizVideo.Server.Services;
using MorWalPizVideo.Server.Services.Interfaces;
using MorWalPizVideo.Server.Utils;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
var featureFlags = builder.Configuration.GetSection("FeatureManagement");
builder.Services.AddFeatureManagement()
    .UseDisabledFeaturesHandler(new DisabledFeaturesHandler());

var enableDev = builder.Configuration.IsFeatureEnabled(MyFeatureFlags.EnableDev);
var enableSwagger = builder.Configuration.IsFeatureEnabled(MyFeatureFlags.EnableSwagger);
var enableCache = builder.Configuration.IsFeatureEnabled(MyFeatureFlags.EnableCache);
var enableOutputCache = builder.Configuration.IsFeatureEnabled(MyFeatureFlags.EnableOutputCache);
var enableMock = builder.Configuration.IsFeatureEnabled(MyFeatureFlags.EnableMock);
var enableKeyVault = builder.Configuration.IsFeatureEnabled(MyFeatureFlags.EnableKeyVault);
var enablePublicAccountRateLimit = builder.Configuration.IsFeatureEnabled(MyFeatureFlags.EnablePublicAccountRateLimit);

if (enableMock && !builder.Environment.IsDevelopment() && !builder.Environment.IsEnvironment("Test"))
    throw new InvalidOperationException("Mock scenario data is allowed only in Development or Test environments.");

// Configure the CORS policy
builder.Services.AddCors(options =>
{
    if (builder.Environment.IsDevelopment())
    {
        options.AddDefaultPolicy(policy =>
        {
            policy.SetIsOriginAllowed(_ => true)
                  .AllowAnyHeader()
                  .AllowAnyMethod();
        });
    }
    else
    {
        options.AddDefaultPolicy(policy =>
            policy.WithOrigins(
                    "https://morwalpiz.com",
                    "https://www.morwalpiz.com")
                .AllowAnyHeader()
                .AllowAnyMethod());
    }

    options.AddPolicy("public-account",
        policy => policy.WithOrigins(
                "https://morwalpiz.com",
                "https://www.morwalpiz.com",
                "https://workshop.morwalpiz.com",
                "https://booking.morwalpiz.com",
                "http://localhost:5181")
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials());
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    foreach (var policy in new[] { "account-mail-request", "account-confirmation-request", "account-mail-redeem" })
        options.AddPolicy(policy, context => RateLimitPartition.GetFixedWindowLimiter(
            $"{policy}:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = policy == "account-mail-redeem" ? 20 : 10,
                Window = TimeSpan.FromMinutes(10), QueueLimit = 0, AutoReplenishment = true
            }));
    options.AddPolicy("newsletter-public", context => RateLimitPartition.GetFixedWindowLimiter(
        $"newsletter:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}:{context.Request.Query["channelId"].ToString()}",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = builder.Configuration.GetValue("Newsletter:PublicRateLimit:PermitLimit", 10),
            Window = TimeSpan.FromMinutes(builder.Configuration.GetValue("Newsletter:PublicRateLimit:WindowMinutes", 1)),
            QueueLimit = 0,
            AutoReplenishment = true
        }));
    options.AddPolicy("push-public", context => RateLimitPartition.GetFixedWindowLimiter(
        $"push:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = builder.Configuration.GetValue("WebPush:PublicRateLimit:PermitLimit", 20),
            Window = TimeSpan.FromMinutes(builder.Configuration.GetValue("WebPush:PublicRateLimit:WindowMinutes", 1)),
            QueueLimit = 0,
            AutoReplenishment = true
        }));
    options.AddPolicy("faq-vote", context => RateLimitPartition.GetFixedWindowLimiter(
        $"faq-vote:{context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "anonymous"}:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = builder.Configuration.GetValue("Faq:VoteRateLimit:PermitLimit", 30),
            Window = TimeSpan.FromMinutes(builder.Configuration.GetValue("Faq:VoteRateLimit:WindowMinutes", 1)),
            QueueLimit = 0,
            AutoReplenishment = true
        }));
    options.AddPolicy("public-account-register", context =>
    {
        var partitionKey = $"public-account-register:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}";
        return enablePublicAccountRateLimit
            ? RateLimitPartition.GetFixedWindowLimiter(
                partitionKey,
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = builder.Configuration.GetValue("PublicAccount:RegistrationRateLimit:PermitLimit", 5),
                    Window = TimeSpan.FromMinutes(builder.Configuration.GetValue("PublicAccount:RegistrationRateLimit:WindowMinutes", 10)),
                    QueueLimit = 0,
                    AutoReplenishment = true
                })
            : RateLimitPartition.GetNoLimiter<string>(partitionKey);
    });
    options.AddPolicy("public-account-login", context =>
    {
        var partitionKey = $"public-account-login:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}";
        return enablePublicAccountRateLimit
            ? RateLimitPartition.GetFixedWindowLimiter(
                partitionKey,
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = builder.Configuration.GetValue(
                        "PublicAccount:LoginRateLimit:PermitLimit",
                        builder.Configuration.GetValue("PublicAccount:RateLimit:PermitLimit", 10)),
                    Window = TimeSpan.FromMinutes(builder.Configuration.GetValue(
                        "PublicAccount:LoginRateLimit:WindowMinutes",
                        builder.Configuration.GetValue("PublicAccount:RateLimit:WindowMinutes", 5))),
                    QueueLimit = 0,
                    AutoReplenishment = true
                })
            : RateLimitPartition.GetNoLimiter<string>(partitionKey);
    });
    options.AddPolicy("public-feedback", context => RateLimitPartition.GetFixedWindowLimiter(
        $"feedback:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true
        }));
    options.AddPolicy("public-blog-interactions", context => RateLimitPartition.GetFixedWindowLimiter(
        $"public-blog-interactions:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true
        }));
});

// Configure Azure KeyVault if enabled
if (enableKeyVault)
{
    var keyVaultUrl = builder.Configuration["KeyVaultUrl"];
    if (string.IsNullOrWhiteSpace(keyVaultUrl))
    {
        throw new InvalidOperationException(
            "Azure Key Vault is enabled but KeyVaultUrl is not configured.");
    }

    try
    {
        builder.Configuration.AddAzureKeyVault(
            new Uri(keyVaultUrl, UriKind.Absolute),
            new DefaultAzureCredential());
    }
    catch (Exception ex)
    {
        throw new InvalidOperationException(
            $"Azure Key Vault configuration could not be loaded from {GetSafeHost(keyVaultUrl)}.",
            ex);
    }
}

builder.AddServiceDefaults();
builder.Services.AddEmailDelivery(builder.Configuration, enableMock);
builder.Services.Configure<AccountMailOptions>(builder.Configuration.GetSection("PublicAccount:Mail"));
builder.Services.Configure<PublicAccountDeletionOptions>(builder.Configuration.GetSection("PublicAccount:Deletion"));
builder.Services.AddSingleton<PublicAccountDeletionTokenService>();
builder.Services.AddScoped<PublicAccountMailService>();
if (enableMock)
    builder.Services.AddSingleton<AccountMailMockSender>();
builder.Services.AddSingleton<AccountSmtpSender>();
builder.Services.AddSingleton<IAccountMailSender>(provider => enableMock
    ? provider.GetRequiredService<AccountMailMockSender>()
    : provider.GetRequiredService<AccountSmtpSender>());
builder.Services.AddSingleton<AccountMailQueue>();
builder.Services.AddHostedService<AccountMailWorker>();
builder.Services.AddHostedService<AccountDeletionNotificationWorker>();

if (enableOutputCache)
{
    builder.Services.AddOutputCache();
}

if (enableSwagger)
    builder.Services.AddOpenApi();

builder.Services.AddScoped<IGenericDataService, MinimalDataService>();
builder.Services.AddScoped<IContentService, ContentService>();
builder.Services.AddScoped<ICatalogService, CatalogService>();
builder.Services.AddScoped<ICalendarService, CalendarService>();
builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
builder.Services.AddSingleton<
    MorWalPizVideo.ServerAPI.Security.ReservationAdmissionRateLimitFilter>();
builder.Services.AddScoped<
    MorWalPizVideo.Server.Services.IReservationEventService,
    MorWalPizVideo.Server.Services.ReservationEventService>();
builder.Services.AddScoped<IShopService, ShopService>();
builder.Services.AddScoped<IShopCustomerSessionService, ShopCustomerSessionService>();
builder.Services.AddScoped<IFormsService, FormsService>();
//builder.Services.AddScoped<IInsightsService, InsightsService>();
builder.Services.AddScoped<ILinksService, LinksService>();
builder.Services.AddScoped<IQuickLinksService, QuickLinksService>();
builder.Services.AddScoped<IChannelNewsService, ChannelNewsService>();
builder.Services.AddScoped<IPageService, PageService>();
builder.Services.AddScoped<BlogService>();
builder.Services.AddScoped<IChannelNavigationService, ChannelNavigationService>();
builder.Services.AddScoped<IAskService, AskService>();
builder.Services.AddScoped<IFaqService, FaqService>();
if (enableMock)
{
    builder.Services.AddScoped<IAskModerationProvider, UnavailableAskModerationProvider>();
}
else
{
    builder.Services.AddSingleton<IChatCompletionService>(_ =>
    {
        var deploymentName = builder.Configuration["AzureConfig:OpenAi:DeploymentName"];
        var endpoint = builder.Configuration["AzureConfig:OpenAi:OpenAiEndpoint"];
        var apiKey = builder.Configuration["AzureConfig:OpenAi:OpenAiKey"];
        if (string.IsNullOrWhiteSpace(deploymentName) || string.IsNullOrWhiteSpace(endpoint) || string.IsNullOrWhiteSpace(apiKey))
        {
            throw new InvalidOperationException(
                "Azure OpenAI configuration is incomplete. Configure AzureConfig:OpenAi:DeploymentName, " +
                "AzureConfig:OpenAi:OpenAiEndpoint, and AzureConfig:OpenAi:OpenAiKey through App Service settings or Azure Key Vault.");
        }

        return new AzureOpenAIChatCompletionService(deploymentName, endpoint, apiKey);
    });
    builder.Services.AddScoped<IAskModerationProvider, AskModerationProvider>();
}
builder.Services.AddScoped<INewsletterService, NewsletterService>();
builder.Services.AddScoped<IPushSubscriptionService, PushSubscriptionService>();
builder.Services.AddScoped<IPublicAccountService, PublicAccountService>();
builder.Services.AddScoped<FeedbackService>();
builder.Services.AddScoped<MorWalPizVideo.Domain.EmailHistory.EmailHistoryService>();
builder.Services.AddScoped<Func<MorWalPizVideo.Domain.EmailHistory.IEmailHistoryRepository>>(provider =>
    () => provider.GetRequiredService<MorWalPizVideo.Domain.EmailHistory.IEmailHistoryRepository>());
builder.Services.AddSingleton(new MorWalPizVideo.Domain.EmailHistory.EmailHistoryHost("ServerAPI"));
builder.Services.AddScoped<WorkshopService>();
builder.Services.AddScoped<MorWalPizVideo.Domain.Travel.TravelService>();
builder.Services.AddScoped<WorkshopReconciliationService>();
builder.Services.AddScoped<BlogInteractionService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<MongoFeedbackCaptureLimiter>();
builder.Services.AddScoped<ISurveyService, SurveyService>();
if (enableMock)
{
    builder.Services.AddSingleton<SmtpMockService>();
    builder.Services.AddScoped<INewsletterEmailService>(provider => provider.GetRequiredService<SmtpMockService>());
    builder.Services.AddSingleton<IMockScenarioLifecycle, MockScenarioLifecycle>();
    builder.Services.AddSingleton<IMockScenario>(provider => provider.GetRequiredService<IMockScenarioLifecycle>());

    builder.Services.AddScoped<IYouTubeContentRepository, MatchMockRepository>();
    builder.Services.AddScoped<IProductRepository, ProductMockRepository>();
    builder.Services.AddScoped<IProductCategoryRepository, ProductCategoryMockRepository>();
    builder.Services.AddScoped<ISponsorRepository, SponsorMockRepository>();
    builder.Services.AddScoped<IPageRepository, PageMockRepository>();
    builder.Services.AddSingleton<IBlogRepository, BlogMockRepository>();
    builder.Services.AddScoped<IChannelNavigationRepository, ChannelNavigationMockRepository>();
    builder.Services.AddScoped<ICalendarEventRepository, CalendarEventMockRepository>();
    builder.Services.AddScoped<
        MorWalPizVideo.Server.Services.Interfaces.IReservationEventRepository,
        MorWalPizVideo.Server.Services.Interfaces.ReservationEventMockRepository>();
    builder.Services.AddScoped<ISponsorApplyRepository, SponsorApplyMockRepository>();
    builder.Services.AddScoped<IShortLinkRepository, ShortLinkMockRepository>();
    builder.Services.AddScoped<IQuickLinksRepository, QuickLinksMockRepository>();
    builder.Services.AddScoped<IChannelNewsRepository, ChannelNewsMockRepository>();
    builder.Services.AddScoped<IGalleryRepository, GalleryMockRepository>();
    builder.Services.AddScoped<IYTChannelRepository, YTChannelMockRepository>();
    builder.Services.AddScoped<ICategoryRepository, CategoryMockRepository>();
    builder.Services.AddScoped<IQueryLinkRepository, QueryLinkMockRepository>();
    builder.Services.AddScoped<IPublishScheduleRepository, PublishScheduleMockRepository>();
    builder.Services.AddScoped<IConfigurationRepository, ConfigurationMockRepository>();
    builder.Services.AddScoped<IUserRepository, UserMockRepository>();
    builder.Services.AddScoped<ICompilationRepository, CompilationMockRepository>();
    builder.Services.AddScoped<IYTService, YTServiceMock>();
    builder.Services.AddScoped<IRecaptchaService, RecaptchaServiceMock>();
    builder.Services.AddScoped<IBlobService, BlobServiceMock>();
    builder.Services.AddScoped<ICustomFormRepository, CustomFormMockRepository>();
    builder.Services.AddScoped<ICustomFormResponseRepository, CustomFormResponseMockRepository>();
    builder.Services.AddScoped<ISurveyRepository, SurveyMockRepository>();
    builder.Services.AddScoped<IWorkshopRepository, WorkshopMockRepository>();
    builder.Services.AddScoped<MorWalPizVideo.Domain.Travel.ITravelRepository, MorWalPizVideo.Domain.Travel.TravelMockRepository>();
    builder.Services.AddScoped<IAskCampaignRepository, AskCampaignMockRepository>();
    builder.Services.AddScoped<IAskSubmissionRepository, AskSubmissionMockRepository>();
    builder.Services.AddScoped<IAskReactionRepository, AskReactionMockRepository>();
    builder.Services.AddScoped<IFaqRepository, FaqMockRepository>();
    builder.Services.AddScoped<IFaqCategoryRepository, FaqCategoryMockRepository>();
    builder.Services.AddScoped<IFaqAnswerRepository, FaqAnswerMockRepository>();
    builder.Services.AddScoped<IFaqCandidateRepository, FaqCandidateMockRepository>();
    builder.Services.AddScoped<IFaqVoteRepository, FaqVoteMockRepository>();
    builder.Services.AddScoped<ICompetitionRepository, CompetitionMockRepository>();
    builder.Services.AddScoped<IUserChannelRepository, UserChannelMockRepository>();
    builder.Services.AddScoped<IUserChannelOwnerRepository, UserChannelOwnerMockRepository>();
    builder.Services.AddScoped<IUserRequestRepository, UserRequestMockRepository>();
    builder.Services.AddScoped<IPushSubscriptionRepository, PushSubscriptionMockRepository>();
    builder.Services.AddScoped<IPublicAccountRepository, PublicAccountMockRepository>();
    builder.Services.AddScoped<IFeedbackRepository, FeedbackMockRepository>();
    builder.Services.AddScoped<MorWalPizVideo.Domain.EmailHistory.IEmailHistoryRepository, MorWalPizVideo.Domain.EmailHistory.EmailHistoryMockRepository>();
    builder.Services.AddScoped<IBlogInteractionRepository, BlogInteractionMockRepository>();
    builder.Services.AddScoped<INewsletterRepository, NewsletterMockRepository>();
    builder.Services.AddScoped<INewsletterTemplateRepository, NewsletterTemplateMockRepository>();
    builder.Services.AddScoped<INewsletterUserRepository, NewsletterUserMockRepository>();
    builder.Services.AddScoped<INewsletterRecipientRepository, NewsletterRecipientMockRepository>();
    builder.Services.AddScoped<INewsletterEventRepository, NewsletterEventMockRepository>();
    builder.Services.AddScoped<ISurveyRepository, SurveyMockRepository>();

    // Shop repositories (Mock)
    builder.Services.AddScoped<IDigitalProductRepository, DigitalProductMockRepository>();
    builder.Services.AddScoped<IDigitalProductCategoryRepository, DigitalProductCategoryMockRepository>();
    builder.Services.AddScoped<ICustomerRepository, CustomerMockRepository>();
    builder.Services.AddScoped<ICartRepository, CartMockRepository>();
    builder.Services.AddScoped<IShopOrderRepository, ShopOrderMockRepository>();
    builder.Services.AddScoped<IShopCustomerSessionRepository, ShopCustomerSessionMockRepository>();
}
else
{
    BsonSerializer.RegisterSerializer(typeof(object), new MorWalPizVideo.Server.Models.Serializers.ObjectWithJsonElementSerializer());
    builder.Services.AddScoped<IYouTubeContentRepository, YouTubeContentRepository>();
    builder.Services.AddScoped<IProductRepository, ProductRepository>();
    builder.Services.AddScoped<IProductCategoryRepository, ProductCategoryRepository>();
    builder.Services.AddScoped<ISponsorRepository, SponsorRepository>();
    builder.Services.AddScoped<ISponsorApplyRepository, SponsorApplyRepository>();
    builder.Services.AddScoped<IPageRepository, PageRepository>();
    builder.Services.AddScoped<IBlogRepository, BlogRepository>();
    builder.Services.AddScoped<IChannelNavigationRepository, ChannelNavigationRepository>();
    builder.Services.AddScoped<ICalendarEventRepository, CalendarEventRepository>();
    builder.Services.AddScoped<
        MorWalPizVideo.Server.Services.Interfaces.IReservationEventRepository,
        MorWalPizVideo.Server.Services.Interfaces.ReservationEventRepository>();
    builder.Services.AddScoped<IShortLinkRepository, ShortLinkRepository>();
    builder.Services.AddScoped<IQuickLinksRepository, QuickLinksRepository>();
    builder.Services.AddScoped<IChannelNewsRepository, ChannelNewsRepository>();
    builder.Services.AddScoped<IGalleryRepository, GalleryRepository>();
    builder.Services.AddScoped<IYTChannelRepository, YTChannelRepository>();
    builder.Services.AddScoped<ICategoryRepository, CategoryRepository>();
    builder.Services.AddScoped<IQueryLinkRepository, QueryLinkRepository>();
    builder.Services.AddScoped<IPublishScheduleRepository, PublishScheduleRepository>();
    builder.Services.AddScoped<IUserRepository, UserRepository>();
    builder.Services.AddScoped<ICompilationRepository, CompilationRepository>();
    builder.Services.AddScoped<IYTService, YTService>();
    builder.Services.AddScoped<IConfigurationRepository, ConfigurationRepository>();
    builder.Services.AddScoped<ICustomFormRepository, CustomFormRepository>();
    builder.Services.AddScoped<ICustomFormResponseRepository, CustomFormResponseRepository>();
    builder.Services.AddScoped<IAskCampaignRepository, AskCampaignRepository>();
    builder.Services.AddScoped<IAskSubmissionRepository, AskSubmissionRepository>();
    builder.Services.AddScoped<IAskReactionRepository, AskReactionRepository>();
    builder.Services.AddScoped<IFaqRepository, FaqRepository>();
    builder.Services.AddScoped<IFaqCategoryRepository, FaqCategoryRepository>();
    builder.Services.AddScoped<IFaqAnswerRepository, FaqAnswerRepository>();
    builder.Services.AddScoped<IFaqCandidateRepository, FaqCandidateRepository>();
    builder.Services.AddScoped<IFaqVoteRepository, FaqVoteRepository>();
    builder.Services.AddScoped<ICompetitionRepository, CompetitionRepository>();
    builder.Services.AddScoped<IUserChannelRepository, UserChannelRepository>();
    builder.Services.AddScoped<IUserChannelOwnerRepository, UserChannelOwnerRepository>();
    builder.Services.AddScoped<IUserRequestRepository, UserRequestRepository>();
    builder.Services.AddScoped<IPushSubscriptionRepository, PushSubscriptionRepository>();
    builder.Services.AddScoped<IPublicAccountRepository, PublicAccountRepository>();
    builder.Services.AddScoped<IFeedbackRepository, FeedbackRepository>();
    builder.Services.AddScoped<MorWalPizVideo.Domain.EmailHistory.IEmailHistoryRepository, MorWalPizVideo.Domain.EmailHistory.EmailHistoryRepository>();
    builder.Services.AddScoped<IBlogInteractionRepository, BlogInteractionRepository>();
    builder.Services.AddScoped<INewsletterRepository, NewsletterRepository>();
    builder.Services.AddScoped<INewsletterTemplateRepository, NewsletterTemplateRepository>();
    builder.Services.AddScoped<INewsletterUserRepository, NewsletterUserRepository>();
    builder.Services.AddScoped<INewsletterRecipientRepository, NewsletterRecipientRepository>();
    builder.Services.AddScoped<INewsletterEventRepository, NewsletterEventRepository>();
    builder.Services.AddScoped<INewsletterEmailService, SmtpNewsletterEmailService>();
    builder.Services.AddScoped<ISurveyRepository, SurveyRepository>();
    builder.Services.AddScoped<IWorkshopRepository, WorkshopRepository>();
    builder.Services.AddScoped<MorWalPizVideo.Domain.Travel.ITravelRepository, MorWalPizVideo.Domain.Travel.TravelRepository>();
    // Shop repositories (Production)
    builder.Services.AddScoped<IDigitalProductRepository, DigitalProductRepository>();
    builder.Services.AddScoped<IDigitalProductCategoryRepository, DigitalProductCategoryRepository>();
    builder.Services.AddScoped<ICustomerRepository, CustomerRepository>();
    builder.Services.AddScoped<ICartRepository, CartRepository>();
    builder.Services.AddScoped<IShopOrderRepository, ShopOrderRepository>();
    builder.Services.AddScoped<IShopCustomerSessionRepository, ShopCustomerSessionRepository>();

    //builder.Services.AddScoped<ITranslatorService, TranslatorServiceMock>();

    builder.Services.Configure<BlobStorageOptions>(builder.Configuration.GetSection("BlobStorage"));
    builder.Services.AddSingleton<BlobServiceClient>(provider =>
    {
        var options = provider.GetRequiredService<IOptions<BlobStorageOptions>>().Value;
        return BlobStorageClientFactory.Create(options, new DefaultAzureCredential());
    });
    builder.Services.AddScoped<IBlobService, BlobService>();

    // Configure MongoDB using Options pattern with lazy loading
    // This ensures Azure Key Vault configuration is fully loaded before accessing database settings
    builder.Services.Configure<MorWalPizDatabaseSettings>(
        builder.Configuration.GetSection("MorWalPizDatabase"));

    builder.Services.AddScoped<IMongoDbService, MongoDbService>();
    builder.Services.AddScoped<IMongoDatabase>(provider =>
        provider.GetRequiredService<IMongoDbService>().GetDatabase());

    builder.Services.AddHttpClient(HttpClientNames.Recaptcha, httpClient =>
    {
        httpClient.BaseAddress = new Uri("https://www.google.com/recaptcha/api/siteverify");
    });
    builder.Services.AddHttpClient(HttpClientNames.WebPush, httpClient =>
    {
        httpClient.Timeout = TimeSpan.FromSeconds(30);
    });
    builder.Services.AddScoped<IRecaptchaService, RecaptchaService>();
    //builder.Services.AddHttpClient(HttpClientNames.YouTube, httpClient =>
    //{
    //    httpClient.BaseAddress = new Uri("https://www.googleapis.com/youtube/v3/videos");
    //});
}

if (enableCache)
{
    var redisConnectionString = builder.Configuration.GetConnectionString("Redis");
    if (string.IsNullOrWhiteSpace(redisConnectionString))
        builder.Services.AddDistributedMemoryCache();
    else
        builder.Services.AddStackExchangeRedisCache(options => options.Configuration = redisConnectionString);

    builder.Services.AddSingleton<IMorWalPizCache, MorWalPizMemoryCache>();
}
else
{
    builder.Services.AddSingleton<IMorWalPizCache, MorWalPizMemoryCacheMock>();
}
builder.Services.AddSingleton<IIndexedCacheStore>(provider =>
    new MorWalPizIndexedCacheStore(provider.GetRequiredService<IMorWalPizCache>(), enableCache));
builder.Services.AddSingleton<IYouTubeContentIndexedCache, YouTubeContentIndexedCache>();

if (enableDev && builder.Environment.IsDevelopment())
{
    builder.Services.AddAuthentication("FakeScheme")
        .AddScheme<AuthenticationSchemeOptions, FakeAuthenticationHandler>("FakeScheme", options => { });
}
else
{
    var jwtSettings = builder.Configuration.GetSection("JwtSettings");
    var secret = jwtSettings["Secret"];
    var issuer = jwtSettings["Issuer"];
    var audience = jwtSettings["Audience"];

    if (string.IsNullOrWhiteSpace(secret) ||
        string.IsNullOrWhiteSpace(issuer) ||
        string.IsNullOrWhiteSpace(audience))
    {
        throw new InvalidOperationException(
            "Production JWT configuration is incomplete. Configure JwtSettings:Secret, " +
            "JwtSettings:Issuer, and JwtSettings:Audience through App Service settings or Azure Key Vault.");
    }

    var key = System.Text.Encoding.ASCII.GetBytes(secret);

    builder.Services.AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new Microsoft.IdentityModel.Tokens.TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(key),
            ValidateIssuer = true,
            ValidIssuer = issuer,
            ValidateAudience = true,
            ValidAudience = audience,
            ClockSkew = System.TimeSpan.Zero
        };
    });
}

builder.Services.AddAuthorization(options => options.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

// ADR-002: internal cache operations authenticated service identity (BackOffice -> ServerAPI CacheController).
builder.Services.Configure<InternalServiceSettings>(builder.Configuration.GetSection("InternalServiceSettings"));
builder.Services.AddAuthentication()
    .AddScheme<InternalServiceAuthenticationOptions, InternalServiceAuthenticationHandler>(
        InternalServiceAuthenticationHandler.SchemeName, options => { });
builder.Services.AddAuthentication()
    .AddPublicAccountAuthentication(
        PublicAccountSecurity.Scheme,
        PublicAccountSecurity.SessionCookie);

// Web Push notifications
if (enableMock)
{
    builder.Services.AddScoped<IWebPushService, WebPushServiceMock>();
}
else if (!string.IsNullOrEmpty(builder.Configuration["WebPush:PublicKey"]))
{
    builder.Services.AddScoped<IWebPushService, WebPushService>();
}

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new MorWalPizVideo.Models.Converters.EnumStringCompatJsonConverterFactory());
        // Add custom converters for polymorphic types
        options.JsonSerializerOptions.Converters.Add(new MorWalPizVideo.Models.Converters.CustomFormQuestionJsonConverter());
        options.JsonSerializerOptions.Converters.Add(new MorWalPizVideo.Models.Converters.CustomFormAnswerJsonConverter());
    });
builder.Services.AddProblemDetails();

// Add health checks
builder.Services.AddHealthChecks();

static string GetSafeHost(string value)
    => Uri.TryCreate(value, UriKind.Absolute, out var uri) ? uri.Host : "invalid-url";

var app = builder.Build();

if (enableDev && app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler(options =>
    {
        options.Run(async context =>
        {
            await Results.Problem(
                statusCode: StatusCodes.Status500InternalServerError,
                title: "An unexpected error occurred",
                type: "https://tools.ietf.org/html/rfc9457")
                .ExecuteAsync(context);
        });
    });
}

app.UseMiddleware<ServerApiMongoFeedbackMiddleware>();

app.MapDefaultEndpoints();

//app.UseDefaultFiles();
//app.MapStaticAssets();

// Configure the HTTP request pipeline.
if (enableSwagger)
{
    app.MapOpenApi().AllowAnonymous();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "MorWalPiz API"));
}
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRateLimiter();
app.Use(async (context, next) =>
{
    var path = context.Request.Path;
    if (path.StartsWithSegments("/api/v1/reservation-events") ||
        path.StartsWithSegments("/api/v1/profile/reservations"))
    {
        context.Response.OnStarting(() =>
        {
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.Pragma = "no-cache";
            context.Response.Headers.Expires = "0";
            return Task.CompletedTask;
        });
    }

    await next();
});

// ADR-002 follow-up (TD-007): fail closed outside Development instead of falling back to an open policy.
app.UseCors();

// Add authentication and authorization middleware
app.UseAuthentication();
app.UseAuthorization();

if (enableOutputCache)
    app.UseOutputCache();

app.MapControllers();

app.Run();

namespace MorWalPizVideo.ServerAPI
{
    public partial class Program { }
}
