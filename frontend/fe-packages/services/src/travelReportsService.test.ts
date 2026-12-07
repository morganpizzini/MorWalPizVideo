import { beforeEach, describe, expect, it, vi } from "vitest";

const mocks = vi.hoisted(() => ({ adminGet: vi.fn() }));

vi.mock("./apiTransport", async () => {
  const actual = await vi.importActual<typeof import("./apiTransport")>("./apiTransport");
  return {
    ...actual,
    adminApiService: { get: mocks.adminGet },
  };
});

import { getTravelReportPage } from "./travelReportsService";

const reportPage = {
  items: [{
    id: "report-1",
    targetKind: 0,
    targetId: "range-1",
    reason: "Incorrect location",
    createdAt: "2026-12-01T10:00:00Z",
    reviewStatus: 1,
    revision: 3,
  }],
  page: 1,
  pageSize: 20,
  total: 1,
};

describe("travel reports service", () => {
  beforeEach(() => vi.clearAllMocks());

  it("uses the admin transport and accepts the numeric enum response", async () => {
    mocks.adminGet.mockResolvedValue(reportPage);

    await expect(getTravelReportPage()).resolves.toEqual(reportPage);
    expect(mocks.adminGet).toHaveBeenCalledWith("api/v1/travel-reports?page=1&pageSize=20");
  });

  it("rejects malformed or out-of-range enum payloads", async () => {
    mocks.adminGet.mockResolvedValue({
      ...reportPage,
      items: [{ ...reportPage.items[0], targetKind: "Range" }],
    });

    await expect(getTravelReportPage()).rejects.toThrow("response was malformed");
  });

  it("rejects malformed triage summaries", async () => {
    mocks.adminGet.mockResolvedValue({
      ...reportPage,
      items: [{ ...reportPage.items[0], triage: { state: 42 } }],
    });

    await expect(getTravelReportPage()).rejects.toThrow("response was malformed");
  });

  it("explains non-JSON success responses without exposing parser details", async () => {
    mocks.adminGet.mockRejectedValue(new SyntaxError("Unexpected token '<'"));

    await expect(getTravelReportPage()).rejects.toThrow(
      "non-JSON response. The server may have returned an HTML page",
    );
  });

  it("replaces HTML error pages with a concise HTTP error", async () => {
    mocks.adminGet.mockResolvedValue({
      status: 502,
      errors: ["<!doctype html><html><body>Proxy failure</body></html>"],
    });

    const error = await getTravelReportPage().catch(value => value);
    expect(error).toMatchObject({
      message: "Travel reports could not be loaded (HTTP 502). The server returned an HTML error page.",
    });
    expect(error.message).not.toContain("<html>");
  });
});
