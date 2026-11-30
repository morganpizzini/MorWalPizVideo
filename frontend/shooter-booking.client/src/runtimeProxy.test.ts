// @vitest-environment node
import { execFileSync } from "node:child_process";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";

const script = fileURLToPath(new URL("../19-api-origin.envsh", import.meta.url));
const normalize = (origin: string) => execFileSync("sh", [
  "-c", '. "$1"; printf "%s" "$VITE_API_BASE_URL"', "booking-proxy", script,
], { env: { ...process.env, VITE_API_BASE_URL: origin }, encoding: "utf8", stdio: ["ignore", "pipe", "pipe"] });

describe("Booking runtime API origin", () => {
  it.each(["https://api.example.test", "https://api.example.test/"])("normalizes %s without stripping the API request path", origin => {
    expect(normalize(origin)).toBe("https://api.example.test");
  });
  it("allows a local upstream for isolated container tests", () => {
    expect(normalize("http://127.0.0.1:8080/")).toBe("http://127.0.0.1:8080");
  });
  it.each(["", "api.example.test", "https://api.example.test/api/", "https://user:password@api.example.test", "https://api.example.test?query=1"])(
    "rejects invalid or path-bearing configuration %s", origin => {
      expect(() => normalize(origin)).toThrow();
    },
  );
});
