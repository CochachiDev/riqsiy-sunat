# Roadmap y Documentación de Sprints — RIQSIY SUNAT SaaS

Este documento registra el estado real del proyecto **`riqsiy-sunat`**, lo ya construido y verificado (**Sprints 1 y 2**) y la especificación técnica detallada para retomar sin fricción los **Sprints 3 al 6** en futuras sesiones.

---

## 1. Resumen Ejecutivo y Estado Actual

| Sprint | Objetivo Principal | Estado | Fecha / Evidencia |
| :--- | :--- | :---: | :--- |
| **Sprint 1** | Fundación SaaS Multi-Tenant (.NET 10 + PostgreSQL 16 + Next.js 15 Apple HIG + Bóveda AES-256-GCM + CRUD Empresas) | ✅ **COMPLETADO** | `dotnet build` 0 err, `4/4` tests, migración `InitialCreate` (11 tablas), `next build` PASS, E2E PASS |
| **Sprint 2** | Token Broker cifrado en Redis + Lock Lua por RUC + Playwright Pool + Validación SOL + Auto-Credenciales API + SignalR | ✅ **COMPLETADO** | `dotnet build` 0 err, `5/5` tests (Redis real), `next build` PASS, E2E real contra SUNAT SOL PASS (`MINUTES_LEFT=59`) |
| **Sprint 3** | **SIRE** (API Oficial RCE/RVIE + Listas Guardadas + Excel) + **Validación Masiva CPE** (API Oficial) | ✅ **COMPLETADO** | `dotnet build` 0 err, `15/15` tests, migración `AddSireAndValidacion` (+4 tablas), `tsc`/`eslint`/`next build` PASS |
| **Sprint 4** | **Descarga Masiva XML / CDR / PDF** (`api-cpe` + Polly + Circuit Breaker + Storage + ZIP) + **Conversor XML → PDF (QuestPDF)** + Créditos | ✅ **COMPLETADO** | `dotnet build` 0 err, `23/23` tests, migración `AddCpeArchivosAndJobs`, `tsc`/`eslint`/`next build` PASS |
| **Sprint 5** | **Buzón Electrónico SOL** (lectura unificada + adjuntos) + **Tareas Programadas** (Hangfire Cron + Email/WhatsApp) | ✅ **COMPLETADO** | `dotnet build` 0 err, `29/29` tests, migración `AddBuzonAndTareas`, `tsc`/`eslint`/`next build` PASS |
| **Sprint 6** | **SPOT SUNAT** (Detracciones, Percepciones, Retenciones con particionamiento de fechas) + Proxies ISP + `/superadmin` + Docker Prod | ✅ **COMPLETADO** | `dotnet build` 0 err, `34/34` tests, migración `AddSpot`, `tsc`/`eslint`/`next build` PASS, Dockerfiles listos |

### Alcance Estricto (In-Scope vs Out-of-Scope)
- **Incluidos:** Gobierno SaaS (`/superadmin`), Multi-Empresa + Bóveda SOL, SIRE (RCE/RVIE), Validación CPE, Descarga Masiva XML/CDR/PDF, Conversor XML→PDF, Buzón Electrónico SOL + Tareas Programadas, SPOT SUNAT.
- **Excluidos explícitamente:** Consulta RUC/DNI (EsSalud/AFP/ONP), Tipo de Cambio, Recibos por Honorarios (RHE), Plataforma de Confirmación (FE/RHE al crédito) y Guías de Remisión (GRE).

---

## 2. Entorno Local, Puertos y Cómo Retomar

Para no colisionar con `C:\Tmp\Gravity\riqsiy-commerce` (PG `5433`, Redis `6379`), este proyecto usa puertos propios:

| Servicio | Puerto Host | Contenedor / Proyecto |
| :--- | :---: | :--- |
| **PostgreSQL 16** | `5434` | `riqsiy-sunat-postgres` (`riqsiy_sunat` / `riqsiy_sunat_user`) |
| **Redis 7** | `6380` | `riqsiy-sunat-redis` |
| **Backend API (.NET 10)** | `5100` | `src/Backend/RiqsiySunat.Api` |
| **Worker Hangfire + Playwright** | N/A (background) | `src/Backend/RiqsiySunat.Worker` |
| **Frontend Next.js 15** | `3002` | `src/Web` |

