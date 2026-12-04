"use client";

import { useCallback, useEffect, useRef, useState, type FormEvent } from "react";
import {
  Building2,
  CheckCircle2,
  KeyRound,
  Lock,
  Pencil,
  Plus,
  RefreshCw,
  Search,
  ShieldCheck,
  Trash2,
  X,
} from "lucide-react";
import { AppShell, useWorkspace } from "@/components/layout/app-shell";
import { Skeleton } from "@/components/ui/skeleton";
import { ToggleSwitch } from "@/components/ui/toggle-switch";
import { ApiError, apiRequest } from "@/lib/api-client";
import { createSunatProgressConnection } from "@/lib/sunat-hub";
import type {
  CreateEmpresaPayload,
  Empresa,
  RucLookupResult,
  SunatJobEnqueuedResponse,
  SunatJobProgressEvent,
  UpdateEmpresaPayload,
} from "@/lib/types";

function EmpresasContent() {
  const { reloadEmpresas } = useWorkspace();
  const [empresas, setEmpresas] = useState<Empresa[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [search, setSearch] = useState("");
  const searchRef = useRef("");
  const [toast, setToast] = useState<{ text: string; tone: "success" | "error" } | null>(null);

  // Estado de progreso en vivo por empresaId (SignalR)
  const [liveProgress, setLiveProgress] = useState<Record<string, SunatJobProgressEvent>>({});

  // Modal de creación / edición
  const [showModal, setShowModal] = useState(false);
  const [editingEmpresa, setEditingEmpresa] = useState<Empresa | null>(null);
  const [saving, setSaving] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);
  const [ruc, setRuc] = useState("");
  const [razonSocial, setRazonSocial] = useState("");
  const [lookingUpRuc, setLookingUpRuc] = useState(false);
  const [rucLookupInfo, setRucLookupInfo] = useState<{ text: string; tone: "ok" | "muted" } | null>(null);
  const lastLookedUpRucRef = useRef<string>("");
  const [correo, setCorreo] = useState("");
  const [usuarioSol, setUsuarioSol] = useState("");
  const [claveSol, setClaveSol] = useState("");
  const [sireClientId, setSireClientId] = useState("");
  const [sireClientSecret, setSireClientSecret] = useState("");
  const [cpeClientId, setCpeClientId] = useState("");
  const [cpeClientSecret, setCpeClientSecret] = useState("");

  // AlertDialog de confirmación para eliminar (Apple HIG, sin window.confirm)
  const [pendingDelete, setPendingDelete] = useState<Empresa | null>(null);
  const [deleting, setDeleting] = useState(false);

  const notify = useCallback((text: string, tone: "success" | "error" = "success") => {
    setToast({ text, tone });
    setTimeout(() => setToast(null), 4500);
  }, []);

  const loadEmpresas = useCallback(async (query = "") => {
    setLoading(true);
    setError(null);
    try {
      const qs = query.trim() ? `?search=${encodeURIComponent(query.trim())}` : "";
      const list = await apiRequest<Empresa[]>(`/api/v1/empresas${qs}`);
      setEmpresas(list ?? []);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "No pudimos cargar las empresas.");
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    searchRef.current = search;
    const timer = setTimeout(() => {
      void loadEmpresas(search);
    }, 250);
    return () => clearTimeout(timer);
  }, [search, loadEmpresas]);

  // Suscripción estable en tiempo real al Hub SignalR (sin reconectar al escribir en el buscador)
  useEffect(() => {
    const conn = createSunatProgressConnection((evt) => {
      if (evt.tipoOperacion !== "validar_sol" && evt.tipoOperacion !== "obtener_credenciales_api") {
        return;
      }
      setLiveProgress((prev) => ({ ...prev, [evt.empresaId]: evt }));

      if (evt.estado === "completado") {
        notify(evt.mensaje, "success");
        void loadEmpresas(searchRef.current);
        void reloadEmpresas();
      } else if (evt.estado === "error") {
        notify(evt.mensaje, "error");
        void loadEmpresas(searchRef.current);
      }
    });

    void conn.start().catch(() => {
      // Reconexión silenciosa si la sesión aún se está cargando
    });

    return () => {
      void conn.stop();
    };
  }, [loadEmpresas, notify, reloadEmpresas]);

  function openCreateModal() {
    setEditingEmpresa(null);
    setRuc("");
    setRazonSocial("");
    setLookingUpRuc(false);
    setRucLookupInfo(null);
    lastLookedUpRucRef.current = "";
    setCorreo("");
    setUsuarioSol("");
    setClaveSol("");
    setSireClientId("");
    setSireClientSecret("");
    setCpeClientId("");
    setCpeClientSecret("");
    setFormError(null);
    setShowModal(true);
  }

  function openEditModal(emp: Empresa) {
    setEditingEmpresa(emp);
    setRuc(emp.ruc);
    setRazonSocial(emp.razonSocial);
    setLookingUpRuc(false);
    setRucLookupInfo(null);
    lastLookedUpRucRef.current = emp.ruc;
    setCorreo(emp.correoNotificacion ?? "");
    setUsuarioSol("");
    setClaveSol("");
    setSireClientId("");
    setSireClientSecret("");
    setCpeClientId("");
    setCpeClientSecret("");
    setFormError(null);
    setShowModal(true);
  }

  const lookupRucData = useCallback(async (targetRuc: string) => {
    const clean = targetRuc.replace(/\D/g, "");
    if (clean.length !== 11) return;

    lastLookedUpRucRef.current = clean;
    setLookingUpRuc(true);
    setRucLookupInfo(null);
    try {
      const data = await apiRequest<RucLookupResult>(`/api/v1/empresas/lookup-ruc/${clean}`);
      if (data?.razonSocial) {
        setRazonSocial(data.razonSocial);
        const badges = [data.estado, data.condicion].filter(Boolean).join(" · ");
        setRucLookupInfo({
          text: badges ? `Razón social completada (${badges})` : "Razón social completada automáticamente",
          tone: "ok",
        });
      }
    } catch (err) {
      setRucLookupInfo({
        text: err instanceof ApiError ? err.message : "No se encontró razón social. Puedes ingresarla manualmente.",
        tone: "muted",
      });
    } finally {
      setLookingUpRuc(false);
    }
  }, []);

  useEffect(() => {
    if (!showModal || editingEmpresa) return;
    if (ruc.length === 11 && lastLookedUpRucRef.current !== ruc) {
      void lookupRucData(ruc);
    } else if (ruc.length < 11) {
      setRucLookupInfo(null);
      lastLookedUpRucRef.current = "";
    }
  }, [showModal, editingEmpresa, ruc, lookupRucData]);

  async function handleSave(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    setFormError(null);
    setSaving(true);

    try {
      if (editingEmpresa) {
        const payload: UpdateEmpresaPayload = {
          razonSocial,
          correoNotificacion: correo || undefined,
          usuarioSol: usuarioSol || undefined,
          claveSol: claveSol || undefined,
          sireClientId: sireClientId || undefined,
          sireClientSecret: sireClientSecret || undefined,
          cpeClientId: cpeClientId || undefined,
          cpeClientSecret: cpeClientSecret || undefined,
          activa: editingEmpresa.activa,
          esFavorita: editingEmpresa.esFavorita,
        };
        await apiRequest<Empresa>(`/api/v1/empresas/${editingEmpresa.id}`, {
          method: "PUT",
          body: JSON.stringify(payload),
        });
        notify("Datos de la empresa actualizados de forma cifrada.");
      } else {
        const payload: CreateEmpresaPayload = {
          ruc,
          razonSocial,
          correoNotificacion: correo || undefined,
          usuarioSol,
          claveSol,
          sireClientId: sireClientId || undefined,
          sireClientSecret: sireClientSecret || undefined,
          cpeClientId: cpeClientId || undefined,
          cpeClientSecret: cpeClientSecret || undefined,
        };
        await apiRequest<Empresa>("/api/v1/empresas", {
          method: "POST",
          body: JSON.stringify(payload),
        });
        notify("Empresa guardada de forma cifrada correctamente.");
      }

      setShowModal(false);
      await loadEmpresas(searchRef.current);
      await reloadEmpresas();
    } catch (err) {
      setFormError(err instanceof ApiError ? err.message : "No se pudo guardar la empresa.");
    } finally {
      setSaving(false);
    }
  }

  async function handleValidateSol(empresa: Empresa) {
    try {
      setLiveProgress((prev) => ({
        ...prev,
        [empresa.id]: {
          tenantId: "",
          empresaId: empresa.id,
          jobId: "pending",
          tipoOperacion: "validar_sol",
          estado: "en_progreso",
          porcentaje: 5,
          mensaje: "Iniciando verificación de acceso SOL...",
          timestampUtc: new Date().toISOString(),
        },
      }));
      await apiRequest<SunatJobEnqueuedResponse>(`/api/v1/empresas/${empresa.id}/validar-sol`, {
        method: "POST",
      });
    } catch (err) {
      notify(err instanceof ApiError ? err.message : "No se pudo iniciar la validación SOL.", "error");
    }
  }

  async function handleHarvestApiKeys(empresa: Empresa) {
    try {
      setLiveProgress((prev) => ({
        ...prev,
        [empresa.id]: {
          tenantId: "",
          empresaId: empresa.id,
          jobId: "pending",
          tipoOperacion: "obtener_credenciales_api",
          estado: "en_progreso",
          porcentaje: 5,
          mensaje: "Iniciando obtención automática de credenciales SIRE y CPE...",
          timestampUtc: new Date().toISOString(),
        },
      }));
      await apiRequest<SunatJobEnqueuedResponse>(
        `/api/v1/empresas/${empresa.id}/obtener-credenciales-api`,
        {
          method: "POST",
          body: JSON.stringify({ obtenerSire: true, obtenerValidacionCpe: true }),
        }
      );
    } catch (err) {
      notify(
        err instanceof ApiError ? err.message : "No se pudo iniciar la obtención de credenciales.",
        "error"
      );
    }
  }

  async function handleToggleActive(empresa: Empresa) {
    try {
      await apiRequest<Empresa>(`/api/v1/empresas/${empresa.id}`, {
        method: "PUT",
        body: JSON.stringify({
          razonSocial: empresa.razonSocial,
          correoNotificacion: empresa.correoNotificacion ?? undefined,
          activa: !empresa.activa,
          esFavorita: empresa.esFavorita,
        }),
      });
      notify(empresa.activa ? "Empresa desactivada." : "Empresa activada.");
      await loadEmpresas(searchRef.current);
      await reloadEmpresas();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "No se pudo actualizar el estado.");
    }
  }

  async function confirmDelete() {
    if (!pendingDelete) return;
    setDeleting(true);
    try {
      await apiRequest<null>(`/api/v1/empresas/${pendingDelete.id}`, { method: "DELETE" });
      setPendingDelete(null);
      notify("Empresa eliminada.");
      await loadEmpresas(searchRef.current);
      await reloadEmpresas();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "No se pudo eliminar la empresa.");
    } finally {
      setDeleting(false);
    }
  }

  return (
    <>
      <div className="space-y-6">
        <div className="flex flex-col justify-between gap-4 sm:flex-row sm:items-center">
          <div>
            <h1 className="text-2xl font-semibold tracking-tight text-gray-900">
              Gestión de Empresas
            </h1>
            <p className="mt-1 text-sm text-gray-500">
              Administra tus RUCs, valida tu acceso SOL y obtén automáticamente las credenciales de SIRE y CPE.
            </p>
          </div>
          <button
            type="button"
            onClick={openCreateModal}
            className="inline-flex min-h-[42px] items-center justify-center gap-2 rounded-xl bg-blue-600 px-4 py-2 text-sm font-semibold text-white transition hover:bg-blue-700"
          >
            <Plus className="h-4 w-4" />
            Nueva empresa
          </button>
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

        <div className="relative max-w-md">
          <Search className="pointer-events-none absolute top-1/2 left-3.5 h-4 w-4 -translate-y-1/2 text-gray-400" />
          <input
            type="text"
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder="Buscar por RUC o razón social..."
            className="min-h-[42px] w-full rounded-xl border border-gray-200 bg-white py-2 pr-4 pl-10 text-sm outline-none focus:border-blue-600"
          />
        </div>

        {loading ? (
          <div className="space-y-3">
            <Skeleton className="h-16 w-full" />
            <Skeleton className="h-16 w-full" />
            <Skeleton className="h-16 w-full" />
          </div>
        ) : error ? (
          <div className="rounded-2xl border border-red-200 bg-red-50 p-6">
            <p className="text-sm font-medium text-red-800">{error}</p>
            <button
              type="button"
              onClick={() => void loadEmpresas(search)}
              className="mt-3 min-h-[40px] rounded-xl bg-red-600 px-4 py-2 text-sm font-medium text-white hover:bg-red-700"
            >
              Reintentar
            </button>
          </div>
        ) : empresas.length === 0 ? (
          <div className="rounded-2xl border border-gray-200/80 bg-white p-10 text-center">
            <Building2 className="mx-auto h-10 w-10 text-gray-300" />
            <h2 className="mt-4 text-base font-semibold text-gray-900">
              No hay empresas registradas
            </h2>
            <p className="mt-1 text-sm text-gray-500">
              Registra una empresa para habilitar las consultas de SIRE, comprobantes, buzón y SPOT.
            </p>
            <button
              type="button"
              onClick={openCreateModal}
              className="mt-5 inline-flex min-h-[42px] items-center gap-2 rounded-xl bg-blue-600 px-5 py-2.5 text-sm font-semibold text-white hover:bg-blue-700"
            >
              <Plus className="h-4 w-4" />
              Registrar primera empresa
            </button>
          </div>
        ) : (
          <div className="overflow-x-auto rounded-2xl border border-gray-200/80 bg-white">
            <table className="w-full text-left text-sm">
              <thead>
                <tr className="border-b border-gray-100 text-xs font-medium text-gray-500">
                  <th className="px-6 py-3.5">Razón social</th>
                  <th className="px-6 py-3.5">RUC</th>
                  <th className="px-6 py-3.5">Acceso SUNAT y Servicios</th>
                  <th className="px-6 py-3.5">Estado</th>
                  <th className="px-6 py-3.5 text-right">Acciones</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-gray-100">
                {empresas.map((emp) => {
                  const prog = liveProgress[emp.id];
                  const isBusy = prog?.estado === "en_progreso";

                  return (
                    <tr key={emp.id} className="hover:bg-gray-50/70">
                      <td className="px-6 py-4">
                        <div className="font-medium text-gray-900">{emp.razonSocial}</div>
                        {emp.correoNotificacion && (
                          <div className="text-xs text-gray-500">{emp.correoNotificacion}</div>
                        )}
                        {prog && (
                          <div className="mt-2 max-w-xs">
                            <div className="flex items-center justify-between text-[11px] font-medium">
                              <span
                                className={
                                  prog.estado === "error"
                                    ? "text-red-600"
                                    : prog.estado === "completado"
                                      ? "text-emerald-700"
                                      : "text-blue-700"
                                }
                              >
                                {prog.mensaje}
                              </span>
                              <span className="ml-2 text-gray-500 tabular-nums">{prog.porcentaje}%</span>
                            </div>
                            <div className="mt-1 h-1.5 w-full overflow-hidden rounded-full bg-gray-100">
                              <div
                                className={
                                  prog.estado === "error"
                                    ? "h-full bg-red-500 transition-all"
                                    : prog.estado === "completado"
                                      ? "h-full bg-emerald-500 transition-all"
                                      : "h-full bg-blue-600 transition-all"
                                }
                                style={{ width: `${prog.porcentaje}%` }}
                              />
                            </div>
                          </div>
                        )}
                      </td>
                      <td className="px-6 py-4 font-medium text-gray-700 tabular-nums">{emp.ruc}</td>
                      <td className="px-6 py-4">
                        <div className="flex flex-wrap gap-1.5">
                          {emp.credencialesValidas ? (
                            <span className="inline-flex items-center gap-1 rounded-full bg-emerald-50 px-2.5 py-0.5 text-xs font-medium text-emerald-700">
                              <CheckCircle2 className="h-3 w-3" /> SOL verificada
                              {emp.tipoUsuarioSol !== "Desconocido" ? ` · ${emp.tipoUsuarioSol}` : ""}
                            </span>
                          ) : (
                            <span className="inline-flex items-center gap-1 rounded-full bg-gray-100 px-2.5 py-0.5 text-xs font-medium text-gray-700">
                              <Lock className="h-3 w-3" /> SOL cifrada
                            </span>
                          )}
                          <span
                            className={
                              emp.sireConfigurado
                                ? "rounded-full bg-blue-50 px-2.5 py-0.5 text-xs font-medium text-blue-700"
                                : "rounded-full bg-gray-100 px-2.5 py-0.5 text-xs font-medium text-gray-500"
                            }
                          >
                            SIRE {emp.sireConfigurado ? "Listo" : "Pendiente"}
                          </span>
                          <span
                            className={
                              emp.cpeConfigurado
                                ? "rounded-full bg-blue-50 px-2.5 py-0.5 text-xs font-medium text-blue-700"
                                : "rounded-full bg-gray-100 px-2.5 py-0.5 text-xs font-medium text-gray-500"
                            }
                          >
                            CPE {emp.cpeConfigurado ? "Listo" : "Pendiente"}
                          </span>
                        </div>
                      </td>
                      <td className="px-6 py-4">
                        <div className="w-32">
                          <ToggleSwitch
                            checked={emp.activa}
                            onChange={() => void handleToggleActive(emp)}
                            label={emp.activa ? "Activa" : "Inactiva"}
                          />
                        </div>
                      </td>
                      <td className="px-6 py-4">
                        <div className="flex items-center justify-end gap-1.5">
                          <button
                            type="button"
                            disabled={isBusy}
                            onClick={() => void handleValidateSol(emp)}
                            className="inline-flex min-h-[40px] items-center gap-1.5 rounded-xl border border-gray-200 bg-white px-3 py-1.5 text-xs font-medium text-gray-700 transition hover:bg-gray-50 disabled:opacity-50"
                          >
                            {isBusy && prog?.tipoOperacion === "validar_sol" ? (
                              <RefreshCw className="h-3.5 w-3.5 animate-spin text-blue-600" />
                            ) : (
                              <ShieldCheck className="h-3.5 w-3.5 text-blue-600" />
                            )}
                            Validar SOL
                          </button>

                          <button
                            type="button"
                            disabled={isBusy}
                            onClick={() => void handleHarvestApiKeys(emp)}
                            className="inline-flex min-h-[40px] items-center gap-1.5 rounded-xl border border-gray-200 bg-white px-3 py-1.5 text-xs font-medium text-gray-700 transition hover:bg-gray-50 disabled:opacity-50"
                          >
                            {isBusy && prog?.tipoOperacion === "obtener_credenciales_api" ? (
                              <RefreshCw className="h-3.5 w-3.5 animate-spin text-blue-600" />
                            ) : (
                              <KeyRound className="h-3.5 w-3.5 text-indigo-600" />
                            )}
                            Obtener SIRE/CPE
                          </button>

                          <button
                            type="button"
                            aria-label={`Editar ${emp.razonSocial}`}
                            onClick={() => openEditModal(emp)}
                            className="inline-flex min-h-[40px] min-w-[40px] items-center justify-center rounded-xl text-gray-400 transition hover:bg-gray-100 hover:text-gray-700"
                          >
                            <Pencil className="h-4 w-4" />
                          </button>

                          <button
                            type="button"
                            aria-label={`Eliminar ${emp.razonSocial}`}
                            onClick={() => setPendingDelete(emp)}
                            className="inline-flex min-h-[40px] min-w-[40px] items-center justify-center rounded-xl text-gray-400 transition hover:bg-red-50 hover:text-red-600"
                          >
                            <Trash2 className="h-4 w-4" />
                          </button>
                        </div>
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </div>

      {showModal && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 p-4 backdrop-blur-xs">
          <div className="max-h-[90vh] w-full max-w-xl overflow-y-auto rounded-2xl bg-white p-6 shadow-xl">
            <div className="mb-5 flex items-center justify-between">
              <div>
                <h2 className="text-lg font-semibold text-gray-900">
                  {editingEmpresa ? "Editar empresa" : "Nueva empresa"}
                </h2>
                <p className="text-xs text-gray-500">
                  {editingEmpresa
                    ? "Deja en blanco los campos de contraseña o credenciales que no desees modificar."
                    : "Tus credenciales se cifran antes de almacenarse. Recomendamos usar usuarios secundarios SOL."}
                </p>
              </div>
              <button
                type="button"
                aria-label="Cerrar"
                onClick={() => setShowModal(false)}
                className="flex min-h-[40px] min-w-[40px] items-center justify-center rounded-xl text-gray-400 hover:bg-gray-100 hover:text-gray-700"
              >
                <X className="h-5 w-5" />
              </button>
            </div>

            {formError && (
              <div className="mb-4 rounded-xl bg-red-50 px-4 py-3 text-sm text-red-700">
                {formError}
              </div>
            )}

            <form onSubmit={(e) => void handleSave(e)} className="space-y-4">
              <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                <div>
                  <label htmlFor="ruc" className="mb-1 block text-xs font-medium text-gray-700">
                    RUC (11 dígitos)
                  </label>
                  <div className="flex items-center gap-2">
                    <input
                      id="ruc"
                      required
                      disabled={Boolean(editingEmpresa)}
                      maxLength={11}
                      value={ruc}
                      onChange={(e) => setRuc(e.target.value.replace(/\D/g, ""))}
                      placeholder="20607652105"
                      className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3.5 text-sm tabular-nums outline-none focus:border-blue-600 disabled:bg-gray-50 disabled:text-gray-500"
                    />
                    {!editingEmpresa && (
                      <button
                        type="button"
                        disabled={ruc.length !== 11 || lookingUpRuc}
                        onClick={() => void lookupRucData(ruc)}
                        title="Buscar razón social por RUC"
                        aria-label="Buscar razón social por RUC"
                        className="inline-flex min-h-[42px] min-w-[42px] shrink-0 items-center justify-center rounded-xl border border-gray-200 bg-white text-gray-600 transition hover:bg-gray-50 hover:text-gray-900 disabled:opacity-40"
                      >
                        {lookingUpRuc ? (
                          <RefreshCw className="h-4 w-4 animate-spin text-blue-600" />
                        ) : (
                          <Search className="h-4 w-4" />
                        )}
                      </button>
                    )}
                  </div>
                </div>
                <div>
                  <label htmlFor="correo" className="mb-1 block text-xs font-medium text-gray-700">
                    Correo de alertas (opcional)
                  </label>
                  <input
                    id="correo"
                    type="email"
                    value={correo}
                    onChange={(e) => setCorreo(e.target.value)}
                    placeholder="alertas@empresa.pe"
                    className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3.5 text-sm outline-none focus:border-blue-600"
                  />
                </div>
              </div>

              <div>
                <div className="mb-1 flex items-center justify-between gap-2">
                  <label htmlFor="razonSocial" className="text-xs font-medium text-gray-700">
                    Razón social
                  </label>
                  {lookingUpRuc && (
                    <span className="text-[11px] font-medium text-blue-600">
                      Consultando razón social...
                    </span>
                  )}
                </div>
                <input
                  id="razonSocial"
                  required
                  value={razonSocial}
                  onChange={(e) => setRazonSocial(e.target.value)}
                  placeholder="MI EMPRESA S.A.C."
                  className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3.5 text-sm outline-none focus:border-blue-600"
                />
                {rucLookupInfo && (
                  <p
                    className={
                      rucLookupInfo.tone === "ok"
                        ? "mt-1 text-xs font-medium text-emerald-700"
                        : "mt-1 text-xs text-gray-500"
                    }
                  >
                    {rucLookupInfo.text}
                  </p>
                )}
              </div>

              <div className="grid grid-cols-1 gap-4 border-t border-gray-100 pt-4 sm:grid-cols-2">
                <div>
                  <label htmlFor="usuarioSol" className="mb-1 block text-xs font-medium text-gray-700">
                    Usuario SOL {editingEmpresa ? "(opcional)" : ""}
                  </label>
                  <input
                    id="usuarioSol"
                    required={!editingEmpresa}
                    value={usuarioSol}
                    onChange={(e) => setUsuarioSol(e.target.value)}
                    placeholder={editingEmpresa ? "Sin cambios" : ""}
                    className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3.5 text-sm outline-none focus:border-blue-600"
                  />
                </div>
                <div>
                  <label htmlFor="claveSol" className="mb-1 block text-xs font-medium text-gray-700">
                    Clave SOL {editingEmpresa ? "(opcional)" : ""}
                  </label>
                  <input
                    id="claveSol"
                    type="password"
                    required={!editingEmpresa}
                    value={claveSol}
                    onChange={(e) => setClaveSol(e.target.value)}
                    placeholder={editingEmpresa ? "••••••••" : ""}
                    className="min-h-[42px] w-full rounded-xl border border-gray-200 px-3.5 text-sm outline-none focus:border-blue-600"
                  />
                </div>
              </div>

              <div className="border-t border-gray-100 pt-4">
                <p className="mb-3 text-xs font-medium text-gray-500">
                  Credenciales de servicios SUNAT (opcional — también puedes obtenerlas automáticamente)
                </p>
                <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                  <input
                    placeholder="SIRE Client ID"
                    value={sireClientId}
                    onChange={(e) => setSireClientId(e.target.value)}
                    className="min-h-[40px] w-full rounded-xl border border-gray-200 px-3 text-xs outline-none focus:border-blue-600"
                  />
                  <input
                    type="password"
                    placeholder="SIRE Client Secret"
                    value={sireClientSecret}
                    onChange={(e) => setSireClientSecret(e.target.value)}
                    className="min-h-[40px] w-full rounded-xl border border-gray-200 px-3 text-xs outline-none focus:border-blue-600"
                  />
                  <input
                    placeholder="Validación CPE Client ID"
                    value={cpeClientId}
                    onChange={(e) => setCpeClientId(e.target.value)}
                    className="min-h-[40px] w-full rounded-xl border border-gray-200 px-3 text-xs outline-none focus:border-blue-600"
                  />
                  <input
                    type="password"
                    placeholder="Validación CPE Client Secret"
                    value={cpeClientSecret}
                    onChange={(e) => setCpeClientSecret(e.target.value)}
                    className="min-h-[40px] w-full rounded-xl border border-gray-200 px-3 text-xs outline-none focus:border-blue-600"
                  />
                </div>
              </div>

              <div className="flex justify-end gap-3 pt-2">
                <button
                  type="button"
                  onClick={() => setShowModal(false)}
                  className="min-h-[42px] rounded-xl border border-gray-200 px-4 py-2 text-sm font-medium text-gray-700 hover:bg-gray-50"
                >
                  Cancelar
                </button>
                <button
                  type="submit"
                  disabled={saving}
                  className="min-h-[42px] rounded-xl bg-blue-600 px-5 py-2 text-sm font-semibold text-white hover:bg-blue-700 disabled:opacity-60"
                >
                  {saving ? "Guardando..." : editingEmpresa ? "Guardar cambios" : "Guardar empresa"}
                </button>
              </div>
            </form>
          </div>
        </div>
      )}

      {pendingDelete && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 p-4 backdrop-blur-xs">
          <div className="w-full max-w-md rounded-2xl bg-white p-6 shadow-xl">
            <h2 className="text-base font-semibold text-gray-900">Eliminar empresa</h2>
            <p className="mt-2 text-sm text-gray-600">
              ¿Deseas eliminar <span className="font-medium text-gray-900">{pendingDelete.razonSocial}</span> (RUC{" "}
              <span className="tabular-nums">{pendingDelete.ruc}</span>)? También se eliminarán sus propuestas y listas guardadas.
            </p>
            <div className="mt-6 flex justify-end gap-3">
              <button
                type="button"
                disabled={deleting}
                onClick={() => setPendingDelete(null)}
                className="min-h-[40px] rounded-xl border border-gray-200 px-4 py-2 text-sm font-medium text-gray-700 hover:bg-gray-50"
              >
                Cancelar
              </button>
              <button
                type="button"
                disabled={deleting}
                onClick={() => void confirmDelete()}
                className="min-h-[40px] rounded-xl bg-red-600 px-4 py-2 text-sm font-semibold text-white hover:bg-red-700 disabled:opacity-60"
              >
                {deleting ? "Eliminando..." : "Eliminar"}
              </button>
            </div>
          </div>
        </div>
      )}
    </>
  );
}

export default function EmpresasPage() {
  return (
    <AppShell>
      <EmpresasContent />
    </AppShell>
  );
}
