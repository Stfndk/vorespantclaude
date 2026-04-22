import { defineConfig } from "vitest/config";
import path from "node:path";

/**
 * Vitest config for the web app. JSDOM environment so React Testing Library
 * can render components into a simulated DOM; `setupFiles` pulls in
 * `@testing-library/jest-dom` matchers and any global polyfills.
 *
 * The `@/*` alias mirrors `tsconfig.json` so the test suite resolves imports
 * the same way the Next.js compiler does.
 */
export default defineConfig({
  test: {
    environment: "jsdom",
    globals: true,
    setupFiles: ["./tests/setup.ts"],
    include: ["tests/**/*.{test,spec}.{ts,tsx}"],
  },
  resolve: {
    alias: [
      { find: /^@\/(.*)$/, replacement: path.resolve(__dirname, "src/$1") },
    ],
  },
});
