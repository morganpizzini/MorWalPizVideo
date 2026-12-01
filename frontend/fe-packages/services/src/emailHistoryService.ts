import type {
  EmailHistoryDetail,
  EmailHistoryPage,
  SendTestEmailRequest,
} from "@morwalpizvideo/models";
import { adminApiService, requireSuccessfulResponse } from "./apiTransport";
import endpoints, { ComposeUrl } from "./endpoints";

export function getEmailHistoryPage(query: URLSearchParams): Promise<EmailHistoryPage> {
  return adminApiService.get(`${endpoints.EMAIL_HISTORY}?${query.toString()}`)
    .then(requireSuccessfulResponse) as Promise<EmailHistoryPage>;
}

export function getEmailHistory(id: string): Promise<EmailHistoryDetail> {
  return adminApiService.get(ComposeUrl(endpoints.EMAIL_HISTORY_DETAIL, { emailId: encodeURIComponent(id) }))
    .then(requireSuccessfulResponse) as Promise<EmailHistoryDetail>;
}

export function sendTestEmail(request: SendTestEmailRequest): Promise<void> {
  return adminApiService.post(endpoints.EMAIL_HISTORY_TEST, request)
    .then(requireSuccessfulResponse) as Promise<void>;
}
