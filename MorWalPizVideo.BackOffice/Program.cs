using Azure.Identity;
using Azure.Storage.Blobs;
using System.Net;
using System.Net.Sockets;
using Hangfire;
using Hangfire.Mongo;
using Hangfire.Mongo.CosmosDB;
using Hangfire.Mongo.Migration.Strategies;
using Hangfire.Mongo.Migration.Strategies.Backup;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Microsoft.FeatureManagement;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Microsoft.SemanticKernel.Connectors.AzureOpenAI;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using MorWalPizVideo.BackOffice.Authorization;
using MorWalPizVideo.BackOffice.Authentication;
using MorWalPizVideo.BackOffice.Configuration;
using MorWalPizVideo.BackOffice.Jobs;
using MorWalPizVideo.BackOffice.Services;
using MorWalPizVideo.BackOffice.Services.Ai;
using MorWalPizVideo.BackOffice.Services.Interfaces;
using MorWalPizVideo.Domain; // Assicurati che questo using sia presente
using MorWalPizVideo.Domain.Accounts;
using MorWalPizVideo.Domain.BlogInteractions;
using MorWalPizVideo.Domain.Feedback;
using MorWalPizVideo.Domain.Interfaces;
using MorWalPizVideo.Domain.Security;
using MorWalPizVideo.Domain.Push;
using MorWalPizVideo.Domain.Scenarios;
using MorWalPizVideo.Domain.ContentIndexes;
using MorWalPizVideo.Models.Configuration;
using MorWalPizVideo.Models.Constraints;
using MorWalPizVideo.Server.Services;
using MorWalPizVideo.Server.Services.Interfaces;
using MorWalPizVideo.Server.Utils;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using System.Text;

var builder = WebApplication.CreateBuilder(args);
var diagnosticsProblemStore = new DiagnosticsProblemStore();
builder.Services.AddSingleton(diagnosticsProblemStore);
builder.Logging.AddProvider(new DiagnosticsLoggerProvider(diagnosticsProblemStore));
var featureFlags = builder.Configuration.GetSection("FeatureManagement");
builder.Services.AddFeatureManagement()
    .UseDisabledFeaturesHandler(new DisabledFeaturesHandler());

var enableHangFire = builder.Configuration.IsFeatureEnabled(MyFeatureFlags.EnableHangFire);
var hangfireTestMode = HangfireConfiguration.IsTestMode(builder.Configuration);
var enableSwagger = builder.Configuration.IsFeatureEnabled(MyFeatureFlags.EnableSwagger);
var enableMock = builder.Configuration.IsFeatureEnabled(MyFeatureFlags.EnableMock);
var enableKeyVault = builder.Configuration.IsFeatureEnabled(MyFeatureFlags.EnableKeyVault);
var enableDev = builder.Configuration.IsFeatureEnabled(MyFeatureFlags.EnableDev);
var enableCache = builder.Configuration.IsFeatureEnabled(MyFeatureFlags.EnableCache);
var enableAiOrchestration = builder.Configuration.IsFeatureEnabled(MyFeatureFlags.EnableAiOrchestration);

if (enableMock && !builder.Environment.IsDevelopment() && !builder.Environment.IsEnvironment("Test"))
    throw new InvalidOperationException("Mock scenario data is allowed only in Development or Test environments.");



// Configure the CORS policy
builder.Services.AddCors(options =>
{
    if (builder.Environment.IsDevelopment())
    {
        options.AddDefaultPolicy(policy =>
        {
            policy.SetIsOriginAllowed(_ => true) // Allow any origin in dev
                  .AllowAnyHeader()
                  .AllowAnyMethod()
                  .AllowCredentials(); // Required for cookies
        });
    }
    options.AddPolicy("MorWalPizPolicy",
        builder =>
    {
        builder.WithOrigins("https://morwalpiz-admin-spa.azurewebsites.net")
               .AllowAnyMethod()
               .AllowAnyHeader()
               .AllowCredentials(); // Required for cookies
    });
});

// Configure Azure KeyVault if enabled
if (enableKeyVault)
{
    var keyVaultUrl = builder.Configuration["KeyVaultUrl"];
    if (string.IsNullOrWhiteSpace(keyVaultUrl))
    {
        var message = "EnableKeyVault is true but KeyVaultUrl is not configured.";
        if (!enableMock && !builder.Environment.IsDevelopment())
            throw new InvalidOperationException(message);

        Console.WriteLine($"Warning: {message}");
    }
    else
    {
        try
        {
            var keyVaultUri = new Uri(keyVaultUrl, UriKind.Absolute);
            builder.Configuration.AddAzureKeyVault(keyVaultUri, new DefaultAzureCredential());
            Console.WriteLine($"Azure Key Vault configuration provider registered for {keyVaultUri.Host}.");
        }
        catch (Exception ex)
        {
            var message = $"Azure Key Vault configuration could not be loaded from {GetSafeHost(keyVaultUrl)}. " +
                          $"{ex.GetType().Name}: {ex.Message}";
            if (!enableMock && !builder.Environment.IsDevelopment())
                throw new InvalidOperationException(message, ex);

            Console.WriteLine($"Warning: {message}");
        }
    }
}

var enableFeedbackTriage = builder.Configuration.GetValue<bool>("FeedbackTriage:Enabled");
builder.Services.Configure<FeedbackTriageOptions>(builder.Configuration.GetSection("FeedbackTriage"));
if (enableFeedbackTriage)
{
    if (enableMock)
        throw new InvalidOperationException("Feedback triage external effects cannot be enabled in mock mode.");
    if (!enableHangFire || (!enableAiOrchestration && !enableMock))
        throw new InvalidOperationException(
            "FeedbackTriage:Enabled requires Hangfire and FeatureManagement:EnableAiOrchestration.");

    var triageOptions = builder.Configuration.GetSection("FeedbackTriage").Get<FeedbackTriageOptions>()
        ?? new FeedbackTriageOptions();
    triageOptions.Enabled = true;
    triageOptions.Validate(enableMock);
}

builder.Services.AddEmailDelivery(builder.Configuration, enableMock);

if (!enableMock && !builder.Environment.IsDevelopment())
{
    ValidateRequiredConfiguration(builder.Configuration);
}

static string GetSafeHost(string value)
    => Uri.TryCreate(value, UriKind.Absolute, out var uri) ? uri.Host : "invalid-url";

