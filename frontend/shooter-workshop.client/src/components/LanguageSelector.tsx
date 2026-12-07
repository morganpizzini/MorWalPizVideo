import { useEffect, useId, useRef, useState, type KeyboardEvent } from "react";
import { useI18n, supportedCultures, type SupportedCulture } from "../i18n";

export function LanguageSelector() {
  const { culture, setCulture, t } = useI18n();
  const [isOpen, setIsOpen] = useState(false);
  const containerRef = useRef<HTMLDivElement>(null);
  const triggerRef = useRef<HTMLButtonElement>(null);
  const menuRef = useRef<HTMLDivElement>(null);
  const menuId = useId();

  useEffect(() => {
    if (!isOpen) return;

    const selectedOption = menuRef.current?.querySelector<HTMLButtonElement>('[aria-checked="true"]');
    selectedOption?.focus();

    const dismissOutside = (event: PointerEvent) => {
      if (!containerRef.current?.contains(event.target as Node)) setIsOpen(false);
    };

    document.addEventListener("pointerdown", dismissOutside);
    return () => document.removeEventListener("pointerdown", dismissOutside);
  }, [isOpen]);

  const closeMenu = (restoreFocus = false) => {
    setIsOpen(false);
    if (restoreFocus) triggerRef.current?.focus();
  };

  const handleTriggerKeyDown = (event: KeyboardEvent<HTMLButtonElement>) => {
    if (event.key !== "ArrowDown" && event.key !== "ArrowUp") return;
    event.preventDefault();
    setIsOpen(true);
  };

  const handleMenuKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    const options = Array.from(
      menuRef.current?.querySelectorAll<HTMLButtonElement>('[role="menuitemradio"]') ?? [],
    );
    const currentIndex = options.indexOf(document.activeElement as HTMLButtonElement);

    if (event.key === "Escape") {
      event.preventDefault();
      closeMenu(true);
    } else if (event.key === "Tab") {
      event.preventDefault();
      const focusableElements = Array.from(document.querySelectorAll<HTMLElement>(
        'a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])',
      )).filter((element) => !menuRef.current?.contains(element));
      const triggerIndex = triggerRef.current
        ? focusableElements.indexOf(triggerRef.current)
        : -1;
      const next = focusableElements[triggerIndex + (event.shiftKey ? -1 : 1)];
      closeMenu(false);
      (next ?? triggerRef.current)?.focus();
    } else if (event.key === "ArrowDown" || event.key === "ArrowUp") {
      event.preventDefault();
      const direction = event.key === "ArrowDown" ? 1 : -1;
      const nextIndex = currentIndex < 0
        ? (direction > 0 ? 0 : options.length - 1)
        : (currentIndex + direction + options.length) % options.length;
      options[nextIndex]?.focus();
    } else if (event.key === "Home") {
      event.preventDefault();
      options[0]?.focus();
    } else if (event.key === "End") {
      event.preventDefault();
      options[options.length - 1]?.focus();
    }
  };

  const languageLabel = t(culture === "it-IT" ? "Italian" : "English");

  return (
    <div className="language-selector" ref={containerRef}>
      <button
        ref={triggerRef}
        type="button"
        className="button button-quiet language-selector__trigger"
        aria-label={t("Language")}
        aria-haspopup="menu"
        aria-expanded={isOpen}
        aria-controls={menuId}
        title={`${t("Language")}: ${languageLabel}`}
        onClick={() => setIsOpen((open) => !open)}
        onKeyDown={handleTriggerKeyDown}
      >
        <svg aria-hidden="true" viewBox="0 0 24 24" focusable="false">
          <circle cx="12" cy="12" r="8.5" />
          <path d="M3.8 12h16.4M12 3.5c2.2 2.3 3.3 5.1 3.3 8.5s-1.1 6.2-3.3 8.5c-2.2-2.3-3.3-5.1-3.3-8.5S9.8 5.8 12 3.5Z" />
        </svg>
        <span className="language-selector__current">{languageLabel}</span>
      </button>
      {isOpen && (
        <div
          ref={menuRef}
          id={menuId}
          className="language-selector__menu"
          role="menu"
          aria-label={t("Language")}
          onKeyDown={handleMenuKeyDown}
        >
          {supportedCultures.map((option: SupportedCulture) => {
            const label = t(option === "it-IT" ? "Italian" : "English");
            return (
              <button
                key={option}
                type="button"
                className="language-selector__option"
                role="menuitemradio"
                aria-checked={culture === option}
                onClick={() => {
                  setCulture(option);
                  closeMenu(true);
                }}
              >
                {label}
              </button>
            );
          })}
        </div>
      )}
    </div>
  );
}
