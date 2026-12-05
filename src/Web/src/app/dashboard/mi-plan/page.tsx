"use client";

import { useCallback, useEffect, useState } from "react";
import {
  AlertTriangle,
  Building2,
  CalendarClock,
  Check,
  CheckCircle2,
  Coins,
  Copy,
  CreditCard,
  Layers,
  MessageCircle,
  RefreshCw,
  Sparkles,
  X,
} from "lucide-react";
import { AppShell, useWorkspace } from "@/components/layout/app-shell";
import { Skeleton } from "@/components/ui/skeleton";
import { ApiError, apiRequest } from "@/lib/api-client";
import type { MiPlanSummary, PlanSuscripcion } from "@/lib/types";

function parseModules(json: string): { sire: boolean; comprobantes: boolean; buzonSol: boolean; spot: boolean } {
  const defaults = { sire: true, comprobantes: true, buzonSol: true, spot: true };
  if (!json) return defaults;
  try {
    const raw = JSON.parse(json) as Record<string, unknown>;
    const get = (key: string) => {
      const found = Object.entries(raw).find(([k]) => k.toLowerCase() === key.toLowerCase());
      return typeof found?.[1] === "boolean" ? found[1] : true;
    };
    return {
      sire: get("sire"),
      comprobantes: get("comprobantes"),
      buzonSol: get("buzonSol"),
      spot: get("spot"),
    };
  } catch {
    return defaults;
  }
}

function formatDate(iso: string | null): string {
  if (!iso) return "Sin vencimiento";
  return new Date(iso).toLocaleDateString("es-PE", {
    day: "2-digit",
    month: "short",
    year: "numeric",
  });
}

function buildWhatsappUrl(phone: string, message: string): string | null {
  const clean = phone.replace(/[^\d]/g, "");
  if (!clean) return null;
  return `https://wa.me/${clean}?text=${encodeURIComponent(message)}`;
}

