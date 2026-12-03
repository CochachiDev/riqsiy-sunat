"use client";

import { useCallback, useEffect, useRef, useState, type FormEvent } from "react";
import {
  AlertTriangle,
  Archive,
  CheckCircle2,
  Coins,
  Download,
  Eye,
  FileCode2,
  FileText,
  HardDrive,
  RefreshCw,
  X,
  XCircle,
} from "lucide-react";
import { useWorkspace } from "@/components/layout/app-shell";
import { CustomSelect } from "@/components/ui/custom-select";
import { Skeleton } from "@/components/ui/skeleton";
import { ToggleSwitch } from "@/components/ui/toggle-switch";
import { ApiError, apiDownloadFile, apiFetchBlob, apiRequest } from "@/lib/api-client";
import { createSunatProgressConnection } from "@/lib/sunat-hub";
import type {
  ListaComprobantes,
  ProcesoJob,
  ProcesoJobDetail,
  SirePropuesta,
  SolicitarDescargaResponse,
  SunatJobProgressEvent,
  UblParsedDocument,
} from "@/lib/types";

interface DescargaMasivaPanelProps {
  propuestas: SirePropuesta[];
  listas: ListaComprobantes[];
  notify: (text: string, tone?: "success" | "error") => void;
}

const TIPO_CPE_OPTIONS = [
  { value: "01", label: "01 · Factura" },
  { value: "03", label: "03 · Boleta de Venta" },
  { value: "07", label: "07 · Nota de Crédito" },
  { value: "08", label: "08 · Nota de Débito" },
];