### Comandos de Arranque Rápido
```powershell
# 1. Infraestructura Docker (PostgreSQL 5434 + Redis 6380)
cd C:\Tmp\Gravity\riqsiy-sunat
docker compose -f docker/docker-compose.yml up -d

# 2. Backend API (http://localhost:5100)
dotnet run --project src/Backend/RiqsiySunat.Api

# 3. Worker Hangfire + Playwright Pool
dotnet run --project src/Backend/RiqsiySunat.Worker

# 4. Frontend Next.js (http://localhost:3002)
cd src/Web
pnpm dev
```

> **Nota sobre Secretos y Usuarios:**
> - Los secretos de desarrollo (`ConnectionStrings:Default`, `Redis:ConnectionString`, `Jwt:Secret`, `Vault:MasterKey`) están guardados en `dotnet user-secrets` tanto en `RiqsiySunat.Api` como en `RiqsiySunat.Worker` (plantilla en `.env.example`).
> - No hay usuarios hardcodeados: crea tu cuenta real en **`http://localhost:3002/register`** (asigna rol `OWNER` y `1,000` créditos iniciales).

---

## 3. Detalle de Sprints Completados

### ✅ Sprint 1 — Fundación SaaS Multi-Tenant & Seguridad
- **Gobernanza:** `.agent/rules/global-standards.md` (Apple HIG UI Guard), `.agent/skills/phase-gate-verifier/SKILL.md`, `GEMINI.md`.
- **Clean Architecture (`RiqsiySunat.slnx`):** `Domain`, `Contracts`, `Application`, `Infrastructure`, `Api`, `Worker`, `tests/RiqsiySunat.Tests`.
- **Seguridad y Multi-Tenancy:**
  - `AppDbContext` con **Global Query Filters** en toda `ITenantEntity` + auto-asignación de `TenantId` en `SaveChangesAsync`.
  - `TenantMiddleware` extrae `TenantId` únicamente del JWT autenticado (prohibido `X-Tenant-Id`).
  - `AuthService`: BCrypt cost 12, timing-constant login, Account Lockout (5 fallos → 15 min), JWT ≤ 15 min (`ClockSkew <= 30s`), Refresh Token SHA-256 en cookie `HttpOnly` con rotación y **detección de robo** (revoca toda la familia), `RefreshTokenCleanupService`.
  - RBAC granular con `[RequirePermission(Permissions.X.Y)]` y políticas dinámicas.
  - `AesGcmSecretVault`: cifrado autenticado **AES-256-GCM** (`v1:{base64(nonce+tag+ciphertext)}`) para `UsuarioSol`, `ClaveSol`, `SireClientId/Secret` y `CpeClientId/Secret`.
  - `SuperAdminController`: gestión global de Tenants, planes, feature flags y ajuste de créditos con ledger (`CreditoMovimientos`).
- **Frontend Next.js 15 (`src/Web`):**
  - TypeScript estricto (`strict`, `noImplicitAny`, `noUncheckedIndexedAccess`, cero `any`), ESLint `--max-warnings 0`.
  - Primitivos Apple HIG: `<CustomSelect />`, `<ToggleSwitch />`, `<Skeleton />`, `tabular-nums`, cero mocks.
  - Pantallas operativas: `/login`, `/register`, `/dashboard`, `/dashboard/empresas`.

### ✅ Sprint 2 — Token Broker en Redis, Playwright Pool & SignalR
- **`RedisTokenBroker` (`Infrastructure/Sunat/RedisTokenBroker.cs`):**
  - Claves aisladas por tenant: `tenant:{tenantId}:sunat:session:{ruc}` y lock `tenant:{tenantId}:sunat:lock:{ruc}`.
  - Payload cifrado AES-256-GCM en Redis + TTL calculado desde el claim `exp` del JWT SUNAT (-2 min de margen).
  - Lock distribuido con liberación atómica en **Lua** (probado con 5 llamadas concurrentes → solo 1 ejecución de login).
