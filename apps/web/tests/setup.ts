/**
 * Vitest global setup — adds Testing Library matchers and a few polyfills
 * JSDOM doesn't ship (TextEncoder, matchMedia) that React's dev-time warnings
 * poke at.
 */
import "@testing-library/jest-dom/vitest";
import { vi } from "vitest";

// JSDOM doesn't implement matchMedia; a few Tailwind-based components read it.
if (typeof window !== "undefined" && !window.matchMedia) {
  window.matchMedia = vi.fn().mockImplementation((query: string) => ({
    matches: false,
    media: query,
    onchange: null,
    addListener: vi.fn(),
    removeListener: vi.fn(),
    addEventListener: vi.fn(),
    removeEventListener: vi.fn(),
    dispatchEvent: vi.fn(),
  }));
}

// scrollIntoView is used by a few a11y affordances; JSDOM throws otherwise.
if (typeof window !== "undefined" && !Element.prototype.scrollIntoView) {
  Element.prototype.scrollIntoView = vi.fn();
}
