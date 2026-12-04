"use client";

import { useCallback, useEffect, useRef, useState, type FormEvent } from "react";
import {
  AlertTriangle,
  Building2,
  CheckCircle2,
  Coins,
  Lock,
  RefreshCw,
  Settings2,
  ShieldCheck,
  Users,
  X,
} from "lucide-react";
import { AppShell, useWorkspace } from "@/components/layout/app-shell";
import { CustomSelect } from "@/components/ui/custom-select";
import { Skeleton } from "@/components/ui/skeleton";
import { ToggleSwitch } from "@/components/ui/toggle-switch";
import { ApiError, apiRequest } from "@/lib/api-client";
import type { TenantAdmin } from "@/lib/types";

const PLAN_OPTIONS = [
  { value: "Starter", label: "Plan Starter", sublabel: "Estudios independientes" },
  { value: "Pro", label: "Plan Pro", sublabel: "Estudios contables en crecimiento" },
  { value: "Enterprise", label: "Plan Enterprise", sublabel: "Alto volumen multi-empresa" },
];

const ESTADO_OPTIONS = [
  { value: "Active", label: "Activo", sublabel: "Acceso completo habilitado" },
  { value: "Trial", label: "En prueba (Trial)", sublabel: "Periodo de evaluación" },
  { value: "Suspended", label: "Suspendido", sublabel: "Bloquea operaciones del estudio" },
];

interface FeatureFlagsState {
  Sire: boolean;
  Comprobantes: boolean;
  BuzonSol: boolean;
  Spot: boolean;
}

function parseFlags(json: string): FeatureFlagsState {
  const defaults: FeatureFlagsState = { Sire: true, Comprobantes: true, BuzonSol: true, Spot: true };
  if (!json) return defaults;
  try {
    const obj = JSON.parse(json) as Partial<FeatureFlagsState>;
    return {
      Sire: obj.Sire ?? true,
      Comprobantes: obj.Comprobantes ?? true,
      BuzonSol: obj.BuzonSol ?? true,
      Spot: obj.Spot ?? true,
    };
  } catch {
    return defaults;
  }
}

