import { render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router";
import { describe, expect, it, vi } from "vitest";
import { I18nProvider } from "../../i18n";
import { getSafeReturnPath } from "./component";
import AccountLogin from "./component";

vi.mock("../../auth/AuthProvider", () => ({
  useWorkshopAuth: () => ({ login: vi.fn() }),
}));

describe("Workshop login return paths", () => {
  it("preserves a local protected path, query, and hash", () => {
    expect(getSafeReturnPath("/firearms/firearm-1?tab=history#notes")).toBe(
      "/firearms/firearm-1?tab=history#notes",
    );
  });

  it("rejects external and protocol-relative destinations", () => {
    expect(getSafeReturnPath("https://evil.example/steal")).toBe("/");
    expect(getSafeReturnPath("//evil.example/steal")).toBe("/");
  });

  it("rejects backslash-based ambiguous destinations", () => {
    expect(getSafeReturnPath("/\\evil.example/steal")).toBe("/");
  });

  it("warns when a remembered offline account must be verified online", () => {
    render(
      <MemoryRouter
        initialEntries={[
          {
            pathname: "/account/login",
            state: { sessionRestoreFailed: true },
          },
        ]}
      >
        <I18nProvider>
          <AccountLogin />
        </I18nProvider>
      </MemoryRouter>,
    );

    expect(
      screen.getByText(
        "Your saved account session is no longer valid. Sign in to verify access before syncing offline data.",
      ),
    ).toBeTruthy();
  });
});
