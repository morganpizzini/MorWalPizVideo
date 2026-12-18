import endpoints, { ComposeUrl } from "./endpoints";
import frontendEndpoints from "./endpoints-frontend";
import type {
  Product,
  CreateProductDTO,
  UpdateProductDTO,
  BulkCreateProductsDTO,
  BulkCategoryAssignmentDTO,
  BulkProductOperationResponse,
} from "@morwalpizvideo/models";
import type {
  VideoProductCategory,
  CreateProductCategoryDTO,
  UpdateProductCategoryDTO,
} from "@morwalpizvideo/models";
import type {
  AnyAnswer,
  CustomForm,
  CustomFormResponse,
  Survey,
} from "@morwalpizvideo/models";
import type {
  QuickLinks,
  CreateQuickLinksDTO,
  UpdateQuickLinksDTO,
} from "@morwalpizvideo/models";
import type { ChannelNewsAdmin } from "@morwalpizvideo/models";
import type {
  ChannelNavigation,
  CreatePageDTO,
  PageAdmin,
  PageImage,
  PublicNavigation,
  SaveNavigationDTO,
  UpdatePageDTO,
} from "@morwalpizvideo/models";
import type {
  AskCampaign,
  AskSubmission,
  AskCampaignRequest,
} from "@morwalpizvideo/models";
import type {
  FaqAdmin,
  FaqAnswerAdmin,
  FaqCandidateAdmin,
  FaqCategoryAdmin,
} from "@morwalpizvideo/models";
import type { ChannelTerminology } from "@morwalpizvideo/models";

const selectedChannelStorageKey = "backoffice.selectedChannelId";

const scopedBackOfficePrefixes = [
  "/api/videos",
  "/api/categories",
  "/api/channels",
  "/api/imageupload",
  "/api/calendarevents",
  "/api/compilations",
  "/api/shortlinks",
  "/api/querylinks",
  "/api/quicklinks",
  "/api/pages",
  "/api/blogposts",
  "/api/blog-interactions",
  "/api/navigation",
  "/api/insights",
  "/api/dashboard",
  "/api/v1/dashboard/quick-actions",
  "/api/apikeys",
  "/api/newsletters",
  "/api/products",
  "/api/productcategories",
  "/api/sponsors",
  "/api/customforms",
  "/api/galleries",
  "/api/v1/reservation-events",
  "/api/partners",
  "/api/campaigns",
  "/api/script-studio",
];

function problemDetailsMessage(payload: unknown): string | null {
  if (typeof payload !== "object" || payload === null) return null;
  const record = payload as Record<string, unknown>;
  return (
    [record.detail, record.title].find(
      (value): value is string =>
        typeof value === "string" && value.trim().length > 0,
    ) ?? null
  );
}

async function readAdminFailure(response: Response) {
  const rawBody = await response.text();
  let payload: unknown;
  if (rawBody.trim()) {
    try {
      payload = JSON.parse(rawBody) as unknown;
    } catch {
      payload = rawBody.trim();
    }
  }

  if (typeof payload === "string") {
    return {
      errors: payload.trim() ? [payload.trim()] : [],
      status: response.status,
      channelContextError: false,
    };
  }

  const record =
    typeof payload === "object" && payload !== null
      ? (payload as Record<string, unknown>)
      : undefined;
  const validationErrors = record?.errors;
  const fieldErrors =
    typeof validationErrors === "object" &&
    validationErrors !== null &&
    !Array.isArray(validationErrors)
      ? (validationErrors as Record<string, unknown>)
      : typeof record?.fieldErrors === "object" &&
          record.fieldErrors !== null &&
          !Array.isArray(record.fieldErrors)
        ? (record.fieldErrors as Record<string, unknown>)
        : undefined;
  const message = problemDetailsMessage(record) ??
    (typeof record?.message === "string" ? record.message : null);
  const errors = Array.isArray(validationErrors)
    ? validationErrors
    : message
      ? [message]
      : !fieldErrors && record
        ? Object.values(record).flatMap((value) =>
            Array.isArray(value) ? value : value === undefined ? [] : [value],
          )
        : [];

  return {
    errors,
    fieldErrors,
    status: response.status,
    code: typeof record?.code === "string" ? record.code : undefined,
    channelContextError:
      record?.code === "channel_context_required" ||
      record?.code === "channel_context_unavailable",
  };
}

export function isScopedBackOfficeRequest(url: string): boolean {
  const normalizedUrl = `/${url.split("?")[0].toLowerCase().replace(/^\/+/, "")}`;
  if (
    normalizedUrl === "/api/channels" ||
    normalizedUrl === "/api/channels/accessible" ||
    normalizedUrl === "/api/features" ||
    normalizedUrl === "/api/script-studio/quota" ||
    normalizedUrl.startsWith("/api/script-studio/quota/")
  ) {
    return false;
  }

  return scopedBackOfficePrefixes.some(
    (prefix) =>
      normalizedUrl === prefix || normalizedUrl.startsWith(`${prefix}/`),
  );
}

export type ChannelBootstrapState =
  | "pending"
  | "ready"
  | "unavailable"
  | "failed";

export type ChannelBootstrapHandle = {
  readonly generation: number;
};

export type ChannelContextErrorCode =
  | "channel_unavailable"
  | "channel_initialization_failed";

export class ChannelContextError extends Error {
  readonly code: ChannelContextErrorCode;
  readonly cause?: unknown;

  constructor(code: ChannelContextErrorCode, cause?: unknown) {
    super(
      code === "channel_unavailable"
        ? "No accessible channel is assigned."
        : "Channel context initialization failed or was aborted.",
    );
    this.name = "ChannelContextError";
    this.code = code;
    this.cause = cause;
  }
}

interface ChannelBootstrapGeneration {
  handle: ChannelBootstrapHandle;
  state: ChannelBootstrapState;
  channelId: string | null;
  readiness: Promise<string>;
  resolve: (channelId: string) => void;
  reject: (error: ChannelContextError) => void;
  accessibleChannelsRequest?: Promise<unknown>;
}

let bootstrapGeneration = 0;
let currentBootstrap: ChannelBootstrapGeneration | null = null;

function settleBootstrap(
  generation: ChannelBootstrapGeneration,
  state: Exclude<ChannelBootstrapState, "pending">,
  channelId: string | null,
  error?: ChannelContextError,
): void {
  if (generation.state !== "pending") return;
  generation.state = state;
  generation.channelId = channelId;
  if (state === "ready" && channelId) {
    generation.resolve(channelId);
  } else {
    generation.reject(
      error ??
        new ChannelContextError(
          state === "unavailable"
            ? "channel_unavailable"
            : "channel_initialization_failed",
        ),
    );
  }
}

