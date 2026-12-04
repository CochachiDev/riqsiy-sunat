"use client";

import { useCallback, useEffect, useRef, useState, type FormEvent } from "react";
import {
  AlertTriangle,
  Bell,
  CalendarClock,
  CheckCircle2,
  Pencil,
  Play,
  Plus,
  RefreshCw,
  Trash2,
  X,
} from "lucide-react";
import { AppShell, useWorkspace } from "@/components/layout/app-shell";
import { CustomSelect } from "@/components/ui/custom-select";
import { Skeleton } from "@/components/ui/skeleton";
import { ToggleSwitch } from "@/components/ui/toggle-switch";
import { ApiError, apiRequest } from "@/lib/api-client";
import { createSunatProgressConnection } from "@/lib/sunat-hub";
import type {
  EjecutarTareaAhoraResponse,
  SunatJobProgressEvent,
  TareaProgramada,
} from "@/lib/types";

const TIPO_TAREA_OPTIONS = [
  { value: "BuzonSol", label: "Revisión de Buzón Electrónico SOL", sublabel: "Detecta nuevas notificaciones y alertas urgentes" },
  { value: "SirePropuesta", label: "Consulta de Propuesta SIRE", sublabel: "Actualiza RCE Compras o RVIE Ventas del mes" },
];

const TIPO_SIRE_OPTIONS = [
  { value: "RceCompras", label: "RCE - Registro de Compras" },
  { value: "RvieVentas", label: "RVIE - Registro de Ventas" },
];

const FRECUENCIA_PRESETS = [
  { value: "0 8 * * 1-5", label: "Lunes a viernes · 8:00 AM" },
  { value: "0 8 * * *", label: "Todos los días · 8:00 AM" },
  { value: "0 */6 * * *", label: "Cada 6 horas" },
  { value: "0 8,16 * * 1-5", label: "Dos veces al día (8:00 AM y 4:00 PM)" },
  { value: "0 9 1 * *", label: "Primer día de cada mes · 9:00 AM" },
  { value: "custom", label: "Horario personalizado" },
];

const CANAL_OPTIONS = [
  { value: "Ninguno", label: "Sin aviso externo", sublabel: "Solo registra el resultado en el panel" },
  { value: "Email", label: "Correo electrónico", sublabel: "Envía alerta por email cuando hay novedades" },
  { value: "WhatsApp", label: "WhatsApp", sublabel: "Envía alerta al número configurado" },
];

function describeCron(cron: string): string {
  const found = FRECUENCIA_PRESETS.find((p) => p.value === cron);
  return found ? found.label : `Personalizado (${cron})`;
}

