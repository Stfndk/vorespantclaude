# @vorespant/mobile

Expo (React Native) client for the Vores Pant store persona apps.

## Scaffold notes
- Auth: token stored in `expo-secure-store`, mediated via Zustand store in `stores/auth.store.ts`.
- Routing: Expo Router with two groups — `(auth)` for unauthenticated screens and `(tabs)` for the main app shell. `_layout.tsx` bounces users between them based on token presence.
- API: thin fetch wrapper in `lib/api/client.ts`. Base URL comes from `expo.extra.apiBaseUrl` in `app.json`.
- Design tokens: `constants/theme.ts` mirrors `UI/designs/design-system.css` (DRS brand).

All upstream data is served by the backend API — when DIS is stubbed, the mobile app transparently shows sample data.

## Run locally

```bash
cd apps/mobile
npm install
npm run start
```