export function startChannelBootstrap(): ChannelBootstrapHandle {
  if (currentBootstrap?.state === "pending") {
    settleBootstrap(
      currentBootstrap,
      "failed",
      null,
      new ChannelContextError("channel_initialization_failed"),
    );
  }

  const handle: ChannelBootstrapHandle = { generation: ++bootstrapGeneration };
  let resolveReadiness!: (channelId: string) => void;
  let rejectReadiness!: (error: ChannelContextError) => void;
  const generation: ChannelBootstrapGeneration = {
    handle,
    state: "pending",
    channelId: null,
    readiness: new Promise<string>((resolve, reject) => {
      resolveReadiness = resolve;
      rejectReadiness = reject;
    }),
    resolve: resolveReadiness,
    reject: rejectReadiness,
  };
  generation.readiness.catch(() => undefined);
  currentBootstrap = generation;
  return handle;
}

function isCurrentBootstrap(handle: ChannelBootstrapHandle): boolean {
  return currentBootstrap?.handle.generation === handle.generation;
}

export function resolveChannelBootstrap(
  handle: ChannelBootstrapHandle,
  channelId: string | null,
): void {
  const generation = currentBootstrap;
  if (!generation || !isCurrentBootstrap(handle)) return;
  settleBootstrap(generation, channelId ? "ready" : "unavailable", channelId);
}

export function rejectChannelBootstrap(
  handle: ChannelBootstrapHandle,
  cause?: unknown,
): void {
  const generation = currentBootstrap;
  if (!generation || !isCurrentBootstrap(handle)) return;
  settleBootstrap(
    generation,
    "failed",
    null,
    new ChannelContextError("channel_initialization_failed", cause),
  );
}

export async function awaitChannelReadiness(): Promise<string | null> {
  const generation = currentBootstrap;
  if (!generation) return null;
  if (generation.state === "ready") return generation.channelId;
  if (generation.state === "unavailable") {
    throw new ChannelContextError("channel_unavailable");
  }
  if (generation.state === "failed") {
    throw new ChannelContextError("channel_initialization_failed");
  }
  return generation.readiness;
}

export function coalesceAccessibleChannelsRequest<T>(
  request: () => Promise<T>,
): Promise<T> {
  const generation = currentBootstrap;
  if (!generation) return request();
  if (!generation.accessibleChannelsRequest) {
    generation.accessibleChannelsRequest = request();
  }
  return generation.accessibleChannelsRequest as Promise<T>;
}

export const getChannelTerminology = (): Promise<ChannelTerminology> =>
  get(endpoints.CHANNEL_TERMINOLOGY);
export const saveChannelTerminology = (
  payload: ChannelTerminology,
): Promise<ChannelTerminology> => put(endpoints.CHANNEL_TERMINOLOGY, payload);

function serializeFormAnswers(answers: AnyAnswer[]): AnyAnswer[] {
  return answers.map((answer): AnyAnswer => {
    if (answer._t) return answer;

    switch (answer.answerType) {
      case 0:
        return { ...answer, _t: "OpenAnswer" };
      case 1:
        return { ...answer, _t: "MultipleChoiceAnswer" };
      case 2:
        return { ...answer, _t: "SingleChoiceAnswer" };
      case 3:
        return { ...answer, _t: "BooleanAnswer" };
      case 4:
        return { ...answer, _t: "EmailAnswer" };
      default:
        throw new Error(`Unsupported answer type: ${answer.answerType}`);
    }
  });
}

export const getActiveCustomForms = (): Promise<CustomForm[]> =>
  publicApiService.get(endpoints.CUSTOMFORMS_ACTIVE);

export const getEligibleSurveys = (): Promise<Survey[]> =>
  publicApiService.get(endpoints.SURVEYS_ACTIVE);

export const getSurveyByUrl = (url: string): Promise<Survey> =>
  publicApiService.get(
    ComposeUrl(endpoints.SURVEYS_BY_URL, { url: encodeURIComponent(url) }),
  );

export const getCustomFormByUrl = (url: string): Promise<CustomForm> =>
  publicApiService.get(
    ComposeUrl(endpoints.CUSTOMFORMS_BY_URL, { url: encodeURIComponent(url) }),
  );

export const submitCustomFormResponse = (
  formId: string,
  answers: AnyAnswer[],
  surveyId?: string,
): Promise<CustomFormResponse> =>
  publicApiService
    .post(
      ComposeUrl(endpoints.CUSTOMFORMS_RESPONSES, {
        customFormId: encodeURIComponent(formId),
      }),
      { body: { answers: serializeFormAnswers(answers), surveyId } },
    )
    .then(requireSuccessfulResponse);

export interface ApiErrorResponse {
  code?: string;
  message?: string;
  errors?: unknown[];
  fieldErrors?: Record<string, unknown>;
  status?: number;
}

export class ApiResponseError extends Error {
  readonly status?: number;
  readonly code?: string;
  readonly errors: unknown[];
  readonly fieldErrors?: Record<string, unknown>;

  constructor(response: ApiErrorResponse) {
    const fieldMessages = Object.entries(response.fieldErrors ?? {}).flatMap(
      ([field, messages]) =>
        (Array.isArray(messages) ? messages : [messages]).map(
          (message) => `${field}: ${String(message)}`,
        ),
    );
    const messages =
      fieldMessages.length > 0
        ? fieldMessages
        : (response.errors ?? []).map((error) => String(error));

    super(messages.join("\n") || response.message || "The request failed.");
    this.name = "ApiResponseError";
    this.status = response.status;
    this.code = response.code;
    this.errors = response.errors ?? [];
    this.fieldErrors = response.fieldErrors;
  }
}

export function getApiFieldErrors(error: unknown): Record<string, string[]> {
  if (!(error instanceof ApiResponseError) || !error.fieldErrors) return {};

  return Object.fromEntries(
    Object.entries(error.fieldErrors).map(([field, messages]) => [
      field,
      (Array.isArray(messages) ? messages : [messages]).map(String),
    ]),
  );
}

export function requireSuccessfulResponse<T>(response: T): T {
  const payload = response as T & ApiErrorResponse;
  if (
    payload &&
    ((typeof payload.status === "number" && payload.status >= 400) ||
      (Array.isArray(payload.errors) && payload.errors.length > 0))
  ) {
    throw new ApiResponseError(payload);
  }

  return response;
}

