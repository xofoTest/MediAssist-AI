import type { Metadata } from "next";
import type { ReactNode } from "react";
import "./globals.css";

export const metadata: Metadata = {
  title: "MediAssist AI — Clearer health information",
  description:
    "Get compassionate general health information, explore symptom check-ins, and keep your health conversations together."
};

export default function RootLayout({ children }: Readonly<{ children: ReactNode }>) {
  return (
    <html lang="en">
      <body className="app-font">{children}</body>
    </html>
  );
}
