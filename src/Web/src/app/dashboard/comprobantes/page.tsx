"use client";

import Link from "next/link";
import { useCallback, useEffect, useMemo, useRef, useState, type ChangeEvent, type FormEvent } from "react";
import {
  AlertCircle,
  CheckCircle2,
  Download,
  FileCheck2,
  FileSpreadsheet,
  RefreshCw,
  Upload,
  XCircle,
} from "lucide-react";
import { AppShell, useWorkspace } from "@/components/layout/app-shell";
import { DescargaMasivaPanel } from "@/components/comprobantes/descarga-masiva-panel";
import { CustomSelect } from "@/components/ui/custom-select";
import { Skeleton } from "@/components/ui/skeleton";
import { ApiError, apiDownloadFile, apiRequest } from "@/lib/api-client";
import { createSunatProgressConnection } from "@/lib/sunat-hub";
import type {
  ListaComprobantes,
  SirePropuesta,
  SunatJobProgressEvent,
  ValidacionLote,
  ValidacionLoteDetail,
  ValidarCpeResponse,
} from "@/lib/types";

type ModeTab = "individual" | "lote" | "excel";

const TIPO_CPE_INPUT_OPTIONS = [
  { value: "01", label: "01 · Factura" },
  { value: "03", label: "03 · Boleta de Venta" },
  { value: "04", label: "04 · Liquidación de Compra" },
  { value: "07", label: "07 · Nota de Crédito" },
  { value: "08", label: "08 · Nota de Débito" },
  { value: "R1", label: "R1 · Recibo por Honorarios" },
];

