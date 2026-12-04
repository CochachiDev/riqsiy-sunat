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
  subscriptionEndsAtUtc?: string | null;
  maxEmpresas?: number;
  maxTareasProgramadas?: number;
  maxComprobantesPorLote?: number;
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

export interface RucLookupResult {
  ruc: string;
  razonSocial: string;
  estado: string | null;
  condicion: string | null;
  tipoContribuyente: string | null;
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

export interface DescargaCpeItemStatus {
  cpeKey: string;
  rucEmisor: string;
  razonSocialEmisor: string | null;
  tipoCpe: string;
  serie: string;
  numero: string;
  rol: string;
  exito: boolean;
  desdeCache: boolean;
  tieneXml: boolean;
  tieneCdr: boolean;
  tienePdf: boolean;
  mensajeError: string | null;
  cpeArchivoId: string | null;
}

export interface ProcesoJob {
  id: string;
  empresaId: string;
  rucEmpresa: string;
  razonSocialEmpresa: string;
  tipoJob: string;
  nombre: string;
  origen: string;
  origenId: string | null;
  estado: "Pendiente" | "Procesando" | "Completado" | "Fallido" | string;
  totalItems: number;
  procesados: number;
  exitosos: number;
  fallidos: number;
  desdeCache: number;
  tieneZipDisponible: boolean;
  creditosConsumidos: number;
  mensajeError: string | null;
  completadoUtc: string | null;
  createdAt: string;
}

export interface ProcesoJobDetail {
  job: ProcesoJob;
  items: DescargaCpeItemStatus[];
}

export interface SolicitarDescargaResponse {
  enqueued: SunatJobEnqueuedResponse;
  job: ProcesoJob;
}

export interface UblLineItem {
  codigo: string | null;
  unidad: string;
  cantidad: number;
  descripcion: string;
  valorUnitario: number;
  precioUnitario: number;
  totalLinea: number;
}

export interface UblParsedDocument {
  tipoCodigo: string;
  tipoNombre: string;
  serieNumero: string;
  fechaEmision: string;
  horaEmision: string | null;
  moneda: string;
  emisorRuc: string;
  emisorRazonSocial: string;
  emisorNombreComercial: string | null;
  emisorDireccion: string | null;
  receptorDoc: string;
  receptorRazonSocial: string;
  formaPago: string | null;
  opGravadas: number;
  opExoneradas: number;
  opInafectas: number;
  igv: number;
  importeTotal: number;
  leyendaMonto: string | null;
  digestValue: string | null;
  items: UblLineItem[];
}

export interface BuzonAdjunto {
  index: number;
  codigoArchivo: string;
  nombreArchivo: string;
  descargado: boolean;
}

export interface BuzonMensaje {
  id: string;
  empresaId: string;
  empresaRuc: string;
  empresaRazonSocial: string;
  sunatMsgId: string;
  codigoDocumento: string | null;
  asunto: string;
  remitente: string;
  categoria: string;
  urgente: boolean;
  leido: boolean;
  tieneAdjuntos: boolean;
  fechaNotificacionUtc: string;
  resumenContenido: string | null;
  adjuntos: BuzonAdjunto[];
  sincronizadoUtc: string;
}

export interface BuzonResumen {
  totalMensajes: number;
  noLeidos: number;
  urgentes: number;
  conAdjuntos: number;
  citacionesYResoluciones: number;
  ultimaSincronizacionUtc: string | null;
}

export interface SincronizarBuzonResponse {
  jobId: string;
  totalEmpresas: number;
  mensaje: string;
}

export interface TareaProgramada {
  id: string;
  empresaId: string;
  empresaRuc: string;
  empresaRazonSocial: string;
  nombre: string;
  tipoTarea: "BuzonSol" | "SirePropuesta" | string;
  cronExpression: string;
  zonaHoraria: string;
  canalNotificacion: "Ninguno" | "Email" | "WhatsApp" | string;
  destinoNotificacion: string | null;
  activa: boolean;
  tipoRegistroSire: string | null;
  soloUrgentes: boolean;
  ultimaEjecucionUtc: string | null;
  ultimoEstado: string | null;
  ultimoResumen: string | null;
  totalEjecuciones: number;
  createdAt: string;
}

export interface EjecutarTareaAhoraResponse {
  tareaId: string;
  jobId: string;
  mensaje: string;
}

export interface SpotRegistro {
  claveUnica: string;
  tipoSpot: string;
  numeroConstancia: string;
  fechaOperacion: string;
  rucContraparte: string;
  razonSocialContraparte: string;
  tipoComprobante: string | null;
  serieNumero: string | null;
  codigoBienServicio: string | null;
  moneda: string;
  montoBase: number;
  montoSpot: number;
  periodoTributario: string | null;
  estado: string | null;
}

export interface SpotConsulta {
  id: string;
  empresaId: string;
  empresaRuc: string;
  empresaRazonSocial: string;
  tipoSpot: "Detracciones" | "Percepciones" | "Retenciones" | string;
  rolContribuyente: "Sujeto" | "Agente" | string;
  fechaInicio: string;
  fechaFin: string;
  estado: "Pendiente" | "Procesando" | "Completado" | "Fallido" | string;
  totalVentanas: number;
  totalRegistros: number;
  montoTotal: number;
  mensajeError: string | null;
  consultadoUtc: string | null;
  createdAt: string;
}

export interface SpotConsultaDetail {
  consulta: SpotConsulta;
  registros: SpotRegistro[];
}

export interface ConsultarSpotResponse {
  jobId: string;
  consulta: SpotConsulta;
  mensaje: string;
}

export interface TenantAdmin {
  id: string;
  nombre: string;
  slug: string;
  planCodigo: string;
  estado: "Trial" | "Active" | "Suspended" | "Expired" | string;
  creditosDisponibles: number;
  featureFlagsJson: string;
  totalEmpresas: number;
  totalUsuarios: number;
  createdAt: string;
  maxEmpresas: number;
  maxUsuarios: number;
  maxTareasProgramadas: number;
  maxComprobantesPorLote: number;
  subscriptionEndsAtUtc: string | null;
  totalTareasProgramadas: number;
  ownerNombre?: string | null;
  ownerEmail?: string | null;
  ownerTelefono?: string | null;
}

export interface PlanSuscripcion {
  id: string;
  codigo: string;
  nombre: string;
  descripcion: string;
  precioMensualSoles: number;
  duracionDias: number;
  maxEmpresas: number;
  maxUsuarios: number;
  maxTareasProgramadas: number;
  maxComprobantesPorLote: number;
  creditosMensuales: number;
  featureFlagsJson: string;
  esPublico: boolean;
  destacado: boolean;
  orden: number;
  activo: boolean;
}

export interface SuscripcionPago {
  id: string;
  tenantId: string;
  tenantNombre: string | null;
  planCodigo: string;
  montoSoles: number;
  metodoPago: string;
  referenciaOperacion: string | null;
  meses: number;
  creditosOtorgados: number;
  notas: string | null;
  createdAt: string;
}

export interface PlataformaConfig {
  registroPublicoHabilitado: boolean;
  diasTrial: number;
  whatsappVentas: string;
  nombreContactoVentas: string;
  instruccionesPago: string;
}

export interface MiPlanSummary {
  tenantNombre: string;
  planCodigo: string;
  planNombre: string;
  estado: string;
  subscriptionEndsAtUtc: string | null;
  diasRestantes: number;
  estaVencido: boolean;
  empresasUsadas: number;
  maxEmpresas: number;
  usuariosUsados: number;
  maxUsuarios: number;
  tareasUsadas: number;
  maxTareasProgramadas: number;
  maxComprobantesPorLote: number;
  creditosDisponibles: number;
  featureFlagsJson: string;
  whatsappVentas: string;
  nombreContactoVentas: string;
  instruccionesPago: string;
  planesDisponibles: PlanSuscripcion[];
  ultimosMovimientos: CreditoMovimiento[];
  historialPagos: SuscripcionPago[];
}
