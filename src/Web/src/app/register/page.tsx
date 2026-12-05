"use client";

import Image from "next/image";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState, type FormEvent } from "react";
import { ApiError, apiRequest, setAccessToken } from "@/lib/api-client";
import type { AuthResponse } from "@/lib/types";

export default function RegisterPage() {
  const router = useRouter();
  const [nombreEstudio, setNombreEstudio] = useState("");
  const [nombres, setNombres] = useState("");
  const [apellidos, setApellidos] = useState("");
  const [email, setEmail] = useState("");
  const [telefono, setTelefono] = useState("");
  const [password, setPassword] = useState("");
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function handleSubmit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    setError(null);
    setLoading(true);

    try {
      const data = await apiRequest<AuthResponse>("/api/v1/auth/register", {
        method: "POST",
        body: JSON.stringify({
          nombreEstudio,
          nombres,
          apellidos,
          email,
          telefono: telefono || undefined,
          password,
        }),
      });

      if (data?.accessToken) {
        setAccessToken(data.accessToken);
        router.replace("/dashboard");
      }
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "No pudimos crear tu cuenta en este momento.");
    } finally {
      setLoading(false);
    }
  }

  return (
    <div className="flex min-h-screen items-center justify-center bg-[#FAFAFA] px-4 py-8 sm:py-12">
      <div className="w-full max-w-lg rounded-2xl border border-gray-200/80 bg-white p-5 shadow-sm sm:p-8">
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
            <h1 className="text-lg font-semibold tracking-tight text-gray-900">Crear cuenta</h1>
            <p className="text-sm text-gray-500">Prueba gratuita por 15 días · 3 empresas · 100 créditos incluidos</p>
          </div>
        </div>

        {error && (
          <div className="mb-5 rounded-xl bg-red-50 px-4 py-3 text-sm text-red-700" role="alert">
            {error}
          </div>
        )}

        <form onSubmit={(e) => void handleSubmit(e)} className="space-y-4">
          <div>
            <label htmlFor="estudio" className="mb-1.5 block text-sm font-medium text-gray-700">
              Nombre del estudio o empresa
            </label>
            <input
              id="estudio"
              type="text"
              required
              value={nombreEstudio}
              onChange={(e) => setNombreEstudio(e.target.value)}
              placeholder="Estudio Contable Riqsiy S.A.C."
              className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3.5 py-2 text-sm outline-none focus:border-blue-600"
            />
          </div>

          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <div>
              <label htmlFor="nombres" className="mb-1.5 block text-sm font-medium text-gray-700">
                Nombres
              </label>
              <input
                id="nombres"
                type="text"
                required
                value={nombres}
                onChange={(e) => setNombres(e.target.value)}
                className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3.5 py-2 text-sm outline-none focus:border-blue-600"
              />
            </div>
            <div>
              <label htmlFor="apellidos" className="mb-1.5 block text-sm font-medium text-gray-700">
                Apellidos
              </label>
              <input
                id="apellidos"
                type="text"
                required
                value={apellidos}
                onChange={(e) => setApellidos(e.target.value)}
                className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3.5 py-2 text-sm outline-none focus:border-blue-600"
              />
            </div>
          </div>

          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <div>
              <label htmlFor="email" className="mb-1.5 block text-sm font-medium text-gray-700">
                Correo electrónico
              </label>
              <input
                id="email"
                type="email"
                required
                value={email}
                onChange={(e) => setEmail(e.target.value)}
                className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3.5 py-2 text-sm outline-none focus:border-blue-600"
              />
            </div>
            <div>
              <label htmlFor="telefono" className="mb-1.5 block text-sm font-medium text-gray-700">
                Teléfono (opcional)
              </label>
              <input
                id="telefono"
                type="tel"
                value={telefono}
                onChange={(e) => setTelefono(e.target.value)}
                placeholder="999 888 777"
                className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3.5 py-2 text-sm tabular-nums outline-none focus:border-blue-600"
              />
            </div>
          </div>

          <div>
            <label htmlFor="password" className="mb-1.5 block text-sm font-medium text-gray-700">
              Contraseña
            </label>
            <input
              id="password"
              type="password"
              required
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              placeholder="Mín. 8 caracteres, mayúscula, número y símbolo"
              className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3.5 py-2 text-sm outline-none focus:border-blue-600"
            />
          </div>

          <button
            type="submit"
            disabled={loading}
            className="min-h-[44px] w-full rounded-xl bg-blue-600 px-4 py-2.5 text-sm font-semibold text-white transition hover:bg-blue-700 disabled:opacity-60"
          >
            {loading ? "Creando cuenta..." : "Crear cuenta"}
          </button>
        </form>

        <p className="mt-6 text-center text-sm text-gray-500">
          ¿Ya tienes una cuenta?{" "}
          <Link href="/login" className="font-medium text-blue-600 hover:text-blue-700">
            Iniciar sesión
          </Link>
        </p>
      </div>
    </div>
  );
}
