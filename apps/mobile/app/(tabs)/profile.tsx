/**
 * Legacy stub — replaced by `more.tsx`.
 *
 * This file is retained only because the sandbox cannot delete files.
 * The `_layout.tsx` hides it from the tab bar (`href: null`). Profile
 * detail lives at `/profile` (outside the tab group).
 */

import { Redirect } from "expo-router";

export default function ProfileLegacy() {
  return <Redirect href="/(tabs)/more" />;
}