- **`PlaywrightBrowserPool` & `PlaywrightSunatEngine`:**
  - Pool acotado con `SemaphoreSlim` (máx. 3 contextos simultáneos por defecto), reciclaje automático cada 40 contextos y soporte de proxy ISP (`Sunat:ProxyServer`).
  - Hallazgos SUNAT integrados y probados en vivo:
    - Login natural por `https://e-menu.sunat.gob.pe/cl-ti-itmenu/MenuInternet.htm` (evita error `400 OAUTH ERROR`).
    - Detección de usuario `Primario` vs `Secundario`.
    - Activación del nodo `#nivel4_11_38_1_1_1` (*Nueva Consulta de comprobantes de pago*) para capturar el JWT Bearer interno de `api-cpe.sunat.gob.pe` y cookies `TS...`/`JSESSIONID`.
    - Cosecha automática de credenciales API SUNAT desde el módulo *Credenciales de API SUNAT*.
- **Tiempo Real entre Procesos:**
  - `RedisSunatProgressPublisher` (Worker) → Redis Pub/Sub `riqsiy:sunat:progress` → `RedisProgressBridgeService` (API) → `SunatProgressHub` (`/hubs/sunat`, grupo `tenant:{tenantId}`) → barra de progreso en vivo en `/dashboard/empresas`.
- **Endpoints agregados en `EmpresasController`:**
  - `POST /api/v1/empresas/{id}/validar-sol` (`202 Accepted` → Hangfire)
  - `POST /api/v1/empresas/{id}/obtener-credenciales-api` (`202 Accepted` → Hangfire)
  - `GET /api/v1/empresas/{id}/sesion-estado`

---

## 4. Especificación de Sprints Pendientes (Para Continuar)

### ⏳ Sprint 3 — SIRE (API Oficial) & Validación Masiva de CPE
**Objetivo:** Habilitar los dos módulos de mayor velocidad y estabilidad (APIs OAuth2 oficiales de SUNAT, sin Playwright).

1. **Entidades PostgreSQL + Nueva Migración (`AddSireAndValidacion`):**
   - `SirePropuesta` (`ITenantEntity`): `EmpresaId`, `TipoRegistro` (`RceCompras` / `RvieVentas`), `Periodo` (`YYYYMM`), `NumTicketSunat`, `TotalRegistros`, `TotalBaseImponible`, `TotalIgv`, `MontoTotal`, `Estado`, `ConsultadoUtc`.
   - `SireComprobante` (`ITenantEntity`): `PropuestaId`, `RucEmisor`, `RazonSocialEmisor`, `TipoCpe`, `Serie`, `Numero`, `FechaEmision`, `Moneda`, `TipoCambio`, `BaseImponible`, `Igv`, `ImporteTotal`, `EstadoValidacionSunat`, `EstadoContribuyente`, `CondicionDomicilio`, `MetadataJson` (`jsonb`).
   - `ListaComprobantes` (`ITenantEntity`): listas guardadas ("Guardar data" desde SIRE filtrado o carga Excel) para reutilizarlas en Validación y en Sprint 4 (Descarga Masiva).
2. **Conectores Oficiales SUNAT (`Infrastructure/Sunat/Official/`):**
   - `SunatOAuthClient`: obtiene y cachea en Redis (`tenant:{tid}:sunat:oauth:{scope}:{ruc}`) tokens OAuth2 desde `https://api-seguridad.sunat.gob.pe/v1/clientessol/{client_id}/oauth2/token/` usando `grant_type=password` (SIRE) y `grant_type=client_credentials` (Validación CPE).
   - `SireApiClient`: consume `https://api-sire.sunat.gob.pe/v1/contribuyente/migeigv/libros/rce/propuesta/...` (y `rvie`), descarga el `.zip` de propuesta, parsea el `.txt` pipe-delimited (`|`) y persiste en PostgreSQL.
   - `ValidacionCpeApiClient`: consume `https://api.sunat.gob.pe/v1/contribuyente/contribuyentes/{ruc}/validarcomprobante` en lotes concurrentes controlados con Polly + progreso SignalR.
