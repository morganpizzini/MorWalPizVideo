export interface SendTestEmailRequest {
  recipient: string;
  subject: string;
  content: string;
}

export interface EmailHistorySummary {
  id: string;
  recipient: string;
  subject: string;
  purpose: string;
  sourceHost: string;
  status: string;
  attemptedAtUtc: string;
  completedAtUtc: string;
}

export interface EmailHistoryPage {
  items: EmailHistorySummary[];
  page: number;
  pageSize: number;
  total: number;
}

export interface EmailHistoryDetail extends EmailHistorySummary {
  sender: string;
  body: string;
  bodyFormat: string;
  expiresAtUtc: string;
  failureCategory: string | null;
  channelId: string | null;
  workflowId: string | null;
  providerMessageId: string | null;
  contentRedacted: boolean;
  contentTruncated: boolean;
}
