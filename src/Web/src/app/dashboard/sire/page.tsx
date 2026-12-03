"use client";

import Link from "next/link";
import { useCallback, useEffect, useMemo, useRef, useState, type FormEvent } from "react";
import {
  AlertCircle,
  BookmarkPlus,
  CheckCircle2,
  Download,
  FileSpreadsheet,
  RefreshCw,
  Search,
  ShieldCheck,
  Trash2,
  X,
} from "lucide-react";
import { AppShell, useWorkspace } from "@/components/layout/app-shell";
import { CustomSelect } from "@/components/ui/custom-select";
import { Skeleton } from "@/components/ui/skeleton";
import { ApiError, apiDownloadFile, apiRequest } from "@/lib/api-client";
import { createSunatProgressConnection } from "@/lib/sunat-hub";
import type {
  ConsultarSireResponse,
  ListaComprobantes,
  SireComprobantesPage,
  SirePropuesta,
  SunatJobProgressEvent,
  ValidarCpeResponse,
} from "@/lib/types";

const MESES = [
  { value: "01", label: "Enero" },
  { value: "02", label: "Febrero" },
  { value: "03", label: "Marzo" },
  { value: "04", label: "Abril" },
  { value: "05", label: "Mayo" },
  { value: "06", label: "Junio" },
  { value: "07", label: "Julio" },
  { value: "08", label: "Agosto" },
  { value: "09", label: "Septiembre" },
  { value: "10", label: "Octubre" },
  { value: "11", label: "Noviembre" },
  { value: "12", label: "Diciembre" },
];

const TIPO_CPE_OPTIONS = [
  { value: "", label: "Todos los tipos" },
  { value: "01", label: "01 · Factura" },
  { value: "03", label: "03 · Boleta de Venta" },
  { value: "07", label: "07 · Nota de Crédito" },
  { value: "08", label: "08 · Nota de Débito" },
  { value: "14", label: "14 · Recibo de Servicios" },
];

const ESTADO_VAL_OPTIONS = [
  { value: "", label: "Todos los estados" },
  { value: "pendiente", label: "Pendiente" },
  { value: "aceptado", label: "Aceptado" },
  { value: "anulado", label: "Anulado" },
  { value: "no existe", label: "No existe" },
];

