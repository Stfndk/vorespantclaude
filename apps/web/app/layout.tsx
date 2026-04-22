import type { Metadata } from "next";
import "../styles/globals.css";
import { AppProviders } from "@/lib/providers";

export const metadata: Metadata = {
  title: "Vores Pant",
  description: "Dansk Retursystem — store operations portal",
};

export default function RootLayout({ children }: { children: React.ReactNode }) {
  return (
    <html lang="da">
      <body>
        <AppProviders>{children}</AppProviders>
      </body>
    </html>
  );
}