static void ValidateRequiredConfiguration(IConfiguration configuration)
{
    var requiredValues = new Dictionary<string, string?>
    {
        ["MorWalPizDatabase:ConnectionString"] = configuration["MorWalPizDatabase:ConnectionString"],
        ["MorWalPizDatabase:DatabaseName"] = configuration["MorWalPizDatabase:DatabaseName"],
        ["AzureConfig:OpenAi:DeploymentName"] = configuration["AzureConfig:OpenAi:DeploymentName"],
        ["AzureConfig:OpenAi:OpenAiEndpoint"] = configuration["AzureConfig:OpenAi:OpenAiEndpoint"],
        ["AzureConfig:OpenAi:OpenAiKey"] = configuration["AzureConfig:OpenAi:OpenAiKey"],
        ["JwtSettings:Secret"] = configuration["JwtSettings:Secret"],
        ["SocialPublishing:EncryptionKey"] = configuration["SocialPublishing:EncryptionKey"]
    };

    if (string.Equals(requiredValues["JwtSettings:Secret"], "your-super-secret-key-with-at-least-32-characters", StringComparison.Ordinal))
        requiredValues["JwtSettings:Secret"] = null;

    var missingValues = requiredValues
        .Where(item => string.IsNullOrWhiteSpace(item.Value))
        .Select(item => item.Key)
        .ToArray();

    if (missingValues.Length > 0)
    {
        throw new InvalidOperationException(
            $"Required production configuration is missing: {string.Join(", ", missingValues)}.");
    }

    try
    {
        if (Convert.FromBase64String(requiredValues["SocialPublishing:EncryptionKey"]!).Length != 32)
            throw new FormatException();
    }
    catch (FormatException)
    {
        throw new InvalidOperationException(
            "SocialPublishing:EncryptionKey must be a base64-encoded 32-byte key.");
    }
}

builder.AddServiceDefaults();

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

// Configure comprehensive health checks
builder.Services.ConfigureHealthChecks(builder.Configuration);

builder.Services.Configure<AzureConfig>(builder.Configuration.GetSection("AzureConfig"));
builder.Services.Configure<AiOrchestrationOptions>(builder.Configuration.GetSection("AiOrchestration"));
builder.Services.PostConfigure<AiOrchestrationOptions>(options =>
    options.ActivationEnabled &= enableAiOrchestration);
builder.Services.Configure<ScriptStudioOptions>(builder.Configuration.GetSection("ScriptStudio"));
builder.Services.Configure<SocialPublishingOptions>(builder.Configuration.GetSection("SocialPublishing"));
builder.Services.Configure<BlobStorageOptions>(builder.Configuration.GetSection("BlobStorage"));
builder.Services.AddSingleton<ISocialPublishingSecretProtector, SocialPublishingSecretProtector>();
builder.Services.AddScoped<ISelectedChannelPublishingConfigurationAccessor, SelectedChannelPublishingConfigurationAccessor>();

if (!enableMock)
{
    builder.Services.AddSingleton<IChatCompletionService>(sp =>
    {
        AzureConfig options = sp.GetRequiredService<IOptions<AzureConfig>>().Value;

        return new AzureOpenAIChatCompletionService(
            options.OpenAi.DeploymentName,
            options.OpenAi.OpenAiEndpoint,
            options.OpenAi.OpenAiKey);
    });
    builder.Services.AddTransient<Kernel>();
    builder.Services.AddScoped<IAiModelGateway>(provider =>
    {
        var primary = ActivatorUtilities.CreateInstance<SemanticKernelAiModelGateway>(provider);
        if (!enableFeedbackTriage) return primary;

        var triageSettings = provider.GetRequiredService<IOptions<FeedbackTriageOptions>>().Value;
        var triageCompletionService = new AzureOpenAIChatCompletionService(
            triageSettings.Foundry.DeploymentName!,
            triageSettings.Foundry.Endpoint!,
            triageSettings.Foundry.ApiKey!);
        var triage = new SemanticKernelAiModelGateway(
            triageCompletionService,
            provider.GetRequiredService<Kernel>(),
            provider.GetRequiredService<IOptions<AiOrchestrationOptions>>());
        return new WorkflowRoutingAiModelGateway(primary, triage);
    });
    builder.Services.AddScoped<IAiOrchestrationRepository, AiOrchestrationRepository>();
}
else
{
    builder.Services.AddScoped<IAiModelGateway, DeterministicAiModelGateway>();
    builder.Services.AddScoped<IAiOrchestrationRepository, AiOrchestrationMockRepository>();
}
builder.Services.AddScoped<IPushSubscriptionService, PushSubscriptionService>();
builder.Services.AddScoped<IPublicAccountService, PublicAccountService>();
builder.Services.AddScoped<FeedbackService>();
builder.Services.AddScoped<MorWalPizVideo.Domain.EmailHistory.EmailHistoryService>();
builder.Services.AddScoped<Func<MorWalPizVideo.Domain.EmailHistory.IEmailHistoryRepository>>(provider =>
    () => provider.GetRequiredService<MorWalPizVideo.Domain.EmailHistory.IEmailHistoryRepository>());
builder.Services.AddSingleton(new MorWalPizVideo.Domain.EmailHistory.EmailHistoryHost("BackOffice"));
builder.Services.AddScoped<BlogInteractionService>();
builder.Services.AddScoped<VideoImporterChannelSettingsService>();
builder.Services.AddScoped<DashboardQuickActionsService>();
// Add services to the container.

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        // Accept named enum values from client payloads while preserving numeric JSON outputs
        // compatible with the existing .NET HttpClient defaults used in tests and services.
        options.JsonSerializerOptions.Converters.Add(new MorWalPizVideo.Models.Converters.EnumStringCompatJsonConverterFactory());
        options.JsonSerializerOptions.Converters.Add(new MorWalPizVideo.Models.Converters.CustomFormQuestionJsonConverter());
        options.JsonSerializerOptions.Converters.Add(new MorWalPizVideo.Models.Converters.CustomFormAnswerJsonConverter());
    });

builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.Cookie.Name = "__Host-morwalpiz-csrf";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.None;
    options.Cookie.Path = "/";
});
builder.Services.AddHttpContextAccessor();