export function DescargaMasivaPanel({ propuestas, listas, notify }: DescargaMasivaPanelProps) {
  const { activeEmpresaId, reloadProfile } = useWorkspace();

  const [sourceMode, setSourceMode] = useState<"propuesta" | "lista" | "individual">("propuesta");
  const [propuestaId, setPropuestaId] = useState("");
  const [listaId, setListaId] = useState("");
  const [rol, setRol] = useState("2");

  // Individual
  const [rucEmisor, setRucEmisor] = useState("");
  const [tipoCpe, setTipoCpe] = useState("01");
  const [serie, setSerie] = useState("");
  const [numero, setNumero] = useState("");

  // Formatos a descargar
  const [incluirXml, setIncluirXml] = useState(true);
  const [incluirCdr, setIncluirCdr] = useState(true);
  const [incluirPdf, setIncluirPdf] = useState(true);

  const [jobs, setJobs] = useState<ProcesoJob[]>([]);
  const [selectedJobId, setSelectedJobId] = useState("");
  const [detail, setDetail] = useState<ProcesoJobDetail | null>(null);
  const [loadingJobs, setLoadingJobs] = useState(true);
  const [submitting, setSubmitting] = useState(false);
  const [downloadingZip, setDownloadingZip] = useState(false);
  const [liveProgress, setLiveProgress] = useState<SunatJobProgressEvent | null>(null);

  // Modal de detalle de ítems UBL / Vista previa PDF
  const [ublModalDoc, setUblModalDoc] = useState<UblParsedDocument | null>(null);
  const [pdfPreviewUrl, setPdfPreviewUrl] = useState<string | null>(null);

  useEffect(() => {
    setPropuestaId((prev) =>
      prev && propuestas.some((p) => p.id === prev) ? prev : (propuestas[0]?.id ?? "")
    );
    setListaId((prev) =>
      prev && listas.some((l) => l.id === prev) ? prev : (listas[0]?.id ?? "")
    );
  }, [propuestas, listas]);

  const loadJobs = useCallback(async (empId: string) => {
    if (!empId) {
      setJobs([]);
      setSelectedJobId("");
      setDetail(null);
      setLoadingJobs(false);
      return;
    }
    setLoadingJobs(true);
    try {
      const list = await apiRequest<ProcesoJob[]>(`/api/v1/descargas/jobs?empresaId=${empId}`);
      const safe = list ?? [];
      setJobs(safe);
      setSelectedJobId((prev) =>
        prev && safe.some((j) => j.id === prev) ? prev : (safe[0]?.id ?? "")
      );
    } catch (err) {
      notify(err instanceof ApiError ? err.message : "No pudimos cargar tus descargas.", "error");
    } finally {
      setLoadingJobs(false);
    }
  }, [notify]);

  const loadJobDetail = useCallback(async (jobId: string) => {
    if (!jobId) {
      setDetail(null);
      return;
    }
    try {
      const data = await apiRequest<ProcesoJobDetail>(`/api/v1/descargas/jobs/${jobId}`);
      setDetail(data);
    } catch {
      // ignore
    }
  }, []);

  useEffect(() => {
    void loadJobs(activeEmpresaId);
  }, [activeEmpresaId, loadJobs]);

  useEffect(() => {
    void loadJobDetail(selectedJobId);
  }, [selectedJobId, loadJobDetail]);

  const activeEmpRef = useRef(activeEmpresaId);
  const selectedJobRef = useRef(selectedJobId);

  useEffect(() => {
    activeEmpRef.current = activeEmpresaId;
    selectedJobRef.current = selectedJobId;
  }, [activeEmpresaId, selectedJobId]);

  useEffect(() => {
    const conn = createSunatProgressConnection((evt) => {
      if (evt.tipoOperacion !== "descarga_masiva_cpe") return;
      if (activeEmpRef.current && evt.empresaId !== activeEmpRef.current) return;

      setLiveProgress(evt);
      if (evt.estado === "completado") {
        notify(evt.mensaje, "success");
        void loadJobs(activeEmpRef.current);
        if (selectedJobRef.current) void loadJobDetail(selectedJobRef.current);
        void reloadProfile();
      } else if (evt.estado === "error") {
        notify(evt.mensaje, "error");
        void loadJobs(activeEmpRef.current);
      }
    });

    void conn.start().catch(() => {});
    return () => {
      void conn.stop();
    };
  }, [loadJobs, loadJobDetail, notify, reloadProfile]);

  async function handleStartDownload(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    if (!activeEmpresaId) return;

    setSubmitting(true);
    try {
      const body =
        sourceMode === "propuesta"
          ? { empresaId: activeEmpresaId, propuestaId, incluirXml, incluirCdr, incluirPdf }
          : sourceMode === "lista"
            ? { empresaId: activeEmpresaId, listaId, rol, incluirXml, incluirCdr, incluirPdf }
            : {
                empresaId: activeEmpresaId,
                incluirXml,
                incluirCdr,
                incluirPdf,
                items: [
                  {
                    rucEmisor: rucEmisor.trim(),
                    tipoCpe,
                    serie: serie.trim().toUpperCase(),
                    numero: numero.trim(),
                    rol,
                  },
                ],
              };

      setLiveProgress({
        tenantId: "",
        empresaId: activeEmpresaId,
        jobId: "pending",
        tipoOperacion: "descarga_masiva_cpe",
        estado: "en_progreso",
        porcentaje: 5,
        mensaje: "Iniciando descarga de XML, CDR y PDF en SUNAT...",
        timestampUtc: new Date().toISOString(),
      });

      const res = await apiRequest<SolicitarDescargaResponse>("/api/v1/descargas/masiva", {
        method: "POST",
        body: JSON.stringify(body),
      });

      if (res?.job?.id) setSelectedJobId(res.job.id);
      await loadJobs(activeEmpresaId);
    } catch (err) {
      setLiveProgress(null);
      notify(err instanceof ApiError ? err.message : "No pudimos iniciar la descarga masiva.", "error");
    } finally {
      setSubmitting(false);
    }
  }

  async function handleDownloadZip() {
    if (!selectedJobId) return;
    setDownloadingZip(true);
    try {
      await apiDownloadFile(`/api/v1/descargas/jobs/${selectedJobId}/zip`, "Comprobantes_SUNAT.zip");
      notify("Paquete ZIP descargado correctamente.");
    } catch (err) {
      notify(err instanceof ApiError ? err.message : "No pudimos descargar el paquete ZIP.", "error");
    } finally {
      setDownloadingZip(false);
    }
  }

  async function handleOpenUblItems(archivoId: string) {
    try {
      const doc = await apiRequest<UblParsedDocument>(`/api/v1/descargas/archivos/${archivoId}/detalle`);
      if (doc) setUblModalDoc(doc);
    } catch (err) {
      notify(err instanceof ApiError ? err.message : "No pudimos leer el detalle del XML.", "error");
    }
  }

  async function handlePreviewPdf(archivoId: string) {
    try {
      const { blob } = await apiFetchBlob(`/api/v1/descargas/archivos/${archivoId}/file?tipo=pdf`);
      if (pdfPreviewUrl) URL.revokeObjectURL(pdfPreviewUrl);
      setPdfPreviewUrl(URL.createObjectURL(blob));
    } catch (err) {
      notify(err instanceof ApiError ? err.message : "PDF no disponible.", "error");
    }
  }

  async function handleDownloadSingle(archivoId: string, tipo: "xml" | "cdr" | "pdf", fallback: string) {
    try {
      await apiDownloadFile(`/api/v1/descargas/archivos/${archivoId}/file?tipo=${tipo}`, fallback);
    } catch (err) {
      notify(err instanceof ApiError ? err.message : "No pudimos descargar el archivo.", "error");
    }
  }

  const isBusy = liveProgress?.estado === "en_progreso";

  return (
    <div className="space-y-6">
      {/* Formulario de descarga masiva */}
      <form onSubmit={(e) => void handleStartDownload(e)} className="space-y-5 rounded-2xl border border-gray-200/80 bg-white p-5">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div className="inline-flex rounded-xl bg-gray-100 p-1">
            {(
              [
                { id: "propuesta", label: "Desde Propuesta SIRE" },
                { id: "lista", label: "Desde Lista guardada" },
                { id: "individual", label: "Comprobante individual" },
              ] as const
            ).map((tab) => (
              <button
                key={tab.id}
                type="button"
                onClick={() => setSourceMode(tab.id)}
                className={
                  sourceMode === tab.id
                    ? "min-h-[38px] rounded-lg bg-white px-3.5 py-1.5 text-xs font-semibold text-gray-900 shadow-xs"
                    : "min-h-[38px] rounded-lg px-3.5 py-1.5 text-xs font-medium text-gray-600 hover:text-gray-900"
                }
              >
                {tab.label}
              </button>
            ))}
          </div>

          <span className="inline-flex items-center gap-1.5 text-xs text-gray-500">
            <Coins className="h-3.5 w-3.5 text-blue-600" />
            1 crédito por comprobante nuevo · Caché local = 0 créditos
          </span>
        </div>

        {sourceMode === "propuesta" && (
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <div>
              <span className="mb-1.5 block text-xs font-medium text-gray-700">Propuesta SIRE</span>
              <CustomSelect
                ariaLabel="Seleccionar propuesta SIRE"
                placeholder="Sin propuestas con comprobantes"
                value={propuestaId}
                onChange={setPropuestaId}
                options={propuestas.map((p) => ({
                  value: p.id,
                  label: `${p.tipoRegistro === "RceCompras" ? "RCE Compras" : "RVIE Ventas"} · ${p.periodo}`,
                  sublabel: `${p.totalRegistros} comprobantes`,
                }))}
              />
            </div>
          </div>
        )}

        {sourceMode === "lista" && (
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <div>
              <span className="mb-1.5 block text-xs font-medium text-gray-700">Lista guardada</span>
              <CustomSelect
                ariaLabel="Seleccionar lista guardada"
                placeholder="Sin listas guardadas"
                value={listaId}
                onChange={setListaId}
                options={listas.map((l) => ({
                  value: l.id,
                  label: l.nombre,
                  sublabel: `${l.totalItems} comprobantes`,
                }))}
              />
            </div>
            <div>
              <span className="mb-1.5 block text-xs font-medium text-gray-700">Tipo de operación</span>
              <CustomSelect
                ariaLabel="Rol del comprobante"
                value={rol}
                onChange={setRol}
                options={[
                  { value: "2", label: "Compras recibidas (Receptor)" },
                  { value: "1", label: "Ventas emitidas (Emisor)" },
                ]}
              />
            </div>
          </div>
        )}

        {sourceMode === "individual" && (
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-5">
            <div>
              <label htmlFor="descRuc" className="mb-1 block text-xs font-medium text-gray-700">
                RUC emisor
              </label>
              <input
                id="descRuc"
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
                options={TIPO_CPE_OPTIONS}
              />
            </div>
            <div>
              <label htmlFor="descSerie" className="mb-1 block text-xs font-medium text-gray-700">
                Serie
              </label>
              <input
                id="descSerie"
                required
                maxLength={8}
                value={serie}
                onChange={(e) => setSerie(e.target.value.toUpperCase())}
                placeholder="F001"
                className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3 text-sm uppercase outline-none focus:border-blue-600"
              />
            </div>
            <div>
              <label htmlFor="descNumero" className="mb-1 block text-xs font-medium text-gray-700">
                Número
              </label>
              <input
                id="descNumero"
                required
                value={numero}
                onChange={(e) => setNumero(e.target.value.replace(/\D/g, ""))}
                placeholder="1234"
                className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3 text-sm tabular-nums outline-none focus:border-blue-600"
              />
            </div>
            <div>
              <span className="mb-1 block text-xs font-medium text-gray-700">Operación</span>
              <CustomSelect
                ariaLabel="Rol"
                value={rol}
                onChange={setRol}
                options={[
                  { value: "2", label: "Compra recibida" },
                  { value: "1", label: "Venta emitida" },
                ]}
              />
            </div>
          </div>
        )}

        <div className="flex flex-col justify-between gap-4 border-t border-gray-100 pt-4 sm:flex-row sm:items-center">
          <div className="flex flex-wrap items-center gap-6">
            <ToggleSwitch checked={incluirXml} onChange={setIncluirXml} label="Incluir XML" />
            <ToggleSwitch checked={incluirCdr} onChange={setIncluirCdr} label="Incluir CDR" />
            <ToggleSwitch checked={incluirPdf} onChange={setIncluirPdf} label="Incluir PDF" />
          </div>

          <button
            type="submit"
            disabled={
              submitting ||
              isBusy ||
              (!incluirXml && !incluirCdr && !incluirPdf) ||
              (sourceMode === "propuesta" && !propuestaId) ||
              (sourceMode === "lista" && !listaId)
            }
            className="inline-flex min-h-[42px] items-center justify-center gap-2 rounded-xl bg-blue-600 px-5 py-2 text-sm font-semibold text-white hover:bg-blue-700 disabled:opacity-50"
          >
            {submitting || isBusy ? <RefreshCw className="h-4 w-4 animate-spin" /> : <Archive className="h-4 w-4" />}
            Iniciar descarga masiva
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

      {/* Historial de descargas */}
      {loadingJobs ? (
        <div className="space-y-3">
          <Skeleton className="h-24 w-full" />
          <Skeleton className="h-48 w-full" />
        </div>
      ) : jobs.length === 0 ? (
        <div className="rounded-2xl border border-gray-200/80 bg-white p-10 text-center">
          <Archive className="mx-auto h-10 w-10 text-gray-300" />
          <h2 className="mt-4 text-base font-semibold text-gray-900">
            Aún no has descargado paquetes XML / CDR / PDF
          </h2>
          <p className="mt-1 text-sm text-gray-500">
            Elige una propuesta SIRE, una lista guardada o un comprobante arriba para descargar todos sus archivos en un ZIP consolidado.
          </p>
        </div>
      ) : (
        <>
          <div className="flex flex-col justify-between gap-4 sm:flex-row sm:items-end">
            <div className="w-full sm:max-w-md">
              <span className="mb-1.5 block text-xs font-medium text-gray-600">
                Descargas recientes
              </span>
              <CustomSelect
                ariaLabel="Seleccionar descarga"
                value={selectedJobId}
                onChange={setSelectedJobId}
                options={jobs.map((j) => ({
                  value: j.id,
                  label: j.nombre,
                  sublabel: `${j.exitosos}/${j.totalItems} listos · ${j.estado}`,
                }))}
              />
            </div>

            {detail?.job.tieneZipDisponible && (
              <button
                type="button"
                disabled={downloadingZip}
                onClick={() => void handleDownloadZip()}
                className="inline-flex min-h-[42px] items-center gap-2 rounded-xl bg-gray-900 px-4 py-2 text-xs font-semibold text-white hover:bg-gray-800 disabled:opacity-50"
              >
                <Download className="h-4 w-4" />
                {downloadingZip ? "Descargando..." : "Descargar paquete ZIP"}
              </button>
            )}
          </div>

          {detail && (
            <>
              {detail.job.mensajeError && (
                <div
                  role="alert"
                  className={
                    detail.job.estado === "Fallido"
                      ? "flex items-start gap-3 rounded-2xl border border-red-200/80 bg-red-50/70 px-4 py-3.5 text-sm text-red-900"
                      : "flex items-start gap-3 rounded-2xl border border-amber-200/80 bg-amber-50/70 px-4 py-3.5 text-sm text-amber-900"
                  }
                >
                  <AlertTriangle
                    className={
                      detail.job.estado === "Fallido"
                        ? "mt-0.5 h-4 w-4 shrink-0 text-red-600"
                        : "mt-0.5 h-4 w-4 shrink-0 text-amber-600"
                    }
                  />
                  <div className="space-y-0.5">
                    <div className="font-semibold">
                      {detail.job.estado === "Fallido"
                        ? "Descarga detenida por indisponibilidad de SUNAT"
                        : "Descarga parcial por intermitencia de SUNAT"}
                    </div>
                    <p className="text-xs leading-relaxed opacity-90">{detail.job.mensajeError}</p>
                  </div>
                </div>
              )}

              <div className="grid grid-cols-2 gap-4 lg:grid-cols-4">
                <div className="rounded-2xl border border-gray-200/80 bg-white p-4">
                  <div className="text-xs font-medium text-gray-500">Descargados con éxito</div>
                  <div className="mt-2 text-2xl font-semibold text-emerald-600 tabular-nums">
                    {detail.job.exitosos}
                  </div>
                </div>
                <div className="rounded-2xl border border-gray-200/80 bg-white p-4">
                  <div className="flex items-center justify-between text-xs font-medium text-gray-500">
                    <span>Desde caché local</span>
                    <HardDrive className="h-3.5 w-3.5 text-blue-600" />
                  </div>
                  <div className="mt-2 text-2xl font-semibold text-blue-700 tabular-nums">
                    {detail.job.desdeCache}
                  </div>
                </div>
                <div className="rounded-2xl border border-gray-200/80 bg-white p-4">
                  <div className="text-xs font-medium text-gray-500">No disponibles / Error</div>
                  <div className="mt-2 text-2xl font-semibold text-red-600 tabular-nums">
                    {detail.job.fallidos}
                  </div>
                </div>
                <div className="rounded-2xl border border-gray-200/80 bg-white p-4">
                  <div className="text-xs font-medium text-gray-500">Créditos consumidos</div>
                  <div className="mt-2 text-2xl font-semibold text-gray-900 tabular-nums">
                    {detail.job.creditosConsumidos}
                  </div>
                </div>
              </div>

              <div className="overflow-x-auto rounded-2xl border border-gray-200/80 bg-white">
                <table className="w-full text-left text-sm">
                  <thead>
                    <tr className="border-b border-gray-100 text-xs font-medium text-gray-500">
                      <th className="px-4 py-3.5">Emisor</th>
                      <th className="px-4 py-3.5">Comprobante</th>
                      <th className="px-4 py-3.5">Estado</th>
                      <th className="px-4 py-3.5 text-right">Archivos y vista previa</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-gray-100">
                    {detail.items.map((item) => (
                      <tr key={item.cpeKey} className="hover:bg-gray-50/70">
                        <td className="px-4 py-3.5">
                          <div className="font-medium text-gray-900 tabular-nums">{item.rucEmisor}</div>
                          {item.razonSocialEmisor && (
                            <div className="max-w-xs truncate text-xs text-gray-500">
                              {item.razonSocialEmisor}
                            </div>
                          )}
                        </td>
                        <td className="whitespace-nowrap px-4 py-3.5 tabular-nums">
                          <span className="rounded-md bg-gray-100 px-1.5 py-0.5 text-[11px] font-semibold text-gray-700">
                            {item.tipoCpe}
                          </span>{" "}
                          <span className="font-medium text-gray-900">
                            {item.serie}-{item.numero}
                          </span>
                        </td>
                        <td className="px-4 py-3.5">
                          {item.exito ? (
                            <span className="inline-flex items-center gap-1 rounded-full bg-emerald-50 px-2.5 py-0.5 text-xs font-medium text-emerald-700">
                              <CheckCircle2 className="h-3 w-3" />
                              {item.desdeCache ? "Caché local" : "Descargado"}
                            </span>
                          ) : (
                            <div>
                              <span className="inline-flex items-center gap-1 rounded-full bg-red-50 px-2.5 py-0.5 text-xs font-medium text-red-700">
                                <XCircle className="h-3 w-3" />
                                Sin archivo
                              </span>
                              {item.mensajeError && (
                                <div className="mt-1 max-w-xs text-[11px] text-gray-500">
                                  {item.mensajeError}
                                </div>
                              )}
                            </div>
                          )}
                        </td>
                        <td className="px-4 py-3.5">
                          <div className="flex items-center justify-end gap-1.5">
                            {item.cpeArchivoId && item.tieneXml && (
                              <button
                                type="button"
                                onClick={() => void handleOpenUblItems(item.cpeArchivoId!)}
                                className="inline-flex min-h-[36px] items-center gap-1 rounded-lg border border-gray-200 px-2.5 text-xs font-medium text-gray-700 hover:bg-gray-50"
                              >
                                <Eye className="h-3.5 w-3.5 text-blue-600" />
                                Ítems
                              </button>
                            )}
                            {item.cpeArchivoId && item.tienePdf && (
                              <button
                                type="button"
                                onClick={() => void handlePreviewPdf(item.cpeArchivoId!)}
                                className="inline-flex min-h-[36px] items-center gap-1 rounded-lg border border-gray-200 px-2.5 text-xs font-medium text-gray-700 hover:bg-gray-50"
                              >
                                <FileText className="h-3.5 w-3.5 text-red-600" />
                                PDF
                              </button>
                            )}
                            {item.cpeArchivoId && item.tieneXml && (
                              <button
                                type="button"
                                onClick={() =>
                                  void handleDownloadSingle(
                                    item.cpeArchivoId!,
                                    "xml",
                                    `${item.rucEmisor}-${item.serie}-${item.numero}.xml`
                                  )
                                }
                                className="inline-flex min-h-[36px] items-center gap-1 rounded-lg border border-gray-200 px-2.5 text-xs font-medium text-gray-700 hover:bg-gray-50"
                              >
                                <FileCode2 className="h-3.5 w-3.5 text-indigo-600" />
                                XML
                              </button>
                            )}
                            {item.cpeArchivoId && item.tieneCdr && (
                              <button
                                type="button"
                                onClick={() =>
                                  void handleDownloadSingle(
                                    item.cpeArchivoId!,
                                    "cdr",
                                    `R-${item.rucEmisor}-${item.serie}-${item.numero}.xml`
                                  )
                                }
                                className="inline-flex min-h-[36px] items-center gap-1 rounded-lg border border-gray-200 px-2.5 text-xs font-medium text-gray-700 hover:bg-gray-50"
                              >
                                CDR
                              </button>
                            )}
                          </div>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </>
          )}
        </>
      )}

      {/* Modal detalle de ítems UBL */}
      {ublModalDoc && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 p-4 backdrop-blur-xs">
          <div className="max-h-[88vh] w-full max-w-2xl overflow-y-auto rounded-2xl bg-white p-6 shadow-xl">
            <div className="flex items-start justify-between gap-4 border-b border-gray-100 pb-4">
              <div>
                <div className="text-xs font-semibold text-blue-600 uppercase">{ublModalDoc.tipoNombre}</div>
                <h3 className="text-lg font-semibold text-gray-900 tabular-nums">{ublModalDoc.serieNumero}</h3>
                <p className="text-xs text-gray-500">
                  {ublModalDoc.emisorRazonSocial} (RUC {ublModalDoc.emisorRuc}) · {ublModalDoc.fechaEmision}
                </p>
              </div>
              <button
                type="button"
                aria-label="Cerrar"
                onClick={() => setUblModalDoc(null)}
                className="flex min-h-[40px] min-w-[40px] items-center justify-center rounded-xl text-gray-400 hover:bg-gray-100"
              >
                <X className="h-5 w-5" />
              </button>
            </div>
            <div className="mt-4 overflow-x-auto">
              <table className="w-full text-left text-xs">
                <thead>
                  <tr className="border-b border-gray-100 text-gray-500">
                    <th className="py-2 pr-3">Cant.</th>
                    <th className="py-2 pr-3">Descripción</th>
                    <th className="py-2 pr-3 text-right">V. Unit</th>
                    <th className="py-2 text-right">Subtotal</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-gray-100">
                  {ublModalDoc.items.map((it, idx) => (
                    <tr key={idx}>
                      <td className="py-2 pr-3 tabular-nums">
                        {it.cantidad} {it.unidad}
                      </td>
                      <td className="py-2 pr-3 text-gray-800">{it.descripcion}</td>
                      <td className="py-2 pr-3 text-right tabular-nums">
                        {it.valorUnitario.toLocaleString("es-PE", { minimumFractionDigits: 2 })}
                      </td>
                      <td className="py-2 text-right font-semibold text-gray-900 tabular-nums">
                        {it.totalLinea.toLocaleString("es-PE", { minimumFractionDigits: 2 })}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <div className="mt-4 flex justify-end gap-6 border-t border-gray-100 pt-4 text-sm tabular-nums">
              <span className="text-gray-500">
                IGV: <strong className="text-gray-900">{ublModalDoc.igv.toLocaleString("es-PE", { minimumFractionDigits: 2 })}</strong>
              </span>
              <span className="text-gray-500">
                Total ({ublModalDoc.moneda}):{" "}
                <strong className="text-blue-700">{ublModalDoc.importeTotal.toLocaleString("es-PE", { minimumFractionDigits: 2 })}</strong>
              </span>
            </div>
          </div>
        </div>
      )}

      {/* Modal vista previa PDF */}
      {pdfPreviewUrl && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/50 p-4 backdrop-blur-xs">
          <div className="flex h-[90vh] w-full max-w-4xl flex-col overflow-hidden rounded-2xl bg-white shadow-2xl">
            <div className="flex items-center justify-between border-b border-gray-100 px-5 py-3">
              <span className="text-sm font-semibold text-gray-900">Vista previa del comprobante PDF</span>
              <button
                type="button"
                aria-label="Cerrar vista previa"
                onClick={() => {
                  URL.revokeObjectURL(pdfPreviewUrl);
                  setPdfPreviewUrl(null);
                }}
                className="flex min-h-[40px] min-w-[40px] items-center justify-center rounded-xl text-gray-400 hover:bg-gray-100"
              >
                <X className="h-5 w-5" />
              </button>
            </div>
            <iframe title="Vista previa comprobante PDF" src={pdfPreviewUrl} className="flex-1 border-0" />
          </div>
        </div>
      )}
    </div>
  );
}
