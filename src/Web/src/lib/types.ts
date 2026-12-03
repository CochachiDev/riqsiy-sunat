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

export interface SirePropuesta {
  id: string;
  empresaId: string;
  rucEmpresa: string;
  razonSocialEmpresa: string;
  tipoRegistro: "RceCompras" | "RvieVentas" | string;
  periodo: string;
  numTicketSunat: string | null;
  totalRegistros: number;
  totalBaseImponible: number;
  totalIgv: number;
  montoTotal: number;
  estado: "Pendiente" | "Procesando" | "Completado" | "Fallido" | string;
  mensajeError: string | null;
  consultadoUtc: string | null;
  createdAt: string;
}

export interface SireComprobante {
  id: string;
  propuestaId: string;
  carSunat: string | null;
  rucEmisor: string;
  razonSocialEmisor: string;
  tipoCpe: string;
  serie: string;
  numero: string;
  fechaEmision: string | null;
  moneda: string;
  tipoCambio: number | null;
  baseImponible: number;
  igv: number;
  importeTotal: number;
  estadoValidacionSunat: string | null;
  estadoContribuyente: string | null;
  condicionDomicilio: string | null;
  validadoUtc: string | null;
}

export interface SireComprobantesPage {
  propuesta: SirePropuesta;
  totalFiltrados: number;
  sumaBaseFiltrada: number;
  sumaIgvFiltrado: number;
  sumaTotalFiltrado: number;
  items: SireComprobante[];
}

export interface ComprobanteListaItem {
  rucEmisor: string;
  razonSocialEmisor?: string | null;
  tipoCpe: string;
  serie: string;
  numero: string;
  fechaEmision: string;
  importeTotal: number;
  moneda?: string | null;
}

export interface ListaComprobantes {
  id: string;
  empresaId: string;
  nombre: string;
  origen: string;
  periodo: string | null;
  totalItems: number;
  createdAt: string;
  items?: ComprobanteListaItem[] | null;
}

export interface ConsultarSireResponse {
  job: SunatJobEnqueuedResponse;
  propuesta: SirePropuesta;
}

export interface ValidarCpeItemInput {
  rucEmisor: string;
  tipoCpe: string;
  serie: string;
  numero: string;
  fechaEmision: string;
  monto: number | null;
  razonSocialEmisor?: string | null;
  sireComprobanteId?: string | null;
}

export interface ValidacionCpeResultadoItem {
  rucEmisor: string;
  razonSocialEmisor: string | null;
  tipoCpe: string;
  serie: string;
  numero: string;
  fechaEmision: string;
  monto: number | null;
  exitoConsulta: boolean;
  estadoCpCodigo: string;
  estadoCpDescripcion: string;
  estadoRucCodigo: string | null;
  estadoRucDescripcion: string | null;
  condicionDomicilioCodigo: string | null;
  condicionDomicilioDescripcion: string | null;
  observaciones: string | null;
  sireComprobanteId: string | null;
}

export interface ValidacionLote {
  id: string;
  empresaId: string;
  rucEmpresa: string;
  razonSocialEmpresa: string;
  nombre: string;
  origen: string;
  origenId: string | null;
  totalItems: number;
  procesados: number;
  validos: number;
  noValidos: number;
  conError: number;
  estado: "Pendiente" | "Procesando" | "Completado" | "Fallido" | string;
  mensajeError: string | null;
  completadoUtc: string | null;
  createdAt: string;
}

export interface ValidacionLoteDetail {
  lote: ValidacionLote;
  resultados: ValidacionCpeResultadoItem[];
}

export interface ValidarCpeResponse {
  job: SunatJobEnqueuedResponse;
  lote: ValidacionLote;
}