function ComprobantesContent() {
  const { activeEmpresa, activeEmpresaId, loadingWorkspace } = useWorkspace();

  const [section, setSection] = useState<"validacion" | "descarga">("validacion");
  const [mode, setMode] = useState<ModeTab>("individual");
  const [lotes, setLotes] = useState<ValidacionLote[]>([]);
  const [selectedLoteId, setSelectedLoteId] = useState<string>("");
  const [detail, setDetail] = useState<ValidacionLoteDetail | null>(null);
  const [propuestas, setPropuestas] = useState<SirePropuesta[]>([]);
  const [listas, setListas] = useState<ListaComprobantes[]>([]);

  const [loadingList, setLoadingList] = useState(true);
  const [loadingDetail, setLoadingDetail] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [toast, setToast] = useState<{ text: string; tone: "success" | "error" } | null>(null);
  const [liveProgress, setLiveProgress] = useState<SunatJobProgressEvent | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [exporting, setExporting] = useState(false);
  const [statusFilter, setStatusFilter] = useState<string>("all");

  // Formulario individual
  const [rucEmisor, setRucEmisor] = useState("");
  const [tipoCpe, setTipoCpe] = useState("01");
  const [serie, setSerie] = useState("");
  const [numero, setNumero] = useState("");
  const [fechaEmision, setFechaEmision] = useState("");
  const [monto, setMonto] = useState("");

  // Formulario desde SIRE / Lista
  const [sourceType, setSourceType] = useState<string>("propuesta");
  const [sourcePropuestaId, setSourcePropuestaId] = useState<string>("");
  const [sourceListaId, setSourceListaId] = useState<string>("");

  // Formulario Excel
  const fileInputRef = useRef<HTMLInputElement | null>(null);
  const [selectedFile, setSelectedFile] = useState<File | null>(null);
  const [excelLoteName, setExcelLoteName] = useState("");

  const notify = useCallback((text: string, tone: "success" | "error" = "success") => {
    setToast({ text, tone });
    setTimeout(() => setToast(null), 5000);
  }, []);

  const loadData = useCallback(async (empId: string) => {
    if (!empId) {
      setLotes([]);
      setPropuestas([]);
      setListas([]);
      setSelectedLoteId("");
      setDetail(null);
      setLoadingList(false);
      return;
    }

    setLoadingList(true);
    setError(null);
    try {
      const [lotesRes, propsRes, listasRes] = await Promise.all([
        apiRequest<ValidacionLote[]>(`/api/v1/comprobantes/lotes?empresaId=${empId}`),
        apiRequest<SirePropuesta[]>(`/api/v1/sire/propuestas?empresaId=${empId}`),
        apiRequest<ListaComprobantes[]>(`/api/v1/sire/listas?empresaId=${empId}`),
      ]);

      const safeLotes = lotesRes ?? [];
      const safeProps = (propsRes ?? []).filter((p) => p.totalRegistros > 0);
      const safeListas = listasRes ?? [];

      setLotes(safeLotes);
      setPropuestas(safeProps);
      setListas(safeListas);

      setSelectedLoteId((prev) =>
        prev && safeLotes.some((l) => l.id === prev) ? prev : (safeLotes[0]?.id ?? "")
      );
      setSourcePropuestaId((prev) =>
        prev && safeProps.some((p) => p.id === prev) ? prev : (safeProps[0]?.id ?? "")
      );
      setSourceListaId((prev) =>
        prev && safeListas.some((l) => l.id === prev) ? prev : (safeListas[0]?.id ?? "")
      );
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "No pudimos cargar el historial de validaciones.");
    } finally {
      setLoadingList(false);
    }
  }, []);

  const loadDetail = useCallback(async (loteId: string) => {
    if (!loteId) {
      setDetail(null);
      return;
    }
    setLoadingDetail(true);
    try {
      const data = await apiRequest<ValidacionLoteDetail>(`/api/v1/comprobantes/lotes/${loteId}`);
      setDetail(data);
    } catch (err) {
      notify(err instanceof ApiError ? err.message : "No pudimos cargar el detalle del lote.", "error");
    } finally {
      setLoadingDetail(false);
    }
  }, [notify]);

  useEffect(() => {
    void loadData(activeEmpresaId);
  }, [activeEmpresaId, loadData]);

  useEffect(() => {
    void loadDetail(selectedLoteId);
  }, [selectedLoteId, loadDetail]);

  const activeEmpresaIdRef = useRef(activeEmpresaId);
  const selectedLoteIdRef = useRef(selectedLoteId);

  useEffect(() => {
    activeEmpresaIdRef.current = activeEmpresaId;
    selectedLoteIdRef.current = selectedLoteId;
  }, [activeEmpresaId, selectedLoteId]);

  // Progreso SignalR estable en tiempo real
  useEffect(() => {
    const conn = createSunatProgressConnection((evt) => {
      if (evt.tipoOperacion !== "validar_cpe") return;
      const curEmpId = activeEmpresaIdRef.current;
      if (curEmpId && evt.empresaId !== curEmpId) return;

      setLiveProgress(evt);
      if (evt.estado === "completado") {
        notify(evt.mensaje, "success");
        void loadData(curEmpId);
        if (selectedLoteIdRef.current) void loadDetail(selectedLoteIdRef.current);
      } else if (evt.estado === "error") {
        notify(evt.mensaje, "error");
        void loadData(curEmpId);
      }
    });

    void conn.start().catch(() => {});
    return () => {
      void conn.stop();
    };
  }, [loadData, loadDetail, notify]);

  async function handleValidateIndividual(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    if (!activeEmpresaId) return;
    setSubmitting(true);
    try {
      setLiveProgress({
        tenantId: "",
        empresaId: activeEmpresaId,
        jobId: "pending",
        tipoOperacion: "validar_cpe",
        estado: "en_progreso",
        porcentaje: 5,
        mensaje: `Consultando ${serie.toUpperCase()}-${numero} en SUNAT...`,
        timestampUtc: new Date().toISOString(),
      });

      const res = await apiRequest<ValidarCpeResponse>("/api/v1/comprobantes/validar", {
        method: "POST",
        body: JSON.stringify({
          empresaId: activeEmpresaId,
          items: [
            {
              rucEmisor: rucEmisor.trim(),
              tipoCpe,
              serie: serie.trim().toUpperCase(),
              numero: numero.trim(),
              fechaEmision,
              monto: monto.trim() ? Number(monto) : null,
            },
          ],
        }),
      });

      if (res?.lote?.id) setSelectedLoteId(res.lote.id);
      await loadData(activeEmpresaId);
    } catch (err) {
      setLiveProgress(null);
      notify(err instanceof ApiError ? err.message : "No pudimos iniciar la validación.", "error");
    } finally {
      setSubmitting(false);
    }
  }

  async function handleValidateFromSource(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    if (!activeEmpresaId) return;
    setSubmitting(true);
    try {
      const body =
        sourceType === "propuesta"
          ? { empresaId: activeEmpresaId, propuestaId: sourcePropuestaId }
          : { empresaId: activeEmpresaId, listaId: sourceListaId };

      setLiveProgress({
        tenantId: "",
        empresaId: activeEmpresaId,
        jobId: "pending",
        tipoOperacion: "validar_cpe",
        estado: "en_progreso",
        porcentaje: 5,
        mensaje: "Preparando validación masiva en SUNAT...",
        timestampUtc: new Date().toISOString(),
      });

      const res = await apiRequest<ValidarCpeResponse>("/api/v1/comprobantes/validar", {
        method: "POST",
        body: JSON.stringify(body),
      });

      if (res?.lote?.id) setSelectedLoteId(res.lote.id);
      await loadData(activeEmpresaId);
    } catch (err) {
      setLiveProgress(null);
      notify(err instanceof ApiError ? err.message : "No pudimos iniciar la validación masiva.", "error");
    } finally {
      setSubmitting(false);
    }
  }

  async function handleValidateExcel(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    if (!activeEmpresaId || !selectedFile) return;
    setSubmitting(true);
    try {
      const formData = new FormData();
      formData.append("empresaId", activeEmpresaId);
      if (excelLoteName.trim()) formData.append("nombreLote", excelLoteName.trim());
      formData.append("archivo", selectedFile);

      setLiveProgress({
        tenantId: "",
        empresaId: activeEmpresaId,
        jobId: "pending",
        tipoOperacion: "validar_cpe",
        estado: "en_progreso",
        porcentaje: 5,
        mensaje: `Procesando archivo ${selectedFile.name}...`,
        timestampUtc: new Date().toISOString(),
      });

      const res = await apiRequest<ValidarCpeResponse>("/api/v1/comprobantes/validar-excel", {
        method: "POST",
        body: formData,
      });

      setSelectedFile(null);
      setExcelLoteName("");
      if (fileInputRef.current) fileInputRef.current.value = "";
      if (res?.lote?.id) setSelectedLoteId(res.lote.id);
      await loadData(activeEmpresaId);
    } catch (err) {
      setLiveProgress(null);
      notify(err instanceof ApiError ? err.message : "No pudimos procesar el archivo Excel.", "error");
    } finally {
      setSubmitting(false);
    }
  }

  function handleFileChange(e: ChangeEvent<HTMLInputElement>) {
    const f = e.target.files?.[0] ?? null;
    setSelectedFile(f);
    if (f && !excelLoteName) {
      setExcelLoteName(f.name.replace(/\.xlsx$/i, ""));
    }
  }

  async function handleDownloadTemplate() {
    try {
      await apiDownloadFile("/api/v1/comprobantes/plantilla-excel", "Plantilla_Validacion_CPE.xlsx");
      notify("Plantilla Excel descargada.");
    } catch (err) {
      notify(err instanceof ApiError ? err.message : "No pudimos descargar la plantilla.", "error");
    }
  }

  async function handleExportLote() {
    if (!selectedLoteId) return;
    setExporting(true);
    try {
      await apiDownloadFile(
        `/api/v1/comprobantes/lotes/${selectedLoteId}/export-excel`,
        "Validacion_CPE.xlsx"
      );
      notify("Resultados exportados a Excel.");
    } catch (err) {
      notify(err instanceof ApiError ? err.message : "No pudimos exportar el lote.", "error");
    } finally {
      setExporting(false);
    }
  }

  const filteredResultados = useMemo(() => {
    const items = detail?.resultados ?? [];
    if (statusFilter === "validos") {
      return items.filter((r) => r.exitoConsulta && (r.estadoCpCodigo === "1" || r.estadoCpCodigo === "3"));
    }
    if (statusFilter === "observados") {
      return items.filter((r) => r.exitoConsulta && r.estadoCpCodigo !== "1" && r.estadoCpCodigo !== "3");
    }
    if (statusFilter === "errores") {
      return items.filter((r) => !r.exitoConsulta);
    }
    return items;
  }, [detail, statusFilter]);

  const isBusy = liveProgress?.estado === "en_progreso";

  return (
    <div className="space-y-6">
      <div className="flex flex-col justify-between gap-4 sm:flex-row sm:items-center">
        <div>
          <h1 className="text-2xl font-semibold tracking-tight text-gray-900">
            Comprobantes de Pago (CPE)
          </h1>
          <p className="mt-1 text-sm text-gray-500">
            Valida comprobantes en SUNAT o descarga masivamente archivos XML, CDR y PDF con caché local inteligente.
          </p>
        </div>

        <div className="inline-flex self-start rounded-xl border border-gray-200/80 bg-white p-1">
          <button
            type="button"
            onClick={() => setSection("validacion")}
            className={
              section === "validacion"
                ? "min-h-[40px] rounded-lg bg-blue-600 px-4 py-1.5 text-xs font-semibold text-white"
                : "min-h-[40px] rounded-lg px-4 py-1.5 text-xs font-medium text-gray-600 hover:text-gray-900"
            }
          >
            Validación Masiva
          </button>
          <button
            type="button"
            onClick={() => setSection("descarga")}
            className={
              section === "descarga"
                ? "min-h-[40px] rounded-lg bg-blue-600 px-4 py-1.5 text-xs font-semibold text-white"
                : "min-h-[40px] rounded-lg px-4 py-1.5 text-xs font-medium text-gray-600 hover:text-gray-900"
            }
          >
            Descarga XML / CDR / PDF
          </button>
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
          <FileCheck2 className="mx-auto h-10 w-10 text-gray-300" />
          <h2 className="mt-4 text-base font-semibold text-gray-900">
            Registra una empresa para gestionar comprobantes
          </h2>
          <p className="mt-1 text-sm text-gray-500">
            Configura una empresa con acceso SOL y credenciales CPE para validar y descargar comprobantes desde SUNAT.
          </p>
          <Link
            href="/dashboard/empresas"
            className="mt-5 inline-flex min-h-[42px] items-center rounded-xl bg-blue-600 px-5 py-2.5 text-sm font-semibold text-white hover:bg-blue-700"
          >
            Ir a Gestión de Empresas
          </Link>
        </div>
      ) : section === "descarga" ? (
        <DescargaMasivaPanel propuestas={propuestas} listas={listas} notify={notify} />
      ) : (
        <>
          {activeEmpresa && !activeEmpresa.cpeConfigurado && (
            <div className="flex flex-col justify-between gap-3 rounded-2xl border border-amber-200 bg-amber-50 p-4 sm:flex-row sm:items-center">
              <div className="flex items-start gap-3">
                <AlertCircle className="mt-0.5 h-5 w-5 shrink-0 text-amber-600" />
                <div className="text-sm text-amber-900">
                  <span className="font-semibold">{activeEmpresa.razonSocial}</span> tiene{" "}
                  <span className="font-semibold">CPE Pendiente</span>. Obtén sus credenciales en Empresas antes de validar.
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

          {/* Panel de ingreso / ejecución */}
          <div className="rounded-2xl border border-gray-200/80 bg-white p-5">
            <div className="mb-5 inline-flex rounded-xl bg-gray-100 p-1">
              {(
                [
                  { id: "individual", label: "Individual" },
                  { id: "lote", label: "Desde SIRE / Lista" },
                  { id: "excel", label: "Desde Excel (.xlsx)" },
                ] as const
              ).map((tab) => (
                <button
                  key={tab.id}
                  type="button"
                  onClick={() => setMode(tab.id)}
                  className={
                    mode === tab.id
                      ? "min-h-[38px] rounded-lg bg-white px-4 py-1.5 text-xs font-semibold text-gray-900 shadow-xs"
                      : "min-h-[38px] rounded-lg px-4 py-1.5 text-xs font-medium text-gray-600 hover:text-gray-900"
                  }
                >
                  {tab.label}
                </button>
              ))}
            </div>

            {mode === "individual" && (
              <form onSubmit={(e) => void handleValidateIndividual(e)} className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-6">
                <div>
                  <label htmlFor="rucEmisor" className="mb-1 block text-xs font-medium text-gray-700">
                    RUC emisor
                  </label>
                  <input
                    id="rucEmisor"
                    required
                    maxLength={11}
                    value={rucEmisor}
                    onChange={(e) => setRucEmisor(e.target.value.replace(/\D/g, ""))}
                    placeholder="20100047218"
                    className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3 text-sm tabular-nums outline-none focus:border-blue-600"
                  />
                </div>

                <div>
                  <span className="mb-1 block text-xs font-medium text-gray-700">Tipo CPE</span>
                  <CustomSelect
                    ariaLabel="Tipo de comprobante"
                    value={tipoCpe}
                    onChange={setTipoCpe}
                    options={TIPO_CPE_INPUT_OPTIONS}
                  />
                </div>

                <div>
                  <label htmlFor="serie" className="mb-1 block text-xs font-medium text-gray-700">
                    Serie
                  </label>
                  <input
                    id="serie"
                    required
                    maxLength={8}
                    value={serie}
                    onChange={(e) => setSerie(e.target.value.toUpperCase())}
                    placeholder="F001"
                    className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3 text-sm uppercase outline-none focus:border-blue-600"
                  />
                </div>

                <div>
                  <label htmlFor="numero" className="mb-1 block text-xs font-medium text-gray-700">
                    Número
                  </label>
                  <input
                    id="numero"
                    required
                    value={numero}
                    onChange={(e) => setNumero(e.target.value.replace(/\D/g, ""))}
                    placeholder="1234"
                    className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3 text-sm tabular-nums outline-none focus:border-blue-600"
                  />
                </div>

                <div>
                  <label htmlFor="fechaEmision" className="mb-1 block text-xs font-medium text-gray-700">
                    Fecha emisión
                  </label>
                  <input
                    id="fechaEmision"
                    type="date"
                    required
                    value={fechaEmision}
                    onChange={(e) => setFechaEmision(e.target.value)}
                    className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3 text-sm tabular-nums outline-none focus:border-blue-600"
                  />
                </div>

                <div>
                  <label htmlFor="monto" className="mb-1 block text-xs font-medium text-gray-700">
                    Monto total
                  </label>
                  <input
                    id="monto"
                    type="number"
                    step="0.01"
                    required
                    value={monto}
                    onChange={(e) => setMonto(e.target.value)}
                    placeholder="118.00"
                    className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3 text-sm tabular-nums outline-none focus:border-blue-600"
                  />
                </div>

                <div className="sm:col-span-2 lg:col-span-6 flex justify-end">
                  <button
                    type="submit"
                    disabled={submitting || isBusy || !activeEmpresa?.cpeConfigurado}
                    className="inline-flex min-h-[42px] items-center gap-2 rounded-xl bg-blue-600 px-5 py-2 text-sm font-semibold text-white hover:bg-blue-700 disabled:opacity-50"
                  >
                    {submitting || isBusy ? (
                      <RefreshCw className="h-4 w-4 animate-spin" />
                    ) : (
                      <FileCheck2 className="h-4 w-4" />
                    )}
                    Validar en SUNAT
                  </button>
                </div>
              </form>
            )}

            {mode === "lote" && (
              <form onSubmit={(e) => void handleValidateFromSource(e)} className="grid grid-cols-1 gap-4 sm:grid-cols-3">
                <div>
                  <span className="mb-1.5 block text-xs font-medium text-gray-700">Origen de datos</span>
                  <CustomSelect
                    ariaLabel="Origen de datos para validación"
                    value={sourceType}
                    onChange={setSourceType}
                    options={[
                      { value: "propuesta", label: "Propuesta SIRE consultada" },
                      { value: "lista", label: "Lista guardada" },
                    ]}
                  />
                </div>

                <div>
                  <span className="mb-1.5 block text-xs font-medium text-gray-700">
                    {sourceType === "propuesta" ? "Propuesta SIRE" : "Lista guardada"}
                  </span>
                  {sourceType === "propuesta" ? (
                    <CustomSelect
                      ariaLabel="Seleccionar propuesta SIRE"
                      placeholder="Sin propuestas con comprobantes"
                      value={sourcePropuestaId}
                      onChange={setSourcePropuestaId}
                      options={propuestas.map((p) => ({
                        value: p.id,
                        label: `${p.tipoRegistro === "RceCompras" ? "RCE" : "RVIE"} · ${p.periodo}`,
                        sublabel: `${p.totalRegistros} comprobantes`,
                      }))}
                    />
                  ) : (
                    <CustomSelect
                      ariaLabel="Seleccionar lista guardada"
                      placeholder="Sin listas guardadas"
                      value={sourceListaId}
                      onChange={setSourceListaId}
                      options={listas.map((l) => ({
                        value: l.id,
                        label: l.nombre,
                        sublabel: `${l.totalItems} comprobantes`,
                      }))}
                    />
                  )}
                </div>

                <div className="flex items-end">
                  <button
                    type="submit"
                    disabled={
                      submitting ||
                      isBusy ||
                      !activeEmpresa?.cpeConfigurado ||
                      (sourceType === "propuesta" ? !sourcePropuestaId : !sourceListaId)
                    }
                    className="inline-flex min-h-[42px] w-full items-center justify-center gap-2 rounded-xl bg-blue-600 px-5 py-2 text-sm font-semibold text-white hover:bg-blue-700 disabled:opacity-50"
                  >
                    {submitting || isBusy ? (
                      <RefreshCw className="h-4 w-4 animate-spin" />
                    ) : (
                      <FileCheck2 className="h-4 w-4" />
                    )}
                    Validar lote masivo
                  </button>
                </div>
              </form>
            )}

            {mode === "excel" && (
              <form onSubmit={(e) => void handleValidateExcel(e)} className="space-y-4">
                <div className="flex flex-col justify-between gap-3 sm:flex-row sm:items-center">
                  <p className="text-xs text-gray-500">
                    Sube un archivo <span className="font-semibold text-gray-700">.xlsx</span> con las columnas RUC_EMISOR, TIPO_CPE, SERIE, NUMERO, FECHA_EMISION y MONTO (máx. 500 filas por lote).
                  </p>
                  <button
                    type="button"
                    onClick={() => void handleDownloadTemplate()}
                    className="inline-flex min-h-[40px] shrink-0 items-center gap-1.5 rounded-xl border border-gray-200 bg-white px-3.5 py-2 text-xs font-semibold text-gray-700 hover:bg-gray-50"
                  >
                    <FileSpreadsheet className="h-4 w-4 text-emerald-600" />
                    Descargar plantilla Excel
                  </button>
                </div>

                <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
                  <div className="sm:col-span-2">
                    <input
                      ref={fileInputRef}
                      type="file"
                      accept=".xlsx"
                      onChange={handleFileChange}
                      className="block w-full rounded-xl border border-dashed border-gray-300 bg-[#FAFAFA] px-4 py-3 text-sm text-gray-700 file:mr-4 file:rounded-lg file:border-0 file:bg-blue-50 file:px-3 file:py-1.5 file:text-xs file:font-semibold file:text-blue-700 hover:file:bg-blue-100"
                    />
                  </div>
                  <div className="flex items-center">
                    <button
                      type="submit"
                      disabled={submitting || isBusy || !selectedFile || !activeEmpresa?.cpeConfigurado}
                      className="inline-flex min-h-[44px] w-full items-center justify-center gap-2 rounded-xl bg-blue-600 px-5 py-2 text-sm font-semibold text-white hover:bg-blue-700 disabled:opacity-50"
                    >
                      <Upload className="h-4 w-4" />
                      Validar Excel
                    </button>
                  </div>
                </div>
              </form>
            )}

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

          {/* Historial y resultados */}
          {loadingList ? (
            <div className="space-y-3">
              <Skeleton className="h-24 w-full" />
              <Skeleton className="h-56 w-full" />
            </div>
          ) : error ? (
            <div className="rounded-2xl border border-red-200 bg-red-50 p-6">
              <p className="text-sm font-medium text-red-800">{error}</p>
              <button
                type="button"
                onClick={() => void loadData(activeEmpresaId)}
                className="mt-3 min-h-[40px] rounded-xl bg-red-600 px-4 py-2 text-sm font-medium text-white hover:bg-red-700"
              >
                Reintentar
              </button>
            </div>
          ) : lotes.length === 0 ? (
            <div className="rounded-2xl border border-gray-200/80 bg-white p-10 text-center">
              <FileCheck2 className="mx-auto h-10 w-10 text-gray-300" />
              <h2 className="mt-4 text-base font-semibold text-gray-900">
                Sin validaciones registradas aún
              </h2>
              <p className="mt-1 text-sm text-gray-500">
                Realiza tu primera validación individual, desde SIRE o subiendo una plantilla Excel.
              </p>
            </div>
          ) : (
            <>
              <div className="flex flex-col justify-between gap-4 sm:flex-row sm:items-end">
                <div className="w-full sm:max-w-md">
                  <span className="mb-1.5 block text-xs font-medium text-gray-600">
                    Lotes de validación recientes
                  </span>
                  <CustomSelect
                    ariaLabel="Seleccionar lote de validación"
                    value={selectedLoteId}
                    onChange={setSelectedLoteId}
                    options={lotes.map((l) => ({
                      value: l.id,
                      label: l.nombre,
                      sublabel: `${l.validos} aceptados / ${l.totalItems} total · ${l.estado}`,
                    }))}
                  />
                </div>

                {detail && (
                  <div className="flex flex-wrap items-center gap-2">
                    <div className="w-44">
                      <CustomSelect
                        ariaLabel="Filtrar resultados"
                        value={statusFilter}
                        onChange={setStatusFilter}
                        options={[
                          { value: "all", label: "Todos los resultados" },
                          { value: "validos", label: "Solo aceptados" },
                          { value: "observados", label: "Anulados / No existen" },
                          { value: "errores", label: "Con error de consulta" },
                        ]}
                      />
                    </div>
                    <button
                      type="button"
                      disabled={exporting}
                      onClick={() => void handleExportLote()}
                      className="inline-flex min-h-[42px] items-center gap-1.5 rounded-xl bg-gray-900 px-4 py-2 text-xs font-semibold text-white hover:bg-gray-800 disabled:opacity-50"
                    >
                      <Download className="h-4 w-4" />
                      {exporting ? "Exportando..." : "Exportar Excel"}
                    </button>
                  </div>
                )}
              </div>

              {detail && (
                <div className="grid grid-cols-2 gap-4 lg:grid-cols-4">
                  <div className="rounded-2xl border border-gray-200/80 bg-white p-4">
                    <div className="text-xs font-medium text-gray-500">Total consultados</div>
                    <div className="mt-2 text-2xl font-semibold text-gray-900 tabular-nums">
                      {detail.lote.totalItems}
                    </div>
                  </div>
                  <div className="rounded-2xl border border-gray-200/80 bg-white p-4">
                    <div className="text-xs font-medium text-gray-500">Aceptados / Válidos</div>
                    <div className="mt-2 text-2xl font-semibold text-emerald-600 tabular-nums">
                      {detail.lote.validos}
                    </div>
                  </div>
                  <div className="rounded-2xl border border-gray-200/80 bg-white p-4">
                    <div className="text-xs font-medium text-gray-500">Anulados / No existen</div>
                    <div className="mt-2 text-2xl font-semibold text-red-600 tabular-nums">
                      {detail.lote.noValidos}
                    </div>
                  </div>
                  <div className="rounded-2xl border border-gray-200/80 bg-white p-4">
                    <div className="text-xs font-medium text-gray-500">Errores de consulta</div>
                    <div className="mt-2 text-2xl font-semibold text-amber-600 tabular-nums">
                      {detail.lote.conError}
                    </div>
                  </div>
                </div>
              )}

              {loadingDetail ? (
                <div className="space-y-2">
                  <Skeleton className="h-14 w-full" />
                  <Skeleton className="h-14 w-full" />
                </div>
              ) : detail ? (
                <div className="overflow-x-auto rounded-2xl border border-gray-200/80 bg-white">
                  <table className="w-full text-left text-sm">
                    <thead>
                      <tr className="border-b border-gray-100 text-xs font-medium text-gray-500">
                        <th className="px-4 py-3.5">Emisor</th>
                        <th className="px-4 py-3.5">Comprobante</th>
                        <th className="px-4 py-3.5">Fecha</th>
                        <th className="px-4 py-3.5 text-right">Monto</th>
                        <th className="px-4 py-3.5">Estado CPE</th>
                        <th className="px-4 py-3.5">Estado RUC</th>
                        <th className="px-4 py-3.5">Domicilio</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-gray-100">
                      {filteredResultados.map((r, idx) => {
                        const isValid = r.exitoConsulta && (r.estadoCpCodigo === "1" || r.estadoCpCodigo === "3");
                        return (
                          <tr key={`${r.rucEmisor}-${r.serie}-${r.numero}-${idx}`} className="hover:bg-gray-50/70">
                            <td className="px-4 py-3.5">
                              <div className="font-medium text-gray-900 tabular-nums">{r.rucEmisor}</div>
                              {r.razonSocialEmisor && (
                                <div className="max-w-xs truncate text-xs text-gray-500">
                                  {r.razonSocialEmisor}
                                </div>
                              )}
                            </td>
                            <td className="whitespace-nowrap px-4 py-3.5 tabular-nums">
                              <span className="rounded-md bg-gray-100 px-1.5 py-0.5 text-[11px] font-semibold text-gray-700">
                                {r.tipoCpe}
                              </span>{" "}
                              <span className="font-medium text-gray-900">
                                {r.serie}-{r.numero}
                              </span>
                            </td>
                            <td className="whitespace-nowrap px-4 py-3.5 text-xs text-gray-600 tabular-nums">
                              {r.fechaEmision}
                            </td>
                            <td className="whitespace-nowrap px-4 py-3.5 text-right font-medium text-gray-900 tabular-nums">
                              {r.monto !== null ? `S/ ${r.monto.toLocaleString("es-PE", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}` : "—"}
                            </td>
                            <td className="px-4 py-3.5">
                              <span
                                className={
                                  r.estadoCpCodigo === "PEND"
                                    ? "inline-flex items-center gap-1 rounded-full bg-gray-100 px-2.5 py-0.5 text-xs font-medium text-gray-600"
                                    : isValid
                                      ? "inline-flex items-center gap-1 rounded-full bg-emerald-50 px-2.5 py-0.5 text-xs font-medium text-emerald-700"
                                      : "inline-flex items-center gap-1 rounded-full bg-red-50 px-2.5 py-0.5 text-xs font-medium text-red-700"
                                }
                              >
                                {isValid ? (
                                  <CheckCircle2 className="h-3 w-3" />
                                ) : r.estadoCpCodigo !== "PEND" ? (
                                  <XCircle className="h-3 w-3" />
                                ) : null}
                                {r.estadoCpDescripcion}
                              </span>
                              {r.observaciones && (
                                <div className="mt-1 max-w-xs text-[11px] text-gray-500">
                                  {r.observaciones}
                                </div>
                              )}
                            </td>
                            <td className="whitespace-nowrap px-4 py-3.5 text-xs text-gray-700">
                              {r.estadoRucDescripcion ?? "—"}
                            </td>
                            <td className="whitespace-nowrap px-4 py-3.5 text-xs text-gray-700">
                              {r.condicionDomicilioDescripcion ?? "—"}
                            </td>
                          </tr>
                        );
                      })}
                    </tbody>
                  </table>
                </div>
              ) : null}
            </>
          )}
        </>
      )}
    </div>
  );
}

export default function ComprobantesPage() {
  return (
    <AppShell>
      <ComprobantesContent />
    </AppShell>
  );
}
