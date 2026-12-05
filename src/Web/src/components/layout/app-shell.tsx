"use client";

import Image from "next/image";
import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { createContext, useCallback, useContext, useEffect, useMemo, useState } from "react";
import {
  AlertTriangle,
  Building2,
  CalendarClock,
  Coins,
  CreditCard,
  FileCheck2,
  FileSpreadsheet,
  FileText,
  Inbox,
  Landmark,
  LayoutDashboard,
  LogOut,
  Menu,
  ShieldCheck,
  Sparkles,
  X,
} from "lucide-react";
import { apiRequest, setAccessToken } from "@/lib/api-client";
import type { Empresa, UserProfile } from "@/lib/types";
import { CustomSelect } from "@/components/ui/custom-select";
import { cn } from "@/lib/utils";

const ACTIVE_EMPRESA_STORAGE_KEY = "riqsiy_sunat_active_empresa";

interface WorkspaceContextValue {
  profile: UserProfile | null;
  empresas: Empresa[];
  activeEmpresaId: string;
  activeEmpresa: Empresa | null;
  loadingWorkspace: boolean;
  setActiveEmpresaId: (id: string) => void;
  reloadEmpresas: () => Promise<void>;
  reloadProfile: () => Promise<void>;
}

const WorkspaceContext = createContext<WorkspaceContextValue>({
  profile: null,
  empresas: [],
  activeEmpresaId: "",
  activeEmpresa: null,
  loadingWorkspace: true,
  setActiveEmpresaId: () => {},
  reloadEmpresas: async () => {},
  reloadProfile: async () => {},
});

export function useWorkspace(): WorkspaceContextValue {
  return useContext(WorkspaceContext);
}

interface AppShellProps {
  children: React.ReactNode;
}

const NAV_ITEMS = [
  { href: "/dashboard", label: "Resumen", icon: LayoutDashboard, ready: true },
  { href: "/dashboard/empresas", label: "Empresas", icon: Building2, ready: true },
  { href: "/dashboard/sire", label: "Libros SIRE", icon: FileSpreadsheet, ready: true },
  { href: "/dashboard/comprobantes", label: "Comprobantes", icon: FileCheck2, ready: true },
  { href: "/dashboard/xml-pdf", label: "XML a PDF", icon: FileText, ready: true },
  { href: "/dashboard/buzon", label: "Buzón SOL", icon: Inbox, ready: true },
  { href: "/dashboard/spot", label: "SPOT SUNAT", icon: Landmark, ready: true },
  { href: "/dashboard/tareas", label: "Tareas programadas", icon: CalendarClock, ready: true },
  { href: "/dashboard/mi-plan", label: "Mi Plan", icon: CreditCard, ready: true },
];

