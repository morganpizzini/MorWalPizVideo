import { beforeEach, describe, expect, it, vi } from "vitest";

const mocks = vi.hoisted(() => ({
  accountGet: vi.fn(),
  accountPost: vi.fn(),
  accountPut: vi.fn(),
  adminGet: vi.fn(),
  adminPost: vi.fn(),
  adminPut: vi.fn(),
  publicGet: vi.fn(),
  requireSuccessfulResponse: vi.fn((response: unknown) => response),
}));

vi.mock("./apiTransport", () => ({
  accountApiService: {
    get: mocks.accountGet,
    post: mocks.accountPost,
    put: mocks.accountPut,
  },
  adminApiService: {
    get: mocks.adminGet,
    post: mocks.adminPost,
    put: mocks.adminPut,
  },
  publicApiService: { get: mocks.publicGet },
  requireSuccessfulResponse: mocks.requireSuccessfulResponse,
}));

import {
  createReservationRequest,
  createManualReservationRequest,
  getAdminReservationEvents,
  getReservationCalendarEventIds,
  getMyReservationHistory,
  getPublicReservationEvent,
  getPublicReservationEventBySlug,
  getPublicReservationEvents,
  revokeMyReservation,
  saveReservationEventConfiguration,
} from "./reservationService";

describe("reservation API transports", () => {
  beforeEach(() => vi.clearAllMocks());

  it("uses the anonymous public transport with no-store discovery and detail reads", async () => {
    await getPublicReservationEvents({ cursor: "next/page", pageSize: 8 });
    await getPublicReservationEvent("event/id");
    await getPublicReservationEventBySlug("giornata al campo");

    expect(mocks.publicGet).toHaveBeenNthCalledWith(
      1,
      "api/v1/reservation-events?cursor=next%2Fpage&pageSize=8",
      undefined,
      "",
      false,
      "no-store",
    );
    expect(mocks.publicGet).toHaveBeenNthCalledWith(
      2,
      "api/v1/reservation-events/event%2Fid",
      undefined,
      "",
      false,
      "no-store",
    );
    expect(mocks.publicGet).toHaveBeenNthCalledWith(
      3,
      "api/v1/reservation-events/by-slug/giornata%20al%20campo",
      undefined,
      "",
      false,
      "no-store",
    );
    expect(mocks.accountGet).not.toHaveBeenCalled();
    expect(mocks.adminGet).not.toHaveBeenCalled();
  });

  it("keeps account history and submissions on the account transport", async () => {
    const submission = {
      slotId: "slot-1",
      formVersion: 1,
      answers: [],
      idempotencyKey: "client-key",
    };

    await getMyReservationHistory({ pageSize: 10 });
    await createReservationRequest("event-1", submission);
    await revokeMyReservation("request/id", 7);

    expect(mocks.accountGet).toHaveBeenCalledWith(
      "api/v1/profile/reservations?pageSize=10",
      undefined,
      "",
      false,
      "no-store",
    );
    expect(mocks.accountPost).toHaveBeenCalledWith(
      "api/v1/reservation-events/event-1/requests",
      submission,
    );
    expect(mocks.accountPost).toHaveBeenCalledWith(
      "api/v1/profile/reservations/request%2Fid/revoke",
      { revision: 7 },
    );
    expect(mocks.publicGet).not.toHaveBeenCalled();
  });

  it("keeps channel-scoped administration on the admin transport", async () => {
    const config = {
      revision: 3,
      slug: "community-day",
      timeZone: "Europe/Rome",
      maxActiveRequestsPerAccount: 1,
      formTitle: "Attendance",
      formDescription: "",
      questions: [],
      slots: [],
    };

    await getAdminReservationEvents();
    await getReservationCalendarEventIds(["calendar-1", "calendar 2"]);
    await saveReservationEventConfiguration("event-1", config);
    await createManualReservationRequest("event-1", {
      slotId: "slot-1",
      formVersion: 2,
      answers: [],
      idempotencyKey: "admin-request-key-001",
    });

    expect(mocks.adminGet).toHaveBeenCalledWith(
      "api/v1/reservation-events",
      undefined,
      "",
      false,
      "no-store",
    );
    expect(mocks.adminGet).toHaveBeenCalledWith(
      "api/v1/reservation-events/calendar-event-ids?ids=calendar-1&ids=calendar+2",
      undefined,
      "",
      false,
      "no-store",
    );
    expect(mocks.adminPut).toHaveBeenCalledWith(
      "api/v1/reservation-events/event-1/configuration",
      config,
    );
    expect(mocks.adminPost).toHaveBeenCalledWith(
      "api/v1/reservation-events/event-1/manual-requests",
      {
        slotId: "slot-1",
        formVersion: 2,
        answers: [],
        idempotencyKey: "admin-request-key-001",
      },
    );
    expect(mocks.accountGet).not.toHaveBeenCalled();
  });
});