export interface AskPublicCampaign {
  channelName: string;
  title: string;
  description: string;
  slug: string;
  maxSubmissionLength: number;
  allowNamedSubmissions: boolean;
  nameRequired: boolean;
  recaptchaRequired: boolean;
  questions: Array<{
    id: string;
    text: string;
    reactionCount: number;
    response?: { content: string; author: string; createdAt: string } | null;
  }>;
}

export const getAskCampaign = (
  channelName: string,
  campaignSlug: string,
): Promise<AskPublicCampaign> =>
  publicApiService.get(
    ComposeUrl(endpoints.ASK_CAMPAIGN, {
      channelName: encodeURIComponent(channelName),
      campaignSlug: encodeURIComponent(campaignSlug),
    }),
  );

export const submitAsk = (
  channelName: string,
  campaignSlug: string,
  text: string,
  recaptchaToken: string,
  name?: string,
): Promise<{ status: string }> =>
  publicApiService.post(
    ComposeUrl(endpoints.ASK_SUBMISSIONS, {
      channelName: encodeURIComponent(channelName),
      campaignSlug: encodeURIComponent(campaignSlug),
    }),
    { text, recaptchaToken, name },
    "",
    { "Idempotency-Key": crypto.randomUUID() },
  );
export const reactToAskSubmission = (
  channelName: string,
  campaignSlug: string,
  submissionId: string,
): Promise<{ accepted: boolean; count: number }> =>
  publicApiService.post(
    ComposeUrl(endpoints.ASK_REACTIONS, {
      channelName: encodeURIComponent(channelName),
      campaignSlug: encodeURIComponent(campaignSlug),
      submissionId,
    }),
    {},
  );

export interface FaqPublicAnswer {
  channelName: string;
  content: string;
  helpfulVotes: number;
  notHelpfulVotes: number;
}
export interface FaqPublicItem {
  id: string;
  question: string;
  categorySlug: string;
  categoryName: string;
  answers: FaqPublicAnswer[];
}
export const getPublicFaq = (category?: string): Promise<FaqPublicItem[]> =>
  publicApiService.get(
    ComposeUrl(endpoints.FAQ, {}, category ? { category } : undefined),
  );
export const getPublicFaqCategories = (): Promise<
  Array<{ id: string; slug: string; name: string }>
> => publicApiService.get(endpoints.FAQ_CATEGORIES);
export const voteFaqAnswer = (
  faqId: string,
  channelName: string,
  value: 1 | -1,
): Promise<{
  accepted: boolean;
  changed: boolean;
  helpfulVotes: number;
  notHelpfulVotes: number;
}> =>
  publicApiService.post(
    ComposeUrl(endpoints.FAQ_VOTE, {
      faqId,
      channelName: encodeURIComponent(channelName),
    }),
    value,
  );

export const fetchFaqs = (query = ""): Promise<FaqAdmin[]> =>
  get(`${endpoints.FAQ_ADMIN}${query}`);
export const getFaq = (id: string): Promise<FaqAdmin> =>
  get(ComposeUrl(endpoints.FAQ_ADMIN_DETAIL, { id }));
export const createFaq = (payload: Partial<FaqAdmin>): Promise<FaqAdmin> =>
  post(endpoints.FAQ_ADMIN, payload);
export const updateFaq = (
  id: string,
  payload: Partial<FaqAdmin>,
): Promise<FaqAdmin> =>
  put(ComposeUrl(endpoints.FAQ_ADMIN_DETAIL, { id }), payload);
export const fetchFaqCategories = (): Promise<FaqCategoryAdmin[]> =>
  get(endpoints.FAQ_ADMIN_CATEGORIES);
export const saveFaqCategory = (
  id: string | undefined,
  payload: Partial<FaqCategoryAdmin>,
): Promise<FaqCategoryAdmin> =>
  put(ComposeUrl(endpoints.FAQ_ADMIN_CATEGORY, { id: id ?? "" }), payload);
export const fetchFaqAnswers = (faqId: string): Promise<FaqAnswerAdmin[]> =>
  get(ComposeUrl(endpoints.FAQ_ADMIN_ANSWERS, { id: faqId }));
export const createFaqAnswer = (
  faqId: string,
  payload: Partial<FaqAnswerAdmin>,
): Promise<FaqAnswerAdmin> =>
  post(ComposeUrl(endpoints.FAQ_ADMIN_ANSWERS, { id: faqId }), payload);
export const updateFaqAnswer = (
  answerId: string,
  payload: Partial<FaqAnswerAdmin>,
): Promise<FaqAnswerAdmin> =>
  put(ComposeUrl(endpoints.FAQ_ADMIN_ANSWER, { answerId }), payload);
export const fetchFaqCandidates = (
  status?: number,
): Promise<FaqCandidateAdmin[]> =>
  get(
    `${endpoints.FAQ_ADMIN_CANDIDATES}${status === undefined ? "" : `?status=${status}`}`,
  );
export const generateFaqCandidates = (
  campaignIds: string[],
): Promise<unknown> =>
  post(endpoints.FAQ_ADMIN_GENERATE_CANDIDATES, { campaignIds });
export const reviewFaqCandidate = (
  id: string,
  status: number,
): Promise<FaqCandidateAdmin> =>
  post(ComposeUrl(endpoints.FAQ_ADMIN_REVIEW_CANDIDATE, { id }), { status });

export const fetchAskCampaigns = (): Promise<AskCampaign[]> =>
  get(endpoints.ASK_ADMIN);
export const getAskCampaignAdmin = (id: string): Promise<AskCampaign> =>
  get(ComposeUrl(endpoints.ASK_ADMIN_DETAIL, { id }));
export const createAskCampaign = (
  request: AskCampaignRequest,
): Promise<AskCampaign> => post(endpoints.ASK_ADMIN, request);
export const updateAskCampaign = (
  id: string,
  request: AskCampaignRequest,
): Promise<AskCampaign> =>
  put(ComposeUrl(endpoints.ASK_ADMIN_DETAIL, { id }), request);
export const fetchAskSubmissions = (id: string): Promise<AskSubmission[]> =>
  get(ComposeUrl(endpoints.ASK_ADMIN_SUBMISSIONS, { id }));
export const moderateAskSubmission = (
  id: string,
  status: AskSubmission["moderationStatus"],
  note: string,
): Promise<AskSubmission> =>
  post(ComposeUrl(endpoints.ASK_ADMIN_MODERATE, { id }), { status, note });
