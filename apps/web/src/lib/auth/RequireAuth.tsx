"use client";

import { useRouter, usePathname, useSearchParams } from "next/navigation";
import { useEffect, type ReactNode } from "react";
import { useActiveAccount, useTokenClaims } from "./use-auth";
import { isOnboarded, type TokenClaims } from "./token-claims";

/**
 * Props for {@link RequireAuth}.
 */
export interface RequireAuthProps {
  /**
   * Required app roles. A user passes the check if they have **any** of the
   * listed roles. Leave empty to allow any signed-in user.
   *
   * @example `<RequireAuth roles={["KS", "TSG"]}>`
   */
  roles?: readonly string[];
  /**
   * Custom predicate evaluated against the decoded token claims. Runs after
   * the baseline sign-in + onboarding checks but before `roles` — if this
   * returns `false`, the user is redirected to `/onboarding-required`.
   *
   * Useful for section checks that don't map cleanly to a flat role list
   * (e.g. `/regional/**` accepts Distriktchef and Hovedkontor store-domain
   * roles).
   */
  predicate?: (claims: TokenClaims) => boolean;
  /**
   * Optional custom fallback when unauthorised. Defaults to redirecting to
   * `/login?returnUrl=<current>`.
   */
  fallback?: ReactNode;
  children: ReactNode;
}

/**
 * Client-side route guard. Renders nothing while deciding, then either renders
 * `children` (user passes) or redirects to `/login` / `/onboarding-required`.
 *
 * ### Decision flow
 *
 * 1. No signed-in account → redirect to `/login?returnUrl=<current path>`.
 * 2. Signed in but claims missing required context → redirect to
 *    `/onboarding-required`.
 * 3. Signed in but `predicate` returns false → redirect to
 *    `/onboarding-required`.
 * 4. Signed in but does not have any of the required roles → redirect to
 *    `/onboarding-required`.
 * 5. Otherwise → render children.
 *
 * ### Server-side check still applies
 *
 * This guard is a UX convenience — a malicious user can delete the component
 * and still hit the page. The authoritative enforcement is at APIM (JWT
 * validation) and in the backend auth middleware (COMP-005 TASK-003). If both
 * those are green, bypassing this guard yields an empty page and a 403 on the
 * first API call.
 */
export function RequireAuth({
  roles = [],
  predicate,
  fallback = null,
  children,
}: RequireAuthProps) {
  const account = useActiveAccount();
  const claims = useTokenClaims();
  const router = useRouter();
  const pathname = usePathname();
  const search = useSearchParams();

  const notSignedIn = account === null;
  const missingOnboarding = account !== null && claims !== null && !isOnboarded(claims);
  const rolesOk =
    roles.length === 0 ||
    (claims?.roles ?? []).some((r) => roles.includes(r));
  const missingRole = account !== null && claims !== null && isOnboarded(claims) && !rolesOk;
  const predicateOk =
    !predicate || (claims !== null && predicate(claims));
  const missingPredicate =
    account !== null && claims !== null && isOnboarded(claims) && !predicateOk;

  useEffect(() => {
    if (notSignedIn) {
      const currentUrl = pathname + (search?.toString() ? `?${search.toString()}` : "");
      const returnUrl = encodeURIComponent(currentUrl);
      router.replace(`/login?returnUrl=${returnUrl}`);
      return;
    }
    if (missingOnboarding || missingRole || missingPredicate) {
      router.replace("/onboarding-required");
    }
  }, [
    notSignedIn,
    missingOnboarding,
    missingRole,
    missingPredicate,
    pathname,
    search,
    router,
  ]);

  if (notSignedIn || missingOnboarding || missingRole || missingPredicate) {
    return <>{fallback}</>;
  }

  return <>{children}</>;
}
