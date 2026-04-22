import { Stack } from "expo-router";

/**
 * Auth group layout. All routes inside `(auth)` render without the tabs
 * chrome and are reachable only when the user is signed out or is mid-flow
 * (MFA challenge). Transitions default to fade so the green splash blends
 * into the login hero.
 */
export default function AuthLayout() {
  return (
    <Stack
      screenOptions={{
        headerShown: false,
        animation: "fade",
      }}
    />
  );
}
