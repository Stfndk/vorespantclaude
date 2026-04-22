/**
 * Legacy stub — replaced by `alarms.tsx`.
 *
 * This file is retained only because the sandbox cannot delete files.
 * The `_layout.tsx` hides it from the tab bar (`href: null`). Any old
 * deep link into `/(tabs)/rvm` is bounced to the alarms list.
 */

import { Redirect } from "expo-router";

export default function RvmLegacy() {
  return <Redirect href="/(tabs)/alarms" />;
}
