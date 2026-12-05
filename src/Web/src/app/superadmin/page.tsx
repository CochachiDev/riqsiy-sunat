"use client";

import { useCallback, useEffect, useRef, useState, type FormEvent } from "react";
import {
  AlertTriangle,
  Building2,
  CalendarClock,
  CheckCircle2,
  Coins,
  CreditCard,
  Edit3,
  Lock,
  Mail,
  Phone,
  Receipt,
  RefreshCw,
  Search,
  Settings2,
  ShieldCheck,
  Sliders,
  Sparkles,
  User,
  Users,
  X,
} from "lucide-react";
import { AppShell, useWorkspace } from "@/components/layout/app-shell";
import { CustomSelect } from "@/components/ui/custom-select";
import { Skeleton } from "@/components/ui/skeleton";
import { ToggleSwitch } from "@/components/ui/toggle-switch";
import { ApiError, apiRequest } from "@/lib/api-client";
import type { PlanSuscripcion, PlataformaConfig, SuscripcionPago, TenantAdmin } from "@/lib/types";

const ESTADO_OPTIONS = [
  { value: "Active", label: "Activo", sublabel: "Acceso completo habilitado" },
  { value: "Trial", label: "En prueba (Trial)", sublabel: "Periodo de evaluación" },
  { value: "Expired", label: "Vencido (Expired)", sublabel: "Solo lectura hasta renovar" },
  { value: "Suspended", label: "Suspendido", sublabel: "Bloquea acceso del estudio" },
];

const METODO_PAGO_OPTIONS = [
  { value: "Yape", label: "Yape", sublabel: "Pago móvil inmediato" },
  { value: "Plin", label: "Plin", sublabel: "Pago interbancario" },
  { value: "Transferencia", label: "Transferencia bancaria", sublabel: "BCP / Interbank / BBVA / Scotiabank" },
  { value: "Tarjeta", label: "Tarjeta / Pasarela", sublabel: "Culqi / MercadoPago / Niubiz" },
  { value: "Cortesia", label: "Cortesía / Interno", sublabel: "Sin cobro registrado" },
];

const MESES_OPTIONS = [
  { value: "1", label: "1 periodo (1 mes / 30 días)", sublabel: "Renovación mensual" },
  { value: "3", label: "3 periodos (Trimestral)", sublabel: "90 días" },
  { value: "6", label: "6 periodos (Semestral)", sublabel: "180 días" },
  { value: "12", label: "12 periodos (Anual)", sublabel: "360 días" },
];

interface FeatureFlagsState {
  sire: boolean;
  comprobantes: boolean;
  buzonSol: boolean;
  spot: boolean;
}

