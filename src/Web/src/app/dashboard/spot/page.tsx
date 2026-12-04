"use client";

import { useCallback, useEffect, useMemo, useRef, useState, type FormEvent } from "react";
import {
  AlertTriangle,
  CalendarRange,
  CheckCircle2,
  Download,
  Landmark,
  RefreshCw,
  Search,
  X,
} from "lucide-react";
import { AppShell, useWorkspace } from "@/components/layout/app-shell";
import { CustomSelect } from "@/components/ui/custom-select";
import { Skeleton } from "@/components/ui/skeleton";
import { ApiError, apiDownloadFile, apiRequest } from "@/lib/api-client";
import { createSunatProgressConnection } from "@/lib/sunat-hub";
import type {
  ConsultarSpotResponse,
  SpotConsulta,
  SpotConsultaDetail,
  SunatJobProgressEvent,
} from "@/lib/types";

const TIPO_SPOT_OPTIONS = [
  { value: "Detracciones", label: "Detracciones (SPOT)", sublabel: "Constancias de depósito BN / SUNAT" },
  { value: "Percepciones", label: "Percepciones", sublabel: "Comprobantes de percepción IGV" },
  { value: "Retenciones", label: "Retenciones", sublabel: "Comprobantes de retención IGV" },
];

const ROL_OPTIONS = [
  { value: "Sujeto", label: "Como Proveedor / Sujeto", sublabel: "Operaciones donde te detrajeron o retuvieron" },
  { value: "Agente", label: "Como Adquirente / Agente", sublabel: "Operaciones que pagaste o emitiste" },
];

