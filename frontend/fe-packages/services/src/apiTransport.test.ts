import { afterEach, describe, expect, it, vi } from "vitest";
import { createApiClient } from "./apiTransport";

describe("account API unauthorized handling", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  describe("admin API provider failures", () => {
    afterEach(() => {
      vi.unstubAllGlobals();
    });

    it("preserves the provider detail from a 502 response", async () => {
      const client = createApiClient({ mode: "admin", baseUrl: "https://admin.test" });
      vi.stubGlobal("fetch", vi.fn((input: RequestInfo | URL) =>
        Promise.resolve(String(input).includes("/api/auth/csrf")
          ? Response.json({ token: "test-csrf" })
          : Response.json({
              title: "Test email could not be sent",
              detail: "SMTP authentication failed",
            }, { status: 502 }))
      ));

      await expect(client.post("/api/v1/platform/emails/test", {})).resolves.toMatchObject({
        status: 502,
        errors: ["SMTP authentication failed"],
      });
    });

    it("preserves application error codes from admin responses", async () => {
      const client = createApiClient({ mode: "admin", baseUrl: "https://admin.test" });
      vi.stubGlobal("fetch", vi.fn((input: RequestInfo | URL) =>
        Promise.resolve(String(input).includes("/api/auth/csrf")
          ? Response.json({ token: "test-csrf" })
          : Response.json({
              code: "slug_conflict",
              message: "This slug is already in use.",
            }, { status: 409 }))
      ));

      await expect(client.put("/api/v1/reservation-events/event-1/configuration", {}))
        .resolves.toMatchObject({
          status: 409,
          code: "slug_conflict",
          errors: ["This slug is already in use."],
        });
    });
  });

  it("invokes the unauthorized handler for expired account requests", async () => {
    const unauthorized = vi.fn();
    const client = createApiClient({ mode: "account", baseUrl: "https://account.test" });
    client.setUnauthorizedHandler(unauthorized);
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(
      Response.json({ detail: "Authentication failed" }, { status: 401 }),
    ));

    await client.get("/api/v1/workshop/dashboard");

    expect(unauthorized).toHaveBeenCalledOnce();
  });

  it("invokes the handler for an empty 401 response", async () => {
    const unauthorized = vi.fn();
    const client = createApiClient({ mode: "account", baseUrl: "https://account.test" });
    client.setUnauthorizedHandler(unauthorized);
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(new Response(null, { status: 401 })));

    expect(await client.get("/api/v1/workshop/recipes/recipe-1/journal")).toMatchObject({ status: 401 });
    expect(unauthorized).toHaveBeenCalledOnce();
  });

  it.each([400, 403, 404, 409, 429, 500])(
    "preserves a %i error without invoking the unauthorized handler",
    async (status) => {
      const unauthorized = vi.fn();
      const client = createApiClient({ mode: "account", baseUrl: "https://account.test" });
      client.setUnauthorizedHandler(unauthorized);
      vi.stubGlobal("fetch", vi.fn().mockResolvedValue(
        Response.json({ detail: "Request failed" }, { status }),
      ));

      expect(await client.get("/api/v1/workshop/recipes/recipe-1/journal")).toMatchObject({
        status,
        errors: ["Request failed"],
      });
      expect(unauthorized).not.toHaveBeenCalled();
    },
  );

  it("does not invoke the handler for account authentication requests", async () => {
    const unauthorized = vi.fn();
    const client = createApiClient({ mode: "account", baseUrl: "https://account.test" });
    client.setUnauthorizedHandler(unauthorized);
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(
      Response.json({ detail: "Authentication failed" }, { status: 401 }),
    ));

    await client.post("/api/v1/account/sessions", {});

    expect(unauthorized).not.toHaveBeenCalled();
  });

  it("refreshes the CSRF token and retries a rejected account mutation once", async () => {
    const client = createApiClient({ mode: "account", baseUrl: "https://account.test" });
    const fetchMock = vi.fn((input: RequestInfo | URL) => {
      const url = String(input);
      if (url.endsWith("/csrf")) {
        return Promise.resolve(Response.json(
          { token: fetchMock.mock.calls.length === 1 ? "csrf-1" : "csrf-2" },
        ));
      }
      if (fetchMock.mock.calls.length === 2) {
        return Promise.resolve(Response.json(
          { code: "csrf_invalid", title: "The CSRF token is invalid." },
          { status: 403 },
        ));
      }
      return Promise.resolve(Response.json({ saved: true }));
    });
    vi.stubGlobal("fetch", fetchMock);

    const response = await client.post("/api/v1/workshop/components/install", {
      definitionId: "definition-1",
    });

    expect(response).toEqual({ saved: true });
    expect(fetchMock).toHaveBeenCalledTimes(4);
    expect(new Headers(fetchMock.mock.calls[1][1]?.headers).get("X-CSRF-TOKEN")).toBe("csrf-1");
    expect(new Headers(fetchMock.mock.calls[3][1]?.headers).get("X-CSRF-TOKEN")).toBe("csrf-2");
  });

  it("does not repeat a mutation when its caller already supplied a CSRF token", async () => {
    const client = createApiClient({ mode: "account", baseUrl: "https://account.test" });
    const fetchMock = vi.fn((input: RequestInfo | URL) =>
      Promise.resolve(
        String(input).endsWith("/csrf")
          ? Response.json({ token: "csrf-1" })
          : Response.json(
              { code: "csrf_invalid", title: "The CSRF token is invalid." },
              { status: 403 },
            ),
      ),
    );
    vi.stubGlobal("fetch", fetchMock);

    const response = await client.post(
      "/api/v1/account/sessions",
      { identifier: "account", password: "password" },
      "",
      { "X-CSRF-TOKEN": "csrf-1" },
    );

    expect(response).toMatchObject({ status: 403, errors: ["The CSRF token is invalid."] });
    expect(fetchMock).toHaveBeenCalledTimes(1);
    expect(String(fetchMock.mock.calls[0][0])).toContain("/api/v1/account/sessions");
  });

  it("stops after one automatic CSRF retry when the refreshed token is also rejected", async () => {
    const client = createApiClient({ mode: "account", baseUrl: "https://account.test" });
    const fetchMock = vi.fn((input: RequestInfo | URL) =>
      Promise.resolve(
        String(input).endsWith("/csrf")
          ? Response.json({ token: `csrf-${fetchMock.mock.calls.length}` })
          : Response.json(
              { code: "csrf_invalid", title: "The CSRF token is invalid." },
              { status: 403 },
            ),
      ),
    );
    vi.stubGlobal("fetch", fetchMock);

    const response = await client.post("/api/v1/workshop/components/install", {
      definitionId: "definition-1",
    });

    expect(response).toMatchObject({ status: 403, errors: ["The CSRF token is invalid."] });
    expect(fetchMock).toHaveBeenCalledTimes(4);
    expect(fetchMock.mock.calls.filter(([, init]) => init?.method === "POST")).toHaveLength(2);
  });
});