function SuperAdminContent() {
  const { profile, loadingWorkspace, reloadProfile } = useWorkspace();

  const [tenants, setTenants] = useState<TenantAdmin[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [toast, setToast] = useState<{ text: string; tone: "ok" | "error" } | null>(null);

  // Modal de Gobierno (Plan, Estado, Feature Flags)
  const [govTarget, setGovTarget] = useState<TenantAdmin | null>(null);
  const [planCodigo, setPlanCodigo] = useState<string>("Starter");
  const [estado, setEstado] = useState<string>("Active");
  const [flags, setFlags] = useState<FeatureFlagsState>({ Sire: true, Comprobantes: true, BuzonSol: true, Spot: true });
  const [savingGov, setSavingGov] = useState(false);

  // Modal de Créditos
  const [creditTarget, setCreditTarget] = useState<TenantAdmin | null>(null);
  const [cantidad, setCantidad] = useState<string>("500");
  const [motivo, setMotivo] = useState<string>("Recarga mensual de plan");
  const [savingCredit, setSavingCredit] = useState(false);

  const toastTimer = useRef<ReturnType<typeof setTimeout> | null>(null);

  const notify = useCallback((text: string, tone: "ok" | "error" = "ok") => {
    setToast({ text, tone });
    if (toastTimer.current) clearTimeout(toastTimer.current);
    toastTimer.current = setTimeout(() => setToast(null), 5000);
  }, []);

  const loadTenants = useCallback(async () => {
    if (!profile?.isPlatformAdmin) {
      setLoading(false);
      return;
    }
    setLoading(true);
    setError(null);
    try {
      const data = await apiRequest<TenantAdmin[]>("/api/v1/superadmin/tenants");
      setTenants(data ?? []);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "No pudimos cargar el listado global de estudios.");
    } finally {
      setLoading(false);
    }
  }, [profile?.isPlatformAdmin]);

  useEffect(() => {
    if (!loadingWorkspace) void loadTenants();
  }, [loadingWorkspace, loadTenants]);

  function openGovernanceModal(t: TenantAdmin) {
    setGovTarget(t);
    setPlanCodigo(t.planCodigo || "Starter");
    setEstado(t.estado || "Active");
    setFlags(parseFlags(t.featureFlagsJson));
  }

  function openCreditModal(t: TenantAdmin) {
    setCreditTarget(t);
    setCantidad("500");
    setMotivo("Recarga de créditos");
  }

  async function handleSaveGovernance(e: FormEvent) {
    e.preventDefault();
    if (!govTarget) return;
    setSavingGov(true);
    try {
      await apiRequest(`/api/v1/superadmin/tenants/${govTarget.id}/governance`, {
        method: "PUT",
        body: JSON.stringify({
          planCodigo,
          estado,
          featureFlagsJson: JSON.stringify(flags),
        }),
      });
      notify(`Configuración de "${govTarget.nombre}" actualizada.`, "ok");
      setGovTarget(null);
      await loadTenants();
      await reloadProfile();
    } catch (err) {
      notify(err instanceof ApiError ? err.message : "No fue posible actualizar el estudio.", "error");
    } finally {
      setSavingGov(false);
    }
  }

  async function handleSaveCredits(e: FormEvent) {
    e.preventDefault();
    if (!creditTarget) return;
    const qty = Number.parseInt(cantidad, 10);
    if (!Number.isFinite(qty) || qty === 0) {
      notify("Ingresa una cantidad de créditos distinta de cero.", "error");
      return;
    }

    setSavingCredit(true);
    try {
      await apiRequest(`/api/v1/superadmin/tenants/${creditTarget.id}/credits`, {
        method: "POST",
        body: JSON.stringify({
          cantidad: qty,
          motivo: motivo.trim() || "Ajuste administrativo de créditos",
        }),
      });
      notify(`Saldo de créditos actualizado para "${creditTarget.nombre}".`, "ok");
      setCreditTarget(null);
      await loadTenants();
      await reloadProfile();
    } catch (err) {
      notify(err instanceof ApiError ? err.message : "No fue posible ajustar los créditos.", "error");
    } finally {
      setSavingCredit(false);
    }
  }

  if (!loadingWorkspace && !profile?.isPlatformAdmin) {
    return (
      <div className="mx-auto max-w-lg rounded-2xl border border-gray-200/80 bg-white p-10 text-center">
        <Lock className="mx-auto h-10 w-10 text-gray-300" />
        <h1 className="mt-4 text-lg font-semibold text-gray-900">Acceso restringido</h1>
        <p className="mt-1 text-sm text-gray-500">
          Esta sección es exclusiva para administradores globales de la plataforma RIQSIY SUNAT.
        </p>
      </div>
    );
  }

  const totalActivos = tenants.filter((t) => t.estado === "Active").length;
  const totalEmpresas = tenants.reduce((acc, t) => acc + t.totalEmpresas, 0);
  const totalCreditos = tenants.reduce((acc, t) => acc + t.creditosDisponibles, 0);

  return (
    <div className="space-y-6">
      <div className="flex flex-col justify-between gap-4 sm:flex-row sm:items-end">
        <div>
          <div className="inline-flex items-center gap-1.5 rounded-full bg-gray-900 px-2.5 py-0.5 text-[11px] font-semibold text-white">
            <ShieldCheck className="h-3.5 w-3.5" />
            Nivel 1 · Plataforma SaaS
          </div>
          <h1 className="mt-2 text-2xl font-semibold tracking-tight text-gray-900">Gobierno de Estudios Contables</h1>
          <p className="mt-1 text-sm text-gray-500">
            Administra estados de suscripción, planes, recargas de créditos y activación de módulos por estudio.
          </p>
        </div>

        <button
          type="button"
          onClick={() => void loadTenants()}
          className="inline-flex min-h-[40px] items-center gap-2 rounded-xl border border-gray-200 bg-white px-4 py-2 text-xs font-semibold text-gray-700 hover:bg-gray-50"
        >
          <RefreshCw className="h-4 w-4" />
          Actualizar
        </button>
      </div>

      {toast && (
        <div
          role="status"
          className={
            toast.tone === "error"
              ? "flex items-center justify-between gap-3 rounded-2xl border border-red-200 bg-red-50 px-4 py-3 text-sm text-red-800"
              : "flex items-center justify-between gap-3 rounded-2xl border border-emerald-200 bg-emerald-50 px-4 py-3 text-sm text-emerald-800"
          }
        >
          <span className="flex items-center gap-2">
            {toast.tone === "error" ? <AlertTriangle className="h-4 w-4" /> : <CheckCircle2 className="h-4 w-4" />}
            {toast.text}
          </span>
          <button
            type="button"
            onClick={() => setToast(null)}
            aria-label="Cerrar aviso"
            className="inline-flex min-h-[32px] min-w-[32px] items-center justify-center rounded-lg hover:bg-black/5"
          >
            <X className="h-4 w-4" />
          </button>
        </div>
      )}

      {/* KPIs Globales */}
      <div className="grid grid-cols-2 gap-4 lg:grid-cols-4">
        <div className="rounded-2xl border border-gray-200/80 bg-white p-4">
          <div className="text-xs font-medium text-gray-500">Estudios registrados</div>
          <div className="mt-2 text-2xl font-semibold text-gray-900 tabular-nums">{tenants.length}</div>
        </div>
        <div className="rounded-2xl border border-gray-200/80 bg-white p-4">
          <div className="text-xs font-medium text-gray-500">Suscripciones activas</div>
          <div className="mt-2 text-2xl font-semibold text-emerald-600 tabular-nums">{totalActivos}</div>
        </div>
        <div className="rounded-2xl border border-gray-200/80 bg-white p-4">
          <div className="text-xs font-medium text-gray-500">Empresas gestionadas</div>
          <div className="mt-2 text-2xl font-semibold text-gray-900 tabular-nums">{totalEmpresas}</div>
        </div>
        <div className="rounded-2xl border border-gray-200/80 bg-white p-4">
          <div className="text-xs font-medium text-gray-500">Créditos disponibles totales</div>
          <div className="mt-2 text-2xl font-semibold text-blue-700 tabular-nums">
            {totalCreditos.toLocaleString("es-PE")}
          </div>
        </div>
      </div>

      {loading ? (
        <div className="space-y-3">
          <Skeleton className="h-24 w-full" />
          <Skeleton className="h-24 w-full" />
        </div>
      ) : error ? (
        <div className="rounded-2xl border border-red-200 bg-red-50 p-6 text-center">
          <p className="text-sm font-medium text-red-800">{error}</p>
          <button
            type="button"
            onClick={() => void loadTenants()}
            className="mt-3 inline-flex min-h-[40px] items-center rounded-xl bg-red-600 px-4 py-2 text-xs font-semibold text-white hover:bg-red-700"
          >
            Reintentar
          </button>
        </div>
      ) : tenants.length === 0 ? (
        <div className="rounded-2xl border border-gray-200/80 bg-white p-12 text-center text-sm text-gray-500">
          No existen estudios contables registrados todavía.
        </div>
      ) : (
        <div className="overflow-hidden rounded-2xl border border-gray-200/80 bg-white divide-y divide-gray-100">
          {tenants.map((t) => {
            const parsedFlags = parseFlags(t.featureFlagsJson);
            return (
              <div
                key={t.id}
                className="flex flex-col gap-4 px-5 py-4 lg:flex-row lg:items-center lg:justify-between"
              >
                <div className="space-y-1.5">
                  <div className="flex flex-wrap items-center gap-2">
                    <span className="text-sm font-semibold text-gray-900">{t.nombre}</span>
                    <span className="rounded-full bg-gray-100 px-2.5 py-0.5 text-[11px] font-semibold text-gray-700">
                      {t.planCodigo}
                    </span>
                    <span
                      className={
                        t.estado === "Active"
                          ? "rounded-full bg-emerald-50 px-2.5 py-0.5 text-[11px] font-semibold text-emerald-700"
                          : t.estado === "Suspended"
                            ? "rounded-full bg-red-50 px-2.5 py-0.5 text-[11px] font-semibold text-red-700"
                            : "rounded-full bg-amber-50 px-2.5 py-0.5 text-[11px] font-semibold text-amber-700"
                      }
                    >
                      {t.estado}
                    </span>
                  </div>

                  <div className="flex flex-wrap items-center gap-x-4 gap-y-1 text-xs text-gray-500">
                    <span className="inline-flex items-center gap-1 tabular-nums">
                      <Building2 className="h-3.5 w-3.5 text-gray-400" />
                      {t.totalEmpresas} empresas
                    </span>
                    <span className="inline-flex items-center gap-1 tabular-nums">
                      <Users className="h-3.5 w-3.5 text-gray-400" />
                      {t.totalUsuarios} usuarios
                    </span>
                    <span className="inline-flex items-center gap-1 font-medium text-blue-700 tabular-nums">
                      <Coins className="h-3.5 w-3.5" />
                      {t.creditosDisponibles.toLocaleString("es-PE")} créditos
                    </span>
                  </div>

                  <div className="flex flex-wrap items-center gap-1.5 pt-0.5">
                    {(
                      [
                        { label: "SIRE", on: parsedFlags.Sire },
                        { label: "Comprobantes", on: parsedFlags.Comprobantes },
                        { label: "Buzón SOL", on: parsedFlags.BuzonSol },
                        { label: "SPOT", on: parsedFlags.Spot },
                      ] as const
                    ).map((m) => (
                      <span
                        key={m.label}
                        className={
                          m.on
                            ? "rounded-md bg-blue-50 px-2 py-0.5 text-[11px] font-medium text-blue-700"
                            : "rounded-md bg-gray-100 px-2 py-0.5 text-[11px] font-medium text-gray-400 line-through"
                        }
                      >
                        {m.label}
                      </span>
                    ))}
                  </div>
                </div>

                <div className="flex flex-wrap items-center gap-2">
                  <button
                    type="button"
                    onClick={() => openCreditModal(t)}
                    className="inline-flex min-h-[40px] items-center gap-1.5 rounded-xl border border-gray-200 bg-white px-3.5 py-2 text-xs font-semibold text-gray-700 hover:bg-gray-50"
                  >
                    <Coins className="h-4 w-4 text-blue-600" />
                    Ajustar créditos
                  </button>
                  <button
                    type="button"
                    onClick={() => openGovernanceModal(t)}
                    className="inline-flex min-h-[40px] items-center gap-1.5 rounded-xl bg-gray-900 px-3.5 py-2 text-xs font-semibold text-white hover:bg-gray-800"
                  >
                    <Settings2 className="h-4 w-4" />
                    Plan y módulos
                  </button>
                </div>
              </div>
            );
          })}
        </div>
      )}

      {/* Modal Gobierno: Plan, Estado y Feature Flags */}
      {govTarget && (
        <div
          className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 p-4 backdrop-blur-xs"
          onClick={() => setGovTarget(null)}
        >
          <form
            onSubmit={(e) => void handleSaveGovernance(e)}
            onClick={(e) => e.stopPropagation()}
            className="w-full max-w-lg space-y-4 rounded-2xl border border-gray-200 bg-white p-6 shadow-2xl"
          >
            <div className="flex items-center justify-between border-b border-gray-100 pb-3">
              <div>
                <h2 className="text-base font-semibold text-gray-900">Plan y módulos</h2>
                <p className="text-xs text-gray-500">{govTarget.nombre}</p>
              </div>
              <button
                type="button"
                onClick={() => setGovTarget(null)}
                aria-label="Cerrar"
                className="inline-flex min-h-[40px] min-w-[40px] items-center justify-center rounded-xl text-gray-500 hover:bg-gray-100"
              >
                <X className="h-5 w-5" />
              </button>
            </div>

            <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
              <div>
                <span className="mb-1.5 block text-xs font-medium text-gray-700">Plan contratado</span>
                <CustomSelect ariaLabel="Plan" value={planCodigo} onChange={setPlanCodigo} options={PLAN_OPTIONS} />
              </div>
              <div>
                <span className="mb-1.5 block text-xs font-medium text-gray-700">Estado de la cuenta</span>
                <CustomSelect ariaLabel="Estado" value={estado} onChange={setEstado} options={ESTADO_OPTIONS} />
              </div>
            </div>

            <div className="space-y-3 border-t border-gray-100 pt-3">
              <div className="text-xs font-semibold uppercase tracking-wider text-gray-500">
                Módulos habilitados
              </div>
              <ToggleSwitch
                checked={flags.Sire}
                onChange={(v) => setFlags((f) => ({ ...f, Sire: v }))}
                label="Libros SIRE (RCE Compras y RVIE Ventas)"
              />
              <ToggleSwitch
                checked={flags.Comprobantes}
                onChange={(v) => setFlags((f) => ({ ...f, Comprobantes: v }))}
                label="Comprobantes (Validación masiva, Descarga XML/CDR/PDF y Conversor)"
              />
              <ToggleSwitch
                checked={flags.BuzonSol}
                onChange={(v) => setFlags((f) => ({ ...f, BuzonSol: v }))}
                label="Buzón Electrónico SOL y Tareas Programadas"
              />
              <ToggleSwitch
                checked={flags.Spot}
                onChange={(v) => setFlags((f) => ({ ...f, Spot: v }))}
                label="SPOT SUNAT (Detracciones, Percepciones y Retenciones)"
              />
            </div>

            <div className="flex items-center justify-end gap-3 border-t border-gray-100 pt-4">
              <button
                type="button"
                onClick={() => setGovTarget(null)}
                className="inline-flex min-h-[40px] items-center rounded-xl border border-gray-200 px-4 py-2 text-sm font-medium text-gray-700 hover:bg-gray-50"
              >
                Cancelar
              </button>
              <button
                type="submit"
                disabled={savingGov}
                className="inline-flex min-h-[40px] items-center gap-2 rounded-xl bg-blue-600 px-5 py-2 text-sm font-semibold text-white hover:bg-blue-700 disabled:opacity-50"
              >
                {savingGov && <RefreshCw className="h-4 w-4 animate-spin" />}
                Guardar cambios
              </button>
            </div>
          </form>
        </div>
      )}

      {/* Modal Ajuste de Créditos */}
      {creditTarget && (
        <div
          className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 p-4 backdrop-blur-xs"
          onClick={() => setCreditTarget(null)}
        >
          <form
            onSubmit={(e) => void handleSaveCredits(e)}
            onClick={(e) => e.stopPropagation()}
            className="w-full max-w-md space-y-4 rounded-2xl border border-gray-200 bg-white p-6 shadow-2xl"
          >
            <div className="flex items-center justify-between border-b border-gray-100 pb-3">
              <div>
                <h2 className="text-base font-semibold text-gray-900">Ajustar créditos</h2>
                <p className="text-xs text-gray-500">
                  {creditTarget.nombre} · Saldo actual:{" "}
                  <span className="font-semibold tabular-nums">
                    {creditTarget.creditosDisponibles.toLocaleString("es-PE")}
                  </span>
                </p>
              </div>
              <button
                type="button"
                onClick={() => setCreditTarget(null)}
                aria-label="Cerrar"
                className="inline-flex min-h-[40px] min-w-[40px] items-center justify-center rounded-xl text-gray-500 hover:bg-gray-100"
              >
                <X className="h-5 w-5" />
              </button>
            </div>

            <div>
              <label htmlFor="credQty" className="mb-1.5 block text-xs font-medium text-gray-700">
                Cantidad (positiva para recargar, negativa para descontar)
              </label>
              <input
                id="credQty"
                type="number"
                required
                value={cantidad}
                onChange={(e) => setCantidad(e.target.value)}
                className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3 text-sm tabular-nums outline-none focus:border-blue-600"
              />
            </div>

            <div>
              <label htmlFor="credReason" className="mb-1.5 block text-xs font-medium text-gray-700">
                Motivo del movimiento
              </label>
              <input
                id="credReason"
                type="text"
                required
                minLength={3}
                value={motivo}
                onChange={(e) => setMotivo(e.target.value)}
                placeholder="Ej. Recarga por renovación mensual"
                className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3 text-sm outline-none focus:border-blue-600"
              />
            </div>

            <div className="flex items-center justify-end gap-3 border-t border-gray-100 pt-4">
              <button
                type="button"
                onClick={() => setCreditTarget(null)}
                className="inline-flex min-h-[40px] items-center rounded-xl border border-gray-200 px-4 py-2 text-sm font-medium text-gray-700 hover:bg-gray-50"
              >
                Cancelar
              </button>
              <button
                type="submit"
                disabled={savingCredit}
                className="inline-flex min-h-[40px] items-center gap-2 rounded-xl bg-blue-600 px-5 py-2 text-sm font-semibold text-white hover:bg-blue-700 disabled:opacity-50"
              >
                {savingCredit && <RefreshCw className="h-4 w-4 animate-spin" />}
                Aplicar ajuste
              </button>
            </div>
          </form>
        </div>
      )}
    </div>
  );
}

export default function SuperAdminPage() {
  return (
    <AppShell>
      <SuperAdminContent />
    </AppShell>
  );
}