function getDefaultDateRange(): { inicio: string; fin: string } {
  const now = new Date();
  const firstDay = new Date(now.getFullYear(), now.getMonth(), 1);
  const fmt = (d: Date) =>
    `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
  return { inicio: fmt(firstDay), fin: fmt(now) };
}

function estimateMonthlyWindows(inicio: string, fin: string): number {
  if (!inicio || !fin || fin < inicio) return 0;
  const [y1, m1] = inicio.split("-").map(Number);
  const [y2, m2] = fin.split("-").map(Number);
  if (!y1 || !m1 || !y2 || !m2) return 0;
  return Math.max(1, (y2 - y1) * 12 + (m2 - m1) + 1);
}

function formatMoney(amount: number, moneda = "PEN"): string {
  const prefix = moneda === "USD" ? "US$" : "S/";
  return `${prefix} ${amount.toLocaleString("es-PE", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;
}

function SpotContent() {
  const { activeEmpresa, activeEmpresaId, loadingWorkspace } = useWorkspace();
  const defaultRange = useMemo(() => getDefaultDateRange(), []);

  const [tipoSpot, setTipoSpot] = useState<string>("Detracciones");
  const [rol, setRol] = useState<string>("Sujeto");
  const [fechaInicio, setFechaInicio] = useState<string>(defaultRange.inicio);
  const [fechaFin, setFechaFin] = useState<string>(defaultRange.fin);

  const [consultas, setConsultas] = useState<SpotConsulta[]>([]);
  const [selectedId, setSelectedId] = useState<string>("");
  const [detail, setDetail] = useState<SpotConsultaDetail | null>(null);
  const [search, setSearch] = useState<string>("");

  const [loading, setLoading] = useState(true);
  const [submitting, setSubmitting] = useState(false);
  const [exporting, setExporting] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [toast, setToast] = useState<{ text: string; tone: "ok" | "error" } | null>(null);
  const [liveProgress, setLiveProgress] = useState<SunatJobProgressEvent | null>(null);

  const toastTimer = useRef<ReturnType<typeof setTimeout> | null>(null);

  const notify = useCallback((text: string, tone: "ok" | "error" = "ok") => {
    setToast({ text, tone });
    if (toastTimer.current) clearTimeout(toastTimer.current);
    toastTimer.current = setTimeout(() => setToast(null), 5000);
  }, []);

  const loadConsultas = useCallback(async () => {
    if (!activeEmpresaId) {
      setConsultas([]);
      setSelectedId("");
      setDetail(null);
      setLoading(false);
      return;
    }

    setLoading(true);
    setError(null);
    try {
      const list = await apiRequest<SpotConsulta[]>(
        `/api/v1/spot/consultas?empresaId=${encodeURIComponent(activeEmpresaId)}`
      );
      const safe = list ?? [];
      setConsultas(safe);
      setSelectedId((curr) => (curr && safe.some((c) => c.id === curr) ? curr : (safe[0]?.id ?? "")));
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "No pudimos cargar tus consultas SPOT.");
    } finally {
      setLoading(false);
    }
  }, [activeEmpresaId]);

  const loadDetail = useCallback(async (consultaId: string, q: string) => {
    if (!consultaId) {
      setDetail(null);
      return;
    }
    try {
      const params = q.trim() ? `?search=${encodeURIComponent(q.trim())}` : "";
      const data = await apiRequest<SpotConsultaDetail>(`/api/v1/spot/consultas/${consultaId}${params}`);
      setDetail(data);
    } catch {
      setDetail(null);
    }
  }, []);

  useEffect(() => {
    if (!loadingWorkspace) void loadConsultas();
  }, [loadingWorkspace, loadConsultas]);

  useEffect(() => {
    void loadDetail(selectedId, search);
  }, [selectedId, search, loadDetail]);

  useEffect(() => {
    let active = true;
    const conn = createSunatProgressConnection((evt) => {
      if (!active || evt.tipoOperacion !== "consulta_spot") return;
      setLiveProgress(evt);
      if (evt.estado === "completado") {
        setSubmitting(false);
        notify(evt.mensaje, "ok");
        void loadConsultas();
      } else if (evt.estado === "error") {
        setSubmitting(false);
        notify(evt.mensaje, "error");
        void loadConsultas();
      }
    });

    void conn.start().catch(() => {});
    return () => {
      active = false;
      void conn.stop().catch(() => {});
    };
  }, [loadConsultas, notify]);

  async function handleConsultar(e: FormEvent) {
    e.preventDefault();
    if (!activeEmpresaId) return;

    setSubmitting(true);
    setLiveProgress({
      tenantId: "",
      empresaId: activeEmpresaId,
      jobId: "",
      tipoOperacion: "consulta_spot",
      estado: "en_progreso",
      porcentaje: 5,
      mensaje: `Iniciando consulta de ${tipoSpot} en SUNAT...`,
      timestampUtc: new Date().toISOString(),
    });

    try {
      const res = await apiRequest<ConsultarSpotResponse>("/api/v1/spot/consultas", {
        method: "POST",
        body: JSON.stringify({
          empresaId: activeEmpresaId,
          tipoSpot,
          rolContribuyente: rol,
          fechaInicio,
          fechaFin,
        }),
      });
      if (res) {
        setSelectedId(res.consulta.id);
        notify(res.mensaje, "ok");
        await loadConsultas();
      }
    } catch (err) {
      setSubmitting(false);
      setLiveProgress(null);
      notify(err instanceof ApiError ? err.message : "No fue posible iniciar la consulta SPOT.", "error");
    }
  }

  async function handleExportExcel() {
    if (!selectedId || !detail) return;
    setExporting(true);
    try {
      const name = `SPOT_${detail.consulta.tipoSpot}_${detail.consulta.empresaRuc}_${detail.consulta.fechaInicio}.xlsx`;
      await apiDownloadFile(`/api/v1/spot/consultas/${selectedId}/export-excel`, name);
      notify("Archivo Excel descargado.", "ok");
    } catch (err) {
      notify(err instanceof ApiError ? err.message : "No pudimos exportar el archivo Excel.", "error");
    } finally {
      setExporting(false);
    }
  }

  const windowsEstimate = estimateMonthlyWindows(fechaInicio, fechaFin);

  return (
    <div className="space-y-6">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight text-gray-900">SPOT SUNAT</h1>
        <p className="mt-1 text-sm text-gray-500">
          Consulta Detracciones, Percepciones y Retenciones con particionamiento automático de fechas y consolidación en Excel.
        </p>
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

      {/* Formulario de consulta SPOT */}
      <form onSubmit={(e) => void handleConsultar(e)} className="space-y-4 rounded-2xl border border-gray-200/80 bg-white p-5">
        <div className="grid grid-cols-1 gap-4 md:grid-cols-2 lg:grid-cols-4">
          <div>
            <span className="mb-1.5 block text-xs font-medium text-gray-700">Operación SPOT</span>
            <CustomSelect
              ariaLabel="Tipo de operación SPOT"
              value={tipoSpot}
              onChange={setTipoSpot}
              options={TIPO_SPOT_OPTIONS}
            />
          </div>

          <div>
            <span className="mb-1.5 block text-xs font-medium text-gray-700">Rol del contribuyente</span>
            <CustomSelect
              ariaLabel="Rol del contribuyente"
              value={rol}
              onChange={setRol}
              options={ROL_OPTIONS}
            />
          </div>

          <div>
            <label htmlFor="spotIni" className="mb-1.5 block text-xs font-medium text-gray-700">
              Fecha inicio
            </label>
            <input
              id="spotIni"
              type="date"
              required
              value={fechaInicio}
              onChange={(e) => setFechaInicio(e.target.value)}
              className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3 text-sm tabular-nums outline-none focus:border-blue-600"
            />
          </div>

          <div>
            <label htmlFor="spotFin" className="mb-1.5 block text-xs font-medium text-gray-700">
              Fecha fin
            </label>
            <input
              id="spotFin"
              type="date"
              required
              value={fechaFin}
              onChange={(e) => setFechaFin(e.target.value)}
              className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3 text-sm tabular-nums outline-none focus:border-blue-600"
            />
          </div>
        </div>

        <div className="flex flex-col justify-between gap-3 border-t border-gray-100 pt-4 sm:flex-row sm:items-center">
          <div className="flex items-center gap-2 text-xs text-gray-500">
            <CalendarRange className="h-4 w-4 text-blue-600" />
            {activeEmpresa ? (
              <span>
                Empresa activa: <strong className="text-gray-800">{activeEmpresa.razonSocial}</strong> ·{" "}
                <span className="tabular-nums">{windowsEstimate}</span> ventana{windowsEstimate === 1 ? "" : "s"} mensual{windowsEstimate === 1 ? "" : "es"} automática{windowsEstimate === 1 ? "" : "s"}
              </span>
            ) : (
              <span>Registra y selecciona una empresa para consultar SPOT.</span>
            )}
          </div>

          <button
            type="submit"
            disabled={submitting || !activeEmpresaId || windowsEstimate === 0}
            className="inline-flex min-h-[42px] items-center justify-center gap-2 rounded-xl bg-blue-600 px-5 py-2 text-sm font-semibold text-white hover:bg-blue-700 disabled:opacity-50"
          >
            {submitting ? <RefreshCw className="h-4 w-4 animate-spin" /> : <Landmark className="h-4 w-4" />}
            {submitting ? "Consultando SUNAT..." : "Consultar SPOT"}
          </button>
        </div>

        {liveProgress && (
          <div className="border-t border-gray-100 pt-4">
            <div className="flex items-center justify-between text-xs font-medium">
              <span
                className={
                  liveProgress.estado === "error"
                    ? "text-red-700"
                    : liveProgress.estado === "completado"
                      ? "text-emerald-700"
                      : "text-blue-700"
                }
              >
                {liveProgress.mensaje}
              </span>
              <span className="text-gray-500 tabular-nums">{liveProgress.porcentaje}%</span>
            </div>
            <div className="mt-1.5 h-2 w-full overflow-hidden rounded-full bg-gray-100">
              <div
                className={
                  liveProgress.estado === "error"
                    ? "h-full bg-red-500 transition-all"
                    : liveProgress.estado === "completado"
                      ? "h-full bg-emerald-500 transition-all"
                      : "h-full bg-blue-600 transition-all"
                }
                style={{ width: `${liveProgress.porcentaje}%` }}
              />
            </div>
          </div>
        )}
      </form>

      {/* Historial y resultados */}
      {loading ? (
        <div className="space-y-3">
          <Skeleton className="h-24 w-full" />
          <Skeleton className="h-48 w-full" />
        </div>
      ) : error ? (
        <div className="rounded-2xl border border-red-200 bg-red-50 p-6 text-center">
          <p className="text-sm font-medium text-red-800">{error}</p>
          <button
            type="button"
            onClick={() => void loadConsultas()}
            className="mt-3 inline-flex min-h-[40px] items-center rounded-xl bg-red-600 px-4 py-2 text-xs font-semibold text-white hover:bg-red-700"
          >
            Reintentar
          </button>
        </div>
      ) : consultas.length === 0 ? (
        <div className="rounded-2xl border border-gray-200/80 bg-white p-12 text-center">
          <Landmark className="mx-auto h-10 w-10 text-gray-300" />
          <h2 className="mt-4 text-base font-semibold text-gray-900">
            Aún no has realizado consultas SPOT
          </h2>
          <p className="mt-1 text-sm text-gray-500">
            Selecciona Detracciones, Percepciones o Retenciones y el rango de fechas arriba para consolidar los registros oficiales de SUNAT.
          </p>
        </div>
      ) : (
        <>
          <div className="flex flex-col justify-between gap-4 sm:flex-row sm:items-end">
            <div className="w-full sm:max-w-md">
              <span className="mb-1.5 block text-xs font-medium text-gray-600">Consultas recientes</span>
              <CustomSelect
                ariaLabel="Seleccionar consulta SPOT"
                value={selectedId}
                onChange={setSelectedId}
                options={consultas.map((c) => ({
                  value: c.id,
                  label: `${c.tipoSpot} (${c.rolContribuyente}) · ${c.fechaInicio} a ${c.fechaFin}`,
                  sublabel: `${c.totalRegistros} registros · ${c.estado}`,
                }))}
              />
            </div>

            {detail && (
              <button
                type="button"
                disabled={exporting}
                onClick={() => void handleExportExcel()}
                className="inline-flex min-h-[42px] items-center gap-2 rounded-xl bg-gray-900 px-4 py-2 text-xs font-semibold text-white hover:bg-gray-800 disabled:opacity-50"
              >
                <Download className="h-4 w-4" />
                {exporting ? "Exportando..." : "Exportar Excel"}
              </button>
            )}
          </div>

          {detail && (
            <>
              {detail.consulta.mensajeError && (
                <div
                  role="alert"
                  className="flex items-start gap-3 rounded-2xl border border-amber-200 bg-amber-50 px-4 py-3 text-sm text-amber-900"
                >
                  <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0 text-amber-600" />
                  <span>{detail.consulta.mensajeError}</span>
                </div>
              )}

              <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
                <div className="rounded-2xl border border-gray-200/80 bg-white p-4">
                  <div className="text-xs font-medium text-gray-500">Registros consolidados</div>
                  <div className="mt-2 text-2xl font-semibold text-gray-900 tabular-nums">
                    {detail.consulta.totalRegistros}
                  </div>
                </div>
                <div className="rounded-2xl border border-gray-200/80 bg-white p-4">
                  <div className="text-xs font-medium text-gray-500">Monto total {detail.consulta.tipoSpot}</div>
                  <div className="mt-2 text-2xl font-semibold text-blue-700 tabular-nums">
                    {formatMoney(detail.consulta.montoTotal)}
                  </div>
                </div>
                <div className="rounded-2xl border border-gray-200/80 bg-white p-4">
                  <div className="text-xs font-medium text-gray-500">Ventanas mensuales consultadas</div>
                  <div className="mt-2 text-2xl font-semibold text-gray-900 tabular-nums">
                    {detail.consulta.totalVentanas}
                  </div>
                </div>
              </div>

              <div className="relative max-w-sm">
                <Search className="pointer-events-none absolute top-1/2 left-3 h-4 w-4 -translate-y-1/2 text-gray-400" />
                <input
                  type="text"
                  value={search}
                  onChange={(e) => setSearch(e.target.value)}
                  placeholder="Filtrar por constancia, RUC o serie..."
                  className="min-h-[42px] w-full rounded-xl border border-gray-200 bg-white pr-3 pl-9 text-sm outline-none focus:border-blue-600"
                />
              </div>

              {detail.registros.length === 0 ? (
                <div className="rounded-2xl border border-gray-200/80 bg-white p-8 text-center text-sm text-gray-500">
                  No se encontraron registros para el rango o filtro aplicado.
                </div>
              ) : (
                <div className="overflow-x-auto rounded-2xl border border-gray-200/80 bg-white">
                  <table className="min-w-full divide-y divide-gray-100 text-left text-sm">
                    <thead className="bg-[#FAFAFA] text-xs font-medium text-gray-500">
                      <tr>
                        <th className="px-4 py-3">Fecha</th>
                        <th className="px-4 py-3">Constancia</th>
                        <th className="px-4 py-3">Contraparte</th>
                        <th className="px-4 py-3">Comprobante</th>
                        <th className="px-4 py-3 text-right">Base</th>
                        <th className="px-4 py-3 text-right">Monto SPOT</th>
                        <th className="px-4 py-3">Estado</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-gray-100">
                      {detail.registros.map((r, i) => (
                        <tr key={`${r.claveUnica}-${i}`} className="hover:bg-gray-50/70">
                          <td className="px-4 py-3 text-xs text-gray-600 tabular-nums">{r.fechaOperacion}</td>
                          <td className="px-4 py-3 font-medium text-gray-900 tabular-nums">{r.numeroConstancia}</td>
                          <td className="px-4 py-3">
                            <div className="font-medium text-gray-900">{r.razonSocialContraparte || "—"}</div>
                            <div className="text-xs text-gray-500 tabular-nums">{r.rucContraparte}</div>
                          </td>
                          <td className="px-4 py-3 text-xs text-gray-700 tabular-nums">{r.serieNumero || "—"}</td>
                          <td className="px-4 py-3 text-right text-gray-700 tabular-nums">
                            {formatMoney(r.montoBase, r.moneda)}
                          </td>
                          <td className="px-4 py-3 text-right font-semibold text-gray-900 tabular-nums">
                            {formatMoney(r.montoSpot, r.moneda)}
                          </td>
                          <td className="px-4 py-3">
                            <span className="inline-flex rounded-full bg-emerald-50 px-2.5 py-0.5 text-xs font-medium text-emerald-700">
                              {r.estado || "Registrado"}
                            </span>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
            </>
          )}
        </>
      )}
    </div>
  );
}

export default function SpotPage() {
  return (
    <AppShell>
      <SpotContent />
    </AppShell>
  );
}
