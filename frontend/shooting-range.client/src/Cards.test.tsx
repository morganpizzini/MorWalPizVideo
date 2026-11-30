// @vitest-environment jsdom
import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { PendingCardRequests, Profile } from "./Cards";
import { adminCardRequests, cardUsage, decideCardRequest, myCards, requestCard } from "./api";

vi.mock("./App", () => ({ Shell: ({ children }: { children: React.ReactNode }) => <>{children}</> }));
vi.mock("./api", () => ({
  adminCardRequests: vi.fn(),
  adminCardSizes: vi.fn(),
  adminUserCards: vi.fn(),
  assignCard: vi.fn(),
  cardUsage: vi.fn(),
  decideCardRequest: vi.fn(),
  myCards: vi.fn(),
  requestCard: vi.fn(),
  saveCardSizes: vi.fn(),
  setCardPaid: vi.fn(),
}));

let root: Root;
let container: HTMLDivElement;

beforeEach(() => {
  Object.assign(globalThis, { IS_REACT_ACT_ENVIRONMENT: true });
  vi.resetAllMocks();
  container = document.createElement("div");
  document.body.append(container);
  root = createRoot(container);
});

afterEach(async () => {
  await act(async () => root.unmount());
  container.remove();
});

describe("punch cards", () => {
  it("shows unpaid card balance and its booking usage independently", async () => {
    vi.mocked(myCards).mockResolvedValue({
      sizes: [5], requests: [], timeZone: "Europe/Rome",
      cards: [{ id: "card", userId: "member", entrances: 5, remaining: 4, isPaid: false, issuedUtc: "2030-01-01T00:00:00Z" }],
    });
    vi.mocked(cardUsage).mockResolvedValue({
      items: [{ bookingId: "booking", localDate: "2030-01-12", startUtc: "2030-01-12T08:00:00Z", endUtc: "2030-01-12T12:00:00Z", bayCode: "1", status: 1 }],
      page: 0, pageSize: 25, totalCount: 1,
    });
    await act(async () => root.render(<Profile
      account={{ id: "member", username: "member", firstName: "A", lastName: "B", status: 1, isAdmin: false, forcePasswordChange: false }}
      onLogout={vi.fn()} loggingOut={false} onPasswordChanged={vi.fn()}
    />));
    expect(container.textContent).toContain("4 / 5 ingressi disponibili · Da pagare");
    expect(container.textContent).toContain("2030-01-12");
    expect(container.textContent).toContain("09:00–13:00");
    expect(vi.mocked(requestCard)).not.toHaveBeenCalled();
  });

  it("refreshes the profile when the window regains focus", async () => {
    const profile = {
      sizes: [5], requests: [], timeZone: "Europe/Rome",
      cards: [{ id: "card", userId: "member", entrances: 5, remaining: 4, isPaid: false, issuedUtc: "2030-01-01T00:00:00Z" }],
    };
    vi.mocked(myCards).mockResolvedValueOnce(profile).mockResolvedValueOnce({
      ...profile, cards: [{ ...profile.cards[0], remaining: 3 }],
    });
    vi.mocked(cardUsage).mockResolvedValue({ items: [], page: 0, pageSize: 25, totalCount: 0 });
    await act(async () => root.render(<Profile
      account={{ id: "member", username: "member", firstName: "A", lastName: "B", status: 1, isAdmin: false, forcePasswordChange: false }}
      onLogout={vi.fn()} loggingOut={false} onPasswordChanged={vi.fn()}
    />));
    expect(container.textContent).toContain("4 / 5 ingressi disponibili");
    await act(async () => window.dispatchEvent(new Event("focus")));
    expect(container.textContent).toContain("3 / 5 ingressi disponibili");
  });

  it("requires a paid choice before approving a request", async () => {
    vi.mocked(adminCardRequests).mockResolvedValue([{ id: "request", userId: "member", entrances: 5, status: 0, creationDateTime: "2030-01-01" }]);
    vi.mocked(decideCardRequest).mockResolvedValue();
    await act(async () => root.render(<PendingCardRequests
      users={[{ id: "member", username: "member", firstName: "A", lastName: "B", status: 1, isAdmin: false, forcePasswordChange: false, creationDateTime: "2030-01-01" }]}
      onChange={vi.fn()}
    />));
    const approve = Array.from(container.querySelectorAll("button")).find((button) => button.textContent === "Approva")!;
    expect(approve.disabled).toBe(true);
    const select = container.querySelector("select")!;
    await act(async () => {
      select.value = "no";
      select.dispatchEvent(new Event("change", { bubbles: true }));
    });
    expect(approve.disabled).toBe(false);
    await act(async () => approve.click());
    expect(decideCardRequest).toHaveBeenCalledWith("request", true, false);
  });
});
