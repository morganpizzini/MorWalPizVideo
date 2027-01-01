const baseEndpoint = "api";

const VIDEOS = `${baseEndpoint}/videos`;
const VIDEOS_DETAIL = `${VIDEOS}/{videoId}`;
const VIDEOS_VIDEO_REFS = `${VIDEOS_DETAIL}/video-refs`;
const VIDEOS_IMAGES = `${VIDEOS_DETAIL}/images`;
const VIDEOS_IMAGE_DETAIL = `${VIDEOS_IMAGES}/{imageIndex}`;
const CATEGORIES = `${baseEndpoint}/categories`;
const CATEGORIES_DETAIL = `${CATEGORIES}/{categoryId}`;
const QUERYLINKS = `${baseEndpoint}/querylinks`;
const QUERYLINKS_DETAIL = `${QUERYLINKS}/{querylinkId}`;
const SHORTLINKS = `${baseEndpoint}/shortlinks`;
const SHORTLINKS_DETAIL = `${SHORTLINKS}/{querylinkId}`;
const SHORTLINKS_SHARE = `${SHORTLINKS_DETAIL}/share`;
const QUICKLINKS = `${baseEndpoint}/quicklinks`;
const QUICKLINKS_DETAIL = `${QUICKLINKS}/{quickLinksId}`;
const PRODUCTS = `${baseEndpoint}/products`;
const PRODUCTS_DETAIL = `${PRODUCTS}/{productId}`;
const PRODUCTS_BULK = `${PRODUCTS}/bulk`;
const PRODUCTS_CATEGORIES_BULK = `${PRODUCTS}/categories/bulk`;
const PRODUCTCATEGORIES = `${baseEndpoint}/productcategories`;
const PRODUCTCATEGORIES_DETAIL = `${PRODUCTCATEGORIES}/{productCategoryId}`;
const SPONSORS = `${baseEndpoint}/sponsors`;
const SPONSORS_DETAIL = `${SPONSORS}/{sponsorId}`;
const COMPILATIONS = `${baseEndpoint}/compilations`;
const COMPILATIONS_DETAIL = `${COMPILATIONS}/{compilationId}`;
const CUSTOMFORMS = `${baseEndpoint}/customforms`;
const CUSTOMFORMS_DETAIL = `${CUSTOMFORMS}/{customFormId}`;
const CUSTOMFORMS_ACTIVE = `${CUSTOMFORMS}/active`;
const CUSTOMFORMS_BY_URL = `${CUSTOMFORMS}/url/{url}`;
const CUSTOMFORMS_RESPONSES = `${CUSTOMFORMS}/{customFormId}/responses`;
const SURVEYS_ACTIVE = `${baseEndpoint}/surveys/active`;
const SURVEYS_BY_URL = `${baseEndpoint}/surveys/url/{url}`;
const SURVEYS = `${baseEndpoint}/surveys`;
const SURVEYS_DETAIL = `${SURVEYS}/{surveyId}`;
const COMPILATIONS_BY_URL = `${baseEndpoint}/compilations/{url}`;
const CALENDAREVENTS = `${baseEndpoint}/calendarEvents`;
const CALENDAREVENTS_DETAIL = `${CALENDAREVENTS}/by-title/{title}`;
const CALENDAREVENTS_ID = `${CALENDAREVENTS}/{id}`;
const BLOG_POSTS = `${baseEndpoint}/blogposts`;
const BLOG_POST_DETAIL = `${BLOG_POSTS}/{id}`;
const BLOG_POST_SHORT_LINK = `${BLOG_POST_DETAIL}/short-link`;
const BLOG = `${baseEndpoint}/blog`;
const BLOG_DETAIL = `${BLOG}/{slug}`;
const PUBLIC_ACCOUNTS = `${baseEndpoint}/publicaccounts`;
const PUBLIC_ACCOUNT_DETAIL = `${PUBLIC_ACCOUNTS}/{accountId}`;
const PUBLIC_ACCOUNT_DISABLE = `${PUBLIC_ACCOUNT_DETAIL}/disable`;
const FEEDBACK = "api/v1/feedback";
const EMAIL_HISTORY = "api/v1/platform/emails";
const EMAIL_HISTORY_DETAIL = `${EMAIL_HISTORY}/{emailId}`;
const EMAIL_HISTORY_TEST = `${EMAIL_HISTORY}/test`;
const FEEDBACK_DETAIL = `${FEEDBACK}/{feedbackId}`;
const FEEDBACK_STATUS = `${FEEDBACK_DETAIL}/status`;
const PUBLIC_ACCOUNT_INTERACTIONS = `${baseEndpoint}/blog-interactions/accounts/{accountId}`;
const PUBLIC_ACCOUNT_PORTAL_ACCESS = `${PUBLIC_ACCOUNT_INTERACTIONS}/access`;
const BLOG_INTERACTION_COMMENTS = `${baseEndpoint}/blog-interactions/comments`;
const BLOG_INTERACTION_ARTICLES = `${baseEndpoint}/blog-interactions/articles`;
const CHANNELS = `${baseEndpoint}/channels`;
const CHANNELS_ACCESSIBLE = `${CHANNELS}/accessible`;
const CHANNELS_DETAIL = `${CHANNELS}/{channelId}`;
const CHANNEL_LOGO = `${CHANNELS_DETAIL}/logo`;
const CHANNEL_TERMINOLOGY = `${CHANNELS}/terminology`;
const CHANNEL_NEWS = `${baseEndpoint}/channelnews`;
const CHANNEL_NEWS_DETAIL = `${CHANNEL_NEWS}/{id}`;
const CHANNEL_NEWS_STATUS = `${CHANNEL_NEWS_DETAIL}/status`;
const CHANNEL_NEWS_IMAGES = `${CHANNEL_NEWS_DETAIL}/images`;
const CHANNEL_NEWS_IMAGE_DETAIL = `${CHANNEL_NEWS_IMAGES}/{imageIndex}`;
const EDITORIAL_PRODUCTION_CARDS = `${baseEndpoint}/editorial-production-cards`;
const EDITORIAL_PRODUCTION_CARD_DETAIL = `${EDITORIAL_PRODUCTION_CARDS}/{id}`;
const EDITORIAL_PRODUCTION_CARD_FROM_PLAN = `${EDITORIAL_PRODUCTION_CARDS}/from-plan/{planId}`;
const GALLERIES = `${baseEndpoint}/galleries`;
const GALLERIES_DETAIL = `${GALLERIES}/{id}`;
const GALLERY_IMAGES = `${GALLERIES_DETAIL}/images`;
const GALLERY_IMAGE_DETAIL = `${GALLERY_IMAGES}/{imageIndex}`;
const NEWSLETTERS = `${baseEndpoint}/newsletters`;
const NEWSLETTERS_DETAIL = `${NEWSLETTERS}/{id}`;
const NEWSLETTERS_STATE = `${NEWSLETTERS_DETAIL}/state`;
const NEWSLETTERS_SEND = `${NEWSLETTERS_DETAIL}/send`;
const NEWSLETTERS_SCHEDULE = `${NEWSLETTERS_DETAIL}/schedule`;
const NEWSLETTERS_PREVIEW = `${NEWSLETTERS_DETAIL}/preview`;
const NEWSLETTERS_SUBSCRIBERS = `${NEWSLETTERS_DETAIL}/subscribers`;
const NEWSLETTERS_STATS = `${NEWSLETTERS_DETAIL}/stats`;
const NEWSLETTER_TEMPLATES = `${NEWSLETTERS}/templates`;
const PAGES = `${baseEndpoint}/pages`;
const PAGES_DETAIL = `${PAGES}/{id}`;
const PAGES_IMAGES = `${PAGES_DETAIL}/images`;
const PAGES_IMAGE_DETAIL = `${PAGES_IMAGES}/{imageIndex}`;
const NAVIGATION = `${baseEndpoint}/navigation`;
const CONFIGURATIONS = `${baseEndpoint}/configurations`;
const CONFIGURATIONS_DETAIL = `${CONFIGURATIONS}/{configurationId}`;
const VIDEOS_IMPORT = `${VIDEOS}/ImportVideo`;
const VIDEOS_TRANSLATE = `${VIDEOS}/translate`;
const VIDEOS_TAG_SUGGESTIONS = `${VIDEOS}/tag-suggestions`;
const IMAGE_UPLOAD = `${baseEndpoint}/ImageUpload/upload`;
const IMAGE_UPLOAD_MULTIPLE = `${baseEndpoint}/ImageUpload/upload-multiple`;