3. **Exportación e Importación Excel:** instalar `ClosedXML` en `Infrastructure` para exportar propuestas/validaciones y cargar plantillas `.xlsx`.
4. **Endpoints REST:**
   - `POST /api/v1/sire/propuestas/consultar`, `GET /api/v1/sire/propuestas`, `GET /api/v1/sire/propuestas/{id}/comprobantes`, `POST /api/v1/sire/listas`, `GET /api/v1/sire/propuestas/{id}/export-excel`.
   - `POST /api/v1/comprobantes/validar` (individual, desde lista/propuesta o Excel).
5. **Frontend Next.js (`/dashboard/sire` y `/dashboard/comprobantes`):**
   - Activar enlaces en `app-shell.tsx`.
   - Tablas con filtros (fechas, tipo CPE, montos, búsqueda), botón **"Guardar data"**, exportación Excel y barras de progreso SignalR.

---

### 📋 Sprint 4 — Descarga Masiva XML/CDR/PDF + Conversor XML→PDF + Créditos
**Objetivo:** Portar el motor probado en `c:\Users\CCQ\other\tmp\ScrapingSunat\Services\SunatCpeDownloader.cs` a producción multi-tenant + generación local de PDFs.

1. **Entidades + Migración (`AddCpeArchivosAndJobs`):**
   - `ProcesoJob` (`ITenantEntity`): `EmpresaId`, `TipoJob`, `Estado`, `TotalItems`, `Procesados`, `Exitosos`, `Fallidos`, `ResultadoStorageKey`, `CreditosConsumidos`.
   - `CpeArchivo` (`ITenantEntity`): índice único `(TenantId, EmpresaId, CpeKey)` con rutas de almacenamiento (`XmlKey`, `CdrKey`, `PdfKey`) y `MetadataJson` (`jsonb`) para caché local sin volver a consultar SUNAT.
2. **Motor `ApiCpeDownloader` (`Infrastructure/Sunat/Internal/`):**
   - Consume `https://api-cpe.sunat.gob.pe/v1/contribuyente/consultacpe/comprobantes/{rucEmisor}-{tipo}-{serie}-{numeroSinCeros}-{rol}` (`/01` PDF en ZIP, `/02` XML en ZIP, `/03` CDR en ZIP, y metadata JSON de ítems).
   - Obtiene JWT + cookies desde `ISunatTokenBroker` (Redis). Si recibe `401`, invalida caché en Redis y renueva automáticamente 1 vez.
   - Headers anti-WAF F5 obligatorios (`Origin: https://e-factura.sunat.gob.pe`, `Referer`, `User-Agent`, `Sec-Fetch-*`) + `SocketsHttpHandler` (TLS 1.2/1.3) + **Polly** (retry exponencial para `500/502/503` + pacing `300-500ms` por RUC).
   - Empaquetado en `.zip` consolidado guardado en Storage (`IFileStorage`: disco local en Dev / Cloudflare R2 o S3 en Prod).
3. **Conversor XML (UBL 2.1) → PDF:**
   - Paquete **QuestPDF** en `Infrastructure`: parsea XML UBL 2.1 (Invoice, CreditNote, DebitNote), permite personalizar color de marca y logo, devuelve PDF inmediato sin gastar créditos SUNAT.
4. **Motor de Créditos:** reserva/descuento atómico en transacción PostgreSQL + registro en `CreditoMovimientos` por cada operación masiva completada.
5. **Frontend Next.js:**
   - Subvistas en `/dashboard/comprobantes` (Descarga masiva, Detalle de ítems desde SIRE, Vista previa PDF) y `/dashboard/xml-pdf` (drag-and-drop XML, selector de color/logo, descarga PDF).

---

### 📋 Sprint 5 — Buzón Electrónico SOL & Tareas Programadas
**Objetivo:** Diferenciador de retención mensual para estudios contables (alertas automáticas de notificaciones SUNAT).