if (!enableMock)
{
    var siteUrl = $"{builder.Configuration["ServerAPISiteUrl"]}api/";

    builder.Services.AddHttpClient(HttpClientNames.MorWalPiz, httpClient =>
    {
        httpClient.BaseAddress = new Uri(siteUrl);
        httpClient.DefaultRequestHeaders.Accept.Clear();
        httpClient.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("application/json"));
    });

    builder.Services.AddHttpClient(HttpClientNames.YouTube, httpClient =>
    {
        httpClient.BaseAddress = new Uri("https://www.googleapis.com/youtube/v3/videos");
    });


    builder.Services.AddHttpClient(HttpClientNames.Telegram, httpClient =>
    {
        httpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }).RemoveAllLoggers();
    builder.Services.AddHttpClient(HttpClientNames.Discord, httpClient =>
    {
        httpClient.BaseAddress = new Uri("https://discord.com/api/");
    });
    builder.Services.AddHttpClient(HttpClientNames.Facebook, httpClient =>
    {
        httpClient.BaseAddress = new Uri("https://graph.facebook.com/v23.0/");
    });
    // Push services are third-party endpoints (FCM, Mozilla, WNS); the factory owns the handler lifetime.
    builder.Services.AddHttpClient(HttpClientNames.WebPush, httpClient =>
    {
        httpClient.Timeout = TimeSpan.FromSeconds(30);
    }).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        ConnectCallback = async (context, cancellationToken) =>
        {
            var addresses = await PushEndpointValidator.GetSafeAddressesAsync(context.DnsEndPoint.Host, cancellationToken);
            Exception? last = null;
            foreach (var address in addresses)
            {
                try
                {
                    var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
                    await socket.ConnectAsync(address, context.DnsEndPoint.Port, cancellationToken);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch (Exception exception) when (exception is SocketException or OperationCanceledException)
                {
                    last = exception;
                }
            }
            throw new HttpRequestException("Web Push endpoint did not resolve to a reachable public address.", last);
        }
    }).RemoveAllLoggers();
}


// Configure Authentication and JWT
var jwtSettings = builder.Configuration.GetSection("JwtSettings");
var key = Encoding.ASCII.GetBytes(jwtSettings["Secret"] ?? "your-super-secret-key-with-at-least-32-characters");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(key),
            ValidateIssuer = true,
            ValidIssuer = jwtSettings["Issuer"] ?? "MorWalPizVideo.BackOffice",
            ValidateAudience = true,
            ValidAudience = jwtSettings["Audience"] ?? "MorWalPizVideo.BackOffice",
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero
        };

        // Check cookie for token if Authorization header is not present
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                // Check if token is in cookie
                if (string.IsNullOrEmpty(context.Token) && context.Request.Cookies.ContainsKey("auth_token"))
                {
                    context.Token = context.Request.Cookies["auth_token"];
                }
                return Task.CompletedTask;
            }
        };
    });

// ADR-002: BackOffice management defaults to requiring an authenticated JWT/cookie principal
// for any endpoint that does not declare its own [Authorize]/[AllowAnonymous] metadata.
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});
builder.Services.AddSingleton<IAuthorizationPolicyProvider, AllowUserPolicyProvider>();
builder.Services.AddScoped<IAuthorizationHandler, AllowUserAuthorizationHandler>();
builder.Services.AddSingleton<IAuthorizationHandler, ApiKeyScopeAuthorizationHandler>();
builder.Services.AddScoped<IUserAuthorizationEvaluator, UserAuthorizationEvaluator>();
builder.Services.AddScoped<IUserAccessResolver, UserAccessResolver>();
builder.Services.AddScoped<IImpersonationService, ImpersonationService>();
builder.Services.AddScoped<Microsoft.AspNetCore.Authentication.IClaimsTransformation, ImpersonationClaimsTransformation>();
builder.Services.AddSingleton(TimeProvider.System);

// Register authentication services
builder.Services.AddScoped<IJwtService, JwtService>();
builder.Services.AddScoped<IRateLimitingService, RateLimitingService>();
builder.Services.Configure<SecuritySettings>(builder.Configuration.GetSection("SecuritySettings"));

// Configure API Key Authentication
builder.Services.Configure<ApiKeySettings>(builder.Configuration.GetSection("ApiKeySettings"));
builder.Services.AddScoped<IApiKeyService, ApiKeyService>();
builder.Services.AddSingleton<IApiKeyRateLimitingService, ApiKeyRateLimitingService>();

builder.Services.AddAuthentication()
    .AddScheme<ApiKeyAuthenticationOptions, ApiKeyAuthenticationHandler>(
        ApiKeyAuthenticationDefaults.Scheme,
        options => { });

// ADR-002: internal cache operations authenticated service identity (BackOffice -> ServerAPI CacheController).
builder.Services.Configure<InternalServiceSettings>(builder.Configuration.GetSection("InternalServiceSettings"));

builder.Services.AddScoped<DataService>();
builder.Services.AddScoped<ProductCategoryCacheService>();
builder.Services.AddScoped<IGenericDataService>(provider => provider.GetRequiredService<DataService>());
builder.Services.AddScoped<IExternalDataService, ExternalDataService>();
builder.Services.AddScoped<IFormsService, FormsService>();
builder.Services.AddScoped<IContentService, ContentService>();
builder.Services.AddScoped<IAuditService, AuditService>();
builder.Services.AddScoped<IVideoAuthorizationService, VideoAuthorizationService>();
builder.Services.AddScoped<IChannelContextResolver, ChannelContextResolver>();
builder.Services.AddScoped<ICatalogService, CatalogService>();
builder.Services.AddScoped<ICalendarService, CalendarService>();
builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
builder.Services.AddScoped<
    MorWalPizVideo.Server.Services.IReservationEventService,
    MorWalPizVideo.Server.Services.ReservationEventService>();