export const respondToAskSubmission = (
  id: string,
  content: string,
  author: string,
  visibility: number,
): Promise<AskSubmission> =>
  post(ComposeUrl(endpoints.ASK_ADMIN_RESPONSE, { id }), {
    content,
    author,
    visibility,
  });
export const getAskAnalytics = (id: string) =>
  get(ComposeUrl(endpoints.ASK_ADMIN_ANALYTICS, { id }));
export const getAskShare = (id: string) =>
  get(ComposeUrl(endpoints.ASK_ADMIN_SHARE, { id }));
export const publishAskToTelegram = (
  id: string,
): Promise<{ url: string; message: string }> =>
  post(ComposeUrl(endpoints.ASK_ADMIN_PUBLISH_TELEGRAM, { id }), {});
export const exportAskSubmissions = (id: string, includeName = false) =>
  getFile(ComposeUrl(endpoints.ASK_ADMIN_EXPORT, { id }), { includeName });

/**
 * Auth token provider function type
 * Applications can register their own token provider
 */
type AuthTokenProvider = () => string | null;

export interface ApiClientOptions {
  mode: "public" | "admin" | "legacy" | "account";
  baseUrl?: string;
  bootstrapAware?: boolean;
}

export interface ResponseOptions {
  returnFullResponse?: boolean;
}

