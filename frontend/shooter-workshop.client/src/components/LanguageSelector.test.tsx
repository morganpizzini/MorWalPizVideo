import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { I18nProvider } from "../i18n";
import { LanguageSelector } from "./LanguageSelector";

describe("LanguageSelector", () => {
  afterEach(cleanup);

  beforeEach(() => {
    window.localStorage.clear();
    window.localStorage.setItem("shooter-workshop.culture", "en-GB");
  });

  it("shows the current language and exposes the selector as a menu button", () => {
    render(
      <I18nProvider>
        <LanguageSelector />
      </I18nProvider>,
    );

    const trigger = screen.getByRole("button", { name: "Language" });
    expect(trigger.textContent).toContain("English");
    expect(trigger.getAttribute("aria-haspopup")).toBe("menu");
    expect(trigger.getAttribute("aria-expanded")).toBe("false");
  });

  it("supports keyboard opening, option navigation, Escape, and trigger focus return", () => {
    render(
      <I18nProvider>
        <LanguageSelector />
      </I18nProvider>,
    );

    const trigger = screen.getByRole("button", { name: "Language" });
    fireEvent.keyDown(trigger, { key: "ArrowDown" });

    const selectedOption = screen.getByRole("menuitemradio", { name: "English" });
    const otherOption = screen.getByRole("menuitemradio", { name: "Italian" });
    expect(selectedOption.getAttribute("aria-checked")).toBe("true");
    expect(document.activeElement).toBe(selectedOption);

    fireEvent.keyDown(selectedOption, { key: "ArrowDown" });
    expect(document.activeElement).toBe(otherOption);
    fireEvent.keyDown(otherOption, { key: "Escape" });

    expect(screen.queryByRole("menu")).toBeNull();
    expect(document.activeElement).toBe(trigger);

    fireEvent.keyDown(trigger, { key: "ArrowDown" });
    const reopenedOption = screen.getByRole("menuitemradio", { name: "English" });
    fireEvent.keyDown(reopenedOption, { key: "Tab", shiftKey: true });

    expect(screen.queryByRole("menu")).toBeNull();
    expect(document.activeElement).toBe(trigger);
  });

  it("moves focus out of the menu when tabbing forward or backward", () => {
    render(
      <I18nProvider>
        <button type="button">Previous control</button>
        <LanguageSelector />
        <button type="button">Next control</button>
      </I18nProvider>,
    );

    const trigger = screen.getByRole("button", { name: "Language" });
    fireEvent.click(trigger);
    fireEvent.keyDown(screen.getByRole("menuitemradio", { name: "English" }), { key: "Tab" });
    expect(document.activeElement).toBe(screen.getByRole("button", { name: "Next control" }));

    fireEvent.click(trigger);
    fireEvent.keyDown(screen.getByRole("menuitemradio", { name: "English" }), { key: "Tab", shiftKey: true });
    expect(document.activeElement).toBe(screen.getByRole("button", { name: "Previous control" }));
  });

  it("changes and persists the selected culture", () => {
    render(
      <I18nProvider>
        <LanguageSelector />
      </I18nProvider>,
    );

    fireEvent.click(screen.getByRole("button", { name: "Language" }));
    fireEvent.click(screen.getByRole("menuitemradio", { name: "Italian" }));

    expect(screen.getByRole("button", { name: "Lingua" }).textContent).toContain("Italiano");
    expect(window.localStorage.getItem("shooter-workshop.culture")).toBe("it-IT");
    expect(document.documentElement.lang).toBe("it-IT");
  });

  it("dismisses the menu when the user interacts outside it", () => {
    render(
      <I18nProvider>
        <LanguageSelector />
      </I18nProvider>,
    );

    fireEvent.click(screen.getByRole("button", { name: "Language" }));
    expect(screen.getByRole("menu")).toBeTruthy();

    fireEvent.pointerDown(document.body);

    expect(screen.queryByRole("menu")).toBeNull();
  });
});