// Shop endpoints
const SHOP_PRODUCTS = `${baseEndpoint}/shop/products`;
const SHOP_PRODUCTS_DETAIL = `${SHOP_PRODUCTS}/{productId}`;
const SHOP_PRODUCT_CATEGORIES = `${baseEndpoint}/shop/categories`;
const SHOP_AUTH_LOGIN = `${baseEndpoint}/shop/auth/login`;
const SHOP_AUTH_VERIFY = `${baseEndpoint}/shop/auth/verify`;
const SHOP_CART = `${baseEndpoint}/shop/cart`;
const SHOP_CART_ITEMS = `${SHOP_CART}/{customerId}/items`;
const SHOP_CART_ITEM_DETAIL = `${SHOP_CART_ITEMS}/{productId}`;
const SHOP_CART_CHECKOUT = `${SHOP_CART}/{customerId}/checkout`;
const SHOP_ORDERS = `${baseEndpoint}/shop/orders`;
const SHOP_LEGAL = `${baseEndpoint}/shop/legal/{type}`;

// API Keys endpoints
const APIKEYS = `${baseEndpoint}/apikeys`;
const APIKEYS_DETAIL = `${APIKEYS}/{id}`;
const APIKEYS_TOGGLE = `${APIKEYS}/{id}/toggle`;
const APIKEYS_REGENERATE = `${APIKEYS}/{id}/regenerate`;

