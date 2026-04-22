import type { NavIconName } from "@/lib/shell/nav-config";

/**
 * Props for {@link NavIcon}.
 */
export interface NavIconProps {
  /** Icon identifier — must match a {@link NavIconName}. */
  name: NavIconName;
  /** Pixel size (height + width). Defaults to 20. */
  size?: number;
  /** Optional CSS class — use Tailwind colour classes (e.g. `text-drs-green-dark`). */
  className?: string;
  /** Decorative icons get `aria-hidden`; label-bearing icons get `aria-label`. */
  title?: string;
}

/**
 * Inline SVG icon registry used by the shell's navigation components.
 *
 * Keeping the SVGs inline (rather than importing from lucide-react) keeps the
 * bundle slim and lets us restyle without chasing a third-party library when
 * the brand guide shifts. Every glyph here is 24×24 with a 2px stroke so they
 * line up regardless of render size.
 *
 * @remarks
 * Glyph names match the `NavIconName` union in `nav-config.ts`. Adding a new
 * icon requires updating both the union and this switch statement — TypeScript
 * exhaustiveness catches drift.
 */
export function NavIcon({ name, size = 20, className, title }: NavIconProps) {
  const ariaProps = title
    ? { role: "img" as const, "aria-label": title }
    : { "aria-hidden": true as const };
  const common = {
    width: size,
    height: size,
    viewBox: "0 0 24 24",
    fill: "none",
    stroke: "currentColor",
    strokeWidth: 2,
    strokeLinecap: "round" as const,
    strokeLinejoin: "round" as const,
    className,
    ...ariaProps,
  };

  switch (name) {
    case "home":
      return (
        <svg {...common}>
          <path d="M3 9.5 12 3l9 6.5V20a1 1 0 0 1-1 1h-5v-6h-6v6H4a1 1 0 0 1-1-1V9.5Z" />
        </svg>
      );
    case "alert-circle":
      return (
        <svg {...common}>
          <circle cx="12" cy="12" r="9" />
          <path d="M12 8v4" />
          <path d="M12 16h.01" />
        </svg>
      );
    case "calendar":
      return (
        <svg {...common}>
          <rect x="3" y="5" width="18" height="16" rx="2" />
          <path d="M3 10h18" />
          <path d="M8 3v4" />
          <path d="M16 3v4" />
        </svg>
      );
    case "chart":
      return (
        <svg {...common}>
          <path d="M4 19V5" />
          <path d="M4 19h16" />
          <path d="M8 16v-5" />
          <path d="M12 16V9" />
          <path d="M16 16v-3" />
        </svg>
      );
    case "users":
      return (
        <svg {...common}>
          <circle cx="9" cy="8" r="3" />
          <path d="M3 20c0-3 2.5-5 6-5s6 2 6 5" />
          <circle cx="17" cy="9" r="2.5" />
          <path d="M21 19c0-2-1.8-3.5-4-3.5" />
        </svg>
      );
    case "settings":
      return (
        <svg {...common}>
          <circle cx="12" cy="12" r="3" />
          <path d="M19.4 15a1.7 1.7 0 0 0 .34 1.87l.07.06a2 2 0 1 1-2.83 2.83l-.06-.07A1.7 1.7 0 0 0 15 19.4a1.7 1.7 0 0 0-1 1.56V21a2 2 0 1 1-4 0v-.1A1.7 1.7 0 0 0 9 19.4a1.7 1.7 0 0 0-1.87.34l-.06.07a2 2 0 1 1-2.83-2.83l.07-.06A1.7 1.7 0 0 0 4.6 15a1.7 1.7 0 0 0-1.56-1H3a2 2 0 1 1 0-4h.1A1.7 1.7 0 0 0 4.6 9a1.7 1.7 0 0 0-.34-1.87l-.07-.06a2 2 0 1 1 2.83-2.83l.06.07A1.7 1.7 0 0 0 9 4.6a1.7 1.7 0 0 0 1-1.56V3a2 2 0 1 1 4 0v.1A1.7 1.7 0 0 0 15 4.6a1.7 1.7 0 0 0 1.87-.34l.06-.07a2 2 0 1 1 2.83 2.83l-.07.06A1.7 1.7 0 0 0 19.4 9c.17.66.76 1.14 1.5 1.14H21a2 2 0 1 1 0 4h-.1a1.7 1.7 0 0 0-1.5.86Z" />
        </svg>
      );
    case "building":
      return (
        <svg {...common}>
          <rect x="4" y="3" width="16" height="18" rx="1" />
          <path d="M9 8h.01" />
          <path d="M15 8h.01" />
          <path d="M9 12h.01" />
          <path d="M15 12h.01" />
          <path d="M10 21v-4h4v4" />
        </svg>
      );
    case "layers":
      return (
        <svg {...common}>
          <path d="m12 3 9 5-9 5-9-5 9-5Z" />
          <path d="m3 14 9 5 9-5" />
        </svg>
      );
    case "map-pin":
      return (
        <svg {...common}>
          <path d="M12 21s-7-6.5-7-12a7 7 0 1 1 14 0c0 5.5-7 12-7 12Z" />
          <circle cx="12" cy="9" r="2.5" />
        </svg>
      );
    case "zap":
      return (
        <svg {...common}>
          <path d="M13 2 4 14h7l-1 8 9-12h-7l1-8Z" />
        </svg>
      );
    case "file-text":
      return (
        <svg {...common}>
          <path d="M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8Z" />
          <path d="M14 3v5h5" />
          <path d="M9 13h6" />
          <path d="M9 17h6" />
        </svg>
      );
    case "bell":
      return (
        <svg {...common}>
          <path d="M6 8a6 6 0 1 1 12 0c0 5 2 7 2 7H4s2-2 2-7Z" />
          <path d="M10 19a2 2 0 0 0 4 0" />
        </svg>
      );
    case "shield":
      return (
        <svg {...common}>
          <path d="M12 22s8-4 8-11V5l-8-3-8 3v6c0 7 8 11 8 11Z" />
        </svg>
      );
    case "wrench":
      return (
        <svg {...common}>
          <path d="M14.7 6.3a4 4 0 0 1 5 5L16 15l4 4-2 2-4-4-3.7 3.7a4 4 0 0 1-5-5L9 12 5 8l2-2 4 4 3.7-3.7Z" />
        </svg>
      );
    case "inbox":
      return (
        <svg {...common}>
          <path d="M22 12h-6l-2 3h-4l-2-3H2" />
          <path d="M5 5h14l3 7v7a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2v-7Z" />
        </svg>
      );
    case "check-circle":
      return (
        <svg {...common}>
          <circle cx="12" cy="12" r="9" />
          <path d="m8 12 3 3 5-6" />
        </svg>
      );
    default: {
      // Exhaustiveness check — if a new NavIconName is added without a case,
      // TypeScript complains here.
      const _never: never = name;
      return null;
    }
  }
}