function formatMoney(value: number, currency = "PEN"): string {
  const prefix = currency === "USD" ? "US$ " : "S/ ";
  return `${prefix}${value.toLocaleString("es-PE", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;
}

function SireContent() {
  const { activeEmpresa, activeEmpresaId, loadingWorkspace } = useWorkspace();

  const currentYear = new Date().getFullYear();
  const prevMonthDate = useMemo(() => {
    const d = new Date();
    d.setMonth(d.getMonth() - 1);
    return d;
  }, []);

  const [tipoRegistro, setTipoRegistro] = useState<string>("RceCompras");
  const [anio, setAnio] = useState<string>(String(prevMonthDate.getFullYear()));
  const [mes, setMes] = useState<string>(String(prevMonthDate.getMonth() + 1).padStart(2, "0"));

  const [propuestas, setPropuestas] = useState<SirePropuesta[]>([]);
  const [listas, setListas] = useState<ListaComprobantes[]>([]);
  const [selectedPropuestaId, setSelectedPropuestaId] = useState<string>("");
  const [pageData, setPageData] = useState<SireComprobantesPage | null>(null);

  const [loadingList, setLoadingList] = useState(true);
  const [loadingTable, setLoadingTable] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [toast, setToast] = useState<{ text: string; tone: "success" | "error" } | null>(null);
  const [liveProgress, setLiveProgress] = useState<SunatJobProgressEvent | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [exporting, setExporting] = useState(false);

  // Filtros de comprobantes
  const [search, setSearch] = useState("");
  const [tipoCpeFilter, setTipoCpeFilter] = useState("");
  const [estadoValFilter, setEstadoValFilter] = useState("");
  const [montoMin, setMontoMin] = useState("");
  const [montoMax, setMontoMax] = useState("");

  // Modal "Guardar data" (ListaComprobantes)
  const [showSaveListModal, setShowSaveListModal] = useState(false);
  const [listName, setListName] = useState("");
  const [savingList, setSavingList] = useState(false);

  const notify = useCallback((text: string, tone: "success" | "error" = "success") => {
    setToast({ text, tone });
    setTimeout(() => setToast(null), 5000);
  }, []);

  const loadPropuestasAndListas = useCallback(async (empId: string) => {
    if (!empId) {
      setPropuestas([]);
      setListas([]);
      setSelectedPropuestaId("");
      setPageData(null);
      setLoadingList(false);
      return;
    }

    setLoadingList(true);
    setError(null);
    try {
      const [propsRes, listasRes] = await Promise.all([
        apiRequest<SirePropuesta[]>(`/api/v1/sire/propuestas?empresaId=${empId}`),
        apiRequest<ListaComprobantes[]>(`/api/v1/sire/listas?empresaId=${empId}`),
      ]);
      const safeProps = propsRes ?? [];
      setPropuestas(safeProps);
      setListas(listasRes ?? []);

      setSelectedPropuestaId((prev) => {
        if (prev && safeProps.some((p) => p.id === prev)) return prev;
        return safeProps[0]?.id ?? "";
      });
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "No pudimos cargar las propuestas SIRE.");
    } finally {
      setLoadingList(false);
    }
  }, []);

  const loadComprobantes = useCallback(
    async (propId: string) => {
      if (!propId) {
        setPageData(null);
        return;
      }
      setLoadingTable(true);
      try {
        const params = new URLSearchParams();
        if (search.trim()) params.set("search", search.trim());
        if (tipoCpeFilter) params.set("tipoCpe", tipoCpeFilter);
        if (estadoValFilter) params.set("estadoValidacion", estadoValFilter);
        if (montoMin.trim()) params.set("montoMin", montoMin.trim());
        if (montoMax.trim()) params.set("montoMax", montoMax.trim());

        const qs = params.toString() ? `?${params.toString()}` : "";
        const data = await apiRequest<SireComprobantesPage>(
          `/api/v1/sire/propuestas/${propId}/comprobantes${qs}`
        );
        setPageData(data);
      } catch (err) {
        notify(err instanceof ApiError ? err.message : "No pudimos cargar los comprobantes.", "error");
      } finally {
        setLoadingTable(false);
      }
    },
    [search, tipoCpeFilter, estadoValFilter, montoMin, montoMax, notify]
  );

  useEffect(() => {
    void loadPropuestasAndListas(activeEmpresaId);
  }, [activeEmpresaId, loadPropuestasAndListas]);

  useEffect(() => {
    const timer = setTimeout(() => {
      void loadComprobantes(selectedPropuestaId);
    }, 220);
    return () => clearTimeout(timer);
  }, [selectedPropuestaId, loadComprobantes]);

  const activeEmpresaIdRef = useRef(activeEmpresaId);
  const selectedPropuestaIdRef = useRef(selectedPropuestaId);
  const loadComprobantesRef = useRef(loadComprobantes);

  useEffect(() => {
    activeEmpresaIdRef.current = activeEmpresaId;
    selectedPropuestaIdRef.current = selectedPropuestaId;
    loadComprobantesRef.current = loadComprobantes;
  }, [activeEmpresaId, selectedPropuestaId, loadComprobantes]);

  // Progreso en tiempo real SignalR estable (sin reconectar al escribir filtros o cambiar propuesta)
  useEffect(() => {
    const conn = createSunatProgressConnection((evt) => {
      if (evt.tipoOperacion !== "sire_propuesta" && evt.tipoOperacion !== "validar_cpe") return;
      const curEmpId = activeEmpresaIdRef.current;
      if (curEmpId && evt.empresaId !== curEmpId) return;

      setLiveProgress(evt);
      if (evt.estado === "completado") {
        notify(evt.mensaje, "success");
        void loadPropuestasAndListas(curEmpId);
        if (selectedPropuestaIdRef.current) {
          void loadComprobantesRef.current(selectedPropuestaIdRef.current);
        }
      } else if (evt.estado === "error") {
        notify(evt.mensaje, "error");
        void loadPropuestasAndListas(curEmpId);
      }
    });

    void conn.start().catch(() => {});
    return () => {
      void conn.stop();
    };
  }, [loadPropuestasAndListas, notify]);

  async function handleConsultarPropuesta() {
    if (!activeEmpresaId) return;
    setSubmitting(true);
    try {
      const periodo = `${anio}${mes}`;
      setLiveProgress({
        tenantId: "",
        empresaId: activeEmpresaId,
        jobId: "pending",
        tipoOperacion: "sire_propuesta",
        estado: "en_progreso",
        porcentaje: 5,
        mensaje: `Solicitando propuesta ${periodo} en SUNAT...`,
        timestampUtc: new Date().toISOString(),
      });

      const res = await apiRequest<ConsultarSireResponse>("/api/v1/sire/propuestas/consultar", {
        method: "POST",
        body: JSON.stringify({
          empresaId: activeEmpresaId,
          tipoRegistro,
          periodo,
        }),
      });

      if (res?.propuesta?.id) {
        setSelectedPropuestaId(res.propuesta.id);
      }
      await loadPropuestasAndListas(activeEmpresaId);
    } catch (err) {
      setLiveProgress(null);
      notify(err instanceof ApiError ? err.message : "No pudimos iniciar la consulta SIRE.", "error");
    } finally {
      setSubmitting(false);
    }
  }

  async function handleExportExcel() {
    if (!selectedPropuestaId) return;
    setExporting(true);
    try {
      await apiDownloadFile(
        `/api/v1/sire/propuestas/${selectedPropuestaId}/export-excel`,
        `SIRE_Propuesta_${anio}${mes}.xlsx`
      );
      notify("Archivo Excel descargado correctamente.");
    } catch (err) {
      notify(err instanceof ApiError ? err.message : "No pudimos exportar el archivo Excel.", "error");
    } finally {
      setExporting(false);
    }
  }

  async function handleSaveList(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    if (!activeEmpresaId || !pageData) return;
    setSavingList(true);
    try {
      const ids = pageData.items.map((i) => i.id);
      await apiRequest<ListaComprobantes>("/api/v1/sire/listas", {
        method: "POST",
        body: JSON.stringify({
          empresaId: activeEmpresaId,
          nombre: listName,
          origen: "SIRE",
          periodo: pageData.propuesta.periodo,
          propuestaId: pageData.propuesta.id,
          comprobanteIds: ids,
        }),
      });
      setShowSaveListModal(false);
      setListName("");
      notify(`Lista guardada con ${ids.length} comprobantes.`);
      await loadPropuestasAndListas(activeEmpresaId);
    } catch (err) {
      notify(err instanceof ApiError ? err.message : "No se pudo guardar la lista.", "error");
    } finally {
      setSavingList(false);
    }
  }

  async function handleValidarPropuestaEnSunat() {
    if (!activeEmpresaId || !pageData) return;
    try {
      setLiveProgress({
        tenantId: "",
        empresaId: activeEmpresaId,
        jobId: "pending",
        tipoOperacion: "validar_cpe",
        estado: "en_progreso",
        porcentaje: 5,
        mensaje: "Iniciando validación masiva de la propuesta en SUNAT...",
        timestampUtc: new Date().toISOString(),
      });
      await apiRequest<ValidarCpeResponse>("/api/v1/comprobantes/validar", {
        method: "POST",
        body: JSON.stringify({
          empresaId: activeEmpresaId,
          propuestaId: pageData.propuesta.id,
          nombreLote: `SIRE ${pageData.propuesta.periodo} (${pageData.propuesta.tipoRegistro === "RceCompras" ? "Compras" : "Ventas"})`,
        }),
      });
    } catch (err) {
      setLiveProgress(null);
      notify(err instanceof ApiError ? err.message : "No pudimos iniciar la validación CPE.", "error");
    }
  }

  async function handleDeleteLista(id: string) {
    try {
      await apiRequest<null>(`/api/v1/sire/listas/${id}`, { method: "DELETE" });
      notify("Lista eliminada.");
      await loadPropuestasAndListas(activeEmpresaId);
    } catch (err) {
      notify(err instanceof ApiError ? err.message : "No se pudo eliminar la lista.", "error");
    }
  }

  const yearsOptions = useMemo(() => {
    const list = [];
    for (let y = currentYear; y >= currentYear - 3; y--) {
      list.push({ value: String(y), label: String(y) });
    }
    return list;
  }, [currentYear]);

  const isBusy = liveProgress?.estado === "en_progreso";

  return (
    <div className="space-y-6">
      <div className="flex flex-col justify-between gap-4 sm:flex-row sm:items-center">
        <div>
          <h1 className="text-2xl font-semibold tracking-tight text-gray-900">Libros SIRE</h1>
          <p className="mt-1 text-sm text-gray-500">
            Consulta propuestas oficiales de Compras (RCE) y Ventas (RVIE), guarda listas filtradas y exporta a Excel.
          </p>
        </div>
      </div>

      {toast && (
        <div
          className={
            toast.tone === "error"
              ? "rounded-xl bg-red-50 px-4 py-3 text-sm font-medium text-red-800"
              : "rounded-xl bg-emerald-50 px-4 py-3 text-sm font-medium text-emerald-800"
          }
        >
          {toast.text}
        </div>
      )}

      {!loadingWorkspace && !activeEmpresa ? (
        <div className="rounded-2xl border border-gray-200/80 bg-white p-10 text-center">
          <FileSpreadsheet className="mx-auto h-10 w-10 text-gray-300" />
          <h2 className="mt-4 text-base font-semibold text-gray-900">
            Registra una empresa para usar SIRE
          </h2>
          <p className="mt-1 text-sm text-gray-500">
            Necesitas al menos una empresa con acceso SOL y credenciales SIRE configuradas.
          </p>
          <Link
            href="/dashboard/empresas"
            className="mt-5 inline-flex min-h-[42px] items-center rounded-xl bg-blue-600 px-5 py-2.5 text-sm font-semibold text-white hover:bg-blue-700"
          >
            Ir a Gestión de Empresas
          </Link>
        </div>
      ) : (
        <>
          {activeEmpresa && !activeEmpresa.sireConfigurado && (
            <div className="flex flex-col justify-between gap-3 rounded-2xl border border-amber-200 bg-amber-50 p-4 sm:flex-row sm:items-center">
              <div className="flex items-start gap-3">
                <AlertCircle className="mt-0.5 h-5 w-5 shrink-0 text-amber-600" />
                <div className="text-sm text-amber-900">
                  <span className="font-semibold">{activeEmpresa.razonSocial}</span> aún tiene{" "}
                  <span className="font-semibold">SIRE Pendiente</span>. Obtén o registra sus credenciales para consultar propuestas.
                </div>
              </div>
              <Link
                href="/dashboard/empresas"
                className="inline-flex min-h-[40px] shrink-0 items-center justify-center rounded-xl bg-amber-600 px-4 py-2 text-xs font-semibold text-white hover:bg-amber-700"
              >
                Configurar en Empresas
              </Link>
            </div>
          )}

          {/* Barra de consulta oficial SIRE */}
          <div className="rounded-2xl border border-gray-200/80 bg-white p-5">
            <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
              <div>
                <span className="mb-1.5 block text-xs font-medium text-gray-600">Libro SIRE</span>
                <CustomSelect
                  ariaLabel="Tipo de registro SIRE"
                  value={tipoRegistro}
                  onChange={setTipoRegistro}
                  options={[
                    { value: "RceCompras", label: "RCE · Registro de Compras" },
                    { value: "RvieVentas", label: "RVIE · Registro de Ventas" },
                  ]}
                />
              </div>

              <div>
                <span className="mb-1.5 block text-xs font-medium text-gray-600">Año</span>
                <CustomSelect
                  ariaLabel="Año tributario"
                  value={anio}
                  onChange={setAnio}
                  options={yearsOptions}
                />
              </div>

              <div>
                <span className="mb-1.5 block text-xs font-medium text-gray-600">Mes</span>
                <CustomSelect
                  ariaLabel="Mes tributario"
                  value={mes}
                  onChange={setMes}
                  options={MESES}
                />
              </div>

              <div className="flex items-end">
                <button
                  type="button"
                  disabled={submitting || isBusy || !activeEmpresa?.sireConfigurado}
                  onClick={() => void handleConsultarPropuesta()}
                  className="inline-flex min-h-[42px] w-full items-center justify-center gap-2 rounded-xl bg-blue-600 px-4 py-2 text-sm font-semibold text-white transition hover:bg-blue-700 disabled:opacity-50"
                >
                  {submitting || isBusy ? (
                    <RefreshCw className="h-4 w-4 animate-spin" />
                  ) : (
                    <FileSpreadsheet className="h-4 w-4" />
                  )}
                  Consultar propuesta
                </button>
              </div>
            </div>

            {liveProgress && (
              <div className="mt-4 border-t border-gray-100 pt-4">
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
          </div>

          {loadingList ? (
            <div className="space-y-3">
              <Skeleton className="h-24 w-full" />
              <Skeleton className="h-64 w-full" />
            </div>
          ) : error ? (
            <div className="rounded-2xl border border-red-200 bg-red-50 p-6">
              <p className="text-sm font-medium text-red-800">{error}</p>
              <button
                type="button"
                onClick={() => void loadPropuestasAndListas(activeEmpresaId)}
                className="mt-3 min-h-[40px] rounded-xl bg-red-600 px-4 py-2 text-sm font-medium text-white hover:bg-red-700"
              >
                Reintentar
              </button>
            </div>
          ) : propuestas.length === 0 ? (
            <div className="rounded-2xl border border-gray-200/80 bg-white p-10 text-center">
              <FileSpreadsheet className="mx-auto h-10 w-10 text-gray-300" />
              <h2 className="mt-4 text-base font-semibold text-gray-900">
                Aún no has consultado propuestas SIRE
              </h2>
              <p className="mt-1 text-sm text-gray-500">
                Elige el libro (RCE Compras o RVIE Ventas) y el periodo arriba para traer tu propuesta oficial desde SUNAT.
              </p>
            </div>
          ) : (
            <>
              {/* Selector de propuesta histórica y acciones */}
              <div className="flex flex-col justify-between gap-4 sm:flex-row sm:items-end">
                <div className="w-full sm:max-w-md">
                  <span className="mb-1.5 block text-xs font-medium text-gray-600">
                    Propuestas consultadas
                  </span>
                  <CustomSelect
                    ariaLabel="Seleccionar propuesta SIRE"
                    value={selectedPropuestaId}
                    onChange={setSelectedPropuestaId}
                    options={propuestas.map((p) => ({
                      value: p.id,
                      label: `${p.tipoRegistro === "RceCompras" ? "RCE Compras" : "RVIE Ventas"} · ${p.periodo}`,
                      sublabel: `${p.totalRegistros} comprobantes · ${p.estado}`,
                    }))}
                  />
                </div>

                {pageData && (
                  <div className="flex flex-wrap items-center gap-2">
                    <button
                      type="button"
                      disabled={pageData.items.length === 0}
                      onClick={() => {
                        setListName(
                          `${pageData.propuesta.tipoRegistro === "RceCompras" ? "Compras" : "Ventas"} ${pageData.propuesta.periodo}`
                        );
                        setShowSaveListModal(true);
                      }}
                      className="inline-flex min-h-[40px] items-center gap-1.5 rounded-xl border border-gray-200 bg-white px-3.5 py-2 text-xs font-semibold text-gray-700 transition hover:bg-gray-50 disabled:opacity-50"
                    >
                      <BookmarkPlus className="h-4 w-4 text-blue-600" />
                      Guardar data
                    </button>

                    <button
                      type="button"
                      disabled={pageData.items.length === 0 || isBusy || !activeEmpresa?.cpeConfigurado}
                      onClick={() => void handleValidarPropuestaEnSunat()}
                      className="inline-flex min-h-[40px] items-center gap-1.5 rounded-xl border border-gray-200 bg-white px-3.5 py-2 text-xs font-semibold text-gray-700 transition hover:bg-gray-50 disabled:opacity-50"
                    >
                      <ShieldCheck className="h-4 w-4 text-emerald-600" />
                      Validar CPE
                    </button>

                    <button
                      type="button"
                      disabled={exporting || pageData.propuesta.totalRegistros === 0}
                      onClick={() => void handleExportExcel()}
                      className="inline-flex min-h-[40px] items-center gap-1.5 rounded-xl bg-gray-900 px-3.5 py-2 text-xs font-semibold text-white transition hover:bg-gray-800 disabled:opacity-50"
                    >
                      <Download className="h-4 w-4" />
                      {exporting ? "Exportando..." : "Exportar Excel"}
                    </button>
                  </div>
                )}
              </div>

              {/* Resumen numérico */}
              {pageData && (
                <div className="grid grid-cols-2 gap-4 lg:grid-cols-4">
                  <div className="rounded-2xl border border-gray-200/80 bg-white p-4">
                    <div className="text-xs font-medium text-gray-500">Comprobantes</div>
                    <div className="mt-2 text-2xl font-semibold text-gray-900 tabular-nums">
                      {pageData.totalFiltrados.toLocaleString("es-PE")}
                    </div>
                  </div>
                  <div className="rounded-2xl border border-gray-200/80 bg-white p-4">
                    <div className="text-xs font-medium text-gray-500">Base imponible</div>
                    <div className="mt-2 text-2xl font-semibold text-gray-900 tabular-nums">
                      {formatMoney(pageData.sumaBaseFiltrada)}
                    </div>
                  </div>
                  <div className="rounded-2xl border border-gray-200/80 bg-white p-4">
                    <div className="text-xs font-medium text-gray-500">IGV</div>
                    <div className="mt-2 text-2xl font-semibold text-gray-900 tabular-nums">
                      {formatMoney(pageData.sumaIgvFiltrado)}
                    </div>
                  </div>
                  <div className="rounded-2xl border border-gray-200/80 bg-white p-4">
                    <div className="text-xs font-medium text-gray-500">Importe total</div>
                    <div className="mt-2 text-2xl font-semibold text-blue-700 tabular-nums">
                      {formatMoney(pageData.sumaTotalFiltrado)}
                    </div>
                  </div>
                </div>
              )}

              {/* Filtros */}
              <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-5">
                <div className="relative lg:col-span-2">
                  <Search className="pointer-events-none absolute top-1/2 left-3.5 h-4 w-4 -translate-y-1/2 text-gray-400" />
                  <input
                    type="text"
                    value={search}
                    onChange={(e) => setSearch(e.target.value)}
                    placeholder="Buscar RUC, razón social, serie o número..."
                    className="min-h-[42px] w-full rounded-xl border border-gray-200 bg-white py-2 pr-4 pl-10 text-sm outline-none focus:border-blue-600"
                  />
                </div>

                <CustomSelect
                  ariaLabel="Filtrar por tipo de comprobante"
                  value={tipoCpeFilter}
                  onChange={setTipoCpeFilter}
                  options={TIPO_CPE_OPTIONS}
                />

                <CustomSelect
                  ariaLabel="Filtrar por estado SUNAT"
                  value={estadoValFilter}
                  onChange={setEstadoValFilter}
                  options={ESTADO_VAL_OPTIONS}
                />

                <div className="flex gap-2">
                  <input
                    type="number"
                    step="0.01"
                    value={montoMin}
                    onChange={(e) => setMontoMin(e.target.value)}
                    placeholder="Mín S/"
                    className="min-h-[42px] w-1/2 rounded-xl border border-gray-200 bg-white px-3 text-xs tabular-nums outline-none focus:border-blue-600"
                  />
                  <input
                    type="number"
                    step="0.01"
                    value={montoMax}
                    onChange={(e) => setMontoMax(e.target.value)}
                    placeholder="Máx S/"
                    className="min-h-[42px] w-1/2 rounded-xl border border-gray-200 bg-white px-3 text-xs tabular-nums outline-none focus:border-blue-600"
                  />
                </div>
              </div>

              {/* Tabla de comprobantes */}
              {loadingTable ? (
                <div className="space-y-2">
                  <Skeleton className="h-14 w-full" />
                  <Skeleton className="h-14 w-full" />
                  <Skeleton className="h-14 w-full" />
                </div>
              ) : pageData && pageData.items.length === 0 ? (
                <div className="rounded-2xl border border-gray-200/80 bg-white p-10 text-center text-sm text-gray-500">
                  {pageData.propuesta.estado === "Fallido"
                    ? pageData.propuesta.mensajeError ?? "La consulta de esta propuesta falló en SUNAT."
                    : pageData.propuesta.estado === "Procesando" || pageData.propuesta.estado === "Pendiente"
                      ? "Propuesta en proceso de descarga desde SUNAT..."
                      : "No hay comprobantes que coincidan con los filtros actuales."}
                </div>
              ) : pageData ? (
                <div className="overflow-x-auto rounded-2xl border border-gray-200/80 bg-white">
                  <table className="w-full text-left text-sm">
                    <thead>
                      <tr className="border-b border-gray-100 text-xs font-medium text-gray-500">
                        <th className="px-4 py-3.5">Emisión</th>
                        <th className="px-4 py-3.5">Comprobante</th>
                        <th className="px-4 py-3.5">Contraparte</th>
                        <th className="px-4 py-3.5 text-right">Base</th>
                        <th className="px-4 py-3.5 text-right">IGV</th>
                        <th className="px-4 py-3.5 text-right">Total</th>
                        <th className="px-4 py-3.5">Estado SUNAT</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-gray-100">
                      {pageData.items.map((item) => (
                        <tr key={item.id} className="hover:bg-gray-50/70">
                          <td className="whitespace-nowrap px-4 py-3.5 text-xs text-gray-600 tabular-nums">
                            {item.fechaEmision ?? "—"}
                          </td>
                          <td className="whitespace-nowrap px-4 py-3.5">
                            <span className="rounded-md bg-gray-100 px-1.5 py-0.5 text-[11px] font-semibold text-gray-700 tabular-nums">
                              {item.tipoCpe}
                            </span>{" "}
                            <span className="font-medium text-gray-900 tabular-nums">
                              {item.serie}-{item.numero}
                            </span>
                          </td>
                          <td className="max-w-xs px-4 py-3.5">
                            <div className="truncate font-medium text-gray-900">
                              {item.razonSocialEmisor || "—"}
                            </div>
                            <div className="text-xs text-gray-500 tabular-nums">{item.rucEmisor}</div>
                          </td>
                          <td className="whitespace-nowrap px-4 py-3.5 text-right text-gray-700 tabular-nums">
                            {formatMoney(item.baseImponible, item.moneda)}
                          </td>
                          <td className="whitespace-nowrap px-4 py-3.5 text-right text-gray-700 tabular-nums">
                            {formatMoney(item.igv, item.moneda)}
                          </td>
                          <td className="whitespace-nowrap px-4 py-3.5 text-right font-semibold text-gray-900 tabular-nums">
                            {formatMoney(item.importeTotal, item.moneda)}
                          </td>
                          <td className="whitespace-nowrap px-4 py-3.5">
                            {item.estadoValidacionSunat ? (
                              <span
                                className={
                                  item.estadoValidacionSunat.toLowerCase().includes("aceptado") ||
                                  item.estadoValidacionSunat.toLowerCase().includes("autorizado")
                                    ? "inline-flex items-center gap-1 rounded-full bg-emerald-50 px-2.5 py-0.5 text-xs font-medium text-emerald-700"
                                    : "inline-flex items-center gap-1 rounded-full bg-red-50 px-2.5 py-0.5 text-xs font-medium text-red-700"
                                }
                              >
                                <CheckCircle2 className="h-3 w-3" />
                                {item.estadoValidacionSunat}
                              </span>
                            ) : (
                              <span className="rounded-full bg-gray-100 px-2.5 py-0.5 text-xs font-medium text-gray-500">
                                Pendiente
                              </span>
                            )}
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              ) : null}

              {/* Listas guardadas reutilizables */}
              {listas.length > 0 && (
                <div className="rounded-2xl border border-gray-200/80 bg-white">
                  <div className="flex items-center justify-between border-b border-gray-100 px-6 py-4">
                    <div>
                      <h2 className="text-sm font-semibold text-gray-900">Listas guardadas</h2>
                      <p className="text-xs text-gray-500">
                        Reutilízalas para validación masiva o descarga masiva de comprobantes.
                      </p>
                    </div>
                    <Link
                      href="/dashboard/comprobantes"
                      className="text-xs font-medium text-blue-600 hover:text-blue-700"
                    >
                      Validar en Comprobantes
                    </Link>
                  </div>
                  <div className="divide-y divide-gray-100">
                    {listas.map((l) => (
                      <div key={l.id} className="flex items-center justify-between px-6 py-3.5 text-sm">
                        <div>
                          <div className="font-medium text-gray-900">{l.nombre}</div>
                          <div className="text-xs text-gray-500 tabular-nums">
                            {l.totalItems} comprobantes · Origen {l.origen}
                            {l.periodo ? ` · Periodo ${l.periodo}` : ""}
                          </div>
                        </div>
                        <button
                          type="button"
                          aria-label={`Eliminar lista ${l.nombre}`}
                          onClick={() => void handleDeleteLista(l.id)}
                          className="inline-flex min-h-[40px] min-w-[40px] items-center justify-center rounded-xl text-gray-400 hover:bg-red-50 hover:text-red-600"
                        >
                          <Trash2 className="h-4 w-4" />
                        </button>
                      </div>
                    ))}
                  </div>
                </div>
              )}
            </>
          )}
        </>
      )}

      {showSaveListModal && pageData && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 p-4 backdrop-blur-xs">
          <div className="w-full max-w-md rounded-2xl bg-white p-6 shadow-xl">
            <div className="mb-4 flex items-center justify-between">
              <h2 className="text-base font-semibold text-gray-900">Guardar lista de comprobantes</h2>
              <button
                type="button"
                aria-label="Cerrar"
                onClick={() => setShowSaveListModal(false)}
                className="flex min-h-[40px] min-w-[40px] items-center justify-center rounded-xl text-gray-400 hover:bg-gray-100"
              >
                <X className="h-5 w-5" />
              </button>
            </div>
            <p className="mb-4 text-xs text-gray-500">
              Se guardarán los <span className="font-semibold text-gray-900 tabular-nums">{pageData.items.length}</span>{" "}
              comprobantes visibles con los filtros actuales para reutilizarlos en Validación y Descarga Masiva.
            </p>
            <form onSubmit={(e) => void handleSaveList(e)} className="space-y-4">
              <div>
                <label htmlFor="listName" className="mb-1 block text-xs font-medium text-gray-700">
                  Nombre de la lista
                </label>
                <input
                  id="listName"
                  required
                  value={listName}
                  onChange={(e) => setListName(e.target.value)}
                  placeholder="Ej. Compras mayores a S/ 1,000 - Nov 2026"
                  className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3.5 text-sm outline-none focus:border-blue-600"
                />
              </div>
              <div className="flex justify-end gap-3">
                <button
                  type="button"
                  onClick={() => setShowSaveListModal(false)}
                  className="min-h-[40px] rounded-xl border border-gray-200 px-4 py-2 text-sm font-medium text-gray-700 hover:bg-gray-50"
                >
                  Cancelar
                </button>
                <button
                  type="submit"
                  disabled={savingList}
                  className="min-h-[40px] rounded-xl bg-blue-600 px-4 py-2 text-sm font-semibold text-white hover:bg-blue-700 disabled:opacity-60"
                >
                  {savingList ? "Guardando..." : "Guardar lista"}
                </button>
              </div>
            </form>
          </div>
        </div>
      )}
    </div>
  );
}

export default function SirePage() {
  return (
    <AppShell>
      <SireContent />
    </AppShell>
  );
}
