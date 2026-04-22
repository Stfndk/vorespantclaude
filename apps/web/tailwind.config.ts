import type { Config } from "tailwindcss";

/**
 * DRS brand palette — tokens mirrored from UI/designs/design-system.css.
 * Do not invent colours; add new tokens to the brand file first.
 */
export default {
  content: [
    "./app/**/*.{ts,tsx}",
    "./components/**/*.{ts,tsx}",
    "./src/**/*.{ts,tsx}",
  ],
  theme: {
    extend: {
      colors: {
        "drs-green":      "#93c24c",
        "drs-green-dark": "#2b6b32",
        "drs-blue":       "#009fe3",
        "drs-gray":       "#575756",
        "drs-gray-light": "#b0b0b0",
        "drs-navy":       "#253783",
        "drs-purple":     "#7f1f7d",
        "drs-orange":     "#f47e1f",
        "drs-yellow":     "#f4c83f",
      },
      fontFamily: {
        display: ["Berthold Akzidenz Grotesk", "Helvetica Neue", "Arial", "sans-serif"],
        body:    ["Berthold Akzidenz Grotesk", "Helvetica Neue", "Arial", "sans-serif"],
      },
      borderRadius: {
        drs: "11px",
      },
    },
  },
  plugins: [],
} satisfies Config;