export function AppShell({ children }: AppShellProps) {
  const pathname = usePathname();
  const router = useRouter();
  const [profile, setProfile] = useState<UserProfile | null>(null);
  const [empresas, setEmpresas] = useState<Empresa[]>([]);
  const [activeEmpresaId, setActiveEmpresaIdState] = useState<string>("");
  const [loadingWorkspace, setLoadingWorkspace] = useState(true);
  const [mobileNavOpen, setMobileNavOpen] = useState(false);

  // Cerrar el menú móvil automáticamente al navegar o presionar Escape
  useEffect(() => {
    setMobileNavOpen(false);
  }, [pathname]);

  useEffect(() => {
    if (!mobileNavOpen) return;
    function onKeyDown(e: KeyboardEvent) {
      if (e.key === "Escape") setMobileNavOpen(false);
    }
    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  }, [mobileNavOpen]);

  const setActiveEmpresaId = useCallback((id: string) => {
    setActiveEmpresaIdState(id);
    if (typeof window !== "undefined") {
      if (id) window.sessionStorage.setItem(ACTIVE_EMPRESA_STORAGE_KEY, id);
      else window.sessionStorage.removeItem(ACTIVE_EMPRESA_STORAGE_KEY);
    }
  }, []);

  const syncEmpresas = useCallback(async () => {
    const list = await apiRequest<Empresa[]>("/api/v1/empresas");
    const safeList = list ?? [];
    setEmpresas(safeList);

    const savedId =
      typeof window !== "undefined" ? window.sessionStorage.getItem(ACTIVE_EMPRESA_STORAGE_KEY) : null;

    setActiveEmpresaIdState((current) => {
      const candidate = current || savedId || "";
      if (candidate && safeList.some((e) => e.id === candidate)) {
        return candidate;
      }
      const first = safeList[0]?.id ?? "";
      if (typeof window !== "undefined" && first) {
        window.sessionStorage.setItem(ACTIVE_EMPRESA_STORAGE_KEY, first);
      }
      return first;
    });
  }, []);

  useEffect(() => {
    let active = true;
    async function loadSession() {
      setLoadingWorkspace(true);
      try {
        const me = await apiRequest<UserProfile>("/api/v1/auth/me");
        if (!active) return;
        if (!me) {
          router.replace("/login");
          return;
        }
        setProfile(me);
        await syncEmpresas();
      } catch {
        if (active) router.replace("/login");
      } finally {
        if (active) setLoadingWorkspace(false);
      }
    }
    void loadSession();
    return () => {
      active = false;
    };
  }, [router, syncEmpresas]);

  async function handleLogout() {
    try {
      await apiRequest<null>("/api/v1/auth/logout", { method: "POST" });
    } catch {
      // Cerrar sesión localmente incluso si el servidor ya revocó la sesión
    } finally {
      setAccessToken(null);
      if (typeof window !== "undefined") {
        window.sessionStorage.removeItem(ACTIVE_EMPRESA_STORAGE_KEY);
      }
      router.replace("/login");
    }
  }

  const activeEmpresa = useMemo(
    () => empresas.find((e) => e.id === activeEmpresaId) ?? null,
    [empresas, activeEmpresaId]
  );

  const reloadProfile = useCallback(async () => {
    try {
      const me = await apiRequest<UserProfile>("/api/v1/auth/me");
      if (me) setProfile(me);
    } catch {
      // ignore transient refresh failure
    }
  }, []);

  const ctxValue = useMemo<WorkspaceContextValue>(
    () => ({
      profile,
      empresas,
      activeEmpresaId,
      activeEmpresa,
      loadingWorkspace,
      setActiveEmpresaId,
      reloadEmpresas: syncEmpresas,
      reloadProfile,
    }),
    [profile, empresas, activeEmpresaId, activeEmpresa, loadingWorkspace, setActiveEmpresaId, syncEmpresas, reloadProfile]
  );

  const renderNavLinks = (onNavigate?: () => void) => (
    <nav className="flex-1 space-y-1 overflow-y-auto">
      {NAV_ITEMS.map((item) => {
        const Icon = item.icon;
        const isActive = pathname === item.href;
        if (!item.ready) {
          return (
            <div
              key={item.href}
              className="flex min-h-[42px] cursor-default items-center justify-between rounded-xl px-3 py-2 text-sm text-gray-400"
            >
              <span className="flex items-center gap-2.5">
                <Icon className="h-4 w-4" />
                {item.label}
              </span>
              <span className="rounded-full bg-gray-100 px-2 py-0.5 text-[11px] font-medium text-gray-500">
                Pronto
              </span>
            </div>
          );
        }
        return (
          <Link
            key={item.href}
            href={item.href}
            onClick={onNavigate}
            className={cn(
              "flex min-h-[42px] items-center gap-2.5 rounded-xl px-3 py-2 text-sm font-medium transition",
              isActive
                ? "bg-blue-50 text-blue-700"
                : "text-gray-600 hover:bg-gray-100/80 hover:text-gray-900"
            )}
          >
            <Icon className="h-4 w-4 shrink-0" />
            {item.label}
          </Link>
        );
      })}

      {profile?.isPlatformAdmin && (
        <div className="mt-4 border-t border-gray-100 pt-4">
          <div className="mb-1.5 px-3 text-[11px] font-semibold uppercase tracking-wider text-gray-400">
            Plataforma
          </div>
          <Link
            href="/superadmin"
            onClick={onNavigate}
            className={cn(
              "flex min-h-[42px] items-center gap-2.5 rounded-xl px-3 py-2 text-sm font-medium transition",
              pathname === "/superadmin"
                ? "bg-gray-900 text-white"
                : "text-gray-700 hover:bg-gray-100/80 hover:text-gray-900"
            )}
          >
            <ShieldCheck className="h-4 w-4 shrink-0" />
            Gobierno SaaS
          </Link>
        </div>
      )}
    </nav>
  );

  return (
    <WorkspaceContext.Provider value={ctxValue}>
      <div className="flex min-h-screen overflow-x-clip bg-[#FAFAFA]">
        {/* Sidebar Desktop */}
        <aside className="hidden w-64 shrink-0 flex-col border-r border-gray-200/80 bg-white px-4 py-5 md:flex">
          <div className="flex items-center gap-2.5 px-2 pb-6">
            <Image
              src="/riqsiy-logo.png"
              alt="RIQSIY SUNAT"
              width={36}
              height={36}
              priority
              className="h-9 w-9 shrink-0 object-contain"
            />
            <div>
              <div className="text-sm font-semibold tracking-tight text-gray-900">RIQSIY SUNAT</div>
              <div className="text-xs text-gray-500">Gestión Tributaria</div>
            </div>
          </div>

          {renderNavLinks()}

          <div className="border-t border-gray-100 pt-4">
            {profile && (
              <div className="mb-3 px-2">
                <div className="truncate text-sm font-medium text-gray-900">
                  {profile.nombres} {profile.apellidos}
                </div>
                <div className="truncate text-xs text-gray-500">{profile.tenantNombre}</div>
              </div>
            )}
            <button
              type="button"
              onClick={() => void handleLogout()}
              className="flex min-h-[42px] w-full items-center gap-2.5 rounded-xl px-3 py-2 text-sm font-medium text-gray-600 transition hover:bg-gray-100 hover:text-gray-900"
            >
              <LogOut className="h-4 w-4" />
              Cerrar sesión
            </button>
          </div>
        </aside>

        {/* Drawer Móvil (< md) */}
        {mobileNavOpen && (
          <div
            className="fixed inset-0 z-50 flex md:hidden"
            role="dialog"
            aria-modal="true"
            aria-label="Menú de navegación"
          >
            <div
              className="fixed inset-0 bg-black/40 backdrop-blur-xs"
              onClick={() => setMobileNavOpen(false)}
            />
            <aside className="relative z-10 flex h-full w-[82vw] max-w-[300px] flex-col bg-white px-4 py-5 shadow-2xl">
              <div className="flex items-center justify-between gap-2 px-1 pb-5">
                <div className="flex items-center gap-2.5">
                  <Image
                    src="/riqsiy-logo.png"
                    alt="RIQSIY SUNAT"
                    width={34}
                    height={34}
                    className="h-8 w-8 shrink-0 object-contain"
                  />
                  <div>
                    <div className="text-sm font-semibold tracking-tight text-gray-900">RIQSIY SUNAT</div>
                    <div className="text-xs text-gray-500">Gestión Tributaria</div>
                  </div>
                </div>
                <button
                  type="button"
                  onClick={() => setMobileNavOpen(false)}
                  aria-label="Cerrar menú"
                  className="inline-flex min-h-[42px] min-w-[42px] items-center justify-center rounded-xl text-gray-500 hover:bg-gray-100 hover:text-gray-900"
                >
                  <X className="h-5 w-5" />
                </button>
              </div>

              {profile && (
                <Link
                  href="/dashboard/mi-plan"
                  onClick={() => setMobileNavOpen(false)}
                  className="mb-4 flex min-h-[44px] items-center justify-between rounded-xl border border-gray-200/80 bg-gray-50 px-3.5 py-2 text-xs"
                >
                  <span className="inline-flex items-center gap-1.5 font-medium text-gray-600">
                    <Coins className="h-4 w-4 text-blue-600" />
                    Créditos disponibles
                  </span>
                  <span className="font-semibold text-gray-900 tabular-nums">
                    {profile.creditosDisponibles.toLocaleString("es-PE")}
                  </span>
                </Link>
              )}

              {renderNavLinks(() => setMobileNavOpen(false))}

              <div className="mt-3 border-t border-gray-100 pt-4">
                {profile && (
                  <div className="mb-3 px-2">
                    <div className="truncate text-sm font-medium text-gray-900">
                      {profile.nombres} {profile.apellidos}
                    </div>
                    <div className="truncate text-xs text-gray-500">{profile.tenantNombre}</div>
                  </div>
                )}
                <button
                  type="button"
                  onClick={() => {
                    setMobileNavOpen(false);
                    void handleLogout();
                  }}
                  className="flex min-h-[44px] w-full items-center gap-2.5 rounded-xl px-3 py-2 text-sm font-medium text-gray-600 transition hover:bg-gray-100 hover:text-gray-900"
                >
                  <LogOut className="h-4 w-4" />
                  Cerrar sesión
                </button>
              </div>
            </aside>
          </div>
        )}

        <div className="flex min-w-0 flex-1 flex-col">
          <header className="sticky top-0 z-30 flex min-h-[60px] items-center justify-between gap-2.5 border-b border-gray-200/80 bg-white/90 px-3.5 backdrop-blur sm:min-h-[64px] sm:gap-4 sm:px-6">
            <div className="flex min-w-0 items-center gap-2.5">
              <button
                type="button"
                onClick={() => setMobileNavOpen(true)}
                aria-label="Abrir menú de navegación"
                className="inline-flex min-h-[42px] min-w-[42px] shrink-0 items-center justify-center rounded-xl border border-gray-200/80 bg-white text-gray-700 transition hover:bg-gray-50 md:hidden"
              >
                <Menu className="h-5 w-5" />
              </button>
              <Link href="/dashboard" className="flex shrink-0 items-center gap-2 md:hidden">
                <Image
                  src="/riqsiy-logo.png"
                  alt="RIQSIY SUNAT"
                  width={28}
                  height={28}
                  className="h-7 w-7 object-contain"
                />
              </Link>
              <div className="hidden truncate text-sm font-medium text-gray-500 md:block">
                {profile ? profile.tenantNombre : "Cargando espacio de trabajo..."}
              </div>
            </div>

            <div className="flex min-w-0 flex-1 items-center justify-end gap-2.5 sm:flex-none sm:gap-4">
              {profile && (
                <Link
                  href="/dashboard/mi-plan"
                  className="hidden items-center gap-2 rounded-full bg-gray-100 px-3.5 py-1.5 text-xs font-medium text-gray-700 transition hover:bg-gray-200/80 sm:flex"
                >
                  <span>Créditos</span>
                  <span className="font-semibold text-gray-900 tabular-nums">
                    {profile.creditosDisponibles.toLocaleString("es-PE")}
                  </span>
                </Link>
              )}

              <div className="w-full max-w-[210px] sm:w-64 sm:max-w-none">
                <CustomSelect
                  ariaLabel="Empresa activa"
                  placeholder="Sin empresas"
                  value={activeEmpresaId}
                  onChange={setActiveEmpresaId}
                  options={empresas.map((e) => ({
                    value: e.id,
                    label: e.razonSocial,
                    sublabel: `RUC ${e.ruc}`,
                  }))}
                />
              </div>
            </div>
          </header>

          {profile && (() => {
            const endsAt = profile.subscriptionEndsAtUtc ? new Date(profile.subscriptionEndsAtUtc) : null;
            const nowMs = Date.now();
            const isExpired =
              profile.tenantEstado === "Expired" || (endsAt !== null && endsAt.getTime() <= nowMs);
            const daysLeft = endsAt ? Math.max(0, Math.ceil((endsAt.getTime() - nowMs) / 86_400_000)) : null;

            if (isExpired) {
              return (
                <div className="border-b border-red-200 bg-red-50/90 px-4 py-2.5 sm:px-6">
                  <div className="mx-auto flex max-w-6xl flex-wrap items-center justify-between gap-2.5 text-xs text-red-900">
                    <span className="flex items-center gap-2 font-medium">
                      <AlertTriangle className="h-4 w-4 shrink-0 text-red-600" />
                      Tu periodo de prueba o suscripción ha vencido. Activa un plan para seguir operando con SUNAT.
                    </span>
                    <Link
                      href="/dashboard/mi-plan"
                      className="inline-flex min-h-[36px] items-center rounded-lg bg-red-600 px-3.5 py-1.5 text-xs font-semibold text-white hover:bg-red-700"
                    >
                      Activar plan
                    </Link>
                  </div>
                </div>
              );
            }

            if (profile.tenantEstado === "Trial" && pathname !== "/dashboard/mi-plan") {
              return (
                <div className="border-b border-blue-100 bg-blue-50/70 px-4 py-2 sm:px-6">
                  <div className="mx-auto flex max-w-6xl flex-wrap items-center justify-between gap-2 text-xs text-blue-900">
                    <span className="flex items-center gap-2">
                      <Sparkles className="h-3.5 w-3.5 shrink-0 text-blue-600" />
                      <span>
                        <strong>Prueba gratuita</strong>
                        {daysLeft !== null && (
                          <> · <span className="tabular-nums">{daysLeft}</span> {daysLeft === 1 ? "día" : "días"}</>
                        )}
                        {" · "}
                        <span className="tabular-nums">{empresas.length}/{profile.maxEmpresas ?? 3}</span> empresas
                        {" · "}
                        <span className="tabular-nums">{profile.creditosDisponibles.toLocaleString("es-PE")}</span> créditos
                      </span>
                    </span>
                    <Link
                      href="/dashboard/mi-plan"
                      className="font-semibold text-blue-700 hover:text-blue-800 hover:underline"
                    >
                      Ver planes →
                    </Link>
                  </div>
                </div>
              );
            }

            return null;
          })()}

          <main className="mx-auto w-full max-w-6xl flex-1 px-4 py-5 sm:px-6 sm:py-8">{children}</main>
        </div>
      </div>
    </WorkspaceContext.Provider>
  );
}
