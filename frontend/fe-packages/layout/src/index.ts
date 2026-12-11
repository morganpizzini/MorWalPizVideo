// Components
export { BlogRenderer } from "./components/BlogRenderer.js";
export type { BlogRendererProps } from "./components/BlogRenderer.js";
export { AppShell } from "./components/AppShell.js";
export { SiteHeader } from "./components/SiteHeader.js";
export { SiteFooter } from "./components/SiteFooter.js";
export { PageTitle } from "./components/PageTitle.js";
export { TabbedWorkspace } from "./components/TabbedWorkspace.js";
export type {
  TabbedWorkspaceProps,
  TabbedWorkspaceTab,
} from "./components/TabbedWorkspace.js";
export { Dialog } from "./components/Dialog.js";
export type { DialogProps } from "./components/Dialog.js";

// Pepperbox components (feature 002)
export { EmptyState } from "./components/EmptyState.js";
export { VideoCard } from "./components/VideoCard.js";
export { VideoCardRail } from "./components/VideoCardRail.js";
export { HeroCarousel } from "./components/HeroCarousel.js";
export { PepperboxSidebar } from "./components/PepperboxSidebar.js";
export { PepperboxTopBar } from "./components/PepperboxTopBar.js";
export { CategoryBanner } from "./components/CategoryBanner.js";
export { CategoryVideoRow } from "./components/CategoryVideoRow.js";
export { VideoPlayer } from "./components/VideoPlayer.js";
export { CustomFormRenderer } from "./components/CustomFormRenderer.js";
export {
  CustomFormQuestions,
  emptyFormAnswer,
} from "./components/CustomFormQuestions.js";
export { QuickLinksRenderer } from "./components/QuickLinksRenderer.js";
export { QuickLinkKindIcon } from "./components/QuickLinkKindIcon.js";
export { AccountForm } from "./components/AccountForm.js";
export { AccountMailPage, AccountEmailNotice, useAccountMailCooldown, accountMailItalian } from "./components/AccountMail.js";
export type { AccountMailTranslate } from "./components/AccountMail.js";

// Utils
export {
  prefersReducedMotion,
  onPrefersReducedMotionChange,
} from "./utils/prefersReducedMotion.js";
export { formatRelativeTime } from "./utils/formatRelativeTime.js";
export {
  APPEARANCE_STORAGE_KEY,
  AppearanceProvider,
  initializeAppearance,
  resolveAppearance,
  setAppearancePreference,
  useAppearance,
} from "./appearance.js";
export type {
  AppearancePreference,
  AppearanceSnapshot,
  ResolvedAppearance,
} from "./appearance.js";
export { AppearanceSelector } from "./components/AppearanceSelector.js";
export type { AppearanceSelectorProps } from "./components/AppearanceSelector.js";

// Types
export type {
  LayoutConfig,
  BrandConfig,
  HeaderConfig,
  FooterConfig,
  NavItem,
  SocialItem,
  LegalPageLink,
  FooterSection,
  ThemeConfig,
} from "./types.js";

// Component Props
export type { AppShellProps } from "./components/AppShell.js";
export type { SiteHeaderProps } from "./components/SiteHeader.js";
export type { SiteFooterProps } from "./components/SiteFooter.js";
export type { PageTitleProps } from "./components/PageTitle.js";
export type { EmptyStateProps } from "./components/EmptyState.js";
export type {
  VideoCardProps,
  VideoCardChannel,
} from "./components/VideoCard.js";
export type { VideoCardRailProps } from "./components/VideoCardRail.js";
export type {
  HeroCarouselProps,
  HeroSlide,
} from "./components/HeroCarousel.js";
export type {
  PepperboxSidebarProps,
  SidebarNavItem,
  SidebarFooterLink,
} from "./components/PepperboxSidebar.js";
export type { PepperboxTopBarProps } from "./components/PepperboxTopBar.js";
export type { CategoryBannerProps } from "./components/CategoryBanner.js";
export type { CategoryVideoRowProps } from "./components/CategoryVideoRow.js";
export type { VideoPlayerProps } from "./components/VideoPlayer.js";
export type { CustomFormRendererProps } from "./components/CustomFormRenderer.js";
export type { CustomFormQuestionsProps } from "./components/CustomFormQuestions.js";
export type { QuickLinksRendererProps } from "./components/QuickLinksRenderer.js";
export type { QuickLinkKindIconProps } from "./components/QuickLinkKindIcon.js";
export type { AccountFormProps } from "./components/AccountForm.js";
