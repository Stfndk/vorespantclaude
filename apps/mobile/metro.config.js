// Learn more: https://docs.expo.dev/guides/customizing-metro
//
// Vores Pant tweaks:
//   1. Strip any file under `**/_dev/**` from the bundle when APP_ENV === 'production'.
//      We keep debug-only routes (e.g. `app/_dev/ping`) available in dev + preview
//      builds but never in what ships to the App Store / Play Store.
//   2. Keep the default Expo transformer + resolver otherwise.

const { getDefaultConfig } = require("expo/metro-config");
const path = require("path");

const config = getDefaultConfig(__dirname);

const isProduction = process.env.APP_ENV === "production";

if (isProduction) {
  const originalBlockList = config.resolver.blockList;
  // Match any path segment called `_dev` anywhere under the project.
  const DEV_ONLY = /.*\/(_dev)\/.*/;

  config.resolver.blockList = originalBlockList
    ? Array.isArray(originalBlockList)
      ? [...originalBlockList, DEV_ONLY]
      : [originalBlockList, DEV_ONLY]
    : DEV_ONLY;
}

// Make sure `expo-router` sees the correct project root when the metro
// config moves (kept explicit so future contributors don't have to debug
// "cannot find entry" errors).
config.resolver.sourceExts.push("mjs", "cjs");
config.projectRoot = path.resolve(__dirname);

module.exports = config;
