import { beforeEach, describe, expect, it, vi } from "vitest";

const mocks = vi.hoisted(() => ({
  accountPost: vi.fn(),
  accountGet: vi.fn(),
  adminGet: vi.fn(),
  adminPatch: vi.fn(),
  adminDelete: vi.fn(),
}));

vi.mock("./apiTransport", async () => {
  const actual = await vi.importActual<typeof import("./apiTransport")>("./apiTransport");
  return {
    ...actual,
    accountApiService: { get: mocks.accountGet, post: mocks.accountPost },
    adminApiService: {
      get: mocks.adminGet,
      patch: mocks.adminPatch,
      Delete: mocks.adminDelete,
    },
  };
});

import {
  acknowledgeMyFeedbackSeen,
  deleteFeedback,
  getFeedback,
  getFeedbackPage,
  getMyFeedbackPage,
  getMyFeedbackUnreadSummary,
  submitFeedback,
  updateFeedbackStatus,
} from "./feedbackService";

describe("feedback transport", () => {
  beforeEach(() => vi.clearAllMocks());

  it("accepts only a complete successful receipt", async () => {
    mocks.accountPost.mockResolvedValue({
      id: "f1",
      receivedAtUtc: "2026-01-01T00:00:00Z",
      authenticated: false,
    });
    await expect(submitFeedback({} as never)).resolves.toMatchObject({ id: "f1" });

    mocks.accountPost.mockResolvedValue({ id: "f1", authenticated: false });
    await expect(submitFeedback({} as never)).rejects.toThrow("receipt was invalid");
  });

  it("loads the signed-in user's no-store feedback and unread summary", async () => {
    mocks.accountGet
      .mockResolvedValueOnce({ items: [], page: 1, pageSize: 10, total: 0 })
      .mockResolvedValueOnce({ unreadCount: 2 });

    await expect(getMyFeedbackPage()).resolves.toMatchObject({ items: [], total: 0 });
    await expect(getMyFeedbackUnreadSummary()).resolves.toEqual({ unreadCount: 2 });
    expect(mocks.accountGet).toHaveBeenNthCalledWith(
      1,
      "api/v1/feedback/mine?page=1&pageSize=10",
      undefined,
      "",
      false,
      "no-store",
    );
    expect(mocks.accountGet).toHaveBeenNthCalledWith(
      2,
      "api/v1/feedback/mine/unread-summary",
      undefined,
      "",
      false,
      "no-store",
    );
  });

  it("sends only the displayed revisions for acknowledgement", async () => {
    const request = { items: [{ id: "feedback-1", displayedRevision: 3 }] };
    mocks.accountPost.mockResolvedValue(undefined);

    await expect(acknowledgeMyFeedbackSeen(request)).resolves.toBeUndefined();
    expect(mocks.accountPost).toHaveBeenCalledWith("api/v1/feedback/mine/seen", request);
  });

  it("rejects unsuccessful account feedback responses", async () => {
    mocks.accountGet.mockResolvedValue({ status: 500, errors: ["failed"] });
    await expect(getMyFeedbackUnreadSummary()).rejects.toThrow("failed");
  });

  it.each([
    ["list", () => getFeedbackPage(), mocks.adminGet],
    ["detail", () => getFeedback("f1"), mocks.adminGet],
    ["status", () => updateFeedbackStatus("f1", { status: "Resolved", expectedRevision: 1 }), mocks.adminPatch],
    ["delete", () => deleteFeedback("f1"), mocks.adminDelete],
  ])("rejects unsuccessful %s responses", async (_name, operation, mock) => {
    mock.mockResolvedValue({ status: 500, errors: ["failed"] });
    await expect(operation()).rejects.toThrow("failed");
  });
});
