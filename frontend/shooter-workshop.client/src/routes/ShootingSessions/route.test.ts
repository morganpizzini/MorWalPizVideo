import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { accountApiService } from "@morwalpizvideo/services";
import { action } from "./action";
import { loader } from "./loader";

const request = (values: Record<string, string>) =>
  new Request("https://workshop.local/sessions/shooting", {
    method: "POST",
    headers: { "Content-Type": "application/x-www-form-urlencoded" },
    body: new URLSearchParams(values),
  });

let fetchMock: ReturnType<typeof vi.fn>;

beforeEach(() => {
  vi.stubGlobal("crypto", { randomUUID: () => "shooting-key" });
  fetchMock = vi.fn((input: RequestInfo | URL) =>
    Promise.resolve(
      String(input).endsWith("/csrf")
        ? Response.json({ token: "shooting-csrf" })
        : Response.json({ id: "operation-1" }),
    ),
  );
  vi.stubGlobal("fetch", fetchMock);
  accountApiService.resetCsrfToken();
});

afterEach(() => {
  vi.unstubAllGlobals();
  accountApiService.resetCsrfToken();
});

describe("Shooting sessions route action", () => {
  it("redirects the retired page to equipment and keeps its maintenance selection", async () => {
    const response = await loader({
      request: new Request("https://workshop.local/sessions/shooting?tab=maintenance&firearmId=firearm-1"),
    } as never);

    expect(response.status).toBe(302);
    expect(response.headers.get("Location")).toBe("/firearms?tab=maintenance&firearmId=firearm-1");
  });

  it("redirects session deep links to the firearm section", async () => {
    const response = await loader({
      request: new Request("https://workshop.local/sessions/shooting?firearmId=firearm-1"),
    } as never);

    expect(response.status).toBe(302);
    expect(response.headers.get("Location")).toBe("/firearms?firearmId=firearm-1");
  });

  it("records recipe quantities and preserves the submitted idempotency key", async () => {
    await expect(action({
      request: request({
        intent: "record",
        firearmId: "firearm-1",
        date: "2026-11-15T10:00",
        totalRounds: "50",
        untrackedAmmunition: "10",
        ammunitionRecords: JSON.stringify([{ recipeId: "recipe-1", quantity: 40 }]),
        usageSegments: "[]",
        idempotencyKey: "retry-key",
      }),
    } as never)).resolves.toEqual({ ok: true, intent: "record" });

    const shootingCall = fetchMock.mock.calls.find(([input]) =>
      String(input).endsWith("/sessions/shooting"));
    expect(shootingCall).toBeDefined();
    expect(JSON.parse(String(shootingCall?.[1]?.body))).toEqual({
      firearmId: "firearm-1",
      date: "2026-11-15T10:00:00.000Z",
      totalRounds: 50,
      notes: null,
      ammunitionRecords: [{ recipeId: "recipe-1", quantity: 40 }],
      untrackedAmmunition: 10,
      usageSegments: [],
      idempotencyKey: "retry-key",
    });
  });

  it("submits a correction with the original operation and replacement payload", async () => {
    const replacement = {
      firearmId: "firearm-1",
      date: "2026-11-15T10:00:00Z",
      totalRounds: 40,
      untrackedAmmunition: 0,
      ammunitionRecords: [{ recipeId: "recipe-1", quantity: 40 }],
      usageSegments: [],
      idempotencyKey: "replacement-key",
    };

    await expect(action({
      request: request({
        intent: "correct",
        originalOperationId: "operation-1",
        replacementShooting: JSON.stringify(replacement),
        idempotencyKey: "correction-key",
      }),
    } as never)).resolves.toEqual({ ok: true, intent: "correct" });

    const correctionCall = fetchMock.mock.calls.find(([input]) =>
      String(input).endsWith("/sessions/shooting/correct"));
    expect(correctionCall).toBeDefined();
    expect(JSON.parse(String(correctionCall?.[1]?.body))).toEqual({
      originalOperationId: "operation-1",
      replacementShooting: replacement,
      idempotencyKey: "correction-key",
    });
  });

  it("rejects invalid quantities before calling the service", async () => {
    await expect(action({
      request: request({
        intent: "record",
        firearmId: "firearm-1",
        date: "2026-11-15T10:00",
        totalRounds: "0",
        untrackedAmmunition: "0",
      }),
    } as never)).resolves.toEqual({ ok: false, error: "Please review the shooting form." });
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it("archives the selected session", async () => {
    await expect(action({
      request: request({ intent: "archive", sessionId: "session-1" }),
    } as never)).resolves.toEqual({ ok: true, intent: "archive" });

    expect(fetchMock.mock.calls.some(([input]) =>
      String(input).endsWith("/sessions/shooting/session-1/archive"))).toBe(true);
  });

  it("deletes the selected session with an idempotency key", async () => {
    await expect(action({
      request: request({ intent: "delete", sessionId: "session-1", idempotencyKey: "delete-key" }),
    } as never)).resolves.toEqual({ ok: true, intent: "delete" });

    const deletionCall = fetchMock.mock.calls.find(([input]) =>
      String(input).endsWith("/sessions/shooting/session-1/delete"));
    expect(deletionCall).toBeDefined();
    expect(JSON.parse(String(deletionCall?.[1]?.body))).toEqual({ idempotencyKey: "delete-key" });
  });

  it("rejects archive and delete requests without a session id", async () => {
    await expect(action({ request: request({ intent: "delete" }) } as never))
      .resolves.toEqual({ ok: false, error: "The shooting session is missing." });
    expect(fetchMock).not.toHaveBeenCalled();
  });
});