builder.Services.AddScoped<IShopService, ShopService>();
builder.Services.AddScoped<IShopManagementService, ShopManagementService>();
builder.Services.AddScoped<IInsightsService, InsightsService>();
builder.Services.AddScoped<ILinksService, LinksService>();
builder.Services.AddScoped<IShortLinkMigrationService, ShortLinkMigrationService>();
builder.Services.AddScoped<IQuickLinksService, QuickLinksService>();
builder.Services.AddScoped<IChannelNewsService, ChannelNewsService>();
builder.Services.AddScoped<IEditorialProductionCardService, EditorialProductionCardService>();
builder.Services.AddScoped<IEditorialProductionCardReferenceValidator, EditorialProductionCardReferenceValidator>();
builder.Services.AddScoped<IEditorialProductionCardPlanSource, EditorialProductionCardPlanSource>();
builder.Services.AddScoped<IDashboardService, DashboardService>();
builder.Services.AddScoped<IPageService, PageService>();
builder.Services.AddScoped<BlogService>();
builder.Services.AddScoped<IChannelNavigationService, ChannelNavigationService>();
builder.Services.AddScoped<IAskService, AskService>();
builder.Services.AddScoped<IFaqService, FaqService>();
builder.Services.AddScoped<IFaqVoteReconciliationService, FaqVoteReconciliationService>();
builder.Services.AddScoped<IFaqCandidateGenerationService, FaqCandidateGenerationService>();
builder.Services.AddScoped<IScriptStudioService, ScriptStudioService>();
builder.Services.AddScoped<IAskModerationProvider, UnavailableAskModerationProvider>();
builder.Services.AddSingleton<IAiToolRegistry, AiToolRegistry>();
builder.Services.AddScoped<IAiPromptCatalog, AiPromptCatalog>();
builder.Services.AddScoped<IAiPromptOperationsService, AiPromptOperationsService>();
builder.Services.AddScoped<IAiPromptOptimizationService, AiPromptOptimizationService>();
builder.Services.AddScoped<IAiWorkflowService>(provider =>
    enableMock || enableAiOrchestration
        ? ActivatorUtilities.CreateInstance<AiWorkflowService>(provider)
        : ActivatorUtilities.CreateInstance<LegacyAiWorkflowService>(provider));
builder.Services.AddScoped<IFeedbackTriageWorkflow, AiWorkflowService>();
builder.Services.AddScoped<FeedbackTriageStore>();
if (enableFeedbackTriage)
{
    builder.Services.AddScoped<FeedbackTriageJob>();
    builder.Services.AddScoped<IFeedbackTriageSummaryProvider>(provider =>
        provider.GetRequiredService<FeedbackTriageJob>());
}
else
{
    builder.Services.AddSingleton<IFeedbackTriageSummaryProvider, DisabledFeedbackTriageSummaryProvider>();
}
#pragma warning disable EXTEXP0001
builder.Services.AddHttpClient<GitHubIssueClient>(client =>
        {
            client.BaseAddress = new Uri("https://api.github.com/");
            client.Timeout = TimeSpan.FromSeconds(30);
        })
        .RemoveAllResilienceHandlers()
        .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(10)
        });
#pragma warning restore EXTEXP0001
if (enableMock)
    builder.Services.AddHostedService<AiMockPromptBootstrapper>();

