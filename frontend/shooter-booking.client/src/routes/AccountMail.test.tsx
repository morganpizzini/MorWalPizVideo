import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import AccountMail from "./AccountMail";

const services = vi.hoisted(() => ({
  requestReset: vi.fn(),
  requestConfirmation: vi.fn(),
  reset: vi.fn(),
  confirm: vi.fn(),
  link: vi.fn(),
  clear: vi.fn(),
}));

vi.mock("@morwalpizvideo/services", () => ({
  requestPublicPasswordReset: services.requestReset,
  requestPublicEmailConfirmation: services.requestConfirmation,
  resetPublicPassword: services.reset,
  confirmPublicEmail: services.confirm,
  getPublicAccountMailErrorMessage: () => "Account mail unavailable. Try again.",
}));
vi.mock("@morwalpizvideo/services/account-mail-link", () => ({
  getAccountMailLink: services.link,
  clearAccountMailLink: services.clear,
}));

beforeEach(() => {
  vi.resetAllMocks();
  services.link.mockReturnValue(null);
  services.requestReset.mockResolvedValue(undefined);
  services.requestConfirmation.mockResolvedValue(undefined);
  services.reset.mockResolvedValue(undefined);
  services.confirm.mockResolvedValue(undefined);
});
afterEach(cleanup);

describe("Booking account mail", () => {
  it.each([
    ["/account/forgot-password", services.requestReset],
    ["/account/check-email", services.requestConfirmation],
  ])("requests mail for the travel site from %s", async (path, request) => {
    render(<MemoryRouter initialEntries={[path]}><AccountMail /></MemoryRouter>);
    fireEvent.change(screen.getByLabelText("Email"), { target: { value: "shooter@example.test" } });
    fireEvent.submit(screen.getByRole("button", { name: "Send email" }).closest("form")!);
    await waitFor(() => expect(request).toHaveBeenCalledWith({ email: "shooter@example.test", site: "travel" }));
  });

  it("requires an explicit action to confirm and clears a consumed token", async () => {
    const link = { accountId: "a".repeat(24), token: "b".repeat(64) };
    services.link.mockReturnValue(link);
    render(<MemoryRouter initialEntries={["/account/confirm-email"]}><AccountMail /></MemoryRouter>);
    expect(services.confirm).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole("button", { name: "Confirm email" }));
    await waitFor(() => expect(screen.getByRole("status")).toHaveTextContent("Email confirmed."));
    expect(services.confirm).toHaveBeenCalledWith(link);
    expect(services.clear).toHaveBeenCalledOnce();
  });

  it("resets a password through the shared service", async () => {
    const link = { accountId: "a".repeat(24), token: "b".repeat(64) };
    services.link.mockReturnValue(link);
    render(<MemoryRouter initialEntries={["/account/reset-password"]}><AccountMail /></MemoryRouter>);
    fireEvent.change(screen.getByLabelText("New password"), { target: { value: "new-password-123" } });
    fireEvent.change(screen.getByLabelText("Confirm password"), { target: { value: "new-password-123" } });
    fireEvent.submit(screen.getByRole("button", { name: "Save password" }).closest("form")!);
    await waitFor(() => expect(services.reset).toHaveBeenCalledWith({ ...link, password: "new-password-123" }));
    expect(services.clear).toHaveBeenCalledOnce();
  });

  it("retains a token after failure so the user can retry", async () => {
    services.link.mockReturnValue({ accountId: "a".repeat(24), token: "b".repeat(64) });
    services.confirm.mockRejectedValue(new Error("unavailable"));
    render(<MemoryRouter initialEntries={["/account/confirm-email"]}><AccountMail /></MemoryRouter>);
    fireEvent.click(screen.getByRole("button", { name: "Confirm email" }));
    await waitFor(() => expect(screen.getByRole("alert")).toHaveTextContent("Try again."));
    expect(services.clear).not.toHaveBeenCalled();
  });

  it("offers a new confirmation email when the link is invalid", () => {
    render(<MemoryRouter initialEntries={["/account/confirm-email"]}><AccountMail /></MemoryRouter>);
    expect(screen.getByRole("link", { name: "Request a new email" })).toHaveAttribute("href", "/account/check-email");
    expect(services.confirm).not.toHaveBeenCalled();
  });
});
