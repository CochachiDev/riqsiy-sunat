# GEMINI.md — Reglas de Arquitectura y Evolución de RIQSIY SUNAT

Este documento define las invariantes arquitectónicas, de seguridad y de diseño obligatorias para el monorepo `riqsiy-sunat` (`src/Backend/*` en .NET Clean Architecture + `src/Web` en Next.js App Router).

---

## 1. Arquitectura de 2 Niveles de Gobierno SaaS

### Nivel 1: Plataforma y Gobierno SaaS (`/superadmin`)
- **Guardia:** Exclusivo para usuarios con permiso `SuperAdmin.*` (`IsSuperAdmin == true`), validado en `SuperAdminController` (`/api/v1/superadmin/*`).
- **Alcance:** Gestión global de `Tenant` (`ACTIVE`, `TRIAL`, `SUSPENDED`), asignación de planes, recarga de créditos y activación de Feature Flags por módulo (`Sire`, `Comprobantes`, `BuzonSol`, `Spot`).

### Nivel 2: Operación Multi-Empresa del Estudio Contable (`/dashboard`)
- **Aislamiento Multi-Tenant:** Toda entidad de negocio implementa `ITenantEntity` y está protegida por **Global Query Filters** en `AppDbContext`. El `TenantId` se extrae **exclusivamente del JWT autenticado** (prohibido aceptar `X-Tenant-Id` de usuarios regulares).
- **Aislamiento en Redis y Colas:** Toda clave Redis usa prefijo `tenant:{tenantId}:...` y todo Job de Hangfire transporta `TenantId` explícitamente.
- **Módulos habilitados:** Empresas & Bóveda SOL, SIRE (RCE/RVIE), Comprobantes (Validación masiva, Descarga XML/CDR/PDF, Conversor XML→PDF), Buzón Electrónico SOL, SPOT SUNAT y Tareas Programadas.
- **Módulos excluidos por alcance:** Consulta RUC/DNI, Tipo de Cambio, RHE, Plataforma de Confirmación FE/RHE y Guías de Remisión (GRE).

---

## 2. Reglas Innegociables
1. **Bóveda Cifrada SOL:** Toda `ClaveSol`, `ClientId` y `ClientSecret` se almacena cifrada con **AES-256-GCM** usando `Vault:MasterKey` externo (fail-fast si falta). Jamás se exponen ni loguean en texto plano.
2. **Prohibición de Mocks Comerciales:** Todo componente en `src/Web` consume endpoints reales respaldados por PostgreSQL/Redis/SUNAT.
3. **Estándar UI/UX (Apple HIG):** Superficies limpias (`#FAFAFA` / `#FFFFFF`), sin cajas anidadas redundantes, `<CustomSelect />`, `<ToggleSwitch />`, `tabular-nums`, cero jerga técnica y 4 estados UI obligatorios.
4. **Gate de Verificación Real:** Todo bloque se cierra con `phase-gate-verifier` (compilación, migraciones, pruebas, lint/tsc y verificación en navegador real).
