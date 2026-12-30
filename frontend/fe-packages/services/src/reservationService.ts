import type {
  AdminReservationEvent,
  AdminReservationFormSource,
  ManualReservationSubmission,
  PublicReservationEvent,
  ReservationAnswerUpdate,
  ReservationConfigurationRequest,
  ReservationEventSummary,
  ReservationModerationRequest,
  ReservationPage,
  ReservationRequestSubmission,
  ReservationRequestSummary,
} from "@morwalpizvideo/models";
import frontendEndpoints from "./endpoints-frontend";
import {
  accountApiService,
  adminApiService,
  publicApiService,
  requireSuccessfulResponse,
} from "./apiTransport";

async function request<T>(operation: Promise<unknown>): Promise<T> {
  return requireSuccessfulResponse(await operation) as T;
}

function withQuery(
  endpoint: string,
  options: { cursor?: string; pageSize?: number },
): string {
  const query = new URLSearchParams();
  if (options.cursor) query.set("cursor", options.cursor);
  if (options.pageSize !== undefined)
    query.set("pageSize", String(options.pageSize));
  const suffix = query.toString();
  return suffix ? `${endpoint}?${suffix}` : endpoint;
}

function eventPath(eventId: string): string {
  return frontendEndpoints.RESERVATION_EVENT_DETAIL.replace(
    "{eventId}",
    encodeURIComponent(eventId),
  );
}

function accountRequestPath(requestId: string): string {
  return frontendEndpoints.PROFILE_RESERVATION_ANSWERS.replace(
    "{requestId}",
    encodeURIComponent(requestId),
  );
}

function accountRevokePath(requestId: string): string {
  return frontendEndpoints.PROFILE_RESERVATION_REVOKE.replace(
    "{requestId}",
    encodeURIComponent(requestId),
  );
}

export const getPublicReservationEvents = (
  options: { cursor?: string; pageSize?: number } = {},
): Promise<ReservationPage<PublicReservationEvent>> =>
  request(
    publicApiService.get(
      withQuery(frontendEndpoints.RESERVATION_EVENTS, options),
      undefined,
      "",
      false,
      "no-store",
    ),
  );

export const getPublicReservationEvent = (
  eventId: string,
): Promise<PublicReservationEvent> =>
  request(
    publicApiService.get(
      eventPath(eventId),
      undefined,
      "",
      false,
      "no-store",
    ),
  );

export const getPublicReservationEventBySlug = (
  slug: string,
): Promise<PublicReservationEvent> =>
  request(
    publicApiService.get(
      frontendEndpoints.RESERVATION_EVENT_BY_SLUG.replace(
        "{slug}",
        encodeURIComponent(slug),
      ),
      undefined,
      "",
      false,
      "no-store",
    ),
  );

export const getMyReservationRequests = (
  eventId: string,
): Promise<ReservationRequestSummary[]> =>
  request(
    accountApiService.get(
      frontendEndpoints.RESERVATION_EVENT_MINE.replace(
        "{eventId}",
        encodeURIComponent(eventId),
      ),
      undefined,
      "",
      false,
      "no-store",
    ),
  );

export const createReservationRequest = (
  eventId: string,
  body: ReservationRequestSubmission,
): Promise<ReservationRequestSummary> =>
  request(
    accountApiService.post(
      frontendEndpoints.RESERVATION_EVENT_REQUESTS.replace(
        "{eventId}",
        encodeURIComponent(eventId),
      ),
      body,
    ),
  );

export const getMyReservationHistory = (
  options: { cursor?: string; pageSize?: number } = {},
): Promise<ReservationPage<ReservationRequestSummary>> =>
  request(
    accountApiService.get(
      withQuery(frontendEndpoints.PROFILE_RESERVATIONS, options),
      undefined,
      "",
      false,
      "no-store",
    ),
  );

export const updateMyReservationAnswers = (
  requestId: string,
  body: ReservationAnswerUpdate,
): Promise<ReservationRequestSummary> =>
  request(
    accountApiService.put(accountRequestPath(requestId), body),
  );

export const revokeMyReservation = (
  requestId: string,
  revision: number,
): Promise<ReservationRequestSummary> =>
  request(
    accountApiService.post(accountRevokePath(requestId), { revision }),
  );

export const getAdminReservationEvents = (
  options: { cursor?: string; pageSize?: number } = {},
): Promise<ReservationPage<ReservationEventSummary>> =>
  request(
    adminApiService.get(
      withQuery(frontendEndpoints.RESERVATION_EVENTS, options),
      undefined,
      "",
      false,
      "no-store",
    ),
  );

export const getReservationCalendarEventIds = (
  calendarEventIds: string[],
): Promise<string[]> => {
  const query = new URLSearchParams();
  calendarEventIds.forEach((id) => query.append("ids", id));
  const suffix = query.toString();
  return request(
    adminApiService.get(
      `${frontendEndpoints.RESERVATION_EVENT_CALENDAR_IDS}${suffix ? `?${suffix}` : ""}`,
      undefined,
      "",
      false,
      "no-store",
    ),
  );
};

export const getAdminReservationFormSources = (): Promise<AdminReservationFormSource[]> =>
  request(
    adminApiService.get(
      frontendEndpoints.RESERVATION_EVENT_FORMS,
      undefined,
      "",
      false,
      "no-store",
    ),
  );

export const getAdminReservationEvent = (
  eventId: string,
): Promise<AdminReservationEvent> =>
  request(
    adminApiService.get(
      eventPath(eventId),
      undefined,
      "",
      false,
      "no-store",
    ),
  );

export const saveReservationEventConfiguration = (
  eventId: string,
  body: ReservationConfigurationRequest,
): Promise<AdminReservationEvent> =>
  request(
    adminApiService.put(`${eventPath(eventId)}/configuration`, body),
  );

export const setReservationEventPublished = (
  eventId: string,
  revision: number,
  published: boolean,
  configurationRevision?: number,
): Promise<AdminReservationEvent> =>
  request(
    adminApiService.post(
      `${eventPath(eventId)}/${published ? "publish" : "unpublish"}`,
      { revision, configurationRevision },
    ),
  );

export const moderateReservationRequest = (
  eventId: string,
  requestId: string,
  body: ReservationModerationRequest,
): Promise<AdminReservationEvent> =>
  request(
    adminApiService.post(
      `${eventPath(eventId)}/requests/${encodeURIComponent(requestId)}/status`,
      body,
    ),
  );

export const createManualReservationRequest = (
  eventId: string,
  body: ManualReservationSubmission,
): Promise<AdminReservationEvent> =>
  request(
    adminApiService.post(
      `${eventPath(eventId)}/manual-requests`,
      body,
    ),
  );
