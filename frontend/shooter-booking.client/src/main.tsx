import "@morwalpizvideo/services/account-mail-link";
import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { AppearanceProvider, initializeAppearance } from "@morwalpiz/layout";
import "@morwalpiz/layout/theme";
import { createBrowserRouter } from "react-router";
import { RouterProvider } from "react-router/dom";
import { accountApiService } from "@morwalpizvideo/services";
import { AuthProvider } from "./auth/AuthProvider";
import { routes } from "./routes/config";
import "./main.scss";

initializeAppearance();
accountApiService.setUnauthorizedHandler(() => {
  if (window.location.pathname.startsWith("/account/")) return;
  window.location.replace(`/account/login?returnUrl=${encodeURIComponent(window.location.pathname + window.location.search)}`);
});

createRoot(document.getElementById("root")!).render(
  <StrictMode><AppearanceProvider><AuthProvider><RouterProvider router={createBrowserRouter(routes)} /></AuthProvider></AppearanceProvider></StrictMode>,
);