if (enableMock)
{
    builder.Services.AddSingleton<IMockScenarioLifecycle, MockScenarioLifecycle>();
    builder.Services.AddSingleton<IMockScenario>(provider => provider.GetRequiredService<IMockScenarioLifecycle>());

    var siteUrl = $"{builder.Configuration["ServerAPISiteUrl"]}api/";

    builder.Services.AddHttpClient(HttpClientNames.MorWalPiz, httpClient =>
    {
        httpClient.BaseAddress = new Uri(siteUrl);
        httpClient.DefaultRequestHeaders.Accept.Clear();
        httpClient.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("application/json"));
    });
    builder.Services.AddScoped<IYTService, YTServiceMock>();

    builder.Services.AddScoped<IYouTubeContentRepository, MatchMockRepository>();
    builder.Services.AddScoped<IProductRepository, ProductMockRepository>();
    builder.Services.AddScoped<ISponsorRepository, SponsorMockRepository>();
    builder.Services.AddScoped<IPartnerRepository, PartnerMockRepository>();
    builder.Services.AddScoped<ICampaignRepository, CampaignMockRepository>();
    builder.Services.AddScoped<ISponsorApplyRepository, SponsorApplyMockRepository>();
    builder.Services.AddScoped<IPageRepository, PageMockRepository>();
    builder.Services.AddSingleton<IBlogRepository, BlogMockRepository>();
    builder.Services.AddScoped<IChannelNavigationRepository, ChannelNavigationMockRepository>();
    builder.Services.AddScoped<ICalendarEventRepository, CalendarEventMockRepository>();
    builder.Services.AddScoped<
        MorWalPizVideo.Server.Services.Interfaces.IReservationEventRepository,
        MorWalPizVideo.Server.Services.Interfaces.ReservationEventMockRepository>();
    builder.Services.AddScoped<ICompilationRepository, CompilationMockRepository>();
    builder.Services.AddScoped<IShortLinkRepository, ShortLinkMockRepository>();
    builder.Services.AddScoped<IShortLinkRequestEventRepository, ShortLinkRequestEventMockRepository>();
    builder.Services.AddScoped<IQuickLinksRepository, QuickLinksMockRepository>();
    builder.Services.AddScoped<IChannelNewsRepository, ChannelNewsMockRepository>();
    builder.Services.AddScoped<IEditorialProductionCardRepository, EditorialProductionCardMockRepository>();
    builder.Services.AddScoped<IGalleryRepository, GalleryMockRepository>();
    builder.Services.AddScoped<IYTChannelRepository, YTChannelMockRepository>();
    builder.Services.AddScoped<ICategoryRepository, CategoryMockRepository>();
    builder.Services.AddScoped<IQueryLinkRepository, QueryLinkMockRepository>();
    builder.Services.AddScoped<IUserRepository, UserMockRepository>();
    builder.Services.AddScoped<IScriptStudioRepository, ScriptStudioMockRepository>();
    builder.Services.AddScoped<IScriptStudioGlobalPromptRepository, ScriptStudioGlobalPromptMockRepository>();
    builder.Services.AddScoped<IScriptStudioAuditRepository, ScriptStudioAuditMockRepository>();
    builder.Services.AddScoped<IUserGroupRepository, UserGroupMockRepository>();
    builder.Services.AddScoped<IImpersonationGrantRepository, ImpersonationGrantMockRepository>();
    builder.Services.AddScoped<IImpersonationSessionRepository, ImpersonationSessionMockRepository>();
    builder.Services.AddScoped<IImpersonationAuditRepository, ImpersonationAuditMockRepository>();
    builder.Services.AddScoped<IAuditEventRepository, AuditEventMockRepository>();
    builder.Services.AddScoped<ILoginAttemptRepository, LoginAttemptMockRepository>();
    builder.Services.AddScoped<IProductCategoryRepository, ProductCategoryMockRepository>(); // Example for

    builder.Services.AddScoped<IPublishScheduleRepository, PublishScheduleMockRepository>();
    builder.Services.AddScoped<IConfigurationRepository, ConfigurationMockRepository>(); // Aggiungi questa linea
    builder.Services.AddScoped<ICustomFormRepository, CustomFormMockRepository>();
    builder.Services.AddScoped<ICustomFormResponseRepository, CustomFormResponseMockRepository>();
    builder.Services.AddScoped<ISurveyRepository, SurveyMockRepository>();
    builder.Services.AddScoped<IAskCampaignRepository, AskCampaignMockRepository>();
    builder.Services.AddScoped<IAskSubmissionRepository, AskSubmissionMockRepository>();
    builder.Services.AddScoped<IAskReactionRepository, AskReactionMockRepository>();
    builder.Services.AddScoped<IFaqRepository, FaqMockRepository>();
    builder.Services.AddScoped<IFaqCategoryRepository, FaqCategoryMockRepository>();
    builder.Services.AddScoped<IFaqAnswerRepository, FaqAnswerMockRepository>();
    builder.Services.AddScoped<IFaqCandidateRepository, FaqCandidateMockRepository>();
    builder.Services.AddScoped<IFaqVoteRepository, FaqVoteMockRepository>();
    builder.Services.AddScoped<IApiKeyRepository, ApiKeyMockRepository>();
    builder.Services.AddScoped<ISocialAssetRepository, SocialAssetMockRepository>();
    builder.Services.AddScoped<IVideoImporterChannelSettingsRepository, VideoImporterChannelSettingsMockRepository>();
    builder.Services.AddScoped<IBackOfficeQuickActionPreferencesRepository, BackOfficeQuickActionPreferencesMockRepository>();
    builder.Services.AddScoped<ISocialAssetBlobService, SocialAssetBlobServiceMock>();
    builder.Services.AddScoped<ICompetitionRepository, CompetitionMockRepository>();

    // Shop repositories (Mock)
    builder.Services.AddScoped<IDigitalProductRepository, DigitalProductMockRepository>();
    builder.Services.AddScoped<IDigitalProductCategoryRepository, DigitalProductCategoryMockRepository>();
    builder.Services.AddScoped<ICustomerRepository, CustomerMockRepository>();
    builder.Services.AddScoped<ICartRepository, CartMockRepository>();
    builder.Services.AddScoped<IShopOrderRepository, ShopOrderMockRepository>();
    builder.Services.AddScoped<IShopCustomerSessionRepository, ShopCustomerSessionMockRepository>();

    // Insight repositories (Mock)
    builder.Services.AddScoped<IInsightTopicRepository, InsightTopicMockRepository>();
    builder.Services.AddScoped<IInsightNewsItemRepository, InsightNewsItemMockRepository>();
    builder.Services.AddScoped<IInsightContentPlanRepository, InsightContentPlanMockRepository>();
    builder.Services.AddScoped<IInsightSourceCursorRepository, InsightSourceCursorMockRepository>();
    builder.Services.AddScoped<IInsightCommentAnalysisRunRepository, InsightCommentAnalysisRunMockRepository>();

    // Shooting ITA repositories (Mock)
    builder.Services.AddScoped<IUserChannelRepository, UserChannelMockRepository>();
    builder.Services.AddScoped<IUserChannelOwnerRepository, UserChannelOwnerMockRepository>();
    builder.Services.AddScoped<IUserRequestRepository, UserRequestMockRepository>();
    builder.Services.AddSingleton<SmtpMockService>();
    builder.Services.AddSingleton<INewsletterEmailService>(provider => provider.GetRequiredService<SmtpMockService>());
    builder.Services.AddScoped<IPushSubscriptionRepository, PushSubscriptionMockRepository>();
    builder.Services.AddScoped<IPublicAccountRepository, PublicAccountMockRepository>();
    builder.Services.AddScoped<IFeedbackRepository, FeedbackMockRepository>();
    builder.Services.AddScoped<MorWalPizVideo.Domain.EmailHistory.IEmailHistoryRepository, MorWalPizVideo.Domain.EmailHistory.EmailHistoryMockRepository>();
    builder.Services.AddScoped<IBlogInteractionRepository, BlogInteractionMockRepository>();
    builder.Services.AddScoped<IPushAudienceRepository, PushAudienceMockRepository>();
    builder.Services.AddScoped<IPushNotificationTemplateRepository, PushNotificationTemplateMockRepository>();
    builder.Services.AddScoped<IPushDispatchRepository, PushDispatchMockRepository>();
    builder.Services.AddScoped<IPushDispatchRecipientRepository, PushDispatchRecipientMockRepository>();
    builder.Services.AddSingleton<IWebPushSender, WebPushSenderMock>();
    builder.Services.AddScoped<INewsletterRepository, NewsletterMockRepository>();
    builder.Services.AddScoped<INewsletterTemplateRepository, NewsletterTemplateMockRepository>();
    builder.Services.AddScoped<INewsletterUserRepository, NewsletterUserMockRepository>();
    builder.Services.AddScoped<NewsletterRecipientMockRepository>();
    builder.Services.AddScoped<INewsletterRecipientRepository>(provider =>
        provider.GetRequiredService<NewsletterRecipientMockRepository>());
    builder.Services.AddScoped<INewsletterRecipientDispatchRepository>(provider =>
        provider.GetRequiredService<NewsletterRecipientMockRepository>());
    builder.Services.AddScoped<INewsletterEventRepository, NewsletterEventMockRepository>();

    // services
    builder.Services.AddScoped<ICrossApiService, MockCrossApiService>();
    builder.Services.AddScoped<IDiscordService, DiscordServiceMock>();
    builder.Services.AddScoped<ITelegramService, TelegramServiceMock>();
    builder.Services.AddScoped<IFacebookService, FacebookServiceMock>();
    builder.Services.AddScoped<IBlobService, BlobServiceMock>();
    builder.Services.AddScoped<IImageGenerationService, ImageGenerationServiceMock>();
    builder.Services.AddScoped<IFaqCandidateAiProvider, FaqCandidateAiProviderMock>();
    builder.Services.AddScoped<SocialAssetService>();

    // Insight Agent Service (Mock)
    builder.Services.AddScoped<IInsightAgentService, MockInsightAgentService>();

}
else
{
    // Register MongoDB serializer with protection against re-registration (important for testing scenarios)
    try
    {
        BsonSerializer.RegisterSerializer(typeof(object), new MorWalPizVideo.Server.Models.Serializers.ObjectWithJsonElementSerializer());
    }
    catch (Exception)
    {
        // Serializer already registered - this is expected in testing scenarios
        // where multiple WebApplicationFactory instances are created
    }

    builder.Services.Configure<MorWalPizDatabaseSettings>(
        builder.Configuration.GetSection("MorWalPizDatabase"));

    builder.Services.AddScoped<IMongoDbService, MongoDbService>();
    builder.Services.AddScoped<IMongoDatabase>(provider =>
        provider.GetRequiredService<IMongoDbService>().GetDatabase());

    builder.Services.AddScoped<IYouTubeContentRepository, YouTubeContentRepository>();
    builder.Services.AddScoped<IPublicAccountRepository, PublicAccountRepository>();
    builder.Services.AddScoped<IFeedbackRepository, FeedbackRepository>();
    builder.Services.AddScoped<MorWalPizVideo.Domain.EmailHistory.IEmailHistoryRepository, MorWalPizVideo.Domain.EmailHistory.EmailHistoryRepository>();
    builder.Services.AddScoped<IBlogInteractionRepository, BlogInteractionRepository>();
    builder.Services.AddScoped<IProductRepository, ProductRepository>();
    builder.Services.AddScoped<ISponsorRepository, SponsorRepository>();
    builder.Services.AddScoped<IPartnerRepository, PartnerRepository>();
    builder.Services.AddScoped<ICampaignRepository, CampaignRepository>();
    builder.Services.AddScoped<ISponsorApplyRepository, SponsorApplyRepository>();
    builder.Services.AddScoped<IPageRepository, PageRepository>();
    builder.Services.AddScoped<IBlogRepository, BlogRepository>();
    builder.Services.AddScoped<IChannelNavigationRepository, ChannelNavigationRepository>();
    builder.Services.AddScoped<ICalendarEventRepository, CalendarEventRepository>();
    builder.Services.AddScoped<
        MorWalPizVideo.Server.Services.Interfaces.IReservationEventRepository,
        MorWalPizVideo.Server.Services.Interfaces.ReservationEventRepository>();
    builder.Services.AddScoped<ICompilationRepository, CompilationRepository>();
    builder.Services.AddScoped<IShortLinkRepository, ShortLinkRepository>();
    builder.Services.AddScoped<IShortLinkRequestEventRepository, ShortLinkRequestEventRepository>();
    builder.Services.AddScoped<IQuickLinksRepository, QuickLinksRepository>();
    builder.Services.AddScoped<IChannelNewsRepository, ChannelNewsRepository>();
    builder.Services.AddScoped<IEditorialProductionCardRepository, EditorialProductionCardRepository>();
    builder.Services.AddScoped<IGalleryRepository, GalleryRepository>();
    builder.Services.AddScoped<IYTChannelRepository, YTChannelRepository>();
    builder.Services.AddScoped<ICategoryRepository, CategoryRepository>();
    builder.Services.AddScoped<IQueryLinkRepository, QueryLinkRepository>();
    builder.Services.AddScoped<IPublishScheduleRepository, PublishScheduleRepository>();
    builder.Services.AddScoped<IConfigurationRepository, ConfigurationRepository>(); // Aggiungi questa linea
    builder.Services.AddScoped<IUserRepository, UserRepository>();
    builder.Services.AddScoped<IScriptStudioRepository, ScriptStudioRepository>();
    builder.Services.AddScoped<IScriptStudioGlobalPromptRepository, ScriptStudioGlobalPromptRepository>();
    builder.Services.AddScoped<IScriptStudioAuditRepository, ScriptStudioAuditRepository>();
    builder.Services.AddScoped<IUserGroupRepository, UserGroupRepository>();
    builder.Services.AddScoped<IImpersonationGrantRepository, ImpersonationGrantRepository>();
    builder.Services.AddScoped<IImpersonationSessionRepository, ImpersonationSessionRepository>();
    builder.Services.AddScoped<IImpersonationAuditRepository, ImpersonationAuditRepository>();
    builder.Services.AddScoped<IAuditEventRepository, AuditEventRepository>();
    builder.Services.AddScoped<ILoginAttemptRepository, LoginAttemptRepository>();
    builder.Services.AddScoped<IProductCategoryRepository, ProductCategoryRepository>();
    builder.Services.AddScoped<ICustomFormRepository, CustomFormRepository>();
    builder.Services.AddScoped<ICustomFormResponseRepository, CustomFormResponseRepository>();
    builder.Services.AddScoped<ISurveyRepository, SurveyRepository>();
    builder.Services.AddScoped<IAskCampaignRepository, AskCampaignRepository>();
    builder.Services.AddScoped<IAskSubmissionRepository, AskSubmissionRepository>();
    builder.Services.AddScoped<IAskReactionRepository, AskReactionRepository>();
    builder.Services.AddScoped<IFaqRepository, FaqRepository>();
    builder.Services.AddScoped<IFaqCategoryRepository, FaqCategoryRepository>();
    builder.Services.AddScoped<IFaqAnswerRepository, FaqAnswerRepository>();
    builder.Services.AddScoped<IFaqCandidateRepository, FaqCandidateRepository>();
    builder.Services.AddScoped<IFaqVoteRepository, FaqVoteRepository>();
    builder.Services.AddScoped<IApiKeyRepository, ApiKeyRepository>();
    builder.Services.AddScoped<ICompetitionRepository, CompetitionRepository>();

    // Shop repositories (Production)
    builder.Services.AddScoped<IDigitalProductRepository, DigitalProductRepository>();
    builder.Services.AddScoped<IDigitalProductCategoryRepository, DigitalProductCategoryRepository>();
    builder.Services.AddScoped<ICustomerRepository, CustomerRepository>();
    builder.Services.AddScoped<ICartRepository, CartRepository>();
    builder.Services.AddScoped<IShopOrderRepository, ShopOrderRepository>();
    builder.Services.AddScoped<IShopCustomerSessionRepository, ShopCustomerSessionRepository>();

    // Insight repositories (Production)
    builder.Services.AddScoped<IInsightTopicRepository, InsightTopicRepository>();
    builder.Services.AddScoped<IInsightNewsItemRepository, InsightNewsItemRepository>();
    builder.Services.AddScoped<IInsightContentPlanRepository, InsightContentPlanRepository>();
    builder.Services.AddScoped<IInsightSourceCursorRepository, InsightSourceCursorRepository>();
    builder.Services.AddScoped<IInsightCommentAnalysisRunRepository, InsightCommentAnalysisRunRepository>();

    // Shooting ITA repositories (Production)
    builder.Services.AddScoped<IUserChannelRepository, UserChannelRepository>();
    builder.Services.AddScoped<IUserChannelOwnerRepository, UserChannelOwnerRepository>();
    builder.Services.AddScoped<IUserRequestRepository, UserRequestRepository>();
    builder.Services.AddScoped<INewsletterEmailService, SmtpNewsletterEmailService>();
    builder.Services.AddScoped<IPushSubscriptionRepository, PushSubscriptionRepository>();
    builder.Services.AddScoped<IPushAudienceRepository, PushAudienceRepository>();
    builder.Services.AddScoped<IPushNotificationTemplateRepository, PushNotificationTemplateRepository>();
    builder.Services.AddScoped<IPushDispatchRepository, PushDispatchRepository>();
    builder.Services.AddScoped<IPushDispatchRecipientRepository, PushDispatchRecipientRepository>();
    builder.Services.AddScoped<IWebPushSender, WebPushSender>();
    builder.Services.AddScoped<INewsletterRepository, NewsletterRepository>();
    builder.Services.AddScoped<INewsletterTemplateRepository, NewsletterTemplateRepository>();
    builder.Services.AddScoped<INewsletterUserRepository, NewsletterUserRepository>();
    builder.Services.AddScoped<NewsletterRecipientRepository>();
    builder.Services.AddScoped<INewsletterRecipientRepository>(provider =>
        provider.GetRequiredService<NewsletterRecipientRepository>());
    builder.Services.AddScoped<INewsletterRecipientDispatchRepository>(provider =>
        provider.GetRequiredService<NewsletterRecipientRepository>());
    builder.Services.AddScoped<INewsletterEventRepository, NewsletterEventRepository>();

    builder.Services.AddScoped<DataService>();
    builder.Services.AddScoped<IYTService, YTService>();
    // services
    builder.Services.AddScoped<ICrossApiService, CrossApiService>();
    builder.Services.AddScoped<IDiscordService, DiscordService>();
    builder.Services.AddScoped<ITelegramService, TelegramService>();
    builder.Services.AddScoped<IFacebookService, FacebookService>();
    builder.Services.AddSingleton<BlobServiceClient>(provider =>
    {
        var options = provider.GetRequiredService<IOptions<BlobStorageOptions>>().Value;
        return BlobStorageClientFactory.Create(options, new DefaultAzureCredential());
    });
    builder.Services.AddScoped<IBlobService, BlobService>();
    builder.Services.AddScoped<ISocialAssetRepository, SocialAssetRepository>();
    builder.Services.AddScoped<IVideoImporterChannelSettingsRepository, VideoImporterChannelSettingsRepository>();
    builder.Services.AddScoped<IBackOfficeQuickActionPreferencesRepository, BackOfficeQuickActionPreferencesRepository>();
    builder.Services.AddScoped<ISocialAssetBlobService, SocialAssetBlobService>();
    builder.Services.AddScoped<SocialAssetService>();
    builder.Services.AddScoped<IImageGenerationService, ImageGenerationService>();
    builder.Services.AddScoped<IFaqCandidateAiProvider, SemanticKernelFaqCandidateAiProvider>();
    builder.Services.AddScoped<IMongoIndexOperationsService, MongoIndexOperationsService>();
    builder.Services.AddScoped<MongoIndexInitializationService>();
    builder.Services.AddScoped<MongoIndexCollectionMigrationService>();

    // Insight Agent Service (Production)
    builder.Services.AddScoped<IInsightAgentService, InsightAgentService>();
}

