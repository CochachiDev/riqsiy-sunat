export interface UserProfile {
  id: string;
  tenantId: string;
  tenantNombre: string;
  tenantPlan: string;
  tenantEstado: string;
  creditosDisponibles: number;
  nombres: string;
  apellidos: string;
  email: string;
  isPlatformAdmin: boolean;
  roles: string[];
  permisos: string[];
}

export interface AuthResponse {
  accessToken: string;
  refreshToken: string;
  accessTokenExpiresAtUtc: string;
  usuario: UserProfile;
}

export interface Empresa {
  id: string;
  ruc: string;
  razonSocial: string;
  correoNotificacion: string | null;
  tipoUsuarioSol: string;
  credencialesValidas: boolean;
  sireConfigurado: boolean;
  cpeConfigurado: boolean;
  activa: boolean;
  esFavorita: boolean;
  ultimaValidacionUtc: string | null;
  createdAt: string;
}

export interface CreateEmpresaPayload {
  ruc: string;
  razonSocial: string;
  correoNotificacion?: string;
  usuarioSol: string;
  claveSol: string;
  sireClientId?: string;
  sireClientSecret?: string;
  cpeClientId?: string;
  cpeClientSecret?: string;
}

export interface UpdateEmpresaPayload {
  razonSocial: string;
  correoNotificacion?: string;
  usuarioSol?: string;
  claveSol?: string;
  sireClientId?: string;
  sireClientSecret?: string;
  cpeClientId?: string;
  cpeClientSecret?: string;
  activa: boolean;
  esFavorita: boolean;
}

export interface CreditoMovimiento {
  id: string;
  cantidad: number;
  saldoResultante: number;
  modulo: string;
  descripcion: string;
  createdAt: string;
}

export interface DashboardSummary {
  tenantNombre: string;
  planCodigo: string;
  estadoTenant: string;
  creditosDisponibles: number;
  empresasActivas: number;
  empresasTotal: number;
  empresasConSire: number;
  empresasConCpe: number;
  ultimosMovimientos: CreditoMovimiento[];
}

export interface SunatJobEnqueuedResponse {
  jobId: string;
  empresaId: string;
  tipoOperacion: string;
  mensaje: string;
}

export interface SunatJobProgressEvent {
  tenantId: string;
  empresaId: string;
  jobId: string;
  tipoOperacion: string;
  estado: "en_progreso" | "completado" | "error";
  porcentaje: number;
  mensaje: string;
  timestampUtc: string;
}

export interface SunatSessionStatus {
  empresaId: string;
  ruc: string;
  sesionActiva: boolean;
  expiraEnUtc: string | null;
  minutosRestantes: number;
}