function MiPlanContent() {
  const { profile } = useWorkspace();
  const [summary, setSummary] = useState<MiPlanSummary | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [historyTab, setHistoryTab] = useState<"creditos" | "pagos">("creditos");
  const [selectedPlan, setSelectedPlan] = useState<PlanSuscripcion | null>(null);
  const [copied, setCopied] = useState(false);

  const loadData = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const data = await apiRequest<MiPlanSummary>("/api/v1/planes/mi-plan");
      setSummary(data);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "No pudimos cargar la información de tu plan.");
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    void loadData();
  }, [loadData]);

  async function copyMessage(text: string) {
    try {
      await navigator.clipboard.writeText(text);
      setCopied(true);
      setTimeout(() => setCopied(false), 2500);
    } catch {
      // ignore clipboard errors
    }
  }

  if (loading) {
    return (
      <div className="space-y-6">
        <Skeleton className="h-12 w-full max-w-xs" />
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
          <Skeleton className="h-28 w-full" />
          <Skeleton className="h-28 w-full" />
          <Skeleton className="h-28 w-full" />
          <Skeleton className="h-28 w-full" />
        </div>
        <Skeleton className="h-64 w-full" />
      </div>
    );
  }

  if (error || !summary) {
    return (
      <div className="rounded-2xl border border-red-200 bg-red-50 p-8 text-center">
        <AlertTriangle className="mx-auto h-8 w-8 text-red-500" />
        <p className="mt-3 text-sm font-medium text-red-800">{error ?? "No se pudo cargar tu plan."}</p>
        <button
          type="button"
          onClick={() => void loadData()}
          className="mt-4 inline-flex min-h-[40px] items-center gap-2 rounded-xl bg-red-600 px-4 py-2 text-xs font-semibold text-white hover:bg-red-700"
        >
          <RefreshCw className="h-4 w-4" />
          Reintentar
        </button>
      </div>
    );
  }

  const empPct = summary.maxEmpresas > 0 ? Math.min(100, Math.round((summary.empresasUsadas / summary.maxEmpresas) * 100)) : 0;
  const tareasPct =
    summary.maxTareasProgramadas > 0
      ? Math.min(100, Math.round((summary.tareasUsadas / summary.maxTareasProgramadas) * 100))
      : 0;

  const upgradeMessage = selectedPlan
    ? `Hola, deseo activar el Plan ${selectedPlan.nombre} (S/ ${selectedPlan.precioMensualSoles.toFixed(0)}/mes) para el estudio "${summary.tenantNombre}" (correo: ${profile?.email ?? ""}).`
    : "";
  const whatsappLink = selectedPlan ? buildWhatsappUrl(summary.whatsappVentas, upgradeMessage) : null;

  return (
    <div className="space-y-8">
      {/* Encabezado */}
      <div className="flex flex-col justify-between gap-4 sm:flex-row sm:items-end">
        <div>
          <div className="flex flex-wrap items-center gap-2">
            <span className="inline-flex items-center gap-1.5 rounded-full bg-blue-50 px-3 py-1 text-xs font-semibold text-blue-700">
              <CreditCard className="h-3.5 w-3.5" />
              Plan {summary.planNombre}
            </span>
            <span
              className={
                summary.estaVencido
                  ? "rounded-full bg-red-50 px-2.5 py-1 text-xs font-semibold text-red-700"
                  : summary.estado === "Active"
                    ? "rounded-full bg-emerald-50 px-2.5 py-1 text-xs font-semibold text-emerald-700"
                    : "rounded-full bg-amber-50 px-2.5 py-1 text-xs font-semibold text-amber-700"
              }
            >
              {summary.estaVencido
                ? "Vencido"
                : summary.estado === "Active"
                  ? "Activo"
                  : summary.estado === "Trial"
                    ? `Prueba gratuita · ${summary.diasRestantes} días restantes`
                    : summary.estado}
            </span>
          </div>
          <h1 className="mt-2 text-2xl font-semibold tracking-tight text-gray-900">Mi Plan y Consumo</h1>
          <p className="mt-1 text-sm text-gray-500">
            Revisa tus cupos activos, saldo de créditos y elige el plan que mejor acompañe el crecimiento de tu estudio.
            {summary.subscriptionEndsAtUtc && (
              <> · Vigencia hasta <span className="font-medium text-gray-700">{formatDate(summary.subscriptionEndsAtUtc)}</span>.</>
            )}
          </p>
        </div>

        <button
          type="button"
          onClick={() => void loadData()}
          className="inline-flex min-h-[40px] items-center gap-2 rounded-xl border border-gray-200 bg-white px-4 py-2 text-xs font-semibold text-gray-700 hover:bg-gray-50"
        >
          <RefreshCw className="h-4 w-4" />
          Actualizar
        </button>
      </div>

      {/* Tarjetas de Consumo Actual */}
      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
        <div className="rounded-2xl border border-gray-200/80 bg-white p-5">
          <div className="flex items-center justify-between text-xs font-medium text-gray-500">
            <span>Empresas (RUCs)</span>
            <Building2 className="h-4 w-4 text-gray-400" />
          </div>
          <div className="mt-2 flex items-baseline gap-1.5">
            <span className="text-2xl font-semibold text-gray-900 tabular-nums">{summary.empresasUsadas}</span>
            <span className="text-sm text-gray-400 tabular-nums">/ {summary.maxEmpresas}</span>
          </div>
          <div className="mt-3 h-1.5 w-full overflow-hidden rounded-full bg-gray-100">
            <div
              className={empPct >= 100 ? "h-full rounded-full bg-red-500" : "h-full rounded-full bg-blue-600"}
              style={{ width: `${empPct}%` }}
            />
          </div>
        </div>

        <div className="rounded-2xl border border-gray-200/80 bg-white p-5">
          <div className="flex items-center justify-between text-xs font-medium text-gray-500">
            <span>Créditos disponibles</span>
            <Coins className="h-4 w-4 text-blue-600" />
          </div>
          <div className="mt-2 text-2xl font-semibold text-blue-700 tabular-nums">
            {summary.creditosDisponibles.toLocaleString("es-PE")}
          </div>
          <p className="mt-2 text-xs text-gray-500">1 crédito por CPE nuevo descargado · caché local gratis</p>
        </div>

        <div className="rounded-2xl border border-gray-200/80 bg-white p-5">
          <div className="flex items-center justify-between text-xs font-medium text-gray-500">
            <span>Tareas programadas</span>
            <CalendarClock className="h-4 w-4 text-gray-400" />
          </div>
          <div className="mt-2 flex items-baseline gap-1.5">
            <span className="text-2xl font-semibold text-gray-900 tabular-nums">{summary.tareasUsadas}</span>
            <span className="text-sm text-gray-400 tabular-nums">/ {summary.maxTareasProgramadas}</span>
          </div>
          {summary.maxTareasProgramadas === 0 ? (
            <p className="mt-2 text-xs text-amber-700">Disponible desde el plan Independiente</p>
          ) : (
            <div className="mt-3 h-1.5 w-full overflow-hidden rounded-full bg-gray-100">
              <div className="h-full rounded-full bg-emerald-600" style={{ width: `${tareasPct}%` }} />
            </div>
          )}
        </div>

        <div className="rounded-2xl border border-gray-200/80 bg-white p-5">
          <div className="flex items-center justify-between text-xs font-medium text-gray-500">
            <span>Límite por lote masivo</span>
            <Layers className="h-4 w-4 text-gray-400" />
          </div>
          <div className="mt-2 text-2xl font-semibold text-gray-900 tabular-nums">
            {summary.maxComprobantesPorLote.toLocaleString("es-PE")}
          </div>
          <p className="mt-2 text-xs text-gray-500">Comprobantes por solicitud de descarga masiva</p>
        </div>
      </div>

      {/* Catálogo de Planes */}
      <section className="space-y-4">
        <div>
          <h2 className="text-lg font-semibold tracking-tight text-gray-900">Planes disponibles</h2>
          <p className="text-sm text-gray-500">
            Cambia o renueva tu plan en cualquier momento sin perder tus empresas ni tu historial.
          </p>
        </div>

        <div className="grid grid-cols-1 gap-4 md:grid-cols-2 xl:grid-cols-4">
          {summary.planesDisponibles.map((plan) => {
            const isCurrent = plan.codigo.toLowerCase() === summary.planCodigo.toLowerCase();
            const mods = parseModules(plan.featureFlagsJson);
            return (
              <div
                key={plan.id}
                className={
                  plan.destacado
                    ? "relative flex flex-col justify-between rounded-2xl border-2 border-blue-600 bg-white p-5 shadow-sm"
                    : "flex flex-col justify-between rounded-2xl border border-gray-200/80 bg-white p-5"
                }
              >
                <div>
                  <div className="flex items-center justify-between gap-2">
                    <h3 className="text-base font-semibold text-gray-900">{plan.nombre}</h3>
                    {plan.destacado && (
                      <span className="inline-flex items-center gap-1 rounded-full bg-blue-600 px-2.5 py-0.5 text-[11px] font-semibold text-white">
                        <Sparkles className="h-3 w-3" />
                        Recomendado
                      </span>
                    )}
                    {isCurrent && !plan.destacado && (
                      <span className="rounded-full bg-gray-100 px-2.5 py-0.5 text-[11px] font-semibold text-gray-700">
                        Actual
                      </span>
                    )}
                  </div>

                  <p className="mt-1.5 text-xs leading-relaxed text-gray-500">{plan.descripcion}</p>

                  <div className="mt-4 flex items-baseline gap-1">
                    {plan.precioMensualSoles === 0 ? (
                      <span className="text-2xl font-semibold text-gray-900">Gratis</span>
                    ) : (
                      <>
                        <span className="text-sm font-medium text-gray-500">S/</span>
                        <span className="text-3xl font-semibold text-gray-900 tabular-nums">
                          {plan.precioMensualSoles.toLocaleString("es-PE", { minimumFractionDigits: 0 })}
                        </span>
                        <span className="text-xs text-gray-500">/ {plan.duracionDias} días</span>
                      </>
                    )}
                  </div>

                  <ul className="mt-5 space-y-2 text-xs text-gray-700">
                    <li className="flex items-center gap-2">
                      <Check className="h-3.5 w-3.5 shrink-0 text-blue-600" />
                      <span>
                        Hasta <strong className="tabular-nums">{plan.maxEmpresas}</strong> empresas (RUCs)
                      </span>
                    </li>
                    <li className="flex items-center gap-2">
                      <Check className="h-3.5 w-3.5 shrink-0 text-blue-600" />
                      <span>
                        <strong className="tabular-nums">{plan.creditosMensuales.toLocaleString("es-PE")}</strong> créditos incluidos
                      </span>
                    </li>
                    <li className="flex items-center gap-2">
                      <Check className="h-3.5 w-3.5 shrink-0 text-blue-600" />
                      <span>
                        <strong className="tabular-nums">{plan.maxTareasProgramadas}</strong> tareas programadas automáticas
                      </span>
                    </li>
                    <li className="flex items-center gap-2">
                      <Check className="h-3.5 w-3.5 shrink-0 text-blue-600" />
                      <span>
                        Lotes de hasta <strong className="tabular-nums">{plan.maxComprobantesPorLote.toLocaleString("es-PE")}</strong> CPE
                      </span>
                    </li>
                    <li className="flex items-center gap-2">
                      <Check className="h-3.5 w-3.5 shrink-0 text-blue-600" />
                      <span>
                        {mods.sire ? "SIRE" : ""}{mods.comprobantes ? " · Comprobantes" : ""}{mods.buzonSol ? " · Buzón SOL" : ""}{mods.spot ? " · SPOT" : ""}
                      </span>
                    </li>
                  </ul>
                </div>

                <div className="mt-6">
                  {plan.codigo === "TRIAL" ? (
                    <div className="flex min-h-[40px] w-full items-center justify-center rounded-xl bg-gray-100 px-4 py-2 text-xs font-semibold text-gray-500">
                      {isCurrent ? "Tu plan actual" : "Solo cuentas nuevas"}
                    </div>
                  ) : (
                    <button
                      type="button"
                      onClick={() => setSelectedPlan(plan)}
                      className={
                        plan.destacado
                          ? "inline-flex min-h-[42px] w-full items-center justify-center gap-2 rounded-xl bg-blue-600 px-4 py-2 text-xs font-semibold text-white transition hover:bg-blue-700"
                          : "inline-flex min-h-[42px] w-full items-center justify-center gap-2 rounded-xl border border-gray-200 bg-white px-4 py-2 text-xs font-semibold text-gray-900 transition hover:bg-gray-50"
                      }
                    >
                      {isCurrent ? "Renovar este plan" : `Activar ${plan.nombre}`}
                    </button>
                  )}
                </div>
              </div>
            );
          })}
        </div>
      </section>

      {/* Historial de Créditos y Pagos */}
      <section className="overflow-hidden rounded-2xl border border-gray-200/80 bg-white">
        <div className="flex items-center justify-between border-b border-gray-100 px-5 py-3.5">
          <div className="inline-flex rounded-xl bg-gray-100 p-1">
            <button
              type="button"
              onClick={() => setHistoryTab("creditos")}
              className={
                historyTab === "creditos"
                  ? "min-h-[36px] rounded-lg bg-white px-3.5 text-xs font-semibold text-gray-900 shadow-xs"
                  : "min-h-[36px] rounded-lg px-3.5 text-xs font-medium text-gray-600 hover:text-gray-900"
              }
            >
              Movimientos de créditos
            </button>
            <button
              type="button"
              onClick={() => setHistoryTab("pagos")}
              className={
                historyTab === "pagos"
                  ? "min-h-[36px] rounded-lg bg-white px-3.5 text-xs font-semibold text-gray-900 shadow-xs"
                  : "min-h-[36px] rounded-lg px-3.5 text-xs font-medium text-gray-600 hover:text-gray-900"
              }
            >
              Pagos y renovaciones
            </button>
          </div>
        </div>

        {historyTab === "creditos" ? (
          summary.ultimosMovimientos.length === 0 ? (
            <div className="p-10 text-center text-sm text-gray-500">Aún no hay movimientos de créditos registrados.</div>
          ) : (
            <div className="divide-y divide-gray-100">
              {summary.ultimosMovimientos.map((m) => (
                <div key={m.id} className="flex items-center justify-between gap-4 px-5 py-3.5 text-sm">
                  <div>
                    <div className="font-medium text-gray-900">{m.descripcion}</div>
                    <div className="text-xs text-gray-500">
                      {m.modulo} · {formatDate(m.createdAt)}
                    </div>
                  </div>
                  <div className="text-right tabular-nums">
                    <div className={m.cantidad >= 0 ? "font-semibold text-emerald-600" : "font-semibold text-gray-900"}>
                      {m.cantidad >= 0 ? `+${m.cantidad.toLocaleString("es-PE")}` : m.cantidad.toLocaleString("es-PE")}
                    </div>
                    <div className="text-xs text-gray-400">Saldo: {m.saldoResultante.toLocaleString("es-PE")}</div>
                  </div>
                </div>
              ))}
            </div>
          )
        ) : summary.historialPagos.length === 0 ? (
          <div className="p-10 text-center text-sm text-gray-500">
            Aún no registras renovaciones de suscripción. Cuando actives un plan verás aquí tu comprobante de activación.
          </div>
        ) : (
          <div className="divide-y divide-gray-100">
            {summary.historialPagos.map((p) => (
              <div key={p.id} className="flex items-center justify-between gap-4 px-5 py-3.5 text-sm">
                <div>
                  <div className="font-medium text-gray-900">
                    Plan {p.planCodigo} · {p.meses} {p.meses === 1 ? "mes" : "meses"}
                  </div>
                  <div className="text-xs text-gray-500">
                    {p.metodoPago}
                    {p.referenciaOperacion ? ` · Op. ${p.referenciaOperacion}` : ""} · {formatDate(p.createdAt)}
                  </div>
                </div>
                <div className="text-right tabular-nums">
                  <div className="font-semibold text-gray-900">
                    S/ {p.montoSoles.toLocaleString("es-PE", { minimumFractionDigits: 2 })}
                  </div>
                  {p.creditosOtorgados > 0 && (
                    <div className="text-xs text-emerald-600">+{p.creditosOtorgados.toLocaleString("es-PE")} créditos</div>
                  )}
                </div>
              </div>
            ))}
          </div>
        )}
      </section>

      {/* Modal de Activación / Renovación */}
      {selectedPlan && (
        <div
          className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 p-4 backdrop-blur-xs"
          onClick={() => setSelectedPlan(null)}
        >
          <div
            onClick={(e) => e.stopPropagation()}
            className="max-h-[90dvh] w-full max-w-md space-y-4 overflow-y-auto rounded-2xl border border-gray-200 bg-white p-5 shadow-2xl sm:p-6"
          >
            <div className="flex items-center justify-between border-b border-gray-100 pb-3">
              <div>
                <h2 className="text-base font-semibold text-gray-900">Activar Plan {selectedPlan.nombre}</h2>
                <p className="text-xs text-gray-500 tabular-nums">
                  S/ {selectedPlan.precioMensualSoles.toLocaleString("es-PE", { minimumFractionDigits: 2 })} ·{" "}
                  {selectedPlan.maxEmpresas} empresas · {selectedPlan.creditosMensuales.toLocaleString("es-PE")} créditos/mes
                </p>
              </div>
              <button
                type="button"
                onClick={() => setSelectedPlan(null)}
                aria-label="Cerrar"
                className="inline-flex min-h-[40px] min-w-[40px] items-center justify-center rounded-xl text-gray-500 hover:bg-gray-100"
              >
                <X className="h-5 w-5" />
              </button>
            </div>

            <div className="rounded-xl bg-gray-50 p-4 text-xs leading-relaxed text-gray-700">
              <div className="mb-1 font-semibold text-gray-900">Instrucciones de activación</div>
              <p className="whitespace-pre-line">{summary.instruccionesPago}</p>
            </div>

            <div className="space-y-2.5">
              {whatsappLink ? (
                <a
                  href={whatsappLink}
                  target="_blank"
                  rel="noopener noreferrer"
                  className="inline-flex min-h-[44px] w-full items-center justify-center gap-2 rounded-xl bg-emerald-600 px-4 py-2.5 text-sm font-semibold text-white transition hover:bg-emerald-700"
                >
                  <MessageCircle className="h-4 w-4" />
                  Solicitar activación por WhatsApp
                </a>
              ) : (
                <div className="rounded-xl border border-amber-200 bg-amber-50 p-3 text-xs text-amber-800">
                  Contacta a <strong>{summary.nombreContactoVentas}</strong> indicando el nombre de tu estudio:{" "}
                  <strong>{summary.tenantNombre}</strong>.
                </div>
              )}

              <button
                type="button"
                onClick={() => void copyMessage(upgradeMessage)}
                className="inline-flex min-h-[40px] w-full items-center justify-center gap-2 rounded-xl border border-gray-200 bg-white px-4 py-2 text-xs font-semibold text-gray-700 hover:bg-gray-50"
              >
                {copied ? <CheckCircle2 className="h-4 w-4 text-emerald-600" /> : <Copy className="h-4 w-4" />}
                {copied ? "Mensaje copiado al portapapeles" : "Copiar detalle de solicitud"}
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}

export default function MiPlanPage() {
  return (
    <AppShell>
      <MiPlanContent />
    </AppShell>
  );
}
