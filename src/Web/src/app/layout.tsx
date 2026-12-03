import type { Metadata } from "next";
import "./globals.css";

export const metadata: Metadata = {
  title: "RIQSIY SUNAT — Plataforma Contable Multi-Empresa",
  description: "Gestión tributaria multi-empresa para SIRE, Comprobantes, Buzón SOL y SPOT.",
};

export default function RootLayout({ children }: { children: React.ReactNode }) {
  return (
    <html lang="es">
      <body className="min-h-screen bg-[#FAFAFA] text-gray-900 antialiased">{children}</body>
    </html>
  );
}
