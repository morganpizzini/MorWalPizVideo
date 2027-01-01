namespace MorWalPizVideo.Models.Constraints;

public static class AuthorizationPermissionKeys
{
  public const string BackofficeAccess = "backoffice.access";
  public const string BackofficeManageAll = "backoffice.manageall";
  public const string BackofficeImpersonate = "backoffice.impersonate";

  public const string UsersView = "users.view";
  public const string UsersManage = "users.manage";
  public const string UsersCreate = "users.create";
  public const string UsersUpdate = "users.update";
  public const string UsersDelete = "users.delete";
  public const string UsersPermissionsManage = "users.permissions.manage";
  public const string PublicAccountsView = "publicaccounts.view";
  public const string PublicAccountsDisable = "publicaccounts.disable";
  public const string PublicAccountsDelete = "publicaccounts.delete";
  public const string TravelReportsView = "travelreports.view";
  public const string TravelReportsManage = "travelreports.manage";
  public const string FeedbackView = "feedback.view";
  public const string FeedbackManage = "feedback.manage";
  public const string EmailsHistoryView = "emails.history.view";
  public const string BlogInteractionsView = "blog.interactions.view";
  public const string BlogCommentsModerate = "blog.comments.moderate";
  public const string PortalAccessManage = "portalaccess.manage";
  public const string BlogInteractionsManage = "blog.interactions.manage";
  public const string ScriptsStudio = "scripts.studio";
  public const string ScriptsGlobalPromptManage = "scripts.globalprompt.manage";
  public const string ScriptsQuotaManage = "scripts.quota.manage";
  public const string AiPromptsView = "ai.prompts.view";
  public const string AiPromptsEdit = "ai.prompts.edit";
  public const string AiPromptsEvaluate = "ai.prompts.evaluate";
  public const string AiPromptsActivate = "ai.prompts.activate";

  public const string VideosView = "videos.view";
  public const string VideosManage = "videos.manage";
  public const string VideosCreate = "videos.create";
  public const string VideosUpdate = "videos.update";
  public const string VideosDelete = "videos.delete";
  public const string VideosImport = "videos.import";
  public const string VideosTranslate = "videos.translate";
  public const string VideosPublish = "videos.publish";

  public const string ChannelsView = "channels.view";
  public const string ChannelsAdmin = "channels.admin";
  public const string ChannelsManage = "channels.manage";
  public const string ChannelsCreate = "channels.create";
  public const string ChannelsUpdate = "channels.update";
  public const string ChannelsDelete = "channels.delete";

  public const string CategoriesView = "categories.view";
  public const string CategoriesManage = "categories.manage";
  public const string CategoriesCreate = "categories.create";
  public const string CategoriesUpdate = "categories.update";
  public const string CategoriesDelete = "categories.delete";

  public const string ImagesView = "images.view";
  public const string ImagesManage = "images.manage";
  public const string ImagesCreate = "images.create";
  public const string ImagesDelete = "images.delete";
  public const string SocialAssetsUpload = "socialassets.upload";
  public const string VideoImporterSettingsRead = "videoimporter.settings.read";
  public const string VideoImporterSettingsWrite = "videoimporter.settings.write";
  public const string MongoIndexesInitialize = "mongoindexes.initialize";

  public const string CalendarView = "calendar.view";
  public const string CalendarManage = "calendar.manage";
  public const string CalendarCreate = "calendar.create";
  public const string CalendarUpdate = "calendar.update";
  public const string CalendarDelete = "calendar.delete";

  public const string ShortLinksView = "shortlinks.view";
  public const string ShortLinksManage = "shortlinks.manage";
  public const string ShortLinksCreate = "shortlinks.create";
  public const string ShortLinksUpdate = "shortlinks.update";
  public const string ShortLinksDelete = "shortlinks.delete";

  public const string QuickLinksView = "quicklinks.view";
  public const string QuickLinksManage = "quicklinks.manage";
  public const string QuickLinksCreate = "quicklinks.create";
  public const string QuickLinksUpdate = "quicklinks.update";
  public const string QuickLinksDelete = "quicklinks.delete";

  public const string ChannelNewsView = "channelnews.view";
  public const string ChannelNewsManage = "channelnews.manage";
  public const string ChannelNewsCreate = "channelnews.create";
  public const string ChannelNewsUpdate = "channelnews.update";
  public const string ChannelNewsDelete = "channelnews.delete";

