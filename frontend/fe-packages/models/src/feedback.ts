export type FeedbackStatus = "New" | "Reviewing" | "Resolved" | "Dismissed";

export interface FeedbackContextRequest {
  application: string;
  pagePath: string;
  componentKey?: string;
  clientRelease?: string;
  userAgent?: string;
  language?: string;
  timezone?: string;
  viewportWidth?: number;
  viewportHeight?: number;
  online?: boolean;
}

export interface SubmitFeedbackRequest {
  requestId: string;
  description: string;
  context: FeedbackContextRequest;
}

export interface FeedbackReceipt {
  id: string;
  receivedAtUtc: string;
  authenticated: boolean;
}

export interface FeedbackTriageSummary {
  state: string;
  category?: string | null;
  confidence?: number | null;
  errorCode?: string | null;
  issueNumber?: number | null;
  issueUrl?: string | null;
}

export interface FeedbackDiagnosticDetails {
  kind: string;
  exceptionType?: string | null;
  errorCode?: number | null;
  httpMethod?: string | null;
  routeTemplate?: string | null;
  traceId?: string | null;
  attemptId?: string | null;
  indexKey?: string | null;
  indexCollection?: string | null;
  indexName?: string | null;
  indexDefinition?: string | null;
  phase?: string | null;
  outcome?: string | null;
}

export interface FeedbackItem {
  id: string;
  requestId: string;
  application: string;
  description: string;
  pagePath: string;
  componentKey?: string;
  clientRelease?: string;
  userAgent?: string;
  language?: string;
  timezone?: string;
  viewportWidth?: number;
  viewportHeight?: number;
  online?: boolean;
  reporterUsername?: string;
  status: FeedbackStatus;
  revision: number;
  createdAtUtc: string;
  updatedAtUtc: string;
  expiresAtUtc: string;
  triage?: FeedbackTriageSummary | null;
  source?: string | null;
  diagnostic?: FeedbackDiagnosticDetails | null;
}

export interface FeedbackPage {
  items: FeedbackItem[];
  page: number;
  pageSize: number;
  total: number;
}

export interface WorkshopFeedbackStatusItem {
  id: string;
  description: string;
  pagePath: string;
  componentKey?: string;
  status: FeedbackStatus;
  revision: number;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface WorkshopFeedbackPage {
  items: WorkshopFeedbackStatusItem[];
  page: number;
  pageSize: number;
  total: number;
}

export interface FeedbackUnreadSummary {
  unreadCount: number;
}

export interface FeedbackSeenRevision {
  id: string;
  displayedRevision: number;
}

export interface AcknowledgeFeedbackSeenRequest {
  items: FeedbackSeenRevision[];
}

export interface UpdateFeedbackStatusRequest {
  status: FeedbackStatus;
  expectedRevision: number;
}
