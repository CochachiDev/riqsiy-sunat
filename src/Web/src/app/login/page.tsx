"use client";

import Image from "next/image";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useRef, useState, type FormEvent } from "react";
import { CheckCircle2, Play, ShieldCheck, Sparkles } from "lucide-react";
import { ApiError, apiRequest, setAccessToken } from "@/lib/api-client";
import type { AuthResponse } from "@/lib/types";

export default function LoginPage() {
  const router = useRouter();
  const desktopVideoRef = useRef<HTMLVideoElement | null>(null);
  const mobileVideoRef = useRef<HTMLVideoElement | null>(null);
  const [desktopStarted, setDesktopStarted] = useState(false);
  const [mobileStarted, setMobileStarted] = useState(false);
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  function handlePlayDesktop() {
    setDesktopStarted(true);
    const el = desktopVideoRef.current;
    if (el) {
      el.currentTime = 0;
      void el.play();
    }
  }

  function handlePlayMobile() {
    setMobileStarted(true);
    const el = mobileVideoRef.current;
    if (el) {
      el.currentTime = 0;
      void el.play();
    }
  }

  async function handleSubmit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    setError(null);
    setLoading(true);

    try {
      const data = await apiRequest<AuthResponse>("/api/v1/auth/login", {
        method: "POST",
        body: JSON.stringify({ email, password }),
      });

      if (data?.accessToken) {
        setAccessToken(data.accessToken);
        router.replace("/dashboard");
      } else {
        setError("No se pudo iniciar sesión. Verifica tus datos.");
      }
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "No pudimos conectarnos con el servicio.");
    } finally {
      setLoading(false);
    }
  }

  return (
    <div className="flex min-h-screen items-center justify-center bg-[#FAFAFA] px-4 py-8 sm:py-10 lg:px-8">
      <div className="grid w-full max-w-5xl grid-cols-1 items-center gap-8 lg:grid-cols-12">
        {/* Columna izquierda en escritorio / debajo en móvil: Presentación y Video Demo adaptativo */}
        <section className="order-2 space-y-5 lg:order-1 lg:col-span-7">
          <div className="inline-flex items-center gap-1.5 rounded-full bg-blue-50 px-3 py-1 text-xs font-semibold text-blue-700">
            <Sparkles className="h-3.5 w-3.5" />
            Plataforma Contable Multi-Empresa · SUNAT Perú
          </div>

          <div className="space-y-2">
            <h2 className="text-xl font-semibold tracking-tight text-gray-900 sm:text-3xl">
              Automatiza SIRE, Comprobantes, Buzón SOL y SPOT desde un solo lugar.
            </h2>
            <p className="text-sm leading-relaxed text-gray-500">
              Centraliza tus empresas con Clave SOL cifrada AES-256 y deja de entrar RUC por RUC cada mes.
            </p>
          </div>

          {/* Video Horizontal 16:9 para Tablet / Escritorio (>= md) */}
          <div className="relative hidden overflow-hidden rounded-2xl border border-gray-200/80 bg-gray-950 shadow-sm md:block">
            <video
              ref={desktopVideoRef}
              src="/video/riqsiy-sunat-demo.mp4"
              poster="/video/riqsiy-sunat-poster.jpg"
              controls={desktopStarted}
              playsInline
              preload="metadata"
              onPlay={() => setDesktopStarted(true)}
              className="aspect-video w-full object-cover"
            />
            {!desktopStarted && (
              <button
                type="button"
                onClick={handlePlayDesktop}
                aria-label="Reproducir video de demostración de RIQSIY SUNAT"
                className="group absolute inset-0 flex flex-col items-center justify-center gap-3 bg-gray-950/35 transition hover:bg-gray-950/45"
              >
                <span className="flex h-16 w-16 items-center justify-center rounded-full bg-white text-blue-600 shadow-lg transition group-hover:scale-105">
                  <Play className="ml-1 h-7 w-7 fill-blue-600" />
                </span>
                <span className="rounded-full bg-gray-950/75 px-3.5 py-1.5 text-xs font-semibold text-white backdrop-blur-xs">
                  Ver cómo funciona · 1 min (con audio)
                </span>
              </button>
            )}
          </div>

          {/* Video Vertical 9:16 exclusivo para Celular (< md) */}
          <div className="relative mx-auto w-full max-w-[300px] overflow-hidden rounded-2xl border border-gray-200/80 bg-gray-950 shadow-sm md:hidden">
            <video
              ref={mobileVideoRef}
              src="/video/riqsiy-sunat-mobile.mp4"
              poster="/video/riqsiy-sunat-mobile-poster.jpg"
              controls={mobileStarted}
              playsInline
              preload="metadata"
              onPlay={() => setMobileStarted(true)}
              className="aspect-[9/16] w-full object-cover"
            />
            {!mobileStarted && (
              <button
                type="button"
                onClick={handlePlayMobile}
                aria-label="Reproducir video vertical de demostración de RIQSIY SUNAT"
                className="group absolute inset-0 flex flex-col items-center justify-center gap-3 bg-gray-950/35 transition hover:bg-gray-950/45"
              >
                <span className="flex h-16 w-16 items-center justify-center rounded-full bg-white text-blue-600 shadow-lg transition group-hover:scale-105">
                  <Play className="ml-1 h-7 w-7 fill-blue-600" />
                </span>
                <span className="rounded-full bg-gray-950/80 px-3.5 py-1.5 text-xs font-semibold text-white backdrop-blur-xs">
                  Ver demo móvil · 42 s (con audio)
                </span>
              </button>
            )}
          </div>

          <div className="flex flex-wrap items-center gap-x-5 gap-y-2 text-xs font-medium text-gray-600">
            <span className="inline-flex items-center gap-1.5">
              <ShieldCheck className="h-4 w-4 shrink-0 text-blue-600" />
              Bóveda cifrada AES-256
            </span>
            <span className="inline-flex items-center gap-1.5">
              <CheckCircle2 className="h-4 w-4 shrink-0 text-emerald-600" />
              Prueba gratis 15 días · 3 empresas · 100 créditos
            </span>
          </div>
        </section>

        {/* Columna derecha en escritorio / arriba en móvil: Formulario de Inicio de Sesión */}
        <div className="order-1 w-full rounded-2xl border border-gray-200/80 bg-white p-6 shadow-sm sm:p-8 lg:order-2 lg:col-span-5">
          <div className="mb-7 flex items-center gap-3">
            <Image
              src="/riqsiy-logo.png"
              alt="RIQSIY SUNAT"
              width={40}
              height={40}
              priority
              className="h-10 w-10 shrink-0 object-contain"
            />
            <div>
              <h1 className="text-lg font-semibold tracking-tight text-gray-900">RIQSIY SUNAT</h1>
              <p className="text-sm text-gray-500">Ingresa a tu espacio tributario</p>
            </div>
          </div>

          {error && (
            <div className="mb-5 rounded-xl bg-red-50 px-4 py-3 text-sm text-red-700" role="alert">
              {error}
            </div>
          )}

          <form onSubmit={(e) => void handleSubmit(e)} className="space-y-4">
            <div>
              <label htmlFor="email" className="mb-1.5 block text-sm font-medium text-gray-700">
                Correo electrónico
              </label>
              <input
                id="email"
                type="email"
                required
                autoComplete="email"
                value={email}
                onChange={(e) => setEmail(e.target.value)}
                placeholder="contador@estudio.pe"
                className="min-h-[44px] w-full rounded-xl border border-gray-200 bg-white px-3.5 py-2 text-sm text-gray-900 outline-none transition focus:border-blue-600"
              />
            </div>

            <div>
              <label htmlFor="password" className="mb-1.5 block text-sm font-medium text-gray-700">
                Contraseña
              </label>
              <input
                id="password"
                type="password"
                required
                autoComplete="current-password"
                value={password}
                onChange={(e) => setPassword(e.target.value)}
                placeholder="••••••••"
                className="min-h-[44px] w-full rounded-xl border border-gray-200 bg-white px-3.5 py-2 text-sm text-gray-900 outline-none transition focus:border-blue-600"
              />
            </div>

            <button
              type="submit"
              disabled={loading}
              className="min-h-[44px] w-full rounded-xl bg-blue-600 px-4 py-2.5 text-sm font-semibold text-white transition hover:bg-blue-700 disabled:opacity-60"
            >
              {loading ? "Ingresando..." : "Iniciar sesión"}
            </button>
          </form>

          <p className="mt-6 text-center text-sm text-gray-500">
            ¿Aún no tienes una cuenta?{" "}
            <Link href="/register" className="font-medium text-blue-600 hover:text-blue-700">
              Crear cuenta gratis
            </Link>
          </p>
        </div>
      </div>
    </div>
  );
}