export function createApiClient({
  mode,
  baseUrl,
  bootstrapAware = false,
}: ApiClientOptions) {
  /**
   * Registered auth token provider
   */
  let authTokenProvider: AuthTokenProvider | null = null;

  /**
   * Request credentials mode type
   * Controls whether credentials (cookies, authorization headers) are included in cross-origin requests
   */
  type CredentialsMode = RequestCredentials;

  /**
   * Global credentials mode setting
   * Defaults to 'include' for backward compatibility with authenticated apps
   */
  let requestCredentialsMode: CredentialsMode = "include";
  let csrfTokenPromise: Promise<string> | null = null;
  let csrfTokenBaseUrl: string | null = null;
  let cookieOnlyMode = mode !== "legacy";
  let selectedChannelId: string | null =
    (mode === "admin" || mode === "legacy") && typeof window !== "undefined"
      ? window.localStorage.getItem(selectedChannelStorageKey)
      : null;

  function getSelectedChannelId(): string | null {
    return selectedChannelId;
  }

  function setSelectedChannelId(channelId: string | null): void {
    selectedChannelId = channelId?.trim() || null;
    if (mode === "legacy" && typeof window !== "undefined") {
      if (selectedChannelId) {
        window.localStorage.setItem(
          selectedChannelStorageKey,
          selectedChannelId,
        );
      } else {
        window.localStorage.removeItem(selectedChannelStorageKey);
      }
    }
  }

  function selectFirstAccessibleChannel(
    channels: readonly { channelId: string }[],
  ): string | null {
    const selected = channels.some(
      (channel) => channel.channelId === selectedChannelId,
    )
      ? selectedChannelId
      : (channels[0]?.channelId ?? null);
    setSelectedChannelId(selected);
    return selected;
  }

  /**
   * Register an authentication token provider
   * This allows applications to inject their own auth logic
   * @param provider Function that returns the current auth token or null
   */
  function setAuthTokenProvider(provider: AuthTokenProvider): void {
    authTokenProvider = provider;
  }

  /**
   * Set the request credentials mode for all API calls
   * This controls whether credentials (cookies, authorization headers) are included in cross-origin requests
   * @param mode The credentials mode: 'include' | 'omit' | 'same-origin'
   *             - 'include': Always send credentials (default for authenticated apps)
   *             - 'omit': Never send credentials (recommended for public/unauthenticated apps)
   *             - 'same-origin': Only send credentials for same-origin requests
   */
  function setRequestCredentialsMode(credentials: CredentialsMode): void {
    requestCredentialsMode = credentials;
  }

  /** Enable cookie-only browser authentication for applications such as BackOffice. */
  function setCookieOnlyMode(enabled: boolean): void {
    cookieOnlyMode = enabled;
  }

  function resetCsrfToken(): void {
    csrfTokenPromise = null;
    csrfTokenBaseUrl = null;
  }

  let unauthorizedHandler: (() => void) | null = null;

  function setUnauthorizedHandler(handler: () => void): void {
    unauthorizedHandler = handler;
  }

  /**
   * Get authentication token from registered provider or localStorage fallback
   * @returns Auth token or null
   */
  function getAuthToken(): string | null {
    if (mode !== "legacy" || cookieOnlyMode) {
      return null;
    }

    // Try registered provider first
    if (authTokenProvider) {
      return authTokenProvider();
    }

    // Fallback to localStorage for backward compatibility
    if (typeof window !== "undefined" && window.localStorage) {
      return localStorage.getItem("authToken");
    }

    return null;
  }

  /**
   * Get the API base URL from runtime environment or build-time environment
   * Priority: window.ENV (Docker runtime) > import.meta.env (Vite build-time) > relative paths
   */
  function getApiBaseUrl(): string {
    if (baseUrl !== undefined) return baseUrl;
    // Check runtime environment (injected by Docker entrypoint)
    if (
      typeof window !== "undefined" &&
      (window as any).ENV?.VITE_API_BASE_URL
    ) {
      return (window as any).ENV.VITE_API_BASE_URL;
    }
    if (typeof window !== "undefined" && (window as any).ENV?.API_BASE_URL) {
      return (window as any).ENV.API_BASE_URL;
    }

    // Check build-time environment (Vite)
    if (import.meta.env?.VITE_API_BASE_URL) {
      return import.meta.env.VITE_API_BASE_URL;
    }

    // Default to relative paths (for Vite dev proxy)
    return "";
  }

  /**
   * Normalize URL path and optionally prepend base URL
   * Handles both '/api/...' and 'api/...' formats safely
   */
  function buildFullUrl(path: string, baseUrl = getApiBaseUrl()): string {
    if (path == null || path == undefined || path.length == 0) {
      throw new Error("Path cannot be null/undefined or empty");
    }

    // Normalize path to have single leading slash
    const normalizedPath = path.startsWith("/") ? path : `/${path}`;

    // If no base URL, return relative path (for Vite proxy)
    if (!baseUrl) {
      return normalizedPath;
    }

    // Remove trailing slash from base URL
    const cleanBase = baseUrl.endsWith("/") ? baseUrl.slice(0, -1) : baseUrl;

    // Combine base URL with path
    return `${cleanBase}${normalizedPath}`;
  }

  async function getCsrfToken(requestBaseUrl: string): Promise<string> {
    if (csrfTokenBaseUrl !== requestBaseUrl) resetCsrfToken();
    if (csrfTokenPromise) return csrfTokenPromise;
    csrfTokenBaseUrl = requestBaseUrl;
    const csrfEndpoint =
      mode === "account"
        ? frontendEndpoints.PUBLIC_ACCOUNT_CSRF
        : "/api/auth/csrf";
    const pendingToken = fetch(buildFullUrl(csrfEndpoint, requestBaseUrl), {
      method: "GET",
      credentials: "include",
      cache: "no-store",
    })
      .then(async (response) => {
        if (!response.ok) {
          throw new Error(`Unable to acquire CSRF token (${response.status})`);
        }

        const payload = (await response.json()) as { token?: string };
        if (!payload.token) {
          throw new Error("CSRF token response was invalid");
        }

        return payload.token;
      })
      .catch((error) => {
        if (csrfTokenPromise === pendingToken) resetCsrfToken();
        throw error;
      });

    csrfTokenPromise = pendingToken;
    return csrfTokenPromise;
  }

  function post(
    url: string,
    obj: any,
    overrideHeaderEnv: string = "",
    extraHeaders?: Record<string, string>,
  ) {
    return call(
      url,
      "POST",
      obj,
      overrideHeaderEnv,
      undefined,
      false,
      false,
      undefined,
      extraHeaders,
    );
  }

  function postFormData(
    url: string,
    formData: FormData,
    overrideHeaderEnv: string = "",
  ) {
    return call(
      url,
      "POST",
      formData,
      overrideHeaderEnv,
      undefined,
      false,
      true,
    );
  }

  function put(
    url: string,
    obj: any,
    overrideHeaderEnv: string = "",
    extraHeaders?: Record<string, string>,
  ) {
    return call(url, "PUT", obj, overrideHeaderEnv, undefined, false, false, undefined, extraHeaders);
  }

  function patch(url: string, obj: any, overrideHeaderEnv: string = "") {
    return call(url, "PATCH", obj, overrideHeaderEnv);
  }

  function get(
    url: string,
    query?: any,
    overrideHeaderEnv: string = "",
    returnFullRresponse: boolean = false,
    cache?: RequestCache,
  ) {
    return call(url, "GET", {}, overrideHeaderEnv, query, false, false, {
      returnFullResponse: returnFullRresponse,
    }, undefined, false, cache);
  }

  function getFile(url: string, query?: any, overrideHeaderEnv: string = "") {
    return call(url, "GET", {}, overrideHeaderEnv, query, true);
  }

  function Delete(url: string, query?: any, overrideHeaderEnv: string = "") {
    return call(url, "DELETE", {}, overrideHeaderEnv, query);
  }

  /**
   * Makes API calls with automatic authentication header injection
   *
   * @param url - The API endpoint URL
   * @param method - HTTP method (GET, POST, PUT, etc.)
   * @param body - Request body
   * @param overrideHeaderEnv - Optional header environment override
   * @param query - Optional query parameters
   * @param downloadFile - If true, returns response as blob
   * @param isFormData - If true, treats body as FormData
   * @param responseOptions - Options for response handling
   * @returns Parsed response data. By default returns response.data if present, otherwise full response.
   *          Set responseOptions.returnFullResponse = true to always get the full response object.
   *
   * @example
   * // Default behavior - returns response.data if present
   * const data = await call('/api/products', 'GET', {});
   *
   * @example
   * // Get full response envelope including metadata
   * const fullResponse = await call('/api/products', 'GET', {}, '', undefined, false, false, { returnFullResponse: true });
   */
  async function call(
    url: string,
    method: string,
    body: any,
    overrideHeaderEnv: string = "",
    query?: any,
    downloadFile = false,
    isFormData = false,
    responseOptions?: ResponseOptions,
    extraHeaders?: Record<string, string>,
    skipAccessibleChannelsCoalescing = false,
    cache?: RequestCache,
    csrfRetry = false,
  ): Promise<any> {
    if (
      !skipAccessibleChannelsCoalescing &&
      bootstrapAware &&
      mode === "admin" &&
      url.split("?")[0].toLowerCase() === "/api/channels/accessible"
    ) {
      return coalesceAccessibleChannelsRequest(() =>
        call(
          url,
          method,
          body,
          overrideHeaderEnv,
          query,
          downloadFile,
          isFormData,
          responseOptions,
          extraHeaders,
          true,
          cache,
        ),
      );
    }
    const requestBaseUrl = getApiBaseUrl();
    const credentials =
      mode === "public"
        ? "omit"
        : mode === "admin" || mode === "account"
          ? "include"
          : requestCredentialsMode;
    const onUnauthorized = unauthorizedHandler;
    const headers = new Headers();
    Object.entries(extraHeaders ?? {}).forEach(([key, value]) =>
      headers.set(key, value),
    );
    if (mode !== "legacy") headers.delete("Authorization");
    if (mode === "public") {
      headers.delete("Cookie");
      headers.delete("Cookie2");
      headers.delete("X-Channel-Id");
      headers.delete("X-CSRF-TOKEN");
    } else if (mode === "account") {
      headers.delete("Cookie");
      headers.delete("Cookie2");
      headers.delete("Authorization");
      headers.delete("X-Channel-Id");
    }

    // Add authorization header if user is authenticated
    const token = getAuthToken();
    if (token && (mode === "admin" || mode === "legacy")) {
      headers.append("Authorization", `Bearer ${token}`);
    }

    if (bootstrapAware && mode === "admin" && isScopedBackOfficeRequest(url)) {
      const readyChannelId = await awaitChannelReadiness();
      const channelId = readyChannelId ?? selectedChannelId;
      if (!channelId) {
        throw new ChannelContextError("channel_unavailable");
      }
      headers.set("X-Channel-Id", channelId);
    } else if (
      (mode === "admin" || mode === "legacy") &&
      isScopedBackOfficeRequest(url) &&
      selectedChannelId
    ) {
      headers.set("X-Channel-Id", selectedChannelId);
    }

    const isUnsafeMethod = !["GET", "HEAD", "OPTIONS", "TRACE"].includes(
      method.toUpperCase(),
    );
    const requestPath =
      `/${url.split("?")[0].replace(/^\/+/, "")}`.toLowerCase();
    const isAnonymousAuthRequest =
      requestPath === "/api/auth/login" ||
      requestPath === "/api/auth/csrf" ||
      requestPath === "/api/v1/accounts" ||
      requestPath === "/api/v1/account/sessions" ||
      requestPath === "/api/v1/account/csrf";
    if (
      credentials === "include" &&
      isUnsafeMethod &&
      !token &&
      !isAnonymousAuthRequest
    ) {
      headers.set("X-CSRF-TOKEN", await getCsrfToken(requestBaseUrl));
    }

    if (query) {
      url += `?${new URLSearchParams(query).toString()}`;
    }

    const options: RequestInit = {
      method: method,
      headers: headers,
    };
    if (cache) options.cache = cache;

    // Determine if we have a request body that needs to be sent
    let hasBody = false;

    if (body) {
      if (isFormData) {
        // For FormData, use it directly
        // Don't set Content-Type - let the browser set it with the boundary
        options.body = body as FormData;
        hasBody = true;
      } else if (Object.keys(body).length > 0) {
        // For regular objects, stringify them and set Content-Type
        options.body = JSON.stringify(body);
        headers.append("Content-Type", "application/json");
        hasBody = true;
      }
    }

    // For methods that typically don't have a body (GET, HEAD), don't set Content-Type
    // This avoids triggering CORS preflight for simple requests
    // Only set Content-Type when we actually have a JSON body to send

    // Include credentials based on configured mode
    options.credentials = credentials;

    return fetch(buildFullUrl(url, requestBaseUrl), options)
      .then(async (response) => {
        if (response.ok) {
          if (downloadFile) {
            return response.blob();
          }
          if (response.status === 204) {
            return Promise.resolve({});
          }
          const parsedResponse = await response.json();

          // If returnFullResponse is true, return the entire response object
          if (
            responseOptions?.returnFullResponse ||
            !Object.prototype.hasOwnProperty.call(parsedResponse, "data")
          )
            return parsedResponse;

          // Default behavior: return data property if it exists, otherwise return full response
          return parsedResponse.data;
        } else {
          // error handling
          if (mode === "account") {
            let parsedResponse: unknown = null;
            try {
              parsedResponse = await response.json();
            } catch {
              // Keep the status when the server returns an empty/non-JSON body.
            }

            const payload =
              typeof parsedResponse === "object" && parsedResponse !== null
                ? (parsedResponse as Record<string, unknown>)
                : {};
            const errors = Array.isArray(payload.errors)
              ? payload.errors
              : [payload.detail ?? payload.title ?? payload.message].filter(
                  (message): message is string => typeof message === "string",
                );
            const fieldErrors =
              payload.errors &&
              typeof payload.errors === "object" &&
              !Array.isArray(payload.errors)
                ? (payload.errors as Record<string, unknown>)
                : undefined;
            const csrfInvalid =
              response.status === 403 && payload.code === "csrf_invalid";
            const hasExplicitCsrfToken = new Headers(extraHeaders).has(
              "X-CSRF-TOKEN",
            );
            if (csrfInvalid && isUnsafeMethod) {
              resetCsrfToken();
              if (!csrfRetry && !hasExplicitCsrfToken) {
                const refreshedCsrfToken = await getCsrfToken(requestBaseUrl);
                return call(
                  url,
                  method,
                  body,
                  overrideHeaderEnv,
                  query,
                  downloadFile,
                  isFormData,
                  responseOptions,
                  extraHeaders
                    ? { ...extraHeaders, "X-CSRF-TOKEN": refreshedCsrfToken }
                    : undefined,
                  skipAccessibleChannelsCoalescing,
                  cache,
                  true,
                );
              }
            }
            const isAccountAuthenticationRequest =
              /^\/?api\/v1\/(?:accounts(?:\/|$)|account\/(?:csrf|session|sessions)$)/i.test(
                url.split("?")[0],
              );
            if (
              onUnauthorized &&
              response.status === 401 &&
              !isAccountAuthenticationRequest
            ) {
              onUnauthorized();
            }

            return {
              errors,
              fieldErrors,
              status: response.status,
            };
          }

          const errorMessages = [];
          switch (response.status) {
            case 400: {
              if (mode === "admin") {
                return readAdminFailure(response);
              }
              const parsedResponse = await response.json();
              const problemMessage = problemDetailsMessage(parsedResponse);
              if (problemMessage) {
                errorMessages.push(problemMessage);
              } else if (typeof parsedResponse === "object") {
                for (const key in parsedResponse) {
                  if (Array.isArray(parsedResponse[key])) {
                    errorMessages.push(...parsedResponse[key]);
                  } else {
                    errorMessages.push(parsedResponse[key]);
                  }
                }
              } else {
                errorMessages.push(parsedResponse);
              }
              return {
                errors: errorMessages,
                fieldErrors:
                  parsedResponse?.errors &&
                  typeof parsedResponse.errors === "object"
                    ? parsedResponse.errors
                    : undefined,
                status: response.status,
                code:
                  typeof parsedResponse?.code === "string"
                    ? parsedResponse.code
                    : undefined,
                channelContextError:
                  parsedResponse?.code === "channel_context_required" ||
                  parsedResponse?.code === "channel_context_unavailable",
              };
            }
            case 401: {
              try {
                if (
                  mode === "admin" &&
                  onUnauthorized &&
                  !url.includes("/auth/")
                ) {
                  onUnauthorized();
                }
                const parsedResponse = await response.json();
                if (
                  mode === "legacy" &&
                  onUnauthorized &&
                  !url.includes("/auth/")
                ) {
                  onUnauthorized();
                }
                return parsedResponse;
              } catch {
                errorMessages.push("Authentication failed");
              }
              break;
            }
            case 429: {
              // Parse JSON response for rate limit errors
              try {
                const parsedResponse = await response.json();
                return {
                  ...parsedResponse,
                  errors:
                    Array.isArray(parsedResponse?.errors) &&
                    parsedResponse.errors.length > 0
                      ? parsedResponse.errors
                      : [
                          parsedResponse?.detail ??
                            parsedResponse?.title ??
                            parsedResponse?.message ??
                            "Too many requests",
                        ],
                  status: response.status,
                };
              } catch {
                return { errors: ["Too many requests"], status: response.status };
              }
            }
            case 404: {
              try {
                const parsedResponse = await response.json();
                if (parsedResponse?.code === "channel_context_unavailable") {
                  return {
                    errors: [
                      parsedResponse.message ??
                        "The selected channel is not accessible",
                    ],
                    status: response.status,
                    channelContextError: true,
                  };
                }
              } catch {}
              errorMessages.push({ api: "Not found" });
              break;
            }
            case 409: {
              const rawResponse = await response.text();
              let code: string | undefined;
              try {
                const parsedResponse = JSON.parse(rawResponse);
                code =
                  typeof parsedResponse?.code === "string"
                    ? parsedResponse.code
                    : undefined;
                const problemMessage = problemDetailsMessage(parsedResponse);
                if (problemMessage) {
                  errorMessages.push(problemMessage);
                } else if (
                  typeof parsedResponse === "object" &&
                  parsedResponse !== null
                ) {
                  for (const key in parsedResponse) {
                    if (key === "code") continue;
                    if (Array.isArray(parsedResponse[key])) {
                      errorMessages.push(...parsedResponse[key]);
                    } else {
                      errorMessages.push(parsedResponse[key]);
                    }
                  }
                } else if (parsedResponse) {
                  errorMessages.push(parsedResponse);
                }
              } catch {
                if (rawResponse.trim()) errorMessages.push(rawResponse.trim());
              }
              return { errors: errorMessages, status: response.status, code };
            }
            case 502: {
              if (mode === "admin") return readAdminFailure(response);
              errorMessages.push("An unexpected error occurred");
              break;
            }
            case 503: {
              const rawResponse = await response.text();
              try {
                const parsedResponse = JSON.parse(rawResponse);
                if (
                  typeof parsedResponse === "object" &&
                  parsedResponse !== null
                ) {
                  for (const key in parsedResponse) {
                    if (Array.isArray(parsedResponse[key])) {
                      errorMessages.push(...parsedResponse[key]);
                    } else if (parsedResponse[key] !== undefined) {
                      errorMessages.push(parsedResponse[key]);
                    }
                  }
                } else if (parsedResponse) {
                  errorMessages.push(parsedResponse);
                }
              } catch {
                if (rawResponse.trim()) errorMessages.push(rawResponse.trim());
              }
              return { errors: errorMessages, status: response.status };
            }
            default:
              errorMessages.push("An unexpected error occurred");
          }
          return { errors: errorMessages, status: response.status };
        }
      })
      .catch((error) => {
        console.log("api error", error);
        throw error;
      });
  }

  return {
    get,
    post,
    put,
    patch,
    Delete,
    postFormData,
    getFile,
    call,
    getSelectedChannelId,
    setSelectedChannelId,
    selectFirstAccessibleChannel,
    setAuthTokenProvider,
    setRequestCredentialsMode,
    setCookieOnlyMode,
    resetCsrfToken,
    setUnauthorizedHandler,
  };
}

