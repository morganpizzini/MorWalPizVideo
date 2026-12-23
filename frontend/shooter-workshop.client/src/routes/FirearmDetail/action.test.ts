import { beforeEach, describe, expect, it, vi } from "vitest";
import { recordWorkshopMaintenance } from "@morwalpizvideo/services";
import { runOrQueueOffline } from "../../services/offlineMutations";
import { action } from "./action";

vi.mock("@morwalpizvideo/services", () => ({
  archiveWorkshopFirearm: vi.fn(),
  recordWorkshopMaintenance: vi.fn(),
  updateWorkshopFirearm: vi.fn(),
}));

vi.mock("../../services/offlineMutations", () => ({
  runOrQueueOffline: vi.fn(async (runOnline: () => Promise<unknown>) => {
    await runOnline();
    return { offline: false };
  }),
}));

beforeEach(() => {
  vi.clearAllMocks();
  vi.stubGlobal("crypto", { randomUUID: () => "generated-key" });
});

describe("Firearm detail maintenance action", () => {
  it("accepts an empty description and queues the canonical maintenance request shape", async () => {
    const request = new Request("https://workshop.local/firearms/firearm-1", {
      method: "POST",
      headers: { "Content-Type": "application/x-www-form-urlencoded" },
      body: new URLSearchParams({
        intent: "maintenance",
        eventType: "Cleaning",
        date: "2026-12-23T10:30",
        description: "",
        idempotencyKey: "maintenance-key",
      }),
    });

    await expect(action({ request, params: { id: "firearm-1" } } as never)
    ).resolves.toEqual({ ok: true, intent: "maintenance", offline: false });

    const queueCall = vi.mocked(runOrQueueOffline).mock.calls[0];
    expect(queueCall?.[1]).toBe("maintenance-create");
    expect(queueCall?.[2]).toEqual({
      request: {
        firearmId: "firearm-1",
        eventType: "Cleaning",
        date: "2026-12-23T10:30",
        roundCountAtEvent: null,
        description: "",
        notes: null,
        idempotencyKey: "maintenance-key",
      },
    });
    expect(recordWorkshopMaintenance).toHaveBeenCalledWith(
      expect.objectContaining({ description: "" }),
    );
  });
});
