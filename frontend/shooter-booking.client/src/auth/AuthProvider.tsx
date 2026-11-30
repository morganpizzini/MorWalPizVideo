import { createContext, useContext, useEffect, useMemo, useState, type ReactNode } from "react";
import { getPublicAccountSession, loginPublicAccount, logoutPublicAccount } from "@morwalpizvideo/services";
import type { PublicAccountLoginRequest, PublicAccountSession } from "@morwalpizvideo/models";

interface AuthValue {
  session: PublicAccountSession;
  loading: boolean;
  error: string | null;
  refresh: () => Promise<boolean>;
  login: (request: PublicAccountLoginRequest) => Promise<PublicAccountSession>;
  logout: () => Promise<void>;
  updateSession: (session: PublicAccountSession) => void;
}
const anonymous: PublicAccountSession = { authenticated: false };
const AuthContext = createContext<AuthValue | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const [session, setSession] = useState(anonymous);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const refresh = async () => {
    try {
      const next = await getPublicAccountSession();
      setSession(next);
      setError(null);
      return next.authenticated;
    } catch (requestError) {
      setSession(anonymous);
      setError(requestError instanceof Error ? requestError.message : "Session unavailable.");
      return false;
    } finally {
      setLoading(false);
    }
  };
  useEffect(() => { void refresh(); }, []);
  const value = useMemo<AuthValue>(() => ({
    session, loading, error, refresh,
    login: async (request) => {
      const next = await loginPublicAccount(request);
      setSession(next);
      setLoading(false);
      return next;
    },
    logout: async () => {
      await logoutPublicAccount();
      setSession(anonymous);
    },
    updateSession: setSession,
  }), [session, loading, error]);
  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}
export function useBookingAuth() {
  const context = useContext(AuthContext);
  if (!context) throw new Error("useBookingAuth must be used within AuthProvider");
  return context;
}
