import * as Font from "expo-font";

/**
 * Lazily load the Berthold Akzidenz Grotesk substitute (Be Vietnam Pro from
 * Google Fonts). Called once from the splash screen. If loading fails we
 * silently fall back to the system font — typography regresses, but the app
 * keeps working.
 *
 * @returns `true` once the fonts are registered (or silently skipped).
 */
export async function loadBrandFonts(): Promise<boolean> {
  try {
    await Font.loadAsync({
      "BeVietnamPro-Regular": require("../../assets/fonts/BeVietnamPro-Regular.ttf"),
      "BeVietnamPro-Medium": require("../../assets/fonts/BeVietnamPro-Medium.ttf"),
      "BeVietnamPro-Bold": require("../../assets/fonts/BeVietnamPro-Bold.ttf"),
    });
    return true;
  } catch {
    return false;
  }
}
