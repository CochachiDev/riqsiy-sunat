"use client";

import Link from "next/link";
import { useEffect, useState } from "react";
import { ArrowRight, Building2, CheckCircle2, Coins, FileCheck2 } from "lucide-react";
import { AppShell } from "@/components/layout/app-shell";
import { Skeleton } from "@/components/ui/skeleton";
import { ApiError, apiRequest } from "@/lib/api-client";
import type { DashboardSummary } from "@/lib/types";

export default function DashboardPage() {
  const [summary, setSummary] = useState<DashboardSummary | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  async function loadSummary() {
    setLoading(true);
    setError(null);
    try {
      const data = await apiRequest<DashboardSummary>("/api/v1/empresas/dashboard-summary");
      setSummary(data);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "No pudimos cargar tu resumen operativo.");
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => {
    void loadSummary();
  }, []);

  return (
    <AppShell>
      <div className="space-y-8">
        <div>
          <h1 className="text-2xl font-semibold tracking-tight text-gray-900">Resumen operativo</h1>
          <p className="mt-1 text-sm text-gray-500">
            Estado general de tus empresas conectadas a SUNAT y saldo de créditos disponible.
          </p>
        </div>

        {loading ? (
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
            <Skeleton className="h-28" />
            <Skeleton className="h-28" />
            <Skeleton className="h-28" />
            <Skeleton className="h-28" />
          </div>
        ) : error ? (
          <div className="rounded-2xl border border-red-200 bg-red-50 p-6">
            <p className="text-sm font-medium text-red-800">{error}</p>
            <button
              type="button"
              onClick={() => void loadSummary()}
              className="mt-3 min-h-[40px] rounded-xl bg-red-600 px-4 py-2 text-sm font-medium text-white hover:bg-red-700"
            >
              Reintentar
            </button>
          </div>
        ) : summary ? (
          <>
            <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
              <div className="rounded-2xl border border-gray-200/80 bg-white p-5">
                <div className="flex items-center justify-between text-xs font-medium text-gray-500">
                  <span>Créditos disponibles</span>
                  <Coins className="h-4 w-4 text-blue-600" />
                </div>
                <div className="mt-3 text-3xl font-semibold tracking-tight text-gray-900 tabular-nums">
                  {summary.creditosDisponibles.toLocaleString("es-PE")}
                </div>
                <div className="mt-1 text-xs text-gray-500">Plan {summary.planCodigo}</div>
              </div>

              <div className="rounded-2xl border border-gray-200/80 bg-white p-5">
                <div className="flex items-center justify-between text-xs font-medium text-gray-500">
                  <span>Empresas activas</span>
                  <Building2 className="h-4 w-4 text-emerald-600" />
                </div>
                <div className="mt-3 text-3xl font-semibold tracking-tight text-gray-900 tabular-nums">
                  {summary.empresasActivas}
                </div>
                <div className="mt-1 text-xs text-gray-500 tabular-nums">
                  de {summary.empresasTotal} registradas
                </div>
              </div>

              <div className="rounded-2xl border border-gray-200/80 bg-white p-5">
                <div className="flex items-center justify-between text-xs font-medium text-gray-500">
                  <span>Con SIRE activo</span>
                  <CheckCircle2 className="h-4 w-4 text-blue-600" />
                </div>
                <div className="mt-3 text-3xl font-semibold tracking-tight text-gray-900 tabular-nums">
                  {summary.empresasConSire}
                </div>
                <div className="mt-1 text-xs text-gray-500">Credenciales configuradas</div>
              </div>

              <div className="rounded-2xl border border-gray-200/80 bg-white p-5">
                <div className="flex items-center justify-between text-xs font-medium text-gray-500">
                  <span>Validación CPE</span>
                  <FileCheck2 className="h-4 w-4 text-indigo-600" />
                </div>
                <div className="mt-3 text-3xl font-semibold tracking-tight text-gray-900 tabular-nums">
                  {summary.empresasConCpe}
                </div>
                <div className="mt-1 text-xs text-gray-500">Listas para validación masiva</div>
              </div>
            </div>

            {summary.empresasTotal === 0 ? (
              <div className="rounded-2xl border border-gray-200/80 bg-white p-8 text-center">
                <Building2 className="mx-auto h-10 w-10 text-gray-300" />
                <h2 className="mt-4 text-base font-semibold text-gray-900">
                  Aún no has registrado empresas
                </h2>
                <p className="mx-auto mt-1 max-w-md text-sm text-gray-500">
                  Agrega tu primer RUC y credenciales Clave SOL cifradas para empezar a trabajar con SIRE, comprobantes, buzón y SPOT.
                </p>
                <Link
                  href="/dashboard/empresas"
                  className="mt-5 inline-flex min-h-[42px] items-center gap-2 rounded-xl bg-blue-600 px-5 py-2.5 text-sm font-semibold text-white transition hover:bg-blue-700"
                >
                  Registrar primera empresa
                  <ArrowRight className="h-4 w-4" />
                </Link>
              </div>
            ) : (
              <div className="rounded-2xl border border-gray-200/80 bg-white">
                <div className="flex items-center justify-between gap-3 border-b border-gray-100 px-4 py-4 sm:px-6">
                  <h2 className="text-sm font-semibold text-gray-900">Últimos movimientos de créditos</h2>
                  <Link
                    href="/dashboard/empresas"
                    className="shrink-0 text-xs font-medium text-blue-600 hover:text-blue-700"
                  >
                    Gestionar empresas
                  </Link>
                </div>
                <div className="divide-y divide-gray-100">
                  {summary.ultimosMovimientos.length === 0 ? (
                    <div className="px-4 py-8 text-center text-sm text-gray-500 sm:px-6">
                      Sin movimientos registrados todavía.
                    </div>
                  ) : (
                    summary.ultimosMovimientos.map((m) => (
                      <div key={m.id} className="flex items-center justify-between gap-3 px-4 py-3.5 text-sm sm:px-6">
                        <div className="min-w-0">
                          <div className="truncate font-medium text-gray-900">{m.descripcion}</div>
                          <div className="text-xs text-gray-500">{m.modulo}</div>
                        </div>
                        <div className="shrink-0 text-right tabular-nums">
                          <div className={m.cantidad >= 0 ? "font-semibold text-emerald-600" : "font-semibold text-gray-900"}>
                            {m.cantidad >= 0 ? `+${m.cantidad}` : m.cantidad}
                          </div>
                          <div className="text-xs text-gray-400">Saldo: {m.saldoResultante}</div>
                        </div>
                      </div>
                    ))
                  )}
                </div>
              </div>
            )}
          </>
        ) : null}
      </div>
    </AppShell>
  );
}