// BackOffice user profile endpoints
const USERS = `${baseEndpoint}/user`;
const USER_DETAIL = `${USERS}/{id}`;
const USER_STATUS = `${USER_DETAIL}/status`;
const USER_PASSWORD_RESET = `${USER_DETAIL}/password/reset`;
const USER_PASSWORD_SET = `${USER_DETAIL}/password/set`;
const USER_ME = `${baseEndpoint}/user/me`;
const USER_ME_PASSWORD = `${USER_ME}/password`;
const USER_LOGS = `${USER_DETAIL}/logs`;
const USER_ACTIVITY_LOGS = `${USER_DETAIL}/activity-logs`;

// RBAC endpoints
const RBAC = `${baseEndpoint}/rbac`;
const RBAC_USERS = `${RBAC}/users`;
const RBAC_USER_DETAIL = `${RBAC_USERS}/{id}`;
const RBAC_USER_PERMISSIONS = `${RBAC}/users/{id}/permissions`;
const RBAC_USER_GROUPS = `${RBAC}/users/{id}/groups`;
const RBAC_USER_GROUP = `${RBAC}/users/{id}/groups/{groupId}`;
const RBAC_USER_CHANNELS = `${RBAC}/users/{id}/channels`;
const RBAC_GROUPS = `${RBAC}/groups`;
const RBAC_GROUPS_DETAIL = `${RBAC_GROUPS}/{id}`;
const RBAC_GROUP_PERMISSIONS = `${RBAC_GROUPS}/{id}/permissions`;
const SHORTLINKS_LOGS = `${SHORTLINKS_DETAIL}/logs`;
const SHORTLINKS_CLICKS = `${SHORTLINKS_DETAIL}/clicks`;
const SHORTLINKS_ANALYTICS = `${SHORTLINKS_DETAIL}/analytics`;
const DASHBOARD_SUMMARY = `${baseEndpoint}/dashboard/summary`;
const DASHBOARD_QUICK_ACTIONS = `${baseEndpoint}/v1/dashboard/quick-actions`;
const DASHBOARD_VIDEO_PUBLICATIONS = `${baseEndpoint}/dashboard/video-publications`;
const ASK_CAMPAIGN = `${baseEndpoint}/ask/{channelName}/{campaignSlug}`;
const ASK_SUBMISSIONS = `${ASK_CAMPAIGN}/submissions`;
const ASK_ADMIN = `${baseEndpoint}/ask`;
const ASK_ADMIN_DETAIL = `${ASK_ADMIN}/{id}`;
const ASK_ADMIN_SUBMISSIONS = `${ASK_ADMIN_DETAIL}/submissions`;
const ASK_ADMIN_MODERATE = `${ASK_ADMIN}/submissions/{id}/moderate`;
const ASK_ADMIN_RESPONSE = `${ASK_ADMIN}/submissions/{id}/response`;
const ASK_ADMIN_ANALYTICS = `${ASK_ADMIN_DETAIL}/analytics`;
const ASK_ADMIN_SHARE = `${ASK_ADMIN_DETAIL}/share`;
const ASK_ADMIN_PUBLISH_TELEGRAM = `${ASK_ADMIN_DETAIL}/publish-telegram`;
const ASK_ADMIN_EXPORT = `${ASK_ADMIN_DETAIL}/export`;
const ASK_REACTIONS = `${ASK_SUBMISSIONS}/{submissionId}/reactions`;
const FAQ = `${baseEndpoint}/faq`;
const FAQ_CATEGORIES = `${FAQ}/categories`;
const FAQ_VOTE = `${FAQ}/{faqId}/answers/{channelName}/vote`;
// Web Push administration
const PUSH_AUDIENCES = `${baseEndpoint}/pushaudiences`;
const PUSH_AUDIENCE_DETAIL = `${PUSH_AUDIENCES}/{id}`;
const PUSH_CAMPAIGN_TARGETS = `${baseEndpoint}/pushcampaigns/targets`;
const PUSH_CAMPAIGNS_PLATFORM = `${baseEndpoint}/pushcampaigns/platform`;
const PUSH_CAMPAIGNS_CHANNEL = `${baseEndpoint}/pushcampaigns/channel`;
const PUSH_TEMPLATES = `${baseEndpoint}/pushnotificationtemplates`;
const PUSH_TEMPLATE_DETAIL = `${PUSH_TEMPLATES}/{id}`;
const PUSH_BACKOFFICE_SUBSCRIPTIONS = `${baseEndpoint}/push/subscriptions`;
const PUSH_BACKOFFICE_SUBSCRIBE = `${PUSH_BACKOFFICE_SUBSCRIPTIONS}/register`;
const PUSH_BACKOFFICE_STATUS = `${PUSH_BACKOFFICE_SUBSCRIPTIONS}/status`;
const PUSH_BACKOFFICE_REVOKE = `${PUSH_BACKOFFICE_SUBSCRIPTIONS}/revoke`;

