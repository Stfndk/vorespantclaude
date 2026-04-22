# Mobile design system — DRS tokens + component library

## Source of truth

The single source of truth for all colour, typography, radius, and spacing
decisions is `UI/designs/design-system.css` (the portal's token file).

The mobile app mirrors these tokens into `constants/theme.ts` as a plain JS
object because React Native has no CSS-variable runtime. Every change to the
web token file must be mirrored here — keep the diffs small and PR them
together so the platforms never drift.

## Token layout

```ts
import { Colors, Radii, Spacing, Type, Shadows, Theme } from "@/constants/theme";
```

- `Colors` — DRS primitives (`drsGreen`, `drsGreenDark`, …) plus semantic
  aliases (`brandPrimary`, `surfaceBase`, `error`, …).
- `Radii` — `sm (4)`, `md (8)`, `drs (11)`, `lg (16)`, `full (9999)`.
  The `drs` value is the brand signature radius — use it for CTAs and cards.
- `Spacing` — 8 px scale: `xs (4)`, `sm (8)`, `md (16)`, `lg (24)`, `xl (32)`,
  `xxl (48)`.
- `Type` — font-family map + `display / title / body / bodyBold / caption / label`
  presets carrying both font size and line-height.
- `Shadows` — cross-platform shadow tokens (`sm`, `md`, `lg`). On Android
  these compile down to `elevation`; on iOS they emit `shadowColor/Offset/
  Opacity/Radius`. Spread both — RN picks the right set per platform.

## Component inventory

| Component | When to use |
|-----------|-------------|
| `Button` | All pressable actions. Variants: `primary` / `secondary` / `ghost` / `danger`. |
| `Card` | Layout panel. `elevation="flat"` for nested cards, `raised` (default) for top-level. |
| `KpiCard` | Numeric tile with trend indicator. Mirrors the web portal's `StatCard`. |
| `SlaProgressBar` | SLA or quota progress with amber/red thresholds. |
| `Badge` | Inline status marker — chip-sized. |
| `Highlight` | DRS "pill" call-out — brand coloured block for action tiles. |
| `AppBar` | Top app bar on detail screens. Left chevron + title/subtitle + right actions slot. |
| `ListItem` | Tappable row for list screens. Leading slot, title, subtitle, trailing slot. |
| `FormField` | Labelled `TextInput` with error + helper support. |
| `Modal` | Bottom-sheet modal for confirmations and inline forms. |
| `Toast` | Non-blocking notifications via `useToast().show({ … })`. Wrap above the tree with `<ToastProvider>`. |
| `Avatar` | Circular initials — no network image (privacy + offline). |
| `EmptyState` | Zero-state / error panel. |
| `SkeletonLoader` | Animated placeholder block for async data. |

Everything is exported from `@/components/ui` — import from the barrel,
never from the individual files.

## Accessibility

- Minimum hit target is 44×44 on iOS and 48×48 on Android — the `Button`
  `sm` size is the smallest allowed.
- Every interactive component sets `accessibilityRole` and, where the label
  text isn't sufficient, takes an `accessibilityLabel` prop.
- Colour combinations are WCAG AA compliant — verified manually against the
  DRS palette. If you need a new colour, run the Stark / axe contrast
  checker before introducing it.

## Dev showcase

Navigate to `/_dev/showcase` in a dev build to render every component in
every state. Use this page as the design-QA reference when reviewing
pixel-parity with `UI/designs/SCR-*.html`.

The showcase is compiled into the dev bundle only — see the
`metro.config.js` / path-strip pattern in TASK-007 (release pipeline).

## Font loading

Be Vietnam Pro is our Google Fonts substitute for Berthold Akzidenz Grotesk.
`lib/fonts/load-fonts.ts` loads the three weights lazily from
`assets/fonts/BeVietnamPro-{Regular,Medium,Bold}.ttf`. If the TTFs are
missing, the loader silently falls back to the system font — typography
regresses but the app keeps working.