export const legacyApiService = createApiClient({ mode: "legacy" });
export const publicApiService = createApiClient({ mode: "public" });
export const adminApiService = createApiClient({
  mode: "admin",
  bootstrapAware: true,
});
export const accountApiService = createApiClient({ mode: "account" });
export const {
  get,
  post,
  put,
  patch,
  Delete,
  postFormData,
  getFile,
  call,
  resetCsrfToken,
  setUnauthorizedHandler,
} = adminApiService;
export const {
  setAuthTokenProvider,
  setRequestCredentialsMode,
  setCookieOnlyMode,
} = legacyApiService;
export const getSelectedChannelId = adminApiService.getSelectedChannelId;
export function setSelectedChannelId(channelId: string | null): void {
  adminApiService.setSelectedChannelId(channelId);
  if (typeof window !== "undefined") {
    if (channelId?.trim())
      window.localStorage.setItem(
        "backoffice.selectedChannelId",
        channelId.trim(),
      );
    else window.localStorage.removeItem("backoffice.selectedChannelId");
  }
}
export function selectFirstAccessibleChannel(
  channels: readonly { channelId: string }[],
): string | null {
  const selected = adminApiService.selectFirstAccessibleChannel(channels);
  setSelectedChannelId(selected);
  return selected;
}
export const publicGet = publicApiService.get;
export const publicPost = publicApiService.post;
export const publicPut = publicApiService.put;
export const publicDelete = publicApiService.Delete;

