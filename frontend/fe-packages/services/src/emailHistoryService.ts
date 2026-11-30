import type { EmailHistoryDetail, EmailHistoryPage } from "@morwalpizvideo/models";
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
