"use client";

import { useState, type ReactNode } from "react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { AuthProvider } from "@/lib/auth/AuthProvider";
import type { Persona } from "@/lib/auth/personas";

/**
 * App-wide client providers: MSAL → React Query → children.
 *
 * Ordering matters: React Query's mutations (e.g. `useMarkRead`) call into
 * the MSAL-backed `useAcquireAccessToken` hook, so MSAL must mount first.
 * Otherwise `useMsal()` throws on first access.
 *
 * ### Persona
 *
 * Everything rendered under a `(store)`, `(hq)`, or `(regional)` route group
 * runs against the External ID tenant; `(drs)` runs against the workforce
 * tenant. The default persona is `"store"` because the public landing page
 * + marketing surfaces are External ID. Route groups that need a different
 * persona wrap their subtree in `<AuthProvider persona="staff">` directly.
 *
 * `useState(() => new QueryClient())` pins the QueryClient to the React
 * tree's lifetime rather than the module's — prevents a stale client
 * surviving across Fast Refresh in development and across SSR streams in
 * production.
 */
export interface AppProvidersProps {
  /**
   * Optional persona override for the auth provider.
   *
   * @defaultValue `"store"`
   */
  persona?: Persona;
  children: ReactNode;
}

export function AppProviders({ persona = "store", children }: AppProvidersProps) {
  const [client] = useState(
    () =>
      new QueryClient({
        defaultOptions: {
          queries: {
            // 30 s of "fresh" keeps the inbox smooth when flipping filter chips
            // without hammering the API. The unread-count query explicitly
            // overrides this with a refetchInterval for the nav badge.
            staleTime: 30_000,
            // Retry once on transient 5xx; 4xx we surface immediately so the
            // proxy's 401 redirect fires without a three-second delay.
            retry: (failureCount, error) => {
              const status = (error as { status?: number })?.status;
              if (status && status >= 400 && status < 500) return false;
              return failureCount < 1;
            },
            refetchOnWindowFocus: false,
          },
          mutations: {
            retry: 0,
          },
        },
      }),
  );

  return (
    <AuthProvider persona={persona}>
      <QueryClientProvider client={client}>{children}</QueryClientProvider>
    </AuthProvider>
  );
}