  public const string EditorialProductionCardsView = "editorialproductioncards.view";
  public const string EditorialProductionCardsManage = "editorialproductioncards.manage";
  public const string EditorialProductionCardsCreate = "editorialproductioncards.create";
  public const string EditorialProductionCardsUpdate = "editorialproductioncards.update";
  public const string EditorialProductionCardsDelete = "editorialproductioncards.delete";

  public const string AskView = "ask.view";
  public const string AskManage = "ask.manage";
  public const string AskCreate = "ask.create";
  public const string AskUpdate = "ask.update";
  public const string AskModerate = "ask.moderate";
  public const string FaqView = "faq.view";
  public const string FaqManage = "faq.manage";
  public const string FaqCandidates = "faq.candidates";

  public const string PagesView = "pages.view";
  public const string PagesManage = "pages.manage";
  public const string PagesCreate = "pages.create";
  public const string PagesUpdate = "pages.update";
  public const string PagesDelete = "pages.delete";

  public const string NavigationView = "navigation.view";
  public const string NavigationManage = "navigation.manage";
  public const string NavigationUpdate = "navigation.update";

  public const string QueryLinksView = "querylinks.view";
  public const string QueryLinksManage = "querylinks.manage";
  public const string QueryLinksCreate = "querylinks.create";
  public const string QueryLinksUpdate = "querylinks.update";
  public const string QueryLinksDelete = "querylinks.delete";

  public const string FormsView = "forms.view";
  public const string FormsManage = "forms.manage";
  public const string FormsCreate = "forms.create";
  public const string FormsUpdate = "forms.update";
  public const string FormsDelete = "forms.delete";
  public const string FormsResponsesView = "forms.responses.view";
  public const string InsightsView = "insights.view";
  public const string InsightsManage = "insights.manage";
  public const string InsightsCreate = "insights.create";
  public const string InsightsUpdate = "insights.update";
  public const string InsightsDelete = "insights.delete";
  public const string InsightsScan = "insights.scan";

  public const string ApiKeysView = "apikeys.view";
  public const string ApiKeysManage = "apikeys.manage";
  public const string ApiKeysCreate = "apikeys.create";
  public const string ApiKeysUpdate = "apikeys.update";
  public const string ApiKeysDelete = "apikeys.delete";

  public const string ConfigurationsView = "configurations.view";
  public const string ConfigurationsManage = "configurations.manage";
  public const string ConfigurationsCreate = "configurations.create";
  public const string ConfigurationsUpdate = "configurations.update";
  public const string ConfigurationsDelete = "configurations.delete";

  public const string ProductCategoriesView = "productcategories.view";
  public const string ProductCategoriesManage = "productcategories.manage";
  public const string ProductCategoriesCreate = "productcategories.create";
  public const string ProductCategoriesUpdate = "productcategories.update";
  public const string ProductCategoriesDelete = "productcategories.delete";

  public const string SponsorsView = "sponsors.view";
  public const string SponsorsManage = "sponsors.manage";
  public const string SponsorsCreate = "sponsors.create";
  public const string SponsorsUpdate = "sponsors.update";
  public const string SponsorsDelete = "sponsors.delete";

  public const string PartnersView = "partners.view";
  public const string PartnersManage = "partners.manage";
  public const string PartnersCreate = "partners.create";
  public const string PartnersUpdate = "partners.update";
  public const string PartnersDelete = "partners.delete";

  public const string CampaignsView = "campaigns.view";
  public const string CampaignsManage = "campaigns.manage";
  public const string CampaignsCreate = "campaigns.create";
  public const string CampaignsUpdate = "campaigns.update";
  public const string CampaignsDelete = "campaigns.delete";

  public const string ProductsView = "products.view";
  public const string ProductsManage = "products.manage";
  public const string ProductsCreate = "products.create";
  public const string ProductsUpdate = "products.update";
  public const string ProductsDelete = "products.delete";

  public const string CompilationsView = "compilations.view";
  public const string CompilationsManage = "compilations.manage";
  public const string CompilationsCreate = "compilations.create";
  public const string CompilationsUpdate = "compilations.update";
  public const string CompilationsDelete = "compilations.delete";

  /// <summary>Canonical permission gating the platform-wide Web Push section in BackOffice.</summary>
  public const string PushPlatformSend = "push.platform.send";

  public const string DiagnosticsView = "diagnostics.view";
}

public static class AuthorizationGroupCodes
{
  // Canonical lowercase group codes.
  public const string Admin = "admin";
  public const string Contributor = "contributor";
}