function parseFlags(json: string): FeatureFlagsState {
  const defaults: FeatureFlagsState = { sire: true, comprobantes: true, buzonSol: true, spot: true };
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

function SuperAdminContent() {
  const { profile, loadingWorkspace, reloadProfile } = useWorkspace();

  const [activeTab, setActiveTab] = useState<"estudios" | "planes" | "config">("estudios");
  const [searchTerm, setSearchTerm] = useState("");
  const [tenants, setTenants] = useState<TenantAdmin[]>([]);
  const [plans, setPlans] = useState<PlanSuscripcion[]>([]);
  const [pagos, setPagos] = useState<SuscripcionPago[]>([]);
  const [platformConfig, setPlatformConfig] = useState<PlataformaConfig | null>(null);

  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [toast, setToast] = useState<{ text: string; tone: "ok" | "error" } | null>(null);

  // Modal de Gobierno (Plan, Estado, Cuotas, Feature Flags)
  const [govTarget, setGovTarget] = useState<TenantAdmin | null>(null);
  const [planCodigo, setPlanCodigo] = useState<string>("TRIAL");
  const [estado, setEstado] = useState<string>("Active");
  const [govMaxEmpresas, setGovMaxEmpresas] = useState<string>("3");
  const [govMaxTareas, setGovMaxTareas] = useState<string>("0");
  const [govMaxLote, setGovMaxLote] = useState<string>("20");
  const [flags, setFlags] = useState<FeatureFlagsState>({ sire: true, comprobantes: true, buzonSol: true, spot: true });
  const [savingGov, setSavingGov] = useState(false);

  // Modal de Renovación / Activación en 1 clic
  const [renewTarget, setRenewTarget] = useState<TenantAdmin | null>(null);
  const [renewPlanCode, setRenewPlanCode] = useState<string>("ESTUDIO_PRO");
  const [renewMeses, setRenewMeses] = useState<string>("1");
  const [renewMonto, setRenewMonto] = useState<string>("129");
  const [renewMetodo, setRenewMetodo] = useState<string>("Yape");
  const [renewRef, setRenewRef] = useState<string>("");
  const [renewNotas, setRenewNotas] = useState<string>("");
  const [renewSumarCreditos, setRenewSumarCreditos] = useState<boolean>(true);
  const [savingRenew, setSavingRenew] = useState(false);

  // Modal de Créditos
  const [creditTarget, setCreditTarget] = useState<TenantAdmin | null>(null);
  const [cantidad, setCantidad] = useState<string>("500");
  const [motivo, setMotivo] = useState<string>("Recarga de créditos");
  const [savingCredit, setSavingCredit] = useState(false);

  // Modal de Edición de Plan del Catálogo
  const [editPlan, setEditPlan] = useState<PlanSuscripcion | null>(null);
  const [epNombre, setEpNombre] = useState("");
  const [epDesc, setEpDesc] = useState("");
  const [epPrecio, setEpPrecio] = useState("0");
  const [epDias, setEpDias] = useState("30");
  const [epMaxEmp, setEpMaxEmp] = useState("10");
  const [epMaxUsr, setEpMaxUsr] = useState("2");
  const [epMaxTareas, setEpMaxTareas] = useState("5");
  const [epMaxLote, setEpMaxLote] = useState("200");
  const [epCreditos, setEpCreditos] = useState("500");
  const [epFlags, setEpFlags] = useState<FeatureFlagsState>({ sire: true, comprobantes: true, buzonSol: true, spot: true });
  const [epPublico, setEpPublico] = useState(true);
  const [epDestacado, setEpDestacado] = useState(false);
  const [savingPlan, setSavingPlan] = useState(false);

  // Configuración Comercial
  const [cfgRegPublico, setCfgRegPublico] = useState(true);
  const [cfgDiasTrial, setCfgDiasTrial] = useState("15");
  const [cfgWhatsapp, setCfgWhatsapp] = useState("");
  const [cfgContacto, setCfgContacto] = useState("Equipo RIQSIY SUNAT");
  const [cfgInstrucciones, setCfgInstrucciones] = useState("");
  const [savingConfig, setSavingConfig] = useState(false);

  const toastTimer = useRef<ReturnType<typeof setTimeout> | null>(null);

  const notify = useCallback((text: string, tone: "ok" | "error" = "ok") => {
    setToast({ text, tone });
    if (toastTimer.current) clearTimeout(toastTimer.current);
    toastTimer.current = setTimeout(() => setToast(null), 5000);
  }, []);

  const loadAll = useCallback(async () => {
    if (!profile?.isPlatformAdmin) {
      setLoading(false);
      return;
    }
    setLoading(true);
    setError(null);
    try {
      const [tenantsData, plansData, cfgData, pagosData] = await Promise.all([
        apiRequest<TenantAdmin[]>("/api/v1/superadmin/tenants"),
        apiRequest<PlanSuscripcion[]>("/api/v1/superadmin/plans"),
        apiRequest<PlataformaConfig>("/api/v1/superadmin/config"),
        apiRequest<SuscripcionPago[]>("/api/v1/superadmin/pagos"),
      ]);
      setTenants(tenantsData ?? []);
      setPlans(plansData ?? []);
      setPagos(pagosData ?? []);
      if (cfgData) {
        setPlatformConfig(cfgData);
        setCfgRegPublico(cfgData.registroPublicoHabilitado);
        setCfgDiasTrial(String(cfgData.diasTrial));
        setCfgWhatsapp(cfgData.whatsappVentas);
        setCfgContacto(cfgData.nombreContactoVentas);
        setCfgInstrucciones(cfgData.instruccionesPago);
      }
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "No pudimos cargar la consola de gobierno SaaS.");
    } finally {
      setLoading(false);
    }
  }, [profile?.isPlatformAdmin]);

  useEffect(() => {
    if (!loadingWorkspace) void loadAll();
  }, [loadingWorkspace, loadAll]);

  function openGovernanceModal(t: TenantAdmin) {
    setGovTarget(t);
    setPlanCodigo(t.planCodigo || "TRIAL");
    setEstado(t.estado || "Active");
    setGovMaxEmpresas(String(t.maxEmpresas));
    setGovMaxTareas(String(t.maxTareasProgramadas));
    setGovMaxLote(String(t.maxComprobantesPorLote));
    setFlags(parseFlags(t.featureFlagsJson));
  }

  function handleGovernancePlanChange(newCode: string) {
    setPlanCodigo(newCode);
    const matched = plans.find((p) => p.codigo.toLowerCase() === newCode.toLowerCase());
    if (matched) {
      setGovMaxEmpresas(String(matched.maxEmpresas));
      setGovMaxTareas(String(matched.maxTareasProgramadas));
      setGovMaxLote(String(matched.maxComprobantesPorLote));
      setFlags(parseFlags(matched.featureFlagsJson));
    }
  }

  function openRenewModal(t: TenantAdmin) {
    setRenewTarget(t);
    const defaultPlan =
      plans.find((p) => p.codigo === t.planCodigo && p.codigo !== "TRIAL") ??
      plans.find((p) => p.codigo === "ESTUDIO_PRO") ??
      plans[0];
    const code = defaultPlan?.codigo ?? "ESTUDIO_PRO";
    setRenewPlanCode(code);
    setRenewMeses("1");
    setRenewMonto(String(defaultPlan?.precioMensualSoles ?? 129));
    setRenewMetodo("Yape");
    setRenewRef("");
    setRenewNotas("");
    setRenewSumarCreditos(true);
  }

  function updateRenewQuote(code: string, mesesStr: string) {
    setRenewPlanCode(code);
    setRenewMeses(mesesStr);
    const matched = plans.find((p) => p.codigo === code);
    const m = Math.max(1, Number.parseInt(mesesStr, 10) || 1);
    if (matched) {
      setRenewMonto(String(matched.precioMensualSoles * m));
    }
  }

  function openCreditModal(t: TenantAdmin) {
    setCreditTarget(t);
    setCantidad("500");
    setMotivo("Recarga de créditos");
  }

  function openEditPlanModal(p: PlanSuscripcion) {
    setEditPlan(p);
    setEpNombre(p.nombre);
    setEpDesc(p.descripcion);
    setEpPrecio(String(p.precioMensualSoles));
    setEpDias(String(p.duracionDias));
    setEpMaxEmp(String(p.maxEmpresas));
    setEpMaxUsr(String(p.maxUsuarios));
    setEpMaxTareas(String(p.maxTareasProgramadas));
    setEpMaxLote(String(p.maxComprobantesPorLote));
    setEpCreditos(String(p.creditosMensuales));
    setEpFlags(parseFlags(p.featureFlagsJson));
    setEpPublico(p.esPublico);
    setEpDestacado(p.destacado);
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
          maxEmpresas: Number.parseInt(govMaxEmpresas, 10) || govTarget.maxEmpresas,
          maxTareasProgramadas: Math.max(0, Number.parseInt(govMaxTareas, 10) || 0),
          maxComprobantesPorLote: Number.parseInt(govMaxLote, 10) || govTarget.maxComprobantesPorLote,
        }),
      });
      notify(`Configuración de "${govTarget.nombre}" actualizada.`, "ok");
      setGovTarget(null);
      await loadAll();
      await reloadProfile();
    } catch (err) {
      notify(err instanceof ApiError ? err.message : "No fue posible actualizar el estudio.", "error");
    } finally {
      setSavingGov(false);
    }
  }

  async function handleSaveRenew(e: FormEvent) {
    e.preventDefault();
    if (!renewTarget) return;
    setSavingRenew(true);
    try {
      await apiRequest(`/api/v1/superadmin/tenants/${renewTarget.id}/renew`, {
        method: "POST",
        body: JSON.stringify({
          planCodigo: renewPlanCode,
          meses: Number.parseInt(renewMeses, 10) || 1,
          montoSoles: Number.parseFloat(renewMonto) || 0,
          metodoPago: renewMetodo,
          referenciaOperacion: renewRef.trim() || null,
          notas: renewNotas.trim() || null,
          sumarCreditosDelPlan: renewSumarCreditos,
        }),
      });
      notify(`Plan ${renewPlanCode} activado/renovado para "${renewTarget.nombre}".`, "ok");
      setRenewTarget(null);
      await loadAll();
      await reloadProfile();
    } catch (err) {
      notify(err instanceof ApiError ? err.message : "No se pudo registrar la renovación.", "error");
    } finally {
      setSavingRenew(false);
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
      await loadAll();
      await reloadProfile();
    } catch (err) {
      notify(err instanceof ApiError ? err.message : "No fue posible ajustar los créditos.", "error");
    } finally {
      setSavingCredit(false);
    }
  }

  async function handleSavePlan(e: FormEvent) {
    e.preventDefault();
    if (!editPlan) return;
    setSavingPlan(true);
    try {
      await apiRequest(`/api/v1/superadmin/plans/${editPlan.id}`, {
        method: "PUT",
        body: JSON.stringify({
          nombre: epNombre.trim(),
          descripcion: epDesc.trim(),
          precioMensualSoles: Number.parseFloat(epPrecio) || 0,
          duracionDias: Number.parseInt(epDias, 10) || 30,
          maxEmpresas: Number.parseInt(epMaxEmp, 10) || 1,
          maxUsuarios: Number.parseInt(epMaxUsr, 10) || 1,
          maxTareasProgramadas: Math.max(0, Number.parseInt(epMaxTareas, 10) || 0),
          maxComprobantesPorLote: Number.parseInt(epMaxLote, 10) || 20,
          creditosMensuales: Math.max(0, Number.parseInt(epCreditos, 10) || 0),
          featureFlagsJson: JSON.stringify(epFlags),
          esPublico: epPublico,
          destacado: epDestacado,
          orden: editPlan.orden,
          activo: true,
        }),
      });
      notify(`Plan "${epNombre}" actualizado en el catálogo.`, "ok");
      setEditPlan(null);
      await loadAll();
    } catch (err) {
      notify(err instanceof ApiError ? err.message : "No se pudo actualizar el plan.", "error");
    } finally {
      setSavingPlan(false);
    }
  }

  async function handleSaveConfig(e: FormEvent) {
    e.preventDefault();
    setSavingConfig(true);
    try {
      await apiRequest("/api/v1/superadmin/config", {
        method: "PUT",
        body: JSON.stringify({
          registroPublicoHabilitado: cfgRegPublico,
          diasTrial: Number.parseInt(cfgDiasTrial, 10) || 15,
          whatsappVentas: cfgWhatsapp.trim(),
          nombreContactoVentas: cfgContacto.trim(),
          instruccionesPago: cfgInstrucciones.trim(),
        }),
      });
      notify("Configuración comercial guardada.", "ok");
      await loadAll();
    } catch (err) {
      notify(err instanceof ApiError ? err.message : "No se pudo guardar la configuración.", "error");
    } finally {
      setSavingConfig(false);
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
  const totalTrial = tenants.filter((t) => t.estado === "Trial").length;
  const totalEmpresas = tenants.reduce((acc, t) => acc + t.totalEmpresas, 0);
  const totalCreditos = tenants.reduce((acc, t) => acc + t.creditosDisponibles, 0);

  const normalizedSearch = searchTerm.trim().toLowerCase();
  const filteredTenants = normalizedSearch
    ? tenants.filter((t) =>
        [t.nombre, t.ownerNombre, t.ownerEmail, t.ownerTelefono, t.planCodigo, t.estado]
          .filter(Boolean)
          .some((val) => val!.toLowerCase().includes(normalizedSearch))
      )
    : tenants;

  const planSelectOptions = plans.map((p) => ({
    value: p.codigo,
    label: `${p.nombre} (${p.codigo})`,
    sublabel:
      p.precioMensualSoles === 0
        ? `Gratis · ${p.maxEmpresas} RUCs · ${p.creditosMensuales} créditos`
        : `S/ ${p.precioMensualSoles}/mes · ${p.maxEmpresas} RUCs · ${p.creditosMensuales.toLocaleString("es-PE")} créditos`,
  }));

  return (
    <div className="space-y-6">
      <div className="flex flex-col justify-between gap-4 sm:flex-row sm:items-end">
        <div>
          <div className="inline-flex items-center gap-1.5 rounded-full bg-gray-900 px-2.5 py-0.5 text-[11px] font-semibold text-white">
            <ShieldCheck className="h-3.5 w-3.5" />
            Nivel 1 · Plataforma SaaS
          </div>
          <h1 className="mt-2 text-2xl font-semibold tracking-tight text-gray-900">Gobierno Comercial y Estudios</h1>
          <p className="mt-1 text-sm text-gray-500">
            Administra estudios contables, suscripciones, cuotas de planes, créditos y configuración de ventas.
          </p>
        </div>

        <button
          type="button"
          onClick={() => void loadAll()}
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
          <div className="mt-1 text-xs text-gray-400 tabular-nums">{totalTrial} en prueba gratuita</div>
        </div>
        <div className="rounded-2xl border border-gray-200/80 bg-white p-4">
          <div className="text-xs font-medium text-gray-500">Planes activos (pagos)</div>
          <div className="mt-2 text-2xl font-semibold text-emerald-600 tabular-nums">{totalActivos}</div>
          <div className="mt-1 text-xs text-gray-400 tabular-nums">{pagos.length} renovaciones registradas</div>
        </div>
        <div className="rounded-2xl border border-gray-200/80 bg-white p-4">
          <div className="text-xs font-medium text-gray-500">Empresas (RUCs)</div>
          <div className="mt-2 text-2xl font-semibold text-gray-900 tabular-nums">{totalEmpresas}</div>
        </div>
        <div className="rounded-2xl border border-gray-200/80 bg-white p-4">
          <div className="text-xs font-medium text-gray-500">Créditos en circulación</div>
          <div className="mt-2 text-2xl font-semibold text-blue-700 tabular-nums">
            {totalCreditos.toLocaleString("es-PE")}
          </div>
        </div>
      </div>

      {/* Navegación por Pestañas */}
      <div className="flex w-full flex-wrap gap-1 rounded-2xl border border-gray-200/80 bg-white p-1.5 sm:inline-flex sm:w-auto">
        {(
          [
            { id: "estudios", label: "Estudios", icon: Building2 },
            { id: "planes", label: "Planes y Cuotas", icon: CreditCard },
            { id: "config", label: "Configuración Comercial y Pagos", icon: Sliders },
          ] as const
        ).map((tab) => {
          const Icon = tab.icon;
          const active = activeTab === tab.id;
          return (
            <button
              key={tab.id}
              type="button"
              onClick={() => setActiveTab(tab.id)}
              className={
                active
                  ? "inline-flex min-h-[40px] items-center gap-2 rounded-xl bg-gray-900 px-4 py-2 text-xs font-semibold text-white"
                  : "inline-flex min-h-[40px] items-center gap-2 rounded-xl px-4 py-2 text-xs font-medium text-gray-600 hover:bg-gray-100 hover:text-gray-900"
              }
            >
              <Icon className="h-4 w-4" />
              {tab.label}
            </button>
          );
        })}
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
            onClick={() => void loadAll()}
            className="mt-3 inline-flex min-h-[40px] items-center rounded-xl bg-red-600 px-4 py-2 text-xs font-semibold text-white hover:bg-red-700"
          >
            Reintentar
          </button>
        </div>
      ) : activeTab === "estudios" ? (
        tenants.length === 0 ? (
          <div className="rounded-2xl border border-gray-200/80 bg-white p-12 text-center text-sm text-gray-500">
            No existen estudios contables registrados todavía.
          </div>
        ) : (
          <div className="space-y-3">
            <div className="relative max-w-md">
              <Search className="pointer-events-none absolute top-1/2 left-3.5 h-4 w-4 -translate-y-1/2 text-gray-400" />
              <input
                type="text"
                value={searchTerm}
                onChange={(e) => setSearchTerm(e.target.value)}
                placeholder="Buscar por estudio, nombre, correo o teléfono..."
                aria-label="Buscar estudios"
                className="min-h-[42px] w-full rounded-xl border border-gray-200/80 bg-white pr-9 pl-10 text-sm outline-none focus:border-blue-600"
              />
              {searchTerm && (
                <button
                  type="button"
                  onClick={() => setSearchTerm("")}
                  aria-label="Limpiar búsqueda"
                  className="absolute top-1/2 right-2.5 inline-flex h-7 w-7 -translate-y-1/2 items-center justify-center rounded-lg text-gray-400 hover:bg-gray-100 hover:text-gray-600"
                >
                  <X className="h-3.5 w-3.5" />
                </button>
              )}
            </div>

            {filteredTenants.length === 0 ? (
              <div className="rounded-2xl border border-gray-200/80 bg-white p-10 text-center text-sm text-gray-500">
                No se encontraron estudios que coincidan con &ldquo;{searchTerm}&rdquo;.
              </div>
            ) : (
              <div className="divide-y divide-gray-100 overflow-hidden rounded-2xl border border-gray-200/80 bg-white">
                {filteredTenants.map((t) => {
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
                                : t.estado === "Suspended" || t.estado === "Expired"
                                  ? "rounded-full bg-red-50 px-2.5 py-0.5 text-[11px] font-semibold text-red-700"
                                  : "rounded-full bg-amber-50 px-2.5 py-0.5 text-[11px] font-semibold text-amber-700"
                            }
                          >
                            {t.estado}
                          </span>
                          <span className="text-xs text-gray-400">
                            Vigencia: {formatDate(t.subscriptionEndsAtUtc)}
                          </span>
                        </div>

                        {(t.ownerNombre || t.ownerEmail || t.ownerTelefono) && (
                          <div className="flex flex-wrap items-center gap-x-4 gap-y-1 text-xs text-gray-700">
                            {t.ownerNombre && (
                              <span className="inline-flex items-center gap-1.5 font-medium">
                                <User className="h-3.5 w-3.5 text-gray-400" />
                                {t.ownerNombre}
                              </span>
                            )}
                            {t.ownerEmail && (
                              <span className="inline-flex items-center gap-1.5 text-gray-600">
                                <Mail className="h-3.5 w-3.5 text-gray-400" />
                                {t.ownerEmail}
                              </span>
                            )}
                            {t.ownerTelefono && (
                              <span className="inline-flex items-center gap-1.5 text-gray-600 tabular-nums">
                                <Phone className="h-3.5 w-3.5 text-gray-400" />
                                {t.ownerTelefono}
                              </span>
                            )}
                          </div>
                        )}

                        <div className="flex flex-wrap items-center gap-x-4 gap-y-1 text-xs text-gray-500">
                          <span className="inline-flex items-center gap-1 tabular-nums">
                            <Building2 className="h-3.5 w-3.5 text-gray-400" />
                            {t.totalEmpresas}/{t.maxEmpresas} empresas
                          </span>
                          <span className="inline-flex items-center gap-1 tabular-nums">
                            <CalendarClock className="h-3.5 w-3.5 text-gray-400" />
                            {t.totalTareasProgramadas}/{t.maxTareasProgramadas} tareas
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
                              { label: "SIRE", on: parsedFlags.sire },
                              { label: "Comprobantes", on: parsedFlags.comprobantes },
                              { label: "Buzón SOL", on: parsedFlags.buzonSol },
                              { label: "SPOT", on: parsedFlags.spot },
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
                          onClick={() => openRenewModal(t)}
                          className="inline-flex min-h-[40px] items-center gap-1.5 rounded-xl bg-blue-600 px-3.5 py-2 text-xs font-semibold text-white hover:bg-blue-700"
                        >
                          <Sparkles className="h-4 w-4" />
                          Activar / Renovar
                        </button>
                        <button
                          type="button"
                          onClick={() => openCreditModal(t)}
                          className="inline-flex min-h-[40px] items-center gap-1.5 rounded-xl border border-gray-200 bg-white px-3.5 py-2 text-xs font-semibold text-gray-700 hover:bg-gray-50"
                        >
                          <Coins className="h-4 w-4 text-blue-600" />
                          Créditos
                        </button>
                        <button
                          type="button"
                          onClick={() => openGovernanceModal(t)}
                          className="inline-flex min-h-[40px] items-center gap-1.5 rounded-xl border border-gray-200 bg-white px-3.5 py-2 text-xs font-semibold text-gray-700 hover:bg-gray-50"
                        >
                          <Settings2 className="h-4 w-4" />
                          Cuotas
                        </button>
                      </div>
                    </div>
                  );
                })}
              </div>
            )}
          </div>
        )
      ) : activeTab === "planes" ? (
        <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
          {plans.map((p) => {
            const pFlags = parseFlags(p.featureFlagsJson);
            return (
              <div key={p.id} className="flex flex-col justify-between rounded-2xl border border-gray-200/80 bg-white p-5">
                <div>
                  <div className="flex items-start justify-between gap-3">
                    <div>
                      <div className="flex items-center gap-2">
                        <h3 className="text-base font-semibold text-gray-900">{p.nombre}</h3>
                        <span className="rounded-full bg-gray-100 px-2 py-0.5 text-[11px] font-semibold text-gray-600">
                          {p.codigo}
                        </span>
                      </div>
                      <p className="mt-1 text-xs text-gray-500">{p.descripcion}</p>
                    </div>
                    <div className="text-right tabular-nums">
                      <div className="text-lg font-semibold text-gray-900">
                        {p.precioMensualSoles === 0 ? "Gratis" : `S/ ${p.precioMensualSoles.toFixed(0)}`}
                      </div>
                      <div className="text-[11px] text-gray-400">{p.duracionDias} días</div>
                    </div>
                  </div>

                  <div className="mt-4 grid grid-cols-2 gap-2 text-xs text-gray-700 sm:grid-cols-4">
                    <div className="rounded-xl bg-gray-50 px-3 py-2">
                      <div className="text-[11px] text-gray-500">Empresas</div>
                      <div className="font-semibold tabular-nums">{p.maxEmpresas}</div>
                    </div>
                    <div className="rounded-xl bg-gray-50 px-3 py-2">
                      <div className="text-[11px] text-gray-500">Créditos</div>
                      <div className="font-semibold tabular-nums">{p.creditosMensuales.toLocaleString("es-PE")}</div>
                    </div>
                    <div className="rounded-xl bg-gray-50 px-3 py-2">
                      <div className="text-[11px] text-gray-500">Tareas</div>
                      <div className="font-semibold tabular-nums">{p.maxTareasProgramadas}</div>
                    </div>
                    <div className="rounded-xl bg-gray-50 px-3 py-2">
                      <div className="text-[11px] text-gray-500">Máx. lote</div>
                      <div className="font-semibold tabular-nums">{p.maxComprobantesPorLote}</div>
                    </div>
                  </div>

                  <div className="mt-3 flex flex-wrap gap-1.5">
                    {(
                      [
                        { label: "SIRE", on: pFlags.sire },
                        { label: "Comprobantes", on: pFlags.comprobantes },
                        { label: "Buzón SOL", on: pFlags.buzonSol },
                        { label: "SPOT", on: pFlags.spot },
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

                <div className="mt-4 flex justify-end border-t border-gray-100 pt-3">
                  <button
                    type="button"
                    onClick={() => openEditPlanModal(p)}
                    className="inline-flex min-h-[40px] items-center gap-1.5 rounded-xl border border-gray-200 bg-white px-4 py-2 text-xs font-semibold text-gray-800 hover:bg-gray-50"
                  >
                    <Edit3 className="h-3.5 w-3.5" />
                    Editar cuotas y precio
                  </button>
                </div>
              </div>
            );
          })}
        </div>
      ) : (
        <div className="space-y-6">
          {/* Formulario Configuración Comercial */}
          <form
            onSubmit={(e) => void handleSaveConfig(e)}
            className="space-y-4 rounded-2xl border border-gray-200/80 bg-white p-6"
          >
            <div>
              <h2 className="text-base font-semibold text-gray-900">Configuración Comercial y Registro</h2>
              <p className="text-xs text-gray-500">
                Controla el registro público, los días de prueba gratuita y los datos de contacto mostrados en &ldquo;Mi Plan&rdquo;.
              </p>
            </div>

            <ToggleSwitch
              checked={cfgRegPublico}
              onChange={setCfgRegPublico}
              label="Permitir registro público de nuevos estudios (con prueba gratuita controlada)"
            />

            <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
              <div>
                <label htmlFor="cfgDias" className="mb-1.5 block text-xs font-medium text-gray-700">
                  Días de prueba gratuita (Trial)
                </label>
                <input
                  id="cfgDias"
                  type="number"
                  min={1}
                  max={90}
                  required
                  value={cfgDiasTrial}
                  onChange={(e) => setCfgDiasTrial(e.target.value)}
                  className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3 text-sm tabular-nums outline-none focus:border-blue-600"
                />
              </div>
              <div>
                <label htmlFor="cfgWa" className="mb-1.5 block text-xs font-medium text-gray-700">
                  WhatsApp de ventas (ej. +51999888777)
                </label>
                <input
                  id="cfgWa"
                  type="text"
                  value={cfgWhatsapp}
                  onChange={(e) => setCfgWhatsapp(e.target.value)}
                  placeholder="+51999888777"
                  className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3 text-sm tabular-nums outline-none focus:border-blue-600"
                />
              </div>
              <div>
                <label htmlFor="cfgContacto" className="mb-1.5 block text-xs font-medium text-gray-700">
                  Nombre de contacto comercial
                </label>
                <input
                  id="cfgContacto"
                  type="text"
                  value={cfgContacto}
                  onChange={(e) => setCfgContacto(e.target.value)}
                  className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3 text-sm outline-none focus:border-blue-600"
                />
              </div>
            </div>

            <div>
              <label htmlFor="cfgInstr" className="mb-1.5 block text-xs font-medium text-gray-700">
                Instrucciones de pago (Yape, Plin, cuenta bancaria)
              </label>
              <textarea
                id="cfgInstr"
                rows={3}
                value={cfgInstrucciones}
                onChange={(e) => setCfgInstrucciones(e.target.value)}
                placeholder="Yape/Plin: 999 888 777 (Titular...) · BCP Soles: ..."
                className="w-full rounded-xl border border-gray-200 p-3 text-sm outline-none focus:border-blue-600"
              />
            </div>

            <div className="flex items-center justify-between border-t border-gray-100 pt-4">
              <span className="text-xs text-gray-400">
                {platformConfig ? "Los cambios se aplican de inmediato sin reiniciar el servidor." : ""}
              </span>
              <button
                type="submit"
                disabled={savingConfig}
                className="inline-flex min-h-[40px] items-center gap-2 rounded-xl bg-blue-600 px-5 py-2 text-sm font-semibold text-white hover:bg-blue-700 disabled:opacity-50"
              >
                {savingConfig && <RefreshCw className="h-4 w-4 animate-spin" />}
                Guardar configuración
              </button>
            </div>
          </form>

          {/* Historial de Pagos / Renovaciones */}
          <div className="overflow-hidden rounded-2xl border border-gray-200/80 bg-white">
            <div className="flex items-center gap-2 border-b border-gray-100 px-5 py-3.5">
              <Receipt className="h-4 w-4 text-gray-500" />
              <h3 className="text-sm font-semibold text-gray-900">Historial de renovaciones y pagos</h3>
            </div>
            {pagos.length === 0 ? (
              <div className="p-8 text-center text-sm text-gray-500">
                Aún no se registran pagos o activaciones de planes.
              </div>
            ) : (
              <div className="divide-y divide-gray-100">
                {pagos.map((p) => (
                  <div key={p.id} className="flex flex-wrap items-center justify-between gap-3 px-5 py-3.5 text-sm">
                    <div>
                      <div className="font-medium text-gray-900">
                        {p.tenantNombre ?? "Estudio"} · Plan {p.planCodigo} ({p.meses} {p.meses === 1 ? "mes" : "meses"})
                      </div>
                      <div className="text-xs text-gray-500">
                        {p.metodoPago}
                        {p.referenciaOperacion ? ` · Op. ${p.referenciaOperacion}` : ""}
                        {p.notas ? ` · ${p.notas}` : ""} · {formatDate(p.createdAt)}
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
          </div>
        </div>
      )}

      {/* Modal 1: Activar / Renovar Plan */}
      {renewTarget && (
        <div
          className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 p-4 backdrop-blur-xs"
          onClick={() => setRenewTarget(null)}
        >
          <form
            onSubmit={(e) => void handleSaveRenew(e)}
            onClick={(e) => e.stopPropagation()}
            className="max-h-[90dvh] w-full max-w-lg space-y-4 overflow-y-auto rounded-2xl border border-gray-200 bg-white p-5 shadow-2xl sm:p-6"
          >
            <div className="flex items-center justify-between border-b border-gray-100 pb-3">
              <div>
                <h2 className="text-base font-semibold text-gray-900">Activar o renovar plan</h2>
                <p className="text-xs text-gray-500">{renewTarget.nombre}</p>
              </div>
              <button
                type="button"
                onClick={() => setRenewTarget(null)}
                aria-label="Cerrar"
                className="inline-flex min-h-[40px] min-w-[40px] items-center justify-center rounded-xl text-gray-500 hover:bg-gray-100"
              >
                <X className="h-5 w-5" />
              </button>
            </div>

            <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
              <div>
                <span className="mb-1.5 block text-xs font-medium text-gray-700">Plan a activar</span>
                <CustomSelect
                  ariaLabel="Plan"
                  value={renewPlanCode}
                  onChange={(v) => updateRenewQuote(v, renewMeses)}
                  options={planSelectOptions}
                />
              </div>
              <div>
                <span className="mb-1.5 block text-xs font-medium text-gray-700">Duración</span>
                <CustomSelect
                  ariaLabel="Duración"
                  value={renewMeses}
                  onChange={(v) => updateRenewQuote(renewPlanCode, v)}
                  options={MESES_OPTIONS}
                />
              </div>
            </div>

            <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
              <div>
                <label htmlFor="renMonto" className="mb-1.5 block text-xs font-medium text-gray-700">
                  Monto cobrado (S/)
                </label>
                <input
                  id="renMonto"
                  type="number"
                  step="0.01"
                  min={0}
                  required
                  value={renewMonto}
                  onChange={(e) => setRenewMonto(e.target.value)}
                  className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3 text-sm tabular-nums outline-none focus:border-blue-600"
                />
              </div>
              <div>
                <span className="mb-1.5 block text-xs font-medium text-gray-700">Método de pago</span>
                <CustomSelect
                  ariaLabel="Método de pago"
                  value={renewMetodo}
                  onChange={setRenewMetodo}
                  options={METODO_PAGO_OPTIONS}
                />
              </div>
            </div>

            <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
              <div>
                <label htmlFor="renRef" className="mb-1.5 block text-xs font-medium text-gray-700">
                  N° operación / referencia (opcional)
                </label>
                <input
                  id="renRef"
                  type="text"
                  value={renewRef}
                  onChange={(e) => setRenewRef(e.target.value)}
                  placeholder="Ej. YAPE-849201"
                  className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3 text-sm outline-none focus:border-blue-600"
                />
              </div>
              <div>
                <label htmlFor="renNota" className="mb-1.5 block text-xs font-medium text-gray-700">
                  Nota interna (opcional)
                </label>
                <input
                  id="renNota"
                  type="text"
                  value={renewNotas}
                  onChange={(e) => setRenewNotas(e.target.value)}
                  placeholder="Ej. Promo primer mes"
                  className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3 text-sm outline-none focus:border-blue-600"
                />
              </div>
            </div>

            <ToggleSwitch
              checked={renewSumarCreditos}
              onChange={setRenewSumarCreditos}
              label="Sumar automáticamente los créditos mensuales incluidos en este plan"
            />

            <div className="flex items-center justify-end gap-3 border-t border-gray-100 pt-4">
              <button
                type="button"
                onClick={() => setRenewTarget(null)}
                className="inline-flex min-h-[40px] items-center rounded-xl border border-gray-200 px-4 py-2 text-sm font-medium text-gray-700 hover:bg-gray-50"
              >
                Cancelar
              </button>
              <button
                type="submit"
                disabled={savingRenew}
                className="inline-flex min-h-[40px] items-center gap-2 rounded-xl bg-blue-600 px-5 py-2 text-sm font-semibold text-white hover:bg-blue-700 disabled:opacity-50"
              >
                {savingRenew && <RefreshCw className="h-4 w-4 animate-spin" />}
                Confirmar activación
              </button>
            </div>
          </form>
        </div>
      )}

      {/* Modal 2: Gobierno (Plan, Estado, Cuotas y Módulos) */}
      {govTarget && (
        <div
          className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 p-4 backdrop-blur-xs"
          onClick={() => setGovTarget(null)}
        >
          <form
            onSubmit={(e) => void handleSaveGovernance(e)}
            onClick={(e) => e.stopPropagation()}
            className="max-h-[90dvh] w-full max-w-lg space-y-4 overflow-y-auto rounded-2xl border border-gray-200 bg-white p-5 shadow-2xl sm:p-6"
          >
            <div className="flex items-center justify-between border-b border-gray-100 pb-3">
              <div>
                <h2 className="text-base font-semibold text-gray-900">Cuotas y módulos</h2>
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
                <span className="mb-1.5 block text-xs font-medium text-gray-700">Plan</span>
                <CustomSelect
                  ariaLabel="Plan"
                  value={planCodigo}
                  onChange={handleGovernancePlanChange}
                  options={planSelectOptions}
                />
              </div>
              <div>
                <span className="mb-1.5 block text-xs font-medium text-gray-700">Estado</span>
                <CustomSelect ariaLabel="Estado" value={estado} onChange={setEstado} options={ESTADO_OPTIONS} />
              </div>
            </div>

            <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
              <div>
                <label htmlFor="govEmp" className="mb-1 block text-xs font-medium text-gray-700">
                  Máx. empresas
                </label>
                <input
                  id="govEmp"
                  type="number"
                  min={1}
                  value={govMaxEmpresas}
                  onChange={(e) => setGovMaxEmpresas(e.target.value)}
                  className="min-h-[40px] w-full rounded-xl border border-gray-200 px-3 text-sm tabular-nums outline-none focus:border-blue-600"
                />
              </div>
              <div>
                <label htmlFor="govTar" className="mb-1 block text-xs font-medium text-gray-700">
                  Máx. tareas
                </label>
                <input
                  id="govTar"
                  type="number"
                  min={0}
                  value={govMaxTareas}
                  onChange={(e) => setGovMaxTareas(e.target.value)}
                  className="min-h-[40px] w-full rounded-xl border border-gray-200 px-3 text-sm tabular-nums outline-none focus:border-blue-600"
                />
              </div>
              <div>
                <label htmlFor="govLot" className="mb-1 block text-xs font-medium text-gray-700">
                  Máx. por lote
                </label>
                <input
                  id="govLot"
                  type="number"
                  min={1}
                  value={govMaxLote}
                  onChange={(e) => setGovMaxLote(e.target.value)}
                  className="min-h-[40px] w-full rounded-xl border border-gray-200 px-3 text-sm tabular-nums outline-none focus:border-blue-600"
                />
              </div>
            </div>

            <div className="space-y-2.5 border-t border-gray-100 pt-3">
              <div className="text-xs font-semibold uppercase tracking-wider text-gray-500">Módulos habilitados</div>
              <ToggleSwitch
                checked={flags.sire}
                onChange={(v) => setFlags((f) => ({ ...f, sire: v }))}
                label="Libros SIRE (RCE Compras y RVIE Ventas)"
              />
              <ToggleSwitch
                checked={flags.comprobantes}
                onChange={(v) => setFlags((f) => ({ ...f, comprobantes: v }))}
                label="Comprobantes (Validación masiva, Descarga XML/CDR/PDF y Conversor)"
              />
              <ToggleSwitch
                checked={flags.buzonSol}
                onChange={(v) => setFlags((f) => ({ ...f, buzonSol: v }))}
                label="Buzón Electrónico SOL y Tareas Programadas"
              />
              <ToggleSwitch
                checked={flags.spot}
                onChange={(v) => setFlags((f) => ({ ...f, spot: v }))}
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

      {/* Modal 3: Ajuste de Créditos */}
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
                placeholder="Ej. Paquete adicional de 500 créditos"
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

      {/* Modal 4: Editar Plan del Catálogo */}
      {editPlan && (
        <div
          className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 p-4 backdrop-blur-xs"
          onClick={() => setEditPlan(null)}
        >
          <form
            onSubmit={(e) => void handleSavePlan(e)}
            onClick={(e) => e.stopPropagation()}
            className="max-h-[90vh] w-full max-w-lg space-y-4 overflow-y-auto rounded-2xl border border-gray-200 bg-white p-6 shadow-2xl"
          >
            <div className="flex items-center justify-between border-b border-gray-100 pb-3">
              <div>
                <h2 className="text-base font-semibold text-gray-900">Editar plan {editPlan.codigo}</h2>
                <p className="text-xs text-gray-500">Define las cuotas por defecto para este nivel comercial.</p>
              </div>
              <button
                type="button"
                onClick={() => setEditPlan(null)}
                aria-label="Cerrar"
                className="inline-flex min-h-[40px] min-w-[40px] items-center justify-center rounded-xl text-gray-500 hover:bg-gray-100"
              >
                <X className="h-5 w-5" />
              </button>
            </div>

            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <div>
                <label htmlFor="epNom" className="mb-1 block text-xs font-medium text-gray-700">Nombre visible</label>
                <input
                  id="epNom"
                  type="text"
                  required
                  value={epNombre}
                  onChange={(e) => setEpNombre(e.target.value)}
                  className="min-h-[40px] w-full rounded-xl border border-gray-200 px-3 text-sm outline-none focus:border-blue-600"
                />
              </div>
              <div>
                <label htmlFor="epPre" className="mb-1 block text-xs font-medium text-gray-700">Precio (S/)</label>
                <input
                  id="epPre"
                  type="number"
                  step="0.01"
                  min={0}
                  required
                  value={epPrecio}
                  onChange={(e) => setEpPrecio(e.target.value)}
                  className="min-h-[40px] w-full rounded-xl border border-gray-200 px-3 text-sm tabular-nums outline-none focus:border-blue-600"
                />
              </div>
            </div>

            <div>
              <label htmlFor="epDesc" className="mb-1 block text-xs font-medium text-gray-700">Descripción</label>
              <input
                id="epDesc"
                type="text"
                value={epDesc}
                onChange={(e) => setEpDesc(e.target.value)}
                className="min-h-[40px] w-full rounded-xl border border-gray-200 px-3 text-sm outline-none focus:border-blue-600"
              />
            </div>

            <div className="grid grid-cols-2 gap-3 sm:grid-cols-3">
              <div>
                <label htmlFor="epDias" className="mb-1 block text-xs font-medium text-gray-700">Duración (días)</label>
                <input
                  id="epDias"
                  type="number"
                  min={1}
                  value={epDias}
                  onChange={(e) => setEpDias(e.target.value)}
                  className="min-h-[40px] w-full rounded-xl border border-gray-200 px-3 text-sm tabular-nums outline-none focus:border-blue-600"
                />
              </div>
              <div>
                <label htmlFor="epEmp" className="mb-1 block text-xs font-medium text-gray-700">Máx. empresas</label>
                <input
                  id="epEmp"
                  type="number"
                  min={1}
                  value={epMaxEmp}
                  onChange={(e) => setEpMaxEmp(e.target.value)}
                  className="min-h-[40px] w-full rounded-xl border border-gray-200 px-3 text-sm tabular-nums outline-none focus:border-blue-600"
                />
              </div>
              <div>
                <label htmlFor="epCred" className="mb-1 block text-xs font-medium text-gray-700">Créditos/periodo</label>
                <input
                  id="epCred"
                  type="number"
                  min={0}
                  value={epCreditos}
                  onChange={(e) => setEpCreditos(e.target.value)}
                  className="min-h-[40px] w-full rounded-xl border border-gray-200 px-3 text-sm tabular-nums outline-none focus:border-blue-600"
                />
              </div>
              <div>
                <label htmlFor="epTar" className="mb-1 block text-xs font-medium text-gray-700">Máx. tareas</label>
                <input
                  id="epTar"
                  type="number"
                  min={0}
                  value={epMaxTareas}
                  onChange={(e) => setEpMaxTareas(e.target.value)}
                  className="min-h-[40px] w-full rounded-xl border border-gray-200 px-3 text-sm tabular-nums outline-none focus:border-blue-600"
                />
              </div>
              <div>
                <label htmlFor="epLote" className="mb-1 block text-xs font-medium text-gray-700">Máx. por lote</label>
                <input
                  id="epLote"
                  type="number"
                  min={1}
                  value={epMaxLote}
                  onChange={(e) => setEpMaxLote(e.target.value)}
                  className="min-h-[40px] w-full rounded-xl border border-gray-200 px-3 text-sm tabular-nums outline-none focus:border-blue-600"
                />
              </div>
              <div>
                <label htmlFor="epUsr" className="mb-1 block text-xs font-medium text-gray-700">Máx. usuarios</label>
                <input
                  id="epUsr"
                  type="number"
                  min={1}
                  value={epMaxUsr}
                  onChange={(e) => setEpMaxUsr(e.target.value)}
                  className="min-h-[40px] w-full rounded-xl border border-gray-200 px-3 text-sm tabular-nums outline-none focus:border-blue-600"
                />
              </div>
            </div>

            <div className="space-y-2 border-t border-gray-100 pt-3">
              <ToggleSwitch
                checked={epFlags.sire}
                onChange={(v) => setEpFlags((f) => ({ ...f, sire: v }))}
                label="Incluir SIRE"
              />
              <ToggleSwitch
                checked={epFlags.comprobantes}
                onChange={(v) => setEpFlags((f) => ({ ...f, comprobantes: v }))}
                label="Incluir Comprobantes y XML→PDF"
              />
              <ToggleSwitch
                checked={epFlags.buzonSol}
                onChange={(v) => setEpFlags((f) => ({ ...f, buzonSol: v }))}
                label="Incluir Buzón SOL"
              />
              <ToggleSwitch
                checked={epFlags.spot}
                onChange={(v) => setEpFlags((f) => ({ ...f, spot: v }))}
                label="Incluir SPOT SUNAT"
              />
              <ToggleSwitch checked={epPublico} onChange={setEpPublico} label="Visible en Mi Plan" />
              <ToggleSwitch checked={epDestacado} onChange={setEpDestacado} label="Marcar como plan Recomendado" />
            </div>

            <div className="flex items-center justify-end gap-3 border-t border-gray-100 pt-4">
              <button
                type="button"
                onClick={() => setEditPlan(null)}
                className="inline-flex min-h-[40px] items-center rounded-xl border border-gray-200 px-4 py-2 text-sm font-medium text-gray-700 hover:bg-gray-50"
              >
                Cancelar
              </button>
              <button
                type="submit"
                disabled={savingPlan}
                className="inline-flex min-h-[40px] items-center gap-2 rounded-xl bg-blue-600 px-5 py-2 text-sm font-semibold text-white hover:bg-blue-700 disabled:opacity-50"
              >
                {savingPlan && <RefreshCw className="h-4 w-4 animate-spin" />}
                Guardar plan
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