const FAQ_ADMIN = `${baseEndpoint}/faq`;
const FAQ_ADMIN_DETAIL = `${FAQ_ADMIN}/{id}`;
const FAQ_ADMIN_CATEGORIES = `${FAQ_ADMIN}/categories`;
const FAQ_ADMIN_CATEGORY = `${FAQ_ADMIN_CATEGORIES}/{id}`;
const FAQ_ADMIN_ANSWERS = `${FAQ_ADMIN_DETAIL}/answers`;
const FAQ_ADMIN_ANSWER = `${FAQ_ADMIN}/answers/{answerId}`;
const FAQ_ADMIN_CANDIDATES = `${FAQ_ADMIN}/candidates`;
const FAQ_ADMIN_GENERATE_CANDIDATES = `${FAQ_ADMIN_CANDIDATES}/generate`;
const FAQ_ADMIN_REVIEW_CANDIDATE = `${FAQ_ADMIN_CANDIDATES}/{id}/review`;
const SCRIPT_STUDIO = `${baseEndpoint}/script-studio`;
const SCRIPT_STUDIO_GENERATE = `${SCRIPT_STUDIO}/generate`;
const SCRIPT_STUDIO_GLOBAL_PROMPT = `${SCRIPT_STUDIO}/global-prompt`;
const PARTNERS = `${baseEndpoint}/Partners`;
const PARTNERS_DETAIL = `${PARTNERS}/{id}`;
const CAMPAIGNS = `${baseEndpoint}/Campaigns`;
const CAMPAIGNS_DETAIL = `${CAMPAIGNS}/{id}`;
const CAMPAIGNS_TIMELINE = `${CAMPAIGNS_DETAIL}/timeline`;
const CAMPAIGNS_TIMELINE_DETAIL = `${CAMPAIGNS_TIMELINE}/{entryId}`;

