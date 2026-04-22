/**
 * Legacy stub — replaced by `pickups.tsx`.
 *
 * This file is retained only because the sandbox cannot delete files.
 * The `_layout.tsx` hides it from the tab bar (`href: null`) and the
 * Today screen links to `/pickups/[id]` directly. If you hit this page,
 * something routed here by mistake.
 */

import { Redirect } from "expo-router";

export default function VisitsLegacy() {
  return <Redirect href="/(tabs)/pickups" />;
}
