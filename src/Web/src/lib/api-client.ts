import type { AuthResponse } from "./types";

const API_BASE = process.env.NEXT_PUBLIC_API_URL ?? "http://localhost:5100";
const ACCESS_TOKEN_KEY = "riqsiy_sunat_at";

export class ApiError extends Error {
  status: number;
  constructor(message: string, status: number) {
    super(message);
    this.status = status;
  }
}

export function getAccessToken(): string | null {
  if (typeof window === "undefined") return null;
  return window.sessionStorage.getItem(ACCESS_TOKEN_KEY);
}

export function setAccessToken(token: string | null): void {
  if (typeof window === "undefined") return;
  if (token) {
    window.sessionStorage.setItem(ACCESS_TOKEN_KEY, token);
  } else {
    window.sessionStorage.removeItem(ACCESS_TOKEN_KEY);
  }
}

async function parseJsonSafe<T>(res: Response): Promise<T | null> {
  if (res.status === 204) return null;
  const text = await res.text();
  if (!text.trim()) return null;
  return JSON.parse(text) as T;
}

let refreshPromise: Promise<string | null> | null = null;

async function tryRefreshAccessToken(): Promise<string | null> {
  if (!refreshPromise) {
    refreshPromise = (async () => {
      try {
        const res = await fetch(`${API_BASE}/api/v1/auth/refresh`, {
          method: "POST",
          credentials: "include",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify({ refreshToken: "" }),
        });
        if (!res.ok) {
          setAccessToken(null);
          return null;
        }
        const data = await parseJsonSafe<AuthResponse>(res);
        if (data?.accessToken) {
          setAccessToken(data.accessToken);
          return data.accessToken;
        }
        return null;
      } catch {
        setAccessToken(null);
        return null;
      } finally {
        refreshPromise = null;
      }
    })();
  }
  return refreshPromise;
}

export async function apiRequest<T>(
  path: string,
  init: RequestInit = {},
  allowRetry = true
): Promise<T | null> {
  const token = getAccessToken();
  const headers = new Headers(init.headers);
  const isFormData = typeof FormData !== "undefined" && init.body instanceof FormData;
  if (!headers.has("Content-Type") && init.body && !isFormData) {
    headers.set("Content-Type", "application/json");
  }
  if (token) {
    headers.set("Authorization", `Bearer ${token}`);
  }

  const res = await fetch(`${API_BASE}${path}`, {
    ...init,
    headers,
    credentials: "include",
  });

  if (res.status === 401 && allowRetry && !path.includes("/auth/login") && !path.includes("/auth/register")) {
    const refreshed = await tryRefreshAccessToken();
    if (refreshed) {
      return apiRequest<T>(path, init, false);
    }
  }

  if (!res.ok) {
    const errPayload = await parseJsonSafe<{ error?: string }>(res).catch(() => null);
    const friendly =
      errPayload?.error ??
      (res.status === 401
        ? "Tu sesión ha expirado. Vuelve a iniciar sesión."
        : res.status === 403
          ? "No tienes permisos para realizar esta acción."
          : "No pudimos completar la operación. Inténtalo nuevamente.");
    throw new ApiError(friendly, res.status);
  }

  return parseJsonSafe<T>(res);
}

export async function apiDownloadFile(
  path: string,
  fallbackFileName: string,
  allowRetry = true
): Promise<void> {
  const token = getAccessToken();
  const headers = new Headers();
  if (token) {
    headers.set("Authorization", `Bearer ${token}`);
  }

  const res = await fetch(`${API_BASE}${path}`, {
    method: "GET",
    headers,
    credentials: "include",
  });

  if (res.status === 401 && allowRetry) {
    const refreshed = await tryRefreshAccessToken();
    if (refreshed) {
      return apiDownloadFile(path, fallbackFileName, false);
    }
  }

  if (!res.ok) {
    const errPayload = await parseJsonSafe<{ error?: string }>(res).catch(() => null);
    throw new ApiError(
      errPayload?.error ?? "No pudimos descargar el archivo solicitado.",
      res.status
    );
  }

  const blob = await res.blob();
  const disposition = res.headers.get("content-disposition") ?? "";
  const match = /filename\*?=(?:UTF-8''|")?([^";]+)/i.exec(disposition);
  const fileName = match?.[1] ? decodeURIComponent(match[1].replace(/"/g, "")) : fallbackFileName;

  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url;
  a.download = fileName;
  document.body.appendChild(a);
  a.click();
  a.remove();
  URL.revokeObjectURL(url);
}

export async function apiFetchBlob(
  path: string,
  init: RequestInit = {},
  allowRetry = true
): Promise<{ blob: Blob; fileName: string | null }> {
  const token = getAccessToken();
  const headers = new Headers(init.headers);
  if (token) {
    headers.set("Authorization", `Bearer ${token}`);
  }

  const res = await fetch(`${API_BASE}${path}`, {
    ...init,
    headers,
    credentials: "include",
  });

  if (res.status === 401 && allowRetry) {
    const refreshed = await tryRefreshAccessToken();
    if (refreshed) {
      return apiFetchBlob(path, init, false);
    }
  }

  if (!res.ok) {
    const errPayload = await parseJsonSafe<{ error?: string }>(res).catch(() => null);
    throw new ApiError(
      errPayload?.error ?? "No pudimos generar o descargar el archivo solicitado.",
      res.status
    );
  }

  const disposition = res.headers.get("content-disposition") ?? "";
  const match = /filename\*?=(?:UTF-8''|")?([^";]+)/i.exec(disposition);
  const fileName = match?.[1] ? decodeURIComponent(match[1].replace(/"/g, "")) : null;
  const blob = await res.blob();
  return { blob, fileName };
}
