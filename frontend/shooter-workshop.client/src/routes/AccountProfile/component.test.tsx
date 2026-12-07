import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import type { ReactNode } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { WorkshopFeedbackPage } from "@morwalpizvideo/models";
import { LanguageSelector } from "../../components/LanguageSelector";
import { I18nProvider } from "../../i18n";
import AccountProfile from "./component";

const testState = vi.hoisted(() => ({
  loaderData: undefined as unknown,
  fetcher: {
    state: "idle",
    data: undefined as unknown,
    submit: vi.fn(),
  },
}));

vi.mock("react-router", async () => {
  const actual = await vi.importActual<typeof import("react-router")>("react-router");
  return {
    ...actual,
    Link: ({ children, to }: { children: ReactNode; to: string }) => <a href={to}>{children}</a>,
    useFetcher: () => testState.fetcher,
    useLoaderData: () => testState.loaderData,
  };
});

vi.mock("../shared", async () => {
  const react = await vi.importActual<typeof import("react")>("react");
  return {
    DeferredRoute: ({
      data,
      children,
      fallback,
    }: {
      data: Promise<WorkshopFeedbackPage>;
      children: (value: WorkshopFeedbackPage) => ReactNode;
      fallback?: ReactNode;
    }) => {
      const [value, setValue] = react.useState<WorkshopFeedbackPage | null>(null);
      react.useEffect(() => {
        let active = true;
        void data.then((result) => {
          if (active) setValue(result);
        });
        return () => { active = false; };
      }, [data]);
      return value ? children(value) : fallback ?? null;
    },
    DeferredRouteError: () => null,
  };
});

vi.mock("../../auth/AuthProvider", () => ({
  useWorkshopAuth: () => ({
    session: {
      account: {
        username: "shooter",
        email: "shooter@example.com",
        displayName: "Shooter",
      },
    },
  }),
}));

function renderProfile(feedback: WorkshopFeedbackPage) {
  testState.loaderData = { data: Promise.resolve(feedback) };
  return render(
    <I18nProvider>
      <LanguageSelector />
      <AccountProfile />
    </I18nProvider>,
  );
}

describe("Account profile", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  beforeEach(() => {
    window.localStorage.clear();
    window.localStorage.setItem("shooter-workshop.culture", "en-GB");
    testState.fetcher.state = "idle";
    testState.fetcher.data = undefined;
    testState.fetcher.submit.mockClear();
    vi.stubGlobal("IntersectionObserver", class implements IntersectionObserver {
      readonly root = null;
      readonly rootMargin = "0px";
      readonly thresholds = [0];
      constructor(private readonly callback: IntersectionObserverCallback) {}
      observe(target: Element) {
        const bounds = target.getBoundingClientRect();
        const entry: IntersectionObserverEntry = {
          boundingClientRect: bounds,
          intersectionRatio: 1,
          intersectionRect: bounds,
          isIntersecting: true,
          rootBounds: null,
          target,
          time: 0,
        };
        this.callback([entry], this);
      }
      disconnect() {}
      unobserve() {}
      takeRecords(): IntersectionObserverEntry[] { return []; }
    });
  });

  it("updates page labels immediately when the selected culture changes", async () => {
    renderProfile({ items: [], page: 1, pageSize: 10, total: 0 });

    expect(await screen.findByText("Username")).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: "Language" }));
    fireEvent.click(screen.getByRole("menuitemradio", { name: "Italian" }));

    expect(screen.getByText("Nome utente")).toBeTruthy();
    expect(screen.getByText("Identità account MorWalPiz condivisa")).toBeTruthy();
  });

  it("shows feedback status and acknowledges the displayed revision", async () => {
    vi.spyOn(document, "visibilityState", "get").mockReturnValue("visible");
    const feedback: WorkshopFeedbackPage = {
      items: [{
        id: "feedback-1",
        description: "Please add this feature.",
        pagePath: "https://workshop.example/firearms",
        status: "Resolved",
        revision: 2,
        createdAtUtc: "2026-11-01T10:00:00Z",
        updatedAtUtc: "2026-11-02T10:00:00Z",
      }],
      page: 1,
      pageSize: 10,
      total: 1,
    };
    const seenEvent = vi.fn();
    window.addEventListener("workshop-feedback-seen", seenEvent);
    const view = renderProfile(feedback);

    expect(await screen.findByText("Resolved")).toBeTruthy();
    expect(screen.getByText("Please add this feature.")).toBeTruthy();
    await waitFor(() => expect(testState.fetcher.submit).toHaveBeenCalledTimes(1));
    const [submission, options] = testState.fetcher.submit.mock.calls[0];
    expect(JSON.parse(String(submission.items))).toEqual([
      { id: "feedback-1", displayedRevision: 2 },
    ]);
    expect(options).toEqual({ method: "post" });

    testState.fetcher.data = { ok: true, key: "feedback-1:2" };
    view.rerender(
      <I18nProvider>
        <LanguageSelector />
        <AccountProfile />
      </I18nProvider>,
    );
    await waitFor(() => expect(seenEvent).toHaveBeenCalledTimes(1));
    window.removeEventListener("workshop-feedback-seen", seenEvent);
  });

  it("acknowledges a displayed initial report at its already-seen revision", async () => {
    renderProfile({
      items: [{
        id: "feedback-2",
        description: "A new report.",
        pagePath: "https://workshop.example/firearms",
        status: "New",
        revision: 1,
        createdAtUtc: "2026-11-01T10:00:00Z",
        updatedAtUtc: "2026-11-01T10:00:00Z",
      }],
      page: 1,
      pageSize: 10,
      total: 1,
    });

    expect(await screen.findByText("A new report.")).toBeTruthy();
    await waitFor(() => expect(testState.fetcher.submit).toHaveBeenCalledTimes(1));
    const [submission] = testState.fetcher.submit.mock.calls[0];
    expect(JSON.parse(String(submission.items))).toEqual([
      { id: "feedback-2", displayedRevision: 1 },
    ]);
  });
});