// ==================== Product API Services ====================

export const fetchProducts = (): Promise<Product[]> => get(endpoints.PRODUCTS);

export const getProduct = (id: string): Promise<Product> =>
  get(ComposeUrl(endpoints.PRODUCTS_DETAIL, { productId: id }));

export const createProduct = (data: CreateProductDTO) =>
  post(endpoints.PRODUCTS, data);

export const updateProduct = (id: string, data: UpdateProductDTO) =>
  put(ComposeUrl(endpoints.PRODUCTS_DETAIL, { productId: id }), data);

export const deleteProduct = (id: string) =>
  Delete(ComposeUrl(endpoints.PRODUCTS_DETAIL, { productId: id }));

export const createProductsBulk = (
  data: BulkCreateProductsDTO,
): Promise<BulkProductOperationResponse> =>
  post(endpoints.PRODUCTS_BULK, data) as Promise<BulkProductOperationResponse>;

export const assignProductCategoriesBulk = (
  data: BulkCategoryAssignmentDTO,
): Promise<BulkProductOperationResponse> =>
  post(
    endpoints.PRODUCTS_CATEGORIES_BULK,
    data,
  ) as Promise<BulkProductOperationResponse>;

// ==================== ProductCategory API Services ====================

export const fetchProductCategories = (): Promise<VideoProductCategory[]> =>
  get(endpoints.PRODUCTCATEGORIES);

export const getProductCategory = (id: string): Promise<VideoProductCategory> =>
  get(
    ComposeUrl(endpoints.PRODUCTCATEGORIES_DETAIL, { productCategoryId: id }),
  );

export const createProductCategory = (data: CreateProductCategoryDTO) =>
  post(endpoints.PRODUCTCATEGORIES, data);

export const updateProductCategory = (
  id: string,
  data: UpdateProductCategoryDTO,
) =>
  put(
    ComposeUrl(endpoints.PRODUCTCATEGORIES_DETAIL, { productCategoryId: id }),
    data,
  );

export const deleteProductCategory = (id: string) =>
  Delete(
    ComposeUrl(endpoints.PRODUCTCATEGORIES_DETAIL, { productCategoryId: id }),
  );

// ==================== QuickLinks API Services ====================

export const fetchQuickLinks = (): Promise<QuickLinks[]> =>
  get(endpoints.QUICKLINKS);

export const getQuickLinks = (id: string): Promise<QuickLinks> =>
  get(ComposeUrl(endpoints.QUICKLINKS_DETAIL, { quickLinksId: id }));

export const createQuickLinks = (data: CreateQuickLinksDTO) =>
  post(endpoints.QUICKLINKS, data);

export const updateQuickLinks = (id: string, data: UpdateQuickLinksDTO) =>
  put(ComposeUrl(endpoints.QUICKLINKS_DETAIL, { quickLinksId: id }), data);