builder.Services.AddScoped<IInsightIngestionService, InsightIngestionService>();
builder.Services.AddScoped<IInsightCommentAnalysisService, InsightCommentAnalysisService>();
builder.Services.AddScoped<INewsletterDispatchService, NewsletterDispatchService>();
builder.Services.AddScoped<IPushDispatchService, PushDispatchService>();
builder.Services.AddScoped<PushDispatchService>();
builder.Services.AddScoped<CustomFormResponseEmailJob>();
builder.Services.AddScoped<IInsightCommentAnalysisScheduler>(provider =>
    new InsightCommentAnalysisScheduler(provider.GetService<IBackgroundJobClient>()));

if (enableSwagger)
{
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(options =>
    {
        options.SwaggerDoc("v1", new OpenApiInfo
        {
            Title = "MorWalPiz BackOffice API",
            Version = "v1",
            Description = "API for managing MorWalPizVideo content and resources"
        });

        // Define JWT Bearer security scheme
        options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
        {
            Name = "Authorization",
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            In = ParameterLocation.Header,
            Description = "JWT Authorization header using the Bearer scheme. Enter your token in the text input below."
        });

        // Define API Key security scheme
        options.AddSecurityDefinition("ApiKey", new OpenApiSecurityScheme
        {
            Name = builder.Configuration["ApiKeySettings:HeaderName"] ?? "X-API-Key",
            Type = SecuritySchemeType.ApiKey,
            In = ParameterLocation.Header,
            Description = "API Key for service-to-service authentication. Enter your API key in the text input below."
        });

        // Apply security requirements based on endpoint metadata
        options.OperationFilter<SecurityRequirementsOperationFilter>();
        options.OperationFilter<BootstrapAdminHeaderOperationFilter>();
    });
}