function formatDateTime(iso: string | null): string {
  if (!iso) return "Aún sin ejecutar";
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

function TareasContent() {
  const { empresas, activeEmpresaId, loadingWorkspace } = useWorkspace();

  const [tareas, setTareas] = useState<TareaProgramada[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [toast, setToast] = useState<{ text: string; tone: "ok" | "error" } | null>(null);
  const [liveProgress, setLiveProgress] = useState<SunatJobProgressEvent | null>(null);

  // Modal crear / editar
  const [modalOpen, setModalOpen] = useState(false);
  const [editingId, setEditingId] = useState<string | null>(null);
  const [empresaId, setEmpresaId] = useState<string>("");
  const [nombre, setNombre] = useState<string>("");
  const [tipoTarea, setTipoTarea] = useState<string>("BuzonSol");
  const [tipoRegistroSire, setTipoRegistroSire] = useState<string>("RceCompras");
  const [preset, setPreset] = useState<string>("0 8 * * 1-5");
  const [customCron, setCustomCron] = useState<string>("0 8 * * 1-5");
  const [canal, setCanal] = useState<string>("Email");
  const [destino, setDestino] = useState<string>("");
  const [soloUrgentes, setSoloUrgentes] = useState<boolean>(false);
  const [activa, setActiva] = useState<boolean>(true);
  const [saving, setSaving] = useState(false);

  // Confirmación de eliminación + ejecución inmediata
  const [deleteTarget, setDeleteTarget] = useState<TareaProgramada | null>(null);
  const [deleting, setDeleting] = useState(false);
  const [runningId, setRunningId] = useState<string | null>(null);

  const toastTimer = useRef<ReturnType<typeof setTimeout> | null>(null);

  const notify = useCallback((text: string, tone: "ok" | "error" = "ok") => {
    setToast({ text, tone });
    if (toastTimer.current) clearTimeout(toastTimer.current);
    toastTimer.current = setTimeout(() => setToast(null), 5000);
  }, []);

  const loadTareas = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const data = await apiRequest<TareaProgramada[]>("/api/v1/tareas");
      setTareas(data ?? []);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "No pudimos cargar las tareas programadas.");
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    if (!loadingWorkspace) {
      void loadTareas();
    }
  }, [loadingWorkspace, loadTareas]);

  useEffect(() => {
    let active = true;
    const conn = createSunatProgressConnection((evt) => {
      if (!active || evt.tipoOperacion !== "tarea_programada") return;
      setLiveProgress(evt);
      if (evt.estado === "completado") {
        setRunningId(null);
        notify(evt.mensaje, "ok");
        void loadTareas();
      } else if (evt.estado === "error") {
        setRunningId(null);
        notify(evt.mensaje, "error");
        void loadTareas();
      }
    });

    void conn.start().catch(() => {});
    return () => {
      active = false;
      void conn.stop().catch(() => {});
    };
  }, [loadTareas, notify]);

  function openCreateModal() {
    const defaultEmpId = activeEmpresaId || empresas[0]?.id || "";
    const defaultEmp = empresas.find((e) => e.id === defaultEmpId);
    setEditingId(null);
    setEmpresaId(defaultEmpId);
    setNombre("Revisión diaria de Buzón SOL");
    setTipoTarea("BuzonSol");
    setTipoRegistroSire("RceCompras");
    setPreset("0 8 * * 1-5");
    setCustomCron("0 8 * * 1-5");
    setCanal(defaultEmp?.correoNotificacion ? "Email" : "Ninguno");
    setDestino(defaultEmp?.correoNotificacion ?? "");
    setSoloUrgentes(false);
    setActiva(true);
    setModalOpen(true);
  }

  function openEditModal(t: TareaProgramada) {
    const matchedPreset = FRECUENCIA_PRESETS.find((p) => p.value === t.cronExpression);
    setEditingId(t.id);
    setEmpresaId(t.empresaId);
    setNombre(t.nombre);
    setTipoTarea(t.tipoTarea);
    setTipoRegistroSire(t.tipoRegistroSire ?? "RceCompras");
    setPreset(matchedPreset ? matchedPreset.value : "custom");
    setCustomCron(t.cronExpression);
    setCanal(t.canalNotificacion);
    setDestino(t.destinoNotificacion ?? "");
    setSoloUrgentes(t.soloUrgentes);
    setActiva(t.activa);
    setModalOpen(true);
  }

  async function handleSubmit(e: FormEvent) {
    e.preventDefault();
    const cron = preset === "custom" ? customCron.trim() : preset;
    setSaving(true);
    try {
      const payload = {
        empresaId,
        nombre: nombre.trim(),
        tipoTarea,
        cronExpression: cron,
        canalNotificacion: canal,
        destinoNotificacion: canal === "Ninguno" ? null : destino.trim() || null,
        activa,
        tipoRegistroSire: tipoTarea === "SirePropuesta" ? tipoRegistroSire : null,
        soloUrgentes: tipoTarea === "BuzonSol" ? soloUrgentes : false,
      };

      if (editingId) {
        await apiRequest<TareaProgramada>(`/api/v1/tareas/${editingId}`, {
          method: "PUT",
          body: JSON.stringify(payload),
        });
        notify("Tarea programada actualizada.", "ok");
      } else {
        await apiRequest<TareaProgramada>("/api/v1/tareas", {
          method: "POST",
          body: JSON.stringify(payload),
        });
        notify("Tarea programada creada y activada.", "ok");
      }

      setModalOpen(false);
      await loadTareas();
    } catch (err) {
      notify(err instanceof ApiError ? err.message : "No se pudo guardar la tarea programada.", "error");
    } finally {
      setSaving(false);
    }
  }

  async function handleToggleActive(t: TareaProgramada, nextActiva: boolean) {
    try {
      await apiRequest<TareaProgramada>(`/api/v1/tareas/${t.id}/estado`, {
        method: "PATCH",
        body: JSON.stringify({ activa: nextActiva }),
      });
      setTareas((prev) => prev.map((item) => (item.id === t.id ? { ...item, activa: nextActiva } : item)));
      notify(nextActiva ? `Tarea "${t.nombre}" activada.` : `Tarea "${t.nombre}" pausada.`, "ok");
    } catch (err) {
      notify(err instanceof ApiError ? err.message : "No pudimos cambiar el estado de la tarea.", "error");
    }
  }

  async function handleExecuteNow(t: TareaProgramada) {
    setRunningId(t.id);
    setLiveProgress({
      tenantId: "",
      empresaId: t.empresaId,
      jobId: "",
      tipoOperacion: "tarea_programada",
      estado: "en_progreso",
      porcentaje: 8,
      mensaje: `Iniciando "${t.nombre}"...`,
      timestampUtc: new Date().toISOString(),
    });
    try {
      const res = await apiRequest<EjecutarTareaAhoraResponse>(`/api/v1/tareas/${t.id}/ejecutar`, {
        method: "POST",
      });
      if (res) notify(res.mensaje, "ok");
    } catch (err) {
      setRunningId(null);
      setLiveProgress(null);
      notify(err instanceof ApiError ? err.message : "No se pudo ejecutar la tarea.", "error");
    }
  }

  async function handleConfirmDelete() {
    if (!deleteTarget) return;
    setDeleting(true);
    try {
      await apiRequest(`/api/v1/tareas/${deleteTarget.id}`, { method: "DELETE" });
      notify(`Tarea "${deleteTarget.nombre}" eliminada.`, "ok");
      setDeleteTarget(null);
      await loadTareas();
    } catch (err) {
      notify(err instanceof ApiError ? err.message : "No pudimos eliminar la tarea.", "error");
    } finally {
      setDeleting(false);
    }
  }

  const activasCount = tareas.filter((t) => t.activa).length;
  const pausadasCount = tareas.length - activasCount;
  const totalEjecuciones = tareas.reduce((acc, t) => acc + t.totalEjecuciones, 0);

  return (
    <div className="space-y-6">
      {/* Encabezado */}
      <div className="flex flex-col justify-between gap-4 sm:flex-row sm:items-end">
        <div>
          <h1 className="text-2xl font-semibold tracking-tight text-gray-900">Tareas programadas</h1>
          <p className="mt-1 text-sm text-gray-500">
            Automatiza la revisión periódica del Buzón Electrónico SOL y tus propuestas SIRE con avisos por correo o WhatsApp.
          </p>
        </div>

        <button
          type="button"
          disabled={empresas.length === 0}
          onClick={openCreateModal}
          className="inline-flex min-h-[42px] items-center gap-2 rounded-xl bg-blue-600 px-4 py-2 text-sm font-semibold text-white hover:bg-blue-700 disabled:opacity-50"
        >
          <Plus className="h-4 w-4" />
          Nueva tarea programada
        </button>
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

      {/* Progreso en vivo */}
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

      {/* KPIs */}
      <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
        <div className="rounded-2xl border border-gray-200/80 bg-white p-4">
          <div className="text-xs font-medium text-gray-500">Tareas activas</div>
          <div className="mt-2 text-2xl font-semibold text-emerald-600 tabular-nums">{activasCount}</div>
          <div className="mt-1 text-xs text-gray-400">Ejecutándose en hora de Perú</div>
        </div>
        <div className="rounded-2xl border border-gray-200/80 bg-white p-4">
          <div className="text-xs font-medium text-gray-500">Tareas pausadas</div>
          <div className="mt-2 text-2xl font-semibold text-gray-900 tabular-nums">{pausadasCount}</div>
          <div className="mt-1 text-xs text-gray-400">Detenidas temporalmente</div>
        </div>
        <div className="rounded-2xl border border-gray-200/80 bg-white p-4">
          <div className="text-xs font-medium text-gray-500">Ejecuciones realizadas</div>
          <div className="mt-2 text-2xl font-semibold text-blue-700 tabular-nums">{totalEjecuciones}</div>
          <div className="mt-1 text-xs text-gray-400">Histórico acumulado</div>
        </div>
      </div>

      {/* Lista de tareas */}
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
            onClick={() => void loadTareas()}
            className="mt-3 inline-flex min-h-[40px] items-center rounded-xl bg-red-600 px-4 py-2 text-xs font-semibold text-white hover:bg-red-700"
          >
            Reintentar
          </button>
        </div>
      ) : tareas.length === 0 ? (
        <div className="rounded-2xl border border-gray-200/80 bg-white p-12 text-center">
          <CalendarClock className="mx-auto h-10 w-10 text-gray-300" />
          <h2 className="mt-4 text-base font-semibold text-gray-900">
            Aún no tienes tareas automatizadas
          </h2>
          <p className="mt-1 text-sm text-gray-500">
            Programa revisiones automáticas del Buzón SOL o consultas SIRE para recibir alertas antes de cualquier vencimiento.
          </p>
          {empresas.length > 0 && (
            <button
              type="button"
              onClick={openCreateModal}
              className="mt-4 inline-flex min-h-[42px] items-center gap-2 rounded-xl bg-blue-600 px-4 py-2 text-sm font-semibold text-white hover:bg-blue-700"
            >
              <Plus className="h-4 w-4" />
              Crear primera tarea
            </button>
          )}
        </div>
      ) : (
        <div className="overflow-hidden rounded-2xl border border-gray-200/80 bg-white divide-y divide-gray-100">
          {tareas.map((t) => {
            const isRunning = runningId === t.id;
            return (
              <div
                key={t.id}
                className="flex flex-col gap-4 px-5 py-4 lg:flex-row lg:items-center lg:justify-between"
              >
                <div className="min-w-0 flex-1 space-y-1.5">
                  <div className="flex flex-wrap items-center gap-2">
                    <span className="text-sm font-semibold text-gray-900">{t.nombre}</span>
                    <span className="inline-flex items-center rounded-full bg-blue-50 px-2.5 py-0.5 text-[11px] font-semibold text-blue-700">
                      {t.tipoTarea === "BuzonSol"
                        ? "Buzón SOL"
                        : `SIRE ${t.tipoRegistroSire === "RvieVentas" ? "Ventas" : "Compras"}`}
                    </span>
                    {t.ultimoEstado && (
                      <span
                        className={
                          t.ultimoEstado === "Exitoso"
                            ? "inline-flex items-center rounded-full bg-emerald-50 px-2 py-0.5 text-[11px] font-medium text-emerald-700"
                            : t.ultimoEstado === "Error"
                              ? "inline-flex items-center rounded-full bg-red-50 px-2 py-0.5 text-[11px] font-medium text-red-700"
                              : "inline-flex items-center rounded-full bg-gray-100 px-2 py-0.5 text-[11px] font-medium text-gray-600"
                        }
                      >
                        {t.ultimoEstado}
                      </span>
                    )}
                  </div>

                  <div className="flex flex-wrap items-center gap-x-4 gap-y-1 text-xs text-gray-500">
                    <span className="font-medium text-gray-700">{t.empresaRazonSocial}</span>
                    <span className="tabular-nums">RUC {t.empresaRuc}</span>
                    <span className="inline-flex items-center gap-1">
                      <CalendarClock className="h-3.5 w-3.5 text-gray-400" />
                      {describeCron(t.cronExpression)}
                    </span>
                    <span className="inline-flex items-center gap-1">
                      <Bell className="h-3.5 w-3.5 text-gray-400" />
                      {t.canalNotificacion === "Ninguno"
                        ? "Solo en panel"
                        : `${t.canalNotificacion}${t.destinoNotificacion ? ` · ${t.destinoNotificacion}` : ""}`}
                    </span>
                  </div>

                  <div className="text-xs text-gray-400">
                    Última ejecución: <span className="tabular-nums">{formatDateTime(t.ultimaEjecucionUtc)}</span>
                    {t.ultimoResumen ? ` — ${t.ultimoResumen}` : ""}
                  </div>
                </div>

                <div className="flex flex-wrap items-center gap-2.5">
                  <ToggleSwitch
                    checked={t.activa}
                    onChange={(next) => void handleToggleActive(t, next)}
                    label={t.activa ? "Activa" : "Pausada"}
                  />

                  <button
                    type="button"
                    disabled={isRunning}
                    onClick={() => void handleExecuteNow(t)}
                    className="inline-flex min-h-[40px] items-center gap-1.5 rounded-xl border border-gray-200 bg-white px-3 py-1.5 text-xs font-semibold text-gray-700 hover:bg-gray-50 disabled:opacity-50"
                  >
                    {isRunning ? <RefreshCw className="h-3.5 w-3.5 animate-spin" /> : <Play className="h-3.5 w-3.5" />}
                    Ejecutar ahora
                  </button>

                  <button
                    type="button"
                    onClick={() => openEditModal(t)}
                    aria-label={`Editar ${t.nombre}`}
                    className="inline-flex min-h-[40px] min-w-[40px] items-center justify-center rounded-xl border border-gray-200 bg-white text-gray-600 hover:bg-gray-50 hover:text-gray-900"
                  >
                    <Pencil className="h-4 w-4" />
                  </button>

                  <button
                    type="button"
                    onClick={() => setDeleteTarget(t)}
                    aria-label={`Eliminar ${t.nombre}`}
                    className="inline-flex min-h-[40px] min-w-[40px] items-center justify-center rounded-xl border border-gray-200 bg-white text-red-600 hover:bg-red-50"
                  >
                    <Trash2 className="h-4 w-4" />
                  </button>
                </div>
              </div>
            );
          })}
        </div>
      )}

      {/* Modal Crear / Editar Tarea */}
      {modalOpen && (
        <div
          className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 p-4 backdrop-blur-xs"
          onClick={() => setModalOpen(false)}
        >
          <form
            onSubmit={(e) => void handleSubmit(e)}
            onClick={(e) => e.stopPropagation()}
            className="max-h-[90vh] w-full max-w-xl space-y-4 overflow-y-auto rounded-2xl border border-gray-200 bg-white p-6 shadow-2xl"
          >
            <div className="flex items-center justify-between border-b border-gray-100 pb-3">
              <h2 className="text-lg font-semibold text-gray-900">
                {editingId ? "Editar tarea programada" : "Nueva tarea programada"}
              </h2>
              <button
                type="button"
                onClick={() => setModalOpen(false)}
                className="inline-flex min-h-[40px] min-w-[40px] items-center justify-center rounded-xl text-gray-500 hover:bg-gray-100"
                aria-label="Cerrar formulario"
              >
                <X className="h-5 w-5" />
              </button>
            </div>

            <div>
              <label htmlFor="tareaNombre" className="mb-1.5 block text-xs font-medium text-gray-700">
                Nombre de la automatización
              </label>
              <input
                id="tareaNombre"
                required
                minLength={3}
                maxLength={150}
                value={nombre}
                onChange={(e) => setNombre(e.target.value)}
                placeholder="Ej. Revisión diaria Buzón SOL"
                className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3 text-sm outline-none focus:border-blue-600"
              />
            </div>

            {!editingId && (
              <div>
                <span className="mb-1.5 block text-xs font-medium text-gray-700">Empresa</span>
                <CustomSelect
                  ariaLabel="Empresa de la tarea"
                  value={empresaId}
                  onChange={setEmpresaId}
                  options={empresas.map((e) => ({
                    value: e.id,
                    label: e.razonSocial,
                    sublabel: `RUC ${e.ruc}`,
                  }))}
                />
              </div>
            )}

            <div>
              <span className="mb-1.5 block text-xs font-medium text-gray-700">Acción automática</span>
              <CustomSelect
                ariaLabel="Tipo de tarea"
                value={tipoTarea}
                onChange={setTipoTarea}
                options={TIPO_TAREA_OPTIONS}
              />
            </div>

            {tipoTarea === "SirePropuesta" && (
              <div>
                <span className="mb-1.5 block text-xs font-medium text-gray-700">Libro SIRE</span>
                <CustomSelect
                  ariaLabel="Tipo de libro SIRE"
                  value={tipoRegistroSire}
                  onChange={setTipoRegistroSire}
                  options={TIPO_SIRE_OPTIONS}
                />
              </div>
            )}

            <div>
              <span className="mb-1.5 block text-xs font-medium text-gray-700">Frecuencia (Hora de Perú)</span>
              <CustomSelect
                ariaLabel="Frecuencia"
                value={preset}
                onChange={(val) => {
                  setPreset(val);
                  if (val !== "custom") setCustomCron(val);
                }}
                options={FRECUENCIA_PRESETS}
              />
            </div>

            {preset === "custom" && (
              <div>
                <label htmlFor="customCron" className="mb-1.5 block text-xs font-medium text-gray-700">
                  Programación avanzada (5 campos: minuto hora día mes día-semana)
                </label>
                <input
                  id="customCron"
                  required
                  value={customCron}
                  onChange={(e) => setCustomCron(e.target.value)}
                  placeholder="0 8 * * 1-5"
                  className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3 font-mono text-sm outline-none focus:border-blue-600"
                />
              </div>
            )}

            <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
              <div>
                <span className="mb-1.5 block text-xs font-medium text-gray-700">Canal de alerta</span>
                <CustomSelect
                  ariaLabel="Canal de notificación"
                  value={canal}
                  onChange={setCanal}
                  options={CANAL_OPTIONS}
                />
              </div>

              {canal !== "Ninguno" && (
                <div>
                  <label htmlFor="tareaDestino" className="mb-1.5 block text-xs font-medium text-gray-700">
                    {canal === "Email" ? "Correo destinatario" : "Número WhatsApp"}
                  </label>
                  <input
                    id="tareaDestino"
                    required={canal === "WhatsApp"}
                    type={canal === "Email" ? "email" : "text"}
                    value={destino}
                    onChange={(e) => setDestino(e.target.value)}
                    placeholder={canal === "Email" ? "contador@estudio.pe" : "+51999888777"}
                    className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3 text-sm outline-none focus:border-blue-600"
                  />
                </div>
              )}
            </div>

            <div className="space-y-3 border-t border-gray-100 pt-3">
              {tipoTarea === "BuzonSol" && canal !== "Ninguno" && (
                <ToggleSwitch
                  checked={soloUrgentes}
                  onChange={setSoloUrgentes}
                  label="Avisar únicamente cuando lleguen notificaciones urgentes"
                />
              )}
              <ToggleSwitch
                checked={activa}
                onChange={setActiva}
                label="Mantener tarea activa al guardar"
              />
            </div>

            <div className="flex items-center justify-end gap-3 border-t border-gray-100 pt-4">
              <button
                type="button"
                onClick={() => setModalOpen(false)}
                className="inline-flex min-h-[42px] items-center rounded-xl border border-gray-200 px-4 py-2 text-sm font-medium text-gray-700 hover:bg-gray-50"
              >
                Cancelar
              </button>
              <button
                type="submit"
                disabled={saving}
                className="inline-flex min-h-[42px] items-center gap-2 rounded-xl bg-blue-600 px-5 py-2 text-sm font-semibold text-white hover:bg-blue-700 disabled:opacity-50"
              >
                {saving && <RefreshCw className="h-4 w-4 animate-spin" />}
                {editingId ? "Guardar cambios" : "Crear tarea"}
              </button>
            </div>
          </form>
        </div>
      )}

      {/* Diálogo de confirmación de eliminación */}
      {deleteTarget && (
        <div
          className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 p-4 backdrop-blur-xs"
          onClick={() => setDeleteTarget(null)}
        >
          <div
            role="alertdialog"
            aria-modal="true"
            onClick={(e) => e.stopPropagation()}
            className="w-full max-w-md rounded-2xl border border-gray-200 bg-white p-6 shadow-2xl"
          >
            <h2 className="text-base font-semibold text-gray-900">Eliminar tarea programada</h2>
            <p className="mt-2 text-sm text-gray-600">
              ¿Deseas eliminar <span className="font-semibold text-gray-900">{deleteTarget.nombre}</span>? Dejará de ejecutarse automáticamente en adelante.
            </p>
            <div className="mt-6 flex items-center justify-end gap-3">
              <button
                type="button"
                onClick={() => setDeleteTarget(null)}
                className="inline-flex min-h-[40px] items-center rounded-xl border border-gray-200 px-4 py-2 text-sm font-medium text-gray-700 hover:bg-gray-50"
              >
                Cancelar
              </button>
              <button
                type="button"
                disabled={deleting}
                onClick={() => void handleConfirmDelete()}
                className="inline-flex min-h-[40px] items-center gap-2 rounded-xl bg-red-600 px-4 py-2 text-sm font-semibold text-white hover:bg-red-700 disabled:opacity-50"
              >
                {deleting ? "Eliminando..." : "Eliminar"}
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}

export default function TareasPage() {
  return (
    <AppShell>
      <TareasContent />
    </AppShell>
  );
}