export const deleteQuickLinks = (id: string) =>
  Delete(ComposeUrl(endpoints.QUICKLINKS_DETAIL, { quickLinksId: id }));

export const fetchChannelNews = (): Promise<ChannelNewsAdmin[]> =>
  get(endpoints.CHANNEL_NEWS) as Promise<ChannelNewsAdmin[]>;

export const getChannelNews = (id: string): Promise<ChannelNewsAdmin> =>
  get(
    ComposeUrl(endpoints.CHANNEL_NEWS_DETAIL, { id }),
  ) as Promise<ChannelNewsAdmin>;

export const createChannelNews = (payload: Record<string, unknown>) =>
  post(endpoints.CHANNEL_NEWS, payload);

export const updateChannelNews = (
  id: string,
  payload: Record<string, unknown>,
) => put(ComposeUrl(endpoints.CHANNEL_NEWS_DETAIL, { id }), payload);

export const deleteChannelNews = (id: string) =>
  Delete(ComposeUrl(endpoints.CHANNEL_NEWS_DETAIL, { id }));

export const updateChannelNewsStatus = (
  id: string,
  status: ChannelNewsAdmin["status"],
  publicationTimeUtc?: string,
) =>
  post(ComposeUrl(endpoints.CHANNEL_NEWS_STATUS, { id }), {
    status,
    publicationTimeUtc,
  });

export const uploadChannelNewsImages = (id: string, files: readonly File[]) => {
  const formData = new FormData();
  files.forEach((file) => formData.append("files", file));
  return postFormData(
    ComposeUrl(endpoints.CHANNEL_NEWS_IMAGES, { id }),
    formData,
  ) as Promise<ChannelNewsAdmin>;
};

export const deleteChannelNewsImage = (id: string, imageIndex: number) =>
  Delete(
    ComposeUrl(endpoints.CHANNEL_NEWS_IMAGE_DETAIL, {
      id,
      imageIndex: String(imageIndex),
    }),
  ) as Promise<ChannelNewsAdmin>;

// ==================== Pages and Navigation API Services ====================

type PageImageResponse = PageImage[];

export const fetchPages = (): Promise<PageAdmin[]> => get(endpoints.PAGES);

export const getPage = (id: string): Promise<PageAdmin> =>
  get(ComposeUrl(endpoints.PAGES_DETAIL, { id }));

export const createPage = (payload: CreatePageDTO) =>
  post(endpoints.PAGES, payload);

export const updatePage = (id: string, payload: UpdatePageDTO) =>
  put(ComposeUrl(endpoints.PAGES_DETAIL, { id }), payload);

export const deletePage = (id: string) =>
  Delete(ComposeUrl(endpoints.PAGES_DETAIL, { id }));

export const uploadPageImages = (id: string, files: readonly File[]) => {
  const formData = new FormData();
  files.forEach((file) => formData.append("files", file));
  return postFormData(
    ComposeUrl(endpoints.PAGES_IMAGES, { id }),
    formData,
  ) as Promise<PageImageResponse>;
};

export const deletePageImage = (id: string, imageIndex: number) =>
  Delete(
    ComposeUrl(endpoints.PAGES_IMAGE_DETAIL, {
      id,
      imageIndex: String(imageIndex),
    }),
  ) as Promise<PageImageResponse>;

export const getNavigation = (): Promise<ChannelNavigation | null> =>
  get(endpoints.NAVIGATION);

export const saveNavigation = (payload: SaveNavigationDTO) =>
  put(endpoints.NAVIGATION, payload) as Promise<ChannelNavigation>;

export const getPublicNavigation = (): Promise<PublicNavigation | null> =>
  publicApiService.get(endpoints.NAVIGATION);

// ==================== Sponsor API Services ====================

export const subscribeNewsletter = (payload: {
  channelId: string;
  email: string;
  language: string;
  recaptchaToken: string;
}) => publicApiService.post(frontendEndpoints.NEWSLETTER_SUBSCRIBE, payload);

export const confirmNewsletter = (payload: {
  channelId: string;
  token: string;
}) => publicApiService.post(frontendEndpoints.NEWSLETTER_CONFIRM, payload);

export const unsubscribeNewsletter = (payload: {
  channelId: string;
  token: string;
}) => publicApiService.post(frontendEndpoints.NEWSLETTER_UNSUBSCRIBE, payload);

export const fetchNewsletters = () => get(endpoints.NEWSLETTERS);
export const getNewsletter = (id: string) =>
  get(ComposeUrl(endpoints.NEWSLETTERS_DETAIL, { id }));
export const createNewsletter = (request: unknown) =>
  post(endpoints.NEWSLETTERS, request);
export const updateNewsletter = (id: string, request: unknown) =>
  put(ComposeUrl(endpoints.NEWSLETTERS_DETAIL, { id }), request);
export const changeNewsletterState = (id: string, state: string) =>
  post(ComposeUrl(endpoints.NEWSLETTERS_STATE, { id }), { state });
export const sendNewsletter = (id: string) =>
  post(ComposeUrl(endpoints.NEWSLETTERS_SEND, { id }), {});
export const scheduleNewsletter = (id: string, scheduledAtUtc: string) =>
  post(ComposeUrl(endpoints.NEWSLETTERS_SCHEDULE, { id }), { scheduledAtUtc });
export const previewNewsletter = (id: string) =>
  get(ComposeUrl(endpoints.NEWSLETTERS_PREVIEW, { id }));
export const fetchNewsletterSubscribers = (id: string) =>
  get(ComposeUrl(endpoints.NEWSLETTERS_SUBSCRIBERS, { id }));
export const fetchNewsletterStats = (id: string) =>
  get(ComposeUrl(endpoints.NEWSLETTERS_STATS, { id }));
export const fetchNewsletterTemplates = () =>
  get(endpoints.NEWSLETTER_TEMPLATES);
export const createNewsletterTemplate = (request: unknown) =>
  post(endpoints.NEWSLETTER_TEMPLATES, request);

// Default export for convenience
const apiService = {
  // Core HTTP methods
  get,
  post,
  put,
  patch,
  Delete,
  postFormData,
  getFile,
  call,

  // Product services
  fetchProducts,
  getProduct,
  createProduct,
  updateProduct,
  deleteProduct,

  // ProductCategory services
  fetchProductCategories,
  getProductCategory,
  createProductCategory,
  updateProductCategory,
  deleteProductCategory,

  // QuickLinks services
  fetchQuickLinks,
  getQuickLinks,
  createQuickLinks,
  updateQuickLinks,
  deleteQuickLinks,
};

export default apiService;