1. **Entidades + Migración (`AddBuzonAndTareas`):**
   - `BuzonMensaje` (`ITenantEntity`): `EmpresaId`, `SunatMsgId` (único por empresa), `CodigoDocumento`, `Asunto`, `Categoria`, `Urgente`, `Leido`, `TieneAdjuntos`, `FechaNotificacion`, `AdjuntosJson` (`jsonb`).
   - `TareaProgramada` (`ITenantEntity`): `EmpresaId`, `TipoTarea` (`BuzonSol` / `SirePropuesta`), `CronExpression`, `CanalNotificacion` (`Email` / `WhatsApp`), `DestinoNotificacion`, `Activa`, `UltimaEjecucionUtc`.
2. **Conector Buzón SOL (`Infrastructure/Sunat/Internal/BuzonSolClient.cs`):**
   - Usa cookies de sesión SOL desde `ISunatTokenBroker` para consultar el visor de notificaciones y descargar adjuntos PDF a Storage.
3. **Orquestador de Tareas Programadas:**
   - Sincroniza `TareaProgramada` con `IRecurringJobManager` de Hangfire (cola `"scheduled"`).
   - Servicio `INotificationSender` (SMTP para Email + Webhook configurable para WhatsApp) cuando aparecen mensajes nuevos o urgentes.
4. **Frontend Next.js:** `/dashboard/buzon` (resumen Urgentes/No leídos/Con adjuntos/Citaciones + cambio rápido de empresa + descarga de adjuntos) y `/dashboard/tareas` (CRUD con `<ToggleSwitch />` y `<CustomSelect />`).

---

### 📋 Sprint 6 — SPOT SUNAT, Proxies ISP & Endurecimiento Producción
1. **Entidades + Migración (`AddSpot`):**
   - `SpotConsulta` (`ITenantEntity`): `EmpresaId`, `TipoSpot` (`Detracciones`, `Percepciones`, `Retenciones`), `RolContribuyente` (`Sujeto` / `Agente`), `FechaInicio`, `FechaFin`, `TotalRegistros`, `MontoTotal`, `DatosJson` (`jsonb`).
2. **Conector SPOT (`SpotClient.cs`):**
   - Particionamiento automático de rangos amplios de fechas en ventanas mensuales permitidas por SUNAT (máx. 2 consultas paralelas por RUC), consolidación sin duplicados y exportación a Excel.
3. **Endurecimiento Producción:**
   - Sticky proxy ISP Perú por RUC en `SocketsHttpHandler` y `PlaywrightBrowserPool`.
   - Nivel 1 Frontend **`/superadmin`** (gestión de tenants, planes, créditos y feature flags).
   - Dockerfiles de producción (`Dockerfile.api`, `Dockerfile.worker`, `Dockerfile.web`), health checks completos y auditoría final de seguridad.

---

## 5. Reglas Obligatorias al Retomar Cualquier Sprint
1. **Leer siempre:** `GEMINI.md`, `.agent/rules/global-standards.md` y `.agent/skills/phase-gate-verifier/SKILL.md`.
2. **Cero Mocks:** Ninguna vista ni endpoint puede usar datos ficticios.
3. **Apple HIG UI:** Superficies `#FAFAFA`/`#FFFFFF`, sin cajas anidadas, `<CustomSelect />`, `<ToggleSwitch />`, `tabular-nums`, cero jerga técnica y 4 estados UI obligatorios.
4. **Phase-Gate Verifier:** Todo sprint debe cerrar con `dotnet build` (0 errores), `dotnet test` (100% PASS), migración aplicada en PostgreSQL, `pnpm typecheck`, `pnpm lint` (`--max-warnings 0`), `pnpm build`, verificación runtime en vivo y la **Tabla Markdown de Auditoría y Validación**.

---

## 6. Prompt Listo para Copiar al Retomar el Proyecto

> *"Retoma el proyecto `C:\Tmp\Gravity\riqsiy-sunat`. Lee primero `GEMINI.md`, `.agent/rules/global-standards.md`, `.agent/skills/phase-gate-verifier/SKILL.md` y `docs/SPRINTS.md`. Los Sprints 1 y 2 ya están completados y verificados. Continúa implementando el **Sprint 3 (SIRE API Oficial + Validación Masiva de CPE)** siguiendo estrictamente todas las reglas de arquitectura, seguridad, Apple HIG y cierra con el Phase-Gate Verifier."*
