"use client";

import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import {
  AlertTriangle,
  CheckCircle2,
  Download,
  FileWarning,
  Inbox,
  Mail,
  MailOpen,
  Paperclip,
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
  BuzonMensaje,
  BuzonResumen,
  SincronizarBuzonResponse,
  SunatJobProgressEvent,
} from "@/lib/types";

const CATEGORIA_OPTIONS = [
  { value: "todas", label: "Todas las categorías" },
  { value: "Citaciones", label: "Citaciones y Esquelas" },
  { value: "Resoluciones", label: "Resoluciones y Valores" },
  { value: "Fiscalización", label: "Fiscalización" },
  { value: "Notificaciones", label: "Notificaciones" },
  { value: "Informativo", label: "Informativo" },
];

type QuickFilter = "todos" | "no_leidos" | "urgentes" | "adjuntos";

function formatDateTime(iso: string | null): string {
  if (!iso) return "Sin sincronizar aún";
  try {
    return new Intl.DateTimeFormat("es-PE", {
      day: "2-digit",
      month: "short",
      year: "numeric",
      hour: "2-digit",
      minute: "2-digit",
    }).format(new Date(iso));
  } catch {
    return iso;
  }
}

function BuzonContent() {
  const { empresas, activeEmpresaId, loadingWorkspace } = useWorkspace();

  const [scope, setScope] = useState<string>("all");
  const [categoria, setCategoria] = useState<string>("todas");
  const [quickFilter, setQuickFilter] = useState<QuickFilter>("todos");
  const [search, setSearch] = useState<string>("");

  const [resumen, setResumen] = useState<BuzonResumen | null>(null);
  const [mensajes, setMensajes] = useState<BuzonMensaje[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [toast, setToast] = useState<{ text: string; tone: "ok" | "error" } | null>(null);

  const [syncing, setSyncing] = useState(false);
  const [liveProgress, setLiveProgress] = useState<SunatJobProgressEvent | null>(null);
  const [selectedMsg, setSelectedMsg] = useState<BuzonMensaje | null>(null);
  const [downloadingAdjKey, setDownloadingAdjKey] = useState<string | null>(null);

  const toastTimer = useRef<ReturnType<typeof setTimeout> | null>(null);

  const notify = useCallback((text: string, tone: "ok" | "error" = "ok") => {
    setToast({ text, tone });
    if (toastTimer.current) clearTimeout(toastTimer.current);
    toastTimer.current = setTimeout(() => setToast(null), 5000);
  }, []);

  // Si solo hay 1 empresa, preseleccionarla; si hay varias, permitir vista unificada ("all")
  useEffect(() => {
    if (empresas.length === 1 && activeEmpresaId && scope === "all") {
      setScope(activeEmpresaId);
    }
  }, [empresas.length, activeEmpresaId, scope]);

  const effectiveEmpresaId = scope === "all" ? "" : scope;

  const loadData = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const resumenQuery = effectiveEmpresaId ? `?empresaId=${encodeURIComponent(effectiveEmpresaId)}` : "";
      const params = new URLSearchParams();
      if (effectiveEmpresaId) params.set("empresaId", effectiveEmpresaId);
      if (categoria !== "todas") params.set("categoria", categoria);
      if (quickFilter === "no_leidos") params.set("soloNoLeidos", "true");
      if (quickFilter === "urgentes") params.set("soloUrgentes", "true");
      if (quickFilter === "adjuntos") params.set("soloConAdjuntos", "true");
      if (search.trim()) params.set("search", search.trim());

      const qs = params.toString();
      const [resData, msgData] = await Promise.all([
        apiRequest<BuzonResumen>(`/api/v1/buzon/resumen${resumenQuery}`),
        apiRequest<BuzonMensaje[]>(`/api/v1/buzon/mensajes${qs ? `?${qs}` : ""}`),
      ]);

      setResumen(resData);
      setMensajes(msgData ?? []);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "No pudimos cargar las notificaciones del Buzón SOL.");
    } finally {
      setLoading(false);
    }
  }, [effectiveEmpresaId, categoria, quickFilter, search]);

  useEffect(() => {
    if (!loadingWorkspace) {
      void loadData();
    }
  }, [loadingWorkspace, loadData]);

  // Suscripción SignalR para progreso de sincronización de Buzón SOL
  useEffect(() => {
    let active = true;
    const conn = createSunatProgressConnection((evt) => {
      if (!active || evt.tipoOperacion !== "sincronizacion_buzon") return;
      setLiveProgress(evt);
      if (evt.estado === "completado") {
        setSyncing(false);
        notify(evt.mensaje, "ok");
        void loadData();
      } else if (evt.estado === "error") {
        setSyncing(false);
        notify(evt.mensaje, "error");
      }
    });

    void conn.start().catch(() => {});
    return () => {
      active = false;
      void conn.stop().catch(() => {});
    };
  }, [loadData, notify]);

  async function handleSync() {
    setSyncing(true);
    setLiveProgress({
      tenantId: "",
      empresaId: effectiveEmpresaId || "",
      jobId: "",
      tipoOperacion: "sincronizacion_buzon",
      estado: "en_progreso",
      porcentaje: 5,
      mensaje: "Preparando sincronización con SUNAT...",
      timestampUtc: new Date().toISOString(),
    });
    try {
      const res = await apiRequest<SincronizarBuzonResponse>("/api/v1/buzon/sincronizar", {
        method: "POST",
        body: JSON.stringify({
          empresaId: effectiveEmpresaId || null,
          todasLasEmpresas: !effectiveEmpresaId,
          maxMensajes: 60,
        }),
      });
      if (res) {
        notify(res.mensaje, "ok");
      }
    } catch (err) {
      setSyncing(false);
      setLiveProgress(null);
      notify(err instanceof ApiError ? err.message : "No fue posible iniciar la sincronización.", "error");
    }
  }

  async function handleToggleRead(msg: BuzonMensaje, nextLeido: boolean) {
    try {
      await apiRequest(`/api/v1/buzon/mensajes/${msg.id}/leido`, {
        method: "PATCH",
        body: JSON.stringify({ leido: nextLeido }),
      });

      setMensajes((prev) => prev.map((m) => (m.id === msg.id ? { ...m, leido: nextLeido } : m)));
      if (selectedMsg?.id === msg.id) {
        setSelectedMsg({ ...selectedMsg, leido: nextLeido });
      }
      setResumen((prev) =>
        prev
          ? { ...prev, noLeidos: Math.max(0, prev.noLeidos + (nextLeido ? -1 : 1)) }
          : prev
      );
    } catch (err) {
      notify(err instanceof ApiError ? err.message : "No pudimos actualizar el estado del mensaje.", "error");
    }
  }

  async function handleOpenMessage(msg: BuzonMensaje) {
    setSelectedMsg(msg);
    if (!msg.leido) {
      await handleToggleRead(msg, true);
    }
  }

  async function handleDownloadAdjunto(msg: BuzonMensaje, idx: number, nombreArchivo: string) {
    const key = `${msg.id}-${idx}`;
    setDownloadingAdjKey(key);
    try {
      await apiDownloadFile(`/api/v1/buzon/mensajes/${msg.id}/adjuntos/${idx}`, nombreArchivo);
      notify(`Adjunto "${nombreArchivo}" descargado.`, "ok");
    } catch (err) {
      notify(err instanceof ApiError ? err.message : "No fue posible descargar el archivo adjunto.", "error");
    } finally {
      setDownloadingAdjKey(null);
    }
  }

  const scopeOptions = useMemo(() => {
    const base = [{ value: "all", label: "Todas las empresas del estudio", sublabel: `${empresas.length} registradas` }];
    return [
      ...base,
      ...empresas.map((e) => ({
        value: e.id,
        label: e.razonSocial,
        sublabel: `RUC ${e.ruc}`,
      })),
    ];
  }, [empresas]);

  return (
    <div className="space-y-6">
      {/* Encabezado limpio */}
      <div className="flex flex-col justify-between gap-4 sm:flex-row sm:items-end">
        <div>
          <h1 className="text-2xl font-semibold tracking-tight text-gray-900">Buzón Electrónico SOL</h1>
          <p className="mt-1 text-sm text-gray-500">
            Revisa notificaciones, resoluciones, citaciones y adjuntos de todas tus empresas desde una sola bandeja.
          </p>
        </div>

        <div className="flex w-full flex-col gap-3 sm:w-auto sm:flex-row sm:flex-wrap sm:items-center">
          <div className="w-full sm:w-64">
            <CustomSelect
              ariaLabel="Filtrar empresa en buzón"
              value={scope}
              onChange={setScope}
              options={scopeOptions}
            />
          </div>

          <button
            type="button"
            disabled={syncing || empresas.length === 0}
            onClick={() => void handleSync()}
            className="inline-flex min-h-[42px] w-full items-center justify-center gap-2 rounded-xl bg-blue-600 px-4 py-2 text-sm font-semibold text-white hover:bg-blue-700 disabled:opacity-50 sm:w-auto"
          >
            <RefreshCw className={syncing ? "h-4 w-4 animate-spin" : "h-4 w-4"} />
            {syncing ? "Sincronizando..." : "Sincronizar Buzón SOL"}
          </button>
        </div>
      </div>

      {/* Toast */}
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
            className="inline-flex min-h-[32px] min-w-[32px] items-center justify-center rounded-lg hover:bg-black/5"
            aria-label="Cerrar aviso"
          >
            <X className="h-4 w-4" />
          </button>
        </div>
      )}

      {/* Progreso en vivo SignalR */}
      {liveProgress && (
        <div className="rounded-2xl border border-gray-200/80 bg-white p-4">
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
          <div className="mt-2 h-2 w-full overflow-hidden rounded-full bg-gray-100">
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

      {/* Resumen KPI */}
      <div className="grid grid-cols-2 gap-4 lg:grid-cols-4">
        <div className="rounded-2xl border border-gray-200/80 bg-white p-4">
          <div className="flex items-center justify-between text-xs font-medium text-gray-500">
            <span>No leídos</span>
            <Mail className="h-4 w-4 text-blue-600" />
          </div>
          <div className="mt-2 text-2xl font-semibold text-gray-900 tabular-nums">
            {resumen?.noLeidos ?? 0}
          </div>
          <div className="mt-1 text-xs text-gray-400 tabular-nums">
            de {resumen?.totalMensajes ?? 0} totales
          </div>
        </div>

        <div className="rounded-2xl border border-gray-200/80 bg-white p-4">
          <div className="flex items-center justify-between text-xs font-medium text-gray-500">
            <span>Urgentes</span>
            <AlertTriangle className="h-4 w-4 text-red-600" />
          </div>
          <div className="mt-2 text-2xl font-semibold text-red-600 tabular-nums">
            {resumen?.urgentes ?? 0}
          </div>
          <div className="mt-1 text-xs text-gray-400">Prioridad alta</div>
        </div>

        <div className="rounded-2xl border border-gray-200/80 bg-white p-4">
          <div className="flex items-center justify-between text-xs font-medium text-gray-500">
            <span>Con adjuntos</span>
            <Paperclip className="h-4 w-4 text-gray-600" />
          </div>
          <div className="mt-2 text-2xl font-semibold text-gray-900 tabular-nums">
            {resumen?.conAdjuntos ?? 0}
          </div>
          <div className="mt-1 text-xs text-gray-400">Documentos descargables</div>
        </div>

        <div className="rounded-2xl border border-gray-200/80 bg-white p-4">
          <div className="flex items-center justify-between text-xs font-medium text-gray-500">
            <span>Citaciones / Resoluciones</span>
            <FileWarning className="h-4 w-4 text-amber-600" />
          </div>
          <div className="mt-2 text-2xl font-semibold text-amber-700 tabular-nums">
            {resumen?.citacionesYResoluciones ?? 0}
          </div>
          <div className="mt-1 text-xs text-gray-400">
            Última sync: {formatDateTime(resumen?.ultimaSincronizacionUtc ?? null)}
          </div>
        </div>
      </div>

      {/* Barra de filtros */}
      <div className="flex flex-col gap-3 rounded-2xl border border-gray-200/80 bg-white p-4 lg:flex-row lg:items-center lg:justify-between">
        <div className="inline-flex flex-wrap gap-1 rounded-xl bg-gray-100 p-1">
          {(
            [
              { id: "todos", label: "Todos" },
              { id: "no_leidos", label: "No leídos" },
              { id: "urgentes", label: "Urgentes" },
              { id: "adjuntos", label: "Con adjuntos" },
            ] as const
          ).map((f) => (
            <button
              key={f.id}
              type="button"
              onClick={() => setQuickFilter(f.id)}
              className={
                quickFilter === f.id
                  ? "min-h-[38px] rounded-lg bg-white px-3.5 py-1.5 text-xs font-semibold text-gray-900 shadow-xs"
                  : "min-h-[38px] rounded-lg px-3.5 py-1.5 text-xs font-medium text-gray-600 hover:text-gray-900"
              }
            >
              {f.label}
            </button>
          ))}
        </div>

        <div className="flex flex-1 flex-wrap items-center justify-end gap-3">
          <div className="relative min-w-[220px] flex-1 sm:max-w-xs">
            <Search className="pointer-events-none absolute top-1/2 left-3 h-4 w-4 -translate-y-1/2 text-gray-400" />
            <input
              type="text"
              value={search}
              onChange={(e) => setSearch(e.target.value)}
              placeholder="Buscar asunto, documento o RUC..."
              className="min-h-[42px] w-full rounded-xl border border-gray-200 bg-white pr-3 pl-9 text-sm outline-none focus:border-blue-600"
            />
          </div>

          <div className="w-52">
            <CustomSelect
              ariaLabel="Filtrar por categoría"
              value={categoria}
              onChange={setCategoria}
              options={CATEGORIA_OPTIONS}
            />
          </div>
        </div>
      </div>

      {/* Lista de mensajes */}
      {loading ? (
        <div className="space-y-3">
          <Skeleton className="h-20 w-full" />
          <Skeleton className="h-20 w-full" />
          <Skeleton className="h-20 w-full" />
        </div>
      ) : error ? (
        <div className="rounded-2xl border border-red-200 bg-red-50 p-6 text-center">
          <p className="text-sm font-medium text-red-800">{error}</p>
          <button
            type="button"
            onClick={() => void loadData()}
            className="mt-3 inline-flex min-h-[40px] items-center gap-2 rounded-xl bg-red-600 px-4 py-2 text-xs font-semibold text-white hover:bg-red-700"
          >
            Reintentar
          </button>
        </div>
      ) : mensajes.length === 0 ? (
        <div className="rounded-2xl border border-gray-200/80 bg-white p-12 text-center">
          <Inbox className="mx-auto h-10 w-10 text-gray-300" />
          <h2 className="mt-4 text-base font-semibold text-gray-900">
            No hay notificaciones que mostrar
          </h2>
          <p className="mt-1 text-sm text-gray-500">
            {resumen && resumen.totalMensajes > 0
              ? "Prueba cambiando los filtros seleccionados o limpiando la búsqueda."
              : "Sincroniza el Buzón Electrónico SOL para traer las notificaciones oficiales de tus empresas."}
          </p>
          {(!resumen || resumen.totalMensajes === 0) && empresas.length > 0 && (
            <button
              type="button"
              disabled={syncing}
              onClick={() => void handleSync()}
              className="mt-4 inline-flex min-h-[42px] items-center gap-2 rounded-xl bg-blue-600 px-4 py-2 text-sm font-semibold text-white hover:bg-blue-700 disabled:opacity-50"
            >
              <RefreshCw className={syncing ? "h-4 w-4 animate-spin" : "h-4 w-4"} />
              Sincronizar ahora
            </button>
          )}
        </div>
      ) : (
        <div className="overflow-hidden rounded-2xl border border-gray-200/80 bg-white divide-y divide-gray-100">
          {mensajes.map((msg) => (
            <div
              key={msg.id}
              className={
                msg.leido
                  ? "flex flex-col gap-3 px-5 py-4 transition-colors hover:bg-gray-50/80 sm:flex-row sm:items-center sm:justify-between"
                  : "flex flex-col gap-3 bg-blue-50/25 px-5 py-4 transition-colors hover:bg-blue-50/40 sm:flex-row sm:items-center sm:justify-between"
              }
            >
              <button
                type="button"
                onClick={() => void handleOpenMessage(msg)}
                className="flex flex-1 items-start gap-3 text-left"
              >
                <span
                  className={
                    msg.leido
                      ? "mt-2 h-2 w-2 shrink-0 rounded-full bg-transparent"
                      : "mt-2 h-2 w-2 shrink-0 rounded-full bg-blue-600"
                  }
                />
                <div className="min-w-0 flex-1 space-y-1">
                  <div className="flex flex-wrap items-center gap-2">
                    <span className={msg.leido ? "text-sm font-medium text-gray-800" : "text-sm font-semibold text-gray-950"}>
                      {msg.asunto}
                    </span>
                    {msg.urgente && (
                      <span className="inline-flex items-center rounded-full bg-red-100 px-2 py-0.5 text-[11px] font-semibold text-red-700">
                        Urgente
                      </span>
                    )}
                    <span className="inline-flex items-center rounded-full bg-gray-100 px-2 py-0.5 text-[11px] font-medium text-gray-600">
                      {msg.categoria}
                    </span>
                    {msg.remitente && msg.remitente.includes("·") && (
                      <span className="inline-flex items-center rounded-full bg-slate-100 px-2 py-0.5 text-[11px] font-medium text-slate-600">
                        {msg.remitente.replace("SUNAT · ", "Buzón ")}
                      </span>
                    )}
                    {msg.tieneAdjuntos && (
                      <span className="inline-flex items-center gap-1 rounded-full bg-blue-50 px-2 py-0.5 text-[11px] font-medium text-blue-700">
                        <Paperclip className="h-3 w-3" />
                        {msg.adjuntos.length || 1}
                      </span>
                    )}
                  </div>

                  <div className="flex flex-wrap items-center gap-x-3 gap-y-1 text-xs text-gray-500">
                    <span className="font-medium text-gray-700">{msg.empresaRazonSocial}</span>
                    <span className="tabular-nums">RUC {msg.empresaRuc}</span>
                    {msg.codigoDocumento && <span className="tabular-nums">Doc: {msg.codigoDocumento}</span>}
                    <span className="tabular-nums">{formatDateTime(msg.fechaNotificacionUtc)}</span>
                  </div>
                </div>
              </button>

              <div className="flex shrink-0 items-center gap-2">
                <button
                  type="button"
                  onClick={() => void handleToggleRead(msg, !msg.leido)}
                  title={msg.leido ? "Marcar como no leído" : "Marcar como leído"}
                  className="inline-flex min-h-[40px] min-w-[40px] items-center justify-center rounded-xl border border-gray-200 bg-white text-gray-600 hover:bg-gray-50 hover:text-gray-900"
                >
                  {msg.leido ? <Mail className="h-4 w-4" /> : <MailOpen className="h-4 w-4" />}
                </button>
              </div>
            </div>
          ))}
        </div>
      )}

      {/* Modal de detalle del mensaje */}
      {selectedMsg && (
        <div
          className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 p-4 backdrop-blur-xs"
          onClick={() => setSelectedMsg(null)}
        >
          <div
            className="max-h-[85vh] w-full max-w-2xl overflow-y-auto rounded-2xl border border-gray-200 bg-white p-6 shadow-2xl"
            onClick={(e) => e.stopPropagation()}
          >
            <div className="flex items-start justify-between gap-4 border-b border-gray-100 pb-4">
              <div className="space-y-1">
                <div className="flex flex-wrap items-center gap-2">
                  {selectedMsg.urgente && (
                    <span className="inline-flex items-center rounded-full bg-red-100 px-2.5 py-0.5 text-xs font-semibold text-red-700">
                      Urgente
                    </span>
                  )}
                  <span className="inline-flex items-center rounded-full bg-gray-100 px-2.5 py-0.5 text-xs font-medium text-gray-700">
                    {selectedMsg.categoria}
                  </span>
                  {selectedMsg.codigoDocumento && (
                    <span className="text-xs font-medium text-gray-500 tabular-nums">
                      {selectedMsg.codigoDocumento}
                    </span>
                  )}
                </div>
                <h2 className="text-lg font-semibold text-gray-900">{selectedMsg.asunto}</h2>
                <p className="text-xs text-gray-500">
                  {selectedMsg.empresaRazonSocial} · RUC{" "}
                  <span className="tabular-nums">{selectedMsg.empresaRuc}</span> ·{" "}
                  <span className="tabular-nums">{formatDateTime(selectedMsg.fechaNotificacionUtc)}</span>
                </p>
              </div>
              <button
                type="button"
                onClick={() => setSelectedMsg(null)}
                className="inline-flex min-h-[40px] min-w-[40px] items-center justify-center rounded-xl text-gray-500 hover:bg-gray-100 hover:text-gray-900"
                aria-label="Cerrar detalle"
              >
                <X className="h-5 w-5" />
              </button>
            </div>

            <div className="mt-4 space-y-4">
              <div className="rounded-xl bg-[#FAFAFA] p-4 text-sm leading-relaxed text-gray-700 whitespace-pre-wrap">
                {selectedMsg.resumenContenido ||
                  "Notificación oficial recibida en el Buzón Electrónico SOL de SUNAT. Revisa los documentos adjuntos o consulta el detalle completo en tu portal SOL."}
              </div>

              {selectedMsg.adjuntos.length > 0 && (
                <div className="space-y-2">
                  <div className="text-xs font-semibold uppercase tracking-wider text-gray-500">
                    Documentos adjuntos
                  </div>
                  <div className="divide-y divide-gray-100 rounded-xl border border-gray-200/80">
                    {selectedMsg.adjuntos.map((adj) => {
                      const key = `${selectedMsg.id}-${adj.index}`;
                      const busy = downloadingAdjKey === key;
                      return (
                        <div key={adj.index} className="flex items-center justify-between gap-3 px-4 py-3">
                          <div className="flex min-w-0 items-center gap-2.5">
                            <Paperclip className="h-4 w-4 shrink-0 text-blue-600" />
                            <span className="truncate text-sm font-medium text-gray-800">
                              {adj.nombreArchivo}
                            </span>
                          </div>
                          <button
                            type="button"
                            disabled={busy}
                            onClick={() => void handleDownloadAdjunto(selectedMsg, adj.index, adj.nombreArchivo)}
                            className="inline-flex min-h-[40px] items-center gap-1.5 rounded-xl bg-gray-900 px-3.5 py-1.5 text-xs font-semibold text-white hover:bg-gray-800 disabled:opacity-50"
                          >
                            <Download className="h-3.5 w-3.5" />
                            {busy ? "Descargando..." : "Descargar PDF"}
                          </button>
                        </div>
                      );
                    })}
                  </div>
                </div>
              )}
            </div>

            <div className="mt-6 flex items-center justify-between border-t border-gray-100 pt-4">
              <button
                type="button"
                onClick={() => void handleToggleRead(selectedMsg, !selectedMsg.leido)}
                className="inline-flex min-h-[40px] items-center gap-2 rounded-xl border border-gray-200 px-4 py-2 text-xs font-semibold text-gray-700 hover:bg-gray-50"
              >
                {selectedMsg.leido ? <Mail className="h-4 w-4" /> : <MailOpen className="h-4 w-4" />}
                {selectedMsg.leido ? "Marcar como no leído" : "Marcar como leído"}
              </button>
              <button
                type="button"
                onClick={() => setSelectedMsg(null)}
                className="inline-flex min-h-[40px] items-center rounded-xl bg-blue-600 px-4 py-2 text-xs font-semibold text-white hover:bg-blue-700"
              >
                Listo
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}

export default function BuzonPage() {
  return (
    <AppShell>
      <BuzonContent />
    </AppShell>
  );
}
