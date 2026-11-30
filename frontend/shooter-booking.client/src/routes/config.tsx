import type { RouteObject } from "react-router";
import AppShell from "../layouts/AppShell";

export const routes: RouteObject[] = [
  { path: "/account/login", lazy: async () => ({ Component: (await import("./AccountLogin")).default }) },
  { path: "/account/register", lazy: async () => ({ Component: (await import("./AccountRegister")).default }) },
  ...["forgot-password", "reset-password", "check-email", "confirm-email"].map(path => ({
    path: `/account/${path}`,
    lazy: async () => ({ Component: (await import("./AccountMail")).default }),
  })),
  {
    path: "/",
    element: <AppShell />,
    children: [
      { index: true, lazy: async () => ({ Component: (await import("./Dashboard")).default, loader: (await import("./Dashboard")).loader }) },
      { path: "ranges", lazy: async () => ({ Component: (await import("./Ranges")).default }) },
      { path: "lodging", lazy: async () => ({ Component: (await import("./Places")).default }) },
      { path: "food", lazy: async () => ({ Component: (await import("./Places")).default }) },
      { path: "rides", lazy: async () => ({ Component: (await import("./Rides")).default }) },
      { path: "account/profile", lazy: async () => ({ Component: (await import("./AccountProfile")).default }) },
    ],
  },
];