if (enableHangFire)
{
    var hangfireSettings = HangfireConfiguration.GetRequiredMongoSettings(builder.Configuration);
    var hangfireMongoClient = new MongoClient(hangfireSettings.ConnectionString);
    builder.Services.AddSingleton<IMongoClient>(hangfireMongoClient);

    builder.Services.AddHangfire(config =>
    {
        config.SetDataCompatibilityLevel(CompatibilityLevel.Version_170)
              .UseSimpleAssemblyNameTypeSerializer()
              .UseDefaultTypeSerializer();

        config.UseCosmosStorage(
            hangfireMongoClient,
            hangfireSettings.DatabaseName,
            new CosmosStorageOptions
            {
                Prefix = "hangfire",
                MigrationOptions = new MongoMigrationOptions
                {
                    MigrationStrategy = new MigrateMongoMigrationStrategy(),
                    BackupStrategy = new CollectionMongoBackupStrategy()
                }
            });
    });

    if (hangfireTestMode)
        builder.Services.AddHangfireServer(options => options.WorkerCount = 1);
    else
        builder.Services.AddHangfireServer();
}

var app = builder.Build();

app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        var exception = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()?.Error;
        var logger = context.RequestServices.GetRequiredService<ILogger<Program>>();
        logger.LogError(exception, "Unhandled request failure for {Path}", context.Request.Path);

        var isDevelopmentDiagnosticsEnabled = app.Environment.IsDevelopment() && enableDev;
        var statusCode = exception is MongoDB.Driver.MongoException
            ? StatusCodes.Status503ServiceUnavailable
            : StatusCodes.Status500InternalServerError;

        if (isDevelopmentDiagnosticsEnabled)
        {
            await Results.Problem(
                statusCode: statusCode,
                title: "Unhandled request failure",
                detail: MorWalPizVideo.BackOffice.Services.DiagnosticsRedactor.Redact(exception?.Message),
                extensions: new Dictionary<string, object?>
                {
                    ["exceptionType"] = exception?.GetType().FullName,
                    ["stackTrace"] = exception?.StackTrace
                }).ExecuteAsync(context);
            return;
        }

        await Results.Problem(
            statusCode: statusCode,
            title: statusCode == StatusCodes.Status503ServiceUnavailable
                ? "Service temporarily unavailable"
                : "An unexpected error occurred").ExecuteAsync(context);
    });
});

