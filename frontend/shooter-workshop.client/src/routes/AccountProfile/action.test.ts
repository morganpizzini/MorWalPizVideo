import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

const service = vi.hoisted(() => ({
  ApiResponseError: class extends Error {
    status = 409;
  },
  acknowledgeMyFeedbackSeen: vi.fn(),
  getPublicAccountMailErrorMessage: vi.fn(() => "Account mail is unavailable."),
  requestPublicAccountDeletion: vi.fn(),
}));

vi.mock("@morwalpizvideo/services", () => service);

import { action } from "./action";

function deletionRequest() {
  return new Request("https://workshop.example/account/profile", {
    method: "POST",
    headers: { "Content-Type": "application/x-www-form-urlencoded" },
    body: "intent=request-account-deletion",
  });
}

describe("Workshop account profile action", () => {
  beforeEach(() => {
    vi.stubGlobal("navigator", { onLine: true });
    service.requestPublicAccountDeletion.mockResolvedValue({
      deletionScheduledAtUtc: "2026-12-31T19:15:28Z",
      recoveryEmailStatus: "pending",
    });
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    vi.clearAllMocks();
  });

  it("requests deletion for the Workshop site and returns the recovery deadline", async () => {
    await expect(action({ request: deletionRequest() } as never)).resolves.toEqual({
      ok: true,
      intent: "request-account-deletion",
      deletionScheduledAtUtc: "2026-12-31T19:15:28Z",
    });
    expect(service.requestPublicAccountDeletion).toHaveBeenCalledWith({ site: "workshop" });
  });

  it("does not submit or queue a deletion request while offline", async () => {
    vi.stubGlobal("navigator", { onLine: false });

    await expect(action({ request: deletionRequest() } as never)).resolves.toEqual({
      ok: false,
      intent: "request-account-deletion",
      error: "Account deletion requests are only available while online.",
    });
    expect(service.requestPublicAccountDeletion).not.toHaveBeenCalled();
  });

  it("uses a deletion-specific message for request conflicts", async () => {
    service.requestPublicAccountDeletion.mockRejectedValueOnce(new service.ApiResponseError());

    await expect(action({ request: deletionRequest() } as never)).resolves.toEqual({
      ok: false,
      intent: "request-account-deletion",
      error: "The account deletion request could not be accepted. Reload and try again.",
    });
  });
});