export default {
  DASHBOARD_QUICK_ACTIONS,
  VIDEOS,
  VIDEOS_DETAIL,
  VIDEOS_VIDEO_REFS,
  VIDEOS_IMAGES,
  VIDEOS_IMAGE_DETAIL,
  CATEGORIES,
  CATEGORIES_DETAIL,
  QUERYLINKS,
  QUERYLINKS_DETAIL,
  SHORTLINKS,
  SHORTLINKS_DETAIL,
  SHORTLINKS_SHARE,
  QUICKLINKS,
  QUICKLINKS_DETAIL,
  PRODUCTS,
  PRODUCTS_DETAIL,
  PRODUCTS_BULK,
  PRODUCTS_CATEGORIES_BULK,
  PRODUCTCATEGORIES,
  PRODUCTCATEGORIES_DETAIL,
  SPONSORS,
  SPONSORS_DETAIL,
  COMPILATIONS,
  COMPILATIONS_DETAIL,
  COMPILATIONS_BY_URL,
  CUSTOMFORMS,
  CUSTOMFORMS_DETAIL,
  CUSTOMFORMS_ACTIVE,
  CUSTOMFORMS_BY_URL,
  CUSTOMFORMS_RESPONSES,
  SURVEYS_ACTIVE,
  SURVEYS_BY_URL,
  SURVEYS,
  SURVEYS_DETAIL,
  CALENDAREVENTS,
  CALENDAREVENTS_DETAIL,
  CALENDAREVENTS_ID,
  BLOG_POSTS,
  BLOG_POST_DETAIL,
  BLOG_POST_SHORT_LINK,
  BLOG,
  BLOG_DETAIL,
  PUBLIC_ACCOUNTS,
  PUBLIC_ACCOUNT_DETAIL,
  PUBLIC_ACCOUNT_DISABLE,
  FEEDBACK,
  EMAIL_HISTORY,
  EMAIL_HISTORY_DETAIL,
  EMAIL_HISTORY_TEST,
  FEEDBACK_DETAIL,
  FEEDBACK_STATUS,
  PUBLIC_ACCOUNT_INTERACTIONS,
  PUBLIC_ACCOUNT_PORTAL_ACCESS,
  BLOG_INTERACTION_COMMENTS,
  BLOG_INTERACTION_ARTICLES,
  CHANNELS,
  CHANNELS_ACCESSIBLE,
  CHANNELS_DETAIL,
  CHANNEL_LOGO,
  CHANNEL_TERMINOLOGY,
  CHANNEL_NEWS,
  CHANNEL_NEWS_DETAIL,
  CHANNEL_NEWS_STATUS,
  CHANNEL_NEWS_IMAGES,
  CHANNEL_NEWS_IMAGE_DETAIL,
  EDITORIAL_PRODUCTION_CARDS,
  EDITORIAL_PRODUCTION_CARD_DETAIL,
  EDITORIAL_PRODUCTION_CARD_FROM_PLAN,
  GALLERIES,
  GALLERIES_DETAIL,
  GALLERY_IMAGES,
  GALLERY_IMAGE_DETAIL,
  PUSH_AUDIENCES,
  PUSH_AUDIENCE_DETAIL,
  PUSH_CAMPAIGN_TARGETS,
  PUSH_CAMPAIGNS_PLATFORM,
  PUSH_CAMPAIGNS_CHANNEL,
  PUSH_TEMPLATES,
  PUSH_TEMPLATE_DETAIL,
  PUSH_BACKOFFICE_SUBSCRIBE,
  PUSH_BACKOFFICE_STATUS,
  PUSH_BACKOFFICE_REVOKE,
  NEWSLETTERS,
  NEWSLETTERS_DETAIL,
  NEWSLETTERS_STATE,
  NEWSLETTERS_SEND,
  NEWSLETTERS_SCHEDULE,
  NEWSLETTERS_PREVIEW,
  NEWSLETTERS_SUBSCRIBERS,
  NEWSLETTERS_STATS,
  NEWSLETTER_TEMPLATES,
  PAGES,
  PAGES_DETAIL,
  PAGES_IMAGES,
  PAGES_IMAGE_DETAIL,
  NAVIGATION,
  CONFIGURATIONS,
  CONFIGURATIONS_DETAIL,
  VIDEOS_IMPORT,
  VIDEOS_TRANSLATE,
  VIDEOS_TAG_SUGGESTIONS,
  IMAGE_UPLOAD,
  IMAGE_UPLOAD_MULTIPLE,
  PARTNERS,
  PARTNERS_DETAIL,
  CAMPAIGNS,
  CAMPAIGNS_DETAIL,
  CAMPAIGNS_TIMELINE,
  CAMPAIGNS_TIMELINE_DETAIL,
  SHOP_PRODUCTS,
  SHOP_PRODUCTS_DETAIL,
  SHOP_PRODUCT_CATEGORIES,
  SHOP_AUTH_LOGIN,
  SHOP_AUTH_VERIFY,
  SHOP_CART,
  SHOP_CART_ITEMS,
  SHOP_CART_ITEM_DETAIL,
  SHOP_CART_CHECKOUT,
  SHOP_ORDERS,
  SHOP_LEGAL,
  APIKEYS,
  APIKEYS_DETAIL,
  APIKEYS_TOGGLE,
  APIKEYS_REGENERATE,
  USERS,
  USER_DETAIL,
  USER_STATUS,
  USER_PASSWORD_RESET,
  USER_PASSWORD_SET,
  USER_ME,
  USER_ME_PASSWORD,
  USER_LOGS,
  USER_ACTIVITY_LOGS,
  RBAC,
  RBAC_USERS,
  RBAC_USER_DETAIL,
  RBAC_USER_PERMISSIONS,
  RBAC_USER_GROUPS,
  RBAC_USER_GROUP,
  RBAC_USER_CHANNELS,
  RBAC_GROUPS,
  RBAC_GROUPS_DETAIL,
  RBAC_GROUP_PERMISSIONS,
  SHORTLINKS_LOGS,
  SHORTLINKS_CLICKS,
  SHORTLINKS_ANALYTICS,
  DASHBOARD_SUMMARY,
  DASHBOARD_VIDEO_PUBLICATIONS,
  ASK_CAMPAIGN,
  ASK_SUBMISSIONS,
  ASK_ADMIN,
  ASK_ADMIN_DETAIL,
  ASK_ADMIN_SUBMISSIONS,
  ASK_ADMIN_MODERATE,
  ASK_ADMIN_RESPONSE,
  ASK_ADMIN_ANALYTICS,
  ASK_ADMIN_SHARE,
  ASK_ADMIN_PUBLISH_TELEGRAM,
  ASK_ADMIN_EXPORT,
  ASK_REACTIONS,
  FAQ,
  FAQ_CATEGORIES,
  FAQ_VOTE,
  FAQ_ADMIN,
  FAQ_ADMIN_DETAIL,
  FAQ_ADMIN_CATEGORIES,
  FAQ_ADMIN_CATEGORY,
  FAQ_ADMIN_ANSWERS,
  FAQ_ADMIN_ANSWER,
  FAQ_ADMIN_CANDIDATES,
  FAQ_ADMIN_GENERATE_CANDIDATES,
  FAQ_ADMIN_REVIEW_CANDIDATE,
  SCRIPT_STUDIO,
  SCRIPT_STUDIO_GENERATE,
  SCRIPT_STUDIO_GLOBAL_PROMPT,
};

export function ComposeUrl(
  inputString: string,
  replacements: Record<string, string>,
  queryStringObj: Record<string, string> | undefined = undefined,
): string {
  if (!inputString) {
    console.error("Parameter inputString not provided in ComposeUrl function");
    return "";
  }
  // Regular expression pattern to match placeholders
  const pattern = /\{(.*?)\}/g;

  // Function to replace placeholders using a callback function
  function replacePlaceholder(match: string, placeholder: string): string {
    return replacements[placeholder] || match;
  }
  let resultUrl = inputString.replace(pattern, replacePlaceholder);
  if (queryStringObj) {
    resultUrl = `${resultUrl}?${new URLSearchParams(queryStringObj).toString()}`;
  }
  // Use replace with the pattern and callback function to replace placeholders
  return resultUrl;
}