if (enableHangFire)
{
    // Use Hangfire Dashboard (accessible via /hangfire)
    app.UseHangfireDashboard(options: new DashboardOptions
    {
        Authorization = [new HangfireAdminAuthorizationFilter()]
    });

    if (hangfireTestMode)
    {
        foreach (var recurringJobId in new[]
        {
            "news-job",
            "youtube-sync-job",
            GalleryCleanupJob.JobId,
            AskRetentionJob.JobId,
            ReservationRetentionJob.JobId,
            ScriptStudioAuditRetentionJob.JobId,
            FaqVoteReconciliationJob.JobId,
            "newsletter-scheduled-reconciliation",
            "push-dispatch-reconciliation",
            CustomFormResponseEmailJob.JobId,
            "feedback-report-ai-triage"
        })
        {
            RecurringJob.RemoveIfExists(recurringJobId);
        }

        RecurringJob.AddOrUpdate<HangfireStorageTestJob>(
            HangfireStorageTestJob.JobId,
            job => job.Execute(),
            HangfireStorageTestJob.CronSchedule);
    }
    else
    {
        RecurringJob.RemoveIfExists(HangfireStorageTestJob.JobId);

        RecurringJob.AddOrUpdate<NewsJobs>(
            "news-job",
            job => job.ExecuteAsync(),
            "0 18 * * 0");

        var youtubeSyncCron = app.Configuration["YouTubeSyncCron"] ?? "0 3 * * *";
        RecurringJob.AddOrUpdate<YouTubeSyncJob>(
            "youtube-sync-job",
            job => job.ExecuteAsync(),
            youtubeSyncCron);

        RecurringJob.AddOrUpdate<GalleryCleanupJob>(
            GalleryCleanupJob.JobId,
            job => job.ExecuteAsync(),
            Cron.Daily);

        var askRetentionCron = app.Configuration["Ask:RetentionCron"] ?? "0 2 * * *";
        RecurringJob.AddOrUpdate<AskRetentionJob>(
            AskRetentionJob.JobId,
            job => job.ExecuteAsync(),
            askRetentionCron);

        RecurringJob.AddOrUpdate<ReservationRetentionJob>(
            ReservationRetentionJob.JobId,
            job => job.ExecuteAsync(),
            Cron.Daily);

        var scriptStudioAuditRetentionCron = app.Configuration["ScriptStudio:AuditRetentionCron"] ?? "0 2 * * *";
        RecurringJob.AddOrUpdate<ScriptStudioAuditRetentionJob>(
            ScriptStudioAuditRetentionJob.JobId,
            job => job.ExecuteAsync(),
            scriptStudioAuditRetentionCron);

        var faqVoteReconciliationCron = app.Configuration["Faq:VoteReconciliationCron"] ?? "*/15 * * * *";
        RecurringJob.AddOrUpdate<FaqVoteReconciliationJob>(
            FaqVoteReconciliationJob.JobId,
            job => job.ExecuteAsync(),
            faqVoteReconciliationCron);

        RecurringJob.AddOrUpdate<NewsletterDispatchService>(
            "newsletter-scheduled-reconciliation",
            service => service.ReconcileScheduledAsync(CancellationToken.None),
            builder.Configuration["Newsletter:ReconciliationCron"] ?? "*/5 * * * *");

        RecurringJob.AddOrUpdate<PushDispatchService>(
            "push-dispatch-reconciliation",
            service => service.ReconcileAsync(CancellationToken.None),
            builder.Configuration["WebPush:ReconciliationCron"] ?? "*/10 * * * *");

        RecurringJob.AddOrUpdate<CustomFormResponseEmailJob>(
            CustomFormResponseEmailJob.JobId,
            job => job.ExecuteAsync(CancellationToken.None),
            builder.Configuration[CustomFormResponseEmailJob.CronConfigurationKey]
                ?? CustomFormResponseEmailJob.DefaultCronSchedule);

        if (enableFeedbackTriage)
            RecurringJob.AddOrUpdate<FeedbackTriageJob>(
                "feedback-report-ai-triage",
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Hourly);
        else
            RecurringJob.RemoveIfExists("feedback-report-ai-triage");
    }
}

app.MapDefaultEndpoints();

if (enableSwagger)
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "MorWalPiz BackOffice API v1");
        options.RoutePrefix = "swagger";
    });
}

app.UseHttpsRedirection();

// Add HSTS header for production
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}


// ADR-002 follow-up (TD-007): fail closed outside Development instead of falling back to an open policy.
if (app.Environment.IsDevelopment())
{
    app.UseCors();
}
else
{
    app.UseCors("MorWalPizPolicy");
}

app.UseRouting();
app.UseAuthentication();
app.UseMiddleware<ImpersonationHardBlockMiddleware>();
app.UseMiddleware<CookieAntiforgeryMiddleware>();
app.UseAuthorization();
app.UseMiddleware<ChannelScopeMiddleware>();

app.MapControllers();

app.Run();

namespace MorWalPizVideo.BackOffice
{
    public partial class Program { }
}
