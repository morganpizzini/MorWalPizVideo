import { describe, expect, it } from "vitest";
import { getBookingViteServerSettings } from "./viteServerConfig";

describe("Booking Vite server configuration", () => {
  it("uses the standalone port without AppHost variables", () => {
    expect(getBookingViteServerSettings({})).toEqual({
      port: 5181,
      apiTarget: "https://localhost:7225",
    });
  });

  it("honors AppHost values and prefers HTTPS", () => {
    expect(getBookingViteServerSettings({
      PORT: "5181",
      ASPNETCORE_URLS: "http://localhost:53090;https://localhost:7225",
    })).toEqual({
      port: 5181,
      apiTarget: "https://localhost:7225",
    });
  });

  it("rejects malformed ports and listener URLs", () => {
    expect(() => getBookingViteServerSettings({ PORT: "not-a-port" }))
      .toThrow(/PORT must be valid/);
    expect(() => getBookingViteServerSettings({ ASPNETCORE_URLS: "not-a-listener" }))
      .toThrow(/ASPNETCORE_URLS must contain/);
  });
});
